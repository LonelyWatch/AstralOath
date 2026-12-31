using System.Linq;
using UnityEngine;
using TMPro;

namespace AstralOath.Client.BattleScene
{
    public sealed class DungeonWaveArt : ScriptableObject
    {
        public BattleSkillPresentationAsset bossIntro,clearIntro,failIntro;
        public BattleSkillPresentationAsset entryEncounter;
        public TextAsset entryEncounterCfx;
        public Sprite autoSkillOn,autoSkillOff;
        public Sprite[] speedSprites=System.Array.Empty<Sprite>();
        // Configurable presentation calibration from the visible x2 recording;
        // these are project phase settings, not recovered source-engine clocks.
        public float entryIdleSeconds=.5f,entryRunSeconds=2f,entryTitleHoldSeconds=1f,entryTitleFadeSeconds=.5f;
        public GameObject pausePrefab;
        public DungeonStageArt[] stages=System.Array.Empty<DungeonStageArt>();

        // stageId 为 string 实际关卡编号。返回 DungeonStageArt，仅查找背景，未知关卡返回 null。
        public DungeonStageArt ResolveStage(string stageId)
        {
            if (string.IsNullOrEmpty(stageId)) return null;
            var exact = stages.SingleOrDefault(row => row.stageIds?.Contains(stageId) == true);
            const string prefix = "artifact_stone_";
            if (exact != null || !stageId.StartsWith(prefix, System.StringComparison.Ordinal)) return exact;
            // 新副本复用遗迹的八档画面。限定同一行，不能匹配到饰品强化石或其他关卡。
            string background = "accessory_" + stageId.Substring(prefix.Length);
            return stages.SingleOrDefault(row => row.id == "accessory" && row.stageIds?.Contains(background) == true);
        }

        public BattleSkillPresentationAsset runArrow;
        public TextAsset runArrowCfx,runArrowParticles;
        public Texture2D runArrowDot;
        public Sprite bossHealthBase,bossHealthFrame,bossHealthSub;
        public TMP_FontAsset levelFont;
        public Sprite levelTag,topBackdrop,waveSwords,lootIcon,chargeEnd;
        public Sprite skillBanner,counterRule;
        public Sprite mapNow,mapLight,mapDot,mapStart,mapRoad,mapEnd,mapAhead,mapGoal,mapBattle,mapBoss;
        public TMP_FontAsset counterFont;
        public Material counterInk;
        public Sprite healthFill,healthTrail,healthSplit;
        // Indexed by BattleElement, using the ringless cm_icon_pro sprites.
        public Sprite[] bossElements=System.Array.Empty<Sprite>();
        public DungeonSkillCharge[] skillCharges=System.Array.Empty<DungeonSkillCharge>();
        public AudioClip bossWarning,bossEncounter,stageClear,stageFail;
        public AudioClip entryEncounterSound;
        public AudioClip unitDeath;
        public string warningAnimation="uieff_warning_mark",bossAnimation="animation";
        public float bossRevealSeconds=1.3333f;
        public string clearStartAnimation="start_clear",clearLoopAnimation="loop_clear";
        public float sourceScale=2.24f,referenceWidth=2348f,runSeconds=3.2f;
        public Vector2 clearAnchor=new Vector2(.5f,.72f);
        public float clearScale=.7f,clearHoldSeconds=3f;
    }
    [System.Serializable] public sealed class DungeonSkillCharge
    {
        public int turns;
        public Sprite background;
        public Sprite[] fills;
    }
    [System.Serializable] public sealed class DungeonStageArt
    {
        public string id;
        public string[] stageIds;
        public GameObject stagePrefab;
        public bool coverViewport;
        public Rect referenceFrame=new Rect(0,0,1,1);
        public float sourcePixel=.01f;
        public float combatBrightness=1;
        public Vector2 designSize=new Vector2(1280,720);
        public float runDistance=160;
        public Vector2 cameraOffset;
        public DungeonStageLayer[] layers=System.Array.Empty<DungeonStageLayer>();
        public BattleSkillPresentationAsset[] assets=System.Array.Empty<BattleSkillPresentationAsset>();
        public TextAsset sourceLayers;
    }
    [System.Serializable] public sealed class DungeonStageLayer
    {
        public string path,skeletonSource,cfxSource,animation="idle";
        public float speed,timeScale=1,parallax=1,repeatWidth;
        public int sortingOrder;
        public bool loop=true;
    }
}
