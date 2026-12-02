using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DoveLoFanno.Data;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace DoveLoFanno.Tests;

/// <summary>Registro delle azioni fatte sul server (02/12/2026).</summary>
public sealed class AuditTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "dlf-audit-" + Guid.NewGuid().ToString("N"));
    static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    public AuditTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void RigheAPagineFiltriEPulizia()
    {
        var a = new AuditStore(Path.Combine(dir, "dlf.db"));
        a.Add(Now.AddDays(-100), 1, "Antonio", "192.168.1.5", "Firefox", "POST", "/api/v1/recordings", "vecchia", 201);
        for (int i = 0; i < 5; i++)
            a.Add(Now.AddMinutes(i), i % 2 == 0 ? 1 : 2, i % 2 == 0 ? "Antonio" : "Giulia", "192.168.1.5", "Firefox", "DELETE", $"/api/v1/recordings/{i}", "Annulla", i == 3 ? 404 : 204);

        var p1 = a.List(limit: 2);
        Assert.Equal(["/api/v1/recordings/4", "/api/v1/recordings/3"], p1.Items.Select(r => r.Path));
        Assert.NotNull(p1.Next);
        var p2 = a.List(before: p1.Next, limit: 2);
        Assert.Equal(["/api/v1/recordings/2", "/api/v1/recordings/1"], p2.Items.Select(r => r.Path));

        Assert.All(a.List(profileId: 2).Items, r => Assert.Equal("Giulia", r.ProfileName));
        Assert.Equal(2, a.List(profileId: 2).Items.Count);
        Assert.Equal(5, a.List(since: Now.AddDays(-1)).Items.Count);
        Assert.Equal(404, Assert.Single(a.List(onlyErrors: true).Items).Status);

        Assert.Equal(1, a.Purge(Now));                          // oltre 90 giorni
        var all = a.List();
        Assert.Equal(5, all.Items.Count);
        Assert.Null(all.Next);
    }

    [Fact]
    public async Task IlServerRegistraLeAzioniESoloGliAdultiLeLeggono()
    {
        var tools = HlsSimulator.FindTools();
        if (tools == null) return;                // come gli altri test dell'API: serve ffmpeg
        await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseSetting("DoveLoFanno:DataDir", dir);
            b.UseSetting("DoveLoFanno:Ffmpeg", tools.FfmpegPath);
        });
        var http = factory.CreateClient();
        long adult = (await (await http.PostAsJsonAsync("/api/v1/profiles", new { name = "Grande", isChild = false })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
        http.DefaultRequestHeaders.Add("X-DLF-Profile", adult.ToString(System.Globalization.CultureInfo.InvariantCulture));
        long child = (await (await http.PostAsJsonAsync("/api/v1/profiles", new { name = "Piccolo", isChild = true })).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
        await http.GetAsync("/api/v1/profiles");                                                            // le letture non si registrano
        Assert.Equal(HttpStatusCode.NotFound, (await http.DeleteAsync("/api/v1/recordings/999999")).StatusCode); // anche quelle non riuscite sì
        await http.PutAsJsonAsync("/api/v1/auth/password", new { current = (string?)null, password = "segretissima 42" });

        var page = await http.GetFromJsonAsync<JsonElement>("/api/v1/audit");
        var items = page.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(4, items.Count);
        Assert.Equal("PUT", items[0].GetProperty("method").GetString());
        Assert.Equal(404, items[1].GetProperty("status").GetInt32());
        Assert.Equal("POST", items[2].GetProperty("method").GetString());
        Assert.Equal("Grande", items[2].GetProperty("profileName").GetString());
        Assert.False(string.IsNullOrEmpty(items[2].GetProperty("action").GetString()));                     // la descrizione dell'endpoint
        Assert.Equal(JsonValueKind.Null, items[3].GetProperty("profileId").ValueKind);                      // il primo profilo: nessuno era attivo
        Assert.DoesNotContain("segretissima", await http.GetStringAsync("/api/v1/audit"));                  // mai il contenuto delle richieste

        var asChild = new HttpRequestMessage(HttpMethod.Get, "/api/v1/audit");
        asChild.Headers.Add("X-DLF-Profile", child.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(HttpStatusCode.Forbidden, (await http.SendAsync(asChild)).StatusCode);
        var nobody = factory.CreateClient();
        nobody.DefaultRequestHeaders.Add("Cookie", "x=y");
        Assert.Equal(HttpStatusCode.Unauthorized, (await nobody.GetAsync("/api/v1/audit")).StatusCode);    // con la password serve l'accesso
    }
}
