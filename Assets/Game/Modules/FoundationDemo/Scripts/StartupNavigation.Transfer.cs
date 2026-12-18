using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        private async Task ShowTransferReward(RewardNoticeBinder.Presentation data,CancellationToken owner)
        {
            var completed=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var panel=new SocialPanel(parent,225,owner,fadePortal:false);
            using var cancellation=owner.Register(()=>completed.TrySetCanceled());
            await panel.OpenAsync(async scope=>
            {
                var result=await panel.CreateViewAsync<RewardNotice>(views,assets,scope);
                scope.Token.ThrowIfCancellationRequested();
                data.CompactRow=true;
                new RewardNoticeBinder(result).Open(scope,data,()=>completed.TrySetResult(true));
            });
            await completed.Task;
        }
    }
}
