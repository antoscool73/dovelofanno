using System.Net;
using DoveLoFanno.Data;
using Microsoft.Data.Sqlite;

namespace DoveLoFanno.Tests;

/// <summary>Indirizzo di casa per i link dei messaggi Telegram, e locandina e link nella coda (25/11/2026).</summary>
public sealed class HomeAddressTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "dlf-home-" + Guid.NewGuid().ToString("N"));
    static readonly IPAddress Phone = IPAddress.Parse("192.168.1.50");
    static readonly TimeZoneInfo Rome = TimeZoneInfo.FindSystemTimeZoneById(OperatingSystem.IsWindows() ? "W. Europe Standard Time" : "Europe/Rome");

    public HomeAddressTests()
    {
        Directory.CreateDirectory(dir);
        HomeAddress.ResetCache();
    }

    public void Dispose()
    {
        HomeAddress.ResetCache();
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    SettingsStore Settings() => new(Path.Combine(dir, "dlf.db"));

    [Theory]
    [InlineData("http", "192.168.1.10:8765", "http://192.168.1.10:8765")]
    [InlineData("http", "10.0.0.5", "http://10.0.0.5")]
    [InlineData("https", "un62.local:8765", "https://un62.local:8765")]
    [InlineData("http", "localhost:8765", null)]
    [InlineData("http", "127.0.0.1:8765", null)]
    [InlineData("http", "[::1]:8765", null)]
    [InlineData("http", "172.29.29.183:8765", null)]       // rete interna di WSL o Docker: dal telefono non si raggiunge
    [InlineData("http", "100.101.102.103:8765", null)]     // Tailscale: non è la rete di casa
    [InlineData("http", "8.8.8.8", null)]
    [InlineData("ftp", "192.168.1.10", null)]
    public void QualiIndirizziValgono(string scheme, string host, string? expected) =>
        Assert.Equal(expected, HomeAddress.Candidate(scheme, host));

    [Fact]
    public void ImparaDaiDispositiviDiCasa()
    {
        var s = Settings();
        Assert.False(HomeAddress.Remember(s, fromHome: false, Phone, "http", "192.168.1.10:8765"));       // da fuori o da un tunnel
        Assert.False(HomeAddress.Remember(s, true, IPAddress.Loopback, "http", "192.168.1.10:8765"));    // browser sul server stesso
        Assert.Equal("", HomeAddress.Get(s));

        Assert.True(HomeAddress.Remember(s, true, Phone, "http", "192.168.1.10:8765"));
        Assert.False(HomeAddress.Remember(s, true, Phone, "http", "192.168.1.10:8765"));                 // già salvato
        Assert.Equal("http://192.168.1.10:8765", HomeAddress.Get(s));

        Assert.False(HomeAddress.Remember(s, true, Phone, "http", "un62.local:8765"));                   // un nome non toglie il numero
        Assert.True(HomeAddress.Remember(s, true, Phone, "http", "192.168.1.11:8765"));                  // il server ha cambiato indirizzo
        Assert.Equal("http://192.168.1.11:8765", Settings().Get(HomeAddress.Key));
    }

    [Fact]
    public void UnNomeValeSeNonCeUnNumero()
    {
        var s = Settings();
        Assert.True(HomeAddress.Remember(s, true, Phone, "http", "un62.local:8765"));
        Assert.True(HomeAddress.Remember(s, true, Phone, "http", "192.168.1.10:8765"));
        Assert.Equal("http://192.168.1.10:8765", HomeAddress.Get(s));
    }

    [Fact]
    public void LaCodaTieneLocandinaELinkEMetteIlinkNellElenco()
    {
        var s = Settings();
        var t = new DateTimeOffset(2026, 11, 25, 21, 0, 0, TimeSpan.Zero);
        TelegramQueue.Add(s, 1, [new QueuedMessage(t, "Registrata: «Lei»\nLA7 Cinema", "https://image.tmdb.org/t/p/w500/x.jpg", "http://192.168.1.10:8765/opera/12"),
            new QueuedMessage(t.AddMinutes(5), "È uscita la versione 0.4.0")]);
        var items = TelegramQueue.TakeAll(s, 1);
        Assert.Equal("https://image.tmdb.org/t/p/w500/x.jpg", items[0].Photo);
        Assert.Equal("http://192.168.1.10:8765/opera/12", items[0].Link);
        Assert.Equal(("", ""), (items[1].Photo, items[1].Link));

        string text = TelegramQueue.Format(items, Rome);
        Assert.Contains("22:00 · Registrata: «Lei»\nLA7 Cinema\nhttp://192.168.1.10:8765/opera/12", text);
        Assert.DoesNotContain("image.tmdb.org", text);
    }

    [Fact]
    public void LaCodaVecchiaSenzaLocandinaSiLeggeAncora()
    {
        var s = Settings();
        s.Set("TelegramQueue", """[{"at":"2026-11-24T22:15:00+00:00","text":"Registrata: «X»"}]""");
        var m = Assert.Single(TelegramQueue.TakeAll(s));
        Assert.Equal(("Registrata: «X»", "", ""), (m.Text, m.Photo, m.Link));
    }

    static readonly DateTimeOffset Night = new(2026, 12, 14, 1, 0, 0, TimeSpan.Zero);

    static QueuedMessage Proposal(int minutes, long work, string title) =>
        new(Night.AddMinutes(minutes), $"Proposta per te: «{title}»", "https://image.tmdb.org/t/p/w500/p.jpg", $"http://192.168.1.10:8765/opera/{work}", work, "proposals", work);

    [Fact]
    public void DopoIlSilenzioLeProposteVannoUnaPerUnaIlRestoInElenco()
    {
        var items = new List<QueuedMessage>
        {
            Proposal(30, 7, "Civil War"),
            new(Night, "Registrata: «Lei»\nLA7 Cinema", "https://image.tmdb.org/t/p/w500/x.jpg", "http://192.168.1.10:8765/opera/12", null, "recording"),
            new(Night.AddMinutes(10), "Avviso: «Dune» è in TV", "", "http://192.168.1.10:8765/opera/9", 9, "alert", 9),
            new(Night.AddMinutes(20), "Altre 7 proposte per te", "", "http://192.168.1.10:8765/", null, "proposals"),   // senza opera: elenco
            new(Night.AddMinutes(40), "Spazio su disco quasi finito", Kind: "disk"),
        };
        var plan = TelegramQueue.Plan(items);
        Assert.Equal(["Registrata: «Lei»\nLA7 Cinema", "Altre 7 proposte per te", "Spazio su disco quasi finito"], plan.Summary.Select(m => m.Text));
        Assert.Equal([9L, 7L], plan.Rich.Select(m => m.DecideWork!.Value));        // dal più vecchio

        string text = TelegramQueue.Format(plan.Summary, Rome, plan.Rich.Count);
        Assert.StartsWith("3 notifiche arrivate mentre i messaggi erano in pausa:", text);
        Assert.EndsWith("Qui sotto 2 suggerimenti, uno per messaggio, con il pulsante per registrarli.", text);
        Assert.DoesNotContain("Civil War", text);
    }

    [Fact]
    public void StessaOperaUnMessaggioSoloEOltreIlTettoInElenco()
    {
        var items = Enumerable.Range(0, TelegramQueue.MaxRich + 3).Select(i => Proposal(i, 100 + i, $"Film {i}")).ToList();
        items.Add(new(Night.AddMinutes(90), "Avviso: «Film 0» è in TV", "", "", 100, "alert", 100));   // stessa opera della prima proposta
        var plan = TelegramQueue.Plan(items);
        Assert.Equal(TelegramQueue.MaxRich, plan.Rich.Count);
        Assert.Equal("Proposta per te: «Film 0»", plan.Rich[0].Text);
        Assert.Equal(3, plan.Summary.Count);                                        // oltre il tetto, senza il doppione
        Assert.All(plan.Summary, m => Assert.Contains("Proposta per te", m.Text));
    }

    [Fact]
    public void SoloSuggerimentiNessunElencoEUnoSoloSiAnnunciaAlSingolare()
    {
        var plan = TelegramQueue.Plan([Proposal(0, 1, "A"), Proposal(5, 2, "B")]);
        Assert.Empty(plan.Summary);
        Assert.Equal(2, plan.Rich.Count);

        var one = TelegramQueue.Plan([new QueuedMessage(Night, "Registrata: «X»", Kind: "recording"), Proposal(5, 2, "B")]);
        string text = TelegramQueue.Format(one.Summary, Rome, one.Rich.Count);
        Assert.StartsWith("1 notifica arrivata mentre i messaggi erano in pausa:", text);
        Assert.EndsWith("Qui sotto un suggerimento, con il pulsante per registrarlo.", text);
    }

    [Fact]
    public void LaCodaDiPrimaConRegistraVaUnaPerUnaQuellaSenzaInElenco()
    {
        var s = Settings();
        s.Set("TelegramQueue.1", """[{"at":"2026-12-13T23:00:00+00:00","text":"Proposta per te: «X»","photo":"p.jpg","link":"http://h/opera/5","recordWork":5},{"at":"2026-12-13T23:05:00+00:00","text":"Registrata: «Y»"}]""");
        var plan = TelegramQueue.Plan(TelegramQueue.TakeAll(s, 1));
        Assert.Equal(5L, Assert.Single(plan.Rich).DecideWork);
        Assert.Equal("Registrata: «Y»", Assert.Single(plan.Summary).Text);
    }
}
