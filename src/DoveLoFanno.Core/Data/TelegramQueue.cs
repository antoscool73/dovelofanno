using System.Globalization;
using System.Text;
using System.Text.Json;

namespace DoveLoFanno.Data;

/// <summary>
/// Un messaggio Telegram rimasto da mandare: il testo e quando è nata la notifica. Dal 25/11/2026 anche la locandina
/// dell'opera (indirizzo TMDB, vuoto = solo testo) e il link alla scheda nella rete di casa (vuoto = nessun link).
/// Dal 10/12/2026 RecordWork = opera da registrare con il pulsante «Registra» sotto il messaggio (null = nessun pulsante).
/// </summary>
public sealed record QueuedMessage(DateTimeOffset At, string Text, string Photo = "", string Link = "", long? RecordWork = null);

/// <summary>
/// Coda dei messaggi Telegram (24/11/2026, richiesta di Antonio): le notifiche nate negli orari di silenzio, o quando
/// Telegram non risponde, non si perdono: restano nell'impostazione TelegramQueue (sopravvive ai riavvii) e partono tutte
/// insieme, in un messaggio solo, appena il silenzio finisce o Telegram torna raggiungibile.
/// Dal 10/12/2026 una coda per profilo (TelegramQueue.{profilo}), perché ogni profilo ha il suo bot e il suo silenzio;
/// le funzioni senza profilo leggono la coda unica di prima, solo per spostarla (<see cref="TelegramAccounts.Migrate"/>).
/// </summary>
public static class TelegramQueue
{
    const string Key = "TelegramQueue";
    /// <summary>Oltre questo numero si tengono solo le più recenti: le altre restano nella campanella.</summary>
    public const int MaxItems = 200;
    /// <summary>Righe in un messaggio (Telegram accetta al massimo 4096 caratteri).</summary>
    public const int MaxLines = 30;

    static readonly object Gate = new();
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    static string KeyOf(long? profileId) => profileId is long p ? $"{Key}.{p}" : Key;

    static List<QueuedMessage> Read(SettingsStore s, string key)
    {
        string v = s.Get(key);
        if (v.Length == 0) return [];
        try { return JsonSerializer.Deserialize<List<QueuedMessage>>(v, Json) ?? []; }
        catch (JsonException) { return []; }
    }

    static void Write(SettingsStore s, string key, List<QueuedMessage> items) =>
        s.Set(key, items.Count == 0 ? "" : JsonSerializer.Serialize(items, Json));

    public static int Count(SettingsStore s, long profileId) { lock (Gate) return Read(s, KeyOf(profileId)).Count; }

    public static void Add(SettingsStore s, long profileId, IEnumerable<QueuedMessage> add) => Add(s, KeyOf(profileId), add);

    static void Add(SettingsStore s, string key, IEnumerable<QueuedMessage> add)
    {
        lock (Gate)
        {
            var items = Read(s, key);
            items.AddRange(add);
            items = items.OrderBy(m => m.At).ToList();
            if (items.Count > MaxItems) items = items.Skip(items.Count - MaxItems).ToList();
            Write(s, key, items);
        }
    }

    /// <summary>Toglie dalla coda del profilo tutti i messaggi e li restituisce (in ordine di tempo); chi non riesce a mandarli li rimette con Add.</summary>
    public static List<QueuedMessage> TakeAll(SettingsStore s, long profileId) => TakeAll(s, KeyOf(profileId));

    /// <summary>La coda unica di prima del 10/12/2026 (solo per spostarla).</summary>
    public static List<QueuedMessage> TakeAll(SettingsStore s) => TakeAll(s, KeyOf(null));

    static List<QueuedMessage> TakeAll(SettingsStore s, string key)
    {
        lock (Gate)
        {
            var items = Read(s, key);
            if (items.Count > 0) Write(s, key, []);
            return items;
        }
    }

    public static void Clear(SettingsStore s, long profileId) { lock (Gate) Write(s, KeyOf(profileId), []); }

    /// <summary>
    /// Il messaggio unico per la coda: un messaggio solo resta com'è (locandina e pulsante li aggiunge chi lo manda), più
    /// messaggi diventano un elenco con l'ora e il link sotto ciascuno, senza locandine (non dieci foto di fila al risveglio).
    /// </summary>
    public static string Format(IReadOnlyList<QueuedMessage> items, TimeZoneInfo zone)
    {
        if (items.Count == 1) return items[0].Text;
        var sb = new StringBuilder($"{items.Count} notifiche arrivate mentre i messaggi erano in pausa:");
        var today = TimeZoneInfo.ConvertTime(items[^1].At, zone).Date;
        foreach (var m in items.Take(MaxLines))
        {
            var t = TimeZoneInfo.ConvertTime(m.At, zone);
            string when = t.Date == today ? t.ToString("HH:mm", CultureInfo.InvariantCulture) : t.ToString("ddd d HH:mm", CultureInfo.GetCultureInfo("it-IT"));
            sb.Append("\n\n").Append(when).Append(" · ").Append(m.Text);
            if (m.Link.Length > 0) sb.Append('\n').Append(m.Link);
        }
        if (items.Count > MaxLines) sb.Append($"\n\n… e altre {items.Count - MaxLines}: sono nella campanella di DoveLoFanno.");
        string text = sb.ToString();
        return text.Length <= 4000 ? text : text[..3990] + "…";
    }
}
