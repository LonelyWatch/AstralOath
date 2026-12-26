using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Core;
using AstralOath.Client.Common;
using AstralOath.Client.Skeletons;
using UnityEngine;
using UnityEngine.UI;
using Newtonsoft.Json.Linq;

namespace AstralOath.Client.BattleScene
{
    // Presentation only: the server has already committed the WaveStarted event.
    // Neither this clock nor its completion callback submits commands or awards anything.
    internal sealed class DungeonWaveTransition : IDisposable
    {
        readonly RectTransform canvas;
        readonly DungeonWaveArt art;
        readonly ISkeletonPlayer boss,clear;
        readonly Func<ISkeletonPlayer> createFailed;
        ISkeletonPlayer fail;
        bool failed;
        ISkeletonPlayer Outcome=>failed?fail:clear;
        readonly MaterialPropertyBlock outcomeProperties=new MaterialPropertyBlock();
        static readonly int Opacity=Shader.PropertyToID("_PresentationOpacity");
        // 16:44 in 01-50-26: white on the stage reaches roughly 110/255.
        // UGUI mixes linear light in this project, not recorded display values.
        static Color OutcomeShade => QualitySettings.activeColorSpace==ColorSpace.Linear
            ? new Color32(20,20,20,216) : new Color32(20,20,20,156);
        static readonly Color ResultMatte=new Color32(13,13,13,255);
        const float EarliestAdvance=.45f;
        readonly ISkeletonPlayer encounter;
        readonly CanvasGroup entryTitle;
        readonly Image clearMask;
        readonly Canvas maskCanvas;
        readonly int receiptOrder;
        readonly ISkeletonPlayer arrow;
        readonly Transform arrowEmitter;
        readonly BattleHudParticles arrowParticles;
        readonly float arrowDelay;
        // Two source seconds per 100 frames at 60 fps in the x1 recording.
        // The wave owner receives unscaled time, independently of skill speed.
        const float GuideSpeed=1.2f;
        bool arrowEmitting;
        readonly DungeonStage stage;
        float stageOrigin;
        readonly BindingScope audioOwner=new BindingScope(default);
        readonly UiAudioPlayback.OneShots sounds;
        readonly AudioSource audio;
        int lastDeathFrame=-1;
        BattlePreviewActor[] runners=Array.Empty<BattlePreviewActor>();
        bool arrival;
        Action completed;
        float elapsed;
        int phase;
        bool isBoss,disposed,clearLoop;
        float clearStartSeconds,bossRevealSeconds;
        private float ResultTime => clearStartSeconds+(failed?0:Mathf.Min(.35f,art.clearHoldSeconds));
        internal float VictoryTimeLeft => phase==3 && !failed && IsRunning
            ? Mathf.Max(0f,ResultTime-elapsed) : float.PositiveInfinity;
        float entryTime,encounterScale;
        internal Action ArrivalEncounterStarted;
        // The minimap follows the same clock as the ground and the party.
        internal Action<float,bool> Travel;
        internal bool IsRunning=>completed!=null;
        internal bool HoldingClear{get;private set;}
        internal int EncounterAudioCues{get;private set;}

        internal DungeonWaveTransition(RectTransform canvas,DungeonWaveArt art,DungeonStage stage=null):this(canvas,art,stage,null){}
        internal DungeonWaveTransition(RectTransform canvas,DungeonWaveArt art,DungeonStage stage,BindingMap intro)
        {
            this.canvas=canvas;this.art=art;this.stage=stage;
            if(!canvas || !art || art.bossIntro==null || art.clearIntro==null || art.runArrow==null ||
                !art.runArrow.document || !art.runArrowCfx || !art.runArrowParticles || !art.runArrowDot ||
                art.runSeconds<=0 || art.referenceWidth<=0 || art.sourceScale<=0 || art.clearScale<=0 || art.clearHoldSeconds<0 || art.bossRevealSeconds<=0)
                throw new ArgumentException("A dungeon wave requires its original transition art and configured timing.");
            var guide=JObject.Parse(art.runArrowCfx.text)["primitive"] as JArray;
            if(guide==null || guide.Count!=2 || (string)guide[0]["source"]!="ui_move_guide_arrow" ||
                (string)guide[0]["format"]!="spine" || (string)guide[0]["ani"]!="intro,loop" || (int?)guide[0]["loop"]!=1 ||
                (string)guide[1]["format"]!="particle" || (string)guide[1]["source"]!="ui_game_hud_go_pati1" ||
                (string)guide[1]["attach"]!="ui_move_guide_arrow/arrow")
                throw new ArgumentException("The dungeon guide requires its original moving arrow and attached emitters.");
            arrowDelay=(float)guide[1]["delay"]/1000f;
            stage?.SetRunTiming(art.entryRunSeconds,art.runSeconds);
            float arrowOffset=(float)guide[1]["x"];
            var owner=canvas.GetComponentInParent<Canvas>();
            ISkeletonPlayer Player(BattleSkillPresentationAsset source,string name)
            {
                var textures=new Dictionary<string,Texture2D>(StringComparer.Ordinal);
                for(int i=0;i<source.pageNames.Length;i++)textures.Add(source.pageNames[i],source.pages[i]);
                var player=new SkeletonPlayerFactory().Create(new SkeletonPlayerSource(source.document.text,source.atlas.text,textures,source.premultipliedAlpha,source.scale),canvas);
                player.Root.name=name;
                var renderer=player.Root.GetComponent<MeshRenderer>();
                renderer.sortingLayerID=owner.sortingLayerID;renderer.sortingOrder=owner.sortingOrder+500;
                player.Root.SetActive(false);return player;
            }
            boss=Player(art.bossIntro,"DungeonBossIntro");clear=Player(art.clearIntro,"DungeonClear");
            createFailed=()=>Player(art.failIntro,"DungeonFailed");
            if(art.entryEncounter!=null && art.entryEncounter.document)
            {
                encounter=Player(art.entryEncounter,"DungeonEncounter");
                var parts=art.entryEncounterCfx?JObject.Parse(art.entryEncounterCfx.text)["primitive"] as JArray:null;
                var part=parts?.OfType<JObject>().SingleOrDefault();
                if(part==null||(string)part["source"]!="uieff_encounter_banner"||(string)part["format"]!="spine")
                    throw new ArgumentException("Dungeon entry requires the original global encounter CFX.");
                encounterScale=float.Parse((string)part["scale"],System.Globalization.CultureInfo.InvariantCulture);
            }
            if(intro)
            {
                entryTitle=intro.Require<CanvasGroup>("title");entryTitle.ignoreParentGroups=true;
                entryTitle.alpha=0;entryTitle.blocksRaycasts=false;entryTitle.interactable=false;
            }
            var mask=new GameObject("DungeonClearShade",typeof(RectTransform),typeof(Canvas),typeof(Image));
            mask.transform.SetParent(canvas,false);var maskRect=(RectTransform)mask.transform;
            maskRect.anchorMin=Vector2.zero;maskRect.anchorMax=Vector2.one;maskRect.offsetMin=maskRect.offsetMax=Vector2.zero;
            receiptOrder=owner.sortingOrder;
            maskCanvas=mask.GetComponent<Canvas>();maskCanvas.overrideSorting=true;maskCanvas.sortingLayerID=owner.sortingLayerID;
            maskCanvas.worldCamera=owner.worldCamera;
            clearMask=mask.GetComponent<Image>();clearMask.color=OutcomeShade;clearMask.raycastTarget=false;mask.SetActive(false);
            arrow=Player(art.runArrow,"DungeonNextArrow");
            arrowEmitter=new GameObject("RunArrowEmitter").transform;
            arrowEmitter.gameObject.layer=arrow.Root.layer;
            arrowEmitter.SetParent(arrow.Root.transform,false);
            arrowParticles=new BattleHudParticles(art.runArrowParticles,
                new Dictionary<string,Texture2D>{{"particle/pati_03.sct",art.runArrowDot}},
                arrowEmitter,new Vector2(arrowOffset,0),1,owner.sortingOrder+501);
            foreach(var renderer in arrowEmitter.GetComponentsInChildren<MeshRenderer>(true))
                renderer.sortingLayerID=owner.sortingLayerID;
            var soundRoot=new GameObject("DungeonWaveAudio");soundRoot.transform.SetParent(canvas,false);
            audio=soundRoot.AddComponent<AudioSource>();audio.playOnAwake=false;audio.spatialBlend=0;
            sounds=ScopedUiAudio.For(audioOwner, AudioBus.Battle);
        }

        internal void Begin(IEnumerable<BattlePreviewActor> allies,bool bossWave,Action onCompleted)
        {
            if(disposed || IsRunning)throw new InvalidOperationException("A dungeon wave transition is already owned.");
            completed=onCompleted??throw new ArgumentNullException(nameof(onCompleted));
            runners=allies.ToArray();isBoss=bossWave;elapsed=0;phase=0;arrival=false;stageOrigin=stage?.WavePosition??0;
            stage?.SetCombatPhase(false);
            Travel?.Invoke(0,false);
            foreach(var actor in runners)actor.BeginArrivalRun();
            arrow.Root.SetActive(true);arrow.Play("intro",false);LayoutArrow();
        }

        // Initial field entry is separate from the authoritative WaveStarted boundary.
        // It reuses each model's original run track and never advances the wave counter.
        internal void BeginArrival(IEnumerable<BattlePreviewActor> allies,Action onCompleted)
        {
            if(disposed||IsRunning)throw new InvalidOperationException("A dungeon entry is already owned.");
            if(encounter==null||art.entryIdleSeconds<0||art.entryRunSeconds<=0||art.entryTitleHoldSeconds<0||art.entryTitleFadeSeconds<=0)
                throw new InvalidOperationException("A dungeon entry requires its reviewed encounter and configured phase timing.");
            completed=onCompleted??throw new ArgumentNullException(nameof(onCompleted));
            runners=allies.ToArray();arrival=true;phase=4;elapsed=entryTime=0;stageOrigin=stage?.WavePosition??0;
            stage?.SetCombatPhase(false);stage?.SetEntryRunProgress(0);
            Travel?.Invoke(0,true);
            foreach(var actor in runners)actor.BeginPresentationControl();
            if(entryTitle)entryTitle.alpha=1;
            StopArrow();
        }

        internal void PlayUnitDeath()
        {
            // A single area hit can start several death presentations in one rendered frame.
            if(disposed||!art.unitDeath||lastDeathFrame==Time.frameCount)return;
            lastDeathFrame=Time.frameCount;
            sounds.Play(audio,art.unitDeath);
        }

        internal void BeginClear(Action onCompleted)=>BeginOutcome(false,onCompleted);
        internal void BeginDefeat(Action onCompleted)=>BeginOutcome(true,onCompleted);

        void BeginOutcome(bool defeat,Action onCompleted)
        {
            if(disposed || IsRunning || HoldingClear)throw new InvalidOperationException("A dungeon presentation is already owned.");
            if(defeat)fail??=createFailed();
            failed=defeat;
            completed=onCompleted??throw new ArgumentNullException(nameof(onCompleted));
            clearMask.color=OutcomeShade;
            arrival=false;phase=3;elapsed=0;clearLoop=false;clearMask.gameObject.SetActive(true);
            stage?.SetCombatPhase(false);
            maskCanvas.sortingOrder=BattleHud.SkillBannerOrder;
            Outcome.Root.GetComponent<MeshRenderer>().sortingOrder=maskCanvas.sortingOrder+1;
            Outcome.Root.SetActive(true);
            Outcome.Play(failed?"start":art.clearStartAnimation,false);
            clearStartSeconds=Outcome.Duration;
            Layout();
            var clip=failed?art.stageFail:art.stageClear;
            if(clip)sounds.Play(audio,clip);
        }

        internal void RequestResult()
        {
            if(disposed || !IsRunning || phase!=3 || elapsed<EarliestAdvance)return;
            // Keep ticking the crest until the view owns its portrait and receipt.
            HoldingClear=true;
            var callback=completed;completed=null;callback();
        }

        internal void FadeEmblem(float progress)
        {
            if(!HoldingClear || disposed)return;
            // Initially cover even the elevated pause button. Once the combat HUD
            // has retired, the receipt shares its parent canvas (order 100). Move
            // both layers above the actors (47–61) but below the incoming UI.
            var renderer=Outcome.Root.GetComponent<MeshRenderer>();
            maskCanvas.sortingOrder=receiptOrder-2;
            renderer.sortingOrder=receiptOrder-1;
            // FAILED retains this one stage shade until confirmation. On victory
            // the field cuts to a 12–13/255 matte at 16:47.067, before MVP fades
            // in. Fading the mask out simultaneously would flash the field.
            if(failed)return;
            clearMask.color=ResultMatte;
            float alpha=1-Mathf.Clamp01(progress);
            renderer.GetPropertyBlock(outcomeProperties);
            outcomeProperties.SetFloat(Opacity,alpha);
            renderer.SetPropertyBlock(outcomeProperties);
        }

        internal void ReleaseClear()
        {
            if(!HoldingClear)return;
            FadeEmblem(0);
            HoldingClear=false;
            Outcome.Stop();Outcome.Root.SetActive(false);clearMask.gameObject.SetActive(false);
            stage?.SetCombatPhase(false);
        }

        internal void Tick(float delta)
        {
            if(disposed || (!IsRunning && !HoldingClear))return;
            delta=Mathf.Max(0,delta);
            if(arrival){TickArrival(delta);return;}
            elapsed+=delta;
            if(phase==3)
            {
                Layout();Outcome.Tick(delta);
                if(!clearLoop && Outcome.Time>=Outcome.Duration)
                {clearLoop=true;Outcome.Play(failed?"loop":art.clearLoopAnimation,true);}
                // Defeat controls overlay the looping source scene. A victory tap
                // hands off early, with a bounded fallback for unattended battles.
                // 旧包的三秒静止尾帧只保留短暂停顿。回执未到时保持徽标，手动跳过和失败流程独立。
                if(IsRunning && elapsed>=ResultTime)RequestResult();
                return;
            }
            if(phase==0)
            {
                float progress=Mathf.Clamp01(elapsed/art.runSeconds);
                stage?.SetWavePosition(stageOrigin+progress);
                Travel?.Invoke(progress,false);
                foreach(var actor in runners)actor.AdvancePresentation(delta);
                if(elapsed<art.runSeconds){TickArrow(delta);return;}
                foreach(var actor in runners)actor.EndArrivalPose();runners=Array.Empty<BattlePreviewActor>();
                StopArrow();
                Travel?.Invoke(-1,false);
                if(!isBoss){Finish();return;}
                // Both the original Spine track and ui_boss_encounter include WARNING.
                // The standalone warning clip repeats the same first 1.32 seconds.
                Play(art.bossAnimation);bossRevealSeconds=art.bossRevealSeconds;
                if(art.bossEncounter)sounds.Play(audio,art.bossEncounter);
                phase=1;return;
            }
            Layout();boss.Tick(delta);
            if(phase==1 && boss.Time>=bossRevealSeconds)phase=2;
            if(boss.Time>=boss.Duration)Finish();
        }

        void LayoutArrow()
        {
            if(!arrow.TryGetBoneSkeletonPosition("arrow",out var point))
                throw new InvalidOperationException("Missing dungeon movement guide attachment.");
            // The recording centres the moving arrow, not the shadow at the rig origin.
            float pixel=canvas.rect.height/720f;
            float scale=pixel/art.sourceScale;
            var root=arrow.Root.transform;
            root.localScale=Vector3.one*scale;
            root.localPosition=new Vector3(canvas.rect.xMax-202*pixel,canvas.rect.center.y-2.5f*pixel-point.y*scale,-.5f);
            arrowEmitter.localPosition=point;
        }

        void TickArrow(float delta)
        {
            delta*=GuideSpeed;
            // Start the burst at the source delay even if the first frame crosses it.
            if(!arrowEmitting)
            {
                float guideTime=elapsed*GuideSpeed;
                float before=Mathf.Clamp(arrowDelay-(guideTime-delta),0,delta);
                arrow.Tick(before);LayoutArrow();
                if(guideTime<arrowDelay)return;
                arrowParticles.Play();arrowEmitting=true;delta-=before;
            }
            var previous=arrowEmitter.position;
            float particleDelta=delta;
            if(arrow.CurrentAnimation=="intro" && arrow.Time+delta>=arrow.Duration)
            {
                delta=Mathf.Max(0,delta-(arrow.Duration-arrow.Time));
                arrow.Play("loop",true);
            }
            arrow.Tick(delta);LayoutArrow();
            arrowParticles.TickMoving(particleDelta,arrowEmitter.position-previous);
        }

        void StopArrow()
        {
            if(!arrow.Root.activeSelf)return;
            arrowParticles.Stop();arrowEmitting=false;
            arrow.Stop();arrow.Root.SetActive(false);
        }

        void TickArrival(float delta)
        {
            float remaining=delta;
            while(IsRunning)
            {
                float duration=phase==4?art.entryIdleSeconds:phase==5?art.entryRunSeconds:encounter.Duration;
                float step=Mathf.Min(remaining,Mathf.Max(0,duration-elapsed));
                elapsed+=step;entryTime+=step;remaining-=step;
                if(entryTitle)entryTitle.alpha=1-Mathf.Clamp01((entryTime-art.entryTitleHoldSeconds)/art.entryTitleFadeSeconds);
                foreach(var actor in runners)if(actor)actor.AdvancePresentation(step);
                if(phase==5)
                {
                    float progress=Mathf.Clamp01(elapsed/art.entryRunSeconds);
                    stage?.SetEntryRunProgress(progress);
                    Travel?.Invoke(progress,true);
                }
                if(phase==6){LayoutEncounter();encounter.Tick(step);}
                if(elapsed<duration)return;
                elapsed=0;
                if(phase==4)
                {
                    foreach(var actor in runners)if(actor){actor.EndPresentationControl();actor.BeginArrivalRun();}
                    phase=5;
                }
                else if(phase==5)
                {
                    foreach(var actor in runners)if(actor)actor.EndArrivalPose();runners=Array.Empty<BattlePreviewActor>();
                    stage?.SetEntryRunProgress(1);
                    Travel?.Invoke(-1,true);
                    encounter.Root.SetActive(true);encounter.Play("animation",false);LayoutEncounter();
                    if(art.entryEncounterSound){sounds.Play(audio,art.entryEncounterSound);EncounterAudioCues++;}
                    ArrivalEncounterStarted?.Invoke();phase=6;
                }
                else{encounter.Root.SetActive(false);if(entryTitle)entryTitle.alpha=0;Finish();return;}
                if(remaining<=0)return;
            }
        }

        void LayoutEncounter()
        {
            encounter.Root.transform.localPosition=new Vector3(canvas.rect.center.x,canvas.rect.center.y,-.5f);
            encounter.Root.transform.localScale=Vector3.one*(encounterScale*canvas.rect.width/art.referenceWidth);
        }

        void Play(string animation)
        {
            boss.Root.SetActive(true);boss.Play(animation,false);Layout();
        }
        void Layout()
        {
            var root=(phase==3?Outcome:boss).Root.transform;
            var point=phase==3?art.clearAnchor:Vector2.one*.5f;
            root.localPosition=new Vector3(canvas.rect.xMin+canvas.rect.width*point.x,canvas.rect.yMin+canvas.rect.height*point.y,-.5f);
            root.localScale=Vector3.one*((phase==3?art.clearScale:art.sourceScale)*canvas.rect.width/art.referenceWidth);
        }
        void Finish()
        {
            boss.Root.SetActive(false);clear.Root.SetActive(false);clearMask.gameObject.SetActive(false);
            if(encounter!=null)encounter.Root.SetActive(false);
            if(entryTitle)entryTitle.alpha=0;
            stage?.SetEntryRunProgress(1);
            stage?.SetCombatPhase(phase!=3);
            var callback=completed;completed=null;callback?.Invoke();
        }
        internal void Cancel()
        {
            if(IsRunning)Travel?.Invoke(-1,arrival);
            foreach(var actor in runners)if(actor)
            {if(arrival&&phase==4)actor.EndPresentationControl();else actor.EndArrivalPose();}
            runners=Array.Empty<BattlePreviewActor>();
            if(IsRunning && phase!=3)stage?.SetWavePosition(stageOrigin);completed=null;
            StopArrow();boss.Stop();boss.Root.SetActive(false);
            FadeEmblem(0);
            HoldingClear=false;Outcome.Stop();Outcome.Root.SetActive(false);clearMask.gameObject.SetActive(false);
            if(encounter!=null){encounter.Stop();encounter.Root.SetActive(false);}
            if(entryTitle)entryTitle.alpha=0;stage?.SetEntryRunProgress(1);
            sounds.FadeOut();
        }
        internal void SetPaused(bool value)=>sounds.SetPaused(value);
        public void Dispose()
        {
            if(disposed)return;Cancel();disposed=true;boss.Dispose();clear.Dispose();fail?.Dispose();encounter?.Dispose();audioOwner.Dispose();
            if(audio)UnityEngine.Object.Destroy(audio.gameObject);
            arrowParticles.Dispose();arrow.Dispose();
            if(clearMask)UnityEngine.Object.Destroy(clearMask.gameObject);
        }
    }
}
