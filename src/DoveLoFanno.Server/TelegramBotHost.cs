using System.Globalization;
using System.Text.Json;
using DoveLoFanno.Data;

namespace DoveLoFanno.Server;

/// <summary>
/// Legge i messaggi dei bot Telegram dei profili (10/12/2026, richiesta di Antonio: programmare una registrazione dal
/// telefono anche fuori casa). Per ogni bot un ciclo di getUpdates con attesa lunga: la connessione parte dal server
/// verso Telegram, quindi non servono porte aperte, tunnel o indirizzi pubblici. Il bot accetta:
/// <list type="bullet">
/// <item>«/start codice» dal link mostrato in Impostazioni › Telegram: collega la chat al profilo;</item>
/// <item>il pulsante «Registra» sotto proposte e avvisi, solo dalla chat collegata: programma il prossimo passaggio
/// dell'opera su un canale che il profilo vede, a nome del profilo;</item>
/// <item>qualsiasi altro messaggio dalla chat collegata: una risposta con cosa sa fare.</item>
/// </list>
/// I messaggi di altre chat si ignorano. Ogni bot ha un solo lettore: se un altro server legge lo stesso bot, Telegram
/// rifiuta una delle due letture e il problema si vede in Impostazioni › Telegram.
/// </summary>
public sealed class TelegramBotHost(ServerContext ctx, ILogger<TelegramBotHost> log) : BackgroundService
{
    /// <summary>Secondi di attesa lunga di getUpdates.</summary>
    const int LongPoll = 50;

    sealed record Reader(long Profile, CancellationTokenSource Stop, Task Task);
    readonly Dictionary<string, Reader> readers = [];

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try { await Task.Delay(TimeSpan.FromSeconds(5), ctx.Clock, ct); } catch (OperationCanceledException) { return; }
        while (!ct.IsCancellationRequested)
        {
            try { Sync(ct); }
            catch (Exception ex) { log.LogError(ex, "Bot Telegram: errore nel controllo dei bot collegati"); }
            try { await Task.Delay(TimeSpan.FromSeconds(3), ctx.Clock, ct); } catch (OperationCanceledException) { break; }
        }
        foreach (var r in readers.Values) r.Stop.Cancel();
        try { await Task.WhenAll(readers.Values.Select(r => r.Task)); } catch (OperationCanceledException) { }
    }

    /// <summary>Un lettore per ogni bot di un profilo; si ferma quando il bot si scollega o cambia profilo.</summary>
    void Sync(CancellationToken ct)
    {
        var want = TelegramAccounts.All(ctx.Settings, ctx.Profiles.List()).ToDictionary(a => a.Token, a => a.ProfileId);
        foreach (var (token, r) in readers.ToList())
            if (r.Task.IsCompleted || !want.TryGetValue(token, out long p) || p != r.Profile)
            {
                r.Stop.Cancel();
                readers.Remove(token);
            }
        foreach (var (token, profile) in want)
        {
            if (readers.ContainsKey(token)) continue;
            var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            readers[token] = new Reader(profile, stop, Task.Run(() => ReadAsync(profile, token, stop.Token), CancellationToken.None));
        }
    }

    async Task ReadAsync(long profile, string token, CancellationToken ct)
    {
        int failures = 0;
        while (!ct.IsCancellationRequested)
        {
            JsonElement updates;
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(LongPoll + 20));
                updates = await Telegram.CallAsync(ctx.Http, token, "getUpdates",
                    new { offset = TelegramAccounts.Offset(ctx.Settings, profile), timeout = LongPoll, allowed_updates = new[] { "message", "callback_query" } },
                    null, cts.Token);
                failures = 0;
                if (Same(profile, token)) TelegramAccounts.SetProblem(ctx.Settings, profile, "");
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
            {
                failures++;
                int? code = ex is HttpRequestException { StatusCode: { } sc } ? (int)sc : null;
                string problem = code switch
                {
                    401 or 404 => "Telegram non riconosce il token del bot: ricollegalo con il token giusto.",
                    409 => "Telegram non lascia leggere i messaggi del bot: lo sta leggendo un altro server DoveLoFanno (o un altro programma). Un bot va collegato a un solo server.",
                    _ => failures >= 3 ? "Telegram non risponde: il pulsante «Registra» non funziona finché non torna raggiungibile." : "",
                };
                if (Same(profile, token) && problem.Length > 0) TelegramAccounts.SetProblem(ctx.Settings, profile, problem);
                if (failures == 1 || failures % 20 == 0) log.LogWarning("Bot Telegram del profilo {Profile}: messaggi non letti: {Error}", profile, ex.Message);
                var wait = code is 401 or 404 or 409 ? TimeSpan.FromSeconds(60) : TimeSpan.FromSeconds(Math.Min(60, 5 * failures));
                try { await Task.Delay(wait, ctx.Clock, ct); } catch (OperationCanceledException) { return; }
                continue;
            }
            foreach (var u in updates.EnumerateArray())
            {
                if (!Same(profile, token)) return;                    // scollegato o ricollegato nel frattempo
                long id = u.GetProperty("update_id").GetInt64();
                TelegramAccounts.SetOffset(ctx.Settings, profile, id + 1);   // confermato anche se la risposta non parte
                try { await HandleAsync(profile, token, u, ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
                catch (Exception ex) { log.LogWarning(ex, "Bot Telegram del profilo {Profile}: messaggio non gestito", profile); }
            }
        }
    }

    bool Same(long profile, string token) => TelegramAccounts.Get(ctx.Settings, profile).Token == token;

    static string? Str(JsonElement e, params string[] path)
    {
        foreach (string p in path)
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return null;
        return e.ValueKind switch
        {
            JsonValueKind.String => e.GetString(),
            JsonValueKind.Number => e.GetRawText(),
            _ => null,
        };
    }

    async Task HandleAsync(long profile, string token, JsonElement u, CancellationToken ct)
    {
        var a = TelegramAccounts.Get(ctx.Settings, profile);
        string name = ctx.Profiles.Get(profile)?.Name ?? "";
        if (u.TryGetProperty("message", out var m))
        {
            string chat = Str(m, "chat", "id") ?? "";
            string text = (Str(m, "text") ?? "").Trim();
            if (chat.Length == 0) return;
            if (text.StartsWith("/start", StringComparison.Ordinal))
            {
                string code = text.Length > 6 && text[6] == ' ' ? text[7..].Trim() : "";
                if (code.Length > 0 && (a.Pending || chat != a.Chat))
                {
                    if (a.Pending && TelegramAccounts.Complete(ctx.Settings, profile, code, chat, ctx.Clock.GetUtcNow()))
                    {
                        log.LogInformation("Bot Telegram @{Bot} collegato al profilo {Name}", a.Bot, name);
                        Audit(profile, name, "Collega il bot Telegram al profilo", "/telegram/start", 200);
                        await ReplyAsync(token, chat, $"Fatto: questo bot è collegato al profilo «{name}» di DoveLoFanno.\n\n{Help}", ct);
                        if (!TelegramAccounts.Dressed(ctx.Settings, profile)) Telegram.DressInBackground(ctx, profile, token, log);
                    }
                    else if (a.Pending)
                        await ReplyAsync(token, chat, "Il codice non è valido o è scaduto: in DoveLoFanno, Impostazioni › Telegram, premi «Nuovo link» e riprova.", ct);
                    return;     // un bot già collegato a un'altra chat non risponde a nessun altro
                }
            }
            if (a.Linked && chat == a.Chat) await ReplyAsync(token, chat, Help, ct);
            else if (a.Pending)
                await ReplyAsync(token, chat, "Manca il codice di collegamento. In DoveLoFanno, Impostazioni › Telegram, sotto il link c'è un comando tipo /start 4f2a…: scrivilo qui così com'è. Oppure apri quel link da questo telefono.", ct);
            return;
        }
        if (u.TryGetProperty("callback_query", out var q))
        {
            string qid = Str(q, "id") ?? "";
            string chat = Str(q, "message", "chat", "id") ?? Str(q, "from", "id") ?? "";
            string data = Str(q, "data") ?? "";
            if (!a.Linked || chat != a.Chat)
            {
                await AnswerAsync(token, qid, "", ct);
                return;
            }
            if (data.StartsWith(Telegram.RecordPrefix, StringComparison.Ordinal)
                && long.TryParse(data[Telegram.RecordPrefix.Length..], NumberStyles.Integer, CultureInfo.InvariantCulture, out long work))
            {
                var (shortText, longText) = Record(profile, name, work);
                await AnswerAsync(token, qid, shortText, ct);
                await ReplyAsync(token, chat, longText, ct);
            }
            else await AnswerAsync(token, qid, "", ct);
        }
    }

    public const string Help =
        "Ti scrivo io: proposte, avvisi e registrazioni finite. Sotto proposte e avvisi c'è il pulsante «🔴 Registra», " +
        "che programma il prossimo passaggio anche quando sei fuori casa. Cosa ricevere e gli orari di silenzio si " +
        "scelgono in DoveLoFanno, Preferenze › Notifiche.";

    static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");

    static string Upper(string s) => s.Length == 0 ? s : char.ToUpper(s[0], It) + s[1..];

    /// <summary>
    /// Il pulsante «Registra»: il prossimo passaggio dell'opera che il profilo vede, con margini e formato predefiniti,
    /// a nome del profilo. Restituisce il testo breve (avviso sopra la chat) e il messaggio con il risultato.
    /// </summary>
    public (string Short, string Long) Record(long profile, string name, long work)
    {
        var now = ctx.Clock.GetUtcNow();
        var p = ctx.Alerts.NextRecordable(profile, work, now);
        if (p is null || p.ChannelId is not long ch)
            return ("Non passa più in TV", "Non trovo un passaggio in TV di questo titolo su un canale che vedi: non ho programmato nulla.");
        string when = When(p.Start, now);
        if (p.Scheduled)
            return ("Già in programma", $"«{p.Title}» è già in programma: {when} su {p.ChannelName}.");
        int before = ctx.Settings.GetInt("BeforeMin"), after = ctx.Settings.GetInt("AfterMin");
        string title = SeriesStore.RecordingTitle(p);
        string format = ctx.Settings.Get("Format");
        var (_, warnings) = Api.Warnings(ctx, ch, format, title, p.Start.AddMinutes(-before), p.Stop.AddMinutes(after));
        ctx.Recordings.Schedule(ch, title, p.Start, p.Stop, before, after, format, now, p.WorkId, profile, p.Id);
        log.LogInformation("Bot Telegram: {Name} ha programmato «{Title}» ({When}, {Channel})", name, title, when, p.ChannelName);
        Audit(profile, name, "Programma una registrazione dal bot Telegram", "/telegram/registra", 201);
        string text = $"Programmata: «{title}»\n{when} su {p.ChannelName}" +
            (p.Start <= now ? "\nÈ già iniziato: la registrazione parte subito." : "") +
            string.Concat(warnings.Select(w => "\n⚠️ " + Upper(w)));
        return ("Programmata", text);
    }

    string When(DateTimeOffset start, DateTimeOffset now)
    {
        var zone = ctx.Clock.LocalTimeZone;
        var local = TimeZoneInfo.ConvertTime(start, zone);
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        string day = local.Date == today ? (local.Hour >= 18 ? "stasera" : "oggi")
            : local.Date == today.AddDays(1) ? "domani"
            : local.ToString("dddd d MMMM", It);
        string s = $"{day} alle {local:HH:mm}";
        return char.ToUpper(s[0], It) + s[1..];
    }

    void Audit(long profile, string name, string action, string path, int status)
    {
        try { ctx.Audit.Add(ctx.Clock.GetUtcNow(), profile, name, "Telegram", "Bot Telegram", "POST", path, action, status); }
        catch (Microsoft.Data.Sqlite.SqliteException ex) { log.LogWarning(ex, "Registro delle azioni: riga del bot Telegram non scritta"); }
    }

    async Task ReplyAsync(string token, string chat, string text, CancellationToken ct)
    {
        try { await Telegram.SendAsync(ctx.Http, token, chat, text, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning("Bot Telegram: risposta non mandata: {Error}", ex.Message);
        }
    }

    /// <summary>answerCallbackQuery va chiamato sempre: finché non arriva, Telegram mostra il pulsante in attesa.</summary>
    async Task AnswerAsync(string token, string id, string text, CancellationToken ct)
    {
        if (id.Length == 0) return;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            await Telegram.CallAsync(ctx.Http, token, "answerCallbackQuery", new { callback_query_id = id, text }, null, cts.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            log.LogWarning("Bot Telegram: risposta al pulsante non mandata: {Error}", ex.Message);
        }
    }
}
