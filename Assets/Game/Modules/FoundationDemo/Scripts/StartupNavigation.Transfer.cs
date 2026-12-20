using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Mail;
using UnityEngine;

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
                var effects=await assets.LoadAsync<GameObject>(MailWindow.Address,scope);
                scope.Token.ThrowIfCancellationRequested();
                AttachRewardIntro(data,effects.GetComponent<BindingMap>());
                data.CompactRow=true;
                new RewardNoticeBinder(result).Open(scope,data,()=>completed.TrySetResult(true));
            });
            await completed.Task;
        }

        internal static void AttachRewardIntro(RewardNoticeBinder.Presentation data,BindingMap source)
        {
            if(!data.ItemTooltip)data.ItemTooltip=source.Require<GameObject>("tooltip").GetComponentInChildren<BindingMap>(true);
            data.PlayIntro=(opening,map)=>MailRewardEffects.Present(source,map,opening);
        }
    }
}
