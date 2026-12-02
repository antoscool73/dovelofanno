using DoveLoFanno.Data;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Data.Sqlite;

namespace DoveLoFanno.Server;

/// <summary>
/// Registro delle azioni (02/12/2026, richiesta di Antonio): ogni richiesta all'API che cambia qualcosa (POST, PUT,
/// PATCH, DELETE) e ha passato il controllo dell'accesso finisce in audit_log con orario, profilo, indirizzo, browser,
/// descrizione dell'endpoint ed esito. Il profilo lo dice l'interfaccia web con l'intestazione X-DLF-Profile (il profilo
/// attivo sul dispositivo; il server non ha utenti, quindi vale come dichiarazione, non come prova); senza intestazione
/// si usa il profilo dell'indirizzo (/profiles/{id}/...). Il contenuto delle richieste non si salva mai (password, PIN,
/// token di Telegram). Restano fuori le richieste automatiche e frequenti: posizione del player e notifiche lette.
/// Lo leggono solo i profili adulti (GET /audit).
/// </summary>
public static class AuditLog
{
    public const string ProfileHeader = "X-DLF-Profile";

    static readonly string[] Skipped = ["/progress", "/notifications/read"];

    static bool Mutating(string method) =>
        HttpMethods.IsPost(method) || HttpMethods.IsPut(method) || HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method);

    /// <summary>Il profilo che ha fatto la richiesta: intestazione X-DLF-Profile, altrimenti /profiles/{id}/ nell'indirizzo.</summary>
    public static ProfileRow? Who(HttpContext http, ServerContext ctx)
    {
        long id = 0;
        if (!long.TryParse(http.Request.Headers[ProfileHeader].ToString(), out id))
        {
            var parts = (http.Request.Path.Value ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
            int i = Array.IndexOf(parts, "profiles");
            if (i < 0 || i + 1 >= parts.Length || !long.TryParse(parts[i + 1], out id)) return null;
        }
        return id > 0 ? ctx.Profiles.Get(id) : null;
    }

    public static void UseAuditLog(this WebApplication app)
    {
        app.Use(async (http, next) =>
        {
            string path = http.Request.Path.Value ?? "";
            if (!Mutating(http.Request.Method) || !path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)
                || Skipped.Any(s => path.EndsWith(s, StringComparison.OrdinalIgnoreCase)))
            {
                await next();
                return;
            }
            int status = 500;
            try
            {
                await next();
                status = http.Response.StatusCode;
            }
            finally
            {
                Write(http, path, status);
            }
        });
    }

    static void Write(HttpContext http, string path, int status)
    {
        var ctx = http.RequestServices.GetRequiredService<ServerContext>();
        try
        {
            var who = Who(http, ctx);
            string ip = http.Connection.RemoteIpAddress?.ToString() ?? "locale";
            string fwd = http.Request.Headers["X-Forwarded-For"].ToString();
            if (fwd.Length > 0) ip += " (per " + fwd + ")";
            string action = http.GetEndpoint()?.Metadata.GetMetadata<IEndpointSummaryMetadata>()?.Summary ?? "";
            ctx.Audit.Add(ctx.Clock.GetUtcNow(), who?.Id, who?.Name ?? "", ip, http.Request.Headers.UserAgent.ToString(),
                http.Request.Method, path, action, status);
        }
        catch (SqliteException ex)
        {
            // il registro non deve mai far fallire l'azione
            http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("DoveLoFanno.AuditLog")
                .LogWarning(ex, "Registro delle azioni: riga non scritta ({Method} {Path})", http.Request.Method, path);
        }
    }

    public static void Map(RouteGroupBuilder api)
    {
        api.MapGet("/audit", IResult (HttpContext http, ServerContext ctx, long? profileId, int? days, long? before, int? limit, bool? errors) =>
        {
            var who = Who(http, ctx);
            if (who is null || who.IsChild)
                return Results.Json(new ApiError("Il registro delle azioni lo vedono solo i profili adulti"), statusCode: StatusCodes.Status403Forbidden);
            DateTimeOffset? since = days is > 0 ? ctx.Clock.GetUtcNow().AddDays(-days.Value) : null;
            return Results.Ok(ctx.Audit.List(profileId, since, before, limit ?? 100, errors == true));
        })
            .WithTags("Sistema")
            .WithSummary("Registro delle azioni fatte sul server (ultimi 90 giorni), dalla più recente; solo per i profili adulti (intestazione X-DLF-Profile)")
            .Produces<AuditPage>().Produces<ApiError>(StatusCodes.Status403Forbidden);
    }
}
