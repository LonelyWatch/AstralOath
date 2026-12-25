using AstralOath.Client.Common;
using System;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Scripting;

namespace AstralOath.Client.BattleScene
{
    // Loaded from the active Foundation bundle after its hot-update scripts have been loaded.
    public sealed class BattleOnlineTransitionAssets : ScriptableObject
    {
        public const string Address = "battle/online-transition";
        public void PlayResultSound(GameObject root,bool victory,BindingScope owner)
        {
            if(!root)throw new ArgumentNullException(nameof(root));
            var clip=victory?resultVictory:resultDefeat;
            if(!clip){Debug.LogWarning("Battle result audio is unavailable.");return;}
            var source=root.GetComponent<AudioSource>();
            if(!source)source=root.AddComponent<AudioSource>();
            source.playOnAwake=false;source.spatialBlend=0;
            ScopedUiAudio.For(owner, AudioBus.Battle).Play(source,clip);
        }
        [SerializeField] internal BattleHudPreview.SpineEffect[] skeletons;
        [SerializeField] internal AudioClip doorClose, doorOpen, soulBurnRelease;
        [SerializeField] internal TextAsset closeCfx, openCfx, ignitionCfx;
        [SerializeField] internal TextAsset[] particles;
        [SerializeField] internal Texture2D[] textures;
        [SerializeField] internal Sprite arenaBackdrop;
        [SerializeField] internal Sprite mockBackdrop;
        [SerializeField] internal Rect mockBackdropFrame;
        [SerializeField] internal TextAsset zhHans;
        [SerializeField] internal GameObject frenzyPrefab;
        [SerializeField] internal Sprite[] hudSprites;
        [SerializeField] internal TextAsset hudScoreLayout;
        [SerializeField] internal TMP_FontAsset hudScoreFont;
        [SerializeField] internal BattleHudPreview.SpineEffect arrivalWarning, arrivalDust;
        [SerializeField] internal GameObject resultPrefab;
        [SerializeField] internal GameObject mockResultPrefab;
        [SerializeField] internal Sprite[] resultStatIcons, resultKills;
        [SerializeField] internal AudioClip resultVictory, resultDefeat;
        [SerializeField] internal BattleHudPreview.SpineEffect resultEmblem;

        [Serializable, Preserve]
        internal sealed class Copy
        {
            public string arenaTitle, arenaMode, reconnecting, connectionEnded;
            public string towerExit, towerConfirmExit, towerExitDetail, towerExitRetry;
            public string yourTurn, opponentTurn, observerTurn, localPlayer, opponentPlayer;
            public string clockUnavailable;
            public string invalidCommand, skillOnCooldown, presentationPending;
            public string resultDetails, resultConfirm, resultClose, resultDraw, resultAll, resultAmounts, resultSupport, resultMvp, resultKillCount;
            public string resultWinner;
            public string frenzyStage, frenzyNext, frenzyMaximum, frenzyIncrease, frenzyDecrease;
            public string frenzyAttack, frenzyEffectiveness, frenzyHealth, frenzyHealing, frenzyBarrier, frenzyDescription;

            internal static Copy Load(TextAsset text)
            {
                var result = text ? JsonUtility.FromJson<Copy>(text.text) : null;
                if (result == null || string.IsNullOrWhiteSpace(result.arenaTitle) ||
                    string.IsNullOrWhiteSpace(result.reconnecting) || string.IsNullOrWhiteSpace(result.connectionEnded) ||
                    string.IsNullOrWhiteSpace(result.arenaMode) || string.IsNullOrWhiteSpace(result.yourTurn) ||
                    string.IsNullOrWhiteSpace(result.opponentTurn) || string.IsNullOrWhiteSpace(result.localPlayer) ||
                    string.IsNullOrWhiteSpace(result.opponentPlayer) || string.IsNullOrWhiteSpace(result.clockUnavailable))
                    throw new InvalidOperationException("Online battle localization resources are incomplete.");
                return result;
            }
        }

        internal static async Task<BattleOnlineTransitionAssets> LoadAsync(IAssetService assets, BindingScope scope, bool requireDecisionClock = true)
        {
            var asset = await assets.LoadAsync<BattleOnlineTransitionAssets>(Address, scope);
            if (!asset || asset.skeletons == null || asset.skeletons.Length == 0 ||
                asset.skeletons.Any(IsIncomplete) ||
                asset.skeletons.Select(item => SourceAssetKey.Of(item.page)).Distinct(StringComparer.Ordinal).Count() != asset.skeletons.Length ||
                !asset.closeCfx || !asset.openCfx || !asset.ignitionCfx || !asset.doorClose || !asset.doorOpen || !asset.soulBurnRelease ||
                !asset.arenaBackdrop || !asset.zhHans ||
                (requireDecisionClock && (!asset.hudScoreLayout || !asset.hudScoreFont)) ||
                asset.hudSprites == null || asset.hudSprites.Length == 0 || asset.hudSprites.Any(item => !item) ||
                IsIncomplete(asset.arrivalWarning) || IsIncomplete(asset.arrivalDust) ||
                !asset.resultPrefab || IsIncomplete(asset.resultEmblem) || !asset.resultVictory || !asset.resultDefeat ||
                asset.particles == null || asset.particles.Any(item => !item) ||
                asset.textures == null || asset.textures.Any(item => !item))
                throw new InvalidOperationException("Online battle transition resources are incomplete.");
            return asset;
        }

        private static bool IsIncomplete(BattleHudPreview.SpineEffect effect)
            => effect == null || !effect.skeleton || !effect.atlas || !effect.page;
    }
}
