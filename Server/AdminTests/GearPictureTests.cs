using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace AstralOath.Admin.Tests;

public sealed class GearPictureTests
{
    // 无参数，返回 Task。读取本机已登记图片，明确覆盖正确摘要、错误摘要及文件缺失三种情况。
    [Fact]
    public async Task ChangedOrMissingImagesHaveNoPreview()
    {
        var path = EquipmentPictures.ProjectDirectory();
        Assert.NotNull(path);
        path = Path.Combine(path,"Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment/IconEqBootArena026.png");
        Assert.InRange(new FileInfo(path).Length,24L,131072L);
        var sha = "65C1C089401CE94B9EAD51F9EE7110AE5964B72460E465ED78BF178EEE332892";
        Assert.NotNull(await EquipmentPictures.ReadVerified(path,sha,CancellationToken.None));
        Assert.Null(await EquipmentPictures.ReadVerified(path,new string('0',64),CancellationToken.None));
        Assert.Null(await EquipmentPictures.ReadVerified(path+".missing",new string('0',64),CancellationToken.None));
    }

    // 无参数，返回 Task。在隔离的管理会话内验证目录范围、中文装备名、部位和图片响应。
    [Fact]
    public async Task OnlyAuthenticatedReadersSeeRegisteredEquipmentArt()
    {
        var secret = Guid.NewGuid().ToString("N");
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        await using var app = builder.Build();
        AdminSession.Install(app,7729,secret);
        EquipmentPictures.Map(app);
        await app.StartAsync();
        using var http = app.GetTestClient();
        http.BaseAddress = new Uri("http://127.0.0.1:7729");
        const string route = "/api/mail/equipment-icons";
        Assert.Equal(HttpStatusCode.Unauthorized,(await http.GetAsync(route)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,(await http.GetAsync(route + "/IconEqBootArena026")).StatusCode);
        http.DefaultRequestHeaders.Add("Origin","http://127.0.0.1:7729");
        using var login = await http.PostAsJsonAsync("/api/session", new { password = secret });
        login.EnsureSuccessStatusCode();
        http.DefaultRequestHeaders.Add("Cookie",login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        var items = await http.GetFromJsonAsync<JsonElement[]>(route);
        Assert.NotNull(items);
        Assert.Equal(134, items.Length);
        var byKey = items.ToDictionary(item => item.GetProperty("icon").GetString()!,StringComparer.Ordinal);
        Assert.Equal("剑术用羽毛头盔",byKey["icon_eq_helm_complete003"].GetProperty("name").GetString());
        Assert.Contains("荣耀斗士战靴",byKey["IconEqBootArena026"].GetProperty("label").GetString());
        Assert.Contains("训练鞋子 15级 暴击套装",byKey["IconEqBootArena026"].GetProperty("label").GetString());
        Assert.Contains("90级",byKey["icon_eq_helm_pas006_u"].GetProperty("label").GetString());
        Assert.Contains("回击套装",byKey["icon_eq_helm_pas006_u"].GetProperty("label").GetString());
        Assert.Equal("weapon",byKey["IcoEWeapoInse0063BDB"].GetProperty("slot").GetString());
        Assert.Equal(6,items.Select(item => item.GetProperty("slot").GetString()).Distinct().Count());
        foreach (var unknown in new[] {"item","IconEqBootArena026.png","iconeqbootarena026","BoxEquip0B",
                                      "icon_alarm_equipguide","..%2FConfig%2FSourceOrigins.json","%5CIconEqBootArena026"})
            Assert.Equal(HttpStatusCode.NotFound,(await http.GetAsync(route + "/" + unknown)).StatusCode);
        int available = 0;
        foreach (string key in byKey.Keys)
        {
            using var response = await http.GetAsync(route + "/" + key);
            if (response.StatusCode == HttpStatusCode.NotFound && key.StartsWith("icon_eq_",StringComparison.Ordinal)) continue;
            response.EnsureSuccessStatusCode();
            Assert.Equal("image/png",response.Content.Headers.ContentType?.MediaType);
            Assert.True(response.Headers.CacheControl?.NoStore);
            var bytes = await response.Content.ReadAsByteArrayAsync();
            Assert.Equal("89504E470D0A1A0A",Convert.ToHexString(bytes,0,8));
            Assert.Equal("0000005400000054",Convert.ToHexString(bytes,16,8));
            available++;
        }
        Assert.True(available >= 8);
        if (Environment.GetEnvironmentVariable("ASTRAL_TEST_ALL_GEAR_ICONS") == "1")
            Assert.Equal(byKey.Count, available);
    }
}
