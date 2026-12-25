using System.Collections.Generic;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using UnityEngine;

namespace AstralOath.Client.Summon
{
    public sealed partial class SummonWindowBinder
    {
        /// <summary>参数 scope 为背包子窗口生命周期，grant 为已兑换的券或自选箱回执，isNew 表示首次获得。
        /// 返回 Task，演出结束或跳过时完成。仅展示奖励，不提交抽卡、写入保底或历史。</summary>
        public Task PlayTicketAsync(BindingScope scope, ChoiceBoxReceipt grant, bool isNew)
        {
            BindTicketReveal(scope);
            return PlayGrantAsync(grant, isNew);
        }

        /// <summary>参数 scope 为本次窗口生命周期，reveal 表示是否需要召唤演出。返回 void，共享召唤界面与播放控制，关闭后恢复原层级。</summary>
        private void BindTicketReveal(BindingScope scope, bool reveal = true)
        {
            scope.Token.ThrowIfCancellationRequested();
            screen = scope;
            images = new HeroArtImages(characterArt, scope);
            var root = view.Root.transform;
            int previous = root.GetSiblingIndex();
            root.SetAsLastSibling();
            scope.Add(() =>
            {
                if (!root) return;
                view.Hide();
                root.SetSiblingIndex(previous);
            });
            view.Show();
            if (reveal) view.BindCardLayout(scope);
            var pages = new List<GameObject> { view.Panel("mainPage"), view.Panel("resultPanel"), view.Panel("revealPanel") };
            if (groupLayer) pages.Add(groupLayer);
            layers = new UIPageLayers(pages,
                new[] { view.Panel("confirmPanel"), view.Panel("infoPanel"), view.Panel("wishPanel"), view.Panel("storagePanel"), view.Panel("settingsPanel") });
            if (reveal) BindReveal(scope);
        }

        /// <summary>参数 grant 为已发放的奖励，isNew 为首次获得标志。返回 Task，等待通用召唤演出完成。</summary>
        private Task PlayGrantAsync(ChoiceBoxReceipt grant, bool isNew) =>
            PlayRewardsAsync(new[] { new SummonReward
            {
                position = 1, kind = grant.kind, templateId = grant.templateId, stars = grant.stars, isNew = isNew
            } }, screen.Token);
    }
}
