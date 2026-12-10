using DoveLoFanno.Library;
using DoveLoFanno.Updates;

namespace DoveLoFanno.Server;

/// <summary>Una libreria di Plex o Jellyfin e se ci finiscono le registrazioni (Recordings).</summary>
public sealed record MediaServerLibrary(string Title, string Kind, IReadOnlyList<string> Locations, bool Recordings);

/// <summary>Plex e Jellyfin collegati (Impostazioni › Plex e Jellyfin).</summary>
public sealed record MediaServersStatus(
    bool PlexConnected, string PlexName, string PlexUrl, IReadOnlyList<MediaServerLibrary> PlexLibraries,
    bool JellyfinConnected, string JellyfinUrl, string JellyfinUser, IReadOnlyList<MediaServerLibrary> JellyfinLibraries,
    string RecordingsPath, string LastNotice, string Error, MediaServerLink? PlexLinking, MediaServerLink? JellyfinLinking);

/// <summary>Collegamento in corso: il codice da mostrare e, per Plex, la pagina di plex.tv dove approvarlo.</summary>
public sealed record MediaServerLink(string Code, string AuthUrl);

/// <summary>Esito di un controllo del collegamento: waiting finché l'utente non approva, poi connected.</summary>
public sealed record MediaServerLinkState(string State, string Message);

public sealed record JellyfinLinkRequest(string Url);

public sealed record MediaServersPatch(string? RecordingsPath);

/// <summary>
/// Avvisa Plex e Jellyfin a fine registrazione, così il file compare subito nella loro libreria (28/11/2026: Plex
/// sull'UN62 non vedeva «Salt (2010)» registrato la sera prima; il rilevamento automatico di Plex non scatta sulle
/// cartelle del container). Facoltativo: senza Plex o Jellyfin collegati non fa niente.
/// </summary>
public sealed class MediaServerHost(ServerContext ctx, ILogger<MediaServerHost> log) : BackgroundService
{
    readonly Lock gate = new();
    long? plexPin;
    // collegamento in corso, anche dopo che la pagina è stata ricaricata (10/12/2026, Antonio: «ho aggiornato subito
    // la pagina istintivamente»): la pagina lo rilegge dallo stato e riprende ad aspettare
    MediaServerLink? plexLinking, jellyfinLinking;
    string? jellyfinSecret, jellyfinUrl;
    public string LastNotice { get; private set; } = "";

    protected override Task ExecuteAsync(CancellationToken ct)
    {
        ctx.Scheduler.Finished += (id, o) =>
        {
            if (o.State is "completed" or "incomplete" or "stopped" && o.Output.Length > 0)
                _ = Task.Run(() => NotifyAsync([Path.GetDirectoryName(o.Output)!], ctx.Recordings.Get(id)?.Title ?? Path.GetFileName(o.Output), ct), ct);
        };
        return Task.CompletedTask;
    }

    string Setting(string key) => ctx.Settings.Get(key);

    string ClientId()
    {
        string id = Setting("PlexClientId");
        if (id.Length == 0) { id = Guid.NewGuid().ToString("N"); ctx.Settings.Set("PlexClientId", id); }
        return id;
    }

    string DeviceId()
    {
        string id = Setting("JellyfinDeviceId");
        if (id.Length == 0) { id = Guid.NewGuid().ToString("N"); ctx.Settings.Set("JellyfinDeviceId", id); }
        return id;
    }

    PlexClient Plex() => new(ctx.Http, ClientId(), Releases.Current);
    JellyfinClient Jellyfin(string url) => new(ctx.Http, url, DeviceId(), Releases.Current);
    bool PlexConnected => Setting("PlexToken").Length > 0 && Setting("PlexUrl").Length > 0;
    bool JellyfinConnected => Setting("JellyfinToken").Length > 0 && Setting("JellyfinUrl").Length > 0;

    /// <summary>
    /// Fa rileggere a Plex e Jellyfin le cartelle di una registrazione (o, se non si capisce dove le vedono, le librerie
    /// del tipo giusto). Gli errori finiscono nel log e nell'ultimo avviso, mai nella registrazione.
    /// </summary>
    public async Task<string> NotifyAsync(IReadOnlyList<string> folders, string title, CancellationToken ct)
    {
        var done = new List<string>();
        var errors = new List<string>();
        string root = Setting("MediaRecordingsPath");
        if (PlexConnected)
        {
            try
            {
                string url = Setting("PlexUrl"), token = Setting("PlexToken");
                var plex = Plex();
                var targets = Targets(await plex.LibrariesAsync(url, token, ct), folders, root);
                foreach (var t in targets) await plex.RefreshAsync(url, token, t.Library, t.Path, ct);
                if (targets.Count > 0) done.Add("Plex (" + string.Join(", ", targets.Select(t => t.Library.Title).Distinct()) + ")");
                else errors.Add("Plex: nessuna libreria di film o serie");
            }
            catch (Exception ex) when (ex is MediaServerException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException && !ct.IsCancellationRequested)
            {
                errors.Add("Plex: " + Reason(ex));
            }
        }
        if (JellyfinConnected)
        {
            try
            {
                var jf = Jellyfin(Setting("JellyfinUrl"));
                string token = Setting("JellyfinToken");
                var targets = Targets(await jf.LibrariesAsync(token, ct), folders, root);
                foreach (var t in targets) await jf.RefreshAsync(token, t.Library, t.Path, ct);
                if (targets.Count > 0) done.Add("Jellyfin (" + string.Join(", ", targets.Select(t => t.Library.Title).Distinct()) + ")");
                else errors.Add("Jellyfin: nessuna libreria di film o serie");
            }
            catch (Exception ex) when (ex is MediaServerException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException && !ct.IsCancellationRequested)
            {
                errors.Add("Jellyfin: " + Reason(ex));
            }
        }
        if (done.Count == 0 && errors.Count == 0) return "";
        var now = ctx.Clock.GetUtcNow().ToLocalTime();
        string when = now.ToString("dd/MM HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        string msg = $"{when}, «{title}»: " + string.Join("; ", done.Select(d => "avvisato " + d).Concat(errors));
        LastNotice = msg;
        if (errors.Count > 0) log.LogWarning("Plex/Jellyfin: {Message}", msg);
        else log.LogInformation("Plex/Jellyfin: {Message}", msg);
        return msg;
    }

    /// <summary>
    /// Le richieste per più cartelle insieme, senza doppioni: una libreria già avvisata per una cartella precisa non si
    /// rilegge anche tutta (10/12/2026, «Avvisa adesso» sull'UN62: Programmi, che non è in nessuna libreria, faceva
    /// rileggere per intero «Serie TV Registrazioni» già avvisata per Serie TV).
    /// </summary>
    List<MediaRefresh> Targets(List<MediaLibrary> libs, IReadOnlyList<string> folders, string root)
    {
        var all = folders.SelectMany(f => MediaPaths.For(libs, ctx.RecordingsDir, f, root)).DistinctBy(t => (t.Library.Id, t.Path)).ToList();
        var precise = all.Where(t => t.Path != null).Select(t => t.Library.Id).ToHashSet();
        return [.. all.Where(t => t.Path != null || !precise.Contains(t.Library.Id))];
    }

    /// <summary>
    /// Le cartelle di tutte le registrazioni («Avvisa adesso»): Film, Serie TV e Programmi una per una, così si avvisano
    /// solo le librerie delle registrazioni e non, per esempio, quella dei film del NAS.
    /// </summary>
    public IReadOnlyList<string> AllRecordingFolders() =>
        [.. new[] { DoveLoFanno.Recording.LibraryLayout.Films, DoveLoFanno.Recording.LibraryLayout.Series, DoveLoFanno.Recording.LibraryLayout.Programmes }
            .Select(x => Path.Combine(ctx.RecordingsDir, x))];

    static string Reason(Exception ex) => ex switch
    {
        MediaServerException m => m.Message,
        TaskCanceledException => "non risponde",
        HttpRequestException h when h.StatusCode != null => $"errore {(int)h.StatusCode}",
        _ => "non raggiungibile",
    };

    public async Task<MediaServersStatus> StatusAsync(CancellationToken ct)
    {
        string root = Setting("MediaRecordingsPath");
        var plexLibs = new List<MediaServerLibrary>();
        var jfLibs = new List<MediaServerLibrary>();
        var errors = new List<string>();
        if (PlexConnected)
        {
            try { plexLibs = Describe(await Plex().LibrariesAsync(Setting("PlexUrl"), Setting("PlexToken"), ct), root); }
            catch (Exception ex) when (ex is MediaServerException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException && !ct.IsCancellationRequested)
            { errors.Add("Plex: " + Reason(ex)); }
        }
        if (JellyfinConnected)
        {
            try { jfLibs = Describe(await Jellyfin(Setting("JellyfinUrl")).LibrariesAsync(Setting("JellyfinToken"), ct), root); }
            catch (Exception ex) when (ex is MediaServerException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException && !ct.IsCancellationRequested)
            { errors.Add("Jellyfin: " + Reason(ex)); }
        }
        return new MediaServersStatus(PlexConnected, Setting("PlexName"), Setting("PlexUrl"), plexLibs,
            JellyfinConnected, Setting("JellyfinUrl"), Setting("JellyfinUser"), jfLibs, root, LastNotice, string.Join("; ", errors),
            plexLinking, jellyfinLinking);
    }

    /// <summary>Le librerie, segnando quelle dove arriverebbero i film e le serie registrati.</summary>
    List<MediaServerLibrary> Describe(List<MediaLibrary> libs, string root)
    {
        var hit = new HashSet<string>();
        foreach (string sample in new[] { DoveLoFanno.Recording.LibraryLayout.Films, DoveLoFanno.Recording.LibraryLayout.Series })
            foreach (var t in MediaPaths.For(libs, ctx.RecordingsDir, Path.Combine(ctx.RecordingsDir, sample), root))
                hit.Add(t.Library.Id);
        return [.. libs.Select(l => new MediaServerLibrary(l.Title, l.Kind, l.Locations, hit.Contains(l.Id)))];
    }

    // ------------------------------------------------------------------ Plex: PIN di plex.tv

    public async Task<MediaServerLink> StartPlexAsync(CancellationToken ct)
    {
        var pin = await Plex().CreatePinAsync(ct);
        var link = new MediaServerLink(pin.Code, pin.AuthUrl);
        lock (gate) { plexPin = pin.Id; plexLinking = link; }
        return link;
    }

    public async Task<MediaServerLinkState> CheckPlexAsync(CancellationToken ct)
    {
        long? id;
        lock (gate) id = plexPin;
        if (id == null) return new("none", "Nessun collegamento in corso");
        var plex = Plex();
        string? token;
        try { token = await plex.PinTokenAsync(id.Value, ct); }
        catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            lock (gate) { plexPin = null; plexLinking = null; }
            return new("error", "Il codice di plex.tv è scaduto: ricomincia il collegamento");
        }
        if (token == null) return new("waiting", "In attesa dell'approvazione su plex.tv");
        lock (gate) { plexPin = null; plexLinking = null; }
        var servers = await plex.ServersAsync(token, ct);
        if (servers.Count == 0) return new("error", "Questo account Plex non ha un server Plex");
        foreach (var s in servers)
        {
            if (await plex.ReachableAsync(s, ct) is not { } url) continue;
            ctx.Settings.Set("PlexToken", s.Token);
            ctx.Settings.Set("PlexUrl", url);
            ctx.Settings.Set("PlexName", s.Name);
            log.LogInformation("Plex collegato: {Name} su {Url}", s.Name, url);
            return new("connected", $"Collegato a {s.Name}");
        }
        return new("error", "Il server Plex non risponde da qui: " + string.Join(", ", servers.Select(s => s.Name))
            + ". Controlla che Plex e DoveLoFanno siano sulla stessa rete");
    }

    public void DisconnectPlex()
    {
        foreach (string k in new[] { "PlexToken", "PlexUrl", "PlexName" }) ctx.Settings.Set(k, "");
        lock (gate) { plexPin = null; plexLinking = null; }
    }

    // ------------------------------------------------------------------ Jellyfin: Quick Connect

    public async Task<MediaServerLink> StartJellyfinAsync(string url, CancellationToken ct)
    {
        var qc = await Jellyfin(url).InitiateAsync(ct);
        var link = new MediaServerLink(qc.Code, "");
        lock (gate) { jellyfinSecret = qc.Secret; jellyfinUrl = url.TrimEnd('/'); jellyfinLinking = link; }
        return link;
    }

    public async Task<MediaServerLinkState> CheckJellyfinAsync(CancellationToken ct)
    {
        string? secret, url;
        lock (gate) { secret = jellyfinSecret; url = jellyfinUrl; }
        if (secret == null || url == null) return new("none", "Nessun collegamento in corso");
        var jf = Jellyfin(url);
        (string Token, string User, bool Admin)? r;
        try { r = await jf.QuickConnectTokenAsync(secret, ct); }
        catch (MediaServerException)
        {
            lock (gate) { jellyfinSecret = null; jellyfinUrl = null; jellyfinLinking = null; }
            throw;
        }
        if (r == null) return new("waiting", "In attesa del codice in Jellyfin");
        lock (gate) { jellyfinSecret = null; jellyfinUrl = null; jellyfinLinking = null; }
        if (!r.Value.Admin) return new("error", $"L'utente «{r.Value.User}» non è amministratore di Jellyfin: serve un amministratore per aggiornare le librerie");
        ctx.Settings.Set("JellyfinUrl", url);
        ctx.Settings.Set("JellyfinToken", r.Value.Token);
        ctx.Settings.Set("JellyfinUser", r.Value.User);
        log.LogInformation("Jellyfin collegato: {Url} come {User}", url, r.Value.User);
        return new("connected", $"Collegato come {r.Value.User}");
    }

    public void DisconnectJellyfin()
    {
        foreach (string k in new[] { "JellyfinToken", "JellyfinUrl", "JellyfinUser" }) ctx.Settings.Set(k, "");
        lock (gate) { jellyfinSecret = null; jellyfinUrl = null; jellyfinLinking = null; }
    }
}

/// <summary>Impostazioni › Plex e Jellyfin (10/12/2026).</summary>
public static class MediaServerApi
{
    public static void Map(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/settings/media-servers").WithTags("Impostazioni");

        g.MapGet("", (MediaServerHost host, CancellationToken ct) => host.StatusAsync(ct))
            .WithSummary("Plex e Jellyfin collegati, le loro librerie e l'ultimo avviso mandato");

        g.MapPut("", async (MediaServersPatch b, ServerContext ctx, MediaServerHost host, CancellationToken ct) =>
        {
            if (b.RecordingsPath != null) ctx.Settings.Set("MediaRecordingsPath", b.RecordingsPath.Trim());
            return await host.StatusAsync(ct);
        })
            .WithSummary("Cartella delle registrazioni come la vedono Plex e Jellyfin (vuota: la si deduce dalle librerie)");

        g.MapPost("/refresh", async (ServerContext ctx, MediaServerHost host, CancellationToken ct) =>
        {
            string msg = await host.NotifyAsync(host.AllRecordingFolders(), "tutte le registrazioni", ct);
            return Results.Ok(new MediaServerLinkState(msg.Length > 0 ? "done" : "none", msg.Length > 0 ? msg : "Né Plex né Jellyfin sono collegati"));
        })
            .WithSummary("Fa rileggere subito a Plex e Jellyfin le cartelle delle registrazioni")
            .Produces<MediaServerLinkState>();

        g.MapPost("/plex/link", async Task<IResult> (MediaServerHost host, CancellationToken ct) =>
        {
            try { return Results.Ok(await host.StartPlexAsync(ct)); }
            catch (Exception ex) when (ex is MediaServerException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            { return Results.BadRequest(new ApiError("plex.tv non risponde: " + ex.Message)); }
        })
            .WithSummary("Comincia il collegamento a Plex: codice e pagina di plex.tv dove approvarlo")
            .Produces<MediaServerLink>().Produces<ApiError>(StatusCodes.Status400BadRequest);

        g.MapPost("/plex/check", async Task<IResult> (MediaServerHost host, CancellationToken ct) =>
        {
            try { return Results.Ok(await host.CheckPlexAsync(ct)); }
            catch (Exception ex) when (ex is MediaServerException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            { return Results.Ok(new MediaServerLinkState("error", ex is MediaServerException ? ex.Message : "plex.tv non risponde")); }
        })
            .WithSummary("Controlla se il codice di Plex è stato approvato; se sì collega il server")
            .Produces<MediaServerLinkState>();

        g.MapDelete("/plex", (MediaServerHost host) => { host.DisconnectPlex(); return Results.NoContent(); })
            .WithSummary("Scollega Plex").Produces(StatusCodes.Status204NoContent);

        g.MapPost("/jellyfin/link", async Task<IResult> (JellyfinLinkRequest b, MediaServerHost host, CancellationToken ct) =>
        {
            string url = (b.Url ?? "").Trim();
            if (!url.Contains("://", StringComparison.Ordinal)) url = "http://" + url;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https"))
                return Results.BadRequest(new ApiError("indirizzo di Jellyfin non valido, per esempio http://192.168.1.10:8096"));
            try { return Results.Ok(await host.StartJellyfinAsync(url, ct)); }
            catch (MediaServerException ex) { return Results.BadRequest(new ApiError(ex.Message)); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or KeyNotFoundException && !ct.IsCancellationRequested)
            { return Results.BadRequest(new ApiError($"a {url} non risponde un server Jellyfin")); }
        })
            .WithSummary("Comincia il collegamento a Jellyfin con Quick Connect: il codice da inserire in Jellyfin")
            .Produces<MediaServerLink>().Produces<ApiError>(StatusCodes.Status400BadRequest);

        g.MapPost("/jellyfin/check", async Task<IResult> (MediaServerHost host, CancellationToken ct) =>
        {
            try { return Results.Ok(await host.CheckJellyfinAsync(ct)); }
            catch (Exception ex) when (ex is MediaServerException or HttpRequestException or TaskCanceledException or System.Text.Json.JsonException && !ct.IsCancellationRequested)
            { return Results.Ok(new MediaServerLinkState("error", ex is MediaServerException ? ex.Message : "Jellyfin non risponde")); }
        })
            .WithSummary("Controlla se il codice è stato inserito in Jellyfin; se sì salva il collegamento")
            .Produces<MediaServerLinkState>();

        g.MapDelete("/jellyfin", (MediaServerHost host) => { host.DisconnectJellyfin(); return Results.NoContent(); })
            .WithSummary("Scollega Jellyfin").Produces(StatusCodes.Status204NoContent);
    }
}
