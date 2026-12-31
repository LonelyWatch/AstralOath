using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json.Linq;
using AstralOath.Client.Core.Rendering;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Client.BattleScene
{
    // Owns presentation only. Source descriptors use milliseconds; Tick receives seconds.
    public sealed partial class BattleCinematicStage : IDisposable
    {
        private const float CutinClockTolerance = .000001f;

        private sealed class Layer
        {
            public GameObject Root;
            public Mesh Mesh;
            public Material Material;
            public JObject Node;
            public float Start;
            public float Duration;
            public float Stop = -1f;
            public BattleSkillPresentationAsset Cutin;
            public bool IsCutinCurtain;
            public float HatchAspect;
        }

        private readonly Camera camera;
        private readonly BattleSourcePostEffect postEffects;
        private readonly Action<bool> cinematicChanged;
        private readonly GameObject background;
        private readonly List<Layer> layers = new List<Layer>();
        private readonly Dictionary<Renderer, bool> layoutVisibility = new Dictionary<Renderer, bool>();
        private Transform[] participants;
        private Transform caster;
        private Vector3? parkedCasterAnchor;
        private Transform[] targets;
        private Vector3 originalPosition;
        private float originalSize;
        private Color originalClear;
        private bool originalBackground;
        private bool running;
        private bool hidden;
        internal bool CoversActors { get; private set; }
        private float time;
        private float cutinTime;
        private (Vector3 From, int Location, Vector3 Offset, float GroundOffset, float Start, float Duration,
            string Curve, bool FollowCaster)? pan;
        private Vector3 basePosition;
        private int activeFocusLocation;
        private Vector3 activeFocusOffset;
        private float requestedSize;
        private float activeGroundOffset;
        private bool hasFocus;
        private readonly Dictionary<Transform, float> groundOffsets = new Dictionary<Transform, float>();
        private Bounds mapBounds;
        private bool hasMapBounds;
        private (float From, float To, float Start, float Duration, string Curve)? zoom;
        private Texture2D[] hatchTextures;

        public BattleCinematicStage(Camera camera, Action<bool> cinematicChanged, GameObject background)
        {
            this.camera = camera;
            postEffects = new BattleSourcePostEffect(camera);
            this.cinematicChanged = cinematicChanged;
            this.background = background;
        }

        public bool PlayPostEffect(JObject node, JObject[] modulators) => running && postEffects.Play(node, modulators);

        public void SetHatchTextures(Texture2D[] textures) => hatchTextures = textures;
        public void SetParticipants(Transform[] actors) => participants = actors;
        internal Func<Vector3?> SharedFormationOrigin { get; set; }

        internal Renderer ActiveWhiteFlash(int guid)
        {
            if (!running) return null;
            Renderer flash = null;
            foreach (var layer in layers)
            {
                if ((string)layer.Node?["etty"] != "DARK" || Number(layer.Node, "globalZ") <= 0f ||
                    !layer.Root || !layer.Root.activeInHierarchy) continue;
                if (flash || (int?)layer.Node["guid"] != guid || (string)layer.Node["color"] != "255,255,255,255")
                    return null;
                flash = layer.Root.GetComponent<MeshRenderer>();
                if (!flash || !flash.enabled || !ReferenceEquals(flash.sharedMaterial, layer.Material) ||
                    !VerifiedPlaneShader(layer.Material, true)) return null;
            }
            return flash;
        }

        // Only an explicit primitive global above every live owned DARK is proven here.
        // No inherited/global aliases, actor mutation or general engine-Z reconstruction.
        internal SourceLayerAnchor? ResolveSourceGlobalPlane(float global,Renderer effect,Func<Material,bool> owns) =>
            ResolveEffectPlane(global,effect,owns,null);

        // 解析外部特效相对遮罩的绘制层。float global 为源深度，Renderer effect 为渲染器，
        // Func<Material,bool> owns 检查材质归属，string skill 为演出标识。返回 SourceLayerAnchor?，空值保留原层。
        internal SourceLayerAnchor? ResolveEffectPlane(float global,Renderer effect,Func<Material,bool> owns,string skill)
        {
            if(!running)return null;
            if(!float.IsFinite(global)||global<=0f)throw new InvalidOperationException("Unverified source primitive global depth.");
            var candidates=layers.Where(layer=>(string)layer.Node?["etty"]=="DARK"&&layer.Node?["globalZ"]!=null&&Number(layer.Node,"globalZ")>0f&&layer.Root&&layer.Root.activeInHierarchy).ToArray();
            if(candidates.Length==0)return null;
            var values=candidates.Select(layer=>Number(layer.Node,"globalZ")).ToArray();
            if(values.Any(value=>!float.IsFinite(value)||value<=0f))throw new InvalidOperationException("Unverified source DARK depth.");
            if(global<values.Min())return null;
            if(global<=values.Max())
            {
                const string white="255,255,255,255", black="0,0,0,255";
                // Layer layer 为当前遮幕，int id、float depth、string color、float? localDepth 为源节点编号、全局层、颜色和局部层。
                // 返回 bool，只接受对应技能图中已核对的前景遮幕，新增遮幕或层级变化仍需诊断。
                static bool Matches(Layer layer,int id,float depth,string color,float? localDepth=-1f) =>
                    (int?)layer.Node["guid"]==id && (localDepth.HasValue ? Number(layer.Node,"localZ")==localDepth.Value : layer.Node["localZ"]==null) &&
                    Number(layer.Node,"globalZ")==depth && (string)layer.Node["color"]==color;

                if(candidates.Length==1 && global==values[0])
                {
                    var layer=candidates[0];
                    bool covered=skill switch
                    {
                        "c_violetto_m_skill_03" => Matches(layer,24,1f,black) || Matches(layer,38,1f,white),
                        "c_celine_skill_03" => Matches(layer,29,1f,white),
                        "c_celine_skill_02" => Matches(layer,32,1f,white),
                        "c_politis_skill_03" => Matches(layer,12,1f,white),
                        "c_tywin_m_skill_03" => Matches(layer,28,1f,white),
                        "c_roenna_skill_03" => Matches(layer,18,1f,white),
                        "c_bellona_a01_skill_03" => Matches(layer,29,999f,black),
                        // 冲锋收尾的白幕盖住同层尾粒子。两版演出的遮幕均未指定局部层。
                        "c_krau_skill_03" => Matches(layer,44,1f,white,null),
                        "c_krau_skill_03_2" => Matches(layer,53,1f,white,null),
                        _ => false
                    };
                    if(covered)return null;
                }
                // 苏琳的第 46 号尾粒子在双幕重叠时保留原层。黑幕退场后，按已有规则投影到红幕上方。
                if(skill=="c_surin_m_skill_03" && global==900f && candidates.Length==2 &&
                    candidates.Any(layer=>Matches(layer,27,999f,black)) &&
                    candidates.Any(layer=>Matches(layer,47,800f,"209,56,0,255")))return null;
                throw new InvalidOperationException("Equal/between source DARK planes have no proven external mapping.");
            }
            if(!effect||owns==null)throw new InvalidOperationException("Missing owned effect renderer for source plane.");
            var effects=effect.sharedMaterials;
            if(effects.Length==0||effects.Any(material=>!material||!owns(material)||!VerifiedPlaneShader(material,false)))
                throw new InvalidOperationException("Effect material ownership/shader cannot prove source plane compatibility.");
            SourceLayerAnchor? result=null;
            foreach(var layer in candidates)
            {
                var renderer=layer.Root.GetComponent<MeshRenderer>();
                var materials=renderer?renderer.sharedMaterials:Array.Empty<Material>();
                if(!renderer||!renderer.enabled||materials.Length!=1||!ReferenceEquals(materials[0],layer.Material)||
                    !VerifiedPlaneShader(layer.Material,true)||renderer.sortingLayerID!=effect.sortingLayerID||renderer.sortingOrder>=29999)
                    throw new InvalidOperationException("Source DARK renderer/material/band is not independently verified.");
                var anchor=new SourceLayerAnchor(renderer.sortingLayerID,renderer.sortingOrder,layer.Material.renderQueue);
                if(result.HasValue&&!result.Value.Equals(anchor))throw new InvalidOperationException("Multiple source DARK planes have incompatible physical anchors.");
                result=anchor;
            }
            return result;
        }
        static bool VerifiedPlaneShader(Material material,bool plane)
        {
            if(!material||!material.shader||material.renderQueue<2501||material.renderQueue>4999)return false;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(material))return false;
#endif
            string name=material.shader.name;
            // These exact project shaders have independent URP Spine/particle queue evidence.
            return plane?name=="AstralOath/CharacterLabUnlit":name=="AstralOath/Skeleton"||name=="AstralOath/CharacterLabUnlit";
        }


        public void Begin(Transform actor, Transform[] recipients, bool hideHud)
        {
            var inherited = pendingHandoff;
            pendingHandoff = null;
            Reset();
            if (!camera) return;

            caster = actor;
            targets = recipients ?? Array.Empty<Transform>();
            originalPosition = inherited?.Position ?? camera.transform.position;
            originalSize = inherited?.Size ?? camera.orthographicSize;
            originalClear = inherited?.Clear ?? camera.backgroundColor;
            originalBackground = inherited?.Background ?? (background && background.activeSelf);
            backgroundTransition = inherited?.Transition ?? new BackgroundTransition(camera, background, originalBackground, originalClear);
            time = 0f;
            cutinTime = 0f;
            basePosition = camera.transform.position;
            requestedSize = camera.orthographicSize;
            hasFocus = false;
            groundOffsets.Clear();
            foreach (var participant in targets.Concat(new[] { caster }).Where(item => item).Distinct())
                groundOffsets[participant] = originalPosition.y - participant.position.y;
            CaptureViewport();
            if (inherited == null) CaptureBackdrop();
            else AdoptBackdrop(inherited);
            running = true;
            hidden = hideHud;
            if (hidden) cinematicChanged?.Invoke(true);
        }

        // node 为 JObject 演出节点。返回 void，执行布局、背景与镜头指令，连续跟拍时保留原焦点。
        public void Play(JObject node)
        {
            if (!running) return;
            switch ((string)node["etty"])
            {
                case "CAM":
                    closingPair = null;
                    int location = (int?)node["location"] ?? 0;
                    if (location is 5 or 12 or 16 or 31 or 32 or 41 or 42 ||
                        (location == 2 && targets.Length == 1)) RevealLayoutTargets();

                    bool followCaster = hasFocus && activeFocusLocation == 1 && location == 1;
                    float ground = GroundOffset(location);
                    float facing = caster && caster.TryGetComponent<BattlePreviewActor>(out var actor) ? actor.FacingDirection : 1f;
                    Vector3 offset = new Vector3(Number(node, "x") * .01f * facing, Number(node, "y") * .01f, 0f);
                    hasFocus = false;
                    if (Number(node, "time") <= 0f)
                    {
                        activeFocusLocation = location;
                        activeFocusOffset = offset;
                        activeGroundOffset = ground;
                        hasFocus = true;
                        basePosition = Framed(FocusPoint(location, offset), ground);
                        pan = null;
                    }
                    else
                        pan = (camera.transform.position - shakeOffset, location, offset, ground, time,
                            Number(node, "time") / 1000f, (string)node["curve"], followCaster);
                    break;
                case "ZOOM":
                    float targetSize = originalSize / Mathf.Max(.01f, Number(node, "scale", 1f));
                    if (Number(node, "time") <= 0f)
                    {
                        requestedSize = targetSize;
                        zoom = null;
                    }
                    else
                    {
                        zoom = (EffectiveSize(), targetSize, time,
                            Number(node, "time") / 1000f, (string)node["curve"]);
                    }
                    break;
                case "LAYOUT":
                    ApplyLayout(node);
                    break;
                case "BGSHOW":
                    if ((bool?)node["show"] == true) FrameConcert = false;
                    // Ordinary summon banners retain their configured stage behind the action.
                    // The combat, replay and cut-in curtains keep their source behavior.
                    float brightness = (bool?)node["show"] == true ? 1f : KeepDimStage ? .34f : 0f;
                    backgroundTransition.Set(brightness, Number(node, "time") / 1000f);
                    break;
                case "DARK":
                    int darkOrder = Number(node, "globalZ", -1f) > 0f ? 91 : -20;
                    var dark = AddLayer("DARK " + ((string)node["id"] ?? (string)node["guid"]), darkOrder, "CharacterLabUnlit");
                    dark.Node = node;
                    dark.Duration = Number(node, "duration", -1f) / 1000f;
                    dark.Material.mainTexture = Texture2D.whiteTexture;
                    break;
                case "STOP":
                    postEffects.Stop((string)node["targetId"]);
                    foreach (var layer in layers.Where(item => (string)item.Node?["id"] == (string)node["targetId"]))
                        layer.Stop = time;
                    break;
                case "BGHATCH":
                    if (hatchTextures == null || hatchTextures.Length != 3 || hatchTextures.Any(item => !item))
                    {
                        Debug.LogWarning("Missing original BGHATCH textures.");
                        break;
                    }
                    var hatch = AddLayer("BGHATCH", -19, "BattleCinematicHatch");
                    hatch.Node = node;
                    hatch.Duration = Number(node, "time") / 1000f;
                    hatch.Material.SetTexture("_MainTex", hatchTextures[0]);
                    hatch.Material.SetTexture("_Texture1", hatchTextures[1]);
                    hatch.Material.SetTexture("_Texture2", hatchTextures[2]);
                    for (int index = 0; index < 3; index++)
                        hatch.Material.SetColor("_FragColor" + index, ColorValue((string)node["color" + index]));
                    break;
            }
            ApplyCameraPose();
            UpdateLayers();
        }

        private void ApplyLayout(JObject node)
        {
            int mode = (int?)node["mode"] ?? 0;
            if (mode == 1)
            {
                FrameSourceCast = false;
                FrameConcert = false;
                objectShotCrop = 1f;
                RestoreLayout();
                return;
            }
            if (mode != 0) return;

            // This is the project's source-guided focus rule. Exact source layout coordinates and
            // fade/movement curves are not established. Keep slots and skeleton lifetimes intact.
            // away_x is measured from the shot centre in 1280-wide source coordinates.
            // Positive staging beyond the right edge is already offscreen in the caster shot.
            float away = Number(node, "away_x");
            bool casterOnly = (bool?)node["alone"] == true || away > 640f || away <= -1280f;
            RestoreLayout();
            foreach (var participant in participants ?? targets)
            {
                if (!participant || ContainsActor(participant, caster)) continue;
                if (!casterOnly && targets.Any(target => ContainsActor(participant, target))) continue;
                HideLayoutParticipant(participant);
            }
        }

        private void HideLayoutParticipant(Transform participant)
        {
            foreach (var renderer in participant.GetComponentsInChildren<Renderer>(true))
            {
                if (!layoutVisibility.ContainsKey(renderer))
                    layoutVisibility.Add(renderer, renderer.enabled);
                renderer.enabled = false;
            }
        }

        internal void HoldCasterShot(JObject layout)
        {
            ApplyLayout(layout);
            foreach (var participant in participants ?? targets)
                if (participant && !ContainsActor(participant, caster) &&
                    targets.Any(target => ContainsActor(participant, target)))
                    HideLayoutParticipant(participant);
        }

        internal void HideCasterUntilLayoutReset()
        {
            if (running && caster) HideLayoutParticipant(caster);
        }

        internal void RevealLayoutTargets()
        {
            // away_x is currently represented by a temporary offscreen visibility mask,
            // not by moving authoritative slots. A target-focused shot must release that
            // mask before drawing impacts; the source LAYOUT reset comes only at the end.
            if (layoutVisibility.Count == 0) return;
            foreach (var participant in participants ?? targets)
            {
                if (!participant || !targets.Any(target => ContainsActor(participant, target))) continue;
                foreach (var renderer in participant.GetComponentsInChildren<Renderer>(true))
                {
                    if (!layoutVisibility.TryGetValue(renderer, out bool original)) continue;
                    renderer.enabled = original;
                    layoutVisibility.Remove(renderer); // Release only what this stage hid.
                }
            }
        }

        private static bool ContainsActor(Transform participant, Transform actor) =>
            actor && (actor == participant || actor.IsChildOf(participant));

        public void PlayCutin(BattleSkillPresentationAsset asset) => PlayCutinWithNode(asset, null);

        public void PlayCutinWithNode(BattleSkillPresentationAsset asset, JObject node)
        {
            if (!running || asset?.document == null) return;
            var descriptor = JObject.Parse(asset.document.text);
            if (asset.pages == null || asset.pages.Length != ((JArray)descriptor["frames"]).Count)
                throw new InvalidOperationException("Incomplete original CUTIN frames: " + asset.source);

            float duration = CutinDuration(descriptor);
            string curtainColor = (string)node?["curtain_color"];
            if (string.IsNullOrEmpty(curtainColor)) curtainColor = "0,0,0,255";
            float curtainOpacity = Mathf.Clamp01(Number(node, "curtain_opacity", 1f));
            var curtainTint = ColorValue(curtainColor);
            if (curtainTint.a * curtainOpacity > 0f)
            {
                // Source curtain composites behind transparent Cut-in pixels, including ordinary
                // HUD. Pause controls remain above both at 31000; world actors retain visibility.
                var curtain = AddLayer("Cut-in curtain " + asset.source, 29999, "CharacterLabUnlit");
                curtain.Root.layer = 5;
                curtain.IsCutinCurtain = true;
                curtain.Start = cutinTime;
                curtain.Duration = duration;
                curtain.Node = new JObject { ["color"] = curtainColor, ["opacity"] = curtainOpacity };
                curtain.Material.mainTexture = Texture2D.whiteTexture;
            }
            bool onBlack = curtainTint.r == 0f && curtainTint.g == 0f && curtainTint.b == 0f &&
                curtainTint.a == 1f && curtainOpacity == 1f;
            var layer = AddLayer("CUTIN " + asset.source, 30000, onBlack ? "CharacterCutinBlack" : "CharacterLabUnlit",
                onBlack ? asset.blackCurtainShader : null);
            // CUTIN remains a single overlay above the captured world and is excluded from sprite blur.
            layer.Root.layer = 5;
            layer.Cutin = asset;
            if ((bool?)node?["disableAutoFlipX"] != true && caster &&
                caster.TryGetComponent<BattlePreviewActor>(out var actor) && actor.FacingDirection < 0f)
                layer.Mesh.uv = new[] { Vector2.right, Vector2.zero, Vector2.up, Vector2.one };
            layer.Start = cutinTime;
            layer.Node = descriptor;
            layer.Duration = duration;
            // Ras cuts to white over the last two translucent frames. Use the cut-in
            // clock across the splice without extending the time the stage is paused.
            if ((string)node?["args"] == "sk_c1001_3")
            {
                var flash = AddLayer("Ras cut-in flash", 30001, "CharacterLabUnlit");
                flash.Root.layer = 5;
                flash.IsCutinCurtain = true;
                flash.Start = cutinTime + duration - .20f;
                flash.Duration = .40f;
                flash.Node = new JObject { ["color"] = "255,255,255,255", ["fadeIn"] = 110, ["fadeOut"] = 160 };
                flash.Material.mainTexture = Texture2D.whiteTexture;
            }
            UpdateLayers();
        }

        public static float CutinDuration(JObject descriptor) =>
            descriptor?["frames"]?.Sum(frame => (float?)frame["durationSeconds"] ?? 0f) ?? 0f;

        public float CutinRemainingSeconds
        {
            get
            {
                float remaining = 0f;
                foreach (var layer in layers)
                    if (layer.Cutin != null)
                        remaining = Mathf.Max(remaining, layer.Duration - (cutinTime - layer.Start));
                return remaining > CutinClockTolerance ? remaining : 0f;
            }
        }

        // Cut-in consumes wall time while source-clock motion, DARK and world effects are paused.
        public void TickCutin(float delta)
        {
            if (!running || !camera) return;
            UpdateViewport();
            cutinTime += Mathf.Max(0f, delta);
            UpdateLayers();
        }

        // delta 为 float 本帧流逝的演出秒数。返回 void，推进缩放、回场镜头、震屏和画面特效。
        public void Tick(float delta)
        {
            if (!running || !camera) return;
            UpdateViewport();
            time += Mathf.Max(0f, delta);
            cutinTime += Mathf.Max(0f, delta);
            backgroundTransition.Tick(Mathf.Max(0f, delta));
            if (zoom is { } scale)
            {
                float progress = Progress(scale.Start, scale.Duration);
                requestedSize = Mathf.LerpUnclamped(scale.From, scale.To, Curve(progress, scale.Curve));
                if (progress >= 1f) zoom = null;
            }
            camera.orthographicSize = EffectiveSize();
            if (pan is { } move)
            {
                float progress = Progress(move.Start, move.Duration);
                basePosition = Vector3.LerpUnclamped(move.From, Framed(FocusPoint(move.Location, move.Offset), move.GroundOffset), Curve(progress, move.Curve));
                // 只处理跨过回场节点的同步推拉镜头。下一条 CAM / ZOOM 从已平滑的实际构图接管。
                if (move.Location == 32 && ReturnFrameAt > move.Start && ReturnFrameAt < move.Start + move.Duration &&
                    zoom is { } lens && Mathf.Approximately(lens.Start, move.Start))
                    EaseReturningShot(move.Start, move.Offset.x);
                if (progress >= 1f)
                {
                    activeFocusLocation = move.Location; activeFocusOffset = move.Offset; activeGroundOffset = move.GroundOffset; hasFocus = true; pan = null;
                }
            }
            else if (hasFocus) basePosition = Framed(FocusPoint(activeFocusLocation, activeFocusOffset), activeGroundOffset);
            TickShakes(delta);
            ApplyCameraPose();
            postEffects.Tick(delta);
            UpdateLayers();
        }

        // displacement 为 Vector3 双人跟拍中施法者本帧的世界位移。返回 void，仅平移同一跟拍目标的插值起点。
        internal void MoveDuelPanOrigin(Vector3 displacement)
        {
            if (pan is not { } move || !move.FollowCaster) return;
            // 终点由 FocusPoint 实时采样。起点跟随同一角色，曲线只插值构图偏移，震屏和镜头深度保持独立。
            move.From += new Vector3(displacement.x, displacement.y, 0f);
            pan = move;
        }

        internal void SetCasterParked(bool parked)
        {
            if (!parked) parkedCasterAnchor = null;
            else if (caster) parkedCasterAnchor ??= caster.position;
        }

        private Vector3 Anchor(int location)
        {
            if (location == 0) return originalPosition;
            Vector3 casterAnchor = parkedCasterAnchor ?? (caster ? caster.position : originalPosition);
            if ((location == 1 || location == 11) && caster) return casterAnchor;
            if (location == 32 && SharedFormationOrigin != null)
            {
                Vector3? center = SharedFormationOrigin();
                if (center.HasValue) return center.Value;
                Debug.LogWarning("Unoccupied cinematic CAM location 32");
                return casterAnchor;
            }
            var live = targets.Where(item => item).ToArray();
            if (live.Length == 0) return casterAnchor;
            if (location == 2 && targets.Length == 1) return live[0].position;
            if (location == 31 && caster) return (casterAnchor + live[0].position) * .5f;
            if (location == 32 || location == 41 || location == 42)
                return live.Aggregate(Vector3.zero, (sum, item) => sum + item.position) / live.Length;
            if (location == 5 || location == 12 || location == 16) return live[0].position;

            Debug.LogWarning("Unmapped cinematic CAM location " + location);
            return originalPosition;
        }

        private Layer AddLayer(string name, int order, string shaderName, Shader bundledShader = null)
        {
            var shader = bundledShader ? bundledShader : Resources.Load<Shader>(shaderName);
            if (!shader) throw new InvalidOperationException("Missing cinematic shader " + shaderName);

            var item = new Layer
            {
                Root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(name), typeof(MeshFilter), typeof(MeshRenderer)),
                Start = time,
                Duration = -1f,
                Mesh = new Mesh { name = "Battle cinematic quad" },
                Material = new Material(shader)
            };
            item.Root.transform.SetParent(camera.transform, false);
            item.Root.transform.localPosition = new Vector3(0f, 0f, 2f);
            item.Mesh.vertices = new[]
            {
                new Vector3(-.5f, -.5f), new Vector3(.5f, -.5f),
                new Vector3(.5f, .5f), new Vector3(-.5f, .5f)
            };
            item.Mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            item.Mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            item.Mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            item.Root.GetComponent<MeshFilter>().sharedMesh = item.Mesh;
            var renderer = item.Root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = item.Material;
            renderer.sortingOrder = order;
            layers.Add(item);
            return item;
        }

        private void UpdateLayers()
        {
            CoversActors = false;
            foreach (var layer in layers.ToArray())
            {
                float elapsed = (layer.Cutin != null || layer.IsCutinCurtain ? cutinTime : time) - layer.Start;
                float fadeOut = Mathf.Max(0f, Number(layer.Node, "fadeOut") / 1000f);
                bool dark = (string)layer.Node?["etty"] == "DARK";
                // DARK duration ends its hold; fadeOut is a separate interval. CUTIN and
                // BGHATCH retain their source total durations and their own clock semantics.
                float lifetime = layer.Duration + (dark ? fadeOut : 0f);
                // Compare against the same tolerance as the wall-clock boundary. A residue
                // smaller than one float step at this timestamp cannot hold the source clock.
                float tolerance = layer.Cutin != null || layer.IsCutinCurtain ? CutinClockTolerance : 0f;
                if ((layer.Duration >= 0f && elapsed >= lifetime - tolerance) ||
                    (layer.Stop >= 0f && time >= layer.Stop + fadeOut))
                {
                    Release(layer);
                    layers.Remove(layer);
                    continue;
                }

                float height = camera.orthographicSize * 2f;
                float aspect = layer.Cutin != null
                    ? Number(layer.Node, "width", 1280f) / Number(layer.Node, "height", 720f)
                    : camera.aspect;
                if (layer.Cutin != null) height *= Mathf.Max(1f, camera.aspect / aspect);
                layer.Root.transform.localScale = new Vector3(height * aspect, height, 1f);
                if (layer.Cutin != null)
                {
                    int frame = 0;
                    foreach (var entry in layer.Node["frames"])
                    {
                        float duration = (float)entry["durationSeconds"];
                        if (elapsed < duration) break;
                        elapsed -= duration;
                        frame++;
                    }
                    layer.Material.mainTexture = layer.Cutin.pages[Mathf.Min(frame, layer.Cutin.pages.Length - 1)];
                    continue;
                }

                float alpha = Number(layer.Node, "opacity", 1f);
                float fadeIn = Number(layer.Node, "fadeIn") / 1000f;
                if (fadeIn > 0f) alpha *= Mathf.Clamp01(elapsed / fadeIn);
                float fadeStart = layer.Duration >= 0f
                    ? layer.Duration - (dark ? 0f : fadeOut) : float.PositiveInfinity;
                if (layer.Stop >= 0f) fadeStart = Mathf.Min(fadeStart, layer.Stop - layer.Start);
                if (fadeOut > 0f)
                    alpha *= Mathf.Clamp01(1f - (elapsed - fadeStart) / fadeOut);
                else if (elapsed >= fadeStart) alpha = 0f;
                Color color = dark || layer.IsCutinCurtain
                    ? ColorValue((string)layer.Node["color"])
                    : Color.white;
                if ((dark || layer.IsCutinCurtain) && QualitySettings.activeColorSpace == ColorSpace.Linear)
                    color = color.linear;
                color.a *= alpha;
                // Only foreground DARK is composited on top of the world. Backdrop
                // fades and translucent lighting must not stall the defeat pose.
                if (dark && Number(layer.Node, "globalZ") > 0f && color.a >= .95f) CoversActors = true;
                layer.Mesh.colors = new[] { color, color, color, color };
                if ((string)layer.Node?["etty"] == "BGHATCH")
                {
                    if (layer.HatchAspect != aspect)
                    {
                        layer.HatchAspect = aspect;
                        // Inverse of the source sprite's clockwise rotation and uniform scale.
                        // Rotate UVs in the 720-high stage pixel space; the quad still covers all four corners.
                        float radians = Mathf.Deg2Rad * Number(layer.Node, "rotate");
                        float cosine = Mathf.Cos(radians), sine = Mathf.Sin(radians);
                        float halfHeight = 360f / Mathf.Max(.001f, Number(layer.Node, "scale", 1f));
                        var sourceTexture = layer.Material.mainTexture;
                        var texelSize = new Vector2(1f / sourceTexture.width, 1f / sourceTexture.height);
                        var halfRight = Vector2.Scale(new Vector2(cosine, sine), texelSize) * (halfHeight * aspect);
                        var halfUp = Vector2.Scale(new Vector2(-sine, cosine), texelSize) * halfHeight;
                        var center = Vector2.one * .5f;
                        layer.Mesh.uv = new[] { center - halfRight - halfUp, center + halfRight - halfUp,
                            center + halfRight + halfUp, center - halfRight + halfUp };
                    }
                    layer.Material.SetVector("_Option", new Vector4(
                        elapsed * Number(layer.Node, "speed0"),
                        elapsed * Number(layer.Node, "speed1"),
                        elapsed * Number(layer.Node, "speed2"), 0f));
                }
            }
        }

        // Solve x(t) for the source cubic Bezier, then evaluate y(t); preserve overshoot in y.
        public static float Curve(float progress, string curve) =>
            progress > 0f && progress < 1f && TryParseCurve(curve, out var points)
                ? EvaluateCurve(progress, points)
                : progress;

        internal static bool TryParseCurve(string curve, out Vector4 points)
        {
            points = default;
            if (string.IsNullOrEmpty(curve)) return false;
            var values = curve.Split(',');
            if (values.Length != 4) return false;
            for (int i = 0; i < values.Length; i++)
            {
                if (!float.TryParse(values[i], NumberStyles.Float, CultureInfo.InvariantCulture, out float value) ||
                    !float.IsFinite(value)) return false;
                points[i] = value;
            }
            return true;
        }

        internal static float EvaluateCurve(float progress, Vector4 points)
        {
            if (progress <= 0f || progress >= 1f) return progress;
            float low = 0f;
            float high = 1f;
            for (int index = 0; index < 20; index++)
            {
                float t = (low + high) * .5f;
                if (Bezier(t, points.x, points.z) < progress) low = t;
                else high = t;
            }
            return Bezier((low + high) * .5f, points.y, points.w);
        }

        private static float Bezier(float t, float a, float b) =>
            3f * (1f - t) * (1f - t) * t * a + 3f * (1f - t) * t * t * b + t * t * t;

        private float Progress(float start, float duration) =>
            duration <= 0f ? 1f : Mathf.Clamp01((time - start) / duration);

        private static float Number(JObject node, string key, float fallback = 0f) =>
            float.TryParse(node?[key]?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) &&
            float.IsFinite(value) ? value : fallback;

        private static Color ColorValue(string text)
        {
            if (string.IsNullOrEmpty(text)) return Color.white;
            var components = text.Split(',')
                .Select(value => float.Parse(value, CultureInfo.InvariantCulture) / 255f).ToArray();
            return components.Length == 4
                ? new Color(components[0], components[1], components[2], components[3])
                : Color.white;
        }

        private static void Destroy(Object value)
        {
            if (!value) return;
            if (Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }

        private static void Release(Layer layer)
        {
            if (layer.Root) layer.Root.SetActive(false);
            Destroy(layer.Root);
            Destroy(layer.Mesh);
            Destroy(layer.Material);
        }

        private void RestoreLayout()
        {
            foreach (var pair in layoutVisibility)
                if (pair.Key) pair.Key.enabled = pair.Value;
            layoutVisibility.Clear();
        }

        public void Reset()
        {
            if (pendingHandoff != null)
            {
                originalPosition = pendingHandoff.Position;
                originalSize = pendingHandoff.Size;
                originalClear = pendingHandoff.Clear;
                originalBackground = pendingHandoff.Background;
                backgroundTransition = pendingHandoff.Transition;
                AdoptBackdrop(pendingHandoff);
                pendingHandoff = null;
                running = true;
            }
            if (running && camera) UpdateViewport();
            backgroundTransition?.RestoreColors();
            backgroundTransition = null;
            RestoreLayout();
            postEffects.Reset();
            ReleaseCameraMotion();
            foreach (var layer in layers) Release(layer);
            layers.Clear();
            CoversActors = false;
            pan = null;
            zoom = null;
            if (running && camera)
            {
                camera.transform.position = originalPosition;
                camera.orthographicSize = originalSize;
                camera.backgroundColor = originalClear;
            }
            if (running && background) background.SetActive(originalBackground);
            if (hidden) cinematicChanged?.Invoke(false);
            running = false;
            hidden = false;
            caster = null;
            parkedCasterAnchor = null;
            targets = Array.Empty<Transform>();
        }

        public void Dispose() => Reset();
    }
}
