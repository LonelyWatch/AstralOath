using System;

namespace AstralOath.Client.BattleScene
{
    // Per-playback owner; only recorded decision waiting is sped up, not combat rules or Unity time.
    public sealed class ReplayClock : IDisposable
    {
        public bool Paused { get; set; }
        public double RemainingSeconds { get; private set; }
        private double speed = 1;
        private bool disposed;
        public double Speed
        {
            get => speed;
            set { if(value != 1 && value != 2 && value != 4)throw new ArgumentOutOfRangeException(nameof(value));speed=value; }
        }
        public void Start(long milliseconds)
        {
            if(disposed)throw new ObjectDisposedException(nameof(ReplayClock));
            if(milliseconds<0)throw new ArgumentOutOfRangeException(nameof(milliseconds));
            RemainingSeconds=milliseconds/1000d;
        }
        public bool Tick(double seconds,bool presentationReady)
        {
            if(double.IsNaN(seconds)||double.IsInfinity(seconds)||seconds<0)throw new ArgumentOutOfRangeException(nameof(seconds));
            if(disposed||Paused||!presentationReady)return false;
            RemainingSeconds=Math.Max(0,RemainingSeconds-seconds*speed);
            return RemainingSeconds<=0;
        }
        public void Dispose(){disposed=true;RemainingSeconds=0;}
    }
}
