using System;
using System.Threading;
using System.Threading.Tasks;

namespace AstralOath.Client.BattleScene
{
    // Navigation supplies scoped commands. The scene only pauses presentation and requests them;
    // abandoning/restarting never changes authoritative rewards in an animation callback.
    public sealed class DungeonBattleUi
    {
        public string StageTitle { get; }
        public string StageId { get; }
        public string CategoryTitle { get; }
        public Func<CancellationToken,Task> Abandon { get; }
        public Func<CancellationToken,Task> Restart { get; }
        public DungeonBattleUi(string stageTitle,Func<CancellationToken,Task> abandon=null,
            Func<CancellationToken,Task> restart=null,string stageId=null,string categoryTitle=null)
        {StageTitle=stageTitle??"";StageId=stageId;CategoryTitle=categoryTitle??"";Abandon=abandon;Restart=restart;}
    }
}
