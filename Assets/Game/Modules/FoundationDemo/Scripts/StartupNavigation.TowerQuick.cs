using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using UnityEngine;
using UnityEngine.Scripting;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        [Serializable, Preserve] private sealed class QuickReceipt
        {
            public string battleId;
            public int stage, outcome, reward;
            public bool firstClear;
        }

        private async Task QuickTowerBattle(int stage, string[] heroes, CancellationToken ct)
        {
            if (startingTower || BattleOnlineLaunch.IsActive) return;
            startingTower = true;
            try
            {
                await socialBearer(ct);
                var pending = TowerChallengeRequest.Resume(endpoint, api.Player?.id ?? loginPlayerId, stage, heroes, quick: true);
                var body = JsonUtility.ToJson(new ChallengeInput { requestId = pending.Id, heroInstanceIds = heroes });
                QuickReceipt receipt;
                try
                {
                    receipt = await ReadFeature<QuickReceipt>("/api/arena/tower/stages/"+stage+"/quick", body, ct);
                }
                catch (IOException error) when (TowerChallengeRequest.IsRejected(error.Message))
                {
                    pending.Complete();
                    throw;
                }
                if (string.IsNullOrEmpty(receipt.battleId) || receipt.stage != stage || receipt.outcome < 1 || receipt.outcome > 3)
                    throw new InvalidDataException("Invalid quick battle receipt.");
                pending.Complete();
                ct.ThrowIfCancellationRequested();
                string title = locale.Resolve(receipt.outcome == 1 ? "tower.quick_victory" :
                    receipt.outcome == 2 ? "tower.quick_defeat" : "tower.quick_draw");
                string message = string.Format(locale.Resolve(receipt.firstClear ? "tower.quick_reward" : "tower.quick_result"),
                    receipt.stage, receipt.reward);
                await OpenTower(token);
                await ShowFeatureNoticeAsync(title, message, token);
            }
            finally { startingTower = false; }
        }
    }
}
