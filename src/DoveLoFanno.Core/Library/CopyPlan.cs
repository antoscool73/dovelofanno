namespace DoveLoFanno.Library;

/// <summary>
/// Quanto spazio prende la copia per il browser e quanto ne resta dopo (23/12/2026, Antonio: «va avvisato dello spazio a
/// disposizione dopo la conversione»). <paramref name="How"/>: remux, audio o full (ricodifica anche il video).
/// Non parte (Fits) se dopo resterebbe meno di MinFreeGb, lo «Spazio libero da lasciare» delle impostazioni: le copie stanno di
/// solito sul disco delle registrazioni e non devono farne fallire una. FreeGb e AfterGb sono null se il disco non si legge; AfterGb conta anche le copie già in coda.
/// </summary>
public sealed record CopyPlan(string How, double CopyGb, double? FreeGb, double? AfterGb, bool Fits, bool Low, double MinFreeGb = CopyPlan.ReserveGb)
{
    /// <summary>Spazio che la copia non tocca mai, come il registratore, anche con lo spazio da lasciare a zero.</summary>
    public const double ReserveGb = 1;

    /// <summary>
    /// Byte della copia, stimati per eccesso. Senza ricodificare il video pesa come l'originale. Con H.264 CRF 21 contano i
    /// pixel: misurati su spezzoni di quattro film il 23/12/2026, 1,4-1,8 bit al secondo per pixel in HD e fino a 4,6 nei
    /// video piccoli; si usa 2,5 e 5. Una pellicola molto granulosa può pesare di più.
    /// </summary>
    public static long Estimate(Playback how, long sizeBytes, ProbeInfo p)
    {
        if (how != Playback.Full) return sizeBytes;
        double pixels = (p.Width ?? 1920) * (double)(p.Height ?? 1080);
        double video = pixels * (pixels >= 900_000 ? 2.5 : 5);
        return (long)((video + p.Audio.Count * 192_000) * p.DurationS / 8);
    }

    public static CopyPlan For(Playback how, long copyBytes, long? freeBytes, long queuedBytes, double lowGb, double minFreeGb = 0)
    {
        double min = Math.Max(ReserveGb, minFreeGb);
        double? after = freeBytes is long f ? (f - queuedBytes - copyBytes) / 1e9 : null;
        return new CopyPlan(how switch { Playback.Full => "full", Playback.Audio => "audio", _ => "remux" },
            Math.Round(copyBytes / 1e9, 1), freeBytes is long b ? Math.Round(b / 1e9, 1) : null, after is double a ? Math.Round(a, 1) : null,
            after is null || after >= min, after < lowGb, min);
    }
}
