using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace AstralOath.Admin.Tests;

public sealed class SessionTests
{
    [Fact]
    public async Task OnlyLocalAuthenticatedRequestsCanReachAdminActions()
    {
        var secret = Guid.NewGuid().ToString("N");
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        await using var app = builder.Build();
        AdminSession.Install(app, 7729, secret);
        app.MapGet("/api/read", () => "ok");
        app.MapPost("/api/write", () => "ok");
        await app.StartAsync();
        using var http = app.GetTestClient();
        http.BaseAddress = new Uri("http://127.0.0.1:7729");
        Assert.Equal(HttpStatusCode.Unauthorized,(await http.GetAsync("/api/read")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,(await http.GetAsync("http://other.invalid:7729/api/session")).StatusCode);
        http.DefaultRequestHeaders.Add("Origin","http://other.invalid");
        Assert.Equal(HttpStatusCode.Forbidden,(await http.PostAsJsonAsync("/api/session",new {password = secret})).StatusCode);
        http.DefaultRequestHeaders.Remove("Origin");
        http.DefaultRequestHeaders.Add("Origin","http://127.0.0.1:7729");
        Assert.Equal(HttpStatusCode.Unauthorized,(await http.PostAsJsonAsync("/api/session",new {password = "bad"})).StatusCode);
        var login = await http.PostAsJsonAsync("/api/session",new {password = secret});
        login.EnsureSuccessStatusCode();
        string cookie = login.Headers.GetValues("Set-Cookie").Single();
        Assert.Contains("httponly",cookie,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict",cookie,StringComparison.OrdinalIgnoreCase);
        http.DefaultRequestHeaders.Add("Cookie",cookie.Split(';')[0]);
        Assert.Equal("ok",await http.GetStringAsync("/api/read"));
        Assert.Equal(HttpStatusCode.Forbidden,(await http.PostAsJsonAsync("/api/write",new {})).StatusCode);
        string? csrf = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("csrf").GetString();
        http.DefaultRequestHeaders.Add("X-Admin-CSRF",csrf);
        Assert.Equal("ok",await (await http.PostAsJsonAsync("/api/write",new {})).Content.ReadAsStringAsync());
        (await http.DeleteAsync("/api/session")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized,(await http.GetAsync("/api/read")).StatusCode);
    }
}
