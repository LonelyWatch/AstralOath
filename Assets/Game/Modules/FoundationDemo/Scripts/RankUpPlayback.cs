using System;
using System.Collections.Generic;
using System.Globalization;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using AstralOath.Client.Summon;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.FoundationDemo
{
    // The original slots include multiply. Draw the background into the same target
    // before adding the ordered skeleton and particle meshes, so the backdrop is the blend destination.
    internal sealed class RankUpPlayback : IDisposable
    {
        private const float WorldUnit = .01f;
        private const float DesignHeight = 720;
        private const float EmblemY = 100 * WorldUnit;
        private readonly RawImage output;
        private readonly BindingScope scope;
        private readonly GameObject stage;
        private readonly Camera camera;
        private readonly Material backdrop;
        private readonly CommandBuffer commands;
        private readonly ISkeletonPlayer emblem;
        private readonly ISkeletonPlayer[] digits;
        private readonly SummonParticles[] emitters;
        private readonly MeshFilter[] meshes;
        private readonly List<Material> layers = new List<Material>();
        private readonly HashSet<Material> initializedMaterials = new HashSet<Material>();
        private readonly Texture2D sourceBackdrop;
        private readonly Action<string> diagnostic;
        private RenderTexture target;
        private double lastRender = -1;
        private int renderedFrame = -1;
        private bool disposed;

        internal RankUpPlayback(RankUpArt art, RawImage output, int rank, BindingScope scope)
            :this(art,output,rank,scope,null) { }

        internal RankUpPlayback(RankUpArt art, RawImage output, int rank, BindingScope scope,Action<string> diagnostic)
        {
            this.diagnostic=diagnostic;
            this.output = output;
            this.scope = scope;
            sourceBackdrop = art.backdrop;
            stage = new GameObject("RankUpStage") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                // Returning runs while the battle is still active. The independent
                // UI scope owns this stage, so unloading that battle must not destroy it.
                SceneManager.MoveGameObjectToScene(stage, output.gameObject.scene);
                camera = new GameObject("RankUpCamera", typeof(Camera)).GetComponent<Camera>();
                camera.transform.SetParent(stage.transform, false);
                camera.transform.localPosition = new Vector3(0, 0, -10);
                camera.enabled = false;
                camera.cullingMask = 0;
                camera.orthographic = true;
                camera.orthographicSize = DesignHeight * WorldUnit / 2;
                camera.nearClipPlane = .1f;
                camera.farClipPlane = 20;
                backdrop = new Material(art.backdropShader) { hideFlags = HideFlags.HideAndDontSave };
                backdrop.SetTexture("_ShadeTex", art.shade);
                commands = new CommandBuffer { name = "RankUpSource" };

                var factory = new SkeletonPlayerFactory();
                Trace("ctor.emblem");
                emblem = factory.Create(Source(art.emblemRig, art.emblemAtlas, "new_rankup.sct", art.emblemPage), stage.transform);
                emblem.Root.transform.localPosition = new Vector3(0, EmblemY, 0);
                // The steady native RANK UP attachment is 182.7 source units wide,
                // spanning about 60 pixels in the 960x540 fixture (the Cocos scale is .75).
                emblem.Root.transform.localScale = Vector3.one * .44f;
                emblem.Play("intro", false);

                string number = rank.ToString(CultureInfo.InvariantCulture);
                var digitSource = Source(art.digitRig, art.digitAtlas, "new_rankup_number.sct", art.digitPage);
                digits = new ISkeletonPlayer[number.Length];
                for (int i = 0; i < digits.Length; i++)
                {
                    Trace("ctor.digit."+i);
                    var digit = digits[i] = factory.Create(digitSource, stage.transform);
                    digit.Root.transform.localPosition = new Vector3((i - (number.Length - 1) * .5f) * .48f, EmblemY - .10f, 0);
                    digit.Root.transform.localScale = Vector3.one * Mathf.Min(.44f, 1.32f / number.Length);
                    digit.Play(number[i].ToString(), false);
                }

                var textures = new Dictionary<string, Texture2D> { ["particle/pati_01.sct"] = art.particlePage };
                emitters = new SummonParticles[2];
                for (int i = 0; i < emitters.Length; i++)
                {
                    Trace("ctor.particle."+i);
                    float x = i == 0 ? -400 : 400;
                    const float particleScale = 1.2f;
                    emitters[i] = new SummonParticles(art.particles, textures, stage.transform,
                        new Vector2(x, EmblemY / WorldUnit) / particleScale, WorldUnit * particleScale, 0, false, true);
                    emitters[i].Play();
                }

                meshes = stage.GetComponentsInChildren<MeshFilter>(true);
                foreach (var renderer in stage.GetComponentsInChildren<Renderer>(true)) renderer.forceRenderingOff = true;
                Canvas.willRenderCanvases += Render;
                scope.Add(Dispose);
                Trace("ctor.complete");
            }
            catch { Dispose(); throw; }
        }

        private static SkeletonPlayerSource Source(TextAsset rig, TextAsset atlas, string page, Texture2D texture) =>
            new SkeletonPlayerSource(rig.text, atlas.text, new Dictionary<string, Texture2D> { [page] = texture }, true, WorldUnit);

        private void Render()
        {
            if (disposed || scope.Token.IsCancellationRequested || !output || !output.isActiveAndEnabled || renderedFrame == Time.frameCount)
                return;
            renderedFrame = Time.frameCount;
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;

            Trace("render.canvas");
            var rect = output.rectTransform;
            var canvas = output.canvas.rootCanvas;
            var viewCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            var lower = RectTransformUtility.WorldToScreenPoint(viewCamera, rect.TransformPoint(rect.rect.min));
            var upper = RectTransformUtility.WorldToScreenPoint(viewCamera, rect.TransformPoint(rect.rect.max));
            int width = Mathf.RoundToInt(Mathf.Abs(upper.x - lower.x));
            int height = Mathf.RoundToInt(Mathf.Abs(upper.y - lower.y));
            if (width < 1 || height < 1) return;
            float limit = Mathf.Min(1, (float)SystemInfo.maxTextureSize / Mathf.Max(width, height));
            Trace("render.resize");
            Resize(Mathf.Max(1, Mathf.RoundToInt(width * limit)), Mathf.Max(1, Mathf.RoundToInt(height * limit)));

            double now = Time.unscaledTimeAsDouble;
            float step = lastRender < 0 ? 0 : (float)(now - lastRender);
            lastRender = now;
            Trace("render.step");
            Step(step);

            var current = Camera.current;
            var previous = RenderTexture.active;
            commands.Clear();
            commands.Blit(sourceBackdrop, target, backdrop);
            commands.SetRenderTarget(target);
            commands.ClearRenderTarget(true, false, Color.clear);
            // Blit already orients the target for RawImage. The mesh projection must use
            // the same screen orientation, without URP's extra render-texture Y flip.
            commands.SetViewProjectionMatrices(camera.worldToCameraMatrix, GL.GetGPUProjectionMatrix(camera.projectionMatrix, false));
            for(int i=0;i<meshes.Length;i++){Trace("render.mesh.",i);Draw(meshes[i]);}
            commands.SetViewProjectionMatrices(current ? current.worldToCameraMatrix : Matrix4x4.identity,
                current ? GL.GetGPUProjectionMatrix(current.projectionMatrix, current.targetTexture != null) : Matrix4x4.identity);
            Trace("render.execute");
            try { Graphics.ExecuteCommandBuffer(commands); }
            finally { RenderTexture.active = previous; }
        }

        private void Step(float step)
        {
            Trace("step.emblem.clock");
            if (emblem.CurrentAnimation == "intro" && emblem.Time + step >= emblem.Duration)
            {
                Trace("step.emblem.transitionClock");
                float remainder = Mathf.Max(0, emblem.Time + step - emblem.Duration);
                Trace("step.emblem.playLoop");
                emblem.Play("loop", true);
                Trace("step.emblem.tickLoop");
                emblem.Tick(remainder);
            }
            else{Trace("step.emblem.tick");emblem.Tick(step);}
            for(int i=0;i<digits.Length;i++){Trace("step.digit.",i);digits[i].Tick(step);}
            for(int i=0;i<emitters.Length;i++){Trace("step.particle.",i);emitters[i].Tick(step);}
            Trace("step.complete");
        }

        private void Trace(string stage) => diagnostic?.Invoke(stage);

        private void Trace(string stage, int index)
        {
            if (diagnostic != null) diagnostic(stage + index);
        }

        private void Draw(MeshFilter filter)
        {
            Trace("draw.mesh");
            if (!filter.gameObject.activeInHierarchy || !filter.sharedMesh) return;
            var renderer = filter.GetComponent<MeshRenderer>();
            Trace("draw.materials");
            renderer.GetSharedMaterials(layers);
            for (int i = 0; i < filter.sharedMesh.subMeshCount; i++)
            {
                Trace("draw.material.",i);
                var material = layers[i];
                if (initializedMaterials.Add(material))
                {
                    material.SetInt("_SrcAlphaBlend", (int)BlendMode.Zero);
                    material.SetInt("_DstAlphaBlend", (int)BlendMode.One);
                    if (QualitySettings.activeColorSpace == ColorSpace.Linear && material.GetFloat("_PremultipliedAlpha") > 0)
                        material.SetFloat("_SrgbVertexTint", 1);
                }
                commands.DrawMesh(filter.sharedMesh, filter.transform.localToWorldMatrix, material, i, 0);
            }
        }

        private void Resize(int width, int height)
        {
            if (target && target.width == width && target.height == height) return;
            var next = new RenderTexture(width, height, 16, RenderTextureFormat.ARGB32)
                { name = "RankUpSurface", hideFlags = HideFlags.DontSave };
            if (!next.Create()) { Destroy(next); throw new InvalidOperationException("Unable to create the Rank up surface."); }
            var previous = target;
            target = next;
            camera.aspect = (float)width / height;
            backdrop.SetFloat("_SourceWidth", DesignHeight * camera.aspect);
            output.texture = target;
            Release(previous);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Canvas.willRenderCanvases -= Render;
            if (output && output.texture == target) output.texture = sourceBackdrop;
            if (emitters != null) foreach (var emitter in emitters) emitter?.Dispose();
            if (digits != null) foreach (var digit in digits) digit?.Dispose();
            emblem?.Dispose();
            commands?.Release();
            Release(target);
            Destroy(backdrop);
            Destroy(stage);
        }

        private static void Release(RenderTexture texture)
        {
            if (!texture) return;
            texture.Release();
            Destroy(texture);
        }

        private static void Destroy(Object item)
        {
            if (item) Object.Destroy(item);
        }
    }
}
