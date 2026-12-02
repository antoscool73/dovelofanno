using Microsoft.Data.Sqlite;

namespace DoveLoFanno.Data;

/// <summary>Una riga del registro delle azioni. ProfileId null = il dispositivo non ha detto quale profilo era attivo.</summary>
public sealed record AuditRow(long Id, DateTimeOffset At, long? ProfileId, string ProfileName, string Ip, string Device,
    string Method, string Path, string Action, int Status);

/// <summary>Una pagina del registro: le righe più recenti prima; Next = id da passare come «before» per le precedenti (null = finite).</summary>
public sealed record AuditPage(IReadOnlyList<AuditRow> Items, long? Next);

/// <summary>
/// Registro delle azioni fatte sul server (02/12/2026): chi ha cambiato cosa, da quale dispositivo e con quale esito.
/// Le righe le scrive il middleware del server (AuditLog); si tengono <see cref="KeepDays"/> giorni.
/// </summary>
public sealed class AuditStore(string dbPath)
{
    public const int KeepDays = 90;
    public const int MaxPage = 200;

    SqliteConnection Open() => Database.Open(dbPath);

    static string Cut(string s, int max) => s.Length <= max ? s : s[..max];

    public long Add(DateTimeOffset at, long? profileId, string profileName, string ip, string device, string method, string path, string action, int status)
    {
        using var c = Open();
        return Db.Insert(c, """
            INSERT INTO audit_log (at, profile_id, profile_name, ip, device, method, path, action, status)
            VALUES ($at, $p, $pn, $ip, $d, $m, $path, $a, $s)
            """,
            ("$at", Db.Unix(at)), ("$p", profileId), ("$pn", Cut(profileName, 64)), ("$ip", Cut(ip, 64)), ("$d", Cut(device, 300)),
            ("$m", Cut(method, 10)), ("$path", Cut(path, 300)), ("$a", Cut(action, 200)), ("$s", status));
    }

    /// <param name="profileId">solo le azioni di questo profilo (null = tutte)</param>
    /// <param name="since">solo da questo momento in poi (null = tutto il registro)</param>
    /// <param name="before">righe con id minore di questo (pagina successiva)</param>
    /// <param name="onlyErrors">solo le richieste non riuscite (codice 400 o più)</param>
    public AuditPage List(long? profileId = null, DateTimeOffset? since = null, long? before = null, int limit = 100, bool onlyErrors = false)
    {
        limit = Math.Clamp(limit, 1, MaxPage);
        using var c = Open();
        var rows = Db.Query(c, """
            SELECT id, at, profile_id, profile_name, ip, device, method, path, action, status FROM audit_log
            WHERE ($p IS NULL OR profile_id = $p) AND ($since IS NULL OR at >= $since) AND ($before IS NULL OR id < $before)
              AND ($err = 0 OR status >= 400)
            ORDER BY id DESC LIMIT $lim
            """,
            r => new AuditRow(r.GetInt64(0), Db.FromUnix(r.GetInt64(1)), Db.NLong(r, 2), r.GetString(3), r.GetString(4), r.GetString(5),
                r.GetString(6), r.GetString(7), r.GetString(8), r.GetInt32(9)),
            ("$p", profileId), ("$since", since is { } s ? Db.Unix(s) : null), ("$before", before), ("$err", onlyErrors ? 1 : 0), ("$lim", limit + 1));
        long? next = rows.Count > limit ? rows[limit - 1].Id : null;
        if (rows.Count > limit) rows.RemoveAt(limit);
        return new AuditPage(rows, next);
    }

    /// <summary>Toglie le righe più vecchie di <see cref="KeepDays"/> giorni; restituisce quante.</summary>
    public int Purge(DateTimeOffset now)
    {
        using var c = Open();
        return Db.Exec(c, "DELETE FROM audit_log WHERE at < $old", ("$old", Db.Unix(now.AddDays(-KeepDays))));
    }
}
