using System;
using System.Collections.Generic;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Common
{
    // A scoped UGUI output for the existing native skeleton player. It never renders a scene camera.
    public sealed class SkeletonSurface : IDisposable
    {
        readonly RawImage output;
        readonly BindingScope owner;
        readonly GameObject stage;
        readonly Camera camera;
        readonly ISkeletonPlayer player;
        readonly MeshFilter[] meshes;
        readonly Rect bounds;
        readonly int maxDimension;
        readonly Texture previousTexture;
        readonly Material previousMaterial, composite;
        readonly bool previousEnabled;
        readonly CommandBuffer commands;
        readonly List<Material> segments = new List<Material>();
        readonly HashSet<Material> prepared = new HashSet<Material>();
        Action unregister;
        RenderTexture target;
        bool disposed, waitingForFirstFrame = true;

        public SkeletonSurface(ISkeletonPlayerFactory factory, SkeletonPlayerSource source, RawImage output,
            Material composite, Rect bounds, BindingScope owner, int maxDimension = 1024)
        {
            if (factory == null || source == null || !output || !composite || owner == null) throw new ArgumentNullException();
            if (!float.IsFinite(bounds.x) || !float.IsFinite(bounds.y) || !float.IsFinite(bounds.width) || !float.IsFinite(bounds.height) ||
                bounds.width <= 0 || bounds.height <= 0 || maxDimension < 16) throw new ArgumentOutOfRangeException(nameof(bounds));
            owner.Token.ThrowIfCancellationRequested();
            this.output = output; this.owner = owner; this.bounds = bounds;
            this.maxDimension = Math.Min(maxDimension, SystemInfo.maxTextureSize);
            previousTexture = output.texture; previousMaterial = output.material; previousEnabled = output.enabled;
            try
            {
                commands = new CommandBuffer { name = "SkeletonSurface" };
                this.composite = new Material(composite) { name = "SkeletonSurface" };
                stage = new GameObject("SkeletonSurface") { hideFlags = HideFlags.HideAndDontSave };
                camera = new GameObject("SurfaceCamera", typeof(Camera)).GetComponent<Camera>();
                camera.gameObject.hideFlags = HideFlags.HideAndDontSave;
                camera.transform.SetParent(stage.transform, false);
                camera.enabled = false; camera.cullingMask = 0;
                camera.orthographic = true; camera.orthographicSize = bounds.height * source.Scale * .5f;
                camera.transform.localPosition = new Vector3(bounds.center.x * source.Scale, bounds.center.y * source.Scale, -10);
                camera.nearClipPlane = .1f; camera.farClipPlane = 20;
                camera.allowHDR = camera.allowMSAA = false;
                player = factory.Create(source, stage.transform);
                meshes = player.Root.GetComponentsInChildren<MeshFilter>(true);
                foreach (var renderer in player.Root.GetComponentsInChildren<Renderer>(true)) renderer.forceRenderingOff = true;
                output.material = this.composite; output.enabled = false;
                unregister = owner.Add(Dispose);
            }
            catch { Dispose(); throw; }
        }

        public void Play(string animation, bool loop)
        {
            if (disposed) return;
            owner.Token.ThrowIfCancellationRequested();
            player.Play(animation, loop);
            Tick(0);
        }

        public void Tick(float seconds)
        {
            if (disposed) return;
            if (owner.Token.IsCancellationRequested || !output) { Dispose(); return; }
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
            if (!output.gameObject.activeInHierarchy || !output.enabled && !waitingForFirstFrame) return;
            try
            {
            player.Tick(seconds);
            Resize();
            if (!target) return;
            var current = Camera.current;
            var restoreView = current ? current.worldToCameraMatrix : Matrix4x4.identity;
            var restoreProjection = current ? GL.GetGPUProjectionMatrix(current.projectionMatrix, current.targetTexture != null) : Matrix4x4.identity;
            var previous = RenderTexture.active;
            commands.Clear(); commands.SetRenderTarget(target); commands.ClearRenderTarget(true, true, Color.clear);
            RenderingUtils.SetViewAndProjectionMatrices(commands, camera.worldToCameraMatrix, GL.GetGPUProjectionMatrix(camera.projectionMatrix, true), true);
            // Only these private native meshes are submitted. Other scene/UI renderers cannot enter this RT,
            // and forceRenderingOff prevents the private meshes appearing in any regular scene camera.
            foreach (var filter in meshes)
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (!renderer || !filter.sharedMesh) continue;
                segments.Clear(); renderer.GetSharedMaterials(segments);
                for (int i = 0; i < filter.sharedMesh.subMeshCount; i++)
                {
                    var material = segments[i];
                    if (prepared.Add(material))
                    {
                        int blend = material.GetInt("_DstBlend");
                        int sourceBlend = material.GetInt("_SrcBlend");
                        if (sourceBlend != (int)BlendMode.One || blend != (int)BlendMode.One && blend != (int)BlendMode.OneMinusSrcAlpha)
                            throw new NotSupportedException("An isolated UGUI skeleton surface supports normal and additive slots only.");
                        if (blend == (int)BlendMode.One)
                        {
                            material.SetInt("_SrcAlphaBlend", (int)BlendMode.Zero);
                            material.SetInt("_DstAlphaBlend", (int)BlendMode.One);
                        }
                    }
                    commands.DrawMesh(filter.sharedMesh, filter.transform.localToWorldMatrix, material, i, 0);
                }
            }
            RenderingUtils.SetViewAndProjectionMatrices(commands, restoreView, restoreProjection, true);
            try { Graphics.ExecuteCommandBuffer(commands); }
            finally { RenderTexture.active = previous; }
            if (waitingForFirstFrame) { output.enabled = previousEnabled; waitingForFirstFrame = false; }
            }
            catch { Dispose(); throw; }
        }

        void Resize()
        {
            var rect = output.rectTransform;
            var canvas = output.canvas ? output.canvas.rootCanvas : null;
            var sceneCamera = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 origin = RectTransformUtility.WorldToScreenPoint(sceneCamera, rect.TransformPoint(rect.rect.min));
            Vector2 corner = RectTransformUtility.WorldToScreenPoint(sceneCamera, rect.TransformPoint(rect.rect.max));
            float factor = Mathf.Min(maxDimension / bounds.width, maxDimension / bounds.height);
            if (canvas)
                factor = Mathf.Min(factor, Mathf.Max(Mathf.Abs(corner.x - origin.x) / bounds.width, Mathf.Abs(corner.y - origin.y) / bounds.height));
            int width = Mathf.Max(16, Mathf.RoundToInt(bounds.width * factor));
            int height = Mathf.Max(16, Mathf.RoundToInt(bounds.height * factor));
            if (target && target.width == width && target.height == height) return;
            var next = new RenderTexture(width, height, 16, RenderTextureFormat.ARGB32) { name = "SkeletonSurface", hideFlags = HideFlags.DontSave };
            if (!next.Create()) { Destroy(next); throw new InvalidOperationException("Unable to create skeleton UI render target."); }
            var old = target; target = next; output.texture = next;
            camera.targetTexture = next; camera.aspect = bounds.width / bounds.height;
            if (old) { old.Release(); Destroy(old); }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true; unregister?.Invoke(); unregister = null;
            if (output) { if (output.texture == target) output.texture = previousTexture; if (output.material == composite) output.material = previousMaterial; output.enabled = previousEnabled; }
            if (camera) camera.targetTexture = null;
            player?.Dispose(); commands?.Release();
            if (target) { target.Release(); Destroy(target); target = null; }
            Destroy(composite); Destroy(stage);
        }
        static void Destroy(Object value) { if (!value) return; if (Application.isPlaying) Object.Destroy(value); else Object.DestroyImmediate(value); }
    }
}
