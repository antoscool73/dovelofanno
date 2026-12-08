using DoveLoFanno.Data;
using Microsoft.Data.Sqlite;

namespace DoveLoFanno.Tests;

/// <summary>Profilo dei gusti senza AI (08/12/2026): segnali, profilo, ordinamento, perché, varietà.</summary>
public sealed class TasteTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "dlf-taste-" + Guid.NewGuid().ToString("N"));
    string Db => Path.Combine(dir, "dlf.db");
    static readonly DateTimeOffset Now = new(2026, 12, 8, 20, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    static WorkSearchHit Work(long id, string title, int year, int[] genres, string directors = "", string actors = "", string kind = "film") =>
        new(id, kind, title, year, "", null, "", null, "", null, false) { GenreIds = genres, Directors = directors, Actors = actors };

    static TasteSignal Liked(long w, double weight = 3) => new(w, weight, "stars", Now.AddDays(-1));

    [Fact]
    public void CaratteristicheDaTmdbODallaGuida()
    {
        var f = TasteModel.FeaturesOf(Work(1, "Heat", 1995, [80, 18, 53, 28], "Michael Mann", "Al Pacino, Robert De Niro, Val Kilmer, Jon Voight") with { Country = "USA, Italia" });
        Assert.Equal(["g:80", "g:18", "g:53", "d:Michael Mann", "a:Al Pacino", "a:Robert De Niro", "a:Val Kilmer", "c:USA", "y:1990", "k:film"], f);
        // senza generi TMDB vale il genere della guida
        Assert.Contains("g:80", TasteModel.FeaturesOf(Work(2, "X", 0, []) with { GuideGenre = "Poliziesco" }));
        Assert.Equal("Anni '90", TasteModel.Label("y:1990"));
        Assert.Equal("Anni 2010", TasteModel.Label("y:2010"));
        Assert.Equal("Crime", TasteModel.Label("g:80"));
        Assert.True(TasteModel.ValidFeature("d:Michael Mann"));
        Assert.False(TasteModel.ValidFeature("z:boh"));
        Assert.False(TasteModel.ValidFeature("g"));
    }

    [Fact]
    public void ProfiloOrdineEPerche()
    {
        // piacciono 5 film di fantascienza, tre di Nolan; non piace un film romantico
        var seen = new[]
        {
            Work(1, "Inception", 2010, [878, 28], "Christopher Nolan", "Leonardo DiCaprio"),
            Work(2, "Interstellar", 2014, [878, 18], "Christopher Nolan", "Matthew McConaughey"),
            Work(3, "Tenet", 2020, [878, 28], "Christopher Nolan", "John David Washington"),
            Work(4, "Arrival", 2016, [878, 18], "Denis Villeneuve", "Amy Adams"),
            Work(5, "Blade Runner 2049", 2017, [878], "Denis Villeneuve", "Ryan Gosling"),
            Work(6, "Love Actually", 2003, [10749, 35], "Richard Curtis", "Hugh Grant"),
        };
        var features = seen.ToDictionary(w => w.Id, TasteModel.FeaturesOf);
        var signals = new List<TasteSignal> { Liked(1), Liked(2, 2), Liked(3, 1), Liked(4, 2), Liked(5, 1.5), new(6, -2, "stars", Now.AddDays(-1)) };
        var p = TasteModel.Build(signals, features, [], Now);
        Assert.False(p.ColdStart);
        Assert.Equal(5, p.Liked);
        Assert.Equal([1L, 2L, 4L], p.Loved);

        var cands = new[]
        {
            Work(10, "Oppenheimer", 2023, [18, 36], "Christopher Nolan", "Cillian Murphy"),
            Work(11, "Dune", 2021, [878, 12], "Denis Villeneuve", "Timothée Chalamet"),
            Work(12, "Notting Hill", 1999, [10749, 35], "Roger Michell", "Hugh Grant"),
            Work(13, "Un film qualsiasi", 1985, [99], "", ""),
        }.Select(w => new TasteCandidate(w.Id, TasteModel.FeaturesOf(w), 7.5, null)).ToList();
        var picks = TasteModel.Rank(p, cands, 10);
        Assert.Equal(new HashSet<long> { 10, 11 }, picks.Take(2).Select(x => x.WorkId).ToHashSet());
        Assert.All(picks.Take(2), x => Assert.False(x.Explore));
        Assert.DoesNotContain(picks, x => x.WorkId == 12 && !x.Explore);   // la commedia romantica no: gusti negativi
        var titles = seen.ToDictionary(w => w.Id, w => w.Title);
        string why = TasteModel.Reason(picks.Single(x => x.WorkId == 10), id => titles.GetValueOrDefault(id, ""));
        Assert.Equal("Regia di Christopher Nolan, come «Inception»", why);

        // «Non mi interessa» Christopher Nolan: Oppenheimer esce, Dune resta
        var muted = TasteModel.Build(signals, features, ["d:Christopher Nolan"], Now);
        var again = TasteModel.Rank(muted, cands, 10);
        Assert.DoesNotContain(again, x => x.WorkId == 10);
        Assert.Contains(again, x => x.WorkId == 11);
        Assert.DoesNotContain(TasteModel.Top(muted, 8), f => f.Feature == "d:Christopher Nolan");

        // consigliato da TMDB accanto a un film amato: va avanti e dice «Simile a»
        var rec = cands.Select(c => c.WorkId == 13 ? c with { RecommendedBy = 1 } : c).ToList();
        var r = TasteModel.Rank(p, rec, 10).Single(x => x.WorkId == 13);
        Assert.True(r.Recommended);
        Assert.Equal("Simile a «Inception», che ti è piaciuto", TasteModel.Reason(r, id => titles.GetValueOrDefault(id, "")));

        // scorecard: stesso ordine e stessi punteggi di Rank, e il perché di chi resta fuori
        var card = TasteModel.Scorecard(muted, cands, 10);
        Assert.Equal(cands.Count, card.Count);
        var ranked = TasteModel.Rank(muted, cands, 10);
        Assert.Equal(ranked.Select(x => x.WorkId), card.Where(x => x.Position > 0).Select(x => x.WorkId));
        Assert.Equal(ranked.Select(x => x.Match), card.Where(x => x.Position > 0).Select(x => x.Match));
        var nolan = card.Single(x => x.WorkId == 10);
        Assert.Equal("muted", nolan.Status);
        Assert.Equal("d:Christopher Nolan", nolan.MutedBy);
        var dune = card.Single(x => x.WorkId == 11);
        Assert.Equal("picked", dune.Status);
        Assert.Equal(1, dune.Position);
        Assert.Equal(dune.Contributions.Select(c => Math.Abs(c.Value)).OrderDescending(), dune.Contributions.Select(c => Math.Abs(c.Value)));   // il più forte per primo
        Assert.Contains(dune.Contributions, c => c.Feature == "d:Denis Villeneuve" && c.Value > 0);
        Assert.Equal(dune.Contributions[0].ProfileWeight * dune.Contributions[0].Idf * dune.Contributions[0].TypeWeight, dune.Contributions[0].Value, 2);
        Assert.Contains(card, x => x.WorkId == 12 && x.Status is "negative" or "explore");
    }

    [Fact]
    public void PocoProfiloEVecchiSegnali()
    {
        var w = Work(1, "Heat", 1995, [80], "Michael Mann");
        var f = new Dictionary<long, List<string>> { [1] = TasteModel.FeaturesOf(w) };
        Assert.True(TasteModel.Build([Liked(1)], f, [], Now).ColdStart);
        // un segnale di un anno fa pesa un quarto di uno di oggi
        var old = TasteModel.Build([new TasteSignal(1, 3, "stars", Now.AddDays(-364))], f, [], Now);
        var fresh = TasteModel.Build([new TasteSignal(1, 3, "stars", Now)], f, [], Now);
        Assert.Equal(0.25, old.Weights["d:Michael Mann"] / fresh.Weights["d:Michael Mann"], 2);
    }

    [Fact]
    public void VarietaEFuoriDalSolito()
    {
        // il profilo ama i polizieschi: 8 polizieschi candidati, 3 commedie con voto alto che non c'entrano
        var liked = Enumerable.Range(1, 5).Select(i => Work(i, "P" + i, 1990 + i, [80], "Regista " + i)).ToList();
        var p = TasteModel.Build(liked.Select(w => Liked(w.Id)), liked.ToDictionary(w => w.Id, TasteModel.FeaturesOf), [], Now);
        var cands = Enumerable.Range(20, 8).Select(i => Work(i, "C" + i, 2000, [80]))
            .Concat(Enumerable.Range(40, 3).Select(i => Work(i, "Commedia " + i, 2001, [35])))
            .Select(w => new TasteCandidate(w.Id, TasteModel.FeaturesOf(w), w.Id >= 40 ? 8.2 : 6.5, null)).ToList();
        var picks = TasteModel.Rank(p, cands, 10);
        // il quinto posto è «fuori dal solito»: una commedia con voto alto
        Assert.Equal(4, picks.Take(4).Count(x => x.WorkId is >= 20 and < 40 && !x.Explore));
        Assert.True(picks[4].Explore);
        Assert.True(picks[4].WorkId >= 40);
        Assert.Equal("Fuori dal tuo solito", TasteModel.Reason(picks[4], _ => ""));
        Assert.Equal(10, picks.Count);
    }

    [Fact]
    public void AlMassimoTreDelloStessoGenereInTesta()
    {
        // piacciono polizieschi e un po' i drammi: i polizieschi (più vicini) non occupano tutta la testa
        var liked = Enumerable.Range(1, 5).Select(i => Work(i, "P" + i, 1990, [80], "Regista " + i)).Append(Work(6, "D", 1990, [18], "Altro")).ToList();
        var signals = liked.Select(w => Liked(w.Id, w.Id == 6 ? 1 : 3)).ToList();
        var p = TasteModel.Build(signals, liked.ToDictionary(w => w.Id, TasteModel.FeaturesOf), [], Now);
        var cands = Enumerable.Range(20, 6).Select(i => Work(i, "C" + i, 1990, [80])).Concat([Work(30, "Dramma", 1990, [18])])
            .Select(w => new TasteCandidate(w.Id, TasteModel.FeaturesOf(w), 7, null)).ToList();
        var picks = TasteModel.Rank(p, cands, 4);
        Assert.Equal(3, picks.Count(x => x.WorkId is >= 20 and < 30));
        Assert.Contains(picks, x => x.WorkId == 30);
    }

    [Fact]
    public void SegnaliDalDatabase()
    {
        var lib = new LibraryStore(Db);
        var profiles = new ProfileStore(Db);
        long anna = profiles.Create("Anna", false, null, null, Now).Id;
        long[] w = [.. Enumerable.Range(1, 6).Select(i => lib.FilmWork("Film " + i, 2000 + i, 100 + i, "", "", 7, 100, false, Now, [18]))];
        var works = new WorkStore(Db, new GuideStore(Db));
        var tonight = new TonightStore(Db, new GuideStore(Db));
        var taste = new TasteStore(Db);

        works.SetStars(anna, w[0], 5, Now);                                    // 5 stelle: +3, e basta
        tonight.Add(anna, w[0], Now);
        tonight.Watched(anna, w[1], Now);                                      // visto +1, poi in lista +1 = +2
        tonight.Add(anna, w[1], Now);
        works.SetStars(anna, w[2], 2, Now);                                    // 2 stelle: −2
        new PreferenceStore(Db, new GuideStore(Db)).Ignore(anna, w[3], Now);   // «Non proporre più»: −3
        Assert.True(taste.SetStartLikes(anna, [w[4], 424242], Now));          // scelto tra i film che piacciono: +2
        taste.Dislike(anna, w[5], Now);                                        // «Non mi è piaciuto»: −2

        var s = taste.Signals(anna, Now).ToDictionary(x => x.WorkId);
        Assert.Equal((3.0, "stars"), (s[w[0]].Weight, s[w[0]].Why));
        Assert.Equal(2.0, s[w[1]].Weight);
        Assert.Equal(-2.0, s[w[2]].Weight);
        Assert.Equal((-3.0, "ignored"), (s[w[3]].Weight, s[w[3]].Why));
        Assert.Equal((2.0, "start"), (s[w[4]].Weight, s[w[4]].Why));
        Assert.Equal((-2.0, "dislike"), (s[w[5]].Weight, s[w[5]].Why));
        Assert.Equal([w[4]], taste.StartLikes(anna));
        Assert.Equal(w.ToHashSet(), taste.Known(anna));

        // una proposta lasciata lì per più di 3 giorni: −0,3
        long other = lib.FilmWork("Proposto", 2010, 999, "", "", 7, 100, false, Now, [35]);
        var prefs = new PreferenceStore(Db, new GuideStore(Db));
        prefs.TakeNewWorks(anna, [other], Now.AddDays(-5), silentFirst: false);
        Assert.Equal(-0.3, taste.Signals(anna, Now).Single(x => x.WorkId == other).Weight);
        Assert.DoesNotContain(taste.Signals(anna, Now.AddDays(-4)), x => x.WorkId == other);

        // «Non mi interessa»
        Assert.True(taste.SetMute(anna, "g:18", true, Now));
        Assert.False(taste.SetMute(anna, "zz", true, Now));
        Assert.Equal(["g:18"], taste.Mutes(anna));
        Assert.True(taste.SetMute(anna, "g:18", false, Now));
        Assert.Empty(taste.Mutes(anna));

        // consigliati TMDB: da leggere, poi salvati
        Assert.Equal([w[0]], taste.RecsToFetch([w[0]], Now).Select(x => x.WorkId));
        taste.SaveRecs(w[0], ["movie:1", "tv:2", "movie:1"], Now);
        Assert.Equal(["movie:1", "tv:2"], taste.Recs([w[0]])[w[0]]);
        Assert.Empty(taste.RecsToFetch([w[0]], Now.AddDays(10)));
        Assert.Single(taste.RecsToFetch([w[0]], Now.AddDays(31)));
        Assert.Empty(taste.StarterIds());                                      // solo film con locandina
    }
}
