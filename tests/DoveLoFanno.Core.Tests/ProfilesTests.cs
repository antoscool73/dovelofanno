using DoveLoFanno.Data;
using Microsoft.Data.Sqlite;

namespace DoveLoFanno.Tests;

public sealed class ProfilesTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "dlf-prof-" + Guid.NewGuid().ToString("N"));
    readonly ProfileStore store;
    static readonly DateTimeOffset Now = new(2026, 11, 16, 20, 0, 0, TimeSpan.Zero);

    public ProfilesTests() => store = new ProfileStore(Path.Combine(dir, "dlf.db"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    [Fact]
    public void CreazioneConListaFissa()
    {
        var (res, id) = store.Create("Anna", false, null, "1234", Now);
        Assert.Equal(ProfileResult.Ok, res);
        var p = store.Get(id)!;
        Assert.Equal(("Anna", false, true, "#6E9BFF"), (p.Name, p.IsChild, p.HasPin, p.Avatar));
        using var c = Database.Open(Path.Combine(dir, "dlf.db"));
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT name FROM lists WHERE profile_id = $p AND is_tonight = 1";
        cmd.Parameters.AddWithValue("$p", id);
        Assert.Equal(ProfileStore.TonightList, cmd.ExecuteScalar());
        // il PIN non è salvato in chiaro
        cmd.CommandText = "SELECT pin_hash FROM profiles WHERE id = $p";
        string hash = (string)cmd.ExecuteScalar()!;
        Assert.StartsWith("pbkdf2$", hash);
        Assert.DoesNotContain("1234", hash);
    }

    [Fact]
    public void RegoleSuNomiEPin()
    {
        store.Create("Anna", false, null, null, Now);
        Assert.Equal(ProfileResult.NameTaken, store.Create("anna", false, null, null, Now).Result);
        Assert.Equal(ProfileResult.InvalidName, store.Create("  ", false, null, null, Now).Result);
        Assert.Equal(ProfileResult.InvalidPin, store.Create("Bimbi", true, null, "1234", Now).Result);   // niente PIN ai bambini
        Assert.Equal(ProfileResult.InvalidPin, store.Create("Mamma", false, null, "12a4", Now).Result);
        Assert.Equal(ProfileResult.Ok, store.Create("Bambini", true, null, null, Now).Result);
        Assert.Equal(["Anna", "Bambini"], store.List().Select(p => p.Name));                // adulti prima
    }

    [Fact]
    public void NomeAlMassimo16Caratteri()
    {
        // 26/11/2026: il selettore del profilo nella barra ha larghezza fissa
        Assert.Equal(ProfileResult.Ok, store.Create("Alessandra Maria", false, null, null, Now).Result);    // 16
        Assert.Equal(ProfileResult.InvalidName, store.Create("Alessandra Marina", false, null, null, Now).Result);
        // un nome lungo di prima resta valido finché non lo si cambia
        long id = store.Create("Bruno", false, null, null, Now).Id;
        using (var c = Database.Open(Path.Combine(dir, "dlf.db")))
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "UPDATE profiles SET name = 'Bruno il cuoco di casa' WHERE id = $p";
            cmd.Parameters.AddWithValue("$p", id);
            cmd.ExecuteNonQuery();
        }
        Assert.Equal(ProfileResult.Ok, store.Update(id, "Bruno il cuoco di casa", null, "#34C77B", null, false));
        Assert.Equal(ProfileResult.InvalidName, store.Update(id, "Bruno il cuoco di cas", null, null, null, false));
        Assert.Equal(ProfileResult.Ok, store.Update(id, "Bruno", null, null, null, false));
    }

    [Fact]
    public void IconaDelProfilo()
    {
        long a = store.Create("Anna", false, null, null, Now, "gatto").Id;
        Assert.Equal("gatto", store.Get(a)!.Icon);
        long b = store.Create("Bruno", false, null, null, Now).Id;
        Assert.Equal("", store.Get(b)!.Icon);                                              // senza icona: l'iniziale
        Assert.Equal(ProfileResult.InvalidIcon, store.Create("Carla", false, null, null, Now, "<svg>").Result);
        Assert.Equal(ProfileResult.Ok, store.Update(a, null, null, null, null, false, "razzo"));
        Assert.Equal("razzo", store.Get(a)!.Icon);
        Assert.Equal(ProfileResult.Ok, store.Update(a, "Anna B", null, null, null, false));  // senza icona resta quella
        Assert.Equal("razzo", store.Get(a)!.Icon);
        Assert.Equal(ProfileResult.InvalidIcon, store.Update(a, null, null, null, null, false, "Razzo!"));
        Assert.Equal(ProfileResult.Ok, store.Update(a, null, null, null, null, false, ""));
        Assert.Equal("", store.Get(a)!.Icon);
    }

    [Fact]
    public void AvvertenzePerProfilo()
    {
        // 27/12/2026: ogni profilo le accetta per conto suo
        long a = store.Create("Anna", false, null, null, Now).Id;
        long b = store.Create("Bruno", false, null, null, Now).Id;
        Assert.Equal(0, store.Get(a)!.TermsAccepted);
        Assert.True(store.AcceptTerms(a, 3));
        Assert.Equal((3, 0), (store.Get(a)!.TermsAccepted, store.Get(b)!.TermsAccepted));
        Assert.True(store.AcceptTerms(a, 2));                     // un'interfaccia vecchia non la riporta indietro
        Assert.Equal(3, store.Get(a)!.TermsAccepted);
        Assert.False(store.AcceptTerms(999, 3));
        // un profilo nuovo parte sempre da zero, anche se prende il posto di uno eliminato
        Assert.Equal(ProfileResult.Ok, store.Delete(b));
        Assert.True(store.AcceptTerms(a, 4));
        Assert.Equal(0, store.Get(store.Create("Carla", false, null, null, Now).Id)!.TermsAccepted);
    }

    [Fact]
    public void PinEUltimoAdulto()
    {
        long a = store.Create("Anna", false, null, "4321", Now).Id;
        long b = store.Create("Bambini", true, null, null, Now).Id;
        Assert.True(store.Unlock(a, "4321"));
        Assert.False(store.Unlock(a, "0000"));
        Assert.False(store.Unlock(a, null));
        Assert.True(store.Unlock(b, null));                       // senza PIN si entra
        Assert.Null(store.Unlock(999, "1"));

        Assert.Equal(ProfileResult.LastAdult, store.Delete(a));
        Assert.Equal(ProfileResult.LastAdult, store.Update(a, null, true, null, null, false));
        Assert.Equal(ProfileResult.Ok, store.Update(a, "Anna S.", null, "#34C77B", null, true));
        var p = store.Get(a)!;
        Assert.Equal(("Anna S.", "#34C77B", false), (p.Name, p.Avatar, p.HasPin));
        Assert.Equal(ProfileResult.Ok, store.Delete(b));
        Assert.Single(store.List());
    }
}
