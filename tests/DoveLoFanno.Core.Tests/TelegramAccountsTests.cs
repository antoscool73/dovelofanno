using DoveLoFanno.Data;
using Microsoft.Data.Sqlite;

namespace DoveLoFanno.Tests;

/// <summary>Un bot Telegram per profilo, collegamento con /start, migrazione e orari di silenzio per profilo (10/12/2026).</summary>
public sealed class TelegramAccountsTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "dlf-tga-" + Guid.NewGuid().ToString("N"));
    static readonly DateTimeOffset Now = new(2026, 12, 10, 20, 0, 0, TimeSpan.Zero);

    public TelegramAccountsTests() => Directory.CreateDirectory(dir);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    string Db => Path.Combine(dir, "dlf.db");
    SettingsStore Settings() => new(Db);

    (ProfileStore Store, long Antonio, long Sofia) Profiles()
    {
        var p = new ProfileStore(Db);
        long a = p.Create("Antonio", false, null, null, Now).Id;
        long s = p.Create("Sofia", false, null, null, Now).Id;
        return (p, a, s);
    }

    [Fact]
    public void IlCollegamentoFinisceSoloConIlCodiceGiusto()
    {
        var s = Settings();
        string code = TelegramAccounts.Start(s, 1, "111:aaa", "casa_bot", Now);
        var a = TelegramAccounts.Get(s, 1);
        Assert.True(a.Pending);
        Assert.False(a.Linked);
        Assert.Equal(Now + TelegramAccounts.CodeLife, a.CodeUntil);
        Assert.Matches("^[0-9a-f]{16}$", code);       // caratteri ammessi nel parametro di t.me/bot?start=

        Assert.False(TelegramAccounts.Complete(s, 1, "sbagliato", "555", Now));
        Assert.False(TelegramAccounts.Complete(s, 1, code, "555", Now + TelegramAccounts.CodeLife + TimeSpan.FromSeconds(1)));
        Assert.True(TelegramAccounts.Get(s, 1).Pending);

        Assert.True(TelegramAccounts.Complete(s, 1, code, "555", Now.AddMinutes(10)));
        a = TelegramAccounts.Get(s, 1);
        Assert.True(a.Linked);
        Assert.Equal(("555", "", (DateTimeOffset?)null), (a.Chat, a.Code, a.CodeUntil));
        Assert.False(TelegramAccounts.Complete(s, 1, code, "666", Now.AddMinutes(11)));     // il codice vale una volta
        Assert.Equal("555", TelegramAccounts.Get(s, 1).Chat);
        // ricollegando lo stesso bot il punto di lettura resta; con un bot diverso si riparte
        TelegramAccounts.SetOffset(s, 1, 9001);
        TelegramAccounts.Start(s, 1, "111:aaa", "casa_bot", Now);
        Assert.Equal(9001, TelegramAccounts.Offset(s, 1));
        TelegramAccounts.Start(s, 1, "222:bbb", "altro_bot", Now);
        Assert.Equal(0, TelegramAccounts.Offset(s, 1));
    }

    [Fact]
    public void OgniProfiloHaIlSuoBotEScollegareSvuotaLaCoda()
    {
        var (store, antonio, sofia) = Profiles();
        var s = Settings();
        TelegramAccounts.Start(s, antonio, "111:aaa", "antonio_bot", Now);
        TelegramAccounts.Start(s, sofia, "222:bbb", "sofia_bot", Now);
        Assert.Equal(sofia, TelegramAccounts.OwnerOf(s, store.List(), "222:bbb"));
        Assert.Null(TelegramAccounts.OwnerOf(s, store.List(), "333:ccc"));
        Assert.Equal(2, TelegramAccounts.All(s, store.List()).Count);

        TelegramQueue.Add(s, sofia, [new QueuedMessage(Now, "x")]);
        TelegramAccounts.SetProblem(s, sofia, "letto da un altro server");
        TelegramAccounts.Clear(s, sofia);
        var a = TelegramAccounts.Get(s, sofia);
        Assert.Equal(("", "", "", ""), (a.Token, a.Chat, a.Bot, a.Problem));
        Assert.Equal(0, TelegramQueue.Count(s, sofia));
        Assert.Equal(antonio, Assert.Single(TelegramAccounts.All(s, store.List())).ProfileId);
    }

    [Fact]
    public void IlBotDelServerVaAlPrimoProfiloEIlSilenzioATutti()
    {
        var (store, antonio, sofia) = Profiles();
        var s = Settings();
        s.Set("TelegramToken", "111:aaa");
        s.Set("TelegramChat", "555");
        s.Set("TelegramBot", "DoveLoFanno_bot");
        s.Set("TelegramDressed", "1");
        s.Set("QuietFrom", "23:00");
        s.Set("QuietTo", "07:30");
        s.Set("TelegramQueue", """[{"at":"2026-12-10T22:15:00+00:00","text":"Registrata: «X»"}]""");

        Assert.Equal(antonio, TelegramAccounts.Migrate(s, store.List()));
        var a = TelegramAccounts.Get(s, antonio);
        Assert.True(a.Linked);
        Assert.Equal(("111:aaa", "555", "DoveLoFanno_bot"), (a.Token, a.Chat, a.Bot));
        Assert.True(TelegramAccounts.Dressed(s, antonio));
        Assert.Equal("Registrata: «X»", Assert.Single(TelegramQueue.TakeAll(s, antonio)).Text);
        Assert.Equal(("23:00", "07:30"), QuietHours.Get(s, antonio));
        Assert.Equal(("23:00", "07:30"), QuietHours.Get(s, sofia));
        Assert.Equal("", TelegramAccounts.Get(s, sofia).Token);
        foreach (string k in new[] { "TelegramToken", "TelegramChat", "TelegramBot", "QuietFrom", "QuietTo", "TelegramQueue" })
            Assert.Equal("", s.Get(k));

        // una volta sola: un bot rimesso a mano nelle chiavi vecchie non si sposta più
        s.Set("TelegramToken", "999:zzz");
        s.Set("TelegramChat", "1");
        Assert.Null(TelegramAccounts.Migrate(s, store.List()));
        Assert.Equal("111:aaa", TelegramAccounts.Get(s, antonio).Token);
    }

    [Fact]
    public void SenzaProfiliLaMigrazioneAspetta()
    {
        var s = Settings();
        s.Set("TelegramToken", "111:aaa");
        s.Set("TelegramChat", "555");
        Assert.Null(TelegramAccounts.Migrate(s, []));
        Assert.Equal("111:aaa", s.Get("TelegramToken"));
        Assert.NotEqual("1", s.Get("TelegramPerProfile"));

        var fresh = new SettingsStore(Path.Combine(dir, "vuoto.db"));
        Assert.Null(TelegramAccounts.Migrate(fresh, []));
        Assert.Equal("1", fresh.Get("TelegramPerProfile"));   // niente da spostare: non ci si riprova
    }

    [Fact]
    public void OrariDiSilenzioPerProfilo()
    {
        var s = Settings();
        QuietHours.Set(s, 1, "23:00", "07:00");
        QuietHours.Set(s, 2, "13:00", "15:00");
        var night = new DateTimeOffset(2026, 12, 10, 23, 30, 0, TimeSpan.Zero);
        var lunch = new DateTimeOffset(2026, 12, 10, 14, 0, 0, TimeSpan.Zero);
        Assert.True(QuietHours.Now(s, 1, night));
        Assert.False(QuietHours.Now(s, 2, night));
        Assert.False(QuietHours.Now(s, 1, lunch));
        Assert.True(QuietHours.Now(s, 2, lunch));
        Assert.False(QuietHours.Now(s, 3, night));    // nessun silenzio impostato
        Assert.True(QuietHours.Now(s, 1, new DateTimeOffset(2026, 12, 11, 6, 59, 0, TimeSpan.Zero)));
        Assert.False(QuietHours.Now(s, 1, new DateTimeOffset(2026, 12, 11, 7, 0, 0, TimeSpan.Zero)));
    }
}
