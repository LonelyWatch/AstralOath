using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace AstralOath.Client.BattleScene
{
    // Independently clocked native CFX. Only an explicit owner can hold an authored loop.
    // Presentation lifetime never owns an action or delays a hit.
    internal sealed class BattleNativeFeedbackEffect : IDisposable
    {
        internal const string HealingSource = "heal_hp_01";
        internal const string DispelSource = "stse_del_buff";
        internal const string CleanseSource = "stse_del_debuff";

        // The two bursts share geometry, particle paths and timing. If only the common
        // dispel asset is available, shift its ramp towards violet, preserving alpha.
        private static Color CleanseColor(Color c) => new Color(
            Mathf.Lerp(c.r, c.g, .45f), c.b, c.g, c.a);

        // string json 是强化动画的 Spine 2.1 源数据。返回 string，保留图标、骨骼和时轴，仅收敛加色附件的亮度与覆盖范围。
        // 每个骨架在本场首次准备时处理一次，后续角色复用缓存。避免改动共享贴图和角色本体的材质。
        internal static string SoftenBuffLight(string json)
        {
            var doc = JObject.Parse(json);
            if (doc["skins"] is not JObject skins || skins["default"] is not JObject skin ||
                doc["slots"] is not JArray slots) return json;
            foreach (var slot in slots.OfType<JObject>())
            {
                if ((bool?)slot["additive"] != true || skin[(string)slot["name"]] is not JObject attachments) continue;
                foreach (var entry in attachments.Properties())
                {
                    if (entry.Value is not JObject attachment) continue;
                    string key = (string)attachment["path"] ?? entry.Name;
                    // 命中提升的同一光斑存在 sprite/ 子目录，按图集区域末段统一处理。
                    key = key.Substring(key.LastIndexOf('/') + 1);
                    // 原图的宽辐条与光刀叠加后会透过相邻角色。保留剑刃、盾面和羽翼，让底下的柔光承担主要亮度。
                    var (light, size) = key switch
                    {
                        "shine_01" => (.035f, .58f),
                        "line_light" or "blight" => (.13f, .66f),
                        "flash" or "lightning_core_05" => (.32f, .80f),
                        "sword_blade_light" or "light_shield" or "light_shield2" => (.54f, 1f),
                        "shield" or "shield_g1" or "shield_g2" or "glow" => (.47f, 1f),
                        "siheld_edge" or "shield_spot" => (.78f, 1f),
                        _ when key.StartsWith("revive_wing_", StringComparison.Ordinal) => (.82f, 1f),
                        _ => (.51f, 1f)
                    };
                    string color = (string)attachment["color"] ?? "FFFFFFFF";
                    if (color.Length != 8 || !byte.TryParse(color.Substring(6), NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture, out byte alpha)) continue;
                    attachment["color"] = color.Substring(0, 6) + Mathf.RoundToInt(alpha * light).ToString("X2");
                    if (size == 1f) continue;
                    attachment["scaleX"] = Number(attachment, "scaleX", 1f) * size;
                    attachment["scaleY"] = Number(attachment, "scaleY", 1f) * size;
                }
            }
            return doc.ToString(Newtonsoft.Json.Formatting.None);
        }

        // 苏醒前十帧只有头顶增益提示。独立的复活时钟从地面亮起时开始。
        internal const float RevivalLightStart = 10f / 30f;

        // json 为 string 类型的苏醒表现源数据。返回 string，实际复活复用光斑和竖光，保留十四条细光的原生变形轨。
        // 保留原始插槽和皮肤索引，避免重排 Spine 的变形、绘制顺序及附件引用。
        private static string RevivalLight(string json)
        {
            var doc = JObject.Parse(json);
            var top = new HashSet<string>(StringComparer.Ordinal) { "effecttop" };
            foreach (var bone in doc["bones"])
                if (top.Contains((string)bone["parent"])) top.Add((string)bone["name"]);
            var tracks = (JObject)doc["animations"]["animation"]["slots"];
            foreach (var slot in doc["slots"].OfType<JObject>())
            {
                if (!top.Contains((string)slot["bone"])) continue;
                slot.Remove("attachment");
                tracks.Remove((string)slot["name"]);
            }

            // 位置以脚下为零点，细光的起点在父骨下方约 214 个素材单位。
            var animation = doc["animations"]["animation"];
            var bones = animation["bones"];
            var skin = doc["skins"]["default"];
            bones["effecttarget"]["translate"][0]["y"] = 214;
            // name 为插槽名，keys 为相对秒数、宽高倍率、上升距离、颜色。返回 void，仅修改本场缓存的复活副本。
            void Light(string name, params (float At, float X, float Y, float Lift, string Tint)[] keys)
            {
                bool column = name is "flash7" or "flash8";
                string region = column ? "revive_slide" : "flash";
                var slot = doc["slots"].Single(s => (string)s["name"] == name);
                slot["additive"] = true;
                slot["attachment"] = region;
                var bone = doc["bones"].Single(b => (string)b["name"] == name);
                bone["parent"] = "root";
                if (column)
                {
                    // 将原生细光转向上方，完整保留条带两端的渐变。其余十四条细光继续使用原始变形轨。
                    bone["rotation"] = 180;
                    skin[name] = skin[region].DeepClone();
                }
                var scales = new JArray();
                var positions = new JArray();
                var colors = new JArray();
                foreach (var key in keys)
                {
                    float at = RevivalLightStart + key.At;
                    scales.Add(new JObject { ["time"] = at, ["x"] = key.X, ["y"] = key.Y });
                    // 发光起点距条带尖端约 11 个素材单位，按纵向倍率补偿，避免上冲时光柱与地面脱开。
                    positions.Add(new JObject { ["time"] = at, ["y"] = key.Lift - (column ? 11f * key.Y : 0f) });
                    colors.Add(new JObject { ["time"] = at, ["color"] = key.Tint });
                }
                bones[name] = new JObject { ["scale"] = scales, ["translate"] = positions };
                tracks[name] = new JObject { ["color"] = colors };
            }
            // 脚下扁光先亮后灭。独立的低位光斑托住细光下端，给主光柱一个贴地的圆底。
            Light("flash5", (0f, 1f, .14f, 0f, "FFF5C900"), (.055f, 4f, .72f, 0f, "FFFBDFFF"),
                (.21f, 5.4f, 1.1f, 0f, "FFFADFFF"), (.36f, 8.2f, 1.6f, 0f, "FFF3C3FF"),
                (.5f, 5.7f, 1.1f, 0f, "FFE585FF"), (.74f, 4f, .66f, 0f, "FFD469BD"), (1.17f, 1.4f, .2f, 0f, "FFD06000"));
            Light("flash6", (0f, 1f, .5f, 40f, "FFF6CE00"), (.16f, 4.5f, 1.7f, 45f, "FFF6CEC0"),
                (.25f, 6.8f, 2.2f, 48f, "FFF8DCFF"), (.36f, 10.6f, 3.2f, 64f, "FFF8DBFF"),
                (.47f, 6.6f, 2.5f, 60f, "FFEAAAE8"), (.62f, 5.4f, 2.2f, 75f, "FFD2618C"), (.76f, 3f, 2f, 115f, "FFC65C00"));
            // 神圣牺牲实战 01:58.22 至 01:59.40，白芯先收，金边在人物显形时仍亮，最后向上淡出。
            Light("flash4", (0f, 1f, 1f, 205f, "FFF6E000"), (.22f, 5f, 4f, 205f, "FFF6E030"),
                (.36f, 11.3f, 7.8f, 205f, "FFECABE8"), (.47f, 9.8f, 6.8f, 235f, "FFCF6DBF"),
                (.58f, 8.8f, 6.8f, 300f, "FFBF589B"), (.74f, 6f, 5f, 390f, "FFCC683A"), (.87f, 4f, 4f, 420f, "FFE88500"));
            Light("flash8", (0f, 4f, .1f, 0f, "FFDA6400"), (.09f, 14f, 2f, 0f, "FFE589B0"),
                (.22f, 50f, 11f, 0f, "FFD06CDA"), (.36f, 106f, 10.5f, 0f, "FFBC4CF8"),
                (.47f, 62f, 11f, 0f, "FFBE4FED"), (.58f, 51f, 10f, 28f, "FFC553CB"),
                (.72f, 41f, 9f, 125f, "FFD36B68"), (.89f, 20f, 8f, 420f, "FFD96600"));
            Light("flash7", (0f, 2f, .1f, 0f, "FFFFFF00"), (.06f, 5f, .25f, 0f, "FFFFFF12"), (.16f, 28f, 9f, 0f, "FFFFFAFF"),
                (.25f, 51f, 11f, 0f, "FFFFFFFF"), (.36f, 80f, 10.5f, 0f, "FFFFFFFF"), (.47f, 44f, 11f, 12f, "FFFFF5FF"),
                (.55f, 35f, 10f, 145f, "FFF7D4DA"), (.67f, 24f, 9f, 400f, "FFF3C57A"), (.79f, 10f, 8f, 780f, "FFF9D000"));
            return doc.ToString(Newtonsoft.Json.Formatting.None);
        }

        internal sealed class Library
        {
            private readonly Dictionary<string, BattleSkillPresentationAsset> assets;
            private readonly Dictionary<(string, float, bool), SkeletonPlayerSource> skeletons = new Dictionary<(string, float, bool), SkeletonPlayerSource>();
            internal readonly Dictionary<string, Texture2D> Textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
            internal readonly SkeletonPlayerFactory Factory = new SkeletonPlayerFactory();

            internal Library(BattleSkillPresentationAsset[] assets)
            {
                this.assets = (assets ?? Array.Empty<BattleSkillPresentationAsset>()).ToDictionary(a => a.source, StringComparer.Ordinal);
                foreach (var asset in this.assets.Values)
                    if (asset.texture) Textures[asset.source] = asset.texture;
            }

            internal bool Contains(string source) => assets.TryGetValue("effect/" + source + ".cfx", out var asset) && asset.document;
            internal JObject Document(string source)
            {
                if (!assets.TryGetValue(source, out var asset) || !asset.document)
                    throw new InvalidOperationException("Missing native action feedback: " + source);
                return JObject.Parse(asset.document.text);
            }
            internal TextAsset Particle(string source) => assets["effect/" + source + ".particle"].document;
            // string source 是骨架名，float pixelScale 是像素到世界单位的比例，bool buff 指定强化专用光效。
            // 返回 SkeletonPlayerSource，供场内同种反馈重复创建独立播放器。
            internal SkeletonPlayerSource Skeleton(string source, float pixelScale, bool buff)
            {
                var key = (source, pixelScale, buff);
                if (skeletons.TryGetValue(key, out var result)) return result;
                var asset = assets["effect/" + source + ".scsp"];
                var pages = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
                if (!asset.document || !asset.atlas || asset.pages == null || asset.pageNames == null || asset.pages.Length != asset.pageNames.Length)
                    throw new InvalidOperationException("Incomplete native action feedback skeleton: " + source);
                for (int i = 0; i < asset.pages.Length; i++) pages.Add(asset.pageNames[i], asset.pages[i]);
                string json = asset.document.text;
                if (buff) json = SoftenBuffLight(json);
                else if (source == "stse_revive") json = RevivalLight(json);
                result = new SkeletonPlayerSource(json, asset.atlas.text, pages, asset.premultipliedAlpha, pixelScale);
                Factory.Prepare(result);
                skeletons.Add(key, result);
                return result;
            }
        }

        private sealed class Part
        {
            internal ISkeletonPlayer Spine;
            internal BattleHudParticles Particles;
            internal GameObject Root;
            internal Renderer[] Renderers;
            internal string First, Loop;
            internal float Delay, Duration, IntroDuration, Speed;
            internal bool Started, LoopStarted;
        }

        private readonly List<Part> parts = new List<Part>();
        private readonly MaterialPropertyBlock opacity = new MaterialPropertyBlock();
        private readonly float duration, fadeSeconds;
        private float time, finishAt;
        private bool disposed, heldForOwner, finishRequested;
        internal readonly GameObject Root;
        private readonly Renderer healingCross, dispelBackdrop;
        private readonly bool buffGain, revival;
        internal bool Active { get; private set; }
        internal float Duration => (heldForOwner ? finishAt : duration) + fadeSeconds;
        internal float Elapsed => time;

        // Library library 是场内资源表，string source 是效果名，Transform parent 是挂点，float pixelScale 为像素缩放，
        // int sortingLayer 和 int sortingOrder 分别为初始排序层和顺序。构造函数创建可复用反馈实例，无返回值。
        internal BattleNativeFeedbackEffect(Library library, string source, Transform parent, float pixelScale, int sortingLayer, int sortingOrder)
            : this(library, source, parent, pixelScale, sortingLayer, sortingOrder, false) { }

        // library 为 Library 资源表，source 为 string 资源名，parent 为 Transform 父节点，pixelScale 为 float 像素比例。
        // sortingLayer、sortingOrder 为 int 渲染层及次序，revival 为 bool 实际复活标记。构造场景内独立反馈，无返回值。
        internal BattleNativeFeedbackEffect(Library library, string source, Transform parent, float pixelScale, int sortingLayer, int sortingOrder, bool revival)
        {
            this.revival = revival;
            buffGain = source is "stse_attackpower_up" or "stse_defense_up" or "stse_accuracy_up" or "stse_counter"
                or "stse_speed_up" or "stse_immune_weak" or "stse_evade" or "stse_immortality" or "stse_revive"
                or "stse_defense_reflect" or "stse_critup";
            // 复活光效也由人物所在队列遮挡，但不套用头顶增益提示的缩小和降亮处理。
            bool soften = buffGain && !revival;
            Root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Native Feedback " + source));
            Root.transform.SetParent(parent, false);
            Root.SetActive(false);
            try
            {
                bool recolor = source == CleanseSource && !library.Contains(source);
                var primitives = library.Document("effect/" + (recolor ? DispelSource : source) + ".cfx")["primitive"] as JArray;
                if (primitives == null || primitives.Count == 0) throw new FormatException("Native feedback CFX has no primitives: " + source);
                // Keep native z order within each CFX, including the explicit globalZ ordering.
                foreach (var data in primitives.OfType<JObject>().OrderBy(p => Number(p, "globalZ")).ThenBy(p => Number(p, "z")))
                {
                    var part = new Part { Delay = Number(data, "delay") / 1000f, Speed = Number(data, "speed", 1f) };
                    if (part.Delay < 0 || part.Speed <= 0) throw new FormatException("Invalid feedback timing: " + source);
                    string name = (string)data["source"];
                    float scale = Number(data, "scale", 1f);
                    if (scale <= 0) throw new FormatException("Invalid feedback scale: " + source);
                    var group = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format(name)).transform;
                    group.SetParent(Root.transform, false);
                    if (!revival) group.localPosition = new Vector3(Number(data, "x"), Number(data, "y"), 0) * pixelScale;
                    group.localRotation = Quaternion.Euler(0, 0, -Number(data, "rotate"));
                    group.localScale = Vector3.one * (soften ? scale * .91f : scale);
                    part.Root = group.gameObject;
                    parts.Add(part);
                    int order = sortingOrder + parts.Count;
                    if ((string)data["format"] == "spine")
                    {
                        part.Spine = library.Factory.Create(library.Skeleton(name, pixelScale, soften), group);
                        var animations = part.Spine.Animations.ToDictionary(a => a.Name, a => a.Duration, StringComparer.Ordinal);
                        string[] clips = ((string)data["ani"] ?? (animations.ContainsKey("animation") ? "animation" : animations.Keys.First())).Split(',');
                        part.First = clips[0];
                        part.IntroDuration = animations[part.First] / part.Speed;
                        part.Duration = part.IntroDuration;
                        if (clips.Length == 2 && Number(data, "loop") != 0)
                        {
                            part.Loop = clips[1];
                            // Default one-shots remain bounded. The avatar opts into the
                            // source loop until its complete action presentation settles.
                            part.Duration += animations[part.Loop] / part.Speed;
                            fadeSeconds = .12f;
                        }
                        else if (clips.Length != 1) throw new FormatException("Unsupported feedback animation sequence: " + source);
                    }
                    else if ((string)data["format"] == "particle")
                    {
                        part.Particles = new BattleHudParticles(library.Particle(name), library.Textures, group,
                            Vector2.zero, pixelScale, order, true, true);
                        if (recolor) part.Particles.RemapPalette(CleanseColor);
                        if (source == HealingSource || source == DispelSource || source == CleanseSource)
                            part.Particles.ConfigureRecoveryLight(source == HealingSource);
                        var emitters = library.Document("effect/" + name + ".particle")["emitters"].OfType<JObject>();
                        part.Duration = emitters.Where(e => (bool?)e["disable"] != true).Select(e =>
                            Number(e, "duration") < 0 && (int?)e["burningType"] != 1 ? 0f : Number(e, "startDelay") + Math.Abs(Number(e, "startDelayVar")) +
                            Math.Max(0, Number(e, "repeat") - 1) * Number(e, "interval") +
                            ((int?)e["burningType"] == 1 ? 0 : Number(e, "duration")) +
                            Number(e, "particleLifespan") + Math.Abs(Number(e, "particleLifespanVariance"))).DefaultIfEmpty(0).Max();
                    }
                    else throw new FormatException("Unsupported native feedback primitive: " + source);
                    part.Renderers = group.GetComponentsInChildren<Renderer>(true);
                    foreach (var renderer in part.Renderers) { renderer.sortingLayerID = sortingLayer; renderer.sortingOrder = order; }
                    duration = Math.Max(duration, part.Delay + part.Duration);
                }
                if (duration <= 0) throw new FormatException("Native feedback requires a finite authored animation: " + source);
                foreach (var part in parts) if (part.Duration <= 0) part.Duration = duration - part.Delay;
                if (source == HealingSource || source == DispelSource || source == CleanseSource)
                {
                    var normal = parts.Single().Renderers.Single(renderer =>
                        renderer.sharedMaterial.GetInt("_DstBlend") == (int)BlendMode.OneMinusSrcAlpha);
                    if (source == HealingSource) healingCross = normal;
                    else dispelBackdrop = normal;
                }
            }
            catch { Dispose(); throw; }
        }

        internal void Play() => Start(false);

        internal void PlayUntilFinished()
        {
            if (!parts.Any(part => part.Loop != null))
                throw new InvalidOperationException("Only an authored intro/loop effect can wait for its owner.");
            Start(true);
        }

        internal void Finish()
        {
            if (!Active || !heldForOwner || finishRequested) return;
            finishRequested = true;
            // A very short action still shows the authored intro; normal actions
            // fade at the existing settle boundary, including queued successors.
            finishAt = Math.Max(time, parts.Where(part => part.Loop != null)
                .Select(part => part.Delay + part.IntroDuration).DefaultIfEmpty(0).Max());
        }

        private void Start(bool hold)
        {
            if (disposed) throw new ObjectDisposedException(nameof(BattleNativeFeedbackEffect));
            heldForOwner = hold; finishRequested = false; finishAt = float.PositiveInfinity;
            time = 0; Active = true;
            foreach (var part in parts) { part.Started = part.LoopStarted = false; part.Root.SetActive(false); part.Particles?.Stop(); }
            Root.SetActive(true);
            Tick(0);
        }

        internal void Tick(float delta)
        {
            if (!Active || disposed) return;
            if (!float.IsFinite(delta) || delta < 0) throw new ArgumentOutOfRangeException(nameof(delta));
            float previous = time;
            time += delta;
            if (!heldForOwner && time >= Duration) { Stop(); return; }
            float alpha = fadeSeconds > 0 ? Mathf.Clamp01((Duration - time) / fadeSeconds) : 1f;
            foreach (var part in parts)
            {
                float local = time - part.Delay;
                if (local < 0) continue;
                if (!part.Started)
                {
                    part.Started = true; part.Root.SetActive(true);
                    part.Spine?.Play(part.First, false);
                    part.Particles?.Play();
                }
                if (part.Spine != null)
                {
                    float before = Mathf.Max(0, previous - part.Delay);
                    if (part.Loop != null && local >= part.IntroDuration)
                    {
                        if (!part.LoopStarted)
                        {
                            part.LoopStarted = true;
                            part.Spine.Play(part.Loop, true);
                            before = part.IntroDuration;
                        }
                        part.Spine.Tick((local - before) * part.Speed);
                    }
                    else part.Spine.Tick((Mathf.Min(local, part.Duration) - Mathf.Min(before, part.Duration)) * part.Speed);
                }
                else
                {
                    float before = Mathf.Max(0, previous - part.Delay);
                    if (heldForOwner && finishRequested && time >= finishAt)
                    {
                        // Advance emission only to the owner's boundary, then age
                        // existing particles using their authored life/color curves.
                        float boundary = Mathf.Max(before, finishAt - part.Delay);
                        if (boundary > before) part.Particles.Tick(boundary - before);
                        part.Particles.StopEmission();
                        part.Particles.Tick(Mathf.Max(0, local - boundary));
                    }
                    else part.Particles.Tick(Mathf.Max(0, local) - before);
                }
                part.Particles?.SetOpacity(heldForOwner ? 1f : alpha);
                if (part.Spine != null)
                    foreach (var renderer in part.Renderers)
                    {
                        renderer.GetPropertyBlock(opacity);
                        opacity.SetFloat("_PresentationOpacity", alpha);
                        opacity.SetFloat("_SrgbVertexTint", 1f);
                        renderer.SetPropertyBlock(opacity);
                    }
            }
            if (heldForOwner && finishRequested && time >= Duration &&
                !parts.Any(part => part.Particles != null && part.Particles.HasLiveParticles)) Stop();
        }

        internal void Stop()
        {
            Active = false;
            foreach (var part in parts) part.Particles?.Stop();
            if (Root) Root.SetActive(false);
        }

        // Renderer body 是接收者当前的身体渲染器。返回 void，强化与治疗跟随自身队列，在前景角色后方播放。
        internal void SetActorSorting(Renderer body)
        {
            if (buffGain)
            {
                float depth = body.bounds.center.z;
                for (int i = 0; i < parts.Count; i++)
                {
                    var group = parts[i].Root.transform;
                    var position = group.position;
                    position.z = depth + (revival ? .02f : -.02f) * (i + 1);
                    group.position = position;
                    foreach (var renderer in parts[i].Renderers)
                    {
                        renderer.sortingLayerID = body.sortingLayerID;
                        // 场景 ActorDrawOrder 为 0 至 80。扩光统一置于角色层下方，避免前排的光遮住后排队友。
                        renderer.sortingOrder = revival ? Math.Min(-1, body.sortingOrder - 1) : body.sortingOrder;
                    }
                }
                return;
            }
            if (healingCross || dispelBackdrop)
            {
                // The battle camera looks along +Z. Stay in the recipient's order so an adjacent
                // foreground hero covers every track. Soft light sits between body and filled cross.
                float bodyDepth = body.bounds.center.z;
                foreach (var renderer in parts[0].Renderers)
                {
                    renderer.sortingLayerID = body.sortingLayerID;
                    renderer.sortingOrder = body.sortingOrder;
                    var position = renderer.transform.position;
                    // The dark removal backdrop belongs behind the hero and the sparks.
                    position.z = bodyDepth + (renderer == dispelBackdrop ? .02f : renderer == healingCross ? -.04f : -.02f);
                    renderer.transform.position = position;
                }
                return;
            }
            SetSorting(body.sortingLayerID, body.sortingOrder + 5);
        }

        internal void SetSorting(int layer, int order)
        {
            for (int i = 0; i < parts.Count; i++)
                foreach (var renderer in parts[i].Renderers)
                    if (renderer) { renderer.sortingLayerID = layer; renderer.sortingOrder = order + i + 1; }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true; Stop();
            foreach (var part in parts) { part.Spine?.Dispose(); part.Particles?.Dispose(); }
            parts.Clear();
            if (Root) { Root.transform.SetParent(null, false); if (Application.isPlaying) Object.Destroy(Root); else Object.DestroyImmediate(Root); }
        }

        private static float Number(JObject data, string key, float fallback = 0)
        {
            if (data[key] == null) return fallback;
            if (!float.TryParse(data[key].ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out float value) || !float.IsFinite(value))
                throw new FormatException("Invalid CFX number: " + key);
            return value;
        }
    }
}
