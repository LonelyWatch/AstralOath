using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.Scripting;

namespace AstralOath.Client.Home
{
    [Serializable, Preserve]
    public sealed class EquipmentInventorySnapshot
    {
        public int capacity, used;
        public long version;
        public EquipmentInventoryItem[] items;
        public EquipmentEnhancementBalances materials;
    }

    [Serializable, Preserve]
    public sealed class EquipmentStatValue
    {
        public string kind;
        public int value;
        // Older snapshots omit both fields. Zero becomes meaningful only when the authority marks it known.
        public int enhancementCount;
        public bool enhancementCountKnown;
        internal EquipmentStat ToStat() => new EquipmentStat(kind, value);
    }

    [Serializable, Preserve]
    public sealed class EquipmentInventoryItem
    {
        public string instanceId, templateId, slot, setId, grade, equippedHeroId;
        // 由服务端发信时冻结，独立于可变化的等级和属性。空字段继续使用普通装备图文。
        public string displayName, displayDescription, displayIcon;
        internal bool IsMailGear => templateId?.StartsWith("mail_", StringComparison.Ordinal) == true;
        public int itemLevel, enhanceLevel;
        // 老服快照无报价，不能用客户端推算值开启出售。
        public int saleGold, salePowder;
        public string salePowderKind;
        public long xp;
        public bool enhancementSupported, locked;
        public string enhancementBlockReason;
        public EquipmentStatValue mainStat;
        public EquipmentStatValue[] substats;
        [NonSerialized] private EquipmentPiece piece;

        /// <summary>仅复制目标装备。locked（bool）为服务端确认的保护状态，返回 EquipmentInventoryItem，保留原属性、报价与战斗缓存。</summary>
        internal EquipmentInventoryItem WithLock(bool locked)
        {
            var copy = (EquipmentInventoryItem)MemberwiseClone();
            copy.locked = locked;
            return copy;
        }

        public EquipmentPiece ToPiece()
        {
            if (piece != null) return piece;
            var values = new EquipmentStat[substats.Length];
            for (int i = 0; i < substats.Length; ++i) values[i] = substats[i].ToStat();
            return piece = new EquipmentPiece(setId, mainStat.ToStat(), values);
        }
    }

    public sealed class EquipmentRequestException : IOException
    {
        public HttpStatusCode Status { get; }
        public string Code { get; }
        internal EquipmentRequestException(HttpStatusCode status, string code)
            : base("Equipment request rejected: " + (int)status)
        {
            Status = status;
            Code = code;
        }
    }

    public sealed partial class EquipmentInventoryApi : IDisposable
    {
        private readonly Uri inventory, actions;
        private readonly Func<CancellationToken, Task<string>> getBearer;
        private readonly CancellationToken lifetime;
        private readonly HttpClient http;
        public event Action<EquipmentInventorySnapshot> InventoryChanged;
        public event Action<EquipmentInventorySnapshot> RemoteInventoryChanged;
        public event Action InventoryUncertain;

        public EquipmentInventoryApi(Uri endpoint, Func<CancellationToken, Task<string>> getBearer, CancellationToken lifetime)
        {
            inventory = new Uri(endpoint, "/api/inventory/equipment");
            actions = new Uri(endpoint, "/api/inventory/equipment/actions");
            this.getBearer = getBearer;
            this.lifetime = lifetime;
            http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = !endpoint.IsLoopback })
            {
                MaxResponseContentBufferSize = 2 * 1024 * 1024
            };
        }

        public Task<EquipmentInventorySnapshot> FetchAsync(CancellationToken token) => SendAsync(null, token);

        public async Task RefreshIfChangedAsync(long knownVersion, CancellationToken token)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime);
            deadline.CancelAfter(TimeSpan.FromSeconds(8));
            string bearer = await getBearer(deadline.Token);
            using var request = new HttpRequestMessage(HttpMethod.Head, inventory);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
            request.Headers.TryAddWithoutValidation("If-None-Match", "\"" + knownVersion.ToString(CultureInfo.InvariantCulture) + "\"");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (response.StatusCode == HttpStatusCode.NotModified) return;
            if (!response.IsSuccessStatusCode) throw new EquipmentRequestException(response.StatusCode, null);
            var fresh = await FetchAsync(deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            if (fresh.version <= knownVersion) return;
            InventoryChanged?.Invoke(fresh);
            RemoteInventoryChanged?.Invoke(fresh);
        }

        public Task<EquipmentInventorySnapshot> ChangeAsync(string action, string requestId, string heroInstanceId,
            string instanceId, string slot, long expectedVersion, CancellationToken token) =>
            SendAsync(new Mutation { action = action, requestId = requestId, heroInstanceId = heroInstanceId,
                instanceId = instanceId, slot = slot, expectedVersion = expectedVersion }, token);

        /// <summary>提交单件装备保护操作。basis（EquipmentInventorySnapshot）为已确认库存，item（EquipmentInventoryItem）为目标，
        /// locked（bool）为期望状态，requestId（string）为幂等号，token（CancellationToken）随页面取消。
        /// 返回 Task&lt;EquipmentInventorySnapshot&gt;，完成时提供经验证的更新库存，不修改调用方快照。</summary>
        internal Task<EquipmentInventorySnapshot> ChangeLockAsync(EquipmentInventorySnapshot basis, EquipmentInventoryItem item,
            bool locked, string requestId, CancellationToken token)
        {
            if (basis?.items == null || basis.version < 0 || item == null || string.IsNullOrEmpty(item.instanceId) ||
                string.IsNullOrEmpty(requestId)) throw new ArgumentException("Invalid equipment lock request.");
            return SendAsync(new Mutation
            {
                action = locked ? "lock" : "unlock", requestId = requestId,
                instanceId = item.instanceId, slot = item.slot, expectedVersion = basis.version
            }, token, basis);
        }

        internal Task<EquipmentInventorySnapshot> ChangeLoadoutAsync(string requestId, string heroInstanceId,
            EquipmentInventoryItem[] items, long expectedVersion, CancellationToken token) =>
            ChangePiecesAsync("loadout", requestId, heroInstanceId, items, expectedVersion, token);

        /// <summary>提交同一批装备。action 为服务端动作，requestId 是幂等号，heroInstanceId 仅换装时指定，
        /// items 是已确认的实例，expectedVersion 是报价版本，token 控制取消。返回 Task&lt;EquipmentInventorySnapshot&gt;，包含权威库存。</summary>
        internal Task<EquipmentInventorySnapshot> ChangePiecesAsync(string action, string requestId, string heroInstanceId,
            EquipmentInventoryItem[] items, long expectedVersion, CancellationToken token) =>
            SendAsync(new LoadoutMutation
            {
                action = action, requestId = requestId, heroInstanceId = heroInstanceId, expectedVersion = expectedVersion,
                changes = Array.ConvertAll(items, item => new SlotChange { slot = item.slot, instanceId = item.instanceId })
            }, token);

        /// <summary>发送装备请求。mutation（Mutation）为空时读取，token（CancellationToken）控制取消，仅锁操作提供
        /// lockBasis（EquipmentInventorySnapshot）协商增量。返回 Task&lt;EquipmentInventorySnapshot&gt;，验证成功后再通知库存变更。</summary>
        private async Task<EquipmentInventorySnapshot> SendAsync(Mutation mutation, CancellationToken token,
            EquipmentInventorySnapshot lockBasis = null)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime);
            deadline.CancelAfter(TimeSpan.FromSeconds(12));
            bool dispatched = false;
            try
            {
                var bearer = await getBearer(deadline.Token);
                deadline.Token.ThrowIfCancellationRequested();
                using var request = new HttpRequestMessage(mutation == null ? HttpMethod.Get : HttpMethod.Post,
                    mutation == null ? inventory : actions);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
                if (lockBasis != null) request.Headers.Add("X-Equipment-Lock-Delta", "1");
                if (mutation != null)
                    request.Content = new StringContent(JsonUtility.ToJson(mutation), Encoding.UTF8, "application/json");
                dispatched = mutation != null;
                using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, deadline.Token);
                string json = await response.Content.ReadAsStringAsync();
                deadline.Token.ThrowIfCancellationRequested();
                if (!response.IsSuccessStatusCode)
                {
                    string code = null;
                    try { code = JsonUtility.FromJson<Problem>(json)?.code; }
                    catch (ArgumentException) { }
                    // Conflicts and server failures need a fresh snapshot. Other business rejections made no change.
                    dispatched = dispatched && (response.StatusCode == HttpStatusCode.Conflict || (int)response.StatusCode >= 500);
                    throw new EquipmentRequestException(response.StatusCode, code);
                }
                var result = lockBasis == null ? Validate(JsonUtility.FromJson<EquipmentInventorySnapshot>(json))
                    : ReadLockResponse(json, mutation, lockBasis);
                dispatched = false;
                if (mutation != null) InventoryChanged?.Invoke(result);
                return result;
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && !lifetime.IsCancellationRequested)
            {
                throw new IOException("Equipment inventory request timed out.");
            }
            finally
            {
                if (dispatched && !lifetime.IsCancellationRequested) InventoryUncertain?.Invoke();
            }
        }

        [Serializable, Preserve] private sealed class LockReceipt
        {
            public string lockAction, instanceId, requestId;
            public long baseVersion = -1, version = -1;
        }

        /// <summary>核对 json（string）回执、mutation（Mutation）原请求和 basis（EquipmentInventorySnapshot）基准。
        /// 返回 EquipmentInventorySnapshot，增量只替换目标装备，无法确认的回执交由调用方回读。</summary>
        private static EquipmentInventorySnapshot ReadLockResponse(string json, Mutation mutation, EquipmentInventorySnapshot basis)
        {
            var receipt = new LockReceipt();
            try
            {
                // 旧服忽略协商头并返回完整库存，按原路径仅反序列化一次。
                if (json.IndexOf("\"lockAction\"", StringComparison.Ordinal) < 0)
                    return Validate(JsonUtility.FromJson<EquipmentInventorySnapshot>(json));
                JsonUtility.FromJsonOverwrite(json, receipt);
            }
            catch (Exception error) when (error is ArgumentException or InvalidDataException)
            {
                throw new IOException("Malformed equipment lock response.", error);
            }

            bool locked = mutation.action == "lock";
            int index = Array.FindIndex(basis.items, row => row.instanceId == mutation.instanceId);
            if (index < 0 || basis.items[index].slot != mutation.slot || receipt.lockAction != mutation.action ||
                receipt.requestId != mutation.requestId || receipt.instanceId != mutation.instanceId ||
                receipt.baseVersion != mutation.expectedVersion || receipt.baseVersion != basis.version ||
                receipt.version < 0 || receipt.version - receipt.baseVersion != (basis.items[index].locked == locked ? 0 : 1))
                throw new IOException("Mismatched equipment lock response.");

            var items = (EquipmentInventoryItem[])basis.items.Clone();
            items[index] = items[index].WithLock(locked);
            return new EquipmentInventorySnapshot
            {
                capacity = basis.capacity, used = basis.used, version = receipt.version,
                items = items, materials = basis.materials
            };
        }

        private static EquipmentInventorySnapshot Validate(EquipmentInventorySnapshot value)
        {
            if (value?.items == null || value.capacity < 1 || value.version < 0 ||
                value.used != value.items.Length || value.used > value.capacity)
                throw new InvalidDataException("Invalid equipment inventory summary.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var occupied = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in value.items)
            {
                if (item == null || !Guid.TryParseExact(item.instanceId, "N", out _) || !ids.Add(item.instanceId) ||
                    string.IsNullOrEmpty(item.templateId) || !IsSlot(item.slot) || string.IsNullOrEmpty(item.grade) ||
                    item.itemLevel < 1 || item.enhanceLevel < 0 || item.enhanceLevel > 15 || item.mainStat == null ||
                    item.substats == null || string.IsNullOrEmpty(item.mainStat.kind) ||
                    Array.Exists(item.substats, stat => stat == null || string.IsNullOrEmpty(stat.kind)) ||
                    (!string.IsNullOrEmpty(item.equippedHeroId) && (!Guid.TryParseExact(item.equippedHeroId, "N", out _) ||
                        !occupied.Add(item.equippedHeroId + "/" + item.slot))))
                    throw new InvalidDataException("Invalid equipment inventory item.");
                try { item.ToPiece(); }
                catch (ArgumentException error) { throw new InvalidDataException("Invalid equipment stats.", error); }
            }
            return value;
        }

        private static bool IsSlot(string value) => value == "weapon" || value == "helmet" || value == "armor" ||
            value == "necklace" || value == "ring" || value == "boots";

        public void Dispose() => http.Dispose();
        [Serializable, Preserve] private sealed class Problem { public string code; }
        [Serializable, Preserve] private sealed class SlotChange { public string slot, instanceId; }
        [Serializable, Preserve] private sealed class LoadoutMutation : Mutation { public SlotChange[] changes; }
        [Serializable, Preserve] private class Mutation
        {
            public string action, requestId, heroInstanceId, instanceId, slot;
            public long expectedVersion;
        }
    }
}
