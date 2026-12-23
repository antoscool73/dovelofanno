using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DoveLoFanno.Data;
using DoveLoFanno.Library;
using DoveLoFanno.Media;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Xunit.Abstractions;

namespace DoveLoFanno.Tests;

/// <summary>Taglio di pubblicità, testa e coda (23/12/2026): conti sui pezzi e file veri con ffmpeg.</summary>
[Collection("ffmpeg")]
public sealed class CutterTests(ITestOutputHelper output) : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "dlf-cut-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    // fotogrammi B e un fotogramma chiave ogni 48 (1,92 s), come i canali veri
    async Task<string> Make(MediaTools tools, string name, int seconds = 60)
    {
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, name);
        Assert.Equal(0, await tools.RunFfmpegAsync(["-hide_banner", "-nostdin", "-y", "-loglevel", "error",
            "-f", "lavfi", "-i", $"testsrc2=size=320x180:rate=25:duration={seconds}", "-f", "lavfi", "-i", $"sine=frequency=440:duration={seconds}",
            "-c:v", "libx264", "-preset", "ultrafast", "-bf", "3", "-g", "48", "-sc_threshold", "0", "-c:a", "aac", "-metadata:s:a:0", "language=ita", file],
            Path.Combine(dir, "make.log"), default));
        return file;
    }

    [Fact]
    public void PezziOrdinatiUnitiEDentroIlFile()
    {
        var cuts = Cutter.Normalize([new(50, 200), new(-5, 10), new(9, 12), new(30, 30.1), new(double.NaN, 4)], 100);
        Assert.Equal([new(0, 12), new(50, 100)], cuts);
        Assert.Equal([new(12, 50)], Cutter.Keep(cuts, 100));
        Assert.Empty(Cutter.Keep([new(0, 100)], 100));
        Assert.Equal([new(0, 100)], Cutter.Keep([], 100));
    }

    [Fact]
    public void PuntoDiRipresaSpostato()
    {
        TimeSpanS[] cuts = [new(0, 10), new(50, 60)];
        Assert.Equal(0, Cutter.MapPosition(5, cuts));                   // dentro la testa tolta
        Assert.Equal(20, Cutter.MapPosition(30, cuts));
        Assert.Equal(40, Cutter.MapPosition(55, cuts));                 // dentro la pubblicità: dove riprende il film
        Assert.Equal(60, Cutter.MapPosition(80, cuts));
    }

    [Theory]
    [InlineData("Un film d'esempio (2010).mp4")]
    [InlineData("Un film (2010).mkv")]
    public async Task TagliaSenzaPerdereFilm_OriginaleResta(string name)
    {
        var tools = HlsSimulator.FindTools();
        if (tools == null) { output.WriteLine("ffmpeg non trovato: test saltato"); return; }
        string file = await Make(tools, name);
        long size = new FileInfo(file).Length;

        var o = await Cutter.CutAsync(tools, file, [new(0, 5), new(20, 35), new(55, 60)], false, dir, Path.Combine(dir, "logs", "c1"), _ => long.MaxValue, default);

        Assert.True(o.Ok, o.Error);
        Assert.Equal(Path.Combine(dir, Path.GetFileNameWithoutExtension(name) + " (tagliato)" + Path.GetExtension(name)), o.Output);
        Assert.Equal(size, new FileInfo(file).Length);
        var p = await MediaProbe.ProbeAsync(tools, o.Output, default);
        // si tengono 35 s, più al massimo un intervallo tra fotogrammi chiave per ogni pezzo: mai meno
        Assert.InRange(p!.DurationS, 34.9, 35 + 2 * 2.1);
        Assert.Equal(("h264", "aac", "ita"), (p.VideoCodec, p.AudioCodec, p.Audio[0].Language));
        Assert.Empty(Directory.EnumerateFiles(dir, ".dlf-taglio*"));
        // l'opera riconosciuta dal nome è la stessa dell'originale
        Assert.Equal(MediaName.Parse(file).Title, MediaName.Parse(o.Output).Title);
    }

    [Fact]
    public async Task SostituisceSoloSeRiesce()
    {
        var tools = HlsSimulator.FindTools();
        if (tools == null) { output.WriteLine("ffmpeg non trovato: test saltato"); return; }
        string file = await Make(tools, "Prova.mp4", 30);
        byte[] before = await File.ReadAllBytesAsync(file);
        string log = Path.Combine(dir, "logs", "c");

        var noSpace = await Cutter.CutAsync(tools, file, [new(0, 10)], true, dir, log, _ => 1000, default);
        Assert.False(noSpace.Ok);
        Assert.Contains("spazio", noSpace.Error);
        var all = await Cutter.CutAsync(tools, file, [new(0, 30)], true, dir, log, null, default);
        Assert.False(all.Ok);
        var tiny = await Cutter.CutAsync(tools, file, [new(10.3, 10.9)], true, dir, log, null, default);   // tutto tra due fotogrammi chiave
        Assert.False(tiny.Ok);
        Assert.Equal(before, await File.ReadAllBytesAsync(file));

        var ok = await Cutter.CutAsync(tools, file, [new(0, 10)], true, dir, log, null, default);
        Assert.True(ok.Ok, ok.Error);
        Assert.Equal(file, ok.Output);
        Assert.InRange((await MediaProbe.ProbeAsync(tools, file, default))!.DurationS, 19.9, 22.1);
        Assert.False((await Cutter.CutAsync(tools, Path.Combine(dir, "make.log"), [new(0, 10)], true, dir, log, null, default)).Ok);
    }

    [Fact]
    public async Task DalloApiAllaLibreria()
    {
        var tools = HlsSimulator.FindTools();
        if (tools == null) { output.WriteLine("ffmpeg non trovato: test saltato"); return; }
        string file = await Make(tools, "Il mio film (2010).mp4");
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("DoveLoFanno:DataDir", Path.Combine(dir, "data"));
            b.UseSetting("DoveLoFanno:Ffmpeg", tools.FfmpegPath);
        });
        var http = factory.CreateClient();
        long prof = (await (await http.PostAsJsonAsync("/api/v1/profiles", new { name = "Prova", isChild = false })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.Created, (await http.PostAsJsonAsync("/api/v1/library/folders", new { path = dir, kind = "films" })).StatusCode);

        async Task<JsonElement> Until(Func<Task<JsonElement?>> read)
        {
            for (int i = 0; i < 300; i++)
            {
                if (await read() is { } v) return v;
                await Task.Delay(100);
            }
            throw new TimeoutException();
        }
        async Task<JsonElement?> Item(long id, Func<JsonElement, bool> ok)
        {
            var r = await http.GetAsync($"/api/v1/library/items/{id}?profileId={prof}");
            if (!r.IsSuccessStatusCode) return null;
            var j = await r.Content.ReadFromJsonAsync<JsonElement>();
            return ok(j) ? j : null;
        }
        Task<JsonElement> Done(long id) => Until(async () =>
            (await http.GetFromJsonAsync<JsonElement>("/api/v1/conversions")).EnumerateArray().FirstOrDefault(c => c.GetProperty("id").GetInt64() == id) is { ValueKind: JsonValueKind.Object } c
                && c.GetProperty("state").GetString() is "done" or "failed" ? c : (JsonElement?)null);

        var first = await Until(() => Item(1, j => j.GetProperty("durationS").GetInt32() == 60));
        await http.PutAsJsonAsync($"/api/v1/profiles/{prof}/items/1/progress", new { positionS = 40, durationS = 60 });

        Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsJsonAsync("/api/v1/library/items/99/cut", new { cuts = new[] { new { fromS = 0, toS = 10 } }, replace = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/v1/library/items/1/cut", new { cuts = Array.Empty<object>(), replace = false })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync("/api/v1/library/items/1/cut", new { cuts = new[] { new { fromS = 0, toS = 61 } }, replace = false })).StatusCode);

        // accanto all'originale: un file nuovo della stessa opera
        var r1 = await http.PostAsJsonAsync("/api/v1/library/items/1/cut", new { cuts = new[] { new { fromS = 0, toS = 20 } }, replace = false, profileId = prof });
        Assert.Equal(HttpStatusCode.Created, r1.StatusCode);
        var c1 = await Done((await r1.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64());
        Assert.Equal(("done", ""), (c1.GetProperty("state").GetString(), c1.GetProperty("error").GetString()));
        var copy = await Until(() => Item(2, j => j.GetProperty("durationS").GetInt32() is >= 39 and <= 43));
        Assert.Equal("Il mio film (2010) (tagliato).mp4", copy.GetProperty("fileName").GetString());
        Assert.Equal(first.GetProperty("title").GetString(), copy.GetProperty("title").GetString());

        // al posto dell'originale: stesso file della libreria, durata nuova e punto di ripresa spostato
        var r2 = await http.PostAsJsonAsync("/api/v1/library/items/1/cut", new { cuts = new[] { new { fromS = 0, toS = 20 } }, replace = true, profileId = prof });
        Assert.Equal(HttpStatusCode.Created, r2.StatusCode);
        var c2 = await Done((await r2.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64());
        Assert.Equal(("done", ""), (c2.GetProperty("state").GetString(), c2.GetProperty("error").GetString()));
        var now = await Until(() => Item(1, j => j.GetProperty("durationS").GetInt32() is >= 39 and <= 43));
        Assert.Equal(20, now.GetProperty("positionS").GetInt32());

        // foto del bot: solo le sei previste e solo un JPG; senza bot collegato 409
        string jpg = Convert.ToBase64String([0xFF, 0xD8, .. new byte[200], 0xFF, 0xD9]);
        string url = $"/api/v1/profiles/{prof}/telegram/bot-photo";
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PutAsJsonAsync(url, new { photo = "altro", jpeg = jpg })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PutAsJsonAsync(url, new { photo = "ciak", jpeg = Convert.ToBase64String(new byte[300]) })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PutAsJsonAsync(url, new { photo = "ciak", jpeg = jpg })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsync(url, null)).StatusCode);                       // come prima: senza corpo
    }

    [Fact]
    public void FileCambiatoOTaglioDoppio()
    {
        Directory.CreateDirectory(dir);
        var store = new ConversionStore(Path.Combine(dir, "dlf.db"));
        var now = DateTimeOffset.UtcNow;
        long id = store.AddCut(null, 7, "/x/a.mkv", "A", "mkv", [new(0, 12.5)], true, 1234, now);
        Assert.True(store.CutPending("/x/a.mkv"));
        var row = store.TakeNext()!;
        Assert.Equal((id, 7L, true, 1234L), (row.Id, row.ItemId, row.Replace, row.SourceSize));
        Assert.Equal([new(0, 12.5)], row.Cuts);
        store.Finish(id, true, "/x/a.mkv", "cut", "", "", now);
        Assert.False(store.CutPending("/x/a.mkv"));
        store.Add(null, "/x/b.ts", "B", "mp4", now);
        Assert.Empty(store.TakeNext()!.Cuts);
    }
}
