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
        readonly ISkeletonPlayer encounter;
        readonly CanvasGroup entryTitle;
        readonly Image arrow,clearMask;
        readonly DungeonStage stage;
        float stageOrigin;
        readonly BindingScope audioOwner=new BindingScope(default);
        readonly UiAudioPlayback.OneShots sounds;
        readonly AudioSource audio;
        BattlePreviewActor[] runners=Array.Empty<BattlePreviewActor>();
        bool arrival;
        Action completed;
        float elapsed;
        int phase;
        bool isBoss,disposed,clearLoop;
        float clearStartSeconds,bossRevealSeconds;
        float entryTime,encounterScale;
        internal Action ArrivalEncounterStarted;
        internal bool IsRunning=>completed!=null;
        internal int EncounterAudioCues{get;private set;}

        internal DungeonWaveTransition(RectTransform canvas,DungeonWaveArt art,DungeonStage stage=null):this(canvas,art,stage,null){}
        internal DungeonWaveTransition(RectTransform canvas,DungeonWaveArt art,DungeonStage stage,BindingMap intro)
        {
            this.canvas=canvas;this.art=art;this.stage=stage;
            if(!canvas || !art || art.bossIntro==null || art.clearIntro==null || !art.advanceArrow ||
                art.runSeconds<=0 || art.referenceWidth<=0 || art.sourceScale<=0 || art.clearScale<=0 || art.clearHoldSeconds<0 || art.bossRevealSeconds<=0)
                throw new ArgumentException("A dungeon wave requires its original transition art and configured timing.");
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
            var maskCanvas=mask.GetComponent<Canvas>();maskCanvas.overrideSorting=true;maskCanvas.sortingLayerID=owner.sortingLayerID;
            maskCanvas.sortingOrder=owner.sortingOrder+499;maskCanvas.worldCamera=owner.worldCamera;
            clearMask=mask.GetComponent<Image>();clearMask.color=new Color(0,0,0,.52f);clearMask.raycastTarget=false;mask.SetActive(false);
            var root=new GameObject("DungeonNextArrow",typeof(RectTransform),typeof(Image));root.transform.SetParent(canvas,false);
            arrow=root.GetComponent<Image>();arrow.sprite=art.advanceArrow;arrow.raycastTarget=false;
            var rect=arrow.rectTransform;rect.anchorMin=rect.anchorMax=new Vector2(1,.5f);
            rect.anchoredPosition=new Vector2(-190,0);rect.sizeDelta=art.advanceArrow.rect.size;
            root.SetActive(false);
            var soundRoot=new GameObject("DungeonWaveAudio");soundRoot.transform.SetParent(canvas,false);
            audio=soundRoot.AddComponent<AudioSource>();audio.playOnAwake=false;audio.spatialBlend=0;
            sounds=ScopedUiAudio.For(audioOwner);
        }

        internal void Begin(IEnumerable<BattlePreviewActor> allies,bool bossWave,Action onCompleted)
        {
            if(disposed || IsRunning)throw new InvalidOperationException("A dungeon wave transition is already owned.");
            completed=onCompleted??throw new ArgumentNullException(nameof(onCompleted));
            runners=allies.ToArray();isBoss=bossWave;elapsed=0;phase=0;arrival=false;stageOrigin=stage?.WavePosition??0;
            stage?.SetCombatPhase(false);
            foreach(var actor in runners)actor.BeginArrivalRun();
            arrow.gameObject.SetActive(true);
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
            foreach(var actor in runners)actor.BeginPresentationControl();
            if(entryTitle)entryTitle.alpha=1;
            arrow.gameObject.SetActive(false);
        }

        internal void BeginClear(Action onCompleted)
        {
            if(disposed || IsRunning)throw new InvalidOperationException("A dungeon presentation is already owned.");
            completed=onCompleted??throw new ArgumentNullException(nameof(onCompleted));
            arrival=false;phase=3;elapsed=0;clearLoop=false;clearMask.gameObject.SetActive(true);
            clear.Root.SetActive(true);clear.Play(art.clearStartAnimation,false);clearStartSeconds=clear.Duration;Layout();
            if(art.stageClear)sounds.Play(audio,art.stageClear);
        }

        internal void Tick(float delta)
        {
            if(!IsRunning || disposed)return;
            delta=Mathf.Max(0,delta);
            if(arrival){TickArrival(delta);return;}
            elapsed+=delta;
            if(phase==3)
            {
                Layout();clear.Tick(delta);
                if(!clearLoop && clear.Time>=clear.Duration)
                {clearLoop=true;clear.Play(art.clearLoopAnimation,true);}
                if(elapsed>=clearStartSeconds+art.clearHoldSeconds)Finish();
                return;
            }
            if(phase==0)
            {
                if(!arrival)stage?.SetWavePosition(stageOrigin+Mathf.Clamp01(elapsed/art.runSeconds));
                foreach(var actor in runners)actor.AdvancePresentation(delta);
                float alpha=.55f+.45f*Mathf.Sin(elapsed*5f);
                arrow.color=new Color(1,1,1,alpha);
                if(elapsed<art.runSeconds)return;
                foreach(var actor in runners)actor.EndArrivalPose();runners=Array.Empty<BattlePreviewActor>();
                arrow.gameObject.SetActive(false);
                if(!isBoss){Finish();return;}
                // This original track contains both Warning and BOSS. Its first boss
                // attachment is the source boundary; never prepend its standalone variant.
                Play(art.bossAnimation);bossRevealSeconds=art.bossRevealSeconds;
                if(art.bossWarning)sounds.Play(audio,art.bossWarning);phase=1;return;
            }
            Layout();boss.Tick(delta);
            if(phase==1 && boss.Time>=bossRevealSeconds)
            {if(art.bossEncounter)sounds.Play(audio,art.bossEncounter);phase=2;}
            if(boss.Time>=boss.Duration)Finish();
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
                if(phase==5)stage?.SetEntryRunProgress(elapsed/art.entryRunSeconds);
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
            var root=(phase==3?clear:boss).Root.transform;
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
            foreach(var actor in runners)if(actor)
            {if(arrival&&phase==4)actor.EndPresentationControl();else actor.EndArrivalPose();}
            runners=Array.Empty<BattlePreviewActor>();
            if(IsRunning && phase!=3)stage?.SetWavePosition(stageOrigin);completed=null;
            arrow.gameObject.SetActive(false);boss.Stop();boss.Root.SetActive(false);
            clear.Stop();clear.Root.SetActive(false);clearMask.gameObject.SetActive(false);
            if(encounter!=null){encounter.Stop();encounter.Root.SetActive(false);}
            if(entryTitle)entryTitle.alpha=0;stage?.SetEntryRunProgress(1);
            sounds.FadeOut();
        }
        internal void SetPaused(bool value)=>sounds.SetPaused(value);
        public void Dispose()
        {
            if(disposed)return;Cancel();disposed=true;boss.Dispose();clear.Dispose();encounter?.Dispose();audioOwner.Dispose();
            if(audio)UnityEngine.Object.Destroy(audio.gameObject);
            if(arrow){arrow.gameObject.SetActive(false);UnityEngine.Object.Destroy(arrow.gameObject);}
            if(clearMask)UnityEngine.Object.Destroy(clearMask.gameObject);
        }
    }
}
