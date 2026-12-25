using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using AstralOath.Protocol;
using AstralOath.Server.Arena;
using AstralOath.Server.Battle;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using AstralOath.Shared;
using AstralOath.Shared.Battle;
using Google.Protobuf;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

public sealed class BattleTlsTests
{
    /// <summary>无参数。返回 Task，核对同一宿主轮换证书时原连接继续执行战斗指令，新的握手使用新证书。</summary>
    [Fact]
    public async Task CertificateRotationKeepsBattleAndWebSocketAlive()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = deadline.Token;
        var folder = Directory.CreateTempSubdirectory("AstralBattleTls-");
        var path = Path.Combine(folder.FullName, "server.pfx");
        try
        {
            var expires = DateTimeOffset.UtcNow.AddDays(3);
            var original = WriteCertificate(path, expires);
            using var certs = new LiveCertificate(path, null, null, NullLogger<LiveCertificate>.Instance);
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.ConfigureKestrel(options =>
                options.Listen(IPAddress.Loopback, 0, listener => listener.UseHttps(certs.Configure)));
            builder.Services.AddSingleton<IHostedService>(certs);
            builder.Services.AddSingleton(new EchoStore(null));
            builder.Services.AddSingleton<ArenaBattleCatalog>();
            builder.Services.AddSingleton(s => new ArenaStore(null, new ArenaRoomEvents(), s.GetRequiredService<ArenaBattleCatalog>()));
            builder.Services.AddSingleton(new InventoryStore(null));
            await using var app = builder.Build();
            app.Use(async (context, next) =>
            {
                context.Response.Headers["X-Test-Connection"] = context.Connection.Id;
                await next(context);
            });
            // 战斗指令通过 HTTPS 发送，另用项目现有的开发回显路由验证 WSS 长连接。
            app.MapBattlePreview();
            app.MapFoundationEcho(isDevelopment: true);
            await app.StartAsync(ct);
            var origin = new Uri(app.Urls.Single());
            using var player = PinnedClient(origin, original);
            using var creation = await player.PostAsync("/api/battle-preview/rooms", null, ct);
            creation.EnsureSuccessStatusCode();
            var invite = await creation.Content.ReadFromJsonAsync<JsonElement>(ct);
            var connection = creation.Headers.GetValues("X-Test-Connection").Single();
            var room = "/api/battle-preview/rooms/" + invite.GetProperty("roomId").GetString();
            var opening = invite.GetProperty("opening").GetProperty("snapshot");
            using var socket = new ClientWebSocket();
            socket.Options.Proxy = null;
            socket.Options.RemoteCertificateValidationCallback = (_, certificate, _, _) =>
                certificate?.GetCertHashString(HashAlgorithmName.SHA256) == original;
            await socket.ConnectAsync(new UriBuilder(origin) { Scheme = "wss", Path = FoundationProtocol.WebSocketPath }.Uri, ct);
            await Echo(socket, "before", ct);
            var first = await Submit(opening, 1);

            var previous = certs.Thumbprint;
            var replacement = WriteCertificate(path, expires.AddDays(1));
            Assert.NotEqual(original, replacement);
            // 等待后台轮询自行发现文件，容许错过一次检查。后续独立握手再核对实际发送的证书。
            using var rotation = CancellationTokenSource.CreateLinkedTokenSource(ct);
            rotation.CancelAfter(TimeSpan.FromSeconds(15));
            while (certs.Thumbprint == previous)
                await Task.Delay(TimeSpan.FromMilliseconds(100), rotation.Token);
            using var observer = PinnedClient(origin, replacement);
            observer.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", invite.GetProperty("allyToken").GetString());
            using var resumed = await observer.GetAsync(room, ct);
            resumed.EnsureSuccessStatusCode();
            Assert.NotEqual(connection, resumed.Headers.GetValues("X-Test-Connection").Single());
            var after = await resumed.Content.ReadFromJsonAsync<JsonElement>(ct);
            Assert.Equal(first.GetRawText(), after.GetProperty("snapshot").GetRawText());

            await Echo(socket, "after", ct);
            var second = await Submit(first, 2);
            var live = await observer.GetFromJsonAsync<JsonElement>(room, ct);
            Assert.Equal(second.GetRawText(), live.GetProperty("snapshot").GetRawText());
            await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, ct);
            await app.StopAsync(ct);

            // snapshot 是当前战斗快照，sequence 是下一条指令序号。返回 Task<JsonElement>，内容为服务端确认后的新快照。
            async Task<JsonElement> Submit(JsonElement snapshot, ulong sequence)
            {
                var actor = snapshot.GetProperty("currentActorId").GetString()!;
                var ally = actor.StartsWith("ally-", StringComparison.Ordinal);
                var unit = snapshot.GetProperty("units").EnumerateArray().Single(u => u.GetProperty("instanceId").GetString() == actor);
                player.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                    invite.GetProperty(ally ? "allyToken" : "enemyToken").GetString());
                using var response = await player.PostAsJsonAsync(room + "/commands", new
                {
                    rulesVersion = snapshot.GetProperty("rulesVersion").GetUInt32(),
                    sequence, commandId = $"tls-{sequence}", actorId = actor,
                    skillId = unit.GetProperty("form").GetProperty("skillIds")[0].GetString(),
                    targetId = ally ? "enemy-1" : "ally-1",
                    contentHash = invite.GetProperty("contentHash").GetString()
                }, ct);
                response.EnsureSuccessStatusCode();
                Assert.Equal(connection, response.Headers.GetValues("X-Test-Connection").Single());
                var reply = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
                Assert.Equal((int)BattleCommandStatus.Accepted, reply.GetProperty("status").GetInt32());
                Assert.NotEmpty(reply.GetProperty("events").EnumerateArray());
                var result = reply.GetProperty("snapshot");
                Assert.Equal(sequence, result.GetProperty("lastCommandSequence").GetUInt64());
                return result;
            }
        }
        finally
        {
            File.Delete(path);
            folder.Delete();
        }
    }

    /// <summary>origin 为回环地址，fingerprint 为允许的证书 SHA-256 指纹。返回禁用会话恢复并独占连接池的 HttpClient。</summary>
    private static HttpClient PinnedClient(Uri origin, string fingerprint) => new(new SocketsHttpHandler
    {
        UseProxy = false,
        MaxConnectionsPerServer = 1,
        SslOptions = new()
        {
            AllowTlsResume = false,
            RemoteCertificateValidationCallback = (_, certificate, _, _) =>
                certificate?.GetCertHashString(HashAlgorithmName.SHA256) == fingerprint
        }
    }) { BaseAddress = origin };

    /// <summary>path 为测试 PFX 文件路径，expires 为到期时间。原子替换后返回新回环证书的 SHA-256 指纹字符串。</summary>
    private static string WriteCertificate(string path, DateTimeOffset expires)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var leaf = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1), expires);
        var pending = path + ".pending";
        try
        {
            File.WriteAllBytes(pending, leaf.Export(X509ContentType.Pfx));
            File.Move(pending, path, overwrite: true);
        }
        finally
        {
            File.Delete(pending);
        }
        return leaf.GetCertHashString(HashAlgorithmName.SHA256);
    }

    /// <summary>socket 为已有长连接，id 是本次回显标识，ct 控制超时。返回 Task，完成时已验证完整的 Protobuf 回执。</summary>
    private static async Task Echo(ClientWebSocket socket, string id, CancellationToken ct)
    {
        var request = new EchoRequest { ProtocolVersion = FoundationProtocol.Version, RequestId = id, Message = id };
        await socket.SendAsync(request.ToByteArray().AsMemory(), WebSocketMessageType.Binary, true, ct);
        var buffer = new byte[FoundationProtocol.MaxPayloadBytes];
        int length = 0;
        while (true)
        {
            var frame = await socket.ReceiveAsync(buffer.AsMemory(length), ct);
            Assert.Equal(WebSocketMessageType.Binary, frame.MessageType);
            length += frame.Count;
            if (frame.EndOfMessage) break;
            Assert.True(length < buffer.Length);
        }
        var response = EchoResponse.Parser.ParseFrom(buffer, 0, length);
        Assert.Equal(id, response.RequestId);
        Assert.Equal(id, response.Message);
    }
}
