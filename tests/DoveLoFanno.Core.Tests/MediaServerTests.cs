using System.Net;
using System.Text;
using DoveLoFanno.Library;

namespace DoveLoFanno.Tests;

/// <summary>
/// Plex e Jellyfin avvisati a fine registrazione (10/12/2026): dalla cartella della registrazione alle librerie e ai
/// percorsi come li vede il media server, e le chiamate a Plex e Jellyfin (con server finti).
/// </summary>
public sealed class MediaServerTests
{
    const string Rec = "/recordings";
    static string Folder(params string[] parts) => Path.Combine([Rec, .. parts]);

    static readonly MediaLibrary NasFilm = new("1", "Film del NAS", "movie", ["/nas/Film"]);
    static readonly MediaLibrary RecFilm = new("2", "Film registrati", "movie", ["/media/registrazioni/Film"]);
    static readonly MediaLibrary RecSeries = new("3", "Serie registrate", "show", ["/media/registrazioni/Serie TV", "/media/registrazioni/Programmi"]);
    static readonly MediaLibrary Music = new("4", "Musica", "other", ["/media/musica"]);

    [Fact]
    public void CartellaDellaLibreriaCheFinisceComeLaRegistrazione()
    {
        var r = MediaPaths.For([NasFilm, RecFilm, RecSeries, Music], Rec, Folder("Film", "Salt (2010)"), null);
        // anche il NAS ha una cartella «Film»: avvisarlo di una cartella che lì non c'è non fa danni
        Assert.Equal(["/nas/Film/Salt (2010)", "/media/registrazioni/Film/Salt (2010)"], r.Select(x => x.Path));

        var s = Assert.Single(MediaPaths.For([NasFilm, RecFilm, RecSeries], Rec, Folder("Serie TV", "X Factor", "Stagione 20"), null));
        Assert.Equal(("3", "/media/registrazioni/Serie TV/X Factor/Stagione 20"), (s.Library.Id, s.Path));
    }

    [Fact]
    public void CartellaDelleRegistrazioniScrittaDallUtente()
    {
        // UN62: DoveLoFanno scrive in /recordings, Plex legge la stessa cartella come /media/registrazioni
        var all = new MediaLibrary("9", "Registrazioni", "movie", ["/media/registrazioni"]);
        var r = Assert.Single(MediaPaths.For([NasFilm, all], Rec, Folder("Film", "Salt (2010)"), "/media/registrazioni/"));
        Assert.Equal(("9", "/media/registrazioni/Film/Salt (2010)"), (r.Library.Id, r.Path));

        // Plex su Windows
        var win = new MediaLibrary("5", "Film", "movie", [@"D:\Registrazioni\Film"]);
        var w = Assert.Single(MediaPaths.For([win], Rec, Folder("Film", "Lei (2013)"), @"D:\Registrazioni"));
        Assert.Equal(@"D:\Registrazioni\Film\Lei (2013)", w.Path);
    }

    [Fact]
    public void SenzaCartelleRiconoscibiliLeLibrerieDelTipoGiusto()
    {
        var all = new MediaLibrary("9", "Tutto", "movie", ["/data/tv"]);
        var shows = new MediaLibrary("8", "Serie", "show", ["/data/serie"]);
        var film = MediaPaths.For([all, shows, Music], Rec, Folder("Film", "Salt (2010)"), null);
        Assert.Equal([("9", (string?)null)], film.Select(x => (x.Library.Id, x.Path)));
        var prog = MediaPaths.For([all, shows, Music], Rec, Folder("Programmi", "Report"), null);
        Assert.Equal(["8"], prog.Select(x => x.Library.Id));
        // tutte le registrazioni: film e serie, mai la musica
        Assert.Equal(["9", "8"], MediaPaths.For([all, shows, Music], Rec, Rec, null).Select(x => x.Library.Id));
        // una cartella fuori dalle registrazioni non si avvisa
        Assert.Empty(MediaPaths.For([all], Rec, "/altrove/Film", null));
    }

    sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Url, string Body, string Headers)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            string body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(ct);
            Calls.Add((request.Method, request.RequestUri!.OriginalString, body, request.Headers.ToString()));
            return answer(request);
        }
    }

    static HttpResponseMessage Json(string json, HttpStatusCode code = HttpStatusCode.OK) =>
        new(code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task PlexPinServerELibrerie()
    {
        var fake = new Fake(req => req.RequestUri!.AbsolutePath switch
        {
            "/api/v2/pins" => Json("""{"id":42,"code":"abcd1234"}"""),
            "/api/v2/pins/42" => Json("""{"id":42,"code":"abcd1234","authToken":"tok-utente"}"""),
            "/api/v2/resources" => Json("""
                [{"name":"Lettore","provides":"player","connections":[]},
                 {"name":"casa","provides":"server","clientIdentifier":"m1","accessToken":"tok-server","connections":[
                   {"uri":"https://1-2-3-4.abc.plex.direct:32400","address":"82.1.2.3","port":32400,"local":false,"relay":false},
                   {"uri":"https://192-168-1-10.abc.plex.direct:32400","address":"192.168.1.10","port":32400,"local":true,"relay":false},
                   {"uri":"https://relay.plex.direct:8443","address":"1.1.1.1","port":8443,"local":false,"relay":true}]}]
                """),
            "/identity" => req.RequestUri.Host == "192.168.1.10" ? Json("""{"MediaContainer":{}}""") : throw new HttpRequestException("giù"),
            "/library/sections" => Json("""
                {"MediaContainer":{"Directory":[
                  {"key":"1","title":"Film","type":"movie","Location":[{"id":1,"path":"/media/registrazioni/Film"},{"id":2,"path":"/nas/Film"}]},
                  {"key":"2","title":"Musica","type":"artist","Location":[{"id":3,"path":"/media/musica"}]}]}}
                """),
            _ => new HttpResponseMessage(HttpStatusCode.OK),
        });
        var plex = new PlexClient(new HttpClient(fake), "cid", "0.7.0");

        var pin = await plex.CreatePinAsync(default);
        Assert.Equal((42L, "abcd1234"), (pin.Id, pin.Code));
        Assert.StartsWith("https://app.plex.tv/auth#?clientID=cid&code=abcd1234", pin.AuthUrl, StringComparison.Ordinal);
        Assert.Contains("X-Plex-Client-Identifier: cid", fake.Calls[0].Headers, StringComparison.Ordinal);
        Assert.Equal("tok-utente", await plex.PinTokenAsync(42, default));

        var server = Assert.Single(await plex.ServersAsync("tok-utente", default));
        Assert.Equal(("casa", "tok-server"), (server.Name, server.Token));
        Assert.Equal("http://192.168.1.10:32400", server.Urls[0]);                    // casa prima, numerico prima
        Assert.DoesNotContain(server.Urls, u => u.Contains("relay", StringComparison.Ordinal));
        string? url = await plex.ReachableAsync(server, default);
        Assert.Equal("http://192.168.1.10:32400", url);

        var libs = await plex.LibrariesAsync(url!, server.Token, default);
        Assert.Equal([("Film", "movie"), ("Musica", "other")], libs.Select(l => (l.Title, l.Kind)));
        Assert.Equal(["/media/registrazioni/Film", "/nas/Film"], libs[0].Locations);

        await plex.RefreshAsync(url!, server.Token, libs[0], "/media/registrazioni/Film/Salt (2010)", default);
        var call = fake.Calls[^1];
        Assert.Equal("http://192.168.1.10:32400/library/sections/1/refresh?path=%2Fmedia%2Fregistrazioni%2FFilm%2FSalt%20%282010%29", call.Url);
        Assert.Contains("X-Plex-Token: tok-server", call.Headers, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PlexPinNonAncoraApprovato()
    {
        var plex = new PlexClient(new HttpClient(new Fake(_ => Json("""{"id":42,"code":"abcd","authToken":null}"""))), "cid", "0.7.0");
        Assert.Null(await plex.PinTokenAsync(42, default));
    }

    [Fact]
    public async Task JellyfinQuickConnectELibrerie()
    {
        bool approved = false;
        var fake = new Fake(req => req.RequestUri!.AbsolutePath switch
        {
            "/QuickConnect/Initiate" => Json("""{"Authenticated":false,"Secret":"s3cr3t","Code":"123456"}"""),
            "/QuickConnect/Connect" => Json(approved ? """{"Authenticated":true}""" : """{"Authenticated":false}"""),
            "/Users/AuthenticateWithQuickConnect" => Json("""{"AccessToken":"jtok","User":{"Name":"antonio","Policy":{"IsAdministrator":true}}}"""),
            "/Library/VirtualFolders" => Json("""
                [{"Name":"Film","ItemId":"f1","CollectionType":"movies","Locations":["/media/registrazioni/Film"]},
                 {"Name":"Serie","ItemId":"s1","CollectionType":"tvshows","Locations":["/media/registrazioni/Serie TV"]},
                 {"Name":"Musica","ItemId":"m1","CollectionType":"music","Locations":["/media/musica"]}]
                """),
            _ => new HttpResponseMessage(HttpStatusCode.NoContent),
        });
        var jf = new JellyfinClient(new HttpClient(fake), "http://jelly:8096/", "dev1", "0.7.0");

        var qc = await jf.InitiateAsync(default);
        Assert.Equal(("s3cr3t", "123456"), (qc.Secret, qc.Code));
        Assert.Contains("MediaBrowser Client=\"DoveLoFanno\"", fake.Calls[0].Headers, StringComparison.Ordinal);
        Assert.Null(await jf.QuickConnectTokenAsync(qc.Secret, default));
        approved = true;
        var t = await jf.QuickConnectTokenAsync(qc.Secret, default);
        Assert.Equal(("jtok", "antonio", true), t);
        Assert.Contains("\"Secret\":\"s3cr3t\"", fake.Calls[^1].Body, StringComparison.Ordinal);

        var libs = await jf.LibrariesAsync("jtok", default);
        Assert.Equal([("Film", "movie"), ("Serie", "show"), ("Musica", "other")], libs.Select(l => (l.Title, l.Kind)));

        await jf.RefreshAsync("jtok", libs[0], "/media/registrazioni/Film/Salt (2010)", default);
        Assert.Equal("http://jelly:8096/Library/Media/Updated", fake.Calls[^1].Url);
        Assert.Contains("/media/registrazioni/Film/Salt (2010)", fake.Calls[^1].Body, StringComparison.Ordinal);
        Assert.Contains("Token=\"jtok\"", fake.Calls[^1].Headers, StringComparison.Ordinal);
        await jf.RefreshAsync("jtok", libs[1], null, default);
        Assert.Equal("http://jelly:8096/Items/s1/Refresh?Recursive=true", fake.Calls[^1].Url);
    }

    [Fact]
    public async Task JellyfinConQuickConnectSpento()
    {
        var jf = new JellyfinClient(new HttpClient(new Fake(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized))), "http://jelly:8096", "dev1", "0.7.0");
        var ex = await Assert.ThrowsAsync<MediaServerException>(() => jf.InitiateAsync(default));
        Assert.Contains("Quick Connect", ex.Message, StringComparison.Ordinal);
    }
}
