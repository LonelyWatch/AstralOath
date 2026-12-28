using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Scripting;

namespace AstralOath.Client.Home
{
    [Serializable, Preserve] public sealed class HeroGrowthItem
    {
        public string itemId, category, subcategory, typeLabel, action, name, description, icon;
        public int rarity, value, gold;
        public long quantity;
    }

    [Serializable, Preserve] public sealed class HeroGrowthBagState
    {
        public HeroGrowthItem[] items;
        public long gold;
    }

    [Serializable, Preserve] public sealed class HeroGrowthMaterial
    {
        public string itemId;
        public int quantity;
    }

    [Serializable, Preserve] public sealed class HeroGrowthCommand
    {
        public string requestId, action, itemId, skillId;
        public string expectedHeroId, targetHeroId;
        public int expectedCost;
        public int quantity;
        public HeroGrowthMaterial[] materials;
        public string[] sourceInstanceIds;
        public int expectedImprintRank;
        public bool imprintSelf;
    }

    [Serializable, Preserve] public sealed class HeroGrowthLevel { public int level, xp; }
    [Serializable, Preserve] public sealed class HeroGrowthPromotion { public string itemId; public int quantity, gold; }
    [Serializable, Preserve] public sealed class HeroGrowthSkill { public string skillId, materialId; public int rank, maxRank, gold, mola; public HeroGrowthSkillCost[] steps; }
    [Serializable, Preserve] public sealed class HeroGrowthSkillCost { public int rank, gold, mola; }
    [Serializable, Preserve] public sealed class HeroGrowthAwakening
    {
        public int rank, attackFlat, healthFlat, attackPercentBp, healthPercentBp, defensePercentBp, speedFlat,
            critChanceBp, critDamageBp, effectivenessBp, effectResistanceBp;
        public string skillId, description;
    }
    [Serializable, Preserve] public sealed class HeroSpecialtyQuote
    {
        public string targetHeroId;
        public bool specialized, unlocked;
        public int cost;
        public long skyStones;
    }

    [Serializable, Preserve] internal sealed class HeroGrowthError { public string code; }

    internal sealed class HeroGrowthRejectedException : IOException
    {
        public string Code { get; }
        public HeroGrowthRejectedException(int status, string code = null)
            : base("Hero growth request rejected (" + status + ").") => Code = code;
    }
    [Serializable, Preserve] public sealed class HeroGrowthState
    {
        public string instanceId, heroId;
        public int level, stars, awakenings, xp, levelCap, baseDualAttackChanceBp;
        public int[] starLevelCaps;
        public int imprintRank, imprintSourceGold;
        public bool imprintUnlocked, imprintSelf;
        public string[] imprintSources;
        public long gold;
        public HeroGrowthLevel[] levels;
        public HeroGrowthPromotion promotion;
        public HeroGrowthSkill[] skills;
        public HeroGrowthItem[] items;
        public HeroGrowthAwakening[] awakeningSteps;
        public HeroSpecialtyQuote specialty;

        internal bool OffersSpecialty(HeroInventoryItem selected) =>
            selected != null && !string.IsNullOrEmpty(instanceId) && instanceId == selected.instanceId &&
            heroId == selected.templateId && !string.IsNullOrEmpty(specialty?.targetHeroId) &&
            specialty.targetHeroId != heroId && (specialty.unlocked ? specialty.cost == 0 :
                !specialty.specialized && specialty.cost > 0);

        public HeroGrowthCommand SpecialtyCommand(HeroInventoryItem selected)
        {
            if (!OffersSpecialty(selected) || specialty.skyStones < specialty.cost) return null;
            return new HeroGrowthCommand
            {
                requestId = Guid.NewGuid().ToString("N"), action = "specialty",
                expectedHeroId = heroId, targetHeroId = specialty.targetHeroId, expectedCost = specialty.cost
            };
        }
    }

    public sealed partial class HeroInventoryApi
    {
        public event Action GrowthChanged;
        internal void NotifyGrowthChanged() => GrowthChanged?.Invoke();
        public Task<HeroGrowthBagState> FetchGrowthBagAsync(CancellationToken token) =>
            ReadGrowth<HeroGrowthBagState>(new Uri(endpoint, "/api/inventory/growth"), null, token);

        public Task<HeroGrowthState> FetchGrowthAsync(string instanceId, CancellationToken token) =>
            ReadGrowth<HeroGrowthState>(GrowthUri(instanceId), null, token);

        public async Task<HeroGrowthState> ApplyGrowthAsync(string instanceId, HeroGrowthCommand command, CancellationToken token)
        {
            if (command == null || !Guid.TryParseExact(command.requestId, "N", out _))
                throw new ArgumentException("Growth requests require an operation ID.", nameof(command));
            HeroGrowthState result;
            try
            {
                result = await ReadGrowth<HeroGrowthState>(GrowthUri(instanceId), command, token);
            }
            catch (HeroGrowthRejectedException) { throw; }
            catch when (command.action is "specialty" or "imprint" or "imprintUnlock" or "imprintSwitch")
            {
                // Evict cached rosters even if the client leaves before receiving the transaction receipt.
                NotifyGrowthChanged();
                throw;
            }
            NotifyGrowthChanged();
            return result;
        }

        private Uri GrowthUri(string id) => new Uri(endpoint, "/api/inventory/heroes/" + Uri.EscapeDataString(id) + "/growth");

        // address（Uri）为请求地址，command（object）为提交内容或读取时的 null，token（CancellationToken）控制取消。
        // 返回 Task<T>，完成时得到服务端快照，业务拒绝时按操作保留错误码。
        private async Task<T> ReadGrowth<T>(Uri address, object command, CancellationToken token) where T : class
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            try
            {
                using var request = new HttpRequestMessage(command == null ? HttpMethod.Get : HttpMethod.Post, address);
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await getBearer(timeout.Token));
                if (command != null)
                    request.Content = new StringContent(JsonUtility.ToJson(command), Encoding.UTF8, "application/json");
                using var response = await http.SendAsync(request, timeout.Token);
                if (!response.IsSuccessStatusCode)
                {
                    int status = (int)response.StatusCode;
                    if (status >= 400 && status < 500 && status != 408)
                    {
                        string code = null;
                        if (command is ChoiceBoxRequest || command is HeroGrowthCommand { action: "specialty" or "promote" })
                        {
                            string body = await response.Content.ReadAsStringAsync();
                            try { code = JsonUtility.FromJson<HeroGrowthError>(body)?.code; }
                            catch (ArgumentException) { } // A proxy may return a non-JSON error.
                        }
                        throw new HeroGrowthRejectedException(status, code);
                    }
                    throw new IOException("Hero growth service unavailable (" + status + ").");
                }
                string json = await response.Content.ReadAsStringAsync();
                T result;
                try { result = JsonUtility.FromJson<T>(json); }
                catch (ArgumentException ex) { throw new InvalidDataException("Invalid hero growth response.", ex); }
                timeout.Token.ThrowIfCancellationRequested();
                return result ?? throw new InvalidDataException("Missing hero growth response.");
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && !lifetime.IsCancellationRequested)
            {
                throw new IOException("Hero growth request timed out.");
            }
        }
    }
}
