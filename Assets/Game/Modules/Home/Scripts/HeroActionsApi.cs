using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.Scripting;

namespace AstralOath.Client.Home
{
    [Serializable, Preserve]
    internal sealed class HeroActionRequest
    {
        public string requestId = Guid.NewGuid().ToString("N");
        public string kind;
        public bool enabled;
        public string[] instanceIds;
    }

    [Serializable, Preserve]
    internal sealed class HeroActionResult
    {
        public string requestId;
        public HeroGrowthItem[] rewards;
    }

    public sealed partial class HeroInventoryApi
    {
        internal async Task<HeroActionResult> SendHeroAction(HeroActionRequest action, CancellationToken token)
        {
            var uri = new Uri(endpoint, "/api/inventory/heroes/actions");
            try
            {
                for(int attempt=0;;attempt++)
                {
                    try
                    {
                        var receipt = await ReadGrowth<HeroActionResult>(uri,action,token);
                        if (receipt.requestId != action.requestId || receipt.rewards == null)
                            throw new InvalidDataException("Unexpected hero operation receipt.");
                        return receipt;
                    }
                    catch (HeroGrowthRejectedException) { throw; }
                    catch (Exception e) when(attempt==0 && !token.IsCancellationRequested &&
                        (e is IOException || e is System.Net.Http.HttpRequestException))
                    {
                        // A lost receipt is retried with the same ID and the original selection.
                    }
                }
            }
            finally { NotifyGrowthChanged(); }
        }
    }
}
