using DoveLoFanno.Recording;

namespace DoveLoFanno.Tests;

/// <summary>Previsione dello spazio su disco durante le registrazioni in programma (10/12/2026).</summary>
public sealed class SpacePlannerTests
{
    static readonly DateTimeOffset Now = new(2026, 12, 10, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void SenzaRegistrazioniRestaLoSpazioDiAdesso()
    {
        var f = SpacePlanner.Forecast(50, [], Now);
        Assert.Equal(50, f.MinFreeGb);
        Assert.Null(f.RunsOutAt);
        Assert.Equal(0, f.NeededGb);
    }

    [Fact]
    public void UnaRegistrazioneCheCiStaContaAncheLUnione()
    {
        // 2 h a 2,5 GB/h = 5 GB; alla fine l'unione scrive altri 5 GB prima di cancellare i .ts
        var f = SpacePlanner.Forecast(30, [new PlannedRecording(1, "Film", Now.AddHours(1), Now.AddHours(3), 2.5)], Now);
        Assert.Equal(5, f.NeededGb);
        Assert.Equal(20, f.MinFreeGb, 1);
        Assert.Equal(Now.AddHours(3), f.MinAt);
        Assert.Null(f.RunsOutAt);
    }

    [Fact]
    public void DueRegistrazioniCheNonCiStanno_DiceQuandoFinisceEDuranteQuale()
    {
        // 8 GB liberi: «A» dalle 21 alle 23 (5 GB) ci sta solo senza l'unione; «B» dalle 22 alle 24 si sovrappone
        var recs = new List<PlannedRecording>
        {
            new(1, "A", Now.AddHours(1), Now.AddHours(3), 2.5),
            new(2, "B", Now.AddHours(2), Now.AddHours(4), 2.5),
        };
        var f = SpacePlanner.Forecast(8, recs, Now);
        Assert.NotNull(f.RunsOutAt);
        // 21-22 scrive A (2,5), dalle 22 A e B (5 GB/h): sotto 1 GB quando scritti 7 GB, cioè 22:54
        Assert.InRange(f.RunsOutAt!.Value, Now.AddHours(2).AddMinutes(53), Now.AddHours(2).AddMinutes(55));
        Assert.Equal("B", f.RunsOutTitle);
        Assert.Equal(10, f.NeededGb);
    }

    [Fact]
    public void RegistrazioneInCorso_ContaSoloLaParteCheManca()
    {
        // partita un'ora fa (già sul disco), ne manca un'ora; all'unione serve anche la parte già scritta
        var f = SpacePlanner.Forecast(10, [new PlannedRecording(1, "In corso", Now.AddHours(-1), Now.AddHours(1), 3)], Now);
        Assert.Equal(3, f.NeededGb);
        Assert.Equal(1, f.MinFreeGb, 1);   // 10 - 3 scritti - 6 dell'unione
    }

    [Fact]
    public void Ritmo_MedianaDelCanalePoiDelFormatoPoiPredefinito()
    {
        var m = new List<(long, string, double)> { (1, "mp4", 4), (1, "mp4", 2), (1, "mp4", 3), (2, "mp4", 1), (3, "mp3", 0.09) };
        Assert.Equal(3, SpacePlanner.Rate(m, 1, "mp4"));
        Assert.Equal(2.5, SpacePlanner.Rate(m, 9, "mp4"));   // mediana di 4, 2, 3, 1
        Assert.Equal(0.09, SpacePlanner.Rate(m, 1, "mp3"));
        Assert.Equal(SpacePlanner.DefaultMp4GbPerHour, SpacePlanner.Rate([], 1, "mp4"));
        Assert.Equal(SpacePlanner.DefaultMp3GbPerHour, SpacePlanner.Rate([], 1, "mp3"));
    }

    [Fact]
    public void DiscoLibero_LeggeLaCartellaTemporanea()
    {
        Assert.True(DiskFree.Bytes(Path.GetTempPath()) > 0);
        Assert.True(DiskFree.Bytes(Path.Combine(Path.GetTempPath(), "non-esiste", "x.ts")) > 0);
    }
}
