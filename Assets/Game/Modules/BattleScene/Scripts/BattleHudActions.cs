using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    // 单场导航由入口传入，关闭窗口后任务结束。录像和观战不借用可操作战斗的入口。
    public sealed class BattleHudActions
    {
        public Func<Transform, CancellationToken, Task> Chat { get; set; }
        public Func<Transform, CancellationToken, Task> Help { get; set; }
        public Func<Task> Return { get; set; }
    }
}
