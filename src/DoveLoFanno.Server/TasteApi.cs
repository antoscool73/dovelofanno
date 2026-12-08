using System.Collections.Concurrent;
using System.Globalization;
using DoveLoFanno.Data;
using DoveLoFanno.Ratings;

namespace DoveLoFanno.Server;

/// <summary>Un titolo di «Scelti per te»: il risultato come nella ricerca, quanto è adatto (0-100), il perché, se è fuori dal solito.</summary>
public sealed record ForYouItem(SearchHit Hit, int Match, string Reason, bool Explore);

/// <summary>
/// «Scelti per te» (08/12/2026). ColdStart: il profilo ha meno di Needed titoli che gli sono piaciuti (Liked) e la riga
/// propone di sceglierne qualcuno; Items allora è vuoto.
/// </summary>
public sealed record ForYouResult(bool ColdStart, int Liked, int Needed, IReadOnlyList<ForYouItem> Items);

/// <summary>Una caratteristica del profilo: feature ('g:80', 'd:Michael Mann'), gruppo (genre, director, actor, country, decade), nome, peso 0-100 e il titolo che pesa di più.</summary>
public sealed record TasteFeatureView(string Feature, string Group, string Label, double Weight, string FromTitle);

/// <summary>Un segnale da cui il profilo ha imparato: opera, peso (+3 … −3), perché (stars, seen, recorded, alert, list, ignored, proposed, abandoned, start, dislike), quando.</summary>
public sealed record TasteSignalView(long WorkId, string Title, string Poster, double Weight, string Why, DateTimeOffset At);

/// <summary>La pagina I tuoi gusti: caratteristiche più forti per gruppo, quelle «Non mi interessa», i segnali più recenti.</summary>
public sealed record TasteSummary(bool ColdStart, int Liked, int Needed, IReadOnlyList<TasteFeatureView> Features, IReadOnlyList<TasteFeatureView> Muted,
    IReadOnlyList<TasteSignalView> Signals);

public sealed record TasteMuteBody(string Feature, bool Muted);
public sealed record TasteLikesBody(IReadOnlyList<long> WorkIds);
/// <summary>Un film da scegliere tra quelli che piacciono (primo avvio o I tuoi gusti).</summary>
public sealed record StarterFilm(long WorkId, string Title, int Year, string Poster, double? Rating, bool Liked);
/// <summary>Reason: dislike («Non mi è piaciuto»), later («Lo vedrò più avanti»), seen («Già visto altrove»).</summary>
public sealed record ContinueDismissBody(string Reason);

/// <summary>Scorecard (vista nascosta, fuori dal contratto v1): una caratteristica con il suo contributo.</summary>
public sealed record ScoreContributionView(string Feature, string Group, string Label, double ProfileWeight, double Idf, double TypeWeight, double Value);
/// <summary>Scorecard: un candidato, dove è finito (Status di <see cref="TasteScoreRow"/>) e perché.</summary>
public sealed record ScoreRowView(long WorkId, string Title, int Year, string Kind, double? Rating, string When, string Status, int Position, int Match,
    double Raw, double Taste, double Quality, string RecommendedBy, string MutedBy, string Reason, IReadOnlyList<ScoreContributionView> Contributions);
/// <summary>
/// Scorecard del profilo: quanti titoli c'erano, quanti candidati, quanti per esito (Counts, su tutti), i pesi grezzi del
/// profilo e i candidati (tutti quelli in «Scelti per te», poi i primi 150 di ogni altro esito).
/// </summary>
public sealed record ScorecardView(bool ColdStart, int Liked, int Loved, int Pool, int Candidates, IReadOnlyDictionary<string, int> Counts,
    IReadOnlyList<ScoreContributionView> Profile, IReadOnlyList<ScoreRowView> Rows);

/// <summary>
/// Profilo dei gusti senza AI (08/12/2026, richiesta di Antonio): «Scelti per te» in La mia lista, la pagina I tuoi gusti
/// in Preferenze, i film che piacciono al primo avvio, «Togli da Continua a guardare» con il perché. Il calcolo è in
/// <see cref="TasteModel"/>; i candidati sono i film, le serie e i documentari in TV nei prossimi 7 giorni sui canali che il
/// profilo vede e quelli nei suoi abbonamenti (scelta di Antonio).
/// </summary>
public static class TasteApi
{
    /// <summary>Giorni di guida in cui cercare i titoli in TV.</summary>
    public const int TvDays = 7;
    static readonly CultureInfo It = CultureInfo.GetCultureInfo("it-IT");
    static readonly ConcurrentDictionary<long, (DateTimeOffset At, int Max, ForYouResult Result)> Cache = new();
    static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(3);

    /// <summary>Il profilo è cambiato (stelle, gusti, film scelti): «Scelti per te» si ricalcola alla prossima richiesta.</summary>
    public static void Invalidate(long profileId) => Cache.TryRemove(profileId, out _);

    public static void Map(RouteGroupBuilder api)
    {
        var prof = api.MapGroup("/profiles").WithTags("Gusti");

        prof.MapGet("/{id:long}/for-you", IResult (long id, int? max, ServerContext ctx) =>
            ForYou(ctx, id, Math.Clamp(max ?? 36, 1, 100), ctx.Clock.GetUtcNow()) is { } r ? Results.Ok(r) : Results.NotFound())
            .WithSummary("Scelti per te: film, serie e documentari in TV nei prossimi 7 giorni o nei miei abbonamenti, ordinati secondo i gusti del profilo, con il perché")
            .Produces<ForYouResult>().Produces(StatusCodes.Status404NotFound);

        prof.MapGet("/{id:long}/taste", IResult (long id, ServerContext ctx) =>
            Summary(ctx, id, ctx.Clock.GetUtcNow()) is { } s ? Results.Ok(s) : Results.NotFound())
            .WithSummary("I tuoi gusti: generi, registi, attori, paesi e decenni che pesano di più, quelli «Non mi interessa» e i segnali da cui vengono")
            .Produces<TasteSummary>().Produces(StatusCodes.Status404NotFound);

        prof.MapPut("/{id:long}/taste/mute", IResult (long id, TasteMuteBody b, ServerContext ctx) =>
        {
            if (ctx.Profiles.Get(id) == null) return Results.NotFound();
            if (!ctx.Taste.SetMute(id, (b.Feature ?? "").Trim(), b.Muted, ctx.Clock.GetUtcNow()))
                return Results.BadRequest(new ApiError("caratteristica non valida"));
            Invalidate(id);
            return Results.NoContent();
        })
            .WithSummary("«Non mi interessa» (muted true) o di nuovo ammessa (false) una caratteristica del profilo: g:<genere TMDB>, d:<regia>, a:<attore>, c:<paese>, y:<decennio>")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status400BadRequest);

        prof.MapGet("/{id:long}/taste/starter", IResult (long id, ServerContext ctx) =>
        {
            var p = ctx.Profiles.Get(id);
            if (p == null) return Results.NotFound();
            var liked = ctx.Taste.StartLikes(id).ToHashSet();
            var ids = ctx.Taste.StarterIds(60).Concat(liked).Distinct().ToList();
            var works = ctx.Works.Find("", ctx.Clock.GetUtcNow(), p.IsChild, 200, ids).ToDictionary(w => w.Id);
            return Results.Ok(ids.Where(works.ContainsKey).Select(i => works[i])
                .Select(w => new StarterFilm(w.Id, w.Title, w.Year, w.Poster, w.Rating, liked.Contains(w.Id))).ToList());
        })
            .WithSummary("Film tra cui scegliere quelli che piacciono (i più votati tra quelli noti), con quelli già scelti")
            .Produces<List<StarterFilm>>().Produces(StatusCodes.Status404NotFound);

        prof.MapPut("/{id:long}/taste/likes", IResult (long id, TasteLikesBody b, ServerContext ctx) =>
        {
            if (!ctx.Taste.SetStartLikes(id, b.WorkIds ?? [], ctx.Clock.GetUtcNow())) return Results.NotFound();
            Invalidate(id);
            return Results.NoContent();
        })
            .WithSummary("I film scelti come «mi piace» (sostituiscono quelli di prima; al massimo 50)")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        prof.MapPost("/{id:long}/continue/{itemId:long}/dismiss", IResult (long id, long itemId, ContinueDismissBody b, ServerContext ctx) =>
        {
            if (ctx.Profiles.Get(id) == null) return Results.NotFound();
            string reason = (b.Reason ?? "").Trim();
            if (reason is not ("dislike" or "later" or "seen")) return Results.BadRequest(new ApiError("motivo: dislike, later o seen"));
            var now = ctx.Clock.GetUtcNow();
            long? work = ctx.Library.WorkOfItem(itemId);
            if (work == null && !ctx.Library.ItemExists(itemId)) return Results.NotFound();
            if (reason == "seen" && work is long w) ctx.Tonight.Watched(id, w, now);
            else ctx.Library.ResetProgress(id, itemId, reason == "seen", now);
            if (reason == "dislike" && work is long d) ctx.Taste.Dislike(id, d, now);
            Invalidate(id);
            return Results.NoContent();
        })
            .WithSummary("Toglie un file da Continua a guardare: dislike = non è piaciuto (conta nei gusti), later = lo vedrò più avanti (riparte dall'inizio, nessun effetto sui gusti), seen = già visto altrove")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status400BadRequest);

        // scorecard (08/12/2026, Antonio: «una backdoor per vedere la scorecard»): solo per capire i punteggi, fuori
        // dal contratto v1 (non è nell'OpenAPI e può cambiare)
        prof.MapGet("/{id:long}/for-you/scorecard", IResult (long id, ServerContext ctx) =>
            Scorecard(ctx, id, ctx.Clock.GetUtcNow()) is { } r ? Results.Ok(r) : Results.NotFound())
            .ExcludeFromDescription();
    }

    /// <summary>Opere note del profilo come le legge la ricerca (con regia, attori e genere della guida), per le loro caratteristiche.</summary>
    static Dictionary<long, WorkSearchHit> Works(ServerContext ctx, IEnumerable<long> ids, DateTimeOffset now)
    {
        var list = ids.Distinct().ToList();
        return list.Count == 0 ? [] : ctx.Works.Find("", now, false, list.Count + 10, list).ToDictionary(w => w.Id);
    }

    static (TasteProfile Profile, Dictionary<long, WorkSearchHit> Works, List<TasteSignal> Signals) Profile(ServerContext ctx, long profileId, DateTimeOffset now)
    {
        var signals = ctx.Taste.Signals(profileId, now);
        var works = Works(ctx, signals.Select(s => s.WorkId), now);
        var features = works.ToDictionary(x => x.Key, x => TasteModel.FeaturesOf(x.Value));
        return (TasteModel.Build(signals, features, ctx.Taste.Mutes(profileId), now), works, signals);
    }

    /// <summary>«Scelti per te» del profilo (null se non esiste), al massimo <paramref name="max"/> titoli; in cache per 3 minuti.</summary>
    public static ForYouResult? ForYou(ServerContext ctx, long profileId, int max, DateTimeOffset now)
    {
        var prof = ctx.Profiles.Get(profileId);
        if (prof == null) return null;
        if (Cache.TryGetValue(profileId, out var c) && now - c.At < CacheFor && c.Max >= max)
            return c.Result with { Items = [.. c.Result.Items.Take(max)] };

        var (profile, known, _) = Profile(ctx, profileId, now);
        ForYouResult res;
        if (profile.ColdStart) res = new ForYouResult(true, profile.Liked, TasteModel.MinLiked, []);
        else
        {
            var (cands, hits, _) = Candidates(ctx, prof, profile, now);
            var picks = TasteModel.Rank(profile, cands, Math.Max(max, 36));
            string Title(long w) => known.TryGetValue(w, out var k) ? k.Title : "";
            res = new ForYouResult(false, profile.Liked, TasteModel.MinLiked, [.. picks.Select(p =>
            {
                var h = hits[p.WorkId];
                string reason = p.Explore && h.Rating is double r ? $"Fuori dal tuo solito: ★ {r.ToString("0.0", It)}" : TasteModel.Reason(p, Title);
                return new ForYouItem(h, p.Match, reason, p.Explore);
            })]);
        }
        Cache[profileId] = (now, Math.Max(max, 36), res);
        return res with { Items = [.. res.Items.Take(max)] };
    }

    /// <summary>
    /// I candidati di «Scelti per te»: opere non note al profilo con un passaggio nei prossimi giorni sui canali che vede o
    /// nei suoi abbonamenti, con le caratteristiche e il titolo amato che TMDB gli associa. Pool = opere lette prima dei filtri.
    /// </summary>
    static (List<TasteCandidate> Cands, Dictionary<long, SearchHit> Hits, int Pool) Candidates(ServerContext ctx, ProfileRow prof, TasteProfile profile, DateTimeOffset now)
    {
        var subs = ctx.Subscriptions.OfProfile(prof.Id)?.Services ?? [];
        var skip = ctx.Taste.Known(prof.Id);
        var until = now.AddDays(TvDays);
        // candidati: opere note con un passaggio nei prossimi giorni o nei miei abbonamenti (i passaggi che il profilo
        // vede davvero si controllano dopo, solo su questi)
        var found = ctx.Works.Find("", now, prof.IsChild, 4000);
        var pool = found
            .Where(w => w.Kind is "film" or "series" or "documentary" && !skip.Contains(w.Id)
                && ((w.NextAiring is { } t && t < until) || (w.Streaming ?? []).Any(s => SearchApi.InSubs(s, subs))))
            .ToList();
        var hits = SearchApi.KnownHits(ctx, pool, subs, now)
            .Where(h => (h.NextAiring is { } t && t < until) || (h.Streaming ?? []).Any(s => SearchApi.InSubs(s, subs)))
            .ToDictionary(h => h.WorkId!.Value);
        var poolById = pool.ToDictionary(w => w.Id);

        // consigliati TMDB accanto ai titoli amati: il primo titolo amato che consiglia il candidato
        var loved = profile.Loved.Take(30).ToList();
        var recs = ctx.Taste.Recs(loved);
        var recBy = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (long l in loved)
            foreach (string k in recs.GetValueOrDefault(l) ?? []) recBy.TryAdd(k, l);

        var cands = hits.Values.Select(h => new TasteCandidate(h.WorkId!.Value, TasteModel.FeaturesOf(poolById[h.WorkId!.Value]), h.Rating,
            h.TmdbId is int tid && h.TmdbKind.Length > 0 && recBy.TryGetValue(h.TmdbKind + ":" + tid.ToString(CultureInfo.InvariantCulture), out long by) ? by : null)).ToList();
        return (cands, hits, found.Count);
    }

    static ScoreContributionView View(TasteContribution c) =>
        new(c.Feature, TasteModel.Group(c.Feature), c.Label, c.ProfileWeight, c.Idf, c.TypeWeight, c.Value);

    /// <summary>La scorecard del profilo (null se non esiste): ogni candidato con il punteggio scomposto; senza cache.</summary>
    public static ScorecardView? Scorecard(ServerContext ctx, long profileId, DateTimeOffset now)
    {
        var prof = ctx.Profiles.Get(profileId);
        if (prof == null) return null;
        var (profile, known, _) = Profile(ctx, profileId, now);
        var weights = profile.Weights.OrderByDescending(x => Math.Abs(x.Value)).ThenBy(x => x.Key, StringComparer.Ordinal).Take(80)
            .Select(x => new ScoreContributionView(x.Key, TasteModel.Group(x.Key), TasteModel.Label(x.Key), Math.Round(x.Value, 3), 0, 0, 0)).ToList();
        var (cands, hits, pool) = Candidates(ctx, prof, profile, now);
        string Title(long w) => known.TryGetValue(w, out var k) ? k.Title : "";
        var all = TasteModel.Scorecard(profile, cands, 36);
        var counts = all.GroupBy(r => r.Status).ToDictionary(g => g.Key, g => g.Count());
        var rows = all.GroupBy(r => r.Status).SelectMany(g => g.Key is "picked" or "explore" ? g : g.Take(150))
            .OrderBy(r => r.Position == 0 ? int.MaxValue : r.Position).ThenByDescending(r => r.Match).ThenByDescending(r => r.Raw).Select(r =>
        {
            var h = hits[r.WorkId];
            string when = h.NextAiring is { } t ? $"{t.ToLocalTime().ToString("ddd d/M HH:mm", It)} {h.NextChannel}" : string.Join(", ", h.Streaming ?? []);
            var pick = new TastePick(r.WorkId, r.Match, r.Contributions.Where(c => c.Feature[0] != 'k' && c.Value > 0).Select(c => c.Feature).FirstOrDefault() ?? "",
                r.RecommendedBy, r.Status == "explore", r.RecommendedBy != null);
            pick = pick with { ReasonWork = pick.Recommended ? r.RecommendedBy : (profile.Sources.TryGetValue(pick.ReasonFeature, out var s) ? s.Work : null) };
            return new ScoreRowView(r.WorkId, h.Title, h.Year, h.Kind, h.Rating, when, r.Status, r.Position, r.Match, r.Raw, r.Taste, r.Quality,
                r.RecommendedBy is long b ? Title(b) : "", r.MutedBy.Length > 0 ? TasteModel.Label(r.MutedBy) : "",
                r.Status == "explore" ? "Fuori dal tuo solito" : TasteModel.Reason(pick, Title), [.. r.Contributions.Select(View)]);
        }).ToList();
        return new ScorecardView(profile.ColdStart, profile.Liked, profile.Loved.Count, pool, cands.Count, counts, weights, rows);
    }

    /// <summary>La pagina I tuoi gusti (null se il profilo non esiste).</summary>
    public static TasteSummary? Summary(ServerContext ctx, long profileId, DateTimeOffset now)
    {
        if (ctx.Profiles.Get(profileId) == null) return null;
        var (profile, works, signals) = Profile(ctx, profileId, now);
        string Title(long? w) => w is long x && works.TryGetValue(x, out var k) ? k.Title : "";
        var features = TasteModel.Top(profile, 8).Select(f => new TasteFeatureView(f.Feature, TasteModel.Group(f.Feature), f.Label, f.Weight, Title(f.FromWork))).ToList();
        var muted = profile.Muted.Select(m => new TasteFeatureView(m, TasteModel.Group(m), TasteModel.Label(m), 0, "")).ToList();
        var sig = signals.Where(s => works.ContainsKey(s.WorkId)).OrderByDescending(s => s.At).ThenByDescending(s => Math.Abs(s.Weight)).Take(40)
            .Select(s => new TasteSignalView(s.WorkId, works[s.WorkId].Title, works[s.WorkId].Poster, Math.Round(s.Weight, 1), s.Why, s.At)).ToList();
        return new TasteSummary(profile.ColdStart, profile.Liked, TasteModel.MinLiked, features, muted, sig);
    }

    /// <summary>
    /// Consigliati TMDB dei titoli amati dai profili, che mancano o sono vecchi (al massimo <paramref name="max"/> per giro;
    /// dal servizio delle notifiche, ogni ora).
    /// </summary>
    public static async Task RefreshRecsAsync(ServerContext ctx, DateTimeOffset now, int max, CancellationToken ct)
    {
        string key = ctx.Settings.Get("TmdbKey");
        if (key.Length == 0) return;
        var tmdb = new TmdbClient(ctx.Http, key);
        var loved = new List<long>();
        foreach (var p in ctx.Profiles.List())
        {
            var (profile, _, _) = Profile(ctx, p.Id, now);
            loved.AddRange(profile.Loved.Take(30));
        }
        foreach (var (work, tmdbId, kind) in ctx.Taste.RecsToFetch(loved, now, max))
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            ctx.Taste.SaveRecs(work, await tmdb.RecommendationsAsync((int)tmdbId, kind, cts.Token), now);
        }
    }
}
