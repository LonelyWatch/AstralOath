using AstralOath.Server.Arena;
using MySqlConnector;

namespace AstralOath.Server.Entry;

internal static class AuthenticatedPlayerRequest
{
    internal static async Task<IResult> Handle<T>(WebApplication app, HttpContext http, ArenaStore sessions,
        Func<string, Task<T>> work, CancellationToken cancellation, Func<T, IResult>? respond = null)
    {
        http.Response.Headers.CacheControl = "no-store";
        try
        {
            var player = await sessions.Authenticate(http.Request.Headers.Authorization.ToString(), cancellation);
            if (player is null) return Problem(StatusCodes.Status401Unauthorized, "unauthorized");
            var result = await work(player.Id);
            return respond == null ? Results.Ok(result) : respond(result);
        }
        catch (EntryProblem problem) { return Problem(problem.Status, problem.Code); }
        catch (ArenaProblem problem) { return Problem(problem.Status, problem.Code); }
        catch (MySqlException error)
        {
            app.Logger.LogWarning("Player database operation failed with MySQL error {ErrorNumber}.", error.Number);
            return Problem(StatusCodes.Status503ServiceUnavailable, "database_unavailable");
        }
    }

    private static IResult Problem(int status, string code) => Results.Json(new { code }, statusCode: status);
}
