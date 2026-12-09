using DoveLoFanno.Data;

namespace DoveLoFanno.Server;

public sealed record PreferenceBody(string Name, string? Text, string? Group, string? Sub, double? MinRating, bool? Enabled);
public sealed record GroupsBody(IReadOnlyList<string> Groups);
public sealed record ReadBody(long UpTo);
public sealed record ServicesBody(IReadOnlyList<string> Services);
public sealed record FamilySubscriptions(IReadOnlyList<string> Services, IReadOnlyList<string> Known);
public sealed record ProfileSubscriptionsBody(bool Inherits, IReadOnlyList<string>? Services);
/// <param name="Region">regioni della famiglia per il filtro «Canali» della guida, separate da virgole (23-24/11/2026), "" se nessuna</param>
/// <param name="Regions">le regioni tra cui scegliere</param>
/// <param name="Disks">spazio dei dischi su cui finiscono le registrazioni (01/12/2026): uno per disco vero, con le cartelle
/// (Film, Serie TV, Programmi, Audio) che ci stanno sopra; più di uno se una cartella è un disco montato a parte</param>
public sealed record GeneralSettings(int BeforeMin, int AfterMin, string Format, int MaxParallel, int MinFreeGb, bool SetupDone, string RecordingsDir, double? FreeGb,
    string Region, IReadOnlyList<string> Regions, int TermsAccepted = 0, IReadOnlyList<DiskSpace>? Disks = null);
/// <summary>Un disco delle registrazioni: cartelle che ci stanno sopra, spazio libero e totale in GB.</summary>
public sealed record DiskSpace(IReadOnlyList<string> Folders, double FreeGb, double TotalGb);
public sealed record GeneralSettingsPatch(int? BeforeMin, int? AfterMin, string? Format, int? MaxParallel, int? MinFreeGb, bool? SetupDone, string? Region = null, int? TermsAccepted = null);
/// <summary>TelegramBot = nome utente del bot collegato (senza @), vuoto se non si è potuto leggere; TelegramQueued = messaggi
/// in coda per il silenzio o Telegram irraggiungibile (24/11/2026); TelegramLinks = indirizzo di casa dei link nei messaggi
/// (vuoto finché nessun dispositivo di casa ha aperto DoveLoFanno con l'indirizzo di rete, 25/11/2026).</summary>
public sealed record NotificationSettings(bool TelegramConfigured, string TelegramChat, string QuietFrom, string QuietTo, string TelegramBot = "", int TelegramQueued = 0,
    string TelegramLinks = "");
/// <summary>
/// Sezioni predefinite di La mia lista nascoste dal profilo (20/11/2026, richiesta di Antonio): perte (Scelti per te, 08/12/2026), continua, registrazioni,
/// stasera-miei, stasera-altri, settimana. «Da vedere stasera» e «I miei titoli» ci sono sempre.
/// </summary>
public sealed record HomeSections(IReadOnlyList<string> Hidden);
public sealed record NotificationSettingsPatch(string? TelegramToken, string? TelegramChat, bool? ClearTelegram, string? QuietFrom, string? QuietTo);

/// <summary>
/// Preferenze e proposte, "non proporre più", avvisi, notifiche, abbonamenti, impostazioni generali e anteprima live.
/// Aggiunte compatibili all'API v1 del 18/11/2026.
/// </summary>
public static class PreferencesApi
{
    /// <summary>Sezioni predefinite di La mia lista che si possono nascondere.</summary>
    public static readonly string[] HomeOptional = ["perte", "continua", "registrazioni", "stasera-miei", "stasera-altri", "settimana"];

    static List<string> HomeHidden(ServerContext ctx, long profileId) =>
        [.. ctx.Settings.Get($"HomeHidden.{profileId}").Split(',', StringSplitOptions.RemoveEmptyEntries).Where(HomeOptional.Contains)];

    public static void Map(RouteGroupBuilder api)
    {
        var prof = api.MapGroup("/profiles").WithTags("Preferenze");

        // ---------------------------------------------------------------- sezioni di La mia lista (20/11/2026)
        prof.MapGet("/{id:long}/home", IResult (long id, ServerContext ctx) =>
            ctx.Profiles.Get(id) is null ? Results.NotFound() : Results.Ok(new HomeSections(HomeHidden(ctx, id))))
            .WithSummary("Le sezioni predefinite di La mia lista che il profilo ha nascosto")
            .Produces<HomeSections>().Produces(StatusCodes.Status404NotFound);

        prof.MapPut("/{id:long}/home", IResult (long id, HomeSections b, ServerContext ctx) =>
        {
            if (ctx.Profiles.Get(id) is null) return Results.NotFound();
            var hidden = (b.Hidden ?? []).Distinct().ToList();
            if (hidden.Any(h => !HomeOptional.Contains(h)))
                return Results.BadRequest(new ApiError("sezioni: " + string.Join(", ", HomeOptional)));
            ctx.Settings.Set($"HomeHidden.{id}", string.Join(",", hidden));
            return Results.Ok(new HomeSections(hidden));
        })
            .WithSummary("Nasconde sezioni predefinite di La mia lista (perte, continua, registrazioni, stasera-miei, stasera-altri, settimana)")
            .Produces<HomeSections>().Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status400BadRequest);

        // ---------------------------------------------------------------- preferenze e proposte
        prof.MapGet("/{id:long}/preferences", IResult (long id, ServerContext ctx) =>
            ctx.Preferences.List(id) is { } l ? Results.Ok(l) : Results.NotFound())
            .WithSummary("Preferenze del profilo: cosa cercare nella guida per le proposte")
            .Produces<List<PreferenceRow>>().Produces(StatusCodes.Status404NotFound);

        prof.MapPost("/{id:long}/preferences", IResult (long id, PreferenceBody b, ServerContext ctx, NotifyHost notify) =>
        {
            string why = PreferenceStore.Validate(b.Name ?? "", b.Text ?? "", b.Group ?? "", b.MinRating ?? 0);
            if (why.Length > 0) return Results.BadRequest(new ApiError(why));
            long? pid = ctx.Preferences.Add(id, b.Name!, b.Text ?? "", b.Group ?? "", b.Sub ?? "", b.MinRating ?? 0, b.Enabled ?? true);
            if (pid == null) return Results.NotFound();
            notify.ProposalsChanged();
            return Results.Created($"/api/v1/profiles/{id}/preferences/{pid}", ctx.Preferences.List(id)!.First(p => p.Id == pid));
        })
            .WithSummary("Aggiunge una preferenza (testo anche su regia e attori, genere, sottogenere, voto minimo)")
            .Produces<PreferenceRow>(StatusCodes.Status201Created).Produces<ApiError>(StatusCodes.Status400BadRequest).Produces(StatusCodes.Status404NotFound);

        prof.MapPut("/{id:long}/preferences/{prefId:long}", IResult (long id, long prefId, PreferenceBody b, ServerContext ctx, NotifyHost notify) =>
        {
            string why = PreferenceStore.Validate(b.Name ?? "", b.Text ?? "", b.Group ?? "", b.MinRating ?? 0);
            if (why.Length > 0) return Results.BadRequest(new ApiError(why));
            if (!ctx.Preferences.Update(id, prefId, b.Name!, b.Text ?? "", b.Group ?? "", b.Sub ?? "", b.MinRating ?? 0, b.Enabled ?? true)) return Results.NotFound();
            notify.ProposalsChanged();
            return Results.Ok(ctx.Preferences.List(id)!.First(p => p.Id == prefId));
        })
            .WithSummary("Modifica una preferenza o la attiva e disattiva")
            .Produces<PreferenceRow>().Produces<ApiError>(StatusCodes.Status400BadRequest).Produces(StatusCodes.Status404NotFound);

        prof.MapDelete("/{id:long}/preferences/{prefId:long}", IResult (long id, long prefId, ServerContext ctx) =>
            ctx.Preferences.Delete(id, prefId) ? Results.NoContent() : Results.NotFound())
            .WithSummary("Toglie una preferenza").Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        prof.MapGet("/{id:long}/excluded-groups", IResult (long id, ServerContext ctx) =>
            ctx.Preferences.ExcludedGroups(id) is { } g ? Results.Ok(new GroupsBody(g)) : Results.NotFound())
            .WithSummary("Generi che il profilo non vuole mai tra le proposte").Produces<GroupsBody>().Produces(StatusCodes.Status404NotFound);

        prof.MapPut("/{id:long}/excluded-groups", IResult (long id, GroupsBody b, ServerContext ctx, NotifyHost notify) =>
        {
            if (!ctx.Preferences.SetExcludedGroups(id, b.Groups ?? [])) return Results.NotFound();
            notify.ProposalsChanged();
            return Results.Ok(new GroupsBody(ctx.Preferences.ExcludedGroups(id)!));
        })
            .WithSummary("Cambia i generi esclusi dalle proposte").Produces<GroupsBody>().Produces(StatusCodes.Status404NotFound);

        prof.MapGet("/{id:long}/proposals", IResult (long id, int? days, ServerContext ctx) =>
            ctx.Preferences.Proposals(id, ctx.Clock.GetUtcNow(), days ?? 7, ctx.Settings.GetInt("MaxParallel"), ctx.Settings.GetInt("BeforeMin"), ctx.Settings.GetInt("AfterMin")) is { } l
                ? Results.Ok(l) : Results.NotFound())
            .WithSummary("Proposte per te: un passaggio per opera, nei prossimi giorni (7 se non indicato, al massimo 14)")
            .Produces<List<Proposal>>().Produces(StatusCodes.Status404NotFound);

        prof.MapGet("/{id:long}/ignored", IResult (long id, ServerContext ctx) =>
            ctx.Preferences.Ignored(id) is { } l ? Results.Ok(l) : Results.NotFound())
            .WithSummary("Opere da non proporre più").Produces<List<IgnoredWork>>().Produces(StatusCodes.Status404NotFound);

        prof.MapPost("/{id:long}/ignored", IResult (long id, WorkRef b, ServerContext ctx) =>
            ctx.Preferences.Ignore(id, b.WorkId, ctx.Clock.GetUtcNow()) ? Results.NoContent() : Results.NotFound())
            .WithSummary("Non proporre più un'opera").Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        prof.MapDelete("/{id:long}/ignored", IResult (long id, string key, ServerContext ctx) =>
            ctx.Preferences.Unignore(id, key) ? Results.NoContent() : Results.NotFound())
            .WithSummary("Torna a proporre un'opera (chiave dell'opera)").Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        // ---------------------------------------------------------------- avvisi
        prof.MapGet("/{id:long}/alerts", IResult (long id, long? workId, ServerContext ctx) =>
            ctx.Alerts.List(id, workId, ctx.Clock.GetUtcNow()) is { } l ? Results.Ok(l) : Results.NotFound())
            .WithSummary("Avvisi del profilo (di un'opera sola con workId), con il loro stato")
            .Produces<List<AlertRow>>().Produces(StatusCodes.Status404NotFound);

        prof.MapPut("/{id:long}/alerts", IResult (long id, AlertBody b, ServerContext ctx) =>
        {
            string why = AlertStore.Validate(b);
            if (why.Length > 0) return Results.BadRequest(new ApiError(why));
            long? aid = ctx.Alerts.Save(id, b);
            if (aid == null) return Results.NotFound();
            return Results.Ok(ctx.Alerts.List(id, b.WorkId, ctx.Clock.GetUtcNow())!.First(a => a.Id == aid));
        })
            .WithSummary("Crea o modifica l'avviso di un'opera: in chiaro in TV (tv), nei miei abbonamenti (subscription), a noleggio o acquisto (rent_buy)")
            .Produces<AlertRow>().Produces<ApiError>(StatusCodes.Status400BadRequest).Produces(StatusCodes.Status404NotFound);

        prof.MapDelete("/{id:long}/alerts/{alertId:long}", IResult (long id, long alertId, ServerContext ctx) =>
            ctx.Alerts.Delete(id, alertId) ? Results.NoContent() : Results.NotFound())
            .WithSummary("Toglie un avviso").Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        // ---------------------------------------------------------------- notifiche
        prof.MapGet("/{id:long}/notifications", IResult (long id, ServerContext ctx) =>
            ctx.Notifications.List(id, hidden: NotifyPrefs.HiddenInApp(ctx.Settings, id)) is { } l ? Results.Ok(l) : Results.NotFound())
            .WithSummary("Ultime notifiche del profilo e della famiglia, con quante non sono lette")
            .Produces<NotificationList>().Produces(StatusCodes.Status404NotFound);

        prof.MapPost("/{id:long}/notifications/read", IResult (long id, ReadBody b, ServerContext ctx) =>
            ctx.Notifications.MarkRead(id, b.UpTo) ? Results.NoContent() : Results.NotFound())
            .WithSummary("Segna come lette le notifiche fino a quella indicata").Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        // quali notifiche arrivano e dove, per tipo e canale di notifica (26/11/2026)
        prof.MapGet("/{id:long}/notification-prefs", IResult (long id, ServerContext ctx) =>
            ctx.Profiles.Get(id) is null ? Results.NotFound() : Results.Ok(NotifyPrefs.Load(ctx.Settings, id)))
            .WithSummary("Per ogni tipo di notifica (recording, recording_problem, series, alert, proposals, library, system) se arriva nell'app e su Telegram")
            .Produces<List<NotifyPref>>().Produces(StatusCodes.Status404NotFound);

        prof.MapPut("/{id:long}/notification-prefs", IResult (long id, List<NotifyPref> b, ServerContext ctx) =>
        {
            if (ctx.Profiles.Get(id) is null) return Results.NotFound();
            if (b.Any(p => !NotifyPrefs.Kinds.Contains(p.Kind)))
                return Results.BadRequest(new ApiError("tipi: " + string.Join(", ", NotifyPrefs.Kinds)));
            return Results.Ok(NotifyPrefs.Save(ctx.Settings, id, b));
        })
            .WithSummary("Sceglie per ogni tipo di notifica se arriva nell'app e su Telegram (avvisi e problemi delle registrazioni restano sempre nell'app)")
            .Produces<List<NotifyPref>>().Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status400BadRequest);

        // ---------------------------------------------------------------- abbonamenti
        prof.MapGet("/{id:long}/subscriptions", IResult (long id, ServerContext ctx) =>
            ctx.Subscriptions.OfProfile(id) is { } s ? Results.Ok(s) : Results.NotFound())
            .WithSummary("Abbonamenti del profilo: ereditati dalla famiglia o suoi").Produces<ProfileSubscriptions>().Produces(StatusCodes.Status404NotFound);

        prof.MapPut("/{id:long}/subscriptions", IResult (long id, ProfileSubscriptionsBody b, ServerContext ctx) =>
            ctx.Subscriptions.SetProfile(id, b.Inherits, b.Services) ? Results.Ok(ctx.Subscriptions.OfProfile(id)) : Results.NotFound())
            .WithSummary("Eredita gli abbonamenti della famiglia o tiene una scelta sua").Produces<ProfileSubscriptions>().Produces(StatusCodes.Status404NotFound);

        var sub = api.MapGroup("/subscriptions").WithTags("Preferenze");
        sub.MapGet("", (ServerContext ctx) => new FamilySubscriptions(ctx.Subscriptions.Family(), ctx.Subscriptions.Known()))
            .WithSummary("Abbonamenti della famiglia e piattaforme che si possono scegliere");
        sub.MapPut("", (ServicesBody b, ServerContext ctx) =>
        {
            ctx.Subscriptions.SetFamily(b.Services ?? []);
            return new FamilySubscriptions(ctx.Subscriptions.Family(), ctx.Subscriptions.Known());
        })
            .WithSummary("Cambia gli abbonamenti della famiglia (valgono per i profili che li ereditano)");

        // piattaforme con logo e ordine di rilievo (TMDB, riletto ogni 7 giorni): servono alle icone e a ordinare gli abbonamenti
        api.MapGet("/platforms", async (ServerContext ctx, CancellationToken ct) =>
        {
            var now = ctx.Clock.GetUtcNow();
            string key = ctx.Settings.Get("TmdbKey");
            if (key.Length > 0 && ctx.Platforms.Stale(now))
            {
                var job = ctx.Platforms.RefreshAsync(new DoveLoFanno.Ratings.TmdbClient(ctx.Http, key), now, CancellationToken.None);
                try { await Task.WhenAny(job, Task.Delay(TimeSpan.FromSeconds(6), ct)); } catch (TaskCanceledException) { }
            }
            return ctx.Platforms.All(ctx.Subscriptions.Known());
        })
            .WithTags("Preferenze")
            .WithSummary("Piattaforme in Italia dalla più diffusa, con logo, gruppo (i canali dentro Prime Video stanno sotto Prime Video) e nome breve");

        api.MapGet("/guide/genres", (ServerContext ctx) => ctx.Preferences.SubGenres(ctx.Clock.GetUtcNow()))
            .WithTags("Guida").WithSummary("Sottogeneri presenti nella guida da adesso in poi (almeno 3 programmi)");

        // ---------------------------------------------------------------- impostazioni generali e notifiche
        var set = api.MapGroup("/settings").WithTags("Impostazioni");
        set.MapGet("/general", (ServerContext ctx) => General(ctx))
            .WithSummary("Margini e formato predefiniti, limiti, primo avvio fatto, cartella e spazio libero delle registrazioni");
        set.MapPut("/general", IResult (GeneralSettingsPatch b, ServerContext ctx) =>
        {
            if (b.BeforeMin is < 0 or > 60 || b.AfterMin is < 0 or > 120) return Results.BadRequest(new ApiError("margini: da 0 a 60 minuti prima, da 0 a 120 dopo"));
            if (b.Format is not (null or "mp4" or "mp3")) return Results.BadRequest(new ApiError("formato: mp4 o mp3"));
            if (b.MaxParallel is < 0 or > 20) return Results.BadRequest(new ApiError("registrazioni contemporanee: da 0 (nessun limite) a 20"));
            if (b.MinFreeGb is < 0 or > 10000) return Results.BadRequest(new ApiError("spazio minimo non valido"));
            // più regioni (24/11/2026, Antonio): elenco separato da virgole, vuoto = nessuna; una sola resta valida come prima
            string[] regs = (b.Region ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (regs.FirstOrDefault(r => !DoveLoFanno.Sources.ChannelInfo.RegionNames.Contains(r)) is string bad)
                return Results.BadRequest(new ApiError($"regione sconosciuta: {bad}"));
            if (b.Region != null)
                ctx.Settings.Set("Region", string.Join(",", DoveLoFanno.Sources.ChannelInfo.RegionNames.Where(regs.Contains)));
            if (b.BeforeMin is int bm) ctx.Settings.Set("BeforeMin", bm.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (b.AfterMin is int am) ctx.Settings.Set("AfterMin", am.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (b.Format is string f) ctx.Settings.Set("Format", f);
            if (b.MaxParallel is int mp) ctx.Settings.Set("MaxParallel", mp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (b.MinFreeGb is int mf) ctx.Settings.Set("MinFreeGB", mf.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (b.SetupDone is bool sd) ctx.Settings.Set("SetupDone", sd ? "1" : "0");
            // versione delle avvertenze accettate al primo avvio (24/11/2026)
            if (b.TermsAccepted is int ta and > 0) ctx.Settings.Set("TermsAccepted", ta.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return Results.Ok(General(ctx));
        })
            .WithSummary("Cambia margini, formato, limiti, regione della famiglia o segna fatto il primo avvio")
            .Produces<GeneralSettings>().Produces<ApiError>(StatusCodes.Status400BadRequest);

        set.MapGet("/notifications", async (ServerContext ctx, ILogger<NotifyHost> log, CancellationToken ct) =>
        {
            // collegamenti fatti prima del 24/11/2026: il nome del bot si legge una volta da Telegram
            string token = ctx.Settings.Get("TelegramToken");
            if (token.Length > 0 && ctx.Settings.Get("TelegramBot").Length == 0)
                try { ctx.Settings.Set("TelegramBot", await Telegram.BotNameAsync(ctx.Http, token, ct)); }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
            // e quelli fatti prima del 09/12/2026 prendono logo e descrizioni del bot
            if (token.Length > 0 && ctx.Settings.Get("TelegramDressed") != "1") Telegram.DressInBackground(ctx, token, log);
            return NotificationInfo(ctx);
        })
            .WithSummary("Telegram (solo se è configurato, mai il token) e orari di silenzio");
        set.MapPut("/notifications", async Task<IResult> (NotificationSettingsPatch b, ServerContext ctx, ILogger<NotifyHost> log, CancellationToken ct) =>
        {
            foreach (string? t in new[] { b.QuietFrom, b.QuietTo })
                if (t is { Length: > 0 } && !TimeOnly.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out _))
                    return Results.BadRequest(new ApiError("orari di silenzio nel formato 23:00"));
            if (b.ClearTelegram == true) { ctx.Settings.Set("TelegramToken", ""); ctx.Settings.Set("TelegramChat", ""); ctx.Settings.Set("TelegramBot", ""); ctx.Settings.Set("TelegramDressed", ""); TelegramQueue.Clear(ctx.Settings); }
            else if (!string.IsNullOrWhiteSpace(b.TelegramToken) || !string.IsNullOrWhiteSpace(b.TelegramChat))
            {
                string token = string.IsNullOrWhiteSpace(b.TelegramToken) ? ctx.Settings.Get("TelegramToken") : b.TelegramToken.Trim();
                string chat = string.IsNullOrWhiteSpace(b.TelegramChat) ? ctx.Settings.Get("TelegramChat") : b.TelegramChat.Trim();
                if (token.Length == 0 || chat.Length == 0) return Results.BadRequest(new ApiError("servono il token del bot e la chat"));
                try { await Telegram.SendAsync(ctx.Http, token, chat, "DoveLoFanno è collegato: qui arriveranno avvisi e registrazioni.", ct); }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    return Results.BadRequest(new ApiError("Telegram non ha accettato il messaggio di prova: controlla token e chat (" + ex.Message + ")"));
                }
                string bot = "";
                try { bot = await Telegram.BotNameAsync(ctx.Http, token, ct); }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
                ctx.Settings.Set("TelegramToken", token);
                ctx.Settings.Set("TelegramChat", chat);
                ctx.Settings.Set("TelegramBot", bot);
                ctx.Settings.Set("TelegramDressed", "");
                Telegram.DressInBackground(ctx, token, log);   // logo e descrizioni del bot (09/12/2026)
            }
            if (b.QuietFrom != null) ctx.Settings.Set("QuietFrom", b.QuietFrom.Trim());
            if (b.QuietTo != null) ctx.Settings.Set("QuietTo", b.QuietTo.Trim());
            return Results.Ok(NotificationInfo(ctx));
        })
            .WithSummary("Collega Telegram (manda un messaggio di prova prima di salvare) o lo scollega; orari di silenzio")
            .Produces<NotificationSettings>().Produces<ApiError>(StatusCodes.Status400BadRequest);
        // pulsante «Metti il logo sul bot» (09/12/2026, Antonio): sostituisce anche una foto già messa in BotFather
        set.MapPost("/notifications/bot-photo", async Task<IResult> (ServerContext ctx, ILogger<NotifyHost> log, CancellationToken ct) =>
        {
            string token = ctx.Settings.Get("TelegramToken");
            if (token.Length == 0) return Results.Conflict(new ApiError("Telegram non è collegato"));
            try
            {
                await Telegram.SetLogoAsync(ctx.Http, token, ct);
                return Results.NoContent();
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                log.LogWarning("Bot Telegram: logo non messo: {Error}", ex.Message);
                string why = ex is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized }
                    ? "Telegram non riconosce il token del bot: ricollegalo con il token giusto"
                    : ex is TaskCanceledException ? "Telegram non risponde: riprova tra poco"
                    : "Telegram non ha accettato il logo (" + ex.Message + ")";
                return Results.Json(new ApiError(why), statusCode: StatusCodes.Status502BadGateway);
            }
        })
            .WithSummary("Mette il logo di DoveLoFanno come foto del bot Telegram, anche al posto di una foto già presente")
            .Produces(StatusCodes.Status204NoContent).Produces<ApiError>(StatusCodes.Status409Conflict).Produces<ApiError>(StatusCodes.Status502BadGateway);

        // ---------------------------------------------------------------- anteprima live
        api.MapGet("/channels/{id:long}/preview", async Task<IResult> (long id, ServerContext ctx, PreviewService preview, HttpContext http, CancellationToken ct) =>
        {
            if (!ctx.Sources.Channels().Any(c => c.Id == id)) return Results.NotFound();
            var (jpeg, why) = await preview.GetAsync(id, ct);
            if (jpeg == null) return Results.Json(new ApiError(why), statusCode: StatusCodes.Status503ServiceUnavailable);
            http.Response.Headers.CacheControl = "no-store";
            return Results.File(jpeg, "image/jpeg");
        })
            .WithTags("Canali").WithSummary("Anteprima live muta: l'ultimo fotogramma JPEG del canale (uno al secondo finché qualcuno lo chiede)")
            .Produces(StatusCodes.Status200OK, contentType: "image/jpeg").Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status503ServiceUnavailable);
    }

    static GeneralSettings General(ServerContext ctx)
    {
        // spazio libero = quello del disco più pieno tra quelli delle registrazioni (prima la radice del percorso, che in
        // WSL e Docker è «/» e non il disco montato: 01/12/2026)
        var disks = Disks(ctx.RecordingsDir);
        double? free = disks.Count > 0 ? disks.Min(d => d.FreeGb) : null;
        return new GeneralSettings(ctx.Settings.GetInt("BeforeMin"), ctx.Settings.GetInt("AfterMin"), ctx.Settings.Get("Format"),
            ctx.Settings.GetInt("MaxParallel"), ctx.Settings.GetInt("MinFreeGB"), ctx.Settings.Get("SetupDone") == "1", ctx.RecordingsDir, free,
            ctx.Settings.Get("Region"), DoveLoFanno.Sources.ChannelInfo.RegionNames, ctx.Settings.GetInt("TermsAccepted"), disks);
    }

    /// <summary>
    /// Spazio dei dischi delle registrazioni: per ogni cartella di LibraryLayout il punto di montaggio più lungo che la
    /// contiene (in Docker o su Linux «Film» può essere un disco a parte), cartelle sullo stesso disco insieme.
    /// </summary>
    public static List<DiskSpace> Disks(string root)
    {
        DriveInfo[] drives;
        try { drives = DriveInfo.GetDrives(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { drives = []; }
        var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        static string Slash(string s) => s.EndsWith(Path.DirectorySeparatorChar) ? s : s + Path.DirectorySeparatorChar;
        string Real(string path)
        {
            try
            {
                var di = new DirectoryInfo(path);
                if (!di.Exists) return Path.GetFullPath(root);
                return di.ResolveLinkTarget(true)?.FullName ?? di.FullName;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return Path.GetFullPath(root); }
        }
        var found = new List<(string Drive, string Folder, double Free, double Total)>();
        foreach (string f in new[] { DoveLoFanno.Recording.LibraryLayout.Films, DoveLoFanno.Recording.LibraryLayout.Series,
                                     DoveLoFanno.Recording.LibraryLayout.Programmes, DoveLoFanno.Recording.LibraryLayout.Audio })
        {
            string p = Slash(Real(Path.Combine(root, f)));
            foreach (var d in drives.Where(d => p.StartsWith(Slash(d.Name), cmp)).OrderByDescending(d => d.Name.Length))
            {
                try
                {
                    if (!d.IsReady || d.TotalSize <= 0) continue;
                    found.Add((d.Name, f, Math.Round(d.AvailableFreeSpace / 1e9, 1), Math.Round(d.TotalSize / 1e9, 1)));
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        return [.. found.GroupBy(x => x.Drive).Select(g => new DiskSpace([.. g.Select(x => x.Folder)], g.First().Free, g.First().Total))];
    }

    static NotificationSettings NotificationInfo(ServerContext ctx) =>
        new(ctx.Settings.Get("TelegramToken").Length > 0 && ctx.Settings.Get("TelegramChat").Length > 0, ctx.Settings.Get("TelegramChat"),
            ctx.Settings.Get("QuietFrom"), ctx.Settings.Get("QuietTo"), ctx.Settings.Get("TelegramBot"), TelegramQueue.Count(ctx.Settings),
            HomeAddress.Get(ctx.Settings));
}
