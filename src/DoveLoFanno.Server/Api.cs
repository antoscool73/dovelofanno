using DoveLoFanno.Data;
using DoveLoFanno.Sources;

namespace DoveLoFanno.Server;

public sealed record ApiError(string Error);
public sealed record Health(string Status, string Api, int Database, int Running);
public sealed record NewSource(string Name, string Url);
public sealed record SourcePatch(string? Name, int? MaxConnections, bool? ClearMaxConnections, bool? Enabled, int? Priority);
public sealed record ImportResult(long SourceId, int Channels, int Added, int Removed, int Drm, string EpgUrl);
/// <param name="ProfileId">chi la programma: la notifica di fine registrazione arriva solo a lui (01/12/2026); senza, a tutta la famiglia</param>
public sealed record NewRecording(long ChannelId, string Title, DateTimeOffset Start, DateTimeOffset Stop, int? BeforeMin, int? AfterMin, string? Format, long? ProgrammeId = null, long? ProfileId = null);
public sealed record NewGuideSource(string Url);
public sealed record RatingSettings(bool HasTmdbKey, string KeyHint, bool ImdbEnabled, string Status, string Error, int FilmsSearched, int FilmsFound);
public sealed record RatingSettingsPatch(string? TmdbKey, bool? ClearTmdbKey, bool? ImdbEnabled);
/// <param name="Space">avviso di spazio su disco (10/12/2026): ok, tight (resterà meno del minimo da lasciare), low (adesso
/// meno della soglia dell'avviso), full (le registrazioni in programma non ci stanno: una si interromperà)</param>
public sealed record ScheduledRecording(long Id, IReadOnlyList<string> Warnings, string Space = "ok");

/// <summary>Nuova fine di una registrazione in corso o in programma: fine effettiva, margine compreso.</summary>
public sealed record RecordingEnd(DateTimeOffset RecordTo);

/// <summary>Canali da mostrare o nascondere nella guida: Show = auto, show o hide.</summary>
public sealed record ChannelGuideBody(IReadOnlyList<long> Ids, string Show);
public sealed record ChannelGuideResult(int Changed);
public sealed record RecordingDetail(RecordingRow Recording, IReadOnlyList<PartRow> Parts);
public sealed record NewProfile(string Name, bool IsChild, string? Avatar, string? Pin, string? Icon = null);
public sealed record ProfilePatch(string? Name, bool? IsChild, string? Avatar, string? Pin, bool? ClearPin, string? Icon = null);
public sealed record PinCheck(string? Pin);
/// <param name="Version">versione del testo accettato (TERMS_VERSION dell'interfaccia)</param>
public sealed record TermsAcceptance(int Version);
public sealed record WorkRef(long WorkId);
public sealed record StarsBody(int? Stars);

/// <summary>
/// API v1. Congelata con la wave 3 (16/11/2026): il documento docs/api/openapi-v1.json è quello approvato e un test
/// controlla che il server lo produca uguale. Da qui in poi solo aggiunte compatibili (endpoint o campi nuovi, con
/// il documento aggiornato nello stesso commit); un cambiamento incompatibile è la v2.
/// </summary>
public static class Api
{
    public const string Version = "v1";

    public static void Map(WebApplication app)
    {
        var api = app.MapGroup("/api/v1");

        api.MapGet("/health", (ServerContext ctx) => new Health("ok", Version, Database.LatestVersion, ctx.Scheduler.Running.Count))
            .WithTags("Sistema").WithSummary("Stato del server");

        // ---------------------------------------------------------------- sorgenti
        var src = api.MapGroup("/sources").WithTags("Sorgenti");

        src.MapGet("", (ServerContext ctx) => ctx.Sources.Sources())
            .WithSummary("Playlist M3U dell'utente");

        src.MapPost("", async Task<IResult> (NewSource body, ServerContext ctx, ProbeHost probe, GuideHost guide, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Url)) return Results.BadRequest(new ApiError("indirizzo mancante"));
            string url = body.Url.Trim();
            if (ctx.Sources.Sources().Any(s => string.Equals(s.Url, url, StringComparison.OrdinalIgnoreCase)))
                return Results.Conflict(new ApiError("questa playlist c'è già"));
            M3uPlaylist pl;
            try { pl = M3uParser.Parse(await M3uParser.LoadTextAsync(url, ctx.Http, ct)); }
            catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException)
            {
                return Results.BadRequest(new ApiError("playlist non leggibile: " + ex.Message));
            }
            if (pl.Entries.Count == 0) return Results.BadRequest(new ApiError("la playlist non contiene canali"));
            var now = ctx.Clock.GetUtcNow();
            string name = string.IsNullOrWhiteSpace(body.Name) ? DefaultName(url) : body.Name.Trim();
            long id = ctx.Sources.AddSource(name, url, now);
            var (added, removed, drm) = ctx.Sources.Import(id, pl, now);
            probe.Enqueue(id);
            guide.Kick();
            return Results.Created($"/api/v1/sources/{id}", new ImportResult(id, pl.Entries.Count, added, removed, drm, pl.EpgUrl));
        })
            .WithSummary("Aggiunge una playlist (indirizzo http/https o file sul server), la importa e ne controlla i flussi")
            .Produces<ImportResult>(StatusCodes.Status201Created).Produces<ApiError>(StatusCodes.Status400BadRequest).Produces<ApiError>(StatusCodes.Status409Conflict);

        src.MapPatch("/{id:long}", IResult (long id, SourcePatch body, ServerContext ctx) =>
        {
            if (ctx.Sources.Source(id) is null) return Results.NotFound();
            ctx.Sources.UpdateSource(id, body.Name, body.MaxConnections, body.ClearMaxConnections == true, body.Enabled, body.Priority);
            return Results.Ok(ctx.Sources.Source(id));
        })
            .WithSummary("Modifica nome, limite di connessioni, attivazione o priorità di una playlist")
            .Produces<SourceRow>().Produces(StatusCodes.Status404NotFound);

        src.MapDelete("/{id:long}", IResult (long id, ServerContext ctx) =>
        {
            if (ctx.Sources.Source(id) is null) return Results.NotFound();
            ctx.Sources.DeleteSource(id);
            return Results.NoContent();
        })
            .WithSummary("Toglie una playlist, i suoi flussi e i canali rimasti senza flussi (restano quelli con registrazioni)")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        src.MapPost("/{id:long}/refresh", async Task<IResult> (long id, ServerContext ctx, CancellationToken ct) =>
        {
            var s = ctx.Sources.Source(id);
            if (s is null) return Results.NotFound();
            try
            {
                var pl = M3uParser.Parse(await M3uParser.LoadTextAsync(s.Url, ctx.Http, ct));
                var (added, removed, drm) = ctx.Sources.Import(id, pl, ctx.Clock.GetUtcNow());
                return Results.Ok(new ImportResult(id, pl.Entries.Count, added, removed, drm, pl.EpgUrl));
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException)
            {
                ctx.Sources.SetSourceError(id, "playlist non raggiungibile: " + ex.Message, ctx.Clock.GetUtcNow());
                return Results.Json(new ApiError("playlist non raggiungibile: " + ex.Message), statusCode: StatusCodes.Status502BadGateway);
            }
        })
            .WithSummary("Rilegge la playlist")
            .Produces<ImportResult>().Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status502BadGateway);

        src.MapPost("/{id:long}/check", IResult (long id, ServerContext ctx, ProbeHost probe) =>
        {
            if (ctx.Sources.Source(id) is null) return Results.NotFound();
            probe.Enqueue(id);
            return Results.Accepted();
        })
            .WithSummary("Controlla con ffprobe tutti i flussi della playlist, in background")
            .Produces(StatusCodes.Status202Accepted).Produces(StatusCodes.Status404NotFound);

        // ---------------------------------------------------------------- canali e flussi
        var ch = api.MapGroup("/channels").WithTags("Canali");
        ch.MapGet("", (ServerContext ctx) => ctx.Sources.Channels()).WithSummary("Canali con il numero di flussi e di flussi funzionanti");
        // aggiunta del 23/11/2026: scelta a mano dei canali nella guida (Preferenze › Canali nella guida), uno o tanti insieme
        ch.MapPut("/guide", IResult (ChannelGuideBody b, ServerContext ctx) =>
        {
            if (b.Show is not ("auto" or "show" or "hide")) return Results.BadRequest(new ApiError("show: auto, show o hide"));
            bool? v = b.Show == "auto" ? null : b.Show == "show";
            int n = b.Ids.Count(id => ctx.Sources.SetGuideShow(id, v));
            return Results.Ok(new ChannelGuideResult(n));
        })
            .WithSummary("Canali nella guida: auto (secondo il filtro «Canali»), show (sempre) o hide (mai), per uno o più canali")
            .Produces<ChannelGuideResult>().Produces<ApiError>(StatusCodes.Status400BadRequest);
        ch.MapGet("/{id:long}/streams", (long id, ServerContext ctx) => ctx.Sources.Streams(channelId: id)).WithSummary("Flussi di un canale con l'esito dell'ultimo controllo");
        // aggiunta della wave 5: per la pagina Sorgenti (conteggi e canali con problemi) senza una richiesta per canale
        api.MapGet("/streams", (long? sourceId, ServerContext ctx) => ctx.Sources.Streams(sourceId: sourceId))
            .WithTags("Canali").WithSummary("Tutti i flussi (o quelli di una playlist) con l'esito dell'ultimo controllo");

        // ---------------------------------------------------------------- registrazioni
        var rec = api.MapGroup("/recordings").WithTags("Registrazioni");

        rec.MapGet("", (ServerContext ctx) => ctx.Recordings.List()).WithSummary("Tutte le registrazioni, le più recenti prima");

        rec.MapGet("/{id:long}", IResult (long id, ServerContext ctx) =>
            ctx.Recordings.Get(id) is { } r ? Results.Ok(new RecordingDetail(r, ctx.Recordings.Parts(id))) : Results.NotFound())
            .WithSummary("Una registrazione con i suoi spezzoni")
            .Produces<RecordingDetail>().Produces(StatusCodes.Status404NotFound);

        rec.MapPost("", IResult (NewRecording body, ServerContext ctx) =>
        {
            if (string.IsNullOrWhiteSpace(body.Title)) return Results.BadRequest(new ApiError("titolo mancante"));
            if (body.Stop <= body.Start) return Results.BadRequest(new ApiError("la fine deve essere dopo l'inizio"));
            if (!ctx.Sources.Channels().Any(c => c.Id == body.ChannelId)) return Results.BadRequest(new ApiError("canale sconosciuto"));
            int before = body.BeforeMin ?? ctx.Settings.GetInt("BeforeMin");
            int after = body.AfterMin ?? ctx.Settings.GetInt("AfterMin");
            string format = body.Format ?? ctx.Settings.Get("Format");
            if (before < 0 || after < 0) return Results.BadRequest(new ApiError("margini negativi"));
            if (format is not ("mp4" or "mp3")) return Results.BadRequest(new ApiError("formato: mp4 o mp3"));
            var now = ctx.Clock.GetUtcNow();
            if (body.Stop.AddMinutes(after) <= now) return Results.BadRequest(new ApiError("il programma è già finito"));
            var (space, warnings) = Warnings(ctx, body.ChannelId, format, body.Title.Trim(), body.Start.AddMinutes(-before), body.Stop.AddMinutes(after));
            long? workId = null;
            if (body.ProgrammeId is long pid)
            {
                if (ctx.Guide.Programme(pid) is not { } prog) return Results.BadRequest(new ApiError("programma sconosciuto"));
                workId = prog.WorkId;
            }
            long? owner = body.ProfileId is long op && ctx.Profiles.List().Any(p => p.Id == op) ? op : null;
            long id = ctx.Recordings.Schedule(body.ChannelId, body.Title.Trim(), body.Start, body.Stop, before, after, format, now, workId, owner, body.ProgrammeId);
            return Results.Created($"/api/v1/recordings/{id}", new ScheduledRecording(id, warnings, space));
        })
            .WithSummary("Programma una registrazione (margini e formato predefiniti se mancano); risponde con gli avvisi")
            .Produces<ScheduledRecording>(StatusCodes.Status201Created).Produces<ApiError>(StatusCodes.Status400BadRequest);

        // aggiunta del 23/11/2026: la matita di Registrazioni (stessi campi di «Nuova registrazione», margini compresi)
        rec.MapPut("/{id:long}", IResult (long id, NewRecording body, ServerContext ctx) =>
        {
            if (ctx.Recordings.Get(id) is not { } old) return Results.NotFound();
            if (old.State != "scheduled") return Results.Conflict(new ApiError("si modificano solo le registrazioni non ancora partite"));
            if (string.IsNullOrWhiteSpace(body.Title)) return Results.BadRequest(new ApiError("titolo mancante"));
            if (body.Stop <= body.Start) return Results.BadRequest(new ApiError("la fine deve essere dopo l'inizio"));
            if (!ctx.Sources.Channels().Any(c => c.Id == body.ChannelId)) return Results.BadRequest(new ApiError("canale sconosciuto"));
            int before = body.BeforeMin ?? old.BeforeMin;
            int after = body.AfterMin ?? old.AfterMin;
            string format = body.Format ?? old.Format;
            if (before < 0 || after < 0) return Results.BadRequest(new ApiError("margini negativi"));
            if (format is not ("mp4" or "mp3")) return Results.BadRequest(new ApiError("formato: mp4 o mp3"));
            if (body.Stop.AddMinutes(after) <= ctx.Clock.GetUtcNow()) return Results.BadRequest(new ApiError("l'orario di fine è già passato"));
            var (space, warnings) = Warnings(ctx, body.ChannelId, format, body.Title.Trim(), body.Start.AddMinutes(-before), body.Stop.AddMinutes(after), id);
            return ctx.Recordings.Update(id, body.ChannelId, body.Title.Trim(), body.Start, body.Stop, before, after, format)
                ? Results.Ok(new ScheduledRecording(id, warnings, space))
                : Results.Conflict(new ApiError("la registrazione è appena partita: non si modifica più"));
        })
            .WithSummary("Modifica una registrazione non ancora partita (canale, titolo, orari, margini, formato); risponde con gli avvisi")
            .Produces<ScheduledRecording>().Produces(StatusCodes.Status404NotFound)
            .Produces<ApiError>(StatusCodes.Status400BadRequest).Produces<ApiError>(StatusCodes.Status409Conflict);

        // aggiunta del 24/11/2026: allungare o accorciare una registrazione già partita (una partita in ritardo, un
        // programma che sfora). Si indica la fine effettiva: il margine dopo resta se ci sta, altrimenti va a zero
        rec.MapPut("/{id:long}/end", IResult (long id, RecordingEnd body, ServerContext ctx) =>
        {
            if (ctx.Recordings.Get(id) is not { } r) return Results.NotFound();
            if (r.State is not ("scheduled" or "recording")) return Results.Conflict(new ApiError("la registrazione non è in corso né in programma"));
            var now = ctx.Clock.GetUtcNow();
            if (body.RecordTo <= now.AddMinutes(1)) return Results.BadRequest(new ApiError("la nuova fine deve essere tra almeno un minuto: per fermarla subito c'è «Ferma»"));
            if (body.RecordTo <= r.RecordFrom) return Results.BadRequest(new ApiError("la fine deve essere dopo l'inizio"));
            int after = r.AfterMin;
            var stop = body.RecordTo.AddMinutes(-after);
            if (stop <= r.Start) { after = 0; stop = body.RecordTo; }
            if (stop <= r.Start) return Results.BadRequest(new ApiError("la fine deve essere dopo l'inizio del programma"));
            var from = r.CreatedAt > r.RecordFrom ? r.CreatedAt : r.RecordFrom;
            var (space, warnings) = Warnings(ctx, r.ChannelId, r.Format, r.Title, from, body.RecordTo, id);
            return ctx.Scheduler.ChangeEnd(id, stop, after)
                ? Results.Ok(new ScheduledRecording(id, warnings, space))
                : Results.Conflict(new ApiError("la registrazione è appena finita"));
        })
            .WithSummary("Sposta la fine di una registrazione in corso o in programma (fine effettiva, margine compreso); risponde con gli avvisi")
            .Produces<ScheduledRecording>().Produces(StatusCodes.Status404NotFound)
            .Produces<ApiError>(StatusCodes.Status400BadRequest).Produces<ApiError>(StatusCodes.Status409Conflict);

        rec.MapPost("/{id:long}/stop", IResult (long id, ServerContext ctx) =>
            ctx.Recordings.Get(id) is null ? Results.NotFound()
            : ctx.Scheduler.Stop(id) ? Results.Accepted() : Results.Conflict(new ApiError("la registrazione non è in corso né in programma")))
            .WithSummary("Ferma una registrazione in corso (si unisce quello che c'è) o annulla una in programma")
            .Produces(StatusCodes.Status202Accepted).Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status409Conflict);

        rec.MapDelete("/{id:long}", IResult (long id, ServerContext ctx) =>
            ctx.Recordings.Get(id) is null ? Results.NotFound()
            : ctx.Recordings.Cancel(id) ? Results.NoContent() : Results.Conflict(new ApiError("si annullano solo le registrazioni non ancora partite: per quelle in corso c'è stop")))
            .WithSummary("Annulla una registrazione non ancora partita")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status409Conflict);

        // cancellare una registrazione finita (26/11/2026, richiesta di Antonio): il file (anche se la libreria l'ha spostato),
        // la copia per il browser, il .nfo, gli spezzoni rimasti e le cartelle rimaste vuote; la riga esce dall'elenco
        rec.MapDelete("/{id:long}/file", IResult (long id, ServerContext ctx) =>
        {
            var r = ctx.Recordings.Get(id);
            if (r is null) return Results.NotFound();
            if (RecordingStore.Pending.Contains(r.State))
                return Results.Conflict(new ApiError("la registrazione è in programma o in corso: prima si annulla o si ferma"));
            var media = new List<string>();
            foreach (long item in ctx.Library.ItemIdsOfRecording(id, r.File))
                if (ctx.Library.Remove(item) is { } x) { media.Add(x.Path); DeleteFile(x.Copy); }
            if (r.File.Length > 0) media.Add(r.File);
            foreach (string f in media.Distinct())
            {
                DeleteFile(f);
                DeleteFile(Path.ChangeExtension(f, ".nfo"));
                DeleteEmptyFolders(Path.GetDirectoryName(f), ctx.RecordingsDir);
            }
            foreach (var p in ctx.Recordings.Parts(id)) DeleteFile(p.File);
            ctx.Recordings.MarkDeleted(id, ctx.Clock.GetUtcNow());
            return Results.NoContent();
        })
            .WithSummary("Cancella una registrazione finita: il file dal disco (con .nfo, copia per il browser e spezzoni) e la riga dall'elenco")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status409Conflict);

        // ---------------------------------------------------------------- profili (aggiunta della wave 5)
        var prof = api.MapGroup("/profiles").WithTags("Profili");

        prof.MapGet("", (ServerContext ctx) => ctx.Profiles.List())
            .WithSummary("Profili della famiglia (gli adulti prima)");

        prof.MapPost("", IResult (NewProfile body, ServerContext ctx) =>
        {
            var (res, id) = ctx.Profiles.Create(body.Name, body.IsChild, body.Avatar, body.Pin, ctx.Clock.GetUtcNow(), body.Icon);
            return res == ProfileResult.Ok ? Results.Created($"/api/v1/profiles/{id}", ctx.Profiles.Get(id)) : ProfileError(res);
        })
            .WithSummary("Crea un profilo con la sua lista «La mia lista»; PIN facoltativo (4-8 cifre) solo per gli adulti")
            .Produces<ProfileRow>(StatusCodes.Status201Created).Produces<ApiError>(StatusCodes.Status400BadRequest).Produces<ApiError>(StatusCodes.Status409Conflict);

        prof.MapPatch("/{id:long}", IResult (long id, ProfilePatch body, ServerContext ctx) =>
        {
            var res = ctx.Profiles.Update(id, body.Name, body.IsChild, body.Avatar, body.Pin, body.ClearPin == true, body.Icon);
            return res == ProfileResult.Ok ? Results.Ok(ctx.Profiles.Get(id)) : ProfileError(res);
        })
            .WithSummary("Modifica nome, colore, icona, tipo o PIN di un profilo")
            .Produces<ProfileRow>().Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status400BadRequest).Produces<ApiError>(StatusCodes.Status409Conflict);

        prof.MapDelete("/{id:long}", IResult (long id, ServerContext ctx) =>
        {
            var res = ctx.Profiles.Delete(id);
            if (res == ProfileResult.Ok)
            {
                TelegramAccounts.Clear(ctx.Settings, id);          // il suo bot smette di essere letto (10/12/2026)
                QuietHours.Set(ctx.Settings, id, "", "");
            }
            return res == ProfileResult.Ok ? Results.NoContent() : ProfileError(res);
        })
            .WithSummary("Elimina un profilo con le sue liste, preferenze e avvisi (non l'ultimo adulto)")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status409Conflict);

        prof.MapPost("/{id:long}/unlock", IResult (long id, PinCheck body, ServerContext ctx) =>
            ctx.Profiles.Unlock(id, body.Pin) switch
            {
                null => Results.NotFound(),
                true => Results.NoContent(),
                false => Results.Json(new ApiError("PIN sbagliato"), statusCode: StatusCodes.Status403Forbidden),
            })
            .WithSummary("Controlla il PIN di un profilo prima di entrarci")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status403Forbidden);

        // avvertenze per profilo (27/12/2026, Antonio): ognuno le accetta la prima volta che entra
        prof.MapPost("/{id:long}/terms", IResult (long id, TermsAcceptance body, ServerContext ctx) =>
            body.Version <= 0 ? Results.BadRequest(new ApiError("versione delle avvertenze non valida"))
            : ctx.Profiles.AcceptTerms(id, body.Version) ? Results.Ok(ctx.Profiles.Get(id)) : Results.NotFound())
            .WithSummary("Il profilo accetta le avvertenze")
            .Produces<ProfileRow>().Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status400BadRequest);

        // "La mia serata in TV" del profilo (aggiunta della wave 5)
        prof.MapGet("/{id:long}/tonight", IResult (long id, ServerContext ctx) =>
            ctx.Tonight.Items(id, ctx.Clock.GetUtcNow(), ctx.Clock.LocalTimeZone, ctx.Subscriptions.OfProfile(id)?.Services) is { } items ? Results.Ok(items) : Results.NotFound())
            .WithSummary("La mia lista: i titoli del profilo con il prossimo passaggio in guida")
            .Produces<List<TonightItem>>().Produces(StatusCodes.Status404NotFound);

        prof.MapPost("/{id:long}/tonight", IResult (long id, WorkRef body, ServerContext ctx) =>
            ctx.Tonight.Add(id, body.WorkId, ctx.Clock.GetUtcNow()) switch
            {
                TonightResult.Ok => Results.NoContent(),
                TonightResult.NoWork => Results.BadRequest(new ApiError("opera sconosciuta")),
                _ => Results.NotFound(),
            })
            .WithSummary("Aggiunge un'opera alla mia serata (se c'è già non cambia nulla)")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status400BadRequest);

        prof.MapDelete("/{id:long}/tonight/{workId:long}", IResult (long id, long workId, ServerContext ctx) =>
            ctx.Tonight.Remove(id, workId) == TonightResult.Ok ? Results.NoContent() : Results.NotFound())
            .WithSummary("Toglie un'opera dalla mia serata")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        // aggiunta del 23/11/2026: il pulsante «Visto» ovunque compaia un'opera e «Nascondi visti» della pagina principale
        prof.MapGet("/{id:long}/watched", (long id, ServerContext ctx) => ctx.Preferences.WatchedWorkIds(id).Order().ToList())
            .WithSummary("Le opere viste dal profilo (codici), per segnarle e nasconderle negli elenchi")
            .Produces<List<long>>();

        prof.MapPost("/{id:long}/watched", IResult (long id, WorkRef body, ServerContext ctx) =>
            ctx.Tonight.Watched(id, body.WorkId, ctx.Clock.GetUtcNow()) switch
            {
                TonightResult.Ok => Results.NoContent(),
                TonightResult.NoWork => Results.BadRequest(new ApiError("opera sconosciuta")),
                _ => Results.NotFound(),
            })
            .WithSummary("Segna un'opera come vista dal profilo e la toglie dalla mia serata")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status400BadRequest);

        // aggiunta del 18/11/2026: "Visto" si annulla dalla Scheda
        prof.MapDelete("/{id:long}/watched/{workId:long}", IResult (long id, long workId, ServerContext ctx) =>
            ctx.Tonight.Watched(id, workId, ctx.Clock.GetUtcNow(), watched: false) == TonightResult.Ok ? Results.NoContent() : Results.NotFound())
            .WithSummary("Segna un'opera (e i suoi file ed episodi) come non vista dal profilo")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        prof.MapPut("/{id:long}/works/{workId:long}/stars", IResult (long id, long workId, StarsBody body, ServerContext ctx) =>
        {
            if (!ctx.Works.SetStars(id, workId, body.Stars, ctx.Clock.GetUtcNow()))
                return body.Stars is < 1 or > 5 ? Results.BadRequest(new ApiError("voto da 1 a 5 stelle")) : Results.NotFound();
            TasteApi.Invalidate(id);      // le stelle pesano nei gusti: «Scelti per te» si ricalcola
            return Results.NoContent();
        })
            .WithSummary("Voto personale del profilo, da 1 a 5 stelle (null lo toglie)")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status400BadRequest);

        // ---------------------------------------------------------------- opere (aggiunta della wave 5)
        api.MapGet("/works/{id:long}", async Task<IResult> (long id, long? profileId, ServerContext ctx, CancellationToken ct) =>
        {
            var now = ctx.Clock.GetUtcNow();
            // dettagli da TMDB (trama, immagini, trailer, piattaforme) se mancano o hanno più di un giorno
            string key = ctx.Settings.Get("TmdbKey");
            if (key.Length > 0 && ctx.Works.DetailsToRefresh(id, now) is { } t)
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(8));
                var tmdb = new DoveLoFanno.Ratings.TmdbClient(ctx.Http, key);
                try { ctx.Works.SaveDetails(id, t.Kind == "tv" ? await tmdb.TvDetailsAsync((int)t.TmdbId, cts.Token) : await tmdb.MovieDetailsAsync((int)t.TmdbId, cts.Token), now); }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or DoveLoFanno.Ratings.TmdbKeyException or System.Text.Json.JsonException) { }
            }
            return ctx.Works.Detail(id, profileId, now) is { } w ? Results.Ok(w) : Results.NotFound();
        })
            .WithTags("Opere").WithSummary("Scheda di un'opera: dati, dettagli TMDB, passaggi in TV, file in casa, dove lo vedo, stato del profilo")
            .Produces<WorkDetail>().Produces(StatusCodes.Status404NotFound);

        // ---------------------------------------------------------------- libreria, player e liste (aggiunta della wave 6)
        LibraryApi.Map(api);

        // ---------------------------------------------------------------- preferenze, proposte, avvisi, notifiche (aggiunta del 18/11/2026)
        PreferencesApi.Map(api);
        TelegramApi.Map(api);

        // ---------------------------------------------------------------- spazio su disco (aggiunta del 10/12/2026)
        SpaceApi.Map(api);

        // ---------------------------------------------------------------- profilo dei gusti (aggiunta dell'08/12/2026)
        TasteApi.Map(api);

        // ---------------------------------------------------------------- ricerca dalla lente (aggiunta del 18/11/2026)
        SearchApi.Map(api);

        // ---------------------------------------------------------------- «Registra la serie» (aggiunta del 20/11/2026)
        SeriesApi.Map(api);

        // ---------------------------------------------------------------- «Converti...» (aggiunta del 20/11/2026)
        ConversionApi.Map(api);

        // ---------------------------------------------------------------- Plex e Jellyfin avvisati a fine registrazione (aggiunta del 10/12/2026)
        MediaServerApi.Map(api);

        // ---------------------------------------------------------------- guida TV (aggiunta della wave 5)
        var gd = api.MapGroup("/guide").WithTags("Guida");

        gd.MapGet("", (DateTimeOffset from, DateTimeOffset to, long? channelId, string? text, string? group, string? sub, double? minRating, bool? onlyRecordable, int? max, ServerContext ctx) =>
        {
            if (to <= from) return Results.BadRequest(new ApiError("to deve essere dopo from"));
            if (to - from > TimeSpan.FromDays(31)) return Results.BadRequest(new ApiError("al massimo 31 giorni per richiesta"));
            return Results.Ok(ctx.Guide.Query(new GuideQuery(from, to)
            {
                ChannelId = channelId, Text = text, Group = group, Sub = sub, MinRating = minRating ?? 0,
                // fino a 20000 (23/11/2026): con 150 canali un giorno intero supera i 5000 programmi e la sera spariva
                OnlyRecordable = onlyRecordable == true, Max = Math.Clamp(max ?? 2000, 1, 20000),
            }));
        })
            .WithSummary("Programmi che si sovrappongono a [from, to): filtri per canale, testo (anche regia e attori), gruppo, sottogenere, voto minimo, solo canali registrabili")
            .Produces<List<GuideProgramme>>().Produces<ApiError>(StatusCodes.Status400BadRequest);

        gd.MapGet("/programmes/{id:long}", IResult (long id, ServerContext ctx) =>
            ctx.Guide.Programme(id) is { } p ? Results.Ok(p) : Results.NotFound())
            .WithSummary("Un programma della guida").Produces<GuideProgramme>().Produces(StatusCodes.Status404NotFound);

        gd.MapGet("/status", (ServerContext ctx) => ctx.Guide.Status())
            .WithSummary("Fonti della guida, canali collegati, programmi e fino a quando arriva");

        gd.MapPost("/refresh", (GuideHost guide) => { guide.RefreshNow(); return Results.Accepted(); })
            .WithSummary("Riscarica subito tutte le guide, in background").Produces(StatusCodes.Status202Accepted);

        gd.MapPost("/sources", IResult (NewGuideSource body, ServerContext ctx, GuideHost guide) =>
        {
            if (string.IsNullOrWhiteSpace(body.Url)) return Results.BadRequest(new ApiError("indirizzo mancante"));
            long id = ctx.Guide.AddSource(body.Url.Trim());
            guide.Kick();
            return Results.Created($"/api/v1/guide/sources/{id}", ctx.Guide.Sources().First(s => s.Id == id));
        })
            .WithSummary("Aggiunge una guida XMLTV (indirizzo o file sul server); si carica in background")
            .Produces<GuideSourceRow>(StatusCodes.Status201Created).Produces<ApiError>(StatusCodes.Status400BadRequest);

        gd.MapDelete("/sources/{id:long}", IResult (long id, ServerContext ctx) =>
        {
            if (!ctx.Guide.Sources().Any(s => s.Id == id)) return Results.NotFound();
            ctx.Guide.DeleteSource(id);
            return Results.NoContent();
        })
            .WithSummary("Toglie una guida con i suoi programmi (una guida indicata da una playlist torna al prossimo controllo)")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound);

        // ---------------------------------------------------------------- voti dei film (aggiunta della wave 5)
        var set = api.MapGroup("/settings").WithTags("Impostazioni");

        set.MapGet("/ratings", (ServerContext ctx, RatingsHost ratings) => RatingInfoOf(ctx, ratings))
            .WithSummary("Chiave TMDB (solo se c'è e le ultime 4 cifre, mai la chiave), voti IMDb, stato della ricerca");

        set.MapPut("/ratings", async Task<IResult> (RatingSettingsPatch body, ServerContext ctx, RatingsHost ratings, CancellationToken ct) =>
        {
            if (body.ClearTmdbKey == true) ctx.Settings.Set("TmdbKey", "");
            else if (!string.IsNullOrWhiteSpace(body.TmdbKey))
            {
                string key = body.TmdbKey.Trim();
                string why = await new DoveLoFanno.Ratings.TmdbClient(ctx.Http, key).TestKeyAsync(ct);
                if (why.Length > 0) return Results.BadRequest(new ApiError(why));
                ctx.Settings.Set("TmdbKey", key);
            }
            if (body.ImdbEnabled is bool imdb) ctx.Settings.Set("ImdbRatings", imdb ? "1" : "0");
            ratings.Reset();
            return Results.Ok(RatingInfoOf(ctx, ratings));
        })
            .WithSummary("Salva la chiave TMDB dopo averla provata con TMDB, o la toglie; attiva o spegne i voti IMDb (licenza solo personale)")
            .Produces<RatingSettings>().Produces<ApiError>(StatusCodes.Status400BadRequest);

        // ---------------------------------------------------------------- aggiornamenti (19/11/2026)
        set.MapGet("/updates", (UpdateHost updates) => updates.Status())
            .WithSummary("Versione installata, ultima versione pubblicata sul sito, ultimo controllo");

        set.MapPut("/updates", (UpdateSettingsPatch body, UpdateHost updates) =>
        {
            if (body.Enabled is bool on) updates.SetEnabled(on);
            return updates.Status();
        })
            .WithSummary("Accende o spegne il controllo automatico (una volta al giorno) degli aggiornamenti");

        set.MapPost("/updates/check", async (UpdateHost updates, CancellationToken ct) => await updates.CheckAsync(ct))
            .WithSummary("Controlla subito se c'è una versione nuova (non scarica né installa niente)");

        // ---------------------------------------------------------------- backup
        var bak = api.MapGroup("/backups").WithTags("Sistema");
        bak.MapGet("", (ServerContext ctx) => ctx.Backups.List()).WithSummary("Copie del database (ogni notte alle 3, si tengono le ultime 7)");
        bak.MapPost("", (ServerContext ctx) => Results.Created("/api/v1/backups", ctx.Backups.Create(ctx.Clock.GetLocalNow())))
            .WithSummary("Fa subito una copia del database").Produces<BackupInfo>(StatusCodes.Status201Created);
    }

    /// <summary>
    /// Avvisi prima di programmare (da Get-ScheduleWarnings): troppe registrazioni sovrapposte, poco spazio. Dal 10/12/2026
    /// lo spazio conta anche le registrazioni già in programma, con i GB all'ora imparati dal canale, e dice quando finisce
    /// (SpaceApi.Warnings); Space è il livello per il pulsante «Libera spazio».
    /// </summary>
    public static (string Space, List<string> Warnings) Warnings(ServerContext ctx, long channelId, string format, string title, DateTimeOffset from, DateTimeOffset to, long? exceptId = null)
    {
        var w = new List<string>();
        int max = ctx.Settings.GetInt("MaxParallel");
        int overlap = ctx.Recordings.Overlapping(from, to, exceptId) + 1;
        if (max > 0 && overlap > max) w.Add($"{overlap} registrazioni contemporanee, il limite è {max}");
        string space = "ok";
        try
        {
            var (level, sw) = SpaceApi.Warnings(ctx, channelId, format, from, to, title, exceptId);
            space = level;
            w.AddRange(sw);
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { }
        return (space, w);
    }

    static RatingSettings RatingInfoOf(ServerContext ctx, RatingsHost ratings)
    {
        string key = ctx.Settings.Get("TmdbKey");
        var (searched, found) = ratings.Counts;
        return new RatingSettings(key.Length > 0, key.Length >= 4 ? key[^4..] : "", ctx.Settings.Get("ImdbRatings") == "1",
            ratings.Status, ratings.Error, searched, found);
    }

    static IResult ProfileError(ProfileResult r) => r switch
    {
        ProfileResult.NotFound => Results.NotFound(),
        ProfileResult.NameTaken => Results.Conflict(new ApiError("c'è già un profilo con questo nome")),
        ProfileResult.LastAdult => Results.Conflict(new ApiError("deve restare almeno un profilo adulto")),
        ProfileResult.InvalidPin => Results.BadRequest(new ApiError("PIN: da 4 a 8 cifre, solo per i profili adulti")),
        ProfileResult.InvalidIcon => Results.BadRequest(new ApiError("icona non valida")),
        _ => Results.BadRequest(new ApiError($"nome mancante o più lungo di {ProfileStore.MaxName} caratteri")),
    };

    static void DeleteFile(string path)
    {
        if (path.Length == 0) return;
        try { if (File.Exists(path)) File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Cartelle rimaste vuote (Film/Titolo (anno), Serie TV/Titolo/Stagione N), risalendo fino alla cartella delle registrazioni esclusa.</summary>
    static void DeleteEmptyFolders(string? dir, string root)
    {
        if (dir is null || root.Length == 0) return;
        string top = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
        for (var d = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar);
             d.StartsWith(top + Path.DirectorySeparatorChar, StringComparison.Ordinal);
             d = Path.GetDirectoryName(d) ?? top)
        {
            try
            {
                if (!Directory.Exists(d) || Directory.EnumerateFileSystemEntries(d).Any()) return;
                Directory.Delete(d);
            }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
        }
    }

    static string DefaultName(string url)
    {
        string n = url.TrimEnd('/');
        int i = n.LastIndexOfAny(['/', '\\']);
        n = i >= 0 ? n[(i + 1)..] : n;
        return Path.GetFileNameWithoutExtension(n) is { Length: > 0 } s ? s : "Playlist";
    }
}
