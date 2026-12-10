using System.Globalization;
using DoveLoFanno.Data;
using DoveLoFanno.Recording;

namespace DoveLoFanno.Server;

/// <summary>
/// Spazio su disco delle registrazioni adesso e durante quelle in programma.
/// Level: ok; tight = durante le registrazioni in programma lo spazio scende sotto il minimo da lasciare (MinFreeGb);
/// low = adesso meno di LowGb liberi; full = le registrazioni in programma non ci stanno e una si interromperà
/// (RunsOutAt, RunsOutTitle). Alert = triangolo giallo nella barra in alto (low o full).
/// </summary>
/// <param name="FreeGb">spazio libero adesso (il disco più pieno tra quelli delle registrazioni), null se non si legge</param>
/// <param name="HoursLeft">ore di registrazione che ci stanno ancora, al ritmo medio delle registrazioni fatte</param>
/// <param name="CommittedGb">quanto occuperanno le registrazioni in programma e la parte che manca a quelle in corso</param>
/// <param name="Pending">registrazioni in programma o in corso</param>
/// <param name="MinFreeAheadGb">il minimo di spazio libero previsto durante le registrazioni in programma</param>
public sealed record SpaceStatus(double? FreeGb, double? TotalGb, double HoursLeft, int LowGb, int MinFreeGb, double CommittedGb, int Pending,
    double? MinFreeAheadGb, DateTimeOffset? RunsOutAt, string RunsOutTitle, string Level, bool Alert, IReadOnlyList<DiskSpace> Disks);

/// <summary>Una registrazione finita con lo spazio che occupa (file, copia per il browser, spezzoni rimasti).</summary>
/// <param name="PartsOnly">l'unione non è riuscita: restano gli spezzoni .ts</param>
/// <param name="WatchedBy">profili che l'hanno vista</param>
public sealed record SpaceRecording(long Id, string Title, string ChannelName, DateTimeOffset Start, string State, string Format, double SizeGb,
    bool PartsOnly, IReadOnlyList<string> WatchedBy, long? WorkId, string Poster);

/// <summary>Pagina «Spazio su disco»: lo stato e le registrazioni finite, le più grandi prima.</summary>
public sealed record SpaceDetail(SpaceStatus Status, double RecordingsGb, IReadOnlyList<SpaceRecording> Recordings);

/// <summary>Avviso di spazio su disco (10/12/2026, richiesta di Antonio): stima, triangolo nella barra in alto, pagina per liberare spazio.</summary>
public static class SpaceApi
{
    static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");

    public static void Map(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/space").WithTags("Registrazioni");
        g.MapGet("", (ServerContext ctx) => Status(ctx))
            .WithSummary("Spazio su disco delle registrazioni: adesso, durante quelle in programma e se serve l'avviso nella barra in alto");
        g.MapGet("/recordings", (ServerContext ctx) => Detail(ctx))
            .WithSummary("Spazio su disco con le registrazioni finite, le più grandi prima (per scegliere cosa cancellare)");
    }

    /// <summary>Registrazioni in programma e in corso, con i GB all'ora stimati per canale e formato.</summary>
    public static List<PlannedRecording> Planned(ServerContext ctx, long? exceptId = null)
    {
        var rates = ctx.Recordings.MeasuredRates();
        return [.. ctx.Recordings.PendingRows().Where(r => r.Id != exceptId).Select(r =>
        {
            // una registrazione creata a programma iniziato parte da quando è stata creata
            var from = r.CreatedAt > r.RecordFrom ? r.CreatedAt : r.RecordFrom;
            return new PlannedRecording(r.Id, r.Title, from, r.RecordTo, SpacePlanner.Rate(rates, r.ChannelId, r.Format));
        })];
    }

    /// <summary>GB all'ora previsti per un canale e un formato.</summary>
    public static double Rate(ServerContext ctx, long channelId, string format) => SpacePlanner.Rate(ctx.Recordings.MeasuredRates(), channelId, format);

    static (double? Free, double? Total, List<DiskSpace> Disks) Disk(ServerContext ctx)
    {
        var disks = PreferencesApi.Disks(ctx.RecordingsDir);
        if (disks.Count == 0) return (null, null, disks);
        var d = disks.MinBy(x => x.FreeGb)!;
        return (d.FreeGb, d.TotalGb, disks);
    }

    /// <param name="extra">una registrazione nuova da aggiungere a quelle in programma (avvisi prima di programmare)</param>
    public static SpaceStatus Status(ServerContext ctx, PlannedRecording? extra = null, long? exceptId = null)
    {
        var now = ctx.Clock.GetUtcNow();
        var (free, total, disks) = Disk(ctx);
        var planned = Planned(ctx, exceptId);
        if (extra != null) planned.Add(extra);
        int low = ctx.Settings.GetInt("LowSpaceGB"), minFree = ctx.Settings.GetInt("MinFreeGB");
        double avgRate = AverageRate(ctx);
        if (free is not double f)
            return new SpaceStatus(null, null, 0, low, minFree, 0, planned.Count, null, null, "", "ok", false, disks);
        var fc = SpacePlanner.Forecast(f, planned, now);
        string level = fc.RunsOutAt != null ? "full" : f < low ? "low" : fc.MinFreeGb < minFree ? "tight" : "ok";
        double hours = Math.Max(0, Math.Floor((f - SpacePlanner.ReserveGb) / avgRate * 10) / 10);
        return new SpaceStatus(f, total, hours, low, minFree, fc.NeededGb, planned.Count, planned.Count > 0 ? fc.MinFreeGb : null,
            fc.RunsOutAt, fc.RunsOutTitle, level, level is "full" or "low", disks);
    }

    /// <summary>GB all'ora medi delle registrazioni video fatte (per «circa N ore»), 2,5 senza dati.</summary>
    static double AverageRate(ServerContext ctx)
    {
        var mp4 = ctx.Recordings.MeasuredRates(20).Where(m => m.Format == "mp4").Select(m => m.GbPerHour).ToList();
        return mp4.Count > 0 ? Math.Max(0.1, mp4.Average()) : SpacePlanner.DefaultMp4GbPerHour;
    }

    static SpaceDetail Detail(ServerContext ctx)
    {
        var list = new List<SpaceRecording>();
        foreach (var r in ctx.Recordings.List().Where(r => !RecordingStore.Pending.Contains(r.State)))
        {
            long bytes = Bytes(Files(ctx, r));
            if (bytes <= 0) continue;
            list.Add(new SpaceRecording(r.Id, r.Title, r.ChannelName, r.Start, r.State, r.Format, Math.Round(bytes / 1e9, 2),
                r.File.EndsWith(".ts", StringComparison.OrdinalIgnoreCase), ctx.Library.WatchedBy(r.Id, r.WorkId), r.WorkId, r.Poster));
        }
        // prima gli spezzoni rimasti (unione non riuscita), poi le più grandi
        list = [.. list.OrderByDescending(x => x.PartsOnly).ThenByDescending(x => x.SizeGb)];
        return new SpaceDetail(Status(ctx), Math.Round(list.Sum(x => x.SizeGb), 1), list);
    }

    /// <summary>I file su disco di una registrazione: quelli della libreria (anche spostati), le copie, il .nfo, gli spezzoni.</summary>
    static IEnumerable<string> Files(ServerContext ctx, RecordingRow r)
    {
        foreach (var (path, copy) in ctx.Library.FilesOfRecording(r.Id, r.File))
        {
            yield return path;
            if (copy.Length > 0) yield return copy;
        }
        if (r.File.Length > 0) yield return r.File;
        foreach (var p in ctx.Recordings.Parts(r.Id)) yield return p.File;
    }

    static long Bytes(IEnumerable<string> files)
    {
        long sum = 0;
        foreach (string f in files.Where(f => f.Length > 0).Distinct())
        {
            try { if (File.Exists(f)) sum += new FileInfo(f).Length; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return sum;
    }

    /// <summary>«alle 22:40», «domani alle 3:10», «sabato 12 alle 21:00», nell'ora locale del server.</summary>
    public static string When(ServerContext ctx, DateTimeOffset t)
    {
        var zone = ctx.Clock.LocalTimeZone;
        var local = TimeZoneInfo.ConvertTime(t, zone);
        var today = TimeZoneInfo.ConvertTime(ctx.Clock.GetUtcNow(), zone).Date;
        string day = local.Date == today ? "" : local.Date == today.AddDays(1) ? "domani " : local.ToString("dddd d ", It);
        return $"{day}alle {local:HH:mm}";
    }

    /// <summary>Avvisi di spazio per una registrazione nuova o cambiata; level come <see cref="SpaceStatus.Level"/>.</summary>
    public static (string Level, List<string> Warnings) Warnings(ServerContext ctx, long channelId, string format, DateTimeOffset from, DateTimeOffset to, string title, long? exceptId = null)
    {
        var now = ctx.Clock.GetUtcNow();
        var start = from > now ? from : now;
        var extra = new PlannedRecording(exceptId ?? 0, title, start, to, Rate(ctx, channelId, format));
        var s = Status(ctx, extra, exceptId);
        var w = new List<string>();
        if (s.FreeGb is not double free) return ("ok", w);
        double need = Math.Round((to - start).TotalHours * extra.GbPerHour, 1);
        if (s.RunsOutAt is DateTimeOffset end)
        {
            string who = s.RunsOutTitle.Length > 0 ? $" (durante «{s.RunsOutTitle}»)" : "";
            w.Add($"lo spazio sul disco finisce {When(ctx, end)}{who}: da lì la registrazione si interrompe. Liberi {Gb(free)}, " +
                  $"questa ne occupa circa {Gb(need)} e le altre in programma {Gb(Math.Max(0, s.CommittedGb - need))}. Libera spazio da Registrazioni › Spazio su disco");
        }
        else if (s.Level == "tight" && s.MinFreeAheadGb is double ahead)
            w.Add($"dopo questa registrazione (circa {Gb(need)}) e le altre in programma resteranno circa {Gb(ahead)} liberi, meno dei {s.MinFreeGb} GB da lasciare");
        else if (s.Level == "low")
            w.Add($"restano solo {Gb(free)} liberi sul disco (circa {Gb(need)} per questa registrazione)");
        return (s.Level, w);
    }

    public static string Gb(double gb) => (gb < 10 ? gb.ToString("0.0", It) : gb.ToString("0", It)) + " GB";
}
