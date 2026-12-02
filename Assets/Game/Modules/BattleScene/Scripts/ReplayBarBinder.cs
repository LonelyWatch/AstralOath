using System;
using System.Globalization;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    internal sealed class ReplayBarBinder
    {
        internal ReplayBarBinder(Transform parent,GameObject prefab,ReplayBattleSession replay,Func<string,string> label,Action<bool> pause)
        {
            var root=UnityEngine.Object.Instantiate(prefab,parent,false);root.name="ReplayBar";
            var view=ReplayBar.ForInstance(root);var m=view.Map;var scope=replay.Scope;
            scope.Add(()=>{if(root){root.SetActive(false);UnityEngine.Object.Destroy(root);}});
            m.Require<GameButton>("pause").Bind(scope,_=>{replay.Clock.Paused=!replay.Clock.Paused;pause(replay.Clock.Paused);Paint();return Task.CompletedTask;});
            m.Require<GameButton>("speed").Bind(scope,_=>{replay.Clock.Speed=replay.Clock.Speed==4?1:replay.Clock.Speed*2;Paint();return Task.CompletedTask;});
            m.Require<GameButton>("exit").BindBack(scope,BattleOnlineLaunch.ExitAsync);
            Canvas.willRenderCanvases+=Paint;scope.Add(()=>Canvas.willRenderCanvases-=Paint);view.Show();Paint();
            void Paint()
            {
                if(!root)return;
                m.Require<GameText>("progress").text=replay.ErrorKey!=null?label(replay.ErrorKey):string.Format(CultureInfo.InvariantCulture,label("record.replay.progress"),
                    (string)replay.Data.Detail["record"]["number"],replay.CurrentTurn,replay.CurrentIndex,replay.Data.Count);
                m.Require<GameText>("pauseLabel").text=label(replay.Clock.Paused?"record.resume":"record.pause");
                m.Require<GameText>("speedLabel").text=string.Format(CultureInfo.InvariantCulture,label("record.waitSpeed"),replay.Clock.Speed);
                m.Require<GameText>("exitLabel").text=label("record.exit");
                m.Require<GameObject>("pauseIcon").SetActive(!replay.Clock.Paused);
                m.Require<GameObject>("playIcon").SetActive(replay.Clock.Paused);
            }
        }
    }
}
