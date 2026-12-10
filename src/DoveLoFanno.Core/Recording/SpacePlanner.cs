namespace DoveLoFanno.Recording;

/// <summary>Una registrazione da fare (o da finire) con lo spazio che occupa all'ora.</summary>
public sealed record PlannedRecording(long Id, string Title, DateTimeOffset From, DateTimeOffset To, double GbPerHour);

/// <summary>
/// Previsione dello spazio libero mentre si fanno le registrazioni in programma: il minimo che si raggiunge (e quando),
/// il momento in cui scende sotto la riserva (la registrazione si interrompe lì) e quanto occupano in tutto.
/// </summary>
public sealed record SpaceForecast(double MinFreeGb, DateTimeOffset? MinAt, DateTimeOffset? RunsOutAt, string RunsOutTitle, double NeededGb);

/// <summary>
/// Avviso di spazio su disco (10/12/2026, richiesta di Antonio). Lo spazio scende man mano che le registrazioni
/// scrivono; alla fine di ognuna l'unione degli spezzoni .ts in MP4 (o MP3) scrive per qualche minuto una seconda copia
/// della stessa dimensione, poi i .ts si cancellano: è il momento più stretto. Si simula minuto per minuto.
/// </summary>
public static class SpacePlanner
{
    /// <summary>Sotto questo spazio libero il registratore si ferma (resta posto per l'unione e il database).</summary>
    public const double ReserveGb = 1.0;

    /// <summary>GB all'ora senza registrazioni da cui imparare: MP4 da un canale HD, MP3 a ~190 kbit/s.</summary>
    public const double DefaultMp4GbPerHour = 2.5, DefaultMp3GbPerHour = 0.1;

    public static SpaceForecast Forecast(double freeGb, IReadOnlyList<PlannedRecording> recs, DateTimeOffset now)
    {
        var live = recs.Where(r => r.To > now && r.GbPerHour > 0).ToList();
        double needed = live.Sum(r => Written(r, r.To, now));
        if (live.Count == 0) return new SpaceForecast(freeGb, null, null, "", 0);
        var end = live.Max(r => r.To).AddMinutes(1);
        double min = freeGb;
        DateTimeOffset? minAt = null, outAt = null;
        string outTitle = "";
        var prev = now;
        for (var t = now.AddMinutes(1); t <= end; t = t.AddMinutes(1))
        {
            double written = live.Sum(r => Written(r, t, now));
            // unione: la copia finale si scrive alla fine della registrazione, mentre i .ts ci sono ancora
            var merging = live.Where(r => r.To > prev && r.To <= t).ToList();
            double free = freeGb - written - merging.Sum(r => Written(r, r.To, now) + Done(r, now));
            if (free < min) { min = free; minAt = t; }
            if (outAt == null && free < ReserveGb)
            {
                outAt = t;
                // la registrazione che si interrompe: quella che si sta unendo, altrimenti quella partita per ultima
                outTitle = merging.FirstOrDefault()?.Title
                    ?? live.Where(r => r.From <= t && r.To >= t).OrderByDescending(r => r.From).FirstOrDefault()?.Title ?? "";
            }
            prev = t;
        }
        return new SpaceForecast(Math.Round(min, 1), minAt, outAt, outTitle, Math.Round(needed, 1));
    }

    /// <summary>GB scritti da adesso fino a t (quello già registrato è già fuori dallo spazio libero).</summary>
    static double Written(PlannedRecording r, DateTimeOffset t, DateTimeOffset now)
    {
        var a = r.From > now ? r.From : now;
        var b = t < r.To ? t : r.To;
        return b > a ? (b - a).TotalHours * r.GbPerHour : 0;
    }

    /// <summary>GB già scritti prima di adesso da una registrazione in corso (entrano anche loro nell'unione).</summary>
    static double Done(PlannedRecording r, DateTimeOffset now) => r.From < now ? ((now < r.To ? now : r.To) - r.From).TotalHours * r.GbPerHour : 0;

    /// <summary>
    /// GB all'ora di un canale e formato: la mediana delle ultime 5 registrazioni dello stesso canale e formato, poi di
    /// tutte quelle del formato, poi il valore predefinito.
    /// </summary>
    public static double Rate(IReadOnlyList<(long ChannelId, string Format, double GbPerHour)> measured, long channelId, string format)
    {
        var same = measured.Where(m => m.ChannelId == channelId && m.Format == format).Take(5).Select(m => m.GbPerHour).ToList();
        if (same.Count > 0) return Median(same);
        var fmt = measured.Where(m => m.Format == format).Take(20).Select(m => m.GbPerHour).ToList();
        if (fmt.Count > 0) return Median(fmt);
        return format == "mp3" ? DefaultMp3GbPerHour : DefaultMp4GbPerHour;
    }

    static double Median(List<double> xs)
    {
        xs.Sort();
        int n = xs.Count;
        return n % 2 == 1 ? xs[n / 2] : (xs[n / 2 - 1] + xs[n / 2]) / 2;
    }
}

/// <summary>Spazio libero del disco su cui sta un percorso.</summary>
public static class DiskFree
{
    /// <summary>
    /// Byte liberi del disco che contiene il percorso (il punto di montaggio più lungo che lo contiene: in WSL e Docker la
    /// radice «/» non è il disco delle registrazioni); null se non si legge.
    /// </summary>
    public static long? Bytes(string path)
    {
        try
        {
            string p = Path.GetFullPath(path);
            // la cartella esistente più vicina, con i collegamenti risolti
            var dir = new DirectoryInfo(Directory.Exists(p) ? p : Path.GetDirectoryName(p) ?? p);
            while (dir != null && !dir.Exists) dir = dir.Parent;
            if (dir == null) return null;
            string real = dir.ResolveLinkTarget(true)?.FullName ?? dir.FullName;
            var cmp = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            static string Slash(string s) => s.EndsWith(Path.DirectorySeparatorChar) ? s : s + Path.DirectorySeparatorChar;
            foreach (var d in DriveInfo.GetDrives().Where(d => Slash(real).StartsWith(Slash(d.Name), cmp)).OrderByDescending(d => d.Name.Length))
            {
                try { if (d.IsReady && d.TotalSize > 0) return d.AvailableFreeSpace; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { }
        return null;
    }
}
