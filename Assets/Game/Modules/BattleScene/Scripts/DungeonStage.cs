using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    // Layered world-stage owner. Sprites retain the author's atlas identity; native Spine/CFX
    // layers are evaluated in world space and never baked to a flattened background.
    internal sealed class DungeonStage : IDisposable
    {
        sealed class Layer { internal DungeonStageLayer Art;internal Transform Root;internal Vector3 Origin; }
        sealed class Track { internal ISkeletonPlayer Player;internal float Delay,Speed;internal string Animation;internal bool Loop,Started; }
        readonly DungeonStageArt art;
        readonly Camera camera;
        readonly Transform root;
        readonly List<Layer> layers=new List<Layer>();
        readonly List<Track> tracks=new List<Track>();
        readonly Dictionary<string,BattleSkillPresentationAsset> assets;
        readonly Dictionary<string,SkeletonPlayerSource> sources=new Dictionary<string,SkeletonPlayerSource>(StringComparer.Ordinal);
        readonly System.Random random=new System.Random(1729);
        static readonly int Brightness=Shader.PropertyToID("_PresentationBrightness");
        readonly MaterialPropertyBlock brightnessBlock=new MaterialPropertyBlock();
        Renderer[] brightnessRenderers=Array.Empty<Renderer>();
        float brightness=1f;
        readonly GameObject prior;
        readonly bool priorActive;
        // Registered Damed ground positions in the two 2348-wide combat frames.
        // A single backdrop has no repeating tiles. Budget at most two such
        // displacements across the full route and share them among its runs.
        const float RunWidthFraction=231f/2348f;
        readonly int runCount;
        readonly float backdropHalfWidth;
        // Ground features move 58-59px per 1/15s on a 1320px-high viewport.
        const float GroundSpeed=480f;
        static readonly int RunUv=Shader.PropertyToID("_RunUv");
        float backdropStride,backdropWidth,runScroll;
        float entryDuration=2f,betweenDuration=3.2f;
        internal void SetRunTiming(float entry,float between)
        {
            entryDuration=entry;betweenDuration=between;
        }
        Vector2Int size;
        float baseline,layoutAspect,elapsed,wavePhase,entryRunOffset;
        bool disposed;
        internal GameObject Background=>root.gameObject;
        internal GameObject PriorBackground=>prior;
        internal float WavePosition=>wavePhase;
        internal DungeonStage(DungeonStageArt art,Camera camera,GameObject prior):this(art,camera,prior,1){}
        internal DungeonStage(DungeonStageArt art,Camera camera,GameObject prior,int waveCount)
        {
            if(art==null||!art.stagePrefab||!camera||art.sourcePixel<=0||art.designSize.x<=0||art.designSize.y<=0||
                art.referenceFrame.width<=0||art.referenceFrame.height<=0||art.runDistance<0||
                !float.IsFinite(art.combatBrightness)||art.combatBrightness<0||art.combatBrightness>1)
                throw new InvalidDataException("The dungeon stage requires its original layered presentation.");
            this.art=art;this.camera=camera;this.prior=prior;priorActive=prior&&prior.activeSelf;
            runCount=Mathf.Max(1,waveCount); // Entry plus one run per wave boundary.
            assets=art.assets.ToDictionary(value=>value.source,StringComparer.Ordinal);
            root=UnityEngine.Object.Instantiate(art.stagePrefab).transform;root.name="DungeonStage";
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root.gameObject,camera.gameObject.scene);
            try
            {
                if(prior)prior.SetActive(false);
                foreach(var item in art.layers)
                {
                    var anchor=root.Find(item.path);if(!anchor)throw new InvalidDataException("Missing original dungeon stage layer: "+item.path);
                    layers.Add(new Layer{Art=item,Root=anchor,Origin=anchor.localPosition});
                    int sorting=item.sortingOrder;
                    bool animated=!string.IsNullOrEmpty(item.skeletonSource)||!string.IsNullOrEmpty(item.cfxSource);
                    int repeat=animated&&item.repeatWidth>0?Mathf.CeilToInt(art.designSize.x/item.repeatWidth)+1:0;
                    if(repeat>16)throw new InvalidDataException("The dungeon layer repeat interval exceeds the bounded stage budget: "+item.path);
                    for(int copy=-repeat;copy<=repeat;copy++)
                    {
                        var parent=anchor;
                        if(copy!=0)
                        {
                            parent=new GameObject("Repeat"+(copy+repeat)).transform;parent.SetParent(anchor,false);
                            parent.localPosition=new Vector3(copy*item.repeatWidth*art.sourcePixel/anchor.localScale.x,0,0);
                        }
                        if(!string.IsNullOrEmpty(item.skeletonSource))CreateSkeleton(item.skeletonSource,parent,item.animation,item.loop,0,item.timeScale,sorting);
                        if(!string.IsNullOrEmpty(item.cfxSource))CreateCfx(item.cfxSource,parent,sorting);
                    }
                }
                if(art.coverViewport&&art.runDistance==0&&layers.Count==1&&layers[0].Art.repeatWidth==0&&layers[0].Art.speed==0)
                {
                    // Respect the authored framing (including the enlarged lake
                    // and garden) rather than zooming every source a second time.
                    var layer=layers[0];
                    var image=layer.Root.GetComponent<SpriteRenderer>();
                    if(!image||!image.sprite)throw new InvalidDataException("A whole dungeon backdrop requires a sprite.");
                    var bounds=image.localBounds;
                    float xScale=layer.Root.localScale.x;
                    backdropWidth=bounds.size.x*Mathf.Abs(xScale);
                    float center=layer.Origin.x+bounds.center.x*xScale+(.5f-art.referenceFrame.center.x)*art.designSize.x*art.sourcePixel;
                    backdropHalfWidth=bounds.extents.x*Mathf.Abs(xScale)-Mathf.Abs(center);
                    if(backdropHalfWidth<=0)throw new InvalidDataException("The dungeon backdrop does not span its frame center.");
                }
                brightnessRenderers=root.GetComponentsInChildren<Renderer>(true);
                Layout();Tick(0);
            }
            catch{Dispose();throw;}
        }
        SkeletonPlayerSource Source(string id)
        {
            if(sources.TryGetValue(id,out var value))return value;
            if(!assets.TryGetValue(id,out var input)||!input.document||!input.atlas||input.pageNames==null||input.pages==null||input.pages.Length!=input.pageNames.Length)
                throw new InvalidDataException("Incomplete original dungeon stage skeleton: "+id);
            var pages=new Dictionary<string,Texture2D>(StringComparer.Ordinal);
            for(int i=0;i<input.pageNames.Length;i++)pages.Add(input.pageNames[i],input.pages[i]);
            value=new SkeletonPlayerSource(input.document.text,input.atlas.text,pages,input.premultipliedAlpha,art.sourcePixel);
            sources.Add(id,value);return value;
        }
        void CreateSkeleton(string id,Transform parent,string animation,bool loop,float delay,float speed,int order)
        {
            if(speed<=0||delay<0)throw new InvalidDataException("Invalid original stage timeline.");
            var player=new SkeletonPlayerFactory().Create(Source(id),parent);
            try
            {
                if(string.IsNullOrEmpty(animation))animation=player.Animations.Any(a=>a.Name=="idle")?"idle":"animation";
                if(!player.Animations.Any(a=>a.Name==animation))throw new InvalidDataException("Missing original stage animation: "+id+"/"+animation);
                var renderer=player.Root.GetComponent<MeshRenderer>();renderer.sortingOrder=order;
                tracks.Add(new Track{Player=player,Delay=delay,Speed=speed,Animation=animation,Loop=loop});player.Root.SetActive(false);
            }
            catch{player.Dispose();throw;}
        }
        void CreateCfx(string id,Transform anchor,int sorting)
        {
            if(!assets.TryGetValue(id,out var input)||!input.document)throw new InvalidDataException("Missing original dungeon stage CFX: "+id);
            var parts=JObject.Parse(input.document.text)["primitive"] as JArray;
            if(parts==null||parts.Count==0)throw new InvalidDataException("The original stage CFX has no primitives: "+id);
            int ordinal=0;
            foreach(var part in parts.OfType<JObject>())
            {
                if((string)part["format"]!="spine")throw new InvalidDataException("Unsupported original stage CFX primitive: "+id);
                var group=new GameObject("StageSpark"+(++ordinal)).transform;group.SetParent(anchor,false);
                group.localPosition=new Vector3(Number(part,"x"),Number(part,"y"),0)*art.sourcePixel;
                group.localRotation=Quaternion.Euler(0,0,-Number(part,"rotate"));group.localScale=Vector3.one*Number(part,"scale",1);
                CreateSkeleton("effect/"+(string)part["source"]+".scsp",group,(string)part["ani"],Number(part,"loop")!=0,
                    Number(part,"delay")/1000f,Number(part,"timeScale",1),sorting+ordinal);
            }
        }
        float Number(JObject value,string key,float fallback=0)
        {
            var token=value[key];if(token==null)return fallback;
            var text=token.ToString();var parts=text.Split('~');
            if(parts.Length is <1 or >2)throw new InvalidDataException("Invalid original stage range: "+key);
            float first=float.Parse(parts[0],CultureInfo.InvariantCulture);
            float result=parts.Length==1?first:first+(float)random.NextDouble()*(float.Parse(parts[1],CultureInfo.InvariantCulture)-first);
            if(!float.IsFinite(result))throw new InvalidDataException("Non-finite original stage range: "+key);return result;
        }
        void Layout()
        {
            float view=camera.GetComponent<BattlePreviewViewport>().BaselineSize;
            float aspect=camera.aspect;
            if(size==new Vector2Int(Screen.width,Screen.height)&&Mathf.Approximately(view,baseline)&&Mathf.Approximately(aspect,layoutAspect))return;
            size=new Vector2Int(Screen.width,Screen.height);baseline=view;layoutAspect=aspect;
            float height=art.designSize.y*art.sourcePixel*art.referenceFrame.height;
            float scale=2*view/height;
            if(art.coverViewport)
            {
                float width=art.designSize.x*art.sourcePixel*art.referenceFrame.width;
                scale=Mathf.Max(scale,2*view*aspect/width);
                if(backdropHalfWidth>0)
                {
                    float travel=2*view*aspect*RunWidthFraction*Mathf.Min(2,runCount);
                    scale=Mathf.Max(scale,(view*aspect+Mathf.Abs(art.cameraOffset.x)+travel*.5f)/backdropHalfWidth);
                    backdropStride=travel/(scale*runCount);
                }
            }
            root.localScale=Vector3.one*scale;
            root.position=new Vector3((.5f-art.referenceFrame.center.x)*art.designSize.x*art.sourcePixel*scale+art.cameraOffset.x,
                (.5f-art.referenceFrame.center.y)*art.designSize.y*art.sourcePixel*scale+art.cameraOffset.y,0);
        }
        internal void Tick(float delta)
        {
            if(disposed)return;Layout();elapsed+=Mathf.Max(0,delta);
            foreach(var track in tracks)
            {
                if(!track.Started&&elapsed>=track.Delay){track.Started=true;track.Player.Root.SetActive(true);track.Player.Play(track.Animation,track.Loop);track.Player.Tick(Mathf.Max(0,elapsed-track.Delay)*track.Speed);}
                else if(track.Started)track.Player.Tick(Mathf.Max(0,delta)*track.Speed);
            }
            Pose();ApplyBrightness();
        }
        // This is project display calibration for the encounter phase, independent
        // of actor target emphasis and of the original stage textures/tint/alpha.
        internal void SetCombatPhase(bool combat)
        {
            if(disposed)return;
            float value=combat?art.combatBrightness:1f;
            brightness=QualitySettings.activeColorSpace==ColorSpace.Linear?Mathf.GammaToLinearSpace(value):value;
            ApplyBrightness();
        }
        void ApplyBrightness()
        {
            foreach(var renderer in brightnessRenderers)
            {
                if(!renderer)continue;
                brightnessBlock.Clear();renderer.GetPropertyBlock(brightnessBlock);
                brightnessBlock.SetFloat(Brightness,brightness);
                if(backdropHalfWidth>0)brightnessBlock.SetVector(RunUv,new Vector4(runScroll,1,0,0));
                renderer.SetPropertyBlock(brightnessBlock);
            }
        }
        internal void SetWavePosition(float phase){wavePhase=Mathf.Max(0,phase);entryRunOffset=0;Pose();}
        internal void SetEntryRunProgress(float progress){entryRunOffset=Mathf.Clamp01(progress)-1;Pose();}
        void Pose()
        {
            float runTime=wavePhase*betweenDuration+entryRunOffset*entryDuration;
            if(backdropHalfWidth>0)
            {
                // Absolute run progress also restores the same crop after a seek
                // or resize. Never wrap or turn back at a wave boundary.
                float progress=Mathf.Clamp(wavePhase+entryRunOffset+1,0,runCount);
                layers[0].Root.localPosition=layers[0].Origin+Vector3.left*((progress-runCount*.5f)*backdropStride);
                // Subtract the travel already supplied by the crop. Restore the original
                // first encounter framing exactly on entry, resize and replay seek.
                float travel=runTime*GroundSpeed/720f*(2*baseline)/root.localScale.x;
                runScroll=(travel-(progress-1)*backdropStride)/backdropWidth;
                return;
            }
            foreach(var layer in layers)
            {
                // The reference floor is Layer18 (parallax 1.942). Preserve the relative
                // motion of the other layers and their independent time-based drift.
                float offset=(art.runDistance>0?runTime*GroundSpeed/1.942f:0)*art.sourcePixel*layer.Art.parallax+layer.Art.speed*elapsed;
                if(layer.Art.repeatWidth>0)offset=Mathf.Repeat(offset,layer.Art.repeatWidth*art.sourcePixel);
                layer.Root.localPosition=layer.Origin+Vector3.left*offset;
            }
        }
        internal void SetPaused(bool value){foreach(var track in tracks)track.Player.Pause(value);}
        public void Dispose()
        {
            if(disposed)return;brightness=1f;ApplyBrightness();disposed=true;
            foreach(var track in tracks)track.Player.Dispose();tracks.Clear();
            if(prior)prior.SetActive(priorActive);
            if(root){root.gameObject.SetActive(false);UnityEngine.Object.Destroy(root.gameObject);}
        }
    }
}
