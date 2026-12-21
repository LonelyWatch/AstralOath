using System;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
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
        bool commanding;
        internal bool IsOpen=>view.Root && view.Root.activeSelf;
        internal DungeonPauseBinder(Transform parent,GameObject prefab,Func<string,string> label,
            Action<bool> pause,DungeonBattleUi context)
        {
            if(!prefab)throw new InvalidOperationException("The dungeon pause prefab is missing.");
            this.pause=pause??throw new ArgumentNullException(nameof(pause));this.context=context;this.label=label;
            windows=new WindowCoordinator(scope.Token);windows.ShowPageAsync(_=>Task.CompletedTask).GetAwaiter().GetResult();
            var root=UnityEngine.Object.Instantiate(prefab,parent,false);root.name="DungeonPause";
            var owner=parent.GetComponentInParent<Canvas>();var overlay=root.GetComponent<Canvas>();overlay.worldCamera=owner.worldCamera;overlay.sortingLayerID=owner.sortingLayerID;
            view=new DungeonPause(root);view.Title.text=label("battle.dungeon.pause.title");
            Caption(view.Abandon,label("battle.dungeon.pause.abandon"));Caption(view.Restart,label("battle.dungeon.pause.restart"));
            Caption(view.Settings,label("battle.dungeon.pause.settings"));Caption(view.Resume,label("battle.dungeon.pause.resume"));
            Caption(view.Close,label("battle.dungeon.pause.close"));
            view.Settings.interactable=false;
            view.Abandon.interactable=context?.Abandon!=null;view.Restart.interactable=context?.Restart!=null;
            view.Abandon.BindBack(scope,()=>{Confirm(false);return Task.CompletedTask;});
            view.Restart.BindBack(scope,()=>{Confirm(true);return Task.CompletedTask;});
            view.Resume.BindBack(scope,()=>{Hide();return Task.CompletedTask;});
            view.Close.BindBack(scope,()=>{if(!commanding&&!windows.TryCloseOverlay())Hide();return Task.CompletedTask;});
            view.Hide();
        }
        static void Caption(GameButton button,string value)=>button.GetComponentInChildren<TMP_Text>(true).text=value;
        internal void Show(){if(commanding)return;pause(true);view.Show();view.Root.transform.SetAsLastSibling();}
        internal void Hide(){if(commanding)return;windows.TryCloseOverlay();view.Hide();pause(false);}
        void Confirm(bool restart)
        {
            var command=restart?context?.Restart:context?.Abandon;if(command==null||commanding)return;
            windows.ShowOverlay("DungeonConfirm",layer=>
            {
                var map=view.Confirmation;var panel=view.Title.transform.parent.gameObject;panel.SetActive(false);map.gameObject.SetActive(true);
                map.Require<GameText>("title").text=label(restart?"battle.dungeon.pause.confirm_restart":"battle.dungeon.pause.confirm_abandon");
                map.Require<GameText>("body").text=label(restart?"battle.dungeon.pause.restart_detail":"battle.dungeon.pause.abandon_detail");
                map.Require<GameText>("cancelLabel").text=label("battle.dungeon.pause.no");map.Require<GameText>("confirmLabel").text=label("battle.dungeon.pause.yes");
                layer.Add(()=>{if(panel)panel.SetActive(true);if(map)map.gameObject.SetActive(false);});
                map.Require<GameButton>("cancel").Bind(layer,_=>{if(!commanding)windows.CloseOverlay("DungeonConfirm");return Task.CompletedTask;});
                map.Require<GameButton>("confirm").Bind(layer,ct=>Command(command,ct));
            });
        }
        async Task Command(Func<CancellationToken,Task> command,CancellationToken token)
        {
            if(command==null||commanding)return;
            commanding=true;
            var cancel=view.Confirmation.Require<GameButton>("cancel");
            cancel.SetAvailability(true,pending:true);
            try{await command(token);}
            finally
            {
                commanding=false;
                if(cancel)cancel.SetAvailability(true,pending:false);
            }
        }
        public void Dispose(){windows.Dispose();scope.Dispose();if(view.Root){view.Root.SetActive(false);UnityEngine.Object.Destroy(view.Root);}}
    }
}
