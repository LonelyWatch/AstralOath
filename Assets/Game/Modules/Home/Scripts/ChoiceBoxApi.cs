using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.Scripting;

namespace AstralOath.Client.Home
{
    [Serializable, Preserve] public sealed class ChoiceBoxOptions
    {
        public string itemId, kind;
        public int quantity;
        public string[] templateIds;
        public double[] probabilities;
        public int[] stars;
    }

    [Serializable, Preserve] public sealed class ChoiceBoxRequest
    {
        public string requestId, templateId;
    }

    [Serializable, Preserve] public sealed class ChoiceBoxReceipt
    {
        public string requestId, itemId, kind, templateId;
        public int stars;
    }

    public sealed partial class HeroInventoryApi
    {
        public const string MoonlightChoiceBook = "moonlight_hero_choice";

        // 参数 itemId 是当前背包物品编号。返回 bool，商店券及梅露铃签到券均由服务端随机决定结果。
        internal static bool IsTicket(string itemId) =>
            itemId is "heroTicket45" or "heroTicket5" or "artifactTicket5" or "sp_herobox_3" or "sp_artibox_3";

        private Uri ChoiceUri(string itemId)
        {
            if (!IsTicket(itemId) && itemId != MoonlightChoiceBook && itemId != "rookie_hero_choice" && itemId != "rookie_artifact_choice")
                throw new ArgumentException("Unknown choice item.", nameof(itemId));
            return new Uri(endpoint, "/api/inventory/choices/" + itemId);
        }

        public Task<ChoiceBoxOptions> FetchChoicesAsync(string itemId, CancellationToken token) =>
            ReadGrowth<ChoiceBoxOptions>(ChoiceUri(itemId), null, token);

        // A retry must keep both the original operation ID and the selected template.
        public async Task<ChoiceBoxReceipt> RedeemChoiceAsync(string itemId, ChoiceBoxRequest request, CancellationToken token)
        {
            var address = ChoiceUri(itemId);
            if (request == null || !Guid.TryParseExact(request.requestId, "N", out var id) || id == Guid.Empty ||
                IsTicket(itemId) != (request.templateId == "random") ||
                string.IsNullOrWhiteSpace(request.templateId) || request.templateId.Length > 24)
                throw new ArgumentException("Invalid choice request.", nameof(request));
            token.ThrowIfCancellationRequested();
            ChoiceBoxReceipt receipt;
            try { receipt = await ReadGrowth<ChoiceBoxReceipt>(address, request, token); }
            catch (HeroGrowthRejectedException) { throw; }
            catch
            {
                NotifyGrowthChanged();
                throw;
            }
            NotifyGrowthChanged();
            return receipt;
        }
    }
}
