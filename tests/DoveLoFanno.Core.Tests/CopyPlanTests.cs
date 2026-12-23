using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DoveLoFanno.Library;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit.Abstractions;

namespace DoveLoFanno.Tests;

/// <summary>Spazio della copia per il browser, detto prima di farla, e copie cancellate da fuori (23/12/2026).</summary>
[Collection("ffmpeg")]
public sealed class CopyPlanTests(ITestOutputHelper output) : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory("dlf-copia-").FullName;
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    static ProbeInfo Film(int w, int h, double seconds, int tracks) =>
        new(seconds, "matroska,webm", "hevc", "aac", w, h, [.. Enumerable.Range(0, tracks).Select(i => new TrackInfo(i, "aac", "ita", ""))], []);

    [Fact]
    public void StimaPerEccesso()
    {
        // senza ricodificare il video la copia pesa come l'originale
        Assert.Equal(5_000, CopyPlan.Estimate(Playback.Audio, 5_000, Film(1920, 1080, 60, 1)));
        // Inception: misurati 3,1 GB di video più due tracce audio (0,4); la stima sta sopra senza esagerare
        Assert.InRange(CopyPlan.Estimate(Playback.Full, 2_585_261_327, Film(1920, 800, 8888, 2)) / 1e9, 3.6, 5);
        // Robin Hood 512x384: misurati 0,56 GB in 5000 s circa
        Assert.InRange(CopyPlan.Estimate(Playback.Full, 710_000_000, Film(512, 384, 5000, 1)) / 1e9, 0.6, 0.9);
    }

    [Fact]
    public void SpazioCheRestaConLeCopieInCoda()
    {
        const long GB = 1_000_000_000;
        Assert.Equal(new CopyPlan("full", 4, 100, 93, true, false), CopyPlan.For(Playback.Full, 4 * GB, 100 * GB, 3 * GB, 10));
        Assert.Equal(new CopyPlan("audio", 4, 12, 8, true, true), CopyPlan.For(Playback.Audio, 4 * GB, 12 * GB, 0, 10));
        Assert.False(CopyPlan.For(Playback.Remux, 4 * GB, 7 * GB, 3 * GB, 10).Fits);        // da sola ci starebbe, con quella in coda no
        // sotto lo spazio da lasciare non parte; a zero resta la riserva di 1 GB
        Assert.Equal((true, 10d), (CopyPlan.For(Playback.Remux, 4 * GB, 14 * GB, 0, 10, 10).Fits, CopyPlan.For(Playback.Remux, 4 * GB, 14 * GB, 0, 10, 10).MinFreeGb));
        Assert.False(CopyPlan.For(Playback.Remux, 4 * GB, 13_900_000_000, 0, 10, 10).Fits);
        Assert.True(CopyPlan.For(Playback.Remux, 4 * GB, null, 0, 10, 10).Fits);
        Assert.Equal((true, false, null), (CopyPlan.For(Playback.Remux, 4 * GB, null, 0, 10).Fits, CopyPlan.For(Playback.Remux, 4 * GB, null, 0, 10).Low, CopyPlan.For(Playback.Remux, 4 * GB, null, 0, 10).AfterGb));
    }

    [Fact]
    public async Task DallApi()
    {
        var tools = HlsSimulator.FindTools();
        if (tools == null) { output.WriteLine("ffmpeg non trovato: test saltato"); return; }
        string films = Directory.CreateDirectory(Path.Combine(dir, "film")).FullName, file = Path.Combine(films, "Il mio film (2010).mkv");
        Assert.Equal(0, await tools.RunFfmpegAsync(["-hide_banner", "-y", "-f", "lavfi", "-i", "testsrc2=size=320x180:rate=25:duration=90", "-f", "lavfi", "-i", "sine=duration=90",
            "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "ac3", file], Path.Combine(dir, "a.log"), CancellationToken.None));
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("DoveLoFanno:DataDir", Path.Combine(dir, "data"));
            b.UseSetting("DoveLoFanno:Ffmpeg", tools.FfmpegPath);
        });
        var http = factory.CreateClient();
        long prof = (await (await http.PostAsJsonAsync("/api/v1/profiles", new { name = "Prova", isChild = false })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.Created, (await http.PostAsJsonAsync("/api/v1/library/folders", new { path = films, kind = "films" })).StatusCode);
        async Task<JsonElement> State(string wanted)
        {
            for (int i = 0; i < 300; i++, await Task.Delay(100))
            {
                var r = await http.GetAsync("/api/v1/library/items/1");
                if (r.IsSuccessStatusCode && await r.Content.ReadFromJsonAsync<JsonElement>() is var j && j.GetProperty("copyState").GetString() == wanted) return j;
            }
            throw new TimeoutException(wanted);
        }
        await State("needed");
        // meno spazio di quello da lasciare: non parte e lo dice; il valore di partenza è 10 GB
        async Task MinFree(int gb) => Assert.Equal(HttpStatusCode.OK, (await http.PutAsJsonAsync("/api/v1/settings/general", new { minFreeGb = gb })).StatusCode);
        Assert.Equal(10, (await http.GetFromJsonAsync<JsonElement>("/api/v1/settings/general")).GetProperty("minFreeGb").GetInt32());
        await MinFree(10_000);
        var refused = await http.PostAsync("/api/v1/library/items/1/prepare", null);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("10000 GB da lasciare", await refused.Content.ReadAsStringAsync());
        await MinFree(0);
        string std = Path.Combine(dir, "data", "registrazioni", "copie-browser");
        var plan = await http.GetFromJsonAsync<JsonElement>("/api/v1/library/items/1/prepare");
        Assert.Equal("audio", plan.GetProperty("how").GetString());
        Assert.True(plan.GetProperty("afterGb").GetDouble() <= plan.GetProperty("freeGb").GetDouble());
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync("/api/v1/library/items/99/prepare")).StatusCode);

        Assert.Equal(HttpStatusCode.Accepted, (await http.PostAsync("/api/v1/library/items/1/prepare", null)).StatusCode);
        await State("done");
        Assert.True(File.Exists(Path.Combine(std, "1.mp4")));                              // nella cartella delle registrazioni
        Assert.Equal("*", File.ReadAllText(Path.Combine(std, ".plexignore")).Trim());
        Assert.True(File.Exists(Path.Combine(std, ".ignore")));
        Assert.False(Directory.Exists(Path.Combine(dir, "data", "browser")));
        await http.PutAsJsonAsync($"/api/v1/profiles/{prof}/items/1/progress", new { positionS = 45, durationS = 90 });
        Task<List<JsonElement>?> Cont() => http.GetFromJsonAsync<List<JsonElement>>($"/api/v1/profiles/{prof}/continue");
        Assert.Equal("done", Assert.Single((await Cont())!).GetProperty("copyState").GetString());

        // copia cancellata da un'altra parte a server acceso: l'elenco lo dice subito, senza aprire il film né scansionare
        File.Delete(Path.Combine(std, "1.mp4"));
        var c = Assert.Single((await Cont())!);
        Assert.Equal(("needed", false, 45), (c.GetProperty("copyState").GetString(), c.GetProperty("playable").GetBoolean(), c.GetProperty("positionS").GetInt32()));
        Assert.Equal(HttpStatusCode.Accepted, (await http.PostAsync("/api/v1/library/items/1/prepare", null)).StatusCode);
        await State("done");                                                              // e si rifà

        // disco delle registrazioni non montato (cartella vuota): la copia non è persa e non se ne fanno altre
        string rec = Path.GetDirectoryName(std)!, unmounted = rec + ".smontato";
        Directory.Move(rec, unmounted);
        Directory.CreateDirectory(rec);
        Assert.Equal("done", Assert.Single((await Cont())!).GetProperty("copyState").GetString());
        Assert.False((await http.GetFromJsonAsync<JsonElement>("/api/v1/library/copies")).GetProperty("reachable").GetBoolean());
        Directory.Delete(rec);
        Directory.Move(unmounted, rec);
        Assert.True((await http.GetFromJsonAsync<JsonElement>("/api/v1/library/copies")).GetProperty("isDefault").GetBoolean());

        // cartella scelta: non dentro i film, deve esistere; le copie nuove vanno lì, le vecchie restano
        async Task<HttpStatusCode> Folder(string path) => (await http.PutAsJsonAsync("/api/v1/library/copies/folder", new { path })).StatusCode;
        Assert.Equal(HttpStatusCode.BadRequest, await Folder(Directory.CreateDirectory(Path.Combine(films, "copie")).FullName));
        Assert.Equal(HttpStatusCode.BadRequest, await Folder(Path.Combine(dir, "manca")));
        Assert.Equal(HttpStatusCode.BadRequest, await Folder("relativa"));
        string nas = Directory.CreateDirectory(Path.Combine(dir, "nas")).FullName;
        File.WriteAllText(Path.Combine(nas, "1.mp4"), "di un altro server");
        Assert.Equal(HttpStatusCode.OK, await Folder(nas));
        async Task<JsonElement> Copies() => await http.GetFromJsonAsync<JsonElement>("/api/v1/library/copies");
        var one = Assert.Single((await Copies()).GetProperty("copies").EnumerateArray());
        Assert.Equal(["Prova"], one.GetProperty("watchingBy").EnumerateArray().Select(x => x.GetString()));

        // cancellare la copia: l'originale e il punto di visione restano
        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync("/api/v1/library/items/1/copy")).StatusCode);
        Assert.False(File.Exists(Path.Combine(std, "1.mp4")));
        Assert.True(File.Exists(file));
        Assert.Equal(("needed", 45), (Assert.Single((await Cont())!).GetProperty("copyState").GetString(), (await Cont())![0].GetProperty("positionS").GetInt32()));
        Assert.Equal(HttpStatusCode.NotFound, (await http.DeleteAsync("/api/v1/library/items/1/copy")).StatusCode);

        Assert.Equal(HttpStatusCode.Accepted, (await http.PostAsync("/api/v1/library/items/1/prepare", null)).StatusCode);
        await State("done");
        Assert.True(File.Exists(Path.Combine(nas, "1_2.mp4")));
        Assert.Equal("di un altro server", File.ReadAllText(Path.Combine(nas, "1.mp4")));   // il file già lì non si tocca

        // NAS spento: la copia non è persa, ma non si cancella e non se ne fanno altre
        string away = nas + ".spento";
        Directory.Move(nas, away);
        Directory.CreateDirectory(nas);                                                   // il punto di montaggio resta, vuoto
        var off = await Copies();
        Assert.False(off.GetProperty("reachable").GetBoolean());
        Assert.Equal(JsonValueKind.Null, Assert.Single(off.GetProperty("copies").EnumerateArray()).GetProperty("sizeGb").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, (await http.DeleteAsync("/api/v1/library/items/1/copy")).StatusCode);
        Directory.Delete(nas);
        Directory.Move(away, nas);
        Assert.Equal(HttpStatusCode.NoContent, (await http.DeleteAsync("/api/v1/library/items/1/copy")).StatusCode);
        Assert.False(File.Exists(Path.Combine(nas, "1_2.mp4")));

        // la libreria non prende le copie per film nuovi, nemmeno aggiungendo la cartella che le contiene
        File.Copy(file, Path.Combine(nas, "Altro film (2011).mkv"));
        Assert.Equal(HttpStatusCode.Created, (await http.PostAsJsonAsync("/api/v1/library/folders", new { path = nas, kind = "films" })).StatusCode);
        for (int i = 0; i < 300; i++, await Task.Delay(100))
            if ((await http.GetFromJsonAsync<JsonElement>("/api/v1/library/folders")).EnumerateArray().Last().GetProperty("lastScannedAt").ValueKind != JsonValueKind.Null) break;
        Assert.Equal(0, (await http.GetFromJsonAsync<JsonElement>("/api/v1/library/folders")).EnumerateArray().Last().GetProperty("files").GetInt32());
    }
}
