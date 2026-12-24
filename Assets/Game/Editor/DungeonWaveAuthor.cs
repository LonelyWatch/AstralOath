#if UNITY_EDITOR
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using AstralOath.Client.BattleScene;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    // Deliberately does not save a scene or a prefab; the coordinator binds the single scene field.
    public static class DungeonWaveAuthor
    {
        const string Root="Assets/Game/Modules/BattleScene/";
        public const string Asset=Root+"Configs/DungeonWaveArt.asset";
        [MenuItem("AstralOath/Author/Dungeon Wave Art")]
        public static void Generate()
        {
            T Load<T>(string path)where T:Object=>NameAssetDb.LoadAssetAtPath<T>(path)??throw new InvalidDataException("Missing dungeon wave dependency: "+path);
            T Author<T>(string path)where T:ScriptableObject
            {
                var value=NameAssetDb.LoadAssetAtPath<T>(path);
                if(value)return value;
                value=ScriptableObject.CreateInstance<T>();AssetDatabase.CreateAsset(value,AssetNamePaths.ResolveAsset(path));return value;
            }
            var source=new BattleSkillPresentationAsset();
            source.source="effect/uieff_boss_encounter.scsp";
            source.document=Load<TextAsset>(Root+"Res/DungeonWaves/BossIntroSpine.json");
            source.atlas=Load<TextAsset>(Root+"Res/DungeonWaves/BossIntroAtlas.txt");
            source.pageNames=new[]{"uieff_boss_encounter.sct"};
            source.pages=new[]{Load<Texture2D>(Root+"Res/DungeonWaves/BossIntroPage.png")};
            source.premultipliedAlpha=true;source.scale=1;
            var art=Author<DungeonWaveArt>(Asset);art.bossIntro=source;
            art.pausePrefab=DungeonPauseAuthor.Generate();
            art.stages=DungeonStageAuthor.Build().Concat(DungeonBgAuthor.BuildStages()).ToArray();
            var stageIds=art.stages.SelectMany(stage=>stage.stageIds).ToArray();
            if(stageIds.Distinct(System.StringComparer.Ordinal).Count()!=stageIds.Length)
                throw new InvalidDataException("A dungeon may have only one fixed stage background.");
            art.clearIntro=new BattleSkillPresentationAsset
            {
                source="effect/uieff_stageclear.scsp",
                document=Load<TextAsset>(Root+"Res/DungeonWaves/ClearIntroSpine.json"),
                atlas=Load<TextAsset>(Root+"Res/DungeonWaves/ClearIntroAtlas.txt"),
                pageNames=new[]{"uieff_stageclear.sct"},pages=new[]{Load<Texture2D>(Root+"Res/DungeonWaves/ClearIntroPage.png")},
                premultipliedAlpha=true,scale=1
            };
            ConfigureRunArrow(art);
            ConfigureOutcome(art);
            art.bossHealthBase=Load<Sprite>(Root+"Res/DungeonWaves/BossHealthBase.png");
            art.bossHealthFrame=Load<Sprite>(Root+"Res/DungeonWaves/BossHealthFrame.png");
            art.bossHealthSub=Load<Sprite>(Root+"Res/DungeonWaves/BossHealthSub.png");
            art.levelFont=Load<TMPro.TMP_FontAsset>("Assets/Game/Common/Res/Fonts/HeroLevelDigits.asset");
            art.healthFill=Load<Sprite>(Root+"Res/Online/AstralOathOnlineHud/GameHudBarHp.png");
            art.healthTrail=Load<Sprite>(Root+"Res/Online/AstralOathOnlineHud/GameHudBarHpRed.png");
            art.healthSplit=Load<Sprite>(Root+"Res/Online/AstralOathOnlineHud/GameHudBarSplit.png");
            art.bossElements=BossElements();
            art.levelTag=Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Draft/TeamBadges/HeroLv.png");
            ConfigureCounters(art);
            art.chargeEnd=Load<Sprite>(Root+"Res/DungeonWaves/Hud/ChargeEnd.png");
            art.skillCharges=Enumerable.Range(2,4).Select(n=>new DungeonSkillCharge{turns=n,
                background=Load<Sprite>(Root+"Res/DungeonWaves/Hud/ChargeBase"+n+".png"),
                fills=Enumerable.Range(1,n-1).Select(i=>Load<Sprite>(Root+"Res/DungeonWaves/Hud/Charge"+i+"Of"+n+".png")).ToArray()}).ToArray();
            Directory.CreateDirectory(Root+"Res/DungeonWaves/Atlas");AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            CommonAtlases.SetFolders(Root+"Res/DungeonWaves/Atlas/DungeonHud.spriteatlasv2",new[]{Root+"Res/DungeonWaves/Hud"});

            art.bossWarning=NameAssetDb.LoadAssetAtPath<AudioClip>(Root+"Res/DungeonWaves/BossWarning.wav");
            art.bossEncounter=NameAssetDb.LoadAssetAtPath<AudioClip>(Root+"Res/DungeonWaves/BossEncounter.wav");
            art.stageClear=NameAssetDb.LoadAssetAtPath<AudioClip>(Root+"Res/DungeonWaves/StageClear.wav");
            art.unitDeath=Load<AudioClip>(Root+"Res/DungeonWaves/UnitDeath.wav");
            art.sourceScale=2.24f;art.referenceWidth=2348;
            art.bossRevealSeconds=JObject.Parse(source.document.text)["animations"]["animation"]["slots"]["boss"]["attachment"][0]["time"].Value<float>();
            // Measured upper-centre placement from the complete 2348x1320 CLEAR reference.
            // Native loop-phase capture remains the acceptance boundary for this calibration.
            art.clearAnchor=new Vector2(.5f,.72f);art.clearScale=.7f;art.clearHoldSeconds=3;
            ConfigureEntryArt(art);
            EditorUtility.SetDirty(art);AssetDatabase.SaveAssetIfDirty(art);
        }

        static Sprite[] BossElements()
        {
            const string prefix="Assets/Game/Common/Res/Textures/Formation/Controls/CmIconPro";
            var elements=System.Enum.GetValues(typeof(AstralOath.Shared.Battle.BattleElement));
            var sprites=new Sprite[elements.Length];
            foreach(AstralOath.Shared.Battle.BattleElement element in elements)
            {
                string path=prefix+element.ToString().ToLowerInvariant()+".png";
                sprites[(int)element]=NameAssetDb.LoadAssetAtPath<Sprite>(path)??throw new InvalidDataException("Missing boss element: "+path);
            }
            return sprites;
        }

        /// <summary>无参数，返回 void。仅同步副本到现有战场的绑定，保留战场预制、音效和原有图层。</summary>
        public static void InstallStageBindings()
        {
            var art=NameAssetDb.LoadAssetAtPath<DungeonWaveArt>(Asset);
            if(!art || art.stages==null)throw new InvalidDataException("Generate the dungeon wave art first.");
            var source=JObject.Parse(File.ReadAllText("Config/Dungeons/Presentation.json"));
            var bindings=source["stages"].GroupBy(row=>(string)row["presentationId"])
                .ToDictionary(group=>group.Key,group=>group.Select(row=>(string)row["stageId"]).ToArray());
            var ids=bindings.Values.SelectMany(rows=>rows).ToArray();
            if(bindings.Count!=art.stages.Length || bindings.Values.Any(rows=>rows.Length!=8) ||
                ids.Any(string.IsNullOrEmpty) || ids.Distinct().Count()!=ids.Length ||
                art.stages.Any(stage=>!bindings.ContainsKey(stage.id) || stage.stageIds.Except(bindings[stage.id]).Any()))
                throw new InvalidDataException("Dungeon stage bindings are incomplete or would change an existing stage.");
            var dynamicCatalog=NameAssetDb.LoadAssetAtPath<DungeonStageCatalog>(DungeonStageAuthor.CatalogPath);
            var staticCatalog=NameAssetDb.LoadAssetAtPath<DungeonStageCatalog>(DungeonBgAuthor.CatalogPath);
            if(!dynamicCatalog || !staticCatalog)throw new InvalidDataException("Both dungeon stage catalogs must exist.");
            var allStages=dynamicCatalog.stages.Concat(staticCatalog.stages).ToArray();
            if(!allStages.Select(stage=>stage.id).OrderBy(id=>id).SequenceEqual(bindings.Keys.OrderBy(id=>id)) ||
                allStages.Any(stage=>stage.stageIds.Except(bindings[stage.id]).Any()))
                throw new InvalidDataException("Dungeon stage catalogs disagree with the wave configuration.");
            foreach(var entry in new (Object owner,DungeonStageArt[] stages)[]
                {(art,art.stages),(dynamicCatalog,dynamicCatalog.stages),(staticCatalog,staticCatalog.stages)})
            {
                if(entry.stages.All(stage=>stage.stageIds.SequenceEqual(bindings[stage.id])))continue;
                foreach(var stage in entry.stages)stage.stageIds=bindings[stage.id];
                EditorUtility.SetDirty(entry.owner);
                AssetDatabase.SaveAssetIfDirty(entry.owner);
            }
        }

        // Upgrade existing wave art without regenerating stages, prefabs or atlases.
        public static void InstallBossElements()
        {
            var art=NameAssetDb.LoadAssetAtPath<DungeonWaveArt>(Asset);
            if(!art)throw new InvalidDataException("Generate the dungeon wave art first.");
            var sprites=BossElements();
            if(art.bossElements!=null && art.bossElements.SequenceEqual(sprites))return;
            art.bossElements=sprites;
            EditorUtility.SetDirty(art);AssetDatabase.SaveAssetIfDirty(art);
        }

        static void ConfigureCounters(DungeonWaveArt art)
        {
            const string hud=Root+"Res/DungeonWaves/Hud/";
            T Load<T>(string path) where T:Object=>NameAssetDb.LoadAssetAtPath<T>(path)??throw new InvalidDataException("Missing dungeon HUD asset: "+path);
            art.lootIcon=Load<Sprite>(hud+"CounterBag.png");
            art.topBackdrop=Load<Sprite>(hud+"CounterPanel.png");
            art.waveSwords=Load<Sprite>(hud+"CounterWave.png");
            art.skillBanner=Load<Sprite>(hud+"SkillBanner.png");
            art.mapNow=Load<Sprite>(hud+"MapNow.png");
            art.mapLight=Load<Sprite>(hud+"MapLight.png");
            art.mapDot=Load<Sprite>(hud+"MapDot.png");
            art.mapStart=Load<Sprite>(hud+"MapStart.png");
            art.mapRoad=Load<Sprite>(hud+"MapRoad.png");
            art.mapEnd=Load<Sprite>(hud+"MapEnd.png");
            art.mapAhead=Load<Sprite>(hud+"MapAhead.png");
            art.mapGoal=Load<Sprite>(hud+"MapGoal.png");
            art.mapBattle=Load<Sprite>(hud+"MapBattle.png");
            art.mapBoss=Load<Sprite>(hud+"MapBoss.png");
            art.counterRule=Load<Sprite>(Root+"Res/Textures/Replay/ReplayWhite.png");
            art.counterFont=Load<TMPro.TMP_FontAsset>("Assets/Game/Common/Res/Fonts/DinmedNumbers.asset");
            art.counterInk=Load<Material>("Assets/Game/Common/Res/Materials/SourceOverlay.mat");
            if(!art.counterFont.HasCharacter('/'))throw new InvalidDataException("Generate the Dinmed wave separator first.");
        }

        public static void InstallDeathSound()
        {
            var art=NameAssetDb.LoadAssetAtPath<DungeonWaveArt>(Asset);
            var clip=NameAssetDb.LoadAssetAtPath<AudioClip>(Root+"Res/DungeonWaves/UnitDeath.wav");
            if(!art||!clip)throw new InvalidDataException("Generate the dungeon wave art and battle/die clip first.");
            if(art.unitDeath==clip)return;
            art.unitDeath=clip;
            EditorUtility.SetDirty(art);AssetDatabase.SaveAssetIfDirty(art);
        }

        public static void InstallCounters()
        {
            var art=NameAssetDb.LoadAssetAtPath<DungeonWaveArt>(Asset);
            if(!art)throw new InvalidDataException("Generate the dungeon wave art first.");
            ConfigureCounters(art);
            EditorUtility.SetDirty(art);AssetDatabase.SaveAssetIfDirty(art);
        }

        // Update just the inter-wave movement guide on a previously generated asset.
        public static void InstallRunArrow()
        {
            var art=NameAssetDb.LoadAssetAtPath<DungeonWaveArt>(Asset);
            if(!art)throw new InvalidDataException("Generate the existing dungeon wave art before installing its run guide.");
            ConfigureRunArrow(art);
            EditorUtility.SetDirty(art);AssetDatabase.SaveAssetIfDirty(art);
        }
        [MenuItem("AstralOath/Author/Dungeon Outcome")]
        public static void InstallOutcome()
        {
            var art=NameAssetDb.LoadAssetAtPath<DungeonWaveArt>(Asset)??throw new InvalidDataException(Asset);
            ConfigureOutcome(art);
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssetIfDirty(art);
        }

        static void ConfigureOutcome(DungeonWaveArt art)
        {
            T Load<T>(string path)where T:Object=>NameAssetDb.LoadAssetAtPath<T>(path)??throw new InvalidDataException(path);
            art.failIntro=new BattleSkillPresentationAsset
            {
                source="effect/uieff_stageclear_failed.scsp",
                document=Load<TextAsset>(Root+"Res/DungeonWaves/FailIntroSpine.json"),
                atlas=Load<TextAsset>(Root+"Res/DungeonWaves/FailIntroAtlas.txt"),
                pageNames=new[]{"uieff_stageclear_failed.sct"},pages=new[]{Load<Texture2D>(Root+"Res/DungeonWaves/FailIntroPage.png")},
                premultipliedAlpha=true,scale=1
            };
            art.stageFail=Load<AudioClip>(Root+"Res/DungeonWaves/StageFail.wav");
        }

        static void ConfigureRunArrow(DungeonWaveArt art)
        {
            const string stem=Root+"Res/DungeonWaves/RunArrow";
            T Load<T>(string path)where T:Object=>NameAssetDb.LoadAssetAtPath<T>(path)??throw new InvalidDataException("Missing dungeon run arrow dependency: "+path);
            art.runArrow=new BattleSkillPresentationAsset
            {
                source="effect/ui_move_guide_arrow.scsp",
                document=Load<TextAsset>(stem+"Spine.json"),
                atlas=Load<TextAsset>(stem+"Atlas.txt"),
                pageNames=new[]{"ui_move_guide_arrow.sct"},pages=new[]{Load<Texture2D>(stem+"IntroPage.png")},
                premultipliedAlpha=true,scale=1
            };
            art.runArrowCfx=Load<TextAsset>(stem+"Fx.json");
            art.runArrowParticles=Load<TextAsset>(stem+"Particles.json");
            art.runArrowDot=Load<Texture2D>("Assets/Game/Modules/Arena/Res/Animations/DraftFeedback/Particles/Pati03.png");
            art.runSeconds=3.2f; // x1 inter-wave guide, 12:32.817 to 12:36.017 at 60 fps.
        }

        // The entry installer updates only its own art fields; no stage/pause
        // regeneration, scene save or battle timing is performed here.
        public static void InstallEntryArt()
        {
            var art=NameAssetDb.LoadAssetAtPath<DungeonWaveArt>(Asset);
            if(!art)throw new InvalidDataException("Generate the existing dungeon wave art before installing entry artwork.");
            ConfigureEntryArt(art);
            EditorUtility.SetDirty(art);AssetDatabase.SaveAssetIfDirty(art);
        }
        static void ConfigureEntryArt(DungeonWaveArt art)
        {
            T Load<T>(string path)where T:Object=>NameAssetDb.LoadAssetAtPath<T>(path)??throw new InvalidDataException("Missing dungeon entry dependency: "+path);
            art.entryEncounter=new BattleSkillPresentationAsset
            {
                source="effect/uieff_encounter_banner.scsp",
                document=Load<TextAsset>(Root+"Res/DungeonWaves/EntryIntroSpine.json"),
                atlas=Load<TextAsset>(Root+"Res/DungeonWaves/EntryIntroAtlas.txt"),
                pageNames=new[]{"uieff_encounter_banner.sct"},pages=new[]{Load<Texture2D>(Root+"Res/DungeonWaves/EntryIntroPage.png")},
                premultipliedAlpha=true,scale=1
            };
            art.entryEncounterCfx=Load<TextAsset>(Root+"Res/DungeonWaves/EntryIntroFx.json");
            art.entryEncounterSound=Load<AudioClip>(Root+"Res/DungeonWaves/EntryEncounter.wav");
            art.autoSkillOn=Load<Sprite>(Root+"Res/Textures/Hud/game_hud_skillauto_on.png");
            art.autoSkillOff=Load<Sprite>(Root+"Res/Textures/Hud/game_hud_skillauto_off.png");
            art.speedSprites=new[]{"","P","2","2P"}.Select(suffix=>
                Load<Sprite>(Root+"Res/Textures/Hud/General/CmHudTopBtnSpeed"+suffix+".png")).ToArray();
            // Named, configurable x2-video calibrations selected by the phase owner.
            art.entryIdleSeconds=.5f;art.entryRunSeconds=2f;art.entryTitleHoldSeconds=1f;art.entryTitleFadeSeconds=.5f;
        }
    }
}
#endif
