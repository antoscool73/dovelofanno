using System.Globalization;
using System.Security.Cryptography;

namespace DoveLoFanno.Data;

/// <summary>
/// Il bot Telegram di un profilo. Token = token del bot; Chat = chat collegata (vuota finché il collegamento non è finito);
/// Bot = nome utente del bot senza @; Code = codice del link «t.me/bot?start=codice» che finisce il collegamento, valido
/// fino a CodeUntil; Problem = ultimo problema visto leggendo i messaggi del bot (vuoto = tutto bene).
/// </summary>
public sealed record TelegramAccount(long ProfileId, string Token, string Chat, string Bot, string Code, DateTimeOffset? CodeUntil, string Problem)
{
    /// <summary>Collegato: i messaggi del profilo arrivano qui.</summary>
    public bool Linked => Token.Length > 0 && Chat.Length > 0;
    /// <summary>Token messo, chat non ancora: si aspetta il /start con il codice.</summary>
    public bool Pending => Token.Length > 0 && Chat.Length == 0;
}

/// <summary>
/// Un bot Telegram per profilo (10/12/2026, scelta di Antonio: niente bot di famiglia, solo bot personali; una notifica
/// per tutta la famiglia parte verso ogni profilo che ha un bot). Si salva in settings come Telegram.{profilo}.Token,
/// .Chat, .Bot, .Code, .CodeUntil, .Dressed, .Offset, .Problem. Prima c'era un bot solo per il server (TelegramToken,
/// TelegramChat): <see cref="Migrate"/> lo passa al primo profilo.
/// </summary>
public static class TelegramAccounts
{
    /// <summary>Quanto vale il codice del link di collegamento.</summary>
    public static readonly TimeSpan CodeLife = TimeSpan.FromHours(1);

    static string K(long profileId, string field) => $"Telegram.{profileId}.{field}";

    public static TelegramAccount Get(SettingsStore s, long profileId)
    {
        DateTimeOffset? until = long.TryParse(s.Get(K(profileId, "CodeUntil")), NumberStyles.Integer, CultureInfo.InvariantCulture, out long u)
            ? DateTimeOffset.FromUnixTimeSeconds(u) : null;
        return new(profileId, s.Get(K(profileId, "Token")), s.Get(K(profileId, "Chat")), s.Get(K(profileId, "Bot")),
            s.Get(K(profileId, "Code")), until, s.Get(K(profileId, "Problem")));
    }

    /// <summary>I profili con un bot (collegato o in attesa del /start).</summary>
    public static List<TelegramAccount> All(SettingsStore s, IEnumerable<ProfileRow> profiles) =>
        [.. profiles.Select(p => Get(s, p.Id)).Where(a => a.Token.Length > 0)];

    /// <summary>Il profilo che usa già questo token (un bot, un profilo: due letture dello stesso bot si rubano i messaggi).</summary>
    public static long? OwnerOf(SettingsStore s, IEnumerable<ProfileRow> profiles, string token) =>
        All(s, profiles).FirstOrDefault(a => a.Token == token)?.ProfileId;

    /// <summary>
    /// Primo passo del collegamento: token e nome del bot salvati, chat vuota, codice nuovo per il link. I messaggi in coda
    /// del bot di prima restano (partiranno dal bot nuovo).
    /// </summary>
    public static string Start(SettingsStore s, long profileId, string token, string bot, DateTimeOffset now)
    {
        string code = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
        // lo stesso bot ricollegato tiene il punto di lettura: gli ultimi update letti ma non ancora confermati a
        // Telegram (un «Registra» già eseguito) non devono tornare
        if (s.Get(K(profileId, "Token")) != token)
        {
            s.Set(K(profileId, "Offset"), "");
            s.Set(K(profileId, "Photo"), "");
        }
        s.Set(K(profileId, "Token"), token);
        s.Set(K(profileId, "Bot"), bot);
        s.Set(K(profileId, "Chat"), "");
        s.Set(K(profileId, "Code"), code);
        s.Set(K(profileId, "CodeUntil"), (now + CodeLife).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
        s.Set(K(profileId, "Dressed"), "");
        s.Set(K(profileId, "Problem"), "");
        return code;
    }

    /// <summary>
    /// Fine del collegamento: il /start con il codice giusto, prima della scadenza, dal bot di questo profilo. Restituisce
    /// vero se la chat è stata collegata.
    /// </summary>
    public static bool Complete(SettingsStore s, long profileId, string code, string chat, DateTimeOffset now)
    {
        var a = Get(s, profileId);
        if (a.Token.Length == 0 || a.Code.Length == 0 || chat.Length == 0) return false;
        if (!CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(a.Code), System.Text.Encoding.ASCII.GetBytes(code))) return false;
        if (a.CodeUntil is not { } until || until < now) return false;
        s.Set(K(profileId, "Chat"), chat);
        s.Set(K(profileId, "Code"), "");
        s.Set(K(profileId, "CodeUntil"), "");
        return true;
    }

    /// <summary>Scollega il bot del profilo e svuota la sua coda.</summary>
    public static void Clear(SettingsStore s, long profileId)
    {
        foreach (string f in new[] { "Token", "Chat", "Bot", "Code", "CodeUntil", "Dressed", "Offset", "Problem", "Photo" }) s.Set(K(profileId, f), "");
        TelegramQueue.Clear(s, profileId);
    }

    public static void SetBot(SettingsStore s, long profileId, string bot) => s.Set(K(profileId, "Bot"), bot);
    public static bool Dressed(SettingsStore s, long profileId) => s.Get(K(profileId, "Dressed")) == "1";
    public static void SetDressed(SettingsStore s, long profileId, bool on) => s.Set(K(profileId, "Dressed"), on ? "1" : "");
    /// <summary>La foto scelta per il bot in Impostazioni › Telegram (23/12/2026): vuota = nessuna scelta fatta da qui.</summary>
    public static string Photo(SettingsStore s, long profileId) => s.Get(K(profileId, "Photo"));
    public static void SetPhoto(SettingsStore s, long profileId, string photo) => s.Set(K(profileId, "Photo"), photo);
    public static void SetProblem(SettingsStore s, long profileId, string problem)
    {
        if (s.Get(K(profileId, "Problem")) != problem) s.Set(K(profileId, "Problem"), problem);
    }

    /// <summary>Il prossimo update da chiedere a getUpdates (quelli prima sono confermati).</summary>
    public static long Offset(SettingsStore s, long profileId) =>
        long.TryParse(s.Get(K(profileId, "Offset")), NumberStyles.Integer, CultureInfo.InvariantCulture, out long o) ? o : 0;
    public static void SetOffset(SettingsStore s, long profileId, long offset) =>
        s.Set(K(profileId, "Offset"), offset.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Una volta sola (10/12/2026): il bot del server di prima va al primo profilo (il primo adulto), con la sua coda; gli
    /// orari di silenzio di prima diventano quelli di ogni profilo, così per ora non cambia nulla. Restituisce il profilo che
    /// ha preso il bot, o null.
    /// </summary>
    public static long? Migrate(SettingsStore s, IReadOnlyList<ProfileRow> profiles)
    {
        if (s.Get("TelegramPerProfile") == "1") return null;
        long? moved = null;
        string token = s.Get("TelegramToken"), chat = s.Get("TelegramChat");
        if (profiles.Count == 0)
        {
            if (token.Length == 0 && s.Get("QuietFrom").Length == 0) s.Set("TelegramPerProfile", "1");   // niente da spostare
            return null;                                                                                     // altrimenti al primo profilo creato
        }
        if (token.Length > 0 && chat.Length > 0 && OwnerOf(s, profiles, token) == null)
        {
            long p = profiles[0].Id;
            s.Set(K(p, "Token"), token);
            s.Set(K(p, "Chat"), chat);
            s.Set(K(p, "Bot"), s.Get("TelegramBot"));
            s.Set(K(p, "Dressed"), s.Get("TelegramDressed"));
            TelegramQueue.Add(s, p, TelegramQueue.TakeAll(s));
            moved = p;
        }
        string from = s.Get("QuietFrom"), to = s.Get("QuietTo");
        if (from.Length > 0 && to.Length > 0)
            foreach (var p in profiles)
                if (QuietHours.Get(s, p.Id) is ("", "")) QuietHours.Set(s, p.Id, from, to);
        foreach (string k in new[] { "TelegramToken", "TelegramChat", "TelegramBot", "TelegramDressed", "QuietFrom", "QuietTo" }) s.Set(k, "");
        s.Set("TelegramPerProfile", "1");
        return moved;
    }
}

/// <summary>
/// Orari di silenzio per profilo (10/12/2026, scelta di Antonio; prima uno solo per la famiglia): negli orari
/// QuietFrom.{profilo}-QuietTo.{profilo} i messaggi Telegram del profilo restano in coda.
/// </summary>
public static class QuietHours
{
    public static (string From, string To) Get(SettingsStore s, long profileId) => (s.Get($"QuietFrom.{profileId}"), s.Get($"QuietTo.{profileId}"));

    public static void Set(SettingsStore s, long profileId, string from, string to)
    {
        s.Set($"QuietFrom.{profileId}", from);
        s.Set($"QuietTo.{profileId}", to);
    }

    /// <summary>Vero negli orari di silenzio del profilo (anche a cavallo della mezzanotte).</summary>
    public static bool Now(SettingsStore s, long profileId, DateTimeOffset localNow)
    {
        var (f, t) = Get(s, profileId);
        if (!TimeOnly.TryParse(f, CultureInfo.InvariantCulture, out var a) || !TimeOnly.TryParse(t, CultureInfo.InvariantCulture, out var b) || a == b)
            return false;
        var x = TimeOnly.FromDateTime(localNow.DateTime);
        return a < b ? x >= a && x < b : x >= a || x < b;
    }
}
