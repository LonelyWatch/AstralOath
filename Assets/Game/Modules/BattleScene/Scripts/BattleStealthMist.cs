using System;
using System.Collections.Generic;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Client.BattleScene
{
    // stse_hide.cfx is a single looping particle primitive at z=3 on the shadow bone.
    // Keep it on the same visual clock and skeleton space as the other status effects.
    internal sealed class BattleStealthMist : IDisposable
    {
        private readonly GameObject root;
        private readonly BattleHudParticles particles;
        private readonly MeshRenderer[] clouds;
        private bool playing;

        public BattleStealthMist(BattleUnitPresentationProfile profile, Renderer body)
        {
            var textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
            foreach (var texture in profile.StealthTextures) textures.Add(SourceAssetKey.Of(texture), texture);
            root = new GameObject(NodeLabel.Format("Battle stealth mist")) { layer = body.gameObject.layer };
            root.SetActive(false);
            root.transform.SetParent(body.transform, false);
            try
            {
                particles = new BattleHudParticles(profile.StealthParticles, textures, root.transform,
                    Vector2.zero, .01f, body.sortingOrder + 3, premultiplied: true, sourceColorsSrgb: true);
                clouds = root.GetComponentsInChildren<MeshRenderer>(true);
            }
            catch { Dispose(); throw; }
        }

        public bool BelongsTo(Renderer body) => body && root && root.transform.parent == body.transform;

        public void Sync(Renderer body, bool visible, Vector2 shadow, float delta)
        {
            if (root.activeSelf != visible) root.SetActive(visible);
            if (!visible) return;
            root.transform.localPosition = shadow;
            foreach (var cloud in clouds)
            {
                if (cloud.sortingLayerID != body.sortingLayerID) cloud.sortingLayerID = body.sortingLayerID;
                if (cloud.sortingOrder != body.sortingOrder + 3) cloud.sortingOrder = body.sortingOrder + 3;
            }
            if (!playing)
            {
                particles.Play();
                playing = true;
            }
            if (delta > 0f) particles.Tick(delta);
        }

        public void Stop()
        {
            if (!playing) return;
            playing = false;
            if (root) root.SetActive(false);
            particles.Stop();
        }

        public void Dispose()
        {
            particles?.Dispose();
            if (!root) return;
            root.SetActive(false);
            if (Application.isPlaying) Object.Destroy(root);
            else Object.DestroyImmediate(root);
        }
    }
}
