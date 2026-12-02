using Microsoft.AspNetCore.Mvc.Testing;

// API fixtures declare one explicit deployed presentation, just as the signed player does.
internal static class PresentationFixture
{
    internal const string Archive = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    internal static HttpClient CreateBattleClient(this WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Astral-Presentation", Archive);
        return client;
    }
}
