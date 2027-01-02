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
        private readonly ReplayActionTape actions;
        private int next;
        private bool waiting;
        internal int CurrentIndex => next;
        internal int CurrentTurn { get; private set; }
        internal bool ControlsVisible { get; private set; } = true;
        private int idleTurns;
        internal void TouchControls()
        {
            ControlsVisible=true;
            idleTurns=0;
        }
        internal void ToggleControls()
        {
            if(ErrorKey!=null)return;
            ControlsVisible=!ControlsVisible;
            idleTurns=0;
        }
        internal string ErrorKey { get; private set; }
        // data（BattleReplayData）为已核对的事件磁带。构造本地操作游标，无返回值。
        internal ReplayBattleSession(BattleReplayData data)
        {
            Data=data??throw new ArgumentNullException(nameof(data));
            actions=new ReplayActionTape(data);
            CurrentTurn=(int)data.Detail["initial"]["turnNumber"];
            Scope.Add(Clock.Dispose);
        }
        internal JObject Tick(double delta,bool canPresent,bool actorReady)
        {
            if(next>=actions.Count||ErrorKey!=null||!canPresent)return null;
            if(!waiting){Clock.Start(actions.Delay(next));waiting=true;}
            if(!Clock.Tick(delta,next==0||actorReady))return null;
            var update=actions.Update(next++);waiting=false;
            int turn=(int)update["snapshot"]["turnNumber"];
            // Opening state and repeated frames for one turn aren't completed turns.
            if(next>1 && turn>CurrentTurn && ControlsVisible)
            {
                idleTurns+=turn-CurrentTurn;
                if(idleTurns>=2)ControlsVisible=false;
            }
            CurrentTurn=turn;
            return update;
        }

        // 操作 0 是首次出手前的开场。早期的一个存档帧可能包含多次人机操作。
        // Snapshot already points at the accepted operation while its presentation is in flight.
        // Buttons always move relative to that saved operation, never finish it a second time.
        internal bool CanStep(int direction,bool presenting) => ErrorKey==null &&
            (direction==-1 ? next>1 : direction==1 && next<actions.Count && actions.Count>1);

        internal JObject Step(int direction,bool presenting)
        {
            if(!CanStep(direction,presenting))return null;
            if(direction<0)next--;
            else next=Math.Min(actions.Count,Math.Max(2,next+1));
            var snapshot=actions.Snapshot(next-1);
            CurrentTurn=(int)snapshot["turnNumber"];
            waiting=false;
            Clock.Start(0);
            Clock.Paused=true;
            TouchControls();
            return snapshot;
        }
        internal void Fail(){ErrorKey="record.replay.invalid";Clock.Paused=true;TouchControls();}
        public void Dispose()=>Scope.Dispose();
    }
}
