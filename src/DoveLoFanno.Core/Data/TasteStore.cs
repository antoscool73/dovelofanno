using System.Globalization;
using System.Text.Json;
using DoveLoFanno.Ratings;
using Microsoft.Data.Sqlite;

namespace DoveLoFanno.Data;

/// <summary>
/// Un segnale del gusto di un profilo su un'opera: peso positivo (gli è piaciuta) o negativo, il perché (codice) e quando.
/// Why: stars (stelle), seen (visto), recorded (registrata da lui), alert (avviso), list (in una sua lista), ignored («Non
/// proporre più»), proposed (proposta lasciata lì), abandoned (iniziata e lasciata da un mese), start (scelta tra i film
/// che piacciono), dislike («Non mi è piaciuto» togliendola da Continua a guardare).
/// </summary>
public sealed record TasteSignal(long WorkId, double Weight, string Why, DateTimeOffset At);

/// <summary>
/// Dati del profilo dei gusti salvati a parte (08/12/2026): le risposte esplicite (film che piacciono, «Non mi è piaciuto»),
/// i «Non mi interessa» della pagina I tuoi gusti e i consigliati TMDB. Il profilo vero si calcola ogni volta
/// (<see cref="TasteModel"/>) dai segnali, senza tabelle di pesi da tenere allineate.
/// </summary>
public sealed class TasteStore(string dbPath)
{
    SqliteConnection Open() => Database.Open(dbPath);

    /// <summary>Una proposta non toccata per tanti giorni conta come «non mi interessa» leggero.</summary>
    public static readonly TimeSpan ProposalIgnoredAfter = TimeSpan.FromDays(3);
    /// <summary>Un file iniziato e non ripreso per tanti giorni (mentre si guarda altro) conta come lasciato.</summary>
    public static readonly TimeSpan AbandonedAfter = TimeSpan.FromDays(30);
    /// <summary>I consigliati TMDB di un'opera si rileggono dopo tanti giorni.</summary>
    public static readonly TimeSpan RecsMaxAge = TimeSpan.FromDays(30);

    /// <summary>
    /// I segnali del profilo, già sommati per opera: con le stelle valgono le stelle (5 = +3, 4 = +2, 3 = 0, 1-2 = −2) e il
    /// resto no; senza, la somma di visto (+1), registrata (+1,5), avviso (+1) e lista (+1) fino a +3. Poi «Non proporre più»
    /// (−3), le risposte esplicite, le proposte lasciate lì (−0,3) e i file lasciati a metà da un mese (−0,5).
    /// </summary>
    public List<TasteSignal> Signals(long profileId, DateTimeOffset now)
    {
        using var c = Open();
        var p = ("$p", (object?)profileId);
        var byWork = new Dictionary<long, List<TasteSignal>>();
        void Add(long w, double weight, string why, DateTimeOffset at)
        {
            if (!byWork.TryGetValue(w, out var l)) byWork[w] = l = [];
            l.Add(new TasteSignal(w, weight, why, at));
        }

        foreach (var (w, stars, watched, at) in Db.Query(c, """
            SELECT work_id, stars, watched, updated_at FROM watch_states WHERE profile_id = $p AND item_id IS NULL AND work_id IS NOT NULL
            """, r => (r.GetInt64(0), Db.NInt(r, 1), r.GetInt64(2) == 1, Db.FromUnix(r.GetInt64(3))), p))
        {
            if (stars is int s) Add(w, s switch { 5 => 3, 4 => 2, 3 => 0, _ => -2 }, "stars", at);
            else if (watched) Add(w, 1, "seen", at);
        }
        // un file della libreria visto fino in fondo vale come opera vista
        foreach (var (w, at) in Db.Query(c, """
            SELECT i.work_id, max(s.updated_at) FROM watch_states s JOIN library_items i ON i.id = s.item_id
            WHERE s.profile_id = $p AND s.watched = 1 AND i.work_id IS NOT NULL GROUP BY i.work_id
            """, r => (r.GetInt64(0), Db.FromUnix(r.GetInt64(1))), p))
            Add(w, 1, "seen", at);
        foreach (var (w, at) in Db.Query(c, """
            SELECT work_id, max(start) FROM recordings WHERE profile_id = $p AND work_id IS NOT NULL AND state IN ('completed', 'incomplete') GROUP BY work_id
            """, r => (r.GetInt64(0), Db.FromUnix(r.GetInt64(1))), p))
            Add(w, 1.5, "recorded", at);
        foreach (long w in Db.Query(c, "SELECT DISTINCT work_id FROM alerts WHERE profile_id = $p", r => r.GetInt64(0), p))
            Add(w, 1, "alert", now);
        foreach (var (w, at) in Db.Query(c, """
            SELECT i.work_id, max(i.added_at) FROM list_items i JOIN lists l ON l.id = i.list_id WHERE l.profile_id = $p GROUP BY i.work_id
            """, r => (r.GetInt64(0), Db.FromUnix(r.GetInt64(1))), p))
            Add(w, 1, "list", at);

        var res = new List<TasteSignal>();
        foreach (var (w, l) in byWork)
        {
            var stars = l.FirstOrDefault(x => x.Why == "stars");
            if (stars != null) { if (stars.Weight != 0) res.Add(stars); continue; }
            // senza stelle: i segnali deboli si sommano fino a +3 (visto, registrato, in lista e con avviso non battono 5 stelle)
            var seen = l.Where(x => x.Why == "seen").OrderByDescending(x => x.At).FirstOrDefault();
            var rest = l.Where(x => x.Why != "seen").Append(seen).OfType<TasteSignal>().ToList();
            double sum = Math.Min(3, rest.Sum(x => x.Weight));
            var main = rest.OrderByDescending(x => x.Weight).ThenByDescending(x => x.At).First();
            res.Add(main with { Weight = sum, At = rest.Max(x => x.At) });
        }

        foreach (var (w, at) in Db.Query(c, """
            SELECT DISTINCT w.id, i.added_at FROM ignored_works i JOIN works w ON w.work_key = i.work_key WHERE i.profile_id = $p
            """, r => (r.GetInt64(0), Db.FromUnix(r.GetInt64(1))), p))
            res.Add(new TasteSignal(w, -3, "ignored", at));
        foreach (var (w, v, src, at) in Db.Query(c, "SELECT work_id, value, source, at FROM taste_feedback WHERE profile_id = $p",
            r => (r.GetInt64(0), r.GetDouble(1), r.GetString(2), Db.FromUnix(r.GetInt64(3))), p))
            res.Add(new TasteSignal(w, v, src == "start" ? "start" : "dislike", at));

        // proposte lasciate lì: notificate da più di 3 giorni e mai toccate (né vista, né in lista, né avviso, né registrata)
        var known = Known(c, profileId);
        foreach (var (key, at) in Db.Query(c, """
            SELECT key, seen_at FROM proposals_seen WHERE profile_id = $p AND (key GLOB 'L:w*' OR key GLOB 'T:w*') AND seen_at < $old
            """, r => (r.GetString(0), Db.FromUnix(r.GetInt64(1))), p, ("$old", Db.Unix(now - ProposalIgnoredAfter))))
            if (long.TryParse(key.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out long w) && !known.Contains(w) && !byWork.ContainsKey(w))
                res.Add(new TasteSignal(w, -0.3, "proposed", at));

        // un file iniziato e non ripreso da un mese mentre il profilo guardava altro: lasciato (la pausa non conta)
        foreach (var (w, at) in Db.Query(c, """
            SELECT i.work_id, s.updated_at FROM watch_states s JOIN library_items i ON i.id = s.item_id
            WHERE s.profile_id = $p AND s.watched = 0 AND s.position_s > 30 AND i.work_id IS NOT NULL AND s.updated_at < $old
              AND EXISTS (SELECT 1 FROM watch_states o WHERE o.profile_id = $p AND o.id <> s.id AND o.updated_at > s.updated_at + 86400)
            """, r => (r.GetInt64(0), Db.FromUnix(r.GetInt64(1))), p, ("$old", Db.Unix(now - AbandonedAfter))))
            if (!res.Any(x => x.WorkId == w && x.Weight > 0)) res.Add(new TasteSignal(w, -0.5, "abandoned", at));
        return res;
    }

    /// <summary>
    /// Opere che il profilo conosce già e che non si propongono: con uno stato (visto, stelle, iniziato), in una sua lista o
    /// della famiglia, con un avviso, registrate o in programma, «Non proporre più», o una sua risposta esplicita.
    /// </summary>
    public HashSet<long> Known(long profileId)
    {
        using var c = Open();
        return Known(c, profileId);
    }

    static HashSet<long> Known(SqliteConnection c, long profileId) => Db.Query(c, """
        SELECT work_id FROM watch_states WHERE profile_id = $p AND work_id IS NOT NULL
        UNION SELECT i.work_id FROM watch_states s JOIN library_items i ON i.id = s.item_id WHERE s.profile_id = $p AND i.work_id IS NOT NULL
        UNION SELECT i.work_id FROM list_items i JOIN lists l ON l.id = i.list_id WHERE l.profile_id = $p OR l.profile_id IS NULL
        UNION SELECT work_id FROM alerts WHERE profile_id = $p
        UNION SELECT work_id FROM recordings WHERE work_id IS NOT NULL AND state NOT IN ('cancelled')
        UNION SELECT w.id FROM ignored_works i JOIN works w ON w.work_key = i.work_key WHERE i.profile_id = $p
        UNION SELECT work_id FROM taste_feedback WHERE profile_id = $p
        """, r => r.GetInt64(0), ("$p", profileId)).ToHashSet();

    // ---------------------------------------------------------------- «Non mi interessa»

    public List<string> Mutes(long profileId)
    {
        using var c = Open();
        return Db.Query(c, "SELECT feature FROM taste_mutes WHERE profile_id = $p ORDER BY at", r => r.GetString(0), ("$p", profileId));
    }

    /// <summary>false se la feature non è valida (<see cref="TasteModel.ValidFeature"/>) o il profilo non esiste.</summary>
    public bool SetMute(long profileId, string feature, bool muted, DateTimeOffset now)
    {
        if (!TasteModel.ValidFeature(feature)) return false;
        using var c = Open();
        if (Db.ScalarLong(c, "SELECT id FROM profiles WHERE id = $p", ("$p", profileId)) == null) return false;
        if (muted) Db.Exec(c, "INSERT OR IGNORE INTO taste_mutes (profile_id, feature, at) VALUES ($p, $f, $t)", ("$p", profileId), ("$f", feature), ("$t", Db.Unix(now)));
        else Db.Exec(c, "DELETE FROM taste_mutes WHERE profile_id = $p AND feature = $f", ("$p", profileId), ("$f", feature));
        return true;
    }

    // ---------------------------------------------------------------- risposte esplicite

    /// <summary>I film scelti come «mi piace» al primo avvio (o dalla pagina I tuoi gusti).</summary>
    public List<long> StartLikes(long profileId)
    {
        using var c = Open();
        return Db.Query(c, "SELECT work_id FROM taste_feedback WHERE profile_id = $p AND source = 'start' ORDER BY at", r => r.GetInt64(0), ("$p", profileId));
    }

    /// <summary>Sostituisce i film scelti come «mi piace» (+2 ciascuno). false se il profilo non esiste.</summary>
    public bool SetStartLikes(long profileId, IEnumerable<long> workIds, DateTimeOffset now)
    {
        using var c = Open();
        if (Db.ScalarLong(c, "SELECT id FROM profiles WHERE id = $p", ("$p", profileId)) == null) return false;
        using var tx = c.BeginTransaction();
        Db.Exec(c, "DELETE FROM taste_feedback WHERE profile_id = $p AND source = 'start'", ("$p", profileId));
        foreach (long w in workIds.Distinct().Take(50))
            Db.Exec(c, "INSERT INTO taste_feedback (profile_id, work_id, source, value, at) SELECT $p, id, 'start', 2, $t FROM works WHERE id = $w",
                ("$p", profileId), ("$w", w), ("$t", Db.Unix(now)));
        tx.Commit();
        return true;
    }

    /// <summary>«Non mi è piaciuto» togliendo un titolo da Continua a guardare (−2).</summary>
    public void Dislike(long profileId, long workId, DateTimeOffset now)
    {
        using var c = Open();
        Db.Exec(c, """
            INSERT INTO taste_feedback (profile_id, work_id, source, value, at) VALUES ($p, $w, 'continue', -2, $t)
            ON CONFLICT (profile_id, work_id, source) DO UPDATE SET value = -2, at = $t
            """, ("$p", profileId), ("$w", workId), ("$t", Db.Unix(now)));
    }

    /// <summary>
    /// Film da proporre per «Scegli i film che ti piacciono»: i più votati tra quelli noti con locandina, uno per titolo.
    /// </summary>
    public List<long> StarterIds(int max = 60)
    {
        using var c = Open();
        return Db.Query(c, """
            SELECT min(id) FROM (SELECT id, title_key, rating_votes FROM works
                                 WHERE kind = 'film' AND parent_id IS NULL AND merged_into IS NULL AND poster <> '' AND rating_votes > 0)
            GROUP BY title_key ORDER BY max(rating_votes) DESC LIMIT $max
            """, r => r.GetInt64(0), ("$max", Math.Clamp(max, 1, 200)));
    }

    // ---------------------------------------------------------------- consigliati TMDB

    /// <summary>Consigliati TMDB salvati per le opere date ("movie:123", "tv:45").</summary>
    public Dictionary<long, List<string>> Recs(IEnumerable<long> workIds)
    {
        var ids = workIds.Distinct().ToList();
        using var c = Open();
        return Db.Query(c, "SELECT work_id, items FROM tmdb_recs WHERE work_id IN (SELECT value FROM json_each($ids))",
            r => (r.GetInt64(0), r.GetString(1)), ("$ids", JsonSerializer.Serialize(ids)))
            .ToDictionary(x => x.Item1, x => { try { return JsonSerializer.Deserialize<List<string>>(x.Item2) ?? []; } catch (JsonException) { return []; } });
    }

    /// <summary>Opere date (con codice TMDB) i cui consigliati mancano o sono più vecchi di 30 giorni.</summary>
    public List<(long WorkId, long TmdbId, string Kind)> RecsToFetch(IEnumerable<long> workIds, DateTimeOffset now, int max = 20)
    {
        var ids = workIds.Distinct().ToList();
        using var c = Open();
        return Db.Query(c, """
            SELECT w.id, w.tmdb_id, w.tmdb_kind FROM works w LEFT JOIN tmdb_recs r ON r.work_id = w.id
            WHERE w.id IN (SELECT value FROM json_each($ids)) AND w.tmdb_id IS NOT NULL AND w.tmdb_kind IS NOT NULL
              AND (r.work_id IS NULL OR r.fetched_at < $old)
            LIMIT $max
            """, r => (r.GetInt64(0), r.GetInt64(1), r.GetString(2)),
            ("$ids", JsonSerializer.Serialize(ids)), ("$old", Db.Unix(now - RecsMaxAge)), ("$max", max));
    }

    public void SaveRecs(long workId, IEnumerable<string> items, DateTimeOffset now)
    {
        using var c = Open();
        Db.Exec(c, """
            INSERT INTO tmdb_recs (work_id, fetched_at, items) SELECT id, $t, $i FROM works WHERE id = $w
            ON CONFLICT (work_id) DO UPDATE SET fetched_at = $t, items = $i
            """, ("$w", workId), ("$t", Db.Unix(now)), ("$i", JsonSerializer.Serialize(items.Distinct().Take(40).ToList())));
    }
}

/// <summary>Una caratteristica del profilo con il suo peso (0-100 rispetto alla più forte) e l'opera che pesa di più.</summary>
public sealed record TasteFeature(string Feature, string Label, double Weight, long? FromWork);

/// <summary>Il profilo calcolato: peso di ogni caratteristica, l'opera che ci ha contribuito di più, opere che piacciono.</summary>
public sealed class TasteProfile
{
    public Dictionary<string, double> Weights { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, (long Work, double Weight)> Sources { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Muted { get; } = new(StringComparer.Ordinal);
    /// <summary>Opere con un segnale positivo di almeno +1: sotto <see cref="TasteModel.MinLiked"/> il profilo è troppo vuoto.</summary>
    public int Liked { get; set; }
    /// <summary>Opere piaciute (+2 o più), per i consigliati TMDB e il «Simile a».</summary>
    public List<long> Loved { get; } = [];
    public bool ColdStart => Liked < TasteModel.MinLiked;
}

/// <summary>Un candidato per «Scelti per te»: l'opera, le sue caratteristiche, il voto e l'opera amata che TMDB gli associa.</summary>
public sealed record TasteCandidate(long WorkId, IReadOnlyList<string> Features, double? Rating, long? RecommendedBy);

/// <summary>Una scelta: quanto è adatta (0-100), il perché in codice (<see cref="TasteModel.Reason"/>) e se è fuori dal solito.</summary>
public sealed record TastePick(long WorkId, int Match, string ReasonFeature, long? ReasonWork, bool Explore, bool Recommended);

/// <summary>Il contributo di una caratteristica al punteggio di un candidato: peso nel profilo × rarità (IDF) × peso del tipo.</summary>
public sealed record TasteContribution(string Feature, string Label, double ProfileWeight, double Idf, double TypeWeight, double Value);

/// <summary>
/// Una riga della scorecard (08/12/2026, vista nascosta per Antonio): come è nato il punteggio di un candidato. Status:
/// picked (in «Scelti per te», Position dall'1), explore (fuori dal solito), below (sotto il 15% del più vicino ai gusti),
/// muted (ha una caratteristica «Non mi interessa», MutedBy), negative (gusti negativi), beyond (oltre i primi max).
/// </summary>
public sealed record TasteScoreRow(long WorkId, string Status, int Position, int Match, double Raw, double Taste, double Quality,
    long? RecommendedBy, string MutedBy, IReadOnlyList<TasteContribution> Contributions);

/// <summary>
/// Il profilo dei gusti senza AI (08/12/2026, proposta in chat accettata da Antonio): ogni opera ha delle caratteristiche
/// (genere, regia, primi 3 attori, paese, decennio, tipo); i segnali del profilo sommano il loro peso (che si dimezza in 6
/// mesi) su quelle caratteristiche; un titolo vale quanto le sue caratteristiche pesano nel profilo, divise per quanto sono
/// comuni (un genere che hanno tutti conta poco, un regista raro molto), più il voto e un bonus se TMDB lo consiglia
/// accanto a un film amato. Niente modelli appresi: tutto si può spiegare con «Regia di X, come «Y»».
/// </summary>
public static class TasteModel
{
    /// <summary>Opere piaciute che servono prima di proporre qualcosa.</summary>
    public const int MinLiked = 5;
    /// <summary>Metà del peso di un segnale dopo questo tempo.</summary>
    public static readonly TimeSpan HalfLife = TimeSpan.FromDays(182);

    static readonly Dictionary<char, double> TypeWeight = new() { ['g'] = 1.0, ['d'] = 1.6, ['a'] = 0.9, ['c'] = 0.4, ['y'] = 0.4, ['k'] = 0.1 };

    /// <summary>Una feature valida: prefisso noto, due punti, testo da 1 a 120 caratteri.</summary>
    public static bool ValidFeature(string f) => f.Length is > 2 and <= 122 && f[1] == ':' && TypeWeight.ContainsKey(f[0]);

    /// <summary>Caratteristiche di un'opera dai dati di TMDB o, se mancano, da quelli della guida.</summary>
    public static List<string> FeaturesOf(WorkSearchHit w)
    {
        var res = new List<string>();
        var genres = w.GenreIds.Count > 0 ? w.GenreIds.Take(3).ToList() : TmdbGenres.FromGuide(w.GuideGenre) is int g and > 0 ? [g] : new List<int>();
        res.AddRange(genres.Select(x => "g:" + x.ToString(CultureInfo.InvariantCulture)));
        res.AddRange(People(w.Directors, 2).Select(x => "d:" + x));
        res.AddRange(People(w.Actors, 3).Select(x => "a:" + x));
        string country = w.Country.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        if (country.Length is > 0 and <= 60) res.Add("c:" + country);
        if (w.Year >= 1900) res.Add("y:" + (w.Year / 10 * 10).ToString(CultureInfo.InvariantCulture));
        res.Add("k:" + (w.Kind == "episode" ? "series" : w.Kind));
        return res;
    }

    static IEnumerable<string> People(string list, int max) =>
        list.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Where(x => x.Length is > 1 and <= 120).Take(max);

    /// <summary>Nome da mostrare: «Crime», «Michael Mann», «Anni '80», «Serie TV».</summary>
    public static string Label(string f)
    {
        string v = f.Length > 2 ? f[2..] : "";
        return f[0] switch
        {
            'g' => int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out int id) && TmdbGenres.Name(id) is { Length: > 0 } n ? n : v,
            'y' => int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out int y) ? (y >= 2000 ? $"Anni {y}" : $"Anni '{y % 100:00}") : v,
            'k' => v switch { "film" => "Film", "series" => "Serie TV", "documentary" => "Documentari", _ => "Programmi" },
            _ => v,
        };
    }

    /// <summary>Gruppo della feature per la pagina I tuoi gusti: genre, director, actor, country, decade, kind.</summary>
    public static string Group(string f) => f[0] switch
    {
        'g' => "genre", 'd' => "director", 'a' => "actor", 'c' => "country", 'y' => "decade", _ => "kind",
    };

    /// <summary>Il profilo dai segnali: ogni segnale (con il peso che cala nel tempo) si somma sulle caratteristiche della sua opera.</summary>
    public static TasteProfile Build(IEnumerable<TasteSignal> signals, IReadOnlyDictionary<long, List<string>> features, IEnumerable<string> mutes, DateTimeOffset now)
    {
        var p = new TasteProfile();
        var perWork = new Dictionary<long, double>();
        foreach (var s in signals)
        {
            perWork[s.WorkId] = perWork.GetValueOrDefault(s.WorkId) + s.Weight;
            if (!features.TryGetValue(s.WorkId, out var fs) || fs.Count == 0) continue;
            double age = Math.Max(0, (now - s.At).TotalDays);
            double w = s.Weight * Math.Pow(0.5, age / HalfLife.TotalDays);
            foreach (string f in fs)
            {
                p.Weights[f] = p.Weights.GetValueOrDefault(f) + w;
                if (w > 0 && (!p.Sources.TryGetValue(f, out var cur) || w > cur.Weight)) p.Sources[f] = (s.WorkId, w);
            }
        }
        p.Liked = perWork.Count(x => x.Value >= 1);
        p.Loved.AddRange(perWork.Where(x => x.Value >= 2).OrderByDescending(x => x.Value).Select(x => x.Key));
        foreach (string m in mutes) { p.Muted.Add(m); p.Weights[m] = Math.Min(p.Weights.GetValueOrDefault(m), -3); }
        return p;
    }

    /// <summary>
    /// Le scelte per il profilo tra i candidati, le migliori prima. Quanto un titolo è adatto (Match, 0-100): 60% gusti
    /// (rispetto al candidato più vicino), 25% voto, 15% consigliato da TMDB accanto a un film amato. Un titolo con una
    /// caratteristica «Non mi interessa» o con gusti negativi resta fuori. Varietà: tra i primi <paramref name="max"/> al
    /// massimo 3 dello stesso genere principale; ogni 5 posti uno «fuori dal solito» (voto alto, lontano dai gusti).
    /// </summary>
    public static List<TastePick> Rank(TasteProfile profile, IReadOnlyList<TasteCandidate> candidates, int max) =>
        Rank(Score(profile, candidates), profile, candidates, max);

    /// <summary>Un candidato con il suo punteggio grezzo, la caratteristica che pesa di più e il dettaglio dei contributi.</summary>
    sealed record Scored(TasteCandidate C, double Raw, string Top, string MutedBy, List<TasteContribution> Parts);

    static double Quality(double? r) => r is double v ? Math.Clamp((v - 5) / 3.5, 0, 1) : 0.4;

    static List<Scored> Score(TasteProfile profile, IReadOnlyList<TasteCandidate> candidates)
    {
        var df = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var c in candidates) foreach (string f in c.Features.Distinct()) df[f] = df.GetValueOrDefault(f) + 1;
        double Idf(string f) => Math.Log(1 + (double)candidates.Count / (1 + df.GetValueOrDefault(f)));
        var res = new List<Scored>();
        foreach (var c in candidates)
        {
            double raw = 0, best = 0;
            string top = "";
            var parts = new List<TasteContribution>();
            foreach (string f in c.Features.Distinct())
            {
                double pw = profile.Weights.GetValueOrDefault(f), idf = Idf(f), tw = TypeWeight[f[0]];
                double v = pw * idf * tw;
                parts.Add(new TasteContribution(f, Label(f), Math.Round(pw, 3), Math.Round(idf, 3), tw, Math.Round(v, 3)));
                raw += v;
                if (v > best && f[0] != 'k') { best = v; top = f; }
            }
            raw /= Math.Sqrt(Math.Max(1, c.Features.Count));
            res.Add(new Scored(c, raw, top, c.Features.FirstOrDefault(profile.Muted.Contains) ?? "", parts));
        }
        return res;
    }

    static double MaxRaw(List<Scored> all) => all.Where(x => x.MutedBy.Length == 0).Select(x => x.Raw).DefaultIfEmpty(0).Max() is double m && m > 0 ? m : 0;
    // per te: almeno il 15% del candidato più vicino ai gusti (o consigliato da TMDB); sotto, con un voto alto, è «fuori dal solito»
    static bool Near(double raw, double maxRaw) => maxRaw > 0 && raw >= 0.15 * maxRaw;
    static double TasteOf(double raw, double maxRaw) => maxRaw > 0 ? Math.Clamp(raw / maxRaw, 0, 1) : 0;
    static int MatchOf(Scored x, double maxRaw) =>
        (int)Math.Round(100 * (0.6 * TasteOf(x.Raw, maxRaw) + 0.25 * Quality(x.C.Rating) + (x.C.RecommendedBy != null ? 0.15 : 0)));

    static List<TastePick> Rank(List<Scored> all, TasteProfile profile, IReadOnlyList<TasteCandidate> candidates, int max)
    {
        if (candidates.Count == 0) return [];
        var scored = all.Where(x => x.MutedBy.Length == 0).ToList();
        double maxRaw = MaxRaw(all);
        var picks = scored
            .Where(x => Near(x.Raw, maxRaw) || (x.C.RecommendedBy != null && x.Raw >= 0))
            .Select(x =>
            {
                bool rec = x.C.RecommendedBy != null;
                return new TastePick(x.C.WorkId, MatchOf(x, maxRaw), rec ? "" : x.Top, rec ? x.C.RecommendedBy : (x.Top.Length > 0 && profile.Sources.TryGetValue(x.Top, out var s) ? s.Work : null),
                    false, rec);
            })
            .OrderByDescending(x => x.Match).ThenBy(x => x.WorkId).ToList();
        var chosen = picks.Select(x => x.WorkId).ToHashSet();
        var explore = scored
            .Where(x => !chosen.Contains(x.C.WorkId) && x.Raw >= 0 && x.C.Rating >= 7.3)
            .OrderByDescending(x => x.C.Rating).ThenBy(x => x.C.WorkId)
            .Select(x => new TastePick(x.C.WorkId, (int)Math.Round(100 * 0.25 * Quality(x.C.Rating)), "", null, true, false))
            .ToList();

        // varietà: tra i primi max, al massimo 3 per genere principale; gli altri dopo, nell'ordine
        var mainGenre = candidates.ToDictionary(c => c.WorkId, c => c.Features.FirstOrDefault(f => f[0] == 'g') ?? c.Features.FirstOrDefault(f => f[0] == 'k') ?? "");
        var head = new List<TastePick>();
        var tail = new List<TastePick>();
        var perGenre = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var x in picks)
        {
            string g = mainGenre.GetValueOrDefault(x.WorkId) ?? "";
            if (head.Count < max && perGenre.GetValueOrDefault(g) < 3) { head.Add(x); perGenre[g] = perGenre.GetValueOrDefault(g) + 1; }
            else tail.Add(x);
        }
        var ordered = head.Concat(tail).ToList();
        var res = new List<TastePick>();
        int e = 0, i = 0;
        while (res.Count < max && (i < ordered.Count || e < explore.Count))
        {
            if (res.Count % 5 == 4 && e < explore.Count) res.Add(explore[e++]);
            else if (i < ordered.Count) res.Add(ordered[i++]);
            else res.Add(explore[e++]);
        }
        return res;
    }

    /// <summary>
    /// La scorecard: ogni candidato con il punteggio scomposto e dove è finito (in «Scelti per te» tra i primi
    /// <paramref name="max"/>, fuori dal solito, sotto soglia, escluso). Stesso calcolo di <see cref="Rank(TasteProfile, IReadOnlyList{TasteCandidate}, int)"/>.
    /// </summary>
    public static List<TasteScoreRow> Scorecard(TasteProfile profile, IReadOnlyList<TasteCandidate> candidates, int max)
    {
        var all = Score(profile, candidates);
        double maxRaw = MaxRaw(all);
        var ranked = Rank(all, profile, candidates, max);
        var pos = new Dictionary<long, (int Pos, TastePick Pick)>();
        for (int i = 0; i < ranked.Count; i++) pos[ranked[i].WorkId] = (i + 1, ranked[i]);
        var res = new List<TasteScoreRow>();
        foreach (var x in all)
        {
            string status;
            int position = 0, match = MatchOf(x, maxRaw);
            if (x.MutedBy.Length > 0) status = "muted";
            else if (pos.TryGetValue(x.C.WorkId, out var p)) { position = p.Pos; match = p.Pick.Match; status = p.Pick.Explore ? "explore" : "picked"; }
            else if (x.Raw < 0) status = "negative";
            else if (Near(x.Raw, maxRaw) || x.C.RecommendedBy != null) status = "beyond";
            else status = "below";
            res.Add(new TasteScoreRow(x.C.WorkId, status, position, match, Math.Round(x.Raw, 3), Math.Round(TasteOf(x.Raw, maxRaw), 3),
                Math.Round(Quality(x.C.Rating), 3), x.C.RecommendedBy, x.MutedBy, [.. x.Parts.OrderByDescending(c => Math.Abs(c.Value))]));
        }
        return [.. res.OrderBy(r => r.Position == 0 ? int.MaxValue : r.Position).ThenByDescending(r => r.Match).ThenByDescending(r => r.Raw).ThenBy(r => r.WorkId)];
    }

    /// <summary>
    /// Il perché di una scelta, da mostrare: «Simile a «Heat», che ti è piaciuto», «Regia di Michael Mann, come «Heat»»,
    /// «Con Al Pacino, come «Il padrino»», «Crime, come «Heat»», «Fuori dal tuo solito». <paramref name="title"/> dà il
    /// titolo di un'opera (vuoto se non c'è).
    /// </summary>
    public static string Reason(TastePick p, Func<long, string> title)
    {
        string src = p.ReasonWork is long w ? title(w) : "";
        string like = src.Length > 0 ? $", come «{src}»" : "";
        if (p.Explore) return "Fuori dal tuo solito";
        if (p.Recommended) return src.Length > 0 ? $"Simile a «{src}», che ti è piaciuto" : "Simile a un titolo che ti è piaciuto";
        if (p.ReasonFeature.Length < 3) return "Vicino ai tuoi gusti";
        string label = Label(p.ReasonFeature);
        return p.ReasonFeature[0] switch
        {
            'd' => $"Regia di {label}{like}",
            'a' => $"Con {label}{like}",
            _ => $"{label}{like}",
        };
    }

    /// <summary>Le caratteristiche più forti del profilo per gruppo (al massimo <paramref name="perGroup"/>), pesi in 0-100.</summary>
    public static List<TasteFeature> Top(TasteProfile p, int perGroup)
    {
        var positive = p.Weights.Where(x => x.Value > 0 && !p.Muted.Contains(x.Key) && x.Key[0] != 'k').ToList();
        var res = new List<TasteFeature>();
        foreach (var g in positive.GroupBy(x => Group(x.Key)))
        {
            double top = g.Max(x => x.Value);
            res.AddRange(g.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal).Take(perGroup)
                .Select(x => new TasteFeature(x.Key, Label(x.Key), Math.Round(100 * x.Value / top), p.Sources.TryGetValue(x.Key, out var s) ? s.Work : null)));
        }
        return res;
    }
}
