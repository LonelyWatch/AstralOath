using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    // A normal View/Binder pair over one reusable prefab. No business component is serialized.
    internal sealed class DungeonPauseBinder : IDisposable
    {
        readonly BindingScope scope=new BindingScope(CancellationToken.None);
        readonly DungeonPause view;
        readonly Action<bool> pause;
        readonly DungeonBattleUi context;
        readonly WindowCoordinator windows;
        readonly Func<string,string> label;
        BattleOnlineSession tower;
        BattleOnlineTransitionAssets.Copy towerCopy;
        bool commanding;
        internal bool IsOpen=>view.Root && view.Root.activeSelf;
        internal bool TowerDisconnected => tower?.Terminated == true;
        internal DungeonPauseBinder(Transform parent,GameObject prefab,Func<string,string> label,
            Action<bool> pause,DungeonBattleUi context)
        {
            if(!prefab)throw new InvalidOperationException("The dungeon pause prefab is missing.");
            this.pause=pause??throw new ArgumentNullException(nameof(pause));this.context=context;this.label=label;
            windows=new WindowCoordinator(scope.Token);windows.ShowPageAsync(_=>Task.CompletedTask).GetAwaiter().GetResult();
            var root=UnityEngine.Object.Instantiate(prefab,parent,false);root.name="DungeonPause";
            var owner=parent.GetComponentInParent<Canvas>();var overlay=root.GetComponent<Canvas>();overlay.worldCamera=owner.worldCamera;overlay.sortingLayerID=owner.sortingLayerID;
            // 跑动开场中只有顶栏可交互，暂停页也要独立于隐藏战场的透明度和射线开关。
            if(!root.TryGetComponent<CanvasGroup>(out var group))group=root.AddComponent<CanvasGroup>();
            group.ignoreParentGroups=true;
            view=new DungeonPause(root);view.Title.text=label("battle.dungeon.pause.title");
            Caption(view.Abandon,label("battle.dungeon.pause.abandon"));Caption(view.Restart,label("battle.dungeon.pause.restart"));
            Caption(view.Settings,label("battle.dungeon.pause.settings"));Caption(view.Resume,label("battle.dungeon.pause.resume"));
            Caption(view.Close,label("battle.dungeon.pause.close"));
            view.Settings.interactable=false;
            // GameButton 在异步点击结束时恢复绑定瞬间的状态。先注册，再按当前模式启用，
            // 避免以空副本上下文初始化的竞技场按钮在第一次取消后被永久置灰。
            view.Abandon.BindBack(scope,()=>{Confirm(false);return Task.CompletedTask;});
            view.Restart.BindBack(scope,()=>{Confirm(true);return Task.CompletedTask;});
            view.Abandon.interactable=context?.Abandon!=null;view.Restart.interactable=context?.Restart!=null;
            view.Resume.BindBack(scope,()=>{Hide();return Task.CompletedTask;});
            view.Close.BindBack(scope,()=>{if(!commanding&&!windows.TryCloseOverlay())Hide();return Task.CompletedTask;});
            view.Hide();
        }
        // session 为实战闯关会话，copy 提供退出与失败说明。仅调整本次创建的实例，副本和战斗记录保持原布局。返回 void。
        internal void ConfigureTower(BattleOnlineSession session, BattleOnlineTransitionAssets.Copy copy)
        {
            tower = session;
            towerCopy = copy;
            view.UseTowerLayout();
            Caption(view.Abandon, copy.towerExit);
            view.Abandon.interactable = true;
        }
        static void Caption(GameButton button,string value)=>button.GetComponentInChildren<TMP_Text>(true).text=value;
        // 暂停本局表现，重新启用已隐藏的闯关画布，避免头部 HUD 漏出或抢占点击。无参数和返回值。
        internal void Show()
        {
            if(commanding)return;
            pause(true);
            view.Show();
            view.Root.transform.SetAsLastSibling();
            view.RaiseOverlay();
        }
        internal void Hide(){if(commanding)return;windows.TryCloseOverlay();view.Hide();pause(false);}
        // restart 为 true 时仅允许副本重新挑战。闯关的“退出对局”必须先明确失败及资源影响。返回 void。
        void Confirm(bool restart)
        {
            var command=restart?context?.Restart:context?.Abandon;
            if(commanding || (command==null && (tower==null || restart)))return;
            windows.ShowOverlay("DungeonConfirm",layer=>
            {
                var map=view.Confirmation;var panel=view.Title.transform.parent.gameObject;panel.SetActive(false);map.gameObject.SetActive(true);
                map.Require<GameText>("title").text=towerCopy?.towerConfirmExit??label(restart?"battle.dungeon.pause.confirm_restart":"battle.dungeon.pause.confirm_abandon");
                map.Require<GameText>("body").text=towerCopy?.towerExitDetail??label(restart?"battle.dungeon.pause.restart_detail":"battle.dungeon.pause.abandon_detail");
                map.Require<GameText>("cancelLabel").text=label("battle.dungeon.pause.no");map.Require<GameText>("confirmLabel").text=label("battle.dungeon.pause.yes");
                layer.Add(()=>{if(panel)panel.SetActive(true);if(map)map.gameObject.SetActive(false);});
                map.Require<GameButton>("cancel").Bind(layer,_=>{if(!commanding)windows.CloseOverlay("DungeonConfirm");return Task.CompletedTask;});
                map.Require<GameButton>("confirm").Bind(layer,ct=>Command(command,ct));
            });
        }
        // command 为副本操作，闯关由会话提交投降。token 跟随确认弹板，返回本次操作与场景退出任务。
        async Task Command(Func<CancellationToken,Task> command,CancellationToken token)
        {
            if(commanding)return;
            commanding=true;
            var cancel=view.Confirmation.Require<GameButton>("cancel");
            cancel.SetAvailability(true,pending:true);
            try
            {
                if (tower == null) { await command(token); return; }
                bool surrendered;
                try { surrendered = await tower.SurrenderTowerAsync(token); }
                catch (Exception error) when (error is HttpRequestException or IOException or InvalidDataException or
                    JsonException or OperationCanceledException)
                {
                    if (!token.IsCancellationRequested)
                        view.Confirmation.Require<GameText>("body").text = towerCopy.towerExitRetry;
                    return;
                }
                token.ThrowIfCancellationRequested();
                if (surrendered) { await BattleOnlineLaunch.ExitAsync(); return; }
            }
            finally
            {
                commanding=false;
                if(cancel)cancel.SetAvailability(true,pending:false);
            }
            // 服务端已按最后一条出招结算。恢复读取对局事件，展示真实的胜负与结算。
            Hide();
        }
        public void Dispose(){windows.Dispose();scope.Dispose();if(view.Root){view.Root.SetActive(false);UnityEngine.Object.Destroy(view.Root);}}
    }
}
