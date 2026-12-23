using DoveLoFanno.Data;

namespace DoveLoFanno.Server;

/// <summary>
/// Il bot Telegram di un profilo (10/12/2026). Linked = collegato; Pending = token messo, si aspetta il /start: Link apre
/// il bot con il codice (t.me/bot?start=codice), Command è lo stesso comando da scrivere a mano, CodeUntil la scadenza.
/// Queued = messaggi in coda (silenzio o Telegram irraggiungibile); Problem = ultimo problema nel leggere i messaggi del
/// bot; HomeLinks = indirizzo di casa dei link «Apri la scheda» (vuoto finché nessun dispositivo di casa l'ha usato).
/// </summary>
public sealed record ProfileTelegram(bool Linked, bool Pending, string Bot, string Link, string Command, DateTimeOffset? CodeUntil,
    int Queued, string QuietFrom, string QuietTo, string Problem, string HomeLinks, string Photo);
public sealed record TelegramLinkBody(string Token);
/// <summary>Foto del bot: Photo = quale delle sei; Jpeg = l'immagine in base64, disegnata dall'app.</summary>
public sealed record BotPhotoBody(string Photo, string Jpeg);
public sealed record QuietBody(string QuietFrom, string QuietTo);
/// <summary>Un servizio collegato a un profilo (per ora solo Telegram): State = ok, pending (collegamento da finire) o problem.</summary>
public sealed record ProfileService(string Kind, string Label, string State, string Detail);
public sealed record ProfileServices(long ProfileId, IReadOnlyList<ProfileService> Services);

/// <summary>
/// Telegram per profilo (10/12/2026, scelta di Antonio: un bot per profilo, niente bot di famiglia): collegamento con il
/// token e il link /start, scollegamento, logo del bot, orari di silenzio; e i servizi collegati di ogni profilo per la
/// scelta del profilo e la barra in alto.
/// </summary>
public static class TelegramApi
{
    public static void Map(RouteGroupBuilder api)
    {
        var prof = api.MapGroup("/profiles").WithTags("Telegram");

        prof.MapGet("/services", (ServerContext ctx) => ctx.Profiles.List().Select(p => new ProfileServices(p.Id, Services(ctx, p.Id))).ToList())
            .WithSummary("I servizi collegati a ogni profilo (per ora il bot Telegram), per la scelta del profilo e la barra in alto");

        prof.MapGet("/{id:long}/telegram", IResult (long id, ServerContext ctx, ILogger<NotifyHost> log) =>
        {
            if (ctx.Profiles.Get(id) is null) return Results.NotFound();
            // bot collegati prima del 09/12/2026: logo e descrizioni alla prima apertura
            var a = TelegramAccounts.Get(ctx.Settings, id);
            if (a.Linked && !TelegramAccounts.Dressed(ctx.Settings, id)) Telegram.DressInBackground(ctx, id, a.Token, log);
            return Results.Ok(Info(ctx, id));
        })
            .WithSummary("Il bot Telegram del profilo (mai il token), il link per finire il collegamento e gli orari di silenzio")
            .Produces<ProfileTelegram>().Produces(StatusCodes.Status404NotFound);

        prof.MapPut("/{id:long}/telegram", async Task<IResult> (long id, TelegramLinkBody b, ServerContext ctx, CancellationToken ct) =>
        {
            if (ctx.Profiles.Get(id) is null) return Results.NotFound();
            string token = (b.Token ?? "").Trim();
            if (token.Length == 0) return Results.BadRequest(new ApiError("serve il token del bot"));
            if (TelegramAccounts.OwnerOf(ctx.Settings, ctx.Profiles.List(), token) is long other && other != id)
                return Results.Conflict(new ApiError($"questo bot è già collegato al profilo «{ctx.Profiles.Get(other)?.Name}»: ogni profilo ha il suo bot"));
            string bot;
            try { bot = await Telegram.BotNameAsync(ctx.Http, token, ct); }
            catch (HttpRequestException ex) when (ex.Message.Contains("401", StringComparison.Ordinal) || ex.Message.Contains("404", StringComparison.Ordinal))
            {
                return Results.BadRequest(new ApiError("Telegram non riconosce questo token: copialo di nuovo da @BotFather"));
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                return Results.Json(new ApiError("Telegram non risponde: riprova tra poco (" + ex.Message + ")"), statusCode: StatusCodes.Status502BadGateway);
            }
            if (bot.Length == 0) return Results.BadRequest(new ApiError("Telegram non ha dato il nome del bot: controlla il token"));
            TelegramAccounts.Start(ctx.Settings, id, token, bot, ctx.Clock.GetUtcNow());
            return Results.Ok(Info(ctx, id));
        })
            .WithSummary("Collega un bot Telegram al profilo: controlla il token e prepara il link /start che finisce il collegamento")
            .Produces<ProfileTelegram>().Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status400BadRequest)
            .Produces<ApiError>(StatusCodes.Status409Conflict).Produces<ApiError>(StatusCodes.Status502BadGateway);

        prof.MapDelete("/{id:long}/telegram", IResult (long id, ServerContext ctx) =>
        {
            if (ctx.Profiles.Get(id) is null) return Results.NotFound();
            TelegramAccounts.Clear(ctx.Settings, id);
            return Results.Ok(Info(ctx, id));
        })
            .WithSummary("Scollega il bot Telegram del profilo e svuota la sua coda")
            .Produces<ProfileTelegram>().Produces(StatusCodes.Status404NotFound);

        // pulsante «Metti il logo sul bot» (09/12/2026, Antonio): sostituisce anche una foto già messa in BotFather
        prof.MapPost("/{id:long}/telegram/bot-photo", (long id, ServerContext ctx, ILogger<NotifyHost> log, CancellationToken ct) =>
            SetPhotoAsync(ctx, id, "logo", null, log, ct))
            .WithSummary("Mette il logo di DoveLoFanno come foto del bot Telegram del profilo, anche al posto di una foto già presente")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound)
            .Produces<ApiError>(StatusCodes.Status409Conflict).Produces<ApiError>(StatusCodes.Status502BadGateway);

        // una delle sei foto (23/12/2026, Antonio): la disegna l'app, che conosce l'icona e il colore del profilo
        prof.MapPut("/{id:long}/telegram/bot-photo", async Task<IResult> (long id, BotPhotoBody b, ServerContext ctx, ILogger<NotifyHost> log, CancellationToken ct) =>
        {
            if (!BotPhotos.Contains(b.Photo)) return Results.BadRequest(new ApiError("foto: " + string.Join(", ", BotPhotos)));
            if (Jpeg(b.Jpeg) is not { } jpeg) return Results.BadRequest(new ApiError("serve un'immagine JPG fino a 500 KB"));
            return await SetPhotoAsync(ctx, id, b.Photo, jpeg, log, ct);
        })
            .WithSummary("Sceglie la foto del bot Telegram del profilo (logo, profilo, televisore, ciak, popcorn, campanella) con la sua immagine JPG")
            .Produces(StatusCodes.Status204NoContent).Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status400BadRequest)
            .Produces<ApiError>(StatusCodes.Status409Conflict).Produces<ApiError>(StatusCodes.Status502BadGateway);

        prof.MapPut("/{id:long}/quiet", IResult (long id, QuietBody b, ServerContext ctx) =>
        {
            if (ctx.Profiles.Get(id) is null) return Results.NotFound();
            string from = (b.QuietFrom ?? "").Trim(), to = (b.QuietTo ?? "").Trim();
            foreach (string t in new[] { from, to })
                if (t.Length > 0 && !TimeOnly.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out _))
                    return Results.BadRequest(new ApiError("orari di silenzio nel formato 23:00"));
            if ((from.Length == 0) != (to.Length == 0)) return Results.BadRequest(new ApiError("servono tutti e due gli orari, oppure nessuno"));
            QuietHours.Set(ctx.Settings, id, from, to);
            return Results.Ok(Info(ctx, id));
        })
            .WithSummary("Orari di silenzio del profilo: i suoi messaggi Telegram restano in coda e partono insieme alla fine")
            .Produces<ProfileTelegram>().Produces(StatusCodes.Status404NotFound).Produces<ApiError>(StatusCodes.Status400BadRequest);
    }

    static ProfileTelegram Info(ServerContext ctx, long id)
    {
        var a = TelegramAccounts.Get(ctx.Settings, id);
        var now = ctx.Clock.GetUtcNow();
        bool codeOk = a.Pending && a.Code.Length > 0 && a.CodeUntil > now;
        var (from, to) = QuietHours.Get(ctx.Settings, id);
        return new(a.Linked, a.Pending, a.Bot, codeOk && a.Bot.Length > 0 ? $"https://t.me/{a.Bot}?start={a.Code}" : "",
            codeOk ? "/start " + a.Code : "", codeOk ? a.CodeUntil : null, TelegramQueue.Count(ctx.Settings, id), from, to,
            a.Pending && !codeOk ? "Il codice di collegamento è scaduto: rimetti il token per averne uno nuovo." : a.Problem,
            HomeAddress.Get(ctx.Settings), TelegramAccounts.Photo(ctx.Settings, id));
    }

    static async Task<IResult> SetPhotoAsync(ServerContext ctx, long id, string photo, byte[]? jpeg, ILogger log, CancellationToken ct)
    {
        if (ctx.Profiles.Get(id) is null) return Results.NotFound();
        string token = TelegramAccounts.Get(ctx.Settings, id).Token;
        if (token.Length == 0) return Results.Conflict(new ApiError("Telegram non è collegato"));
        try
        {
            await Telegram.SetLogoAsync(ctx.Http, token, ct, jpeg);
            TelegramAccounts.SetPhoto(ctx.Settings, id, photo);
            return Results.NoContent();
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            log.LogWarning("Bot Telegram: foto non messa: {Error}", ex.Message);
            string why = ex is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized }
                ? "Telegram non riconosce il token del bot: ricollegalo con il token giusto"
                : ex is TaskCanceledException ? "Telegram non risponde: riprova tra poco"
                : "Telegram non ha accettato la foto (" + ex.Message + ")";
            return Results.Json(new ApiError(why), statusCode: StatusCodes.Status502BadGateway);
        }
    }

    static readonly string[] BotPhotos = ["logo", "profilo", "televisore", "ciak", "popcorn", "campanella"];

    /// <summary>L'immagine in base64, solo se è davvero un JPG e non è enorme.</summary>
    static byte[]? Jpeg(string? base64)
    {
        if (string.IsNullOrEmpty(base64) || base64.Length > 700_000) return null;
        var buf = new byte[base64.Length];
        if (!Convert.TryFromBase64String(base64, buf, out int n) || n is < 100 or > 500_000) return null;
        return buf[0] == 0xFF && buf[1] == 0xD8 && buf[n - 2] == 0xFF && buf[n - 1] == 0xD9 ? buf[..n] : null;
    }

    static List<ProfileService> Services(ServerContext ctx, long id)
    {
        var a = TelegramAccounts.Get(ctx.Settings, id);
        if (a.Token.Length == 0) return [];
        string label = a.Bot.Length > 0 ? "@" + a.Bot : "Telegram";
        if (a.Pending) return [new("telegram", label, "pending", "Collegamento da finire dal telefono (Impostazioni › Telegram)")];
        if (a.Problem.Length > 0) return [new("telegram", label, "problem", a.Problem)];
        return [new("telegram", label, "ok", "Avvisi e pulsante «Registra» su Telegram")];
    }
}
