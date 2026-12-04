using System.Text;
using DoveLoFanno.Epg;

namespace DoveLoFanno.Tests;

public class XmltvTests
{
    const string Sample = """
        <?xml version="1.0" encoding="UTF-8"?>
        <tv>
          <channel id="Canale.5.it"><display-name>Canale 5</display-name></channel>
          <channel id="TV8.HD.it"><display-name>TV8 HD</display-name></channel>
          <programme channel="Canale.5.it" start="20261116210000 +0100" stop="20261116230000 +0100">
            <title lang="en">The Godfather</title>
            <title lang="it">Il Padrino</title>
            <desc>Una famiglia di New York. Una famiglia di New York.</desc>
            <category>Film</category><category>Drammatico</category>
            <date>1972</date>
            <credits><director>Francis Ford Coppola</director><actor>Marlon Brando</actor><actor>Al Pacino</actor></credits>
          </programme>
          <programme channel="Canale.5.it" start="20261116230000 +0100">
            <title>Tg5 Notte</title>
          </programme>
          <programme channel="Canale.5.it" start="20261117000000 +0100" stop="20261117004500 +0100">
            <title>Walker</title>
            <category>Serie TV</category>
            <episode-num system="xmltv_ns">2.9.0/1</episode-num>
          </programme>
          <programme channel="TV8.HD.it" start="20261110100000 +0100" stop="20261110110000 +0100">
            <title>Finito da giorni</title>
          </programme>
          <programme channel="TV8.HD.it" start="20261116200000 +0100" stop="20261116210000 +0100">
            <title>4 Ristoranti</title>
            <category>Intrattenimento</category>
          </programme>
        </tv>
        """;

    static readonly DateTime Now = new(2026, 11, 16, 12, 0, 0);

    [Fact]
    public void LaTramaNelPaeseNonEUnPaese()
    {
        const string xml = """
            <tv><channel id="La5.it"><display-name>La 5</display-name></channel>
              <programme channel="La5.it" start="20261116210000 +0100" stop="20261116230000 +0100"><title>A</title><country>Adattamento turco dell'omonimo cult romantico. Un patto stretto tra due amici.</country></programme>
              <programme channel="La5.it" start="20261116230000 +0100" stop="20261117010000 +0100"><title>B</title><desc>Trama.</desc><country>USA, Regno Unito</country></programme>
            </tv>
            """;
        var p = XmltvReader.Load(new MemoryStream(Encoding.UTF8.GetBytes(xml)), Now).Programmes("La5.it");
        Assert.Equal(("", "Adattamento turco dell'omonimo cult romantico. Un patto stretto tra due amici."), (p[0].Country, p[0].Desc));
        Assert.Equal(("USA, Regno Unito", "Trama."), (p[1].Country, p[1].Desc));
    }

    static EpgGuide Load() => XmltvReader.Load(new MemoryStream(Encoding.UTF8.GetBytes(Sample)), Now);

    static DateTime Local(int day, int hour, int minute = 0) =>
        new DateTimeOffset(2026, 11, day, hour, minute, 0, TimeSpan.FromHours(1)).LocalDateTime;

    [Fact]
    public void LeggeProgrammiEScartaQuelliFinitiDaPiuDiUnGiorno()
    {
        var g = Load();
        Assert.Equal(2, g.ChannelCount);
        Assert.Equal(4, g.ProgrammeCount);
        Assert.Equal(Local(17, 0, 45), g.LastStop);
    }

    [Fact]
    public void FilmCompleto()
    {
        var p = Load().Programmes("Canale.5.it")[0];
        Assert.Equal("Il Padrino", p.Title);                         // vince lang="it"
        Assert.Equal("Una famiglia di New York.", p.Desc);           // descrizione ripetuta tolta
        Assert.Equal(("Film", "Drammatico", 1972), (p.Group, p.Sub, p.Year));
        Assert.Equal("Francis Ford Coppola", p.Directors);
        Assert.Equal("Marlon Brando, Al Pacino", p.Actors);
        Assert.Equal("padrino|1972", p.WorkKey);
        Assert.Equal(Local(16, 21), p.Start);
    }

    [Fact]
    public void FineMancante_FinisceQuandoIniziaIlSuccessivo()
    {
        var p = Load().Programmes("Canale.5.it")[1];
        Assert.Equal(Local(17, 0), p.Stop);
        Assert.Equal("Notizie", p.Group);
    }

    [Fact]
    public void EpisodioXmltvNsContatoDaZero()
    {
        var p = Load().Programmes("Canale.5.it")[2];
        Assert.Equal("S3 E10", p.Episode);
        Assert.Equal("walker|s3 e10", p.WorkKey);
    }

    [Theory]
    [InlineData("Canale.5.it", "Canale 5", "Canale.5.it")]
    [InlineData("Canale5.it", "", "Canale.5.it")]
    [InlineData("Tv8.it", "TV8", "TV8.HD.it")]
    [InlineData("", "Rai 1", null)]
    public void AbbinamentoDeiCanali(string tvgId, string name, string? expected)
    {
        Assert.Equal(expected, Load().Resolve(tvgId, name));
    }

    [Fact]
    public void RicercaSenzaAccentiNeMaiuscoleAncheTraGliAttori()
    {
        var g = Load();
        var all = g.ChannelIds.ToList();
        Assert.Single(g.Search(all, "pacino", null, null, 0, Now, Now.AddDays(2), 0));
        Assert.Single(g.Search(all, "ristoranti", "Intrattenimento", null, 0, Now, Now.AddDays(2), 0));
        Assert.Empty(g.Search(all, null, "Film", null, 7, Now, Now.AddDays(2), 0)); // nessun servizio voti
    }

    [Fact]
    public void FileNonXmltv()
    {
        var ex = Assert.Throws<InvalidDataException>(() => XmltvReader.Load(new MemoryStream("<html/>"u8.ToArray()), Now));
        Assert.Contains("XMLTV", ex.Message);
    }

    [Theory]
    [InlineData("L' Amica", "amica")]
    [InlineData("L'amica", "amica")]
    [InlineData("Il Padrino", "padrino")]
    [InlineData("Città degli angeli", "citta degli angeli")]
    public void TitleKey(string title, string expected) => Assert.Equal(expected, Titles.TitleKey(title));

    // 04/12/2026: Sky scrive «1^TV» e «(Diretta)» nel titolo; X Factor finiva in tre serie diverse in Plex
    [Theory]
    [InlineData("X Factor 1^TV", "X Factor")]
    [InlineData("X Factor (Diretta)", "X Factor")]
    [InlineData("Cortesie per gli ospiti - 1^TV", "Cortesie per gli ospiti")]
    [InlineData("Cash or Trash - Chi offre di piu'? - 1^TV", "Cash or Trash - Chi offre di piu'?")]
    [InlineData("Babylon Berlin (Prima TV)", "Babylon Berlin")]
    [InlineData("Il film (Replica) 1^TV", "Il film")]
    [InlineData("Vita in diretta", "Vita in diretta")]
    [InlineData("Court Cam: processi in diretta", "Court Cam: processi in diretta")]
    [InlineData("1^TV", "1^TV")]
    [InlineData("X Factor", "X Factor")]
    public void TitoloSenzaEtichetteDelPassaggio(string title, string expected) =>
        Assert.Equal(expected, Titles.WithoutBroadcastTags(title));

    [Fact]
    public void LaGuidaTogliLeEtichetteMaLOracoloNo()
    {
        string xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <tv><channel id="TV8.it"><display-name>TV8</display-name></channel>
            <programme channel="TV8.it" start="20261201214000 +0100" stop="20261202003000 +0100"><title>X Factor 1^TV</title></programme></tv>
            """;
        var now = new DateTime(2026, 12, 1, 12, 0, 0);
        Assert.Equal("X Factor", XmltvReader.Load(new MemoryStream(Encoding.UTF8.GetBytes(xml)), now).Programmes("TV8.it").Single().Title);
        Assert.Equal("X Factor 1^TV", XmltvReader.Load(new MemoryStream(Encoding.UTF8.GetBytes(xml)), now, rawTitles: true).Programmes("TV8.it").Single().Title);
    }

    [Theory]
    [InlineData("Rai 1 HD  101", "rai1")]
    [InlineData("Rai.1.HD..101.it", "rai1")]
    [InlineData("TV8.HD.it", "tv8")]
    public void ChannelKey(string name, string expected) => Assert.Equal(expected, Titles.ChannelKey(name));
}
