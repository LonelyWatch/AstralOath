using System;
using System.Globalization;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    internal sealed class ReplayBarBinder
    {
        internal ReplayBarBinder(Transform parent,GameObject prefab,ReplayBattleSession replay,Func<string,string> label,Action<bool> pause,
            Func<int,bool> canStep,Action<int> step)
        {
            var root=UnityEngine.Object.Instantiate(prefab,parent,false);root.name="ReplayBar";
            var view=ReplayBar.ForInstance(root);var m=view.Map;var scope=replay.Scope;
            var canvas=root.AddComponent<Canvas>();canvas.overrideSorting=true;
            var owner=parent.GetComponentInParent<Canvas>();
            if(owner){canvas.sortingLayerID=owner.sortingLayerID;canvas.worldCamera=owner.worldCamera;}
            canvas.sortingOrder=31005;
            root.AddComponent<GraphicRaycaster>();
            scope.Add(()=>{if(root){root.SetActive(false);UnityEngine.Object.Destroy(root);}});
            var previous=m.Require<GameButton>("previous");var next=m.Require<GameButton>("next");
            previous.Bind(scope,_=>{step(-1);Paint();return Task.CompletedTask;},()=>canStep(-1));
            next.Bind(scope,_=>{step(1);Paint();return Task.CompletedTask;},()=>canStep(1));
            m.Require<GameButton>("pause").Bind(scope,_=>{replay.Clock.Paused=!replay.Clock.Paused;pause(replay.Clock.Paused);Paint();return Task.CompletedTask;});
            m.Require<GameButton>("speed").Bind(scope,_=>{replay.Clock.Speed=replay.Clock.Speed==4?1:replay.Clock.Speed*2;Paint();return Task.CompletedTask;});
            m.Require<GameButton>("exit").BindBack(scope,BattleOnlineLaunch.ExitAsync);
            Canvas.willRenderCanvases+=Paint;scope.Add(()=>Canvas.willRenderCanvases-=Paint);view.Show();Paint();
            void Paint()
            {
                if(!root)return;
                previous.interactable=canStep(-1);next.interactable=canStep(1);
                m.Require<GameText>("progress").text=replay.ErrorKey!=null?label(replay.ErrorKey):string.Format(CultureInfo.InvariantCulture,label("record.replay.progress"),
                    (string)replay.Data.Detail["record"]["number"],replay.CurrentTurn,Math.Max(0,replay.CurrentIndex-1),replay.Data.Count-1);
                m.Require<GameText>("pauseLabel").text=label(replay.Clock.Paused?"record.resume":"record.pause");
                m.Require<GameText>("speedLabel").text=string.Format(CultureInfo.InvariantCulture,label("record.waitSpeed"),replay.Clock.Speed);
                m.Require<GameText>("exitLabel").text=label("record.exit");
                m.Require<GameObject>("pauseIcon").SetActive(!replay.Clock.Paused);
                m.Require<GameObject>("playIcon").SetActive(replay.Clock.Paused);
            }
        }
    }
}
