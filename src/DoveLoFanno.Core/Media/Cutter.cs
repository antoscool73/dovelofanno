using System.Globalization;
using System.Text;
using DoveLoFanno.Library;
using DoveLoFanno.Recording;

namespace DoveLoFanno.Media;

/// <summary>Un pezzo del file, in secondi dall'inizio.</summary>
public sealed record TimeSpanS(double FromS, double ToS)
{
    public double Length => ToS - FromS;
}

/// <summary>
/// Taglio di una registrazione (23/12/2026): si tolgono pubblicità, testa e coda senza ricodificare. Ogni pezzo tenuto si
/// copia in un file di lavoro, poi si uniscono. Senza ricodifica un pezzo può cominciare solo da un fotogramma chiave: si
/// prende quello subito prima del punto scelto, così resta al massimo qualche secondo di pubblicità ma non si perde mai un
/// pezzo di film. Non si usano gli inpoint del demuxer concat: con i fotogrammi B l'audio e il video si accavallavano.
/// </summary>
public static class Cutter
{
    /// <summary>I pezzi più corti di così (tolti o tenuti) si ignorano.</summary>
    public const double MinPieceS = 0.5;

    /// <summary>Formato del file tagliato (lo stesso dell'originale), null se da questo file non si taglia.</summary>
    public static string? FormatOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".mp4" or ".m4v" => "mp4",
        ".mkv" => "mkv",
        ".mp3" => "mp3",
        _ => null,
    };

    /// <summary>I pezzi da togliere in ordine, dentro il file, uniti se si toccano.</summary>
    public static List<TimeSpanS> Normalize(IEnumerable<TimeSpanS> cuts, double durationS)
    {
        var list = new List<TimeSpanS>();
        foreach (var c in cuts.Where(c => double.IsFinite(c.FromS) && double.IsFinite(c.ToS))
            .Select(c => new TimeSpanS(Math.Clamp(c.FromS, 0, durationS), Math.Clamp(c.ToS, 0, durationS)))
            .Where(c => c.Length >= MinPieceS).OrderBy(c => c.FromS))
        {
            if (list.Count > 0 && c.FromS - list[^1].ToS < MinPieceS) list[^1] = list[^1] with { ToS = Math.Max(list[^1].ToS, c.ToS) };
            else list.Add(c);
        }
        return list;
    }

    /// <summary>I pezzi che restano.</summary>
    public static List<TimeSpanS> Keep(IEnumerable<TimeSpanS> cuts, double durationS)
    {
        var keep = new List<TimeSpanS>();
        double at = 0;
        foreach (var c in Normalize(cuts, durationS))
        {
            if (c.FromS - at >= MinPieceS) keep.Add(new(at, c.FromS));
            at = c.ToS;
        }
        if (durationS - at >= MinPieceS) keep.Add(new(at, durationS));
        return keep;
    }

    /// <summary>Dove finisce una posizione del file originale nel file tagliato (per il punto di ripresa).</summary>
    public static double MapPosition(double positionS, IEnumerable<TimeSpanS> cuts) =>
        Math.Max(0, positionS - cuts.Where(c => c.FromS < positionS).Sum(c => Math.Min(c.ToS, positionS) - c.FromS));

    /// <summary>
    /// Taglia <paramref name="source"/>. Con <paramref name="replace"/> il file tagliato prende il posto dell'originale, ma
    /// solo dopo aver controllato durata e tracce; altrimenti va accanto, con «(tagliato)» nel nome.
    /// </summary>
    public static async Task<ConversionOutcome> CutAsync(IMediaTools tools, string source, IReadOnlyList<TimeSpanS> cuts, bool replace,
        string fallbackDir, string logBase, Func<string, long?>? freeBytes, CancellationToken ct)
    {
        static ConversionOutcome Fail(string why) => new(false, "", "", why);
        if (!File.Exists(source)) return Fail("il file non c'è più: " + source);
        if (FormatOf(source) is not string format) return Fail("si tagliano solo MP4, MKV e MP3: prima convertilo in MP4");
        var probe = await MediaProbe.ProbeAsync(tools, source, ct);
        if (probe == null || probe.DurationS <= 0) return Fail("il file non si legge");
        var keep = Keep(cuts, probe.DurationS);
        if (keep.Count == 0) return Fail("non resterebbe niente");
        bool video = probe.VideoCodec.Length > 0 && format != "mp3";
        if (video) keep = await SnapAsync(tools, source, keep, ct);
        double expected = keep.Sum(k => k.Length);
        if (probe.DurationS - expected < MinPieceS) return Fail("i pezzi da togliere sono troppo corti: senza ricodificare non si possono togliere");

        string dir = Path.GetDirectoryName(Path.GetFullPath(source))!;
        if (!Converter.Writable(dir))
        {
            if (replace) return Fail("la cartella dell'originale è in sola lettura: scegli di tenere anche l'originale");
            dir = fallbackDir;
        }
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(Path.GetDirectoryName(logBase)!);
        // servono i pezzi di lavoro e il file finale insieme, più 1 GB che resta sempre libero
        long need = (long)(new FileInfo(source).Length * 2 * (expected / probe.DurationS)) + (1L << 30);
        if (freeBytes?.Invoke(dir) is long free && free < need)
            return Fail($"spazio insufficiente: servono {need / 1e9:0.0} GB liberi mentre taglia, ce ne sono {free / 1e9:0.0}");

        // nomi con il punto davanti: la scansione della libreria li salta
        string work = Path.Combine(dir, $".dlf-taglio-{Path.GetFileName(logBase)}");
        string list = work + ".txt", tmp = work + "." + format;
        var parts = new List<string>();
        try
        {
            for (int i = 0; i < keep.Count; i++)
            {
                string part = $"{work}-{i + 1}.mkv";
                parts.Add(part);
                // con i fotogrammi B ffmpeg cerca 3/23 di secondo prima del punto chiesto, tranne nei formati che cercano per
                // pts (MP4): negli MKV finiva sul fotogramma chiave precedente. Si chiede un po' dopo, sullo stesso fotogramma.
                double nudge = video && format == "mkv" && keep[i].FromS > 0 ? 0.25 : 0;
                var args = new List<string> { "-hide_banner", "-nostdin", "-y", "-loglevel", "warning", "-ss", S(keep[i].FromS + nudge), "-i", source, "-t", S(keep[i].Length - nudge) };
                if (video) args.AddRange(["-map", "0:v:0"]);
                args.AddRange(["-map", "0:a?", "-c", "copy", "-avoid_negative_ts", "make_zero", part]);
                int c = await tools.RunFfmpegAsync(args, $"{logBase}_{i + 1}.log", ct);
                if (c != 0 || !File.Exists(part)) return Fail($"ffmpeg ha risposto {c} sul pezzo {i + 1}: dettagli nel registro");
            }
            await File.WriteAllLinesAsync(list, parts.Select(p => "file '" + p.Replace("'", "'\\''") + "'"), new UTF8Encoding(false), ct);
            var join = new List<string> { "-hide_banner", "-nostdin", "-y", "-loglevel", "warning", "-f", "concat", "-safe", "0", "-i", list,
                "-map", "0", "-c", "copy", "-avoid_negative_ts", "make_zero" };
            // il demuxer concat non porta con sé la lingua delle tracce
            for (int a = 0; a < probe.Audio.Count; a++)
                if (probe.Audio[a].Language.Length > 0) join.AddRange([$"-metadata:s:a:{a}", "language=" + probe.Audio[a].Language]);
            if (format == "mp4") join.AddRange(["-movflags", "+faststart"]);
            join.Add(tmp);
            int code = await tools.RunFfmpegAsync(join, $"{logBase}_unione.log", ct);
            if (code != 0 || !File.Exists(tmp)) return Fail($"ffmpeg ha risposto {code} nell'unione: dettagli nel registro");

            // prima di toccare l'originale: durata giusta e stesse tracce
            var got = await MediaProbe.ProbeAsync(tools, tmp, ct);
            if (got == null || Math.Abs(got.DurationS - expected) > 2 + keep.Count || got.Audio.Count != probe.Audio.Count || (video && got.VideoCodec != probe.VideoCodec))
                return Fail($"il file tagliato non torna (dura {got?.DurationS ?? 0:0} s invece di {expected:0}): l'originale non è stato toccato");

            string output = replace ? source : Merger.FreeOutputPath(Path.Combine(dir, Path.GetFileNameWithoutExtension(source) + " (tagliato)"), Path.GetExtension(source));
            File.Move(tmp, output, replace);
            return new(true, output, "cut", "");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail((replace ? "l'originale non è stato sostituito (forse qualcuno lo sta guardando): " : "") + ex.Message);
        }
        finally
        {
            foreach (string f in parts.Append(list).Append(tmp)) Converter.TryDelete(f);
        }
    }

    /// <summary>Sposta l'inizio di ogni pezzo sul fotogramma chiave subito prima; se così tocca il pezzo precedente, li unisce.</summary>
    static async Task<List<TimeSpanS>> SnapAsync(IMediaTools tools, string source, List<TimeSpanS> keep, CancellationToken ct)
    {
        var res = new List<TimeSpanS>();
        foreach (var k in keep)
        {
            double from = k.FromS <= 0 ? 0 : await KeyframeBeforeAsync(tools, source, k.FromS, ct);
            if (res.Count > 0 && from <= res[^1].ToS) res[^1] = res[^1] with { ToS = k.ToS };
            else res.Add(new(from, k.ToS));
        }
        return res;
    }

    /// <summary>L'ultimo fotogramma chiave non oltre <paramref name="at"/>; si guarda prima negli ultimi 30 secondi, poi negli ultimi 5 minuti.</summary>
    static async Task<double> KeyframeBeforeAsync(IMediaTools tools, string source, double at, CancellationToken ct)
    {
        foreach (double back in new[] { 30.0, 300.0 })
        {
            double start = Math.Max(0, at - back);
            var (code, stdout, _) = await tools.RunFfprobeAsync(["-v", "error", "-select_streams", "v:0", "-show_entries", "packet=pts_time,flags",
                "-of", "csv=p=0", "-read_intervals", $"{S(start)}%{S(at + 1)}", source], TimeSpan.FromSeconds(120), ct);
            if (code != 0) continue;
            double best = -1;
            foreach (string line in stdout.Split('\n'))
            {
                var f = line.Trim().Split(',');
                if (f.Length >= 2 && f[1].StartsWith('K') && double.TryParse(f[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double t) && t <= at + 0.02 && t > best) best = t;
            }
            if (best >= 0) return best;
        }
        return 0;
    }

    static string S(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
}
