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
        private bool skipDecision;
        internal int CurrentIndex => next;
        internal int CurrentTurn { get; private set; }
        internal string ErrorKey { get; private set; }
        internal ReplayBattleSession(BattleReplayData data){Data=data??throw new ArgumentNullException(nameof(data));CurrentTurn=(int)data.Detail["initial"]["turnNumber"];Scope.Add(Clock.Dispose);}
        internal JObject Tick(double delta,bool canPresent,bool actorReady)
        {
            if(next>=Data.Count||ErrorKey!=null||!canPresent)return null;
            if(!waiting){Clock.Start(skipDecision?0:(long)Data.Frames[next]["decisionMilliseconds"]);waiting=true;}
            if(!Clock.Tick(delta,next==0||actorReady||skipDecision))return null;
            var frame=Data.Frames[next++];waiting=false;skipDecision=false;
            CurrentTurn=(int)frame["update"]["snapshot"]["turnNumber"];
            return (JObject)frame["update"];
        }

        // Record zero is the opening; every subsequent recorded entry is one accepted operation.
        internal bool CanStep(int direction,bool presenting) => ErrorKey==null &&
            (direction<0 ? next>1 : (presenting && next>1 || next<Data.Count) && Data.Count>1);

        internal JObject Step(int direction,bool presenting)
        {
            if(!CanStep(direction,presenting))return null;
            if(direction<0)next--;
            else if(!presenting||next<=1)next=Math.Min(Data.Count,Math.Max(2,next+1));
            var snapshot=(JObject)Data.Frames[next-1]["update"]["snapshot"];
            CurrentTurn=(int)snapshot["turnNumber"];
            waiting=false;
            skipDecision=direction>0&&presenting&&!Clock.Paused;
            Clock.Start(0);
            return snapshot;
        }
        internal void Fail(){ErrorKey="record.replay.invalid";Clock.Paused=true;}
        public void Dispose()=>Scope.Dispose();
    }
}
