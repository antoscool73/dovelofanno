using DoveLoFanno.Data;
using DoveLoFanno.Media;
using DoveLoFanno.Recording;

namespace DoveLoFanno.Server;

/// <summary>Converti una registrazione (RecordingId) o un file della libreria (LibraryItemId) in mp4 o mp3.</summary>
public sealed record NewConversion(long? RecordingId, long? LibraryItemId, string Format, long? ProfileId);

/// <summary>Taglia un file della libreria: i pezzi da togliere, in secondi; Replace = sostituisce l'originale.</summary>
public sealed record NewCut(IReadOnlyList<TimeSpanS> Cuts, bool Replace, long? ProfileId);

/// <summary>
/// «Converti...» (20/11/2026): si convertono solo file che DoveLoFanno conosce (registrazioni e file della libreria), non
/// percorsi qualsiasi. ConversionHost le fa una alla volta e avvisa alla fine con una notifica.
/// </summary>
public static class ConversionApi
{
    public static void Map(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/conversions").WithTags("Registrazioni");

        g.MapGet("", (ServerContext ctx) => ctx.Conversions.List())
            .WithSummary("Le ultime conversioni, le più recenti prima");

        g.MapPost("", IResult (NewConversion b, ServerContext ctx, ConversionHost host) =>
        {
            if (b.Format is not ("mp4" or "mp3")) return Results.BadRequest(new ApiError("formato: mp4 o mp3"));
            string? source = null, title = null;
            if (b.RecordingId is long rid)
            {
                var r = ctx.Recordings.Get(rid);
                if (r == null) return Results.NotFound();
                source = r.File;
                title = r.Title;
            }
            else if (b.LibraryItemId is long iid)
            {
                source = ctx.Library.ItemPath(iid);
                if (source == null) return Results.NotFound();
                title = Path.GetFileNameWithoutExtension(source);
            }
            if (source == null) return Results.BadRequest(new ApiError("serve la registrazione o il file della libreria"));
            if (source.Length == 0 || !File.Exists(source)) return Results.BadRequest(new ApiError("il file non c'è (registrazione non riuscita o file spostato)"));
            // 23/11/2026 (Antonio): convertire nello stesso formato non serve, e un MP3 è solo audio: non diventa un video
            string ext = Path.GetExtension(source).TrimStart('.').ToLowerInvariant();
            if (ext == b.Format) return Results.BadRequest(new ApiError($"è già un file {b.Format.ToUpperInvariant()}"));
            if (ext == "mp3") return Results.BadRequest(new ApiError("un MP3 è solo audio: non si converte in video"));
            long id = ctx.Conversions.Add(b.ProfileId, source, title!, b.Format, ctx.Clock.GetUtcNow());
            host.Wake();
            return Results.Created($"/api/v1/conversions/{id}", ctx.Conversions.Get(id));
        })
            .WithSummary("Mette in coda una conversione in MP4 o MP3; il file nuovo va accanto all'originale, che resta")
            .Produces<ConversionRow>(StatusCodes.Status201Created).Produces<ApiError>(StatusCodes.Status400BadRequest).Produces(StatusCodes.Status404NotFound);

        // taglio delle parti che non servono (23/12/2026): stessa coda, una cosa alla volta
        api.MapPost("/library/items/{id:long}/cut", IResult (long id, NewCut b, ServerContext ctx, ConversionHost host) =>
        {
            if (ctx.Library.ItemPath(id) is not string source || ctx.Library.Item(id, null) is not { } item) return Results.NotFound();
            if (!File.Exists(source)) return Results.BadRequest(new ApiError("il file non c'è (spostato o disco non collegato)"));
            if (Cutter.FormatOf(source) is not string format) return Results.BadRequest(new ApiError("si tagliano solo MP4, MKV e MP3: prima convertilo in MP4"));
            if (item.DurationS <= 0) return Results.BadRequest(new ApiError("la durata del file non è ancora nota: riprova tra poco"));
            // la durata salvata è arrotondata al secondo: un secondo in più, poi il taglio usa quella vera
            var cuts = Cutter.Normalize(b.Cuts ?? [], item.DurationS + 1);
            if (cuts.Count == 0) return Results.BadRequest(new ApiError("serve almeno un pezzo da togliere"));
            if (Cutter.Keep(cuts, item.DurationS).Count == 0) return Results.BadRequest(new ApiError("non resterebbe niente del file"));
            if (b.Replace && item.Subtitles.Count > 0)
                return Results.BadRequest(new ApiError("questo file ha i sottotitoli, che il taglio non porta con sé: tieni anche l'originale"));
            if (ctx.Conversions.CutPending(source)) return Results.Conflict(new ApiError("c'è già un taglio in coda per questo file"));
            // per un film il sottotitolo del player è «anno · risoluzione»: nel nome del taglio serve solo per gli episodi
            string title = item.Season != null && item.Subtitle.Length > 0 ? $"{item.Title} · {item.Subtitle}" : item.Title;
            long cid = ctx.Conversions.AddCut(b.ProfileId, id, source, title, format, cuts, b.Replace, new FileInfo(source).Length, ctx.Clock.GetUtcNow());
            host.Wake();
            return Results.Created($"/api/v1/conversions/{cid}", ctx.Conversions.Get(cid));
        })
            .WithTags("Libreria")
            .WithSummary("Taglia un file (uno o più pezzi da togliere) senza ricodificare: in coda con le conversioni; il file nuovo va accanto all'originale o, con replace, al suo posto")
            .Produces<ConversionRow>(StatusCodes.Status201Created).Produces<ApiError>(StatusCodes.Status400BadRequest).Produces(StatusCodes.Status404NotFound)
            .Produces<ApiError>(StatusCodes.Status409Conflict);

        g.MapDelete("/{id:long}", IResult (long id, ServerContext ctx) =>
            ctx.Conversions.Get(id) is null ? Results.NotFound()
            : ctx.Conversions.Cancel(id) ? Results.NoContent() : Results.Conflict(new ApiError("si annullano solo le conversioni ancora in coda")))
            .WithSummary("Annulla una conversione ancora in coda")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status409Conflict);
    }
}

/// <summary>Le conversioni in coda, una alla volta, con una notifica alla fine.</summary>
public sealed class ConversionHost(ServerContext ctx, LibraryHost library, ILogger<ConversionHost> log) : BackgroundService
{
    readonly SemaphoreSlim wake = new(0);

    public void Wake()
    {
        if (wake.CurrentCount == 0) wake.Release();
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        int again = ctx.Conversions.Requeue();
        if (again > 0) log.LogWarning("Conversioni riprese dopo il riavvio: {Count}", again);
        while (!ct.IsCancellationRequested)
        {
            ConversionRow? next;
            while ((next = ctx.Conversions.TakeNext()) != null)
            {
                string logBase = Path.Combine(ctx.LogDir, $"conv-{next.Id}");
                ConversionOutcome o;
                try
                {
                    if (next.Cuts.Count > 0) o = await CutAsync(next, logBase, ct);
                    else o = await Converter.ConvertAsync(ctx.Tools, next.Source, next.Format, Path.Combine(ctx.RecordingsDir, "Convertiti"), logBase, ct);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) { o = new ConversionOutcome(false, "", "", ex.Message); }
                var now = ctx.Clock.GetUtcNow();
                ctx.Conversions.Finish(next.Id, o.Ok, o.Output, o.Method, o.Error, logBase, now);
                if (next.Cuts.Count > 0)
                {
                    if (o.Ok) ctx.Notifications.Add(next.ProfileId, "library", $"Tagliato: «{next.Title}»",
                        next.Replace ? "Il file tagliato ha preso il posto dell'originale" : Path.GetFileName(o.Output) + ", accanto all'originale", "/impostazioni#registrazioni", now);
                    else ctx.Notifications.Add(next.ProfileId, "library", $"Taglio non riuscito: «{next.Title}»", o.Error, "/impostazioni#registrazioni", now);
                    log.LogInformation("Taglio {Id} {Title}: {Result}", next.Id, next.Title, o.Ok ? o.Output : o.Error);
                    continue;
                }
                string what = next.Format == "mp3" ? "in MP3" : "in MP4";
                if (o.Ok) ctx.Notifications.Add(next.ProfileId, "library", $"Convertito {what}: «{next.Title}»", Path.GetFileName(o.Output), "/impostazioni#registrazioni", now);
                else ctx.Notifications.Add(next.ProfileId, "library", $"Conversione non riuscita: «{next.Title}»", o.Error, "/impostazioni#registrazioni", now);
                log.LogInformation("Conversione {Id} {Title}: {Result}", next.Id, next.Title, o.Ok ? o.Method : o.Error);
            }
            try { await wake.WaitAsync(TimeSpan.FromSeconds(30), ct); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Il taglio e poi la libreria: file nuovo con la stessa opera, oppure originale sostituito.</summary>
    async Task<ConversionOutcome> CutAsync(ConversionRow job, string logBase, CancellationToken ct)
    {
        // i punti valgono solo per il file su cui sono stati scelti (anche dopo un riavvio a sostituzione già fatta)
        if (File.Exists(job.Source) && new FileInfo(job.Source).Length != job.SourceSize)
            return new(false, "", "", "il file è cambiato dopo la scelta dei punti: sceglili di nuovo");
        var o = await Cutter.CutAsync(ctx.Tools, job.Source, job.Cuts, job.Replace, Path.Combine(ctx.RecordingsDir, "Tagliati"), logBase, DiskFree.Bytes, ct);
        if (!o.Ok || job.ItemId is not long item) return o;
        if (job.Replace)
        {
            string copy = ctx.Library.ReplacedByCut(item, job.Cuts);
            try { if (copy.Length > 0 && File.Exists(copy)) File.Delete(copy); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { log.LogWarning("Copia per il browser non cancellata: {Error}", ex.Message); }
        }
        else ctx.Library.AddCutCopy(item, o.Output, ctx.Clock.GetUtcNow());
        library.RecordingFinished();
        return o;
    }
}
