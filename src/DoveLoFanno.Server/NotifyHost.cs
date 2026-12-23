using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Json;
using DoveLoFanno.Data;
using DoveLoFanno.Sources;

namespace DoveLoFanno.Server;

/// <summary>
/// Avvisi e notifiche: ogni minuto controlla gli avvisi (e programma le registrazioni automatiche), ogni ora le proposte
/// nuove di ogni profilo, una volta al giorno le piattaforme delle opere con un avviso su abbonamenti o noleggio. Le
/// registrazioni finite diventano notifiche per tutta la famiglia. Le notifiche si inoltrano anche su Telegram, se
/// configurato; negli orari di silenzio restano in coda e partono tutte insieme quando il silenzio finisce.
/// </summary>
public sealed class NotifyHost(ServerContext ctx, ILogger<NotifyHost> log) : BackgroundService
{
    DateTimeOffset lastProposals = DateTimeOffset.MinValue;
    DateTimeOffset lastOnline = DateTimeOffset.MinValue;
    DateTimeOffset lastSeries = DateTimeOffset.MinValue;
    DateTimeOffset lastSpace = DateTimeOffset.MinValue;

    /// <summary>«Registra la serie»: le puntate nuove che la guida riporta si programmano da sole, con una notifica.</summary>
    void RunSeries(DateTimeOffset now)
    {
        foreach (var c in ctx.Series.CheckAll(now, SeriesApi.Defaults(ctx)))
        {
            var first = c.Episodes.Where(e => e.Status == "scheduled").Select(e => e.Programme).OrderBy(p => p.Start).First();
            string text = c.NewlyScheduled == 1
                ? $"{first.Start.ToLocalTime().ToString("ddd d MMM HH:mm", CultureInfo.GetCultureInfo("it-IT"))} su {first.ChannelName}"
                : $"{c.NewlyScheduled} puntate nuove, la prima {first.Start.ToLocalTime().ToString("ddd d MMM HH:mm", CultureInfo.GetCultureInfo("it-IT"))}";
            ctx.Notifications.Add(c.Rule.ProfileId, "series", $"Serie: «{c.Rule.Title}» programmata", text, "/registrazioni", now, first.WorkId);
            log.LogInformation("Serie {Title}: {Count} puntate programmate", c.Rule.Title, c.NewlyScheduled);
        }
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        ctx.Scheduler.Finished += OnFinished;
        ctx.Notifications.Added += (n, work) => _ = ForwardAsync(n, work);
        foreach (string note in ctx.ConvertedPreferences) log.LogWarning("Preferenza convertita in lista dinamica: {Note}", note);
        if (ctx.MergedChannels > 0) log.LogWarning("Canali doppi uniti all'avvio: {Count}", ctx.MergedChannels);
        try { await Task.Delay(TimeSpan.FromSeconds(20), ctx.Clock, ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            var now = ctx.Clock.GetUtcNow();
            try { RunAlerts(now); }
            catch (Exception ex) { log.LogError(ex, "Errore nel controllo degli avvisi"); }
            try { await FlushTelegramAsync(); }      // fine del silenzio o Telegram di nuovo raggiungibile
            catch (Exception ex) { log.LogError(ex, "Errore nell'invio della coda Telegram"); }
            if (now - lastProposals > TimeSpan.FromHours(1))
            {
                lastProposals = now;
                try { await RunProposalsAsync(now, ct); }
                catch (Exception ex) { log.LogError(ex, "Errore nel calcolo delle proposte"); }
                // profilo dei gusti (08/12/2026): consigliati TMDB dei titoli amati, poi le scelte migliori in TV
                try { await TasteApi.RefreshRecsAsync(ctx, now, 20, ct); }
                catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning("Consigliati TMDB non aggiornati: {Error}", ex.Message); }
                try { RunForYou(now); }
                catch (Exception ex) { log.LogError(ex, "Errore nel calcolo di Scelti per te"); }
            }
            if (now - lastSeries > TimeSpan.FromMinutes(30))
            {
                lastSeries = now;
                try { RunSeries(now); }
                catch (Exception ex) { log.LogError(ex, "Errore nel controllo delle serie"); }
            }
            if (now - lastSpace > TimeSpan.FromMinutes(10))
            {
                lastSpace = now;
                try { RunSpace(now); }
                catch (Exception ex) { log.LogError(ex, "Errore nel controllo dello spazio su disco"); }
            }
            if (now - lastOnline > TimeSpan.FromHours(6))
            {
                lastOnline = now;
                try { await RefreshOnlineAsync(now, ct); }
                catch (Exception ex) when (ex is not OperationCanceledException) { log.LogWarning("Piattaforme non aggiornate: {Error}", ex.Message); }
            }
            try { await Task.Delay(TimeSpan.FromMinutes(1), ctx.Clock, ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    /// <summary>Ricalcolo delle proposte al prossimo giro (preferenze cambiate).</summary>
    public void ProposalsChanged() => lastProposals = DateTimeOffset.MinValue;

    void OnFinished(long id, Recording.RecordingOutcome o)
    {
        var r = ctx.Recordings.Get(id);
        string title = r?.Title ?? "Registrazione";
        var now = ctx.Clock.GetUtcNow();
        long? work = r?.WorkId;
        // fine registrazione: solo a chi l'ha programmata (Antonio, 01/12/2026); senza profilo noto a tutta la famiglia
        long? who = ctx.Recordings.ProfileOf(id);
        switch (o.State)
        {
            case "completed":
                ctx.Notifications.Add(who, "recording", $"Registrata: «{title}»", o.MergeFailed ? "Unione in MP4 non riuscita: restano gli spezzoni" : r?.ChannelName ?? "", "/registrazioni", now, work);
                break;
            case "incomplete":
                ctx.Notifications.Add(who, "recording_problem", $"Registrazione incompleta: «{title}»",
                    o.DiskFull ? $"Disco pieno: si è fermata prima della fine, mancano {o.LostMinutes} minuti. Libera spazio da Registrazioni › Spazio su disco" : $"Mancano {o.LostMinutes} minuti",
                    o.DiskFull ? "/spazio" : "/registrazioni", now, work);
                break;
            case "stopped":
                break;   // fermata a mano: chi l'ha fermata lo sa già
            default:
                ctx.Notifications.Add(who, "recording_problem", $"Registrazione non riuscita: «{title}»",
                    o.DiskFull ? "Il disco è pieno: libera spazio da Registrazioni › Spazio su disco" : "Il motivo è nell'elenco delle registrazioni",
                    o.DiskFull ? "/spazio" : "/registrazioni", now, work);
                break;
        }
    }

    /// <summary>
    /// Spazio su disco quasi finito (10/12/2026, richiesta di Antonio): meno di LowSpaceGB liberi o registrazioni in programma
    /// che non ci stanno. Una notifica ai profili adulti (che possono cancellare) al massimo una volta al giorno; quando lo
    /// spazio torna sufficiente si azzera, così la volta dopo si avvisa subito. Tipo «disk», disattivabile in Preferenze.
    /// </summary>
    void RunSpace(DateTimeOffset now)
    {
        var s = SpaceApi.Status(ctx);
        if (!s.Alert)
        {
            if (ctx.Settings.Get("SpaceNotifiedAt").Length > 0) ctx.Settings.Set("SpaceNotifiedAt", "");
            return;
        }
        if (long.TryParse(ctx.Settings.Get("SpaceNotifiedAt"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long last)
            && now - DateTimeOffset.FromUnixTimeSeconds(last) < TimeSpan.FromDays(1)) return;
        ctx.Settings.Set("SpaceNotifiedAt", now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        var (title, text) = SpaceText(ctx, s);
        foreach (var p in ctx.Profiles.List().Where(p => !p.IsChild))
            ctx.Notifications.Add(p.Id, "disk", title, text, "/spazio", now);
        log.LogWarning("Spazio su disco: {Title} ({Text})", title, text);
    }

    /// <summary>Titolo e testo della notifica di spazio su disco.</summary>
    public static (string Title, string Text) SpaceText(ServerContext ctx, SpaceStatus s)
    {
        string free = SpaceApi.Gb(s.FreeGb ?? 0);
        if (s.RunsOutAt is DateTimeOffset end)
            return ("Le registrazioni in programma non ci stanno",
                $"Liberi {free}: lo spazio finisce {SpaceApi.When(ctx, end)}" + (s.RunsOutTitle.Length > 0 ? $" durante «{s.RunsOutTitle}»" : "") +
                " e da lì la registrazione si interrompe. Cancella qualche registrazione già vista");
        return ("Spazio su disco quasi finito",
            $"Restano {free}, circa {s.HoursLeft.ToString("0.#", CultureInfo.GetCultureInfo("it-IT"))} ore di registrazione. Cancella qualche registrazione già vista");
    }

    void RunAlerts(DateTimeOffset now)
    {
        var fired = ctx.Alerts.Check(now, ctx.Clock.LocalTimeZone, (p, profileId) =>
        {
            if (p.ChannelId is not long ch) return null;
            int before = ctx.Settings.GetInt("BeforeMin"), after = ctx.Settings.GetInt("AfterMin");
            if (p.Stop.AddMinutes(after) <= now) return null;
            return ctx.Recordings.Schedule(ch, SeriesStore.RecordingTitle(p), p.Start, p.Stop, before, after, ctx.Settings.Get("Format"), now, p.WorkId, profileId, p.Id);
        });
        foreach (var f in fired)
        {
            ctx.Notifications.Add(f.ProfileId, "alert", f.Title, f.Text, f.Link, now, f.WorkId);
            log.LogInformation("Avviso: {Title} ({Text})", f.Title, f.Text);
        }
    }

    /// <summary>
    /// Proposte (19/11/2026): per le liste dinamiche che il profilo ha nella pagina principale, i titoli nuovi che passano
    /// in TV nei prossimi 2 giorni (la stessa ricerca della pagina Cerca, solo tra le opere note, senza «Non proporre più»).
    /// Dal 26/11/2026 (richiesta di Antonio) una notifica per titolo, con locandina e dati del film (ProposalText); oltre
    /// MaxProposals titoli nello stesso giro, gli altri in una notifica sola con i nomi.
    /// Dall'08/12/2026 un'opera si propone una volta sola, non a ogni replica (PreferenceStore.TakeNewWorks).
    /// </summary>
    async Task RunProposalsAsync(DateTimeOffset now, CancellationToken ct)
    {
        foreach (var g in ctx.Lists.HomeDynamic().GroupBy(x => x.ProfileId))
        {
            if (ctx.Profiles.Get(g.Key) == null) continue;
            var found = new Dictionary<long, SearchHit>();         // opera -> risultato (una proposta per opera, non per passaggio)
            foreach (var l in g)
            {
                var r = await SearchApi.RunAsync(ctx, (l.Query.Q ?? "").Trim(), l.Query.ToFilter(), g.Key, 400, dropExcluded: true, useTmdb: false, ct);
                foreach (var h in r.Hits.Where(h => h.WorkId != null && h.NextAiring is { } t && t > now && t < now.AddDays(2)))
                    found.TryAdd(h.WorkId!.Value, h);
            }
            var fresh = ctx.Preferences.TakeNewWorks(g.Key, found.Keys, now);
            if (fresh.Count == 0) continue;
            var hits = fresh.Select(id => found[id]).OrderBy(h => h.NextAiring).ToList();
            foreach (var h in hits.Take(MaxProposals))
                ctx.Notifications.Add(g.Key, "proposals", $"Proposta per te: «{h.Title}»", ProposalText(h, now, ctx.Clock.LocalTimeZone), $"/opera/{h.WorkId}", now, h.WorkId);
            if (hits.Count > MaxProposals)
            {
                var rest = hits.Skip(MaxProposals).Select(h => h.Title).ToList();
                string names = string.Join(", ", rest.Take(5)) + (rest.Count > 5 ? $" e altri {rest.Count - 5}" : "");
                ctx.Notifications.Add(g.Key, "proposals", rest.Count == 1 ? "Un'altra proposta per te" : $"Altre {rest.Count} proposte per te", names, "/", now);
            }
        }
    }

    /// <summary>Proposte con la loro notifica e la loro locandina in un giro; le altre vanno in una notifica con i nomi.</summary>
    public const int MaxProposals = 5;

    /// <summary>«Scelti per te» notificati al giorno per profilo, e quanto devono essere adatti (0-100).</summary>
    public const int MaxForYouPerDay = 3, ForYouMinMatch = 75;
    const string ForYouTitle = "Scelto per te: ";

    /// <summary>
    /// «Scelti per te» (08/12/2026, scelta di Antonio: notifiche sopra una soglia): i titoli più adatti al profilo (almeno
    /// <see cref="ForYouMinMatch"/>, non quelli «fuori dal solito») che passano in TV nei prossimi 2 giorni, al massimo
    /// <see cref="MaxForYouPerDay"/> al giorno e 2 dello stesso genere, una volta per opera come le proposte delle liste.
    /// Si spengono con il tipo «Proposte» in Preferenze › Notifiche.
    /// </summary>
    void RunForYou(DateTimeOffset now)
    {
        foreach (var p in ctx.Profiles.List())
        {
            int left = MaxForYouPerDay - ctx.Notifications.Count(p.Id, "proposals", ForYouTitle, now.AddDays(-1));
            if (left <= 0) continue;
            var r = TasteApi.ForYou(ctx, p.Id, 60, now);
            if (r == null || r.ColdStart) continue;
            var perGenre = new Dictionary<string, int>();
            var best = new List<ForYouItem>();
            foreach (var x in r.Items.Where(x => !x.Explore && x.Match >= ForYouMinMatch && x.Hit.NextAiring is { } t && t > now && t < now.AddDays(2)))
            {
                string g = (x.Hit.Genres ?? []).FirstOrDefault() ?? x.Hit.Kind;
                if (perGenre.GetValueOrDefault(g) >= 2) continue;
                perGenre[g] = perGenre.GetValueOrDefault(g) + 1;
                best.Add(x);
            }
            // uno alla volta: si segna come proposto solo quello che si notifica davvero
            foreach (var x in best)
            {
                if (left == 0) break;
                if (ctx.Preferences.TakeNewWorks(p.Id, [x.Hit.WorkId!.Value], now, silentFirst: false).Count == 0) continue;
                left--;
                ctx.Notifications.Add(p.Id, "proposals", ForYouTitle + $"«{x.Hit.Title}»", x.Reason + "\n" + ProposalText(x.Hit, now, ctx.Clock.LocalTimeZone),
                    $"/opera/{x.Hit.WorkId}", now, x.Hit.WorkId);
                log.LogInformation("Scelto per te ({Profile}): {Title} ({Match})", p.Name, x.Hit.Title, x.Match);
            }
        }
    }

    static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");

    /// <summary>
    /// Testo di una proposta (26/11/2026): «★ 8,1 IMDb · 1994 · Drammatico, Crime · USA», poi regia e al massimo tre
    /// attori, poi quando e dove passa («Stasera alle 21:10 su Iris»).
    /// </summary>
    public static string ProposalText(SearchHit h, DateTimeOffset now, TimeZoneInfo zone)
    {
        var facts = new List<string>();
        if (h.Rating is double r) facts.Add($"★ {r.ToString("0.0", It)}{(h.RatingSource.Length > 0 ? " " + h.RatingSource : "")}");
        if (h.Year > 0) facts.Add(h.Year.ToString(CultureInfo.InvariantCulture));
        if (h.Genres is { Count: > 0 } gs) facts.Add(string.Join(", ", gs.Take(2)));
        if (h.Country.Length > 0) facts.Add(h.Country);
        var lines = new List<string>();
        if (facts.Count > 0) lines.Add(string.Join(" · ", facts));
        string credits = string.Join(" · ", h.Credits.Split(" · ", StringSplitOptions.RemoveEmptyEntries).Select(part =>
            part.StartsWith("Con ", StringComparison.Ordinal) ? "Con " + string.Join(", ", part[4..].Split(", ").Take(3)) : part));
        if (credits.Length > 0) lines.Add(credits);
        if (h.NextAiring is { } t)
        {
            var local = TimeZoneInfo.ConvertTime(t, zone);
            var today = TimeZoneInfo.ConvertTime(now, zone).Date;
            string when = local.Date == today ? (local.Hour >= 18 ? "Stasera" : "Oggi")
                : local.Date == today.AddDays(1) ? "Domani"
                : local.ToString("dddd d MMMM", It);
            when = char.ToUpper(when[0], It) + when[1..];
            lines.Add($"{when} alle {local:HH:mm}{(h.NextChannel.Length > 0 ? " su " + h.NextChannel : "")}");
        }
        return string.Join('\n', lines);
    }

    /// <summary>Piattaforme (JustWatch tramite TMDB) delle opere con un avviso su abbonamenti o noleggio, una volta al giorno.</summary>
    async Task RefreshOnlineAsync(DateTimeOffset now, CancellationToken ct)
    {
        string key = ctx.Settings.Get("TmdbKey");
        if (key.Length == 0) return;
        var tmdb = new Ratings.TmdbClient(ctx.Http, key);
        foreach (long id in ctx.Alerts.WorksToWatchOnline())
        {
            if (ctx.Works.DetailsToRefresh(id, now) is not { } t) continue;
            try { ctx.Works.SaveDetails(id, t.Kind == "tv" ? await tmdb.TvDetailsAsync((int)t.TmdbId, ct) : await tmdb.MovieDetailsAsync((int)t.TmdbId, ct), now); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or Ratings.TmdbKeyException or System.Text.Json.JsonException && !ct.IsCancellationRequested)
            {
                log.LogWarning("Dettagli TMDB dell'opera {Id} non aggiornati: {Error}", id, ex.Message);
            }
        }
    }

    /// <summary>
    /// Inoltro su Telegram. Negli orari di silenzio (o con Telegram irraggiungibile) il messaggio va in coda
    /// (TelegramQueue) e parte con gli altri appena il silenzio finisce: 24/11/2026, richiesta di Antonio.
    /// Dal 10/12/2026 ogni profilo ha il suo bot, la sua coda e il suo silenzio: una notifica di un profilo va al suo bot,
    /// una della famiglia al bot di ogni profilo che la vuole.
    /// </summary>
    async Task ForwardAsync(NotificationRow n, long? workId)
    {
        var to = Recipients(n);
        if (to.Count == 0) return;
        string text = n.Title + (n.Text.Length > 0 ? "\n" + n.Text : "");
        // 25/11/2026: locandina dell'opera e link alla sua scheda (o alla pagina della notifica) nella rete di casa
        string photo = "", path = n.Link;
        long? work = workId;
        try
        {
            if (workId is long w && ctx.Works.PosterOf(w) is { } p) { photo = p.Poster; path = $"/opera/{p.WorkId}"; work = p.WorkId; }
        }
        catch (Exception ex) { log.LogWarning("Locandina per Telegram non trovata: {Error}", ex.Message); }
        string home = HomeAddress.Get(ctx.Settings);
        string link = home.Length > 0 && path.StartsWith('/') ? home + path : "";
        var now = ctx.Clock.GetUtcNow();
        foreach (long profile in to)
        {
            // 10/12/2026: «Registra» sotto proposte e avvisi, se l'opera passa su un canale che il profilo vede
            long? decide = work is long rw && n.ProfileId == profile && TelegramQueue.DecideKinds.Contains(n.Kind) ? rw : null;
            long? record = decide is long d ? RecordButton(profile, d, now) : null;
            TelegramQueue.Add(ctx.Settings, profile, [new QueuedMessage(n.CreatedAt, text, photo, link, record, n.Kind, decide)]);
        }
        foreach (long profile in to) await FlushTelegramAsync(profile);
    }

    /// <summary>
    /// L'opera per il pulsante «Registra» (10/12/2026), se ha un passaggio futuro su un canale che il profilo vede e non è
    /// già in programma; null = niente pulsante. Si ricalcola anche all'invio della coda: di notte il passaggio può essere
    /// passato o qualcuno può averlo già programmato (14/12/2026).
    /// </summary>
    long? RecordButton(long profile, long work, DateTimeOffset now)
    {
        try { return ctx.Alerts.NextRecordable(profile, work, now) is { Scheduled: false } ? work : null; }
        catch (Exception ex) { log.LogWarning("Passaggi per il pulsante Registra non letti: {Error}", ex.Message); return null; }
    }

    /// <summary>
    /// A chi va una notifica su Telegram (26/11/2026, dal 10/12/2026 con un bot per profilo): una di un profilo al suo bot,
    /// se la vuole lì; una della famiglia (registrazioni senza profilo) al bot di ogni profilo che la vuole.
    /// </summary>
    List<long> Recipients(NotificationRow n)
    {
        var linked = TelegramAccounts.All(ctx.Settings, ctx.Profiles.List()).Where(a => a.Linked).Select(a => a.ProfileId);
        return [.. linked.Where(p => (n.ProfileId == null || n.ProfileId == p) && NotifyPrefs.Telegram(ctx.Settings, p, n.Kind))];
    }

    static readonly ConcurrentDictionary<long, SemaphoreSlim> flushing = new();

    /// <summary>Manda le code di tutti i profili collegati (giro di 1 minuto: fine del silenzio, Telegram di nuovo raggiungibile).</summary>
    async Task FlushTelegramAsync()
    {
        foreach (var a in TelegramAccounts.All(ctx.Settings, ctx.Profiles.List()).Where(a => a.Linked))
            await FlushTelegramAsync(a.ProfileId);
    }

    /// <summary>
    /// Manda la coda del profilo, se non è il suo silenzio; se Telegram non risponde rimette in coda quello che non è partito.
    /// Un messaggio solo parte com'è. Più messaggi (14/12/2026, richiesta di Antonio): prima un elenco di testo con le
    /// notifiche di servizio (registrazioni, disco, sistema…), poi proposte e avvisi uno per uno, con locandina e
    /// «Registra» ricalcolato adesso, come se arrivassero in quel momento (TelegramQueue.Plan).
    /// </summary>
    async Task FlushTelegramAsync(long profile)
    {
        var a = TelegramAccounts.Get(ctx.Settings, profile);
        if (!a.Linked || QuietHours.Now(ctx.Settings, profile, ctx.Clock.GetLocalNow())) return;
        var gate = flushing.GetOrAdd(profile, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(0)) return;    // un invio è già in corso: il prossimo giro prende il resto
        try
        {
            var items = TelegramQueue.TakeAll(ctx.Settings, profile);
            if (items.Count == 0) return;
            var plan = items.Count == 1 ? new QueuePlan([], items) : TelegramQueue.Plan(items);
            var unsent = plan.Summary.Concat(plan.Rich).ToList();
            try
            {
                if (plan.Summary.Count > 0)
                {
                    await Telegram.SendAsync(ctx.Http, a.Token, a.Chat, TelegramQueue.Format(plan.Summary, ctx.Clock.LocalTimeZone, plan.Rich.Count), CancellationToken.None);
                    unsent.RemoveAll(plan.Summary.Contains);
                }
                foreach (var m in plan.Rich)
                {
                    if (unsent.Count < plan.Summary.Count + plan.Rich.Count)       // non è il primo messaggio: Telegram vuole calma
                        await Task.Delay(TimeSpan.FromSeconds(1.1));
                    long? record = m.DecideWork is long w ? RecordButton(profile, w, ctx.Clock.GetUtcNow()) : null;
                    await Telegram.SendAsync(ctx.Http, a.Token, a.Chat, m.Text, m.Photo, m.Link,
                        m.Link.Contains("/opera/", StringComparison.Ordinal) ? "Apri la scheda" : "Apri DoveLoFanno", record, CancellationToken.None);
                    unsent.Remove(m);
                }
                if (items.Count > 1)
                    log.LogInformation("Telegram: mandate {Count} notifiche rimaste in coda al profilo {Profile} ({Rich} una per una)", items.Count, profile, plan.Rich.Count);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                TelegramQueue.Add(ctx.Settings, profile, unsent);
                log.LogWarning("Telegram non raggiunto, {Count} notifiche del profilo {Profile} restano in coda: {Error}", unsent.Count, profile, ex.Message);
            }
        }
        finally { gate.Release(); }
    }
}

static class Telegram
{
    public static Task SendAsync(HttpClient http, string token, string chat, string text, CancellationToken ct) =>
        SendAsync(http, token, chat, text, "", "", "", null, ct);

    /// <summary>Dato del pulsante «Registra» (callback_data, al massimo 64 byte): «rec:» e l'opera.</summary>
    public const string RecordPrefix = "rec:";

    /// <summary>Dato del pulsante «Annulla» sotto la conferma di una registrazione (16/12/2026): «del:» e la registrazione.</summary>
    public const string CancelPrefix = "del:";

    /// <summary>
    /// Messaggio con la locandina (sendPhoto con didascalia; Telegram scarica l'immagine da TMDB) e il pulsante che apre
    /// il link (25/11/2026). Se Telegram rifiuta il pulsante o la foto (400) si riprova più semplice: link nel testo, poi
    /// solo testo. Gli errori di rete risalgono a chi chiama, che rimette il messaggio in coda.
    /// Dal 10/12/2026 recordWork aggiunge il pulsante «Registra» (callback, funziona anche fuori casa: lo legge il server).
    /// </summary>
    /// <param name="cancelRecording">dal 16/12/2026: il pulsante «Annulla» di quella registrazione (conferme del bot)</param>
    public static async Task SendAsync(HttpClient http, string token, string chat, string text, string photo, string link, string button, long? recordWork, CancellationToken ct,
        long? cancelRecording = null)
    {
        string withLink = link.Length > 0 ? text + "\n\n" + link : text;
        var attempts = new List<(string Method, Dictionary<string, object> Body)>();
        Dictionary<string, object> Photo(string caption) =>
            new() { ["chat_id"] = chat, ["photo"] = photo, ["caption"] = caption.Length <= 1024 ? caption : caption[..1020] + "…" };
        bool buttons = link.Length > 0 || recordWork != null || cancelRecording != null;
        Dictionary<string, object> Buttons(Dictionary<string, object> b)
        {
            var row = new List<object>();
            if (recordWork is long w) row.Add(new { text = "🔴 Registra", callback_data = RecordPrefix + w.ToString(CultureInfo.InvariantCulture) });
            if (cancelRecording is long cr) row.Add(new { text = "🗑 Annulla", callback_data = CancelPrefix + cr.ToString(CultureInfo.InvariantCulture) });
            if (link.Length > 0) row.Add(new { text = button.Length > 0 ? button : "Apri", url = link });
            b["reply_markup"] = new { inline_keyboard = new[] { row } };
            return b;
        }
        if (photo.Length > 0)
        {
            if (buttons) attempts.Add(("sendPhoto", Buttons(Photo(text))));
            attempts.Add(("sendPhoto", Photo(withLink)));
        }
        if (buttons) attempts.Add(("sendMessage", Buttons(new() { ["chat_id"] = chat, ["text"] = text })));
        attempts.Add(("sendMessage", new() { ["chat_id"] = chat, ["text"] = withLink }));

        for (int i = 0; ; i++)
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            using var resp = await http.PostAsJsonAsync($"https://api.telegram.org/bot{token}/{attempts[i].Method}", attempts[i].Body, cts.Token);
            if (resp.IsSuccessStatusCode) return;
            if ((int)resp.StatusCode != 400 || i == attempts.Count - 1)
                throw new HttpRequestException($"Telegram ha risposto {(int)resp.StatusCode}", null, resp.StatusCode);
        }
    }

    /// <summary>Nome utente del bot (getMe), senza @.</summary>
    public static async Task<string> BotNameAsync(HttpClient http, string token, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(15));
        using var resp = await http.GetAsync($"https://api.telegram.org/bot{token}/getMe", cts.Token);
        if (!resp.IsSuccessStatusCode) throw new HttpRequestException($"Telegram ha risposto {(int)resp.StatusCode}");
        using var doc = System.Text.Json.JsonDocument.Parse(await resp.Content.ReadAsStringAsync(cts.Token));
        return doc.RootElement.TryGetProperty("result", out var r) && r.TryGetProperty("username", out var u) ? u.GetString() ?? "" : "";
    }

    public const string ShortDescription = "Gli avvisi del tuo DoveLoFanno: film in arrivo, promemoria e registrazioni finite.";
    public const string Description =
        "Questo bot manda solo a te gli avvisi del DoveLoFanno di casa: i film e le serie che aspetti, i promemoria prima " +
        "che inizino e le registrazioni finite. Sotto proposte e avvisi c'è il pulsante «Registra», che funziona anche " +
        "fuori casa. Si collega dall'app, in Impostazioni › Telegram.";

    static readonly ConcurrentDictionary<string, byte> dressing = new();

    /// <summary>
    /// Veste il bot del profilo in sottofondo, una volta per token (Telegram.{profilo}.Dressed): al collegamento e, per i
    /// bot collegati prima del 09/12/2026, alla prima apertura delle Notifiche. Se Telegram rifiuta (4xx) non si riprova;
    /// con la rete giù sì, alla prossima apertura.
    /// </summary>
    public static void DressInBackground(ServerContext ctx, long profileId, string token, ILogger log)
    {
        if (!dressing.TryAdd(token, 0)) return;
        _ = Task.Run(async () =>
        {
            try
            {
                string done = await DressBotAsync(ctx.Http, token, CancellationToken.None);
                MarkDressed();
                if (done.Split(", ").Contains("foto") && TelegramAccounts.Get(ctx.Settings, profileId).Token == token) TelegramAccounts.SetPhoto(ctx.Settings, profileId, "logo");
                log.LogInformation("Bot Telegram: {Done}", done.Length > 0 ? "messi " + done : "foto e descrizioni già presenti, lasciate");
            }
            catch (HttpRequestException ex) when (ex.StatusCode is { } s && (int)s is >= 400 and < 500)
            {
                MarkDressed();
                log.LogWarning("Bot Telegram: logo e descrizioni non messi, Telegram li rifiuta: {Error}", ex.Message);
            }
            catch (Exception ex) { log.LogWarning("Bot Telegram: logo e descrizioni non messi, si riprova: {Error}", ex.Message); }
            finally { dressing.TryRemove(token, out _); }
        });

        void MarkDressed()
        {
            if (TelegramAccounts.Get(ctx.Settings, profileId).Token == token) TelegramAccounts.SetDressed(ctx.Settings, profileId, true);
        }
    }

    /// <summary>Chiama un metodo della Bot API e restituisce «result»; un rifiuto diventa HttpRequestException col codice.</summary>
    public static async Task<System.Text.Json.JsonElement> CallAsync(HttpClient http, string token, string method, object? body, HttpContent? content, CancellationToken ct)
    {
        string url = $"https://api.telegram.org/bot{token}/{method}";
        using var resp = content != null ? await http.PostAsync(url, content, ct)
            : body != null ? await http.PostAsJsonAsync(url, body, ct)
            : await http.GetAsync(url, ct);
        string json = await resp.Content.ReadAsStringAsync(ct);
        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"{method}: Telegram ha risposto {(int)resp.StatusCode} {json}", null, resp.StatusCode);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        return doc.RootElement.GetProperty("result").Clone();
    }

    /// <summary>
    /// Mette il logo di DoveLoFanno come foto del bot (setMyProfilePhoto, Bot API 9.4: «Changes the profile photo of the
    /// bot»), anche sopra una foto già presente; con <paramref name="jpeg"/> un'altra immagine (23/12/2026). Lo usa il pulsante di Impostazioni › Telegram (09/12/2026).
    /// </summary>
    public static async Task SetLogoAsync(HttpClient http, string token, CancellationToken ct, byte[]? jpeg = null)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(30));
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("""{"type":"static","photo":"attach://logo"}"""), "photo");
        Stream logo = jpeg != null ? new MemoryStream(jpeg) : typeof(Telegram).Assembly.GetManifestResourceStream("telegram-bot.jpg")
            ?? throw new InvalidOperationException("logo del bot mancante nel server");
        var file = new StreamContent(logo);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
        form.Add(file, "logo", "dovelofanno.jpg");
        await CallAsync(http, token, "setMyProfilePhoto", null, form, cts.Token);
    }

    /// <summary>
    /// Veste il bot dell'utente con il logo di DoveLoFanno e le descrizioni (09/12/2026), solo dove non c'è già
    /// qualcosa: una foto o un testo messi dall'utente in BotFather restano. Ogni utente ha il suo bot, quindi lo fa il
    /// server. Restituisce cosa ha messo; gli errori risalgono a chi chiama.
    /// </summary>
    public static async Task<string> DressBotAsync(HttpClient http, string token, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(60));
        Task<System.Text.Json.JsonElement> Call(string method, object? body = null) => CallAsync(http, token, method, body, null, cts.Token);

        var done = new List<string>();
        long id = (await Call("getMe")).GetProperty("id").GetInt64();
        if ((await Call("getUserProfilePhotos", new { user_id = id, limit = 1 })).GetProperty("total_count").GetInt32() == 0)
        {
            await SetLogoAsync(http, token, cts.Token);
            done.Add("foto");
        }
        if ((await Call("getMyShortDescription")).GetProperty("short_description").GetString() is null or "")
        {
            await Call("setMyShortDescription", new { short_description = ShortDescription });
            done.Add("descrizione breve");
        }
        if ((await Call("getMyDescription")).GetProperty("description").GetString() is null or "")
        {
            await Call("setMyDescription", new { description = Description });
            done.Add("descrizione");
        }
        return string.Join(", ", done);
    }
}

/// <summary>
/// Anteprima live muta nel browser: fotogrammi JPEG del canale. Fino al 30/11/2026 ffmpeg partiva a ogni fotogramma
/// (uno ogni 8 secondi); dal 01/12/2026 (Antonio: «aumentare un poco la frequenza dei fotogrammi») ffmpeg resta
/// collegato al canale finché qualcuno guarda e riscrive un fotogramma al secondo nello stesso file; si ferma 20 secondi
/// dopo l'ultima richiesta. Più finestre sullo stesso canale usano lo stesso ffmpeg. Non tocca le sorgenti con un limite
/// di connessioni mentre si registra (e ferma l'anteprima su quelle se una registrazione parte).
/// </summary>
public sealed class PreviewService(ServerContext ctx)
{
    /// <summary>Fotogrammi al secondo scritti da ffmpeg.</summary>
    public const int Fps = 1;
    static readonly TimeSpan Idle = TimeSpan.FromSeconds(20), FirstFrame = TimeSpan.FromSeconds(20), Stale = TimeSpan.FromSeconds(15);

    sealed class Live
    {
        public required string File;
        public required CancellationTokenSource Cts;
        public DateTimeOffset Asked;
        public string Why = "";
        public bool Ended;
    }

    readonly ConcurrentDictionary<long, Live> live = new();
    readonly object gate = new();

    /// <summary>L'ultimo fotogramma, oppure null con il motivo.</summary>
    public async Task<(byte[]? Jpeg, string Why)> GetAsync(long channelId, CancellationToken ct)
    {
        var l = Ensure(channelId);
        if (l == null) return (null, "nessun flusso utilizzabile per l'anteprima");
        var until = ctx.Clock.GetUtcNow() + FirstFrame;
        while (true)
        {
            byte[]? jpeg = Read(l.File);
            if (jpeg != null) return (jpeg, "");
            if (l.Ended || ctx.Clock.GetUtcNow() > until) return (null, l.Why.Length > 0 ? l.Why : "il canale non risponde");
            try { await Task.Delay(TimeSpan.FromMilliseconds(250), ct); }
            catch (OperationCanceledException) { return (null, "richiesta annullata"); }
        }
    }

    /// <summary>Il fotogramma del file, se è recente e intero (un JPEG finisce con FF D9).</summary>
    byte[]? Read(string file)
    {
        try
        {
            var fi = new FileInfo(file);
            if (!fi.Exists || fi.Length < 4 || ctx.Clock.GetUtcNow() - new DateTimeOffset(fi.LastWriteTimeUtc, TimeSpan.Zero) > Stale) return null;
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var b = new byte[fs.Length];
            fs.ReadExactly(b);
            return b.Length > 4 && b[0] == 0xFF && b[1] == 0xD8 && b[^2] == 0xFF && b[^1] == 0xD9 ? b : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Segna la richiesta e, se serve, avvia ffmpeg sul canale.</summary>
    Live? Ensure(long channelId)
    {
        lock (gate)
        {
            if (live.TryGetValue(channelId, out var l) && !l.Ended) { l.Asked = ctx.Clock.GetUtcNow(); return l; }
            bool busy = ctx.Scheduler.Running.Count > 0;
            var cands = StreamSelector.Order(ctx.Sources.Candidates(channelId), new Dictionary<long, int>())
                .Where(c => c.State != StreamState.Drm && !(busy && c.MaxConnections != null)).Take(2).ToList();
            if (cands.Count == 0) return null;
            string dir = Path.Combine(ctx.DataDir, "anteprime");
            Directory.CreateDirectory(dir);
            l = new Live { File = Path.Combine(dir, $"{channelId}.jpg"), Cts = new CancellationTokenSource(), Asked = ctx.Clock.GetUtcNow() };
            try { File.Delete(l.File); } catch (IOException) { }
            live[channelId] = l;
            _ = Task.Run(() => RunAsync(l, cands));
            return l;
        }
    }

    async Task RunAsync(Live l, List<StreamCandidate> cands)
    {
        var ct = l.Cts.Token;
        // controllo ogni 2 secondi: nessuno guarda più, oppure una registrazione è partita su una sorgente limitata
        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try { await Task.Delay(TimeSpan.FromSeconds(2), ct); } catch (OperationCanceledException) { return; }
                bool busy = ctx.Scheduler.Running.Count > 0;
                if (ctx.Clock.GetUtcNow() - l.Asked > Idle || (busy && cands.Any(c => c.MaxConnections != null))) l.Cts.Cancel();
            }
        });
        bool atomic = ctx.Tools.SupportsOption("atomic_writing");
        try
        {
            int fails = 0;
            while (!ct.IsCancellationRequested && fails < 3)
            {
                foreach (var c in cands)
                {
                    if (ct.IsCancellationRequested) break;
                    var started = ctx.Clock.GetUtcNow();
                    try
                    {
                        ResolvedStream src;
                        using (var rcts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                        {
                            rcts.CancelAfter(TimeSpan.FromSeconds(20));
                            src = await ctx.Resolver.ResolveAsync(c.Url, c.UserAgent, c.Referrer, rcts.Token);
                        }
                        var a = new List<string> { "-hide_banner", "-nostdin", "-loglevel", "error", "-y", "-rw_timeout", "15000000" };
                        if (c.UserAgent.Length > 0) a.AddRange(["-user_agent", c.UserAgent]);
                        if (c.Referrer.Length > 0) a.AddRange(["-referer", c.Referrer]);
                        if (src.Format.Length > 0) a.AddRange(["-f", src.Format]);
                        // -re: a velocità reale. Senza, ffmpeg legge ogni segmento HLS (~6 s) d'un fiato e i fotogrammi
                        // arrivano a raffiche: il file restava uguale per secondi (prova del 01/12/2026 su Rai 1)
                        a.AddRange(["-re", "-i", src.Url, "-an", "-sn", "-vf", $"fps={Fps},scale=480:-2", "-q:v", "5", "-f", "image2", "-update", "1"]);
                        if (atomic) a.AddRange(["-atomic_writing", "1"]);
                        a.Add(l.File);
                        await ctx.Tools.RunFfmpegAsync(a, Path.Combine(ctx.LogDir, "anteprima.log"), ct);
                    }
                    catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidOperationException
                                               || ex is OperationCanceledException && !ct.IsCancellationRequested) { }
                    catch (OperationCanceledException) { return; }
                    // è andato almeno un minuto: era il flusso che si è interrotto, si riprova da capo
                    if (ctx.Clock.GetUtcNow() - started > TimeSpan.FromMinutes(1)) { fails = 0; break; }
                }
                fails++;
                try { await Task.Delay(TimeSpan.FromSeconds(2), ct); } catch (OperationCanceledException) { return; }
            }
            l.Why = "il canale non risponde";
        }
        finally
        {
            l.Ended = true;
            l.Cts.Cancel();   // ferma anche il controllo; il token non si libera: il controllo può ancora leggerlo
        }
    }
}
