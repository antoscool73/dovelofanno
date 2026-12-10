using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace DoveLoFanno.Library;

/// <summary>
/// Una libreria di Plex o Jellyfin: Kind è "movie", "show" o "other"; Locations sono le cartelle come le vede quel server
/// (in un container possono essere diverse da quelle di DoveLoFanno: sull'UN62 DoveLoFanno scrive in /recordings, Plex
/// legge la stessa cartella come /media/registrazioni).
/// </summary>
public sealed record MediaLibrary(string Id, string Title, string Kind, IReadOnlyList<string> Locations);

/// <summary>Cosa avvisare: le librerie da aggiornare e, se si sa, la cartella da rileggere come la vede il server.</summary>
public sealed record MediaRefresh(MediaLibrary Library, string? Path);

/// <summary>
/// Dalla cartella di una registrazione alle librerie di Plex o Jellyfin che la contengono (28/11/2026, Antonio: Plex non
/// vedeva le registrazioni finché non si riavviava). La cartella va tradotta nel percorso del media server:
/// 1. se l'utente ha scritto come il media server vede la cartella delle registrazioni (<c>serverRecordingsDir</c>), quella;
/// 2. altrimenti una libreria la cui cartella finisce con l'inizio del percorso della registrazione
///    (libreria «/media/registrazioni/Film», registrazione «Film/Salt (2010)»);
/// 3. altrimenti si aggiornano per intero le librerie del tipo giusto (Film → film, Serie TV e Programmi → serie):
///    Plex e Jellyfin rileggono solo le cartelle cambiate, quindi costa poco.
/// </summary>
public static class MediaPaths
{
    public static List<MediaRefresh> For(IEnumerable<MediaLibrary> libraries, string recordingsDir, string folder, string? serverRecordingsDir)
    {
        var libs = libraries.ToList();
        string rel = Path.GetRelativePath(recordingsDir, folder).Replace('\\', '/').Trim('/');
        if (rel == ".") rel = "";
        if (rel.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(rel)) return [];
        string[] parts = rel.Length == 0 ? [] : rel.Split('/');

        var res = new List<MediaRefresh>();
        if (!string.IsNullOrWhiteSpace(serverRecordingsDir))
        {
            string root = serverRecordingsDir.Trim();
            char sep = Sep(root);
            string path = parts.Length == 0 ? root.TrimEnd('/', '\\') : root.TrimEnd('/', '\\') + sep + string.Join(sep, parts);
            foreach (var lib in libs)
                if (lib.Locations.Any(l => Contains(l, path))) res.Add(new MediaRefresh(lib, path));
            if (res.Count > 0) return res;
        }

        foreach (var lib in libs)
            if (lib.Locations.Select(l => BySuffix(l, parts)).FirstOrDefault(p => p != null) is { } path)
                res.Add(new MediaRefresh(lib, path));
        if (res.Count > 0) return res;

        string? kind = parts.Length == 0 ? null
            : string.Equals(parts[0], DoveLoFanno.Recording.LibraryLayout.Films, StringComparison.OrdinalIgnoreCase) ? "movie"
            : string.Equals(parts[0], DoveLoFanno.Recording.LibraryLayout.Series, StringComparison.OrdinalIgnoreCase)
              || string.Equals(parts[0], DoveLoFanno.Recording.LibraryLayout.Programmes, StringComparison.OrdinalIgnoreCase) ? "show"
            : null;
        return [.. libs.Where(l => kind == null ? l.Kind is "movie" or "show" : l.Kind == kind).Select(l => new MediaRefresh(l, null))];
    }

    /// <summary>
    /// La cartella della libreria <paramref name="loc"/> finisce con le prime cartelle della registrazione: il percorso
    /// della registrazione visto dal media server, altrimenti null.
    /// </summary>
    static string? BySuffix(string loc, string[] parts)
    {
        char sep = Sep(loc);
        string trimmed = loc.TrimEnd('/', '\\');
        string[] lp = trimmed.Split('/', '\\');
        for (int k = Math.Min(parts.Length, lp.Length); k >= 1; k--)
        {
            bool same = true;
            for (int i = 0; i < k && same; i++)
                same = string.Equals(lp[lp.Length - k + i], parts[i], StringComparison.OrdinalIgnoreCase);
            if (same) return trimmed + (parts.Length > k ? sep + string.Join(sep, parts[k..]) : "");
        }
        return null;
    }

    static char Sep(string path) => path.Contains('\\') && !path.Contains('/') ? '\\' : '/';

    /// <summary><paramref name="path"/> sta dentro la cartella <paramref name="dir"/> (o è lei).</summary>
    static bool Contains(string dir, string path)
    {
        string d = dir.Replace('\\', '/').TrimEnd('/'), p = path.Replace('\\', '/').TrimEnd('/');
        return p.Equals(d, StringComparison.OrdinalIgnoreCase) || p.StartsWith(d + "/", StringComparison.OrdinalIgnoreCase);
    }
}

/// <summary>Errore con un messaggio da mostrare così com'è.</summary>
public sealed class MediaServerException(string message) : Exception(message);

/// <summary>
/// Plex: collegamento con il codice di plex.tv come Overseerr e Tautulli (scelta di Antonio del 28/11/2026, «via B»):
/// DoveLoFanno chiede un PIN, l'utente entra in plex.tv e lo approva, DoveLoFanno riceve il token e trova da solo il server.
/// Niente copia e incolla del token, niente lettura dei file di Plex.
/// </summary>
public sealed class PlexClient(HttpClient http, string clientId, string version)
{
    public const string Product = "DoveLoFanno";

    HttpRequestMessage Req(HttpMethod m, string url, string? token = null)
    {
        var r = new HttpRequestMessage(m, url);
        r.Headers.Accept.ParseAdd("application/json");
        r.Headers.TryAddWithoutValidation("X-Plex-Product", Product);
        r.Headers.TryAddWithoutValidation("X-Plex-Version", version);
        r.Headers.TryAddWithoutValidation("X-Plex-Client-Identifier", clientId);
        r.Headers.TryAddWithoutValidation("X-Plex-Device-Name", Product);
        if (token != null) r.Headers.TryAddWithoutValidation("X-Plex-Token", token);
        return r;
    }

    async Task<JsonElement> JsonAsync(HttpRequestMessage req, CancellationToken ct, TimeSpan? timeout = null)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout ?? TimeSpan.FromSeconds(15));
        using var resp = await http.SendAsync(req, cts.Token);
        if (resp.StatusCode == HttpStatusCode.Unauthorized) throw new MediaServerException("Plex non accetta più il collegamento: collegalo di nuovo");
        resp.EnsureSuccessStatusCode();
        return await resp.Content.ReadFromJsonAsync<JsonElement>(cts.Token);
    }

    public sealed record Pin(long Id, string Code, string AuthUrl);

    /// <summary>Nuovo PIN e indirizzo di plex.tv dove l'utente lo approva.</summary>
    public async Task<Pin> CreatePinAsync(CancellationToken ct)
    {
        var j = await JsonAsync(Req(HttpMethod.Post, "https://plex.tv/api/v2/pins?strong=true"), ct);
        long id = j.GetProperty("id").GetInt64();
        string code = j.GetProperty("code").GetString() ?? "";
        string url = "https://app.plex.tv/auth#?clientID=" + Uri.EscapeDataString(clientId) + "&code=" + Uri.EscapeDataString(code)
            + "&context%5Bdevice%5D%5Bproduct%5D=" + Uri.EscapeDataString(Product);
        return new Pin(id, code, url);
    }

    /// <summary>Il token, quando l'utente ha approvato il PIN; null finché aspetta.</summary>
    public async Task<string?> PinTokenAsync(long pinId, CancellationToken ct)
    {
        var j = await JsonAsync(Req(HttpMethod.Get, $"https://plex.tv/api/v2/pins/{pinId.ToString(CultureInfo.InvariantCulture)}"), ct);
        return j.TryGetProperty("authToken", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() is { Length: > 0 } s ? s : null;
    }

    public sealed record Server(string Name, string MachineId, string Token, IReadOnlyList<string> Urls);

    /// <summary>I server Plex dell'account, con gli indirizzi da provare (prima quelli della rete di casa).</summary>
    public async Task<List<Server>> ServersAsync(string token, CancellationToken ct)
    {
        var j = await JsonAsync(Req(HttpMethod.Get, "https://plex.tv/api/v2/resources?includeHttps=1&includeRelay=0", token), ct);
        var res = new List<Server>();
        foreach (var d in j.EnumerateArray())
        {
            if (!(Str(d, "provides") ?? "").Split(',').Contains("server")) continue;
            var urls = new List<string>();
            if (d.TryGetProperty("connections", out var cs) && cs.ValueKind == JsonValueKind.Array)
            {
                var list = cs.EnumerateArray().Where(c => !(c.TryGetProperty("relay", out var r) && r.ValueKind == JsonValueKind.True))
                    .OrderByDescending(c => c.TryGetProperty("local", out var l) && l.ValueKind == JsonValueKind.True).ToList();
                foreach (var c in list)
                {
                    // l'indirizzo numerico in http prima del nome *.plex.direct in https: dentro un container il DNS o il
                    // certificato possono mancare, l'indirizzo di casa no
                    if (Str(c, "address") is { Length: > 0 } a && c.TryGetProperty("port", out var p) && p.TryGetInt32(out int port))
                        urls.Add($"http://{(a.Contains(':') ? "[" + a + "]" : a)}:{port.ToString(CultureInfo.InvariantCulture)}");
                    if (Str(c, "uri") is { Length: > 0 } u) urls.Add(u.TrimEnd('/'));
                }
            }
            res.Add(new Server(Str(d, "name") ?? "Plex", Str(d, "clientIdentifier") ?? "", Str(d, "accessToken") ?? token, urls.Distinct().ToList()));
        }
        return res;
    }

    /// <summary>Il primo indirizzo del server che risponde da qui, o null.</summary>
    public async Task<string?> ReachableAsync(Server s, CancellationToken ct)
    {
        foreach (string url in s.Urls)
        {
            try
            {
                await JsonAsync(Req(HttpMethod.Get, url + "/identity", s.Token), ct, TimeSpan.FromSeconds(4));
                return url;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException) { }
        }
        return null;
    }

    public async Task<List<MediaLibrary>> LibrariesAsync(string url, string token, CancellationToken ct)
    {
        var j = await JsonAsync(Req(HttpMethod.Get, url + "/library/sections", token), ct);
        var res = new List<MediaLibrary>();
        if (!j.TryGetProperty("MediaContainer", out var mc) || !mc.TryGetProperty("Directory", out var dirs)) return res;
        foreach (var d in dirs.EnumerateArray())
        {
            var locs = d.TryGetProperty("Location", out var l) && l.ValueKind == JsonValueKind.Array
                ? l.EnumerateArray().Select(x => Str(x, "path") ?? "").Where(x => x.Length > 0).ToList() : [];
            string type = Str(d, "type") ?? "";
            res.Add(new MediaLibrary(Str(d, "key") ?? "", Str(d, "title") ?? "", type is "movie" or "show" ? type : "other", locs));
        }
        return res;
    }

    /// <summary>Fa rileggere a Plex una libreria, solo la cartella <paramref name="path"/> se c'è.</summary>
    public async Task RefreshAsync(string url, string token, MediaLibrary lib, string? path, CancellationToken ct)
    {
        string q = url + "/library/sections/" + Uri.EscapeDataString(lib.Id) + "/refresh" + (path != null ? "?path=" + Uri.EscapeDataString(path) : "");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(15));
        using var resp = await http.SendAsync(Req(HttpMethod.Get, q, token), cts.Token);
        if (resp.StatusCode == HttpStatusCode.Unauthorized) throw new MediaServerException("Plex non accetta più il collegamento: collegalo di nuovo");
        resp.EnsureSuccessStatusCode();
    }

    static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String => v.GetString(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null,
        } : null;
}

/// <summary>
/// Jellyfin: collegamento con Quick Connect (codice di 6 cifre da inserire in Jellyfin, scelta del 28/11/2026). Serve
/// un utente amministratore: aggiornare le librerie e leggerne le cartelle sono cose da amministratore.
/// </summary>
public sealed class JellyfinClient(HttpClient http, string url, string deviceId, string version)
{
    readonly string baseUrl = url.TrimEnd('/');
    // i nomi dei campi come nella documentazione di Jellyfin (Secret, Updates, Path)
    static readonly JsonSerializerOptions PascalCase = new();

    HttpRequestMessage Req(HttpMethod m, string path, string? token = null, object? body = null)
    {
        var r = new HttpRequestMessage(m, baseUrl + path);
        string auth = $"MediaBrowser Client=\"DoveLoFanno\", Device=\"DoveLoFanno\", DeviceId=\"{deviceId}\", Version=\"{version}\"";
        if (token != null) auth += $", Token=\"{token}\"";
        r.Headers.TryAddWithoutValidation("Authorization", auth);
        r.Headers.Accept.ParseAdd("application/json");
        if (body != null) r.Content = JsonContent.Create(body, options: PascalCase);
        return r;
    }

    async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(15));
        try { return await http.SendAsync(req, cts.Token); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new MediaServerException($"Jellyfin non risponde su {baseUrl}: controlla l'indirizzo");
        }
    }

    public sealed record QuickConnect(string Secret, string Code);

    public async Task<QuickConnect> InitiateAsync(CancellationToken ct)
    {
        using var resp = await SendAsync(Req(HttpMethod.Post, "/QuickConnect/Initiate"), ct);
        if (resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new MediaServerException("Quick Connect è spento in Jellyfin: attivalo nelle impostazioni generali del server Jellyfin");
        if (!resp.IsSuccessStatusCode) throw new MediaServerException($"Jellyfin ha risposto {(int)resp.StatusCode}: è davvero un server Jellyfin?");
        var j = await resp.Content.ReadFromJsonAsync<JsonElement>(ct);
        return new QuickConnect(j.GetProperty("Secret").GetString() ?? "", j.GetProperty("Code").GetString() ?? "");
    }

    /// <summary>Il token e il nome dell'utente quando il codice è stato approvato in Jellyfin; null finché aspetta.</summary>
    public async Task<(string Token, string User, bool Admin)?> QuickConnectTokenAsync(string secret, CancellationToken ct)
    {
        using (var resp = await SendAsync(Req(HttpMethod.Get, "/QuickConnect/Connect?secret=" + Uri.EscapeDataString(secret)), ct))
        {
            if (resp.StatusCode == HttpStatusCode.NotFound) throw new MediaServerException("Il codice è scaduto: chiedine uno nuovo");
            resp.EnsureSuccessStatusCode();
            var s = await resp.Content.ReadFromJsonAsync<JsonElement>(ct);
            if (!(s.TryGetProperty("Authenticated", out var a) && a.ValueKind == JsonValueKind.True)) return null;
        }
        using var auth = await SendAsync(Req(HttpMethod.Post, "/Users/AuthenticateWithQuickConnect", body: new { Secret = secret }), ct);
        auth.EnsureSuccessStatusCode();
        var j = await auth.Content.ReadFromJsonAsync<JsonElement>(ct);
        string token = j.GetProperty("AccessToken").GetString() ?? "";
        var user = j.GetProperty("User");
        string name = user.TryGetProperty("Name", out var n) ? n.GetString() ?? "" : "";
        bool admin = user.TryGetProperty("Policy", out var p) && p.TryGetProperty("IsAdministrator", out var ia) && ia.ValueKind == JsonValueKind.True;
        return (token, name, admin);
    }

    public async Task<List<MediaLibrary>> LibrariesAsync(string token, CancellationToken ct)
    {
        using var resp = await SendAsync(Req(HttpMethod.Get, "/Library/VirtualFolders", token), ct);
        Check(resp);
        var j = await resp.Content.ReadFromJsonAsync<JsonElement>(ct);
        var res = new List<MediaLibrary>();
        foreach (var d in j.EnumerateArray())
        {
            string type = d.TryGetProperty("CollectionType", out var ty) && ty.ValueKind == JsonValueKind.String ? ty.GetString() ?? "" : "";
            var locs = d.TryGetProperty("Locations", out var l) && l.ValueKind == JsonValueKind.Array
                ? l.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToList() : [];
            res.Add(new MediaLibrary(d.TryGetProperty("ItemId", out var id) ? id.GetString() ?? "" : "",
                d.TryGetProperty("Name", out var nm) ? nm.GetString() ?? "" : "",
                type switch { "movies" => "movie", "tvshows" => "show", _ => "other" }, locs));
        }
        return res;
    }

    /// <summary>
    /// Avvisa Jellyfin: con la cartella esatta solo quella (Library/Media/Updated), altrimenti la libreria intera
    /// (Items/{id}/Refresh, che rilegge solo quello che è cambiato).
    /// </summary>
    public async Task RefreshAsync(string token, MediaLibrary lib, string? path, CancellationToken ct)
    {
        using var resp = path != null
            ? await SendAsync(Req(HttpMethod.Post, "/Library/Media/Updated", token, new { Updates = new[] { new { Path = path, UpdateType = "Created" } } }), ct)
            : await SendAsync(Req(HttpMethod.Post, "/Items/" + Uri.EscapeDataString(lib.Id) + "/Refresh?Recursive=true", token), ct);
        Check(resp);
    }

    static void Check(HttpResponseMessage resp)
    {
        if (resp.StatusCode == HttpStatusCode.Unauthorized) throw new MediaServerException("Jellyfin non accetta più il collegamento: collegalo di nuovo");
        if (resp.StatusCode == HttpStatusCode.Forbidden) throw new MediaServerException("L'utente di Jellyfin collegato non è amministratore");
        resp.EnsureSuccessStatusCode();
    }
}
