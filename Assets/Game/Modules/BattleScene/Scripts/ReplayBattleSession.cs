using System;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;

namespace AstralOath.Client.BattleScene
{
    internal sealed class ReplayBattleSession : IDisposable
    {
        internal readonly BindingScope Scope=new BindingScope(default);
        internal readonly BattleReplayData Data;
        internal readonly ReplayClock Clock=new ReplayClock();
        private int next;
        private bool waiting;
        internal int CurrentIndex => next;
        internal int CurrentTurn { get; private set; }
        internal string ErrorKey { get; private set; }
        internal ReplayBattleSession(BattleReplayData data){Data=data??throw new ArgumentNullException(nameof(data));CurrentTurn=(int)data.Detail["initial"]["turnNumber"];Scope.Add(Clock.Dispose);}
        internal JObject Tick(double delta,bool canPresent,bool actorReady)
        {
            if(next>=Data.Count||ErrorKey!=null||!canPresent)return null;
            if(!waiting){Clock.Start((long)Data.Frames[next]["decisionMilliseconds"]);waiting=true;}
            if(!Clock.Tick(delta,next==0||actorReady))return null;
            var frame=Data.Frames[next++];waiting=false;
            CurrentTurn=(int)frame["update"]["snapshot"]["turnNumber"];
            return (JObject)frame["update"];
        }
        internal void Fail(){ErrorKey="record.replay.invalid";Clock.Paused=true;}
        public void Dispose()=>Scope.Dispose();
    }
}
