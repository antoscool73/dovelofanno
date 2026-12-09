using System.Net;
using System.Text;
using DoveLoFanno.Server;

namespace DoveLoFanno.Tests;

/// <summary>Logo e descrizioni messi al bot dell'utente al collegamento (09/12/2026), con un Telegram finto.</summary>
public sealed class TelegramBotTests
{
    sealed class FakeTelegram(int photos, string shortDescription, string description) : HttpMessageHandler
    {
        public readonly List<string> Calls = [];
        public string PhotoField = "", LogoName = "", LogoType = "";
        public byte[] Logo = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            string method = req.RequestUri!.Segments[^1];
            Calls.Add(method);
            string result = method switch
            {
                "getMe" => """{"id":4242,"is_bot":true,"username":"prova_bot"}""",
                "getUserProfilePhotos" => $$"""{"total_count":{{photos}},"photos":[]}""",
                "getMyShortDescription" => $$"""{"short_description":"{{shortDescription}}"}""",
                "getMyDescription" => $$"""{"description":"{{description}}"}""",
                _ => "true",
            };
            if (method == "setMyProfilePhoto")
            {
                var form = (MultipartFormDataContent)req.Content!;
                foreach (var part in form)
                {
                    string name = part.Headers.ContentDisposition!.Name!.Trim('"');
                    if (name == "photo") PhotoField = await part.ReadAsStringAsync(ct);
                    if (name == "logo")
                    {
                        LogoName = part.Headers.ContentDisposition.FileName!.Trim('"');
                        LogoType = part.Headers.ContentType!.MediaType!;
                        Logo = await part.ReadAsByteArrayAsync(ct);
                    }
                }
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent($$"""{"ok":true,"result":{{result}}}""", Encoding.UTF8, "application/json"),
            };
        }
    }

    [Fact]
    public async Task UnBotNuovoPrendeLogoEDescrizioni()
    {
        var tg = new FakeTelegram(0, "", "");
        string done = await Telegram.DressBotAsync(new HttpClient(tg), "123:abc", CancellationToken.None);

        Assert.Equal("foto, descrizione breve, descrizione", done);
        Assert.Contains("setMyProfilePhoto", tg.Calls);
        Assert.Equal("""{"type":"static","photo":"attach://logo"}""", tg.PhotoField);
        Assert.Equal("image/jpeg", tg.LogoType);
        Assert.Equal("dovelofanno.jpg", tg.LogoName);
        Assert.True(tg.Logo.Length > 1000);
        Assert.Equal(new byte[] { 0xFF, 0xD8 }, tg.Logo[..2]);                 // è davvero un JPG
        Assert.Contains("setMyShortDescription", tg.Calls);
        Assert.Contains("setMyDescription", tg.Calls);
        Assert.True(Telegram.ShortDescription.Length <= 120);
        Assert.True(Telegram.Description.Length <= 512);
    }

    [Fact]
    public async Task FotoEDescrizioniDellUtenteRestano()
    {
        var tg = new FakeTelegram(1, "la mia", "il mio bot");
        string done = await Telegram.DressBotAsync(new HttpClient(tg), "123:abc", CancellationToken.None);

        Assert.Equal("", done);
        Assert.DoesNotContain(tg.Calls, c => c.StartsWith("set", StringComparison.Ordinal));
    }
}
