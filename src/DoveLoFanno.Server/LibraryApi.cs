using System.Globalization;
using System.Text;
using DoveLoFanno.Data;
using DoveLoFanno.Library;
using DoveLoFanno.Ratings;

namespace DoveLoFanno.Server;

public sealed record NewLibraryFolder(string Path, string? Kind);
public sealed record LibraryFolderPatch(string? Kind, bool? Enabled);
public sealed record LibraryStatus(
    bool Scanning, string Status, DateTimeOffset? LastScanAt, ScanReport? LastReport, LibraryCounts Counts, bool HasTmdbKey, string CopyStatus,
    IReadOnlyList<LibraryFolderRow> Folders);
/// <summary>Cartella delle copie nuove; vuota = quella predefinita, tra le registrazioni.</summary>
public sealed record CopiesFolder(string? Path);
/// <summary>Una copia per il browser; SizeGb è null se il disco non si raggiunge.</summary>
public sealed record BrowserCopy(long ItemId, long? WorkId, string Title, string Subtitle, string Poster, double? SizeGb, bool OriginalMissing,
    IReadOnlyList<string> WatchedBy, IReadOnlyList<string> WatchingBy);
/// <summary>Le copie per il browser e la cartella di quelle nuove (IsDefault = quella predefinita, tra le registrazioni).</summary>
public sealed record CopiesDetail(string Folder, bool IsDefault, bool Reachable, double? FreeGb, double CopiesGb, IReadOnlyList<BrowserCopy> Copies);
public sealed record ProgressBody(int PositionS, int? DurationS);
public sealed record ProgressReply(bool Watched);
public sealed record MatchBody(string Title, int Year, string Kind, int? TmdbId, int? Season, int? Episode);
public sealed record MatchCandidate(int TmdbId, string Kind, string Title, string OriginalTitle, int Year, int Votes);
/// <summary>Nuova lista; con Query è dinamica (la ricerca avanzata salvata).</summary>
public sealed record NewList(string Name, bool Family, SavedQuery? Query = null);
/// <summary>Modifica di una lista: nome, famiglia, ricerca (solo dinamiche), presenza nella pagina principale del profilo.</summary>
public sealed record ListPatch(string? Name, bool? Family, SavedQuery? Query = null, bool? OnHome = null);

/// <summary>API della libreria, del player e delle liste (aggiunte compatibili della wave 6).</summary>
public static class LibraryApi
{
    static readonly string[] Sections = ["all", "films", "series", "documentaries", "programmes", "recordings", "unmatched", "watched"];
    static readonly string[] Sorts = ["added", "title", "rating", "stars"];
    static readonly string[] FolderKinds = ["auto", "films", "series"];
    static readonly string[] WorkKinds = ["film", "series", "documentary", "programme"];

    public static void Map(RouteGroupBuilder api)
    {
        var lib = api.MapGroup("/library").WithTags("Libreria");

        lib.MapGet("", IResult (string? section, long? profileId, string? sort, string? text, ServerContext ctx, LibraryHost host) =>
        {
            host.CheckCopiesSoon();
            section ??= "all";
            sort ??= "added";
            if (!Sections.Contains(section)) return Results.BadRequest(new ApiError("sezione: " + string.Join(", ", Sections)));
            if (!Sorts.Contains(sort)) return Results.BadRequest(new ApiError("ordine: " + string.Join(", ", Sorts)));
            return Results.Ok(ctx.Library.Entries(section, profileId, sort, text));
        })
            .WithSummary("Opere della libreria per sezione (all, films, series, documentaries, programmes, recordings, unmatched, watched = visti o votati dal profilo) con lo stato del profilo; il profilo bambino vede solo i titoli adatti")
            .Produces<List<LibraryEntry>>().Produces<ApiError>(StatusCodes.Status400BadRequest);

        lib.MapGet("/status", (ServerContext ctx, LibraryHost host) => StatusOf(ctx, host))
            .WithSummary("Stato della libreria: scansione, numeri, cartelle, copie per il browser")
            .Produces<LibraryStatus>();

        lib.MapPost("/scan", (LibraryHost host) => { host.ScanNow(); return Results.Accepted(); })
            .WithSummary("Rilegge subito le cartelle della libreria")
            .Produces(StatusCodes.Status202Accepted);

        // ---------------------------------------------------------------- cartelle
        lib.MapGet("/folders", (ServerContext ctx) => ctx.Library.Folders())
            .WithSummary("Cartelle della libreria").Produces<List<LibraryFolderRow>>();

        lib.MapPost("/folders", IResult (NewLibraryFolder body, ServerContext ctx, LibraryHost host) =>
        {
            string kind = body.Kind ?? "auto";
            if (!FolderKinds.Contains(kind)) return Results.BadRequest(new ApiError("tipo: auto, films o series"));
            string path = (body.Path ?? "").Trim();
            if (path.Length == 0 || !Path.IsPathFullyQualified(path)) return Results.BadRequest(new ApiError("serve il percorso completo della cartella sul server"));
            path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            if (!Directory.Exists(path)) return Results.BadRequest(new ApiError("il server non vede questa cartella"));
            if (ctx.Library.AddFolder(path, kind) is not long id) return Results.Conflict(new ApiError("questa cartella c'è già"));
            host.ScanNow();
            return Results.Created($"/api/v1/library/folders/{id}", ctx.Library.Folder(id));
        })
            .WithSummary("Aggiunge una cartella del server (Film, Serie...) e la scansiona")
            .Produces<LibraryFolderRow>(StatusCodes.Status201Created).Produces<ApiError>(StatusCodes.Status400BadRequest).Produces<ApiError>(StatusCodes.Status409Conflict);

        lib.MapPatch("/folders/{id:long}", IResult (long id, LibraryFolderPatch body, ServerContext ctx, LibraryHost host) =>
        {
            if (body.Kind != null && !FolderKinds.Contains(body.Kind)) return Results.BadRequest(new ApiError("tipo: auto, films o series"));
            if (!ctx.Library.UpdateFolder(id, body.Kind, body.Enabled)) return Results.NotFound();
            host.ScanNow();
            return Results.Ok(ctx.Library.Folder(id));
        })
            .WithSummary("Cambia il tipo di una cartella o la sospende").Produces<LibraryFolderRow>().Produces(StatusCodes.Status404NotFound)
            .Produces<ApiError>(StatusCodes.Status400BadRequest);

        lib.MapDelete("/folders/{id:long}", IResult (long id, ServerContext ctx) =>
        {
            var copies = ctx.Library.CopiesOfFolder(id);
            if (!ctx.Library.DeleteFolder(id)) return Results.NotFound();
            foreach (string f in copies) DeleteCopy(f);      // senza i film resterebbero sul disco e nessuno le vedrebbe più
            return Results.NoContent();
        })
            .WithSummary("Toglie la cartella dalla libreria (i file sul disco restano)")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        // ---------------------------------------------------------------- copie per il browser: dove stanno e quali togliere (23/12/2026)
        lib.MapGet("/copies", (ServerContext ctx, LibraryHost host) => Copies(ctx, host))
            .WithSummary("Copie per il browser: cartella, spazio occupato e libero, elenco dalle più grandi con chi le ha viste")
            .Produces<CopiesDetail>();

        lib.MapPut("/copies/folder", IResult (CopiesFolder body, ServerContext ctx, LibraryHost host) =>
        {
            string path = (body.Path ?? "").Trim();
            if (path.Length > 0)
            {
                if (!Path.IsPathFullyQualified(path)) return Results.BadRequest(new ApiError("serve il percorso completo della cartella sul server"));
                path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
                if (path == ctx.Library.DefaultCopiesDir) path = "";
                else if (!Directory.Exists(path)) return Results.BadRequest(new ApiError("il server non vede questa cartella: va creata prima"));
            }
            if (path.Length == 0)
            {
                try { ctx.Library.CreateDefaultDir(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { return Results.BadRequest(new ApiError("il server non può scrivere nella cartella delle registrazioni")); }
            }
            if (path.Length > 0)
            {
                var taken = ctx.Library.Folders().Select(f => f.Path).Concat(new[] { DoveLoFanno.Recording.LibraryLayout.Films, DoveLoFanno.Recording.LibraryLayout.Series,
                    DoveLoFanno.Recording.LibraryLayout.Programmes, DoveLoFanno.Recording.LibraryLayout.Audio }.Select(x => Path.Combine(ctx.RecordingsDir, x)));
                if (taken.FirstOrDefault(t => Inside(path, t)) is { } lib)
                    return Results.BadRequest(new ApiError($"questa cartella sta dentro «{lib}»: Plex e Jellyfin mostrerebbero ogni film due volte. Scegline una fuori"));
                try { File.WriteAllText(Path.Combine(path, LibraryStore.CopiesMarker), ""); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                { return Results.BadRequest(new ApiError("il server non può scrivere in questa cartella: forse è collegata in sola lettura")); }
            }
            ctx.Settings.Set("CopiesDir", path);
            return Results.Ok(Copies(ctx, host));
        })
            .WithSummary("Sceglie la cartella delle copie nuove (vuoto = quella predefinita, tra le registrazioni); quelle già fatte restano dove sono")
            .Produces<CopiesDetail>().Produces<ApiError>(StatusCodes.Status400BadRequest);

        lib.MapDelete("/items/{id:long}/copy", IResult (long id, ServerContext ctx) =>
        {
            if (ctx.Library.ForgetLostCopies(id) > 0) return Results.NoContent();      // già cancellata da fuori
            if (ctx.Library.Copies().FirstOrDefault(x => x.ItemId == id) is not { } copy) return Results.NotFound();
            if (DeleteCopy(copy.File) is { } why) return Results.Conflict(new ApiError(why));
            ctx.Library.SetCopy(id, "needed");
            return Results.NoContent();
        })
            .WithSummary("Cancella la copia per il browser di un film; l'originale, la visione e i voti restano")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status409Conflict);

        // ---------------------------------------------------------------- file e player
        lib.MapGet("/items/{id:long}", IResult (long id, long? profileId, ServerContext ctx) =>
            ctx.Library.Item(id, profileId) is { } it ? Results.Ok(it) : Results.NotFound())
            .WithSummary("Un file per il player: titolo, durata, tracce, sottotitoli, ripresa del profilo, episodio successivo")
            .Produces<LibraryItemDetail>().Produces(StatusCodes.Status404NotFound);

        lib.MapGet("/items/{id:long}/stream", IResult (long id, ServerContext ctx) =>
        {
            if (ctx.Library.StreamPath(id) is not { } s || !File.Exists(s.Path)) return Results.NotFound();
            if (!s.Ready) return Results.Conflict(new ApiError("per guardarlo nel browser serve prima una copia (stato: " + (s.CopyState.Length > 0 ? s.CopyState : "da fare") + ")"));
            return Results.File(s.Path, ContentType(s.Path), enableRangeProcessing: true);
        })
            .WithSummary("Il video per il browser, con richieste a intervalli (per saltare avanti e indietro)")
            .Produces(StatusCodes.Status200OK, contentType: "video/mp4").Produces(StatusCodes.Status206PartialContent)
            .Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status409Conflict);

        // profileId (facoltativo, 24/11/2026): il profilo che riceve la notifica a copia finita; senza, tutti
        lib.MapPost("/items/{id:long}/prepare", IResult (long id, long? profileId, ServerContext ctx, LibraryHost host) =>
        {
            if (ctx.Library.StreamPath(id) is not { } s) return Results.NotFound();
            if (s.Ready) return Results.NoContent();
            if (s.CopyState is "" or "done") return Results.NoContent();
            if (!host.CopiesDirReachable) return Results.Conflict(new ApiError("La cartella delle copie non si raggiunge: il disco è collegato e il NAS è acceso?"));
            if (s.CopyState is "needed" or "failed" && Plan(ctx, host, id) is { Fits: false } full)
                return Results.Conflict(new ApiError($"Non c'è posto: la copia può pesare {Gb(full.CopyGb)} e sul disco del server ci sono {Gb(full.FreeGb ?? 0)} liberi, di cui {Gb(full.MinFreeGb)} da lasciare. Libera spazio e riprova."));
            if (!ctx.Library.QueueCopy(id)) return Results.Conflict(new ApiError("il file non si legge: non si può preparare"));
            host.CopyQueued(id, profileId);
            return Results.Accepted();
        })
            .WithSummary("Prepara la copia per il browser (MKV, TS, audio AC3, HEVC...): 202 in coda, 204 se si guarda già così")
            .Produces(StatusCodes.Status202Accepted).Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound)
            .Produces<ApiError>(StatusCodes.Status409Conflict);

        // prima di preparare (23/12/2026): quanto pesa la copia e quanto resta libero dopo
        lib.MapGet("/items/{id:long}/prepare", IResult (long id, ServerContext ctx, LibraryHost host) =>
            Plan(ctx, host, id) is { } p ? Results.Ok(p) : Results.NotFound())
            .WithSummary("Quanto spazio prenderà la copia per il browser (stima) e quanto ne resterà libero")
            .Produces<CopyPlan>().Produces(StatusCodes.Status404NotFound);

        lib.MapGet("/items/{id:long}/subtitles/{track}", async Task<IResult> (long id, string track, ServerContext ctx, CancellationToken ct) =>
        {
            if (ctx.Library.ItemPath(id) is not { } path) return Results.NotFound();
            if (track.Length < 2 || !int.TryParse(track.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int n)) return Results.NotFound();
            if (track[0] == 'f')
            {
                var files = LibraryStore.SidecarSubtitles(path);
                if (n >= files.Count) return Results.NotFound();
                string text = ReadText(files[n]);
                if (Path.GetExtension(files[n]).Equals(".srt", StringComparison.OrdinalIgnoreCase)) text = MediaProbe.SrtToVtt(text);
                return Results.Text(text, "text/vtt", Encoding.UTF8);
            }
            if (track[0] != 's' || ctx.Library.StoredProbe(id) is not { } probe || n >= probe.Subtitles.Count || !MediaProbe.IsTextSubtitle(probe.Subtitles[n].Codec))
                return Results.NotFound();
            string dir = Path.Combine(ctx.DataDir, "subs");
            Directory.CreateDirectory(dir);
            string vtt = Path.Combine(dir, $"{id}-s{n}.vtt");
            if (!File.Exists(vtt) || File.GetLastWriteTimeUtc(vtt) < File.GetLastWriteTimeUtc(path))
            {
                string tmp = vtt + ".tmp";
                int code = await ctx.Tools.RunFfmpegAsync(["-hide_banner", "-y", "-i", path, "-map", $"0:s:{n}", "-f", "webvtt", tmp],
                    Path.Combine(ctx.LogDir, $"sottotitoli-{id}.log"), ct);
                if (code != 0 || !File.Exists(tmp)) return Results.NotFound();
                File.Move(tmp, vtt, true);
            }
            return Results.File(vtt, "text/vtt");
        })
            .WithSummary("Sottotitoli in WebVTT: s0, s1... dentro il file; f0, f1... file .srt o .vtt accanto")
            .Produces(StatusCodes.Status200OK, contentType: "text/vtt").Produces(StatusCodes.Status404NotFound);

        lib.MapPut("/items/{id:long}/match", async Task<IResult> (long id, MatchBody body, ServerContext ctx, CancellationToken ct) =>
        {
            if (ctx.Library.ItemPath(id) == null) return Results.NotFound();
            string title = (body.Title ?? "").Trim();
            if (title.Length == 0 || !WorkKinds.Contains(body.Kind)) return Results.BadRequest(new ApiError("servono titolo e tipo (film, series, documentary, programme)"));
            var now = ctx.Clock.GetUtcNow();
            bool series = body.Kind == "series" || (body.Kind == "documentary" && body.Season != null);
            long top;
            if (body.TmdbId is int tmdb)
                top = series
                    ? ctx.Library.SeriesWork(title, body.Year, tmdb, "", "", 0, 0, body.Kind == "documentary", now)
                    : ctx.Library.FilmWork(title, body.Year, tmdb, "", "", 0, 0, body.Kind == "documentary", now);
            else
                top = ctx.Library.LocalWork(title, body.Year, series ? "series" : body.Kind, now);
            long work = series && body.Season is int s && body.Episode is int e ? ctx.Library.EpisodeWork(top, s, e, "", now) : top;
            ctx.Library.SetMatch(id, work, "manual");
            await RefreshDetailsAsync(ctx, top, ct);
            return Results.Ok(ctx.Library.Item(id, null));
        })
            .WithSummary("Abbinamento a mano di un file: a un risultato TMDB (tmdbId) o solo con titolo e anno")
            .Produces<LibraryItemDetail>().Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status400BadRequest);

        lib.MapDelete("/items/{id:long}", IResult (long id, bool? deleteFile, ServerContext ctx) =>
        {
            if (ctx.Library.Remove(id) is not { } r) return Results.NotFound();
            TryDelete(r.Copy);
            if (deleteFile == true)
            {
                TryDelete(r.Path);
                TryDelete(Path.ChangeExtension(r.Path, ".nfo"));
            }
            return Results.NoContent();
        })
            .WithSummary("Toglie un file dalla libreria; con deleteFile=true lo cancella anche dal disco (con il suo .nfo)")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        lib.MapGet("/match", async Task<IResult> (string q, int? year, string? kind, ServerContext ctx, CancellationToken ct) =>
        {
            string key = ctx.Settings.Get("TmdbKey");
            if (key.Length == 0) return Results.Conflict(new ApiError("per cercare su TMDB serve la chiave (Impostazioni › Voti dei film)"));
            if (string.IsNullOrWhiteSpace(q)) return Results.BadRequest(new ApiError("testo da cercare mancante"));
            var tmdb = new TmdbClient(ctx.Http, key);
            try
            {
                bool tv = kind == "tv";
                int y = year ?? 0;
                var res = tv ? await tmdb.SearchTvAsync(q.Trim(), y, ct) : await tmdb.SearchMovieAsync(q.Trim(), y, ct);
                // l'anno del file è spesso sbagliato di uno (Shutter Island "2009", per TMDB 2010): senza risultati si
                // cerca senza anno, con prima i titoli dell'anno vicino
                if (res.Count == 0 && y > 0)
                    res = tv ? await tmdb.SearchTvAsync(q.Trim(), 0, ct) : await tmdb.SearchMovieAsync(q.Trim(), 0, ct);
                return Results.Ok(res.OrderByDescending(m => y > 0 && m.Year > 0 && Math.Abs(m.Year - y) <= 1).ThenByDescending(m => m.VoteCount).Take(20)
                    .Select(m => new MatchCandidate(m.Id, tv ? "tv" : "movie", m.Title, m.OriginalTitle, m.Year, m.VoteCount)).ToList());
            }
            catch (TmdbKeyException ex) { return Results.Conflict(new ApiError(ex.Message)); }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
            {
                return Results.Json(new ApiError("TMDB non risponde"), statusCode: StatusCodes.Status502BadGateway);
            }
        })
            .WithSummary("Cerca su TMDB per l'abbinamento a mano (kind = movie o tv)")
            .Produces<List<MatchCandidate>>().Produces<ApiError>(StatusCodes.Status400BadRequest).Produces<ApiError>(StatusCodes.Status409Conflict)
            .Produces<ApiError>(StatusCodes.Status502BadGateway);

        // ---------------------------------------------------------------- per profilo: ripresa, visto, liste
        var prof = api.MapGroup("/profiles").WithTags("Profili");

        prof.MapPut("/{id:long}/items/{itemId:long}/progress", IResult (long id, long itemId, ProgressBody body, ServerContext ctx) =>
            ctx.Library.Progress(id, itemId, body.PositionS, body.DurationS ?? 0, ctx.Clock.GetUtcNow()) switch
            {
                ProgressResult.NotFound => Results.NotFound(),
                var r => Results.Ok(new ProgressReply(r == ProgressResult.Watched)),
            })
            .WithSummary("Punto di ripresa del profilo; oltre il 90% il titolo diventa visto ed esce dalla mia serata")
            .Produces<ProgressReply>().Produces(StatusCodes.Status404NotFound);

        prof.MapPost("/{id:long}/items/{itemId:long}/watched", IResult (long id, long itemId, ServerContext ctx) =>
            ctx.Library.MarkWatched(id, itemId, ctx.Clock.GetUtcNow()) ? Results.NoContent() : Results.NotFound())
            .WithSummary("Segna un file (e la sua opera) come visto dal profilo")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        prof.MapGet("/{id:long}/continue", IResult (long id, ServerContext ctx, LibraryHost host) =>
        {
            host.CheckCopiesSoon();
            if (ctx.Profiles.Get(id) == null) return Results.NotFound();
            return Results.Ok(ctx.Library.Continue(id));
        })
            .WithSummary("Continua a guardare: i file iniziati e non finiti dal profilo")
            .Produces<List<LibraryItemDetail>>().Produces(StatusCodes.Status404NotFound);

        prof.MapGet("/{id:long}/lists", IResult (long id, ServerContext ctx) =>
            ctx.Lists.Lists(id) is { } l ? Results.Ok(l) : Results.NotFound())
            .WithSummary("Liste che il profilo vede: la mia serata, le sue, quelle di famiglia")
            .Produces<List<ListSummary>>().Produces(StatusCodes.Status404NotFound);

        prof.MapPost("/{id:long}/lists", IResult (long id, NewList body, ServerContext ctx) =>
        {
            if (body.Query?.Validate() is { Length: > 0 } why) return Results.BadRequest(new ApiError(why));
            var (r, listId) = ctx.Lists.Create(id, body.Name, body.Family, ctx.Clock.GetUtcNow(), body.Query);
            return r == ListResult.Ok ? Results.Created($"/api/v1/profiles/{id}/lists/{listId}", ctx.Lists.Lists(id)!.First(x => x.Id == listId)) : ListError(r);
        })
            .WithSummary("Nuova lista del profilo o della famiglia (solo gli adulti); con query è una lista dinamica (ricerca avanzata salvata)")
            .Produces<ListSummary>(StatusCodes.Status201Created).Produces(StatusCodes.Status404NotFound)
            .Produces<ApiError>(StatusCodes.Status400BadRequest).Produces<ApiError>(StatusCodes.Status403Forbidden);

        prof.MapGet("/{id:long}/lists/{listId:long}", IResult (long id, long listId, string? sort, ServerContext ctx) =>
            ctx.Lists.Detail(id, listId, sort ?? "added", ctx.Clock.GetUtcNow(), ctx.Subscriptions.OfProfile(id)?.Services) is { } d ? Results.Ok(d) : Results.NotFound())
            .WithSummary("I titoli di una lista con voto, stelle del profilo, file in casa e prossimo passaggio (sort = added, title, rating, stars)")
            .Produces<ListDetail>().Produces(StatusCodes.Status404NotFound);

        prof.MapPatch("/{id:long}/lists/{listId:long}", IResult (long id, long listId, ListPatch body, ServerContext ctx, NotifyHost notify) =>
        {
            if (body.Query?.Validate() is { Length: > 0 } why) return Results.BadRequest(new ApiError(why));
            var r = ctx.Lists.Update(id, listId, body.Name, body.Family, body.Query, body.OnHome, ctx.Clock.GetUtcNow());
            if (r != ListResult.Ok) return ListError(r);
            if (body.Query != null || body.OnHome != null) notify.ProposalsChanged();
            return Results.Ok(ctx.Lists.Lists(id)!.First(x => x.Id == listId));
        })
            .WithSummary("Rinomina una lista, la sposta in famiglia, cambia la ricerca di una lista dinamica o la mette (onHome) nella pagina principale del profilo")
            .Produces<ListSummary>().Produces(StatusCodes.Status404NotFound)
            .Produces<ApiError>(StatusCodes.Status400BadRequest).Produces<ApiError>(StatusCodes.Status403Forbidden).Produces<ApiError>(StatusCodes.Status409Conflict);

        prof.MapGet("/{id:long}/lists/{listId:long}/results", async Task<IResult> (long id, long listId, int? limit, ServerContext ctx, CancellationToken ct) =>
        {
            if (ctx.Profiles.Get(id) == null || ctx.Lists.QueryOf(id, listId) is not { } q) return Results.NotFound();
            // la stessa ricerca della pagina Cerca, senza i titoli «Non proporre più»
            return Results.Ok(await SearchApi.RunAsync(ctx, (q.Q ?? "").Trim(), q.ToFilter(), id, limit ?? 40, dropExcluded: true, useTmdb: true, ct));
        })
            .WithSummary("I titoli di una lista dinamica: i risultati della sua ricerca avanzata (limit come in /search)")
            .Produces<SearchResult>().Produces(StatusCodes.Status404NotFound);

        prof.MapDelete("/{id:long}/lists/{listId:long}", IResult (long id, long listId, ServerContext ctx) =>
            ctx.Lists.Delete(id, listId) is var r && r == ListResult.Ok ? Results.NoContent() : ListError(r))
            .WithSummary("Cancella una lista (non la mia serata)")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound)
            .Produces<ApiError>(StatusCodes.Status403Forbidden).Produces<ApiError>(StatusCodes.Status409Conflict);

        prof.MapPost("/{id:long}/lists/{listId:long}/items", IResult (long id, long listId, WorkRef body, ServerContext ctx) =>
            ctx.Lists.Add(id, listId, body.WorkId, ctx.Clock.GetUtcNow()) is var r && r == ListResult.Ok ? Results.NoContent() : ListError(r))
            .WithSummary("Aggiunge un'opera a una lista (se c'è già non cambia nulla)")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound)
            .Produces<ApiError>(StatusCodes.Status400BadRequest).Produces<ApiError>(StatusCodes.Status403Forbidden);

        prof.MapDelete("/{id:long}/lists/{listId:long}/items/{workId:long}", IResult (long id, long listId, long workId, ServerContext ctx) =>
            ctx.Lists.Remove(id, listId, workId) is var r && r == ListResult.Ok ? Results.NoContent() : ListError(r))
            .WithSummary("Toglie un'opera da una lista")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status403Forbidden);
    }

    static LibraryStatus StatusOf(ServerContext ctx, LibraryHost host) =>
        new(host.Scanning, host.Scanner.Status, host.LastScanAt, host.LastReport, ctx.Library.Counts(), ctx.Settings.Get("TmdbKey").Length > 0,
            host.CopyStatus, ctx.Library.Folders());

    /// <summary>Locandina e trama subito dopo un abbinamento a mano (se c'è la chiave TMDB).</summary>
    internal static async Task RefreshDetailsAsync(ServerContext ctx, long workId, CancellationToken ct)
    {
        string key = ctx.Settings.Get("TmdbKey");
        if (key.Length == 0 || ctx.Works.DetailsToRefresh(workId, ctx.Clock.GetUtcNow()) is not { } t) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(8));
        var tmdb = new TmdbClient(ctx.Http, key);
        try
        {
            var d = t.Kind == "tv" ? await tmdb.TvDetailsAsync((int)t.TmdbId, cts.Token) : await tmdb.MovieDetailsAsync((int)t.TmdbId, cts.Token);
            ctx.Works.SaveDetails(workId, d, ctx.Clock.GetUtcNow());
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or TmdbKeyException or System.Text.Json.JsonException) { }
    }

    static IResult ListError(ListResult r) => r switch
    {
        ListResult.NotFound => Results.NotFound(),
        ListResult.Forbidden => Results.Json(new ApiError("le liste di famiglia le cambiano solo gli adulti"), statusCode: StatusCodes.Status403Forbidden),
        ListResult.Fixed => Results.Conflict(new ApiError("«La mia lista» non si rinomina e non si cancella")),
        ListResult.NoWork => Results.BadRequest(new ApiError("opera sconosciuta")),
        ListResult.Dynamic => Results.BadRequest(new ApiError("è una lista dinamica: i titoli vengono dalla sua ricerca")),
        _ => Results.BadRequest(new ApiError("nome mancante o più lungo di 28 caratteri, o lista già di famiglia")),
    };

    static bool Inside(string path, string root)
    {
        static string Slash(string s) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(s)) + Path.DirectorySeparatorChar;
        return Slash(path).StartsWith(Slash(root), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }

    /// <summary>Cancella il file di una copia; il motivo se non ci riesce.</summary>
    static string? DeleteCopy(string file)
    {
        try
        {
            if (!File.Exists(file)) return "la cartella delle copie non si raggiunge";
            File.Delete(file);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return "il file è in uso o il server non può cancellarlo"; }
    }

    static CopiesDetail Copies(ServerContext ctx, LibraryHost host)
    {
        ctx.Library.ForgetLostCopies();
        var list = new List<BrowserCopy>();
        foreach (var x in ctx.Library.Copies())
        {
            long? size = null;
            try { if (new FileInfo(x.File) is { Exists: true } fi) size = fi.Length; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            list.Add(new BrowserCopy(x.ItemId, x.WorkId, x.Title, x.Subtitle, x.Poster, size is long b ? Math.Round(b / 1e9, 2) : null, x.OriginalMissing, x.WatchedBy, x.WatchingBy));
        }
        bool ok = host.CopiesDirReachable;
        double? free = ok && DoveLoFanno.Recording.DiskFree.Bytes(host.CopiesDir) is long f ? Math.Round(f / 1e9, 1) : null;
        return new CopiesDetail(host.CopiesDir, host.CopiesDir == ctx.Library.DefaultCopiesDir, ok, free, Math.Round(list.Sum(x => x.SizeGb ?? 0), 1),
            [.. list.OrderByDescending(x => x.SizeGb ?? 0).ThenBy(x => x.Title, StringComparer.CurrentCultureIgnoreCase)]);
    }

    static string Gb(double x) => x.ToString("0.#", System.Globalization.CultureInfo.GetCultureInfo("it-IT")) + " GB";

    /// <summary>Stima della copia per il browser; null se il file non c'è o non è ancora stato letto.</summary>
    static CopyPlan? Plan(ServerContext ctx, LibraryHost host, long id)
    {
        if (ctx.Library.ItemPath(id) is not { } path || ctx.Library.Item(id, null, sidecarFiles: false) is not { } item || ctx.Library.StoredProbe(id) is not { } probe) return null;
        long ahead = ctx.Library.CopiesAhead(id).Sum(x => ctx.Library.StoredProbe(x.Id) is { } p ? CopyPlan.Estimate(MediaProbe.Decide(x.Path, p), x.Size, p) : x.Size);
        var how = MediaProbe.Decide(path, probe);
        return CopyPlan.For(how, CopyPlan.Estimate(how, item.SizeBytes, probe), DoveLoFanno.Recording.DiskFree.Bytes(host.CopiesDir), ahead,
            ctx.Settings.GetInt("LowSpaceGB"), ctx.Settings.GetInt("MinFreeGB"));
    }

    static string ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".webm" => "video/webm",
        ".mp3" => "audio/mpeg",
        ".m4a" => "audio/mp4",
        ".ogg" or ".opus" => "audio/ogg",
        ".aac" => "audio/aac",
        _ => "video/mp4",
    };

    /// <summary>Sottotitoli in UTF-8 o, se non lo sono, nella codifica dei vecchi .srt italiani (Windows-1252 ≈ Latin-1).</summary>
    static string ReadText(string path)
    {
        byte[] b = File.ReadAllBytes(path);
        try { return new UTF8Encoding(false, true).GetString(b).TrimStart('﻿'); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(b); }
    }

    static void TryDelete(string path)
    {
        if (path.Length == 0) return;
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
