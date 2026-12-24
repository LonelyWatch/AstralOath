using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine.Scripting;

namespace AstralOath.Client.Summon
{
    [Serializable, Preserve]
    public sealed class SummonState
    {
        // The wish filter uses current holdings. The "never acquired" badge survives transfers.
        public string[] ownedWishIds, acquiredWishIds;
        public string serverTimeUtc, freeResetUtc, nextBannerChangeUtc;
        public bool freeAvailable;
        public int freeRemaining;
        public int bookmarks, epicBookmarks;
        public long drawTotal, stoneClaimed;
        public int autoMask;
        public int? goldTransmitStones, galaxyBookmarks, mysticMedals, skystones;
        public string[] wishHeroes, wishArtifacts, wishHeroCandidates, wishArtifactCandidates;
        public SummonBanner[] banners;
    }

    [Serializable, Preserve]
    public sealed class GroupCandidate
    {
        public string heroId, artifactId;
        public bool limited;
    }

    [Serializable, Preserve]
    public sealed class GroupOffer
    {
        public string id, kind, templateId, currency;
        public int quantity, price, limit, purchased;
    }

    [Serializable, Preserve]
    public sealed class SummonGroup
    {
        public GroupCandidate[] candidates;
        public string[] heroIds;
        public bool locked, shopOnly;
        public int coins, powder;
        public string drawEndUtc, shopEndUtc;
        public GroupOffer[] offers;
    }

    [Serializable, Preserve]
    public sealed class SummonBanner : UnityEngine.ISerializationCallbackReceiver
    {
        // 按原字段写入本地快照。无参数，返回 void，无需预处理。
        void UnityEngine.ISerializationCallbackReceiver.OnBeforeSerialize() { }

        // Unity 会替缺省的内嵌对象创建空实例。无参数，返回 void，恢复普通卡池的空组合标记。
        void UnityEngine.ISerializationCallbackReceiver.OnAfterDeserialize()
        {
            if (group?.candidates is not { Length: > 0 }) group = null;
        }

        public SummonGroup group;
        internal const string MysticMedals = "mystic_medals";
        internal const string GalaxyBookmarks = "galaxy_bookmarks";
        internal const string GalaxyBonus = "galaxy_bonus";
        public string selectedFive, selectedFour;
        public int guaranteeStars, fiveMisses, fourMisses, fiveGuaranteeAfter, fourGuaranteeAfter;
        public int bonusProgress, bonusAfter, bonusAvailable;
        public SummonEntry[] bonusEntries;
        public string id, revision, title, featuredHero, featuredArtifact, payment;
        public int misses, guaranteeAfter, bookmarksPerDraw;
        public bool dailyFree, allowsEpicBookmarks, usesWishlist;
        public string startUtc, endUtc;
        public SummonEntry[] entries;
        public SummonFeature[] featuredHeroes;
        [NonSerialized] internal SummonFeature[] displayPair;
    }

    [Serializable, Preserve]
    public sealed class SummonFeature
    {
        public string heroId, skillId, background, poster;
        public int stars;
    }

    [Serializable, Preserve]
    public sealed class SummonEntry
    {
        public string kind, templateId;
        public int stars, weight;
        public float probability;
        public bool featured;
    }

    [Serializable, Preserve]
    public sealed class SummonReceipt
    {
        public SummonGroup group;
        public string requestId, bannerId, revision, payment;
        public int count, cost, bookmarks, epicBookmarks, misses;
        public long drawTotal, stoneClaimed;
        public Dictionary<string, int> convertedMaterials;
        public int? mysticMedals, galaxyBookmarks;
        public int bonusProgress, bonusAvailable, guaranteeStars, fiveMisses, fourMisses;
        public string selectedFive, selectedFour;
        public bool freeAvailable;
        public int freeRemaining;
        public SummonReward[] results;
    }

    [Serializable, Preserve]
    public sealed class SummonReward
    {
        public int position, stars;
        public string kind, templateId, instanceId;
        public bool isNew, inStorage, converted;
        public SummonConversion conversion;
    }

    // 每张卡的实发明细。旧回执只有整单 convertedMaterials，不推算单卡数量。
    [Serializable, Preserve]
    public sealed class SummonConversion
    {
        public int gold, silverTransmitStones, flowers, powder;
        public string flowerId;
    }

    [Serializable, Preserve]
    public sealed class SummonStorage
    {
        public int capacity;
        public int? heroRoom, artifactRoom;
        public SummonReward[] items;
    }

    [Serializable, Preserve]
    public sealed class SummonRequest
    {
        public string requestId, bannerId, revision, payment;
        public int count;
        public int channel = 1;
        public int autoMask;
    }

    public sealed class SummonApi : IDisposable
    {
        [Serializable, Preserve] private sealed class StoneClaim { public long ordinal; }
        [Serializable, Preserve] internal sealed class StoneBalance { public long drawTotal, stoneClaimed; public int goldTransmitStones, granted; }
        [Serializable, Preserve] private sealed class Settings { public int autoMask; }
        [Serializable, Preserve] private sealed class Selection { public string bannerId, revision, heroId; }
        [Serializable, Preserve] private sealed class WishList { public string[] heroes, artifacts; }
        [Serializable, Preserve] private sealed class GroupSelection { public string bannerId, revision; public string[] heroIds; }
        [Serializable, Preserve] private sealed class Exchange { public string bannerId, revision, requestId, offerId; public int quantity; }
        [Serializable, Preserve] private sealed class Claims { public string[] instanceIds; }

        private readonly Uri service;
        private readonly Func<CancellationToken, Task<string>> bearer;
        private readonly CancellationToken lifetime;
        private readonly HttpClient http;

        public SummonApi(Uri endpoint, Func<CancellationToken, Task<string>> bearer, CancellationToken lifetime)
        {
            service = new Uri(endpoint, "/api/summon");
            this.bearer = bearer;
            this.lifetime = lifetime;
            http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = !endpoint.IsLoopback })
            {
                MaxResponseContentBufferSize = 512 * 1024
            };
        }

        public SummonRequest Pending { get; set; }
        public event Action<SummonReward[]> InventoryGranted;
        public event Action InventoryUncertain;
        private readonly HashSet<string> appliedDraws = new HashSet<string>(StringComparer.Ordinal);
        private SummonStorage lastStorage;

        public Task<SummonState> GetAsync(CancellationToken token) => Send<SummonState>(HttpMethod.Get, "", null, token);
        // long ordinal 是首个未领取序号，CancellationToken token 随页面关闭。返回 Task<StoneBalance>，含本次实发数量及最新余额、进度。
        internal Task<StoneBalance> ClaimStoneAsync(long ordinal, CancellationToken token) =>
            Send<StoneBalance>(HttpMethod.Post, "/stone", new StoneClaim { ordinal = ordinal }, token);

        // 参数 mask 为英雄和神器的 12 个自动处理开关，token 为取消令牌。返回 Task<int> 表示保存后的开关值。
        internal async Task<int> SaveSettingsAsync(int mask, CancellationToken token) =>
            (await Send<Settings>(HttpMethod.Put, "/settings", new Settings { autoMask = mask }, token)).autoMask;
        // 提交组合池阵容。SummonBanner banner 指定期次与版本，string[] ids 为三位英雄，CancellationToken token 随窗口取消。
        // 返回 Task<SummonState>，包含服务器核准的组合、概率表和新版本。
        internal Task<SummonState> SelectGroupAsync(SummonBanner banner, string[] ids, CancellationToken token) =>
            Send<SummonState>(HttpMethod.Put, "/group", new GroupSelection {
                bannerId = banner.id, revision = banner.revision, heroIds = ids
            }, token);

        // 使用本期货币兑换。SummonBanner banner 为当前卡池，string requestId 是重试复用的请求号，string offerId 指定商品，
        // int quantity 为份数，CancellationToken token 控制取消。返回 Task<SummonState>，含交易后的余额和购买次数。
        internal async Task<SummonState> ExchangeAsync(SummonBanner banner, string requestId, string offerId, int quantity, CancellationToken token)
        {
            var updated = await Send<SummonState>(HttpMethod.Post, "/group/exchange", new Exchange {
                bannerId = banner.id, revision = banner.revision, requestId = requestId, offerId = offerId, quantity = quantity
            }, token);
            InventoryUncertain?.Invoke();
            return updated;
        }

        public async Task<SummonReceipt> DrawAsync(SummonRequest request, CancellationToken token)
        {
            var receipt = await Send<SummonReceipt>(HttpMethod.Post, "/draw", request, token);
            ApplyReceipt(request, receipt);
            return receipt;
        }
        public async Task<SummonReceipt> ReceiptAsync(string id, CancellationToken token)
        {
            var receipt = await Send<SummonReceipt>(HttpMethod.Get, "/draw/" + id, null, token, missingAllowed: true);
            if (receipt != null && Pending?.requestId == id) ApplyReceipt(Pending, receipt);
            return receipt;
        }
        private void ApplyReceipt(SummonRequest request, SummonReceipt receipt)
        {
            if (receipt == null || receipt.requestId != request.requestId || receipt.bannerId != request.bannerId ||
                receipt.revision != request.revision || receipt.payment != request.payment || receipt.count != request.count ||
                receipt.payment == SummonBanner.MysticMedals && receipt.mysticMedals is not >= 0 ||
                receipt.results == null || receipt.results.Length != receipt.count ||
                !ValidPayment(receipt) || receipt.results.Any(item => !ValidGrant(item)))
            {
                InventoryUncertain?.Invoke();
                throw new IOException("Invalid summon grant receipt.");
            }
            if (appliedDraws.Add(request.requestId))
            {
                InventoryGranted?.Invoke(receipt.results.Where(item => !item.inStorage && !item.converted).ToArray());
                if (receipt.results.Any(item => item.converted)) InventoryUncertain?.Invoke();
            }
        }
        private static bool ValidPayment(SummonReceipt receipt) => receipt.payment switch
        {
            SummonBanner.GalaxyBookmarks => receipt.galaxyBookmarks >= 0 && receipt.count is >= 1 and <= 10,
            SummonBanner.GalaxyBonus => receipt.galaxyBookmarks >= 0 && receipt.count == 1 && receipt.cost == 0,
            _ => receipt.count is 1 or 10
        };
        public Task<SummonState> SelectAsync(SummonBanner banner, string heroId, CancellationToken token) =>
            Send<SummonState>(HttpMethod.Put, "/selection", new Selection
            {
                bannerId = banner.id, revision = banner.revision, heroId = heroId
            }, token);
        private static bool ValidGrant(SummonReward item) =>
            item != null && item.kind is ("hero" or "artifact") && !string.IsNullOrEmpty(item.instanceId) &&
            !string.IsNullOrEmpty(item.templateId) && item.stars >= 1 && item.stars <= 6;
        public Task<SummonState> SaveWishesAsync(string[] heroes, string[] artifacts, CancellationToken token) =>
            Send<SummonState>(HttpMethod.Put, "/wishlist", new WishList { heroes = heroes, artifacts = artifacts }, token);
        public async Task<SummonStorage> StorageAsync(CancellationToken token) =>
            lastStorage = await Send<SummonStorage>(HttpMethod.Get, "/storage", null, token);
        public async Task<SummonStorage> ClaimAsync(string[] ids, CancellationToken token)
        {
            var claimed = lastStorage?.items?.Where(item => ValidGrant(item) && Array.IndexOf(ids, item.instanceId) >= 0).ToArray();
            lastStorage = await Send<SummonStorage>(HttpMethod.Post, "/storage/claim", new Claims { instanceIds = ids }, token);
            if (claimed?.Length == ids.Length) InventoryGranted?.Invoke(claimed);
            else InventoryUncertain?.Invoke();
            return lastStorage;
        }

        private async Task<T> Send<T>(HttpMethod method, string path, object body, CancellationToken cancellation,
            bool missingAllowed = false) where T : class
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime, cancellation);
            bool submitted = false;
            deadline.CancelAfter(TimeSpan.FromSeconds(16));
            try
            {
                string session = await bearer(deadline.Token);
                using var request = new HttpRequestMessage(method, service.AbsoluteUri + path);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session);
                if (body != null) request.Content = new StringContent(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");
                submitted = method == HttpMethod.Post;
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, deadline.Token);
                if (missingAllowed && response.StatusCode == HttpStatusCode.NotFound) return null;
                if (!response.IsSuccessStatusCode)
                {
                    string code = null;
                    if (response.StatusCode == HttpStatusCode.Conflict)
                    {
                        string problem = await response.Content.ReadAsStringAsync();
                        try { code = Newtonsoft.Json.Linq.JObject.Parse(problem).Value<string>("code"); }
                        catch (JsonException) { /* An empty or invalid error body still represents a rejection. */ }
                    }
                    throw new SummonRequestException((int)response.StatusCode, code);
                }
                string json = await response.Content.ReadAsStringAsync();
                deadline.Token.ThrowIfCancellationRequested();
                try
                {
                    return JsonConvert.DeserializeObject<T>(json) ?? throw new IOException("Missing summon response.");
                }
                catch (JsonException error)
                {
                    throw new IOException("Invalid summon response.", error);
                }
            }
            catch (OperationCanceledException) when (!lifetime.IsCancellationRequested && !cancellation.IsCancellationRequested)
            {
                if (submitted) InventoryUncertain?.Invoke();
                throw new IOException("Summon request timed out.");
            }
            catch (Exception error) when (submitted && !lifetime.IsCancellationRequested &&
                !(error is SummonRequestException rejection && rejection.Status >= 400 && rejection.Status < 500))
            {
                InventoryUncertain?.Invoke();
                throw;
            }
        }

        public void Dispose() => http.Dispose();
    }

    public sealed class SummonRequestException : IOException
    {
        public SummonRequestException(int status, string code = null) : base("Summon service status " + status.ToString(CultureInfo.InvariantCulture))
        {
            Status = status;
            Code = code;
        }
        public int Status { get; }
        public string Code { get; }
    }
}
