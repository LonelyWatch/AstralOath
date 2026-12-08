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

        // Record zero is the opening; every subsequent recorded entry is one accepted operation.
        // Snapshot already points at the accepted operation while its presentation is in flight.
        // Buttons always move relative to that saved operation, never finish it a second time.
        internal bool CanStep(int direction,bool presenting) => ErrorKey==null &&
            (direction==-1 ? next>1 : direction==1 && next<Data.Count && Data.Count>1);

        internal JObject Step(int direction,bool presenting)
        {
            if(!CanStep(direction,presenting))return null;
            if(direction<0)next--;
            else next=Math.Min(Data.Count,Math.Max(2,next+1));
            var snapshot=(JObject)Data.Frames[next-1]["update"]["snapshot"];
            CurrentTurn=(int)snapshot["turnNumber"];
            waiting=false;
            Clock.Start(0);
            Clock.Paused=true;
            return snapshot;
        }
        internal void Fail(){ErrorKey="record.replay.invalid";Clock.Paused=true;}
        public void Dispose()=>Scope.Dispose();
    }
}
