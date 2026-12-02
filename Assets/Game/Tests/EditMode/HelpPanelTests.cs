using System;
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class HelpPanelTests
    {
        static BindingMap Panel()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HelpPanel.prefab");
            Assert.That(prefab, Is.Not.Null, "Original help needs its own shared panel, not FeatureNotice.");
            return prefab.GetComponent<BindingMap>();
        }

        [Test]
        public void TheHelpViewUsesTheCommonPanelTransitionAndThreeIndependentSourceScrolls()
        {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(assembly =>
                assembly.GetType("AstralOath.Client.Home.HelpPanel", false)).FirstOrDefault(value => value != null);
            Assert.That(type, Is.Not.Null);
            Assert.That(type.IsSubclassOf(typeof(UIPanelBase)), Is.True);
            var map = Panel();
            var scrolls = new[] { "bodyScroll", "categoryScroll", "groupScroll" }
                .Select(key => map.Require<ScrollRect>(key)).ToArray();
            Assert.That(scrolls.Distinct().Count(), Is.EqualTo(3));
            foreach (var scroll in scrolls)
            {
                Assert.That(scroll.vertical, Is.True);
                Assert.That(scroll.horizontal, Is.False);
                Assert.That(scroll.viewport.GetComponent<RectMask2D>(), Is.Not.Null);
            }
        }

        [Test]
        public void TheSourceFrameAndSelectionUseTheirOwnCorrectCapsWithoutModifyingOtherPanels()
        {
            var map = Panel();
            var frame = map.Require<Image>("frame");
            Assert.That(frame.sprite, Is.Not.Null);
            Assert.That(frame.sprite.border, Is.EqualTo(new Vector4(54, 54, 54, 54)), "help_base bg cap(54,54,258,470).");
            Assert.That(frame.type, Is.EqualTo(Image.Type.Sliced));
            foreach (var key in new[] { "groupTemplate", "categoryTemplate" })
            {
                var selected = map.Require<BindingMap>(key).Require<Image>("selected");
                Assert.That(selected.sprite.border, Is.EqualTo(new Vector4(16, 16, 16, 16)), "help_card cap(16,16,33,34).");
                Assert.That(selected.type, Is.EqualTo(Image.Type.Sliced));
            }
        }

        [Test]
        public void SourceHelpListsKeepTheirRecordedLeadingSpaceAndBoldWhiteGroupInk()
        {
            var map=Panel();
            Assert.That(map.Require<ScrollRect>("groupScroll").content.GetComponent<VerticalLayoutGroup>().padding.top,Is.EqualTo(51));
            Assert.That(map.Require<ScrollRect>("categoryScroll").content.GetComponent<VerticalLayoutGroup>().padding.top,Is.EqualTo(18));
            var group=map.Require<BindingMap>("groupTemplate").Require<GameText>("caption");
            Assert.That((group.fontStyle & TMPro.FontStyles.Bold)!=0,Is.True);
            Assert.That(group.fontSize,Is.EqualTo(52f*.41f*1.5f).Within(.01f));
            var marker=map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Frame/TitleMarker"));
            Assert.That(marker.localEulerAngles.z,Is.EqualTo(270).Within(.01f),"Cocos clockwise 90deg is Unity counterclockwise -90deg.");
        }

        [Test]
        public void TheGroupScrollIndicatorUsesTheOriginalEngineCapsAndNativeMargins()
        {
            var scroll=Panel().Require<ScrollRect>("groupScroll");
            var bar=scroll.verticalScrollbar;
            Assert.That(bar,Is.Not.Null,"The original 132.8 s moving directory shows the Cocos scroll indicator.");
            Assert.That(bar.direction,Is.EqualTo(Scrollbar.Direction.BottomToTop));
            Assert.That(scroll.verticalScrollbarVisibility,Is.EqualTo(ScrollRect.ScrollbarVisibility.AutoHide));
            Assert.That(bar.transition,Is.EqualTo(Selectable.Transition.None));
            var track=(RectTransform)bar.transform;
            Assert.That(track.anchorMin,Is.EqualTo(new Vector2(1,0)));
            Assert.That(track.anchorMax,Is.EqualTo(Vector2.one));
            Assert.That(track.anchoredPosition.x,Is.EqualTo(-20f*1.5f).Within(.01f));
            Assert.That(track.sizeDelta,Is.EqualTo(new Vector2(12,-40)*1.5f));
            var thumb=(Image)bar.targetGraphic;
            Assert.That(AssetDatabase.GetAssetPath(thumb.sprite),Is.EqualTo("Assets/Game/Modules/Home/Res/Help/UI/HelpScrollThumb.png"));
            Assert.That(thumb.sprite.rect.size,Is.EqualTo(new Vector2(12,13)));
            Assert.That(thumb.sprite.border,Is.EqualTo(new Vector4(0,6,0,6)));
            Assert.That(thumb.type,Is.EqualTo(Image.Type.Sliced));
            Assert.That((Color32)thumb.color,Is.EqualTo(new Color32(52,65,87,102)));
            Assert.That(thumb.raycastTarget,Is.False,"The source indicator is display-only; it must not steal scroll gestures.");
            Assert.That(thumb.rectTransform.offsetMin.y,Is.EqualTo(-9).Within(.01f));
            Assert.That(thumb.rectTransform.offsetMax.y,Is.EqualTo(9).Within(.01f));
            Panel().Require<CanvasGroup>("groupScrollHint");
        }

        [Test]
        public void OnlyOutsideDismissesAndPaginationIsBoundByTheDataBinder()
        {
            var map = Panel();
            var face = map.Require<GameButton>("surface");
            var close = map.Require<GameButton>("close");
            Assert.That(face, Is.Not.SameAs(close));
            Assert.That(face.transition, Is.EqualTo(Selectable.Transition.None));
            Assert.That(face.FeedbackSound, Is.EqualTo(GameUiFeedback.Sound.Silent));
            var instance = UnityEngine.Object.Instantiate(map.gameObject);
            try
            {
                var type = AppDomain.CurrentDomain.GetAssemblies().Select(assembly =>
                    assembly.GetType("AstralOath.Client.Home.HelpPanel", false)).First(value => value != null);
                var view = (UIBaseView)Activator.CreateInstance(type);
                typeof(UIBaseView).GetMethod("Attach", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).Invoke(view, new object[] { instance });
                var runtime = instance.GetComponent<BindingMap>();
                Assert.That(runtime.Require<GameButton>("surface").KeepBrightnessOnPress, Is.True);
                Assert.That(runtime.Require<GameButton>("close").KeepBrightnessOnPress, Is.True);
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
            map.Require<GameButton>("previous");
            map.Require<GameButton>("next");
            map.Require<GameText>("pageNumber");
            map.Require<GameText>("description");
            map.Require<Image>("picture");
        }
    }
}
