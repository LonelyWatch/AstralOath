#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class InspectionPanelPlacementTests
    {
        private sealed class Surface : IDisposable
        {
            internal readonly GameObject Root;
            internal readonly RectTransform Canvas;
            internal readonly RectTransform Anchor;
            internal readonly InspectionPanel Panel;
            internal readonly Camera Camera;
            private readonly RenderTexture texture;
            private readonly BindingScope lifetime = new BindingScope(default);

            internal Surface()
            {
                Root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Inspection placement fixture"));
                Camera = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Inspection placement camera"), typeof(Camera)).GetComponent<Camera>();
                Camera.transform.SetParent(Root.transform, false);
                Camera.transform.localPosition = new Vector3(0, 0, -10);
                Camera.orthographic = true;
                Camera.orthographicSize = 600;
                Camera.clearFlags = CameraClearFlags.SolidColor;
                texture = new RenderTexture(2464, 1200, 16);
                Camera.targetTexture = texture;
                Canvas = (RectTransform)new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Canvas"), typeof(RectTransform), typeof(Canvas)).transform;
                Canvas.SetParent(Root.transform, false);
                Canvas.sizeDelta = new Vector2(2464, 1200);
                var canvas = Canvas.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = Camera;
                Anchor = (RectTransform)new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Held skill"), typeof(RectTransform), typeof(Image)).transform;
                Anchor.SetParent(Canvas, false);
                Anchor.sizeDelta = new Vector2(110, 110);
                Anchor.anchoredPosition = new Vector2(-650, 100);
                Canvas.ForceUpdateRectTransforms();
                UnityEngine.Canvas.ForceUpdateCanvases();
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/InfoPanel.prefab");
                Assert.That(prefab, Is.Not.Null);
                Panel = new InspectionPanel(prefab, Canvas, lifetime.Token);
            }

            internal RectTransform Container => (RectTransform)Canvas.Find(global::AstralOath.Client.Core.NodeLabel.Path("Battle Inspection"));
            internal RectTransform Main => Container.Cast<Transform>()
                .Where(child => child.GetComponent<BindingMap>())
                .Select(child => (RectTransform)child)
                .Single(child => child.name.Split('(')[0] == "InfoPanel");
            internal RectTransform[] Effects => Container.Cast<Transform>()
                .Where(child => child.gameObject.activeSelf && child.GetComponent<BindingMap>() && child != Main)
                .Select(child => (RectTransform)child).OrderByDescending(child => Bounds(child).yMax).ToArray();

            internal Rect Bounds(RectTransform rect)
            {
                var points = new Vector3[4];
                rect.GetWorldCorners(points);
                var min = Container.InverseTransformPoint(points[0]);
                var max = Container.InverseTransformPoint(points[2]);
                return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }

            public void Capture(string state)
            {
                var path = Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
                if (string.IsNullOrEmpty(path)) return;
                System.IO.Directory.CreateDirectory(path);
                var saved = RenderTexture.active;
                var image = new Texture2D(texture.width, texture.height, TextureFormat.RGB24, false);
                try
                {
                    Camera.Render();
                    RenderTexture.active = texture;
                    image.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                    image.Apply();
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(path, state + ".png"), image.EncodeToPNG());
                }
                finally { RenderTexture.active = saved; Object.DestroyImmediate(image); }
            }

            public void Dispose()
            {
                Panel.Dispose();
                lifetime.Dispose();
                Camera.targetTexture = null;
                texture.Release();
                Object.Destroy(texture);
                Object.Destroy(Root);
            }
        }

        private static readonly InfoPanelBinder.Card Skill = new InfoPanelBinder.Card(null,
            "指挥一击", "连续攻击敌人后，使攻击力最高的我军人员发动夹攻。", soul: "获得灵魂2点", cooldown: "冷却时间3回合",
            upgrades: "强化技能\n+1 伤害提高5%\n+2 伤害提高5%\n+3 伤害提高5%\n+4 伤害提高5%\n+5 伤害提高10%");

        [UnityTest]
        public IEnumerator SkillCardFollowsTheHeldButtonVerticalCentreOnEitherSide()
        {
            using var surface = new Surface();
            foreach (bool right in new[] { true, false })
            {
                surface.Anchor.anchoredPosition = new Vector2(right ? -650 : 650, 100);
                surface.Panel.ShowSkill(surface.Anchor, Skill, Array.Empty<InfoPanelBinder.Card>(), right);
                yield return null;
                surface.Panel.Tick();
                var button = surface.Bounds(surface.Anchor);
                var card = surface.Bounds(surface.Main);
                Assert.That(card.center.y, Is.EqualTo(button.center.y).Within(.05f),
                    "The main skill card's centre follows its button, rather than aligning its bottom.");
                if (right) Assert.That(card.xMin, Is.GreaterThan(button.xMax));
                else Assert.That(card.xMax, Is.LessThan(button.xMin));

                surface.Anchor.anchoredPosition += new Vector2(0, -180);
                surface.Panel.Tick();
                Assert.That(surface.Bounds(surface.Main).center.y,
                    Is.EqualTo(surface.Bounds(surface.Anchor).center.y).Within(.05f),
                    "A moving skill retains centre alignment without reopening the panel.");
            }
        }

        [UnityTest]
        public IEnumerator SkillCardClampsToBothVerticalSafeEdgesWithoutMovingItsAnchor()
        {
            using var surface = new Surface();
            foreach (float y in new[] { 540f, -540f })
            {
                surface.Anchor.anchoredPosition = new Vector2(-650, y);
                surface.Panel.ShowSkill(surface.Anchor, Skill, Array.Empty<InfoPanelBinder.Card>(), true);
                yield return null;
                surface.Panel.Tick();
                var card = surface.Bounds(surface.Main);
                Assert.That(card.yMin, Is.GreaterThanOrEqualTo(-588.05f));
                Assert.That(card.yMax, Is.LessThanOrEqualTo(588.05f));
                Assert.That(y > 0 ? card.yMax : card.yMin, Is.EqualTo(y > 0 ? 588f : -588f).Within(.05f));
                Assert.That(surface.Anchor.anchoredPosition.y, Is.EqualTo(y));
            }
        }

        [UnityTest]
        public IEnumerator EffectCardsUseTheSkillSurfaceOpacityCorrectionAndKeepTheSlicedSkin()
        {
            using var surface = new Surface();
            var related = new[]
            {
                InfoPanelBinder.Card.Related(null, "命中降低", "命中降低50%。", true, true),
                InfoPanelBinder.Card.Related(null, "额外回合", "令目标可以再行动一次。", false),
                InfoPanelBinder.Card.Related(null, "攻击力提升", "攻击力提升50%。", true)
            };
            surface.Panel.ShowSkill(surface.Anchor, Skill, related, true);
            yield return null;
            surface.Panel.Tick();
            var main = surface.Main.GetComponent<BindingMap>().Require<Image>("background");
            Assert.That(main.material.name, Is.EqualTo("InfoPanelSkill"));
            var images = surface.Effects.Select(effect => effect.GetComponent<BindingMap>()
                .Require<Image>("background")).ToArray();
            Assert.That(images.Length, Is.EqualTo(3));
            yield return new WaitForSecondsRealtime(.45f);
            surface.Panel.Tick();
            Canvas.ForceUpdateCanvases();
            surface.Capture("SkillEffects");
            for (int i = 0; i < images.Length; i++)
            {
                Assert.That(images[i].type, Is.EqualTo(Image.Type.Sliced));
                Assert.That(images[i].sprite, Is.SameAs(AssetDatabase.LoadAssetAtPath<Sprite>(
                    "Assets/Game/Common/Res/Textures/Buttons/BtnSmallWhite.png")));
                Assert.That(images[i].material, Is.SameAs(main.material),
                    "The original white sprite has a translucent body. Correct its opacity before tinting.");
                Assert.That(images[i].color, Is.EqualTo(related[i].EffectTint.Value));
            }
        }

        [UnityTest]
        public IEnumerator AssociatedCardsMoveWithTheCentredMainCardAndKeepTheirAuthoredSpacing()
        {
            using var surface = new Surface();
            surface.Anchor.anchoredPosition = new Vector2(-650, 0);
            var related = new[]
            {
                InfoPanelBinder.Card.Related(null, "夹攻", "使攻击力最高的我军发动基本技能。", false),
                InfoPanelBinder.Card.Related(null, "攻击力提升", "攻击力提高50%。", true)
            };
            surface.Panel.ShowSkill(surface.Anchor, Skill, related, true);
            yield return null;
            surface.Panel.Tick();
            Assert.That(surface.Effects.Length, Is.EqualTo(2));
            var main = surface.Bounds(surface.Main);
            var first = surface.Bounds(surface.Effects[0]);
            var second = surface.Bounds(surface.Effects[1]);
            Assert.That(main.center.y, Is.EqualTo(surface.Bounds(surface.Anchor).center.y).Within(.05f));
            Assert.That(main.yMax - first.yMax, Is.EqualTo(29f).Within(.05f));
            Assert.That(first.yMin - second.yMax, Is.EqualTo(8f).Within(.05f));
            var relative = new[] { first.position - main.position, second.position - main.position };

            surface.Anchor.anchoredPosition += new Vector2(0, -500);
            surface.Panel.Tick();
            var shiftedMain = surface.Bounds(surface.Main);
            var shiftedEffects = surface.Effects.Select(surface.Bounds).ToArray();
            for (int i = 0; i < shiftedEffects.Length; i++)
            {
                Assert.That((shiftedEffects[i].position - shiftedMain.position - relative[i]).sqrMagnitude,
                    Is.LessThan(.001f), "Clamping moves the whole group without tearing related cards away.");
                Assert.That(shiftedEffects[i].yMin, Is.GreaterThanOrEqualTo(-588.05f));
                Assert.That(shiftedEffects[i].yMax, Is.LessThanOrEqualTo(588.05f));
            }
            Assert.That(shiftedMain.yMin, Is.GreaterThanOrEqualTo(-588.05f));
        }

        [UnityTest]
        public IEnumerator ReleasingACentredSkillHoldUnlocksInputThenFinishesTheSharedFade()
        {
            using var surface = new Surface();
            var events = EventSystem.current;
            var ownEvents = events ? null : new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Inspection placement input"), typeof(EventSystem));
            if (!events) events = ownEvents.GetComponent<EventSystem>();
            try
            {
                var hold = surface.Anchor.gameObject.AddComponent<GameLongPress>();
                hold.Held = () => surface.Panel.ShowSkill(surface.Anchor, Skill,
                    Array.Empty<InfoPanelBinder.Card>(), true, hold);
                var pointer = new PointerEventData(events) { pointerId = 17, button = PointerEventData.InputButton.Left };
                hold.OnPointerDown(pointer);
                yield return new WaitForSecondsRealtime(.7f);
                surface.Panel.Tick();
                Assert.That(surface.Panel.IsOpen, Is.True);
                var canvas = surface.Container.GetComponent<CanvasGroup>();
                Assert.That(canvas.alpha, Is.EqualTo(1f));
                Assert.That(surface.Bounds(surface.Main).center.y,
                    Is.EqualTo(surface.Bounds(surface.Anchor).center.y).Within(.05f));
                Assert.That(surface.Container.GetComponent<GraphicRaycaster>().enabled, Is.False);
                hold.OnPointerUp(pointer);
                Assert.That(surface.Panel.IsOpen, Is.False);
                Assert.That(surface.Container.gameObject.activeSelf, Is.True);
                Assert.That(canvas.interactable, Is.False);
                Assert.That(surface.Container.GetComponent<GraphicRaycaster>().enabled,Is.False,
                    "The disabled inspection raycaster releases input while the shared fade exits.");
                Assert.That(hold.ConsumedClick(pointer), Is.True);
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(surface.Container.gameObject.activeSelf, Is.False);
            }
            finally { if (ownEvents) Object.Destroy(ownEvents); }
        }
    }
}
#endif
