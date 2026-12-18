using AstralOath.Server.Arena;
using AstralOath.Server.Entry;
using Microsoft.AspNetCore.Mvc;

namespace AstralOath.Server.Attendance;

internal static class AttendanceEndpoints
{
    internal static void MapAttendance(this WebApplication app)
    {
        var group = app.MapGroup("/api/attendance/merurin");
        group.WithRequestTimeout(TimeSpan.FromSeconds(15));
        group.MapGet("", (HttpContext http, ArenaStore auth, MerurinStore store, CancellationToken ct) =>
            AuthenticatedPlayerRequest.Handle(app, http, auth, id => store.Visit(id, null, ct), ct));
        group.MapPost("/claim", (AttendanceClaim claim, HttpContext http, ArenaStore auth, MerurinStore store, CancellationToken ct) =>
            AuthenticatedPlayerRequest.Handle(app, http, auth, id => store.Visit(id, claim, ct), ct))
            .WithMetadata(new RequestSizeLimitAttribute(512));

        var rookie = app.MapGroup("/api/attendance/rookie");
        rookie.WithRequestTimeout(TimeSpan.FromSeconds(15));
        rookie.MapGet("", (HttpContext http, ArenaStore auth, RookieStore store, CancellationToken ct) =>
            AuthenticatedPlayerRequest.Handle(app, http, auth, id => store.Visit(id, null, ct), ct));
        rookie.MapPost("/claim", (AttendanceClaim claim, HttpContext http, ArenaStore auth, RookieStore store, CancellationToken ct) =>
            AuthenticatedPlayerRequest.Handle(app, http, auth, id => store.Visit(id, claim, ct), ct))
            .WithMetadata(new RequestSizeLimitAttribute(512));
    }
}
