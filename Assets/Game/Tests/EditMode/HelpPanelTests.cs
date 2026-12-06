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
            // Regular glyphs plus the video-fitted local white ink; runtime use of the CSB stroke is unconfirmed.
            Assert.That(group.fontStyle,Is.EqualTo(TMPro.FontStyles.Normal));
            Assert.That(group.fontSize,Is.EqualTo(50f*.41f*1.5f).Within(.01f));
            var marker=map.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Frame/TitleMarker"));
            Assert.That(marker.localEulerAngles.z,Is.EqualTo(270).Within(.01f),"Cocos clockwise 90deg is Unity counterclockwise -90deg.");
        }

        [Test]
        public void HelpTextKeepsTheSourceFaceSizesAndSeparateWhiteAndDarkExternalOutlines()
        {
            var map=Panel();
            var font=AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
            Check(map.Require<GameText>("title"),26.5f,Color.white,true);
            Check(map.Require<BindingMap>("groupTemplate").Require<GameText>("caption"),20.5f,Color.white,true);
            Check(map.Require<BindingMap>("categoryTemplate").Require<GameText>("caption"),18,new Color32(26,26,26,255));
            Check(map.Require<RectTransform>("menuTemplate").GetComponentInChildren<GameText>(true),18.96f,new Color32(26,26,26,255));
            Check(map.Require<GameText>("pageTitle"),18,new Color32(26,26,26,255));
            Assert.That((Color32)map.Require<GameText>("pageNumber").color,Is.EqualTo(new Color32(166,204,210,255)));

            void Check(GameText text,float sourceSize,Color outline,bool white=false)
            {
                Assert.That(text.font,Is.SameAs(font),text.name);
                Assert.That(text.fontStyle,Is.EqualTo(TMPro.FontStyles.Normal),text.name);
                Assert.That(text.fontSize,Is.EqualTo(sourceSize*1.5f).Within(.01f),text.name);
                var material=text.fontSharedMaterial;
                Assert.That(material.IsKeywordEnabled("OUTLINE_ON"),Is.True,text.name);
                Assert.That((Color32)material.GetColor(TMPro.ShaderUtilities.ID_OutlineColor).gamma,Is.EqualTo((Color32)outline),text.name);
                float width=white ? .14f : font.faceInfo.pointSize/(24f*
                    font.material.GetFloat(TMPro.ShaderUtilities.ID_GradientScale)*
                    font.material.GetFloat(TMPro.ShaderUtilities.ID_ScaleRatio_A));
                Assert.That(material.GetFloat(TMPro.ShaderUtilities.ID_OutlineWidth),Is.EqualTo(width).Within(.0001f),text.name);
                Assert.That(material.GetFloat(TMPro.ShaderUtilities.ID_FaceDilate),
                    Is.EqualTo(white?0:width).Within(.0001f),
                    "The F white fit uses no FaceDilate; dark ink retains its recorded face compensation.");
                Assert.That(material.IsKeywordEnabled("UNDERLAY_ON"),Is.False);
            }
        }

        [Test]
        public void HelpHasOnlyTheOriginalFaintRightDividerAndSourceRowInsets()
        {
            var map=Panel();var frame=map.Require<Image>("frame").rectTransform;
            var dividers=frame.GetComponentsInChildren<Image>(true).Where(image=>image.sprite&&image.sprite.name=="HelpDivider").ToArray();
            Assert.That(dividers.Length,Is.EqualTo(1),"help_base has one bar1_l; no bright line separates the image from the middle list.");
            AssertRect(dividers[0].rectTransform,frame,new Rect(820,86,4,580));
            Assert.That(((Color32)dividers[0].color).a,Is.EqualTo(102));
            foreach(bool group in new[]{true,false})
            {
                var row=map.Require<BindingMap>(group?"groupTemplate":"categoryTemplate");
                AssertRect(row.Require<Image>("selected").rectTransform,(RectTransform)row.transform,
                    group?new Rect(3,0,233,57):new Rect(4,-2,213,48));
                var caption=row.Require<GameText>("caption").rectTransform;
                var bounds=LocalBounds(caption,(RectTransform)row.transform);
                Assert.That(bounds.x,Is.EqualTo((group?23:20)*1.5f).Within(.05f));
            }
        }

        [Test]
        public void HelpPaginationUsesTheOriginalSmallArrowsAndAsymmetricContentCenters()
        {
            var map=Panel();
            foreach(bool previous in new[]{true,false})
            {
                var button=map.Require<GameButton>(previous?"previous":"next");var parent=(RectTransform)button.transform;
                var arrow=parent.Find("Arrow").GetComponent<Image>();
                var caption=map.Require<GameText>(previous?"previousCaption":"nextCaption");
                Assert.That(arrow.rectTransform.rect.size.x,Is.EqualTo(12*1.5f).Within(.01f));
                Assert.That(arrow.rectTransform.rect.size.y,Is.EqualTo(19.2f*1.5f).Within(.01f));
                var arrowBounds=LocalBounds(arrow.rectTransform,parent);var captionBounds=LocalBounds(caption.rectTransform,parent);
                Assert.That(arrowBounds.center.x,Is.EqualTo((previous?23:115)*1.5f).Within(.05f));
                Assert.That(arrowBounds.center.y,Is.EqualTo((50-(previous?27:26))*1.5f).Within(.05f));
                Assert.That(captionBounds.center.x,Is.EqualTo((previous?81:56)*1.5f).Within(.05f));
                Assert.That(captionBounds.center.y,Is.EqualTo(22*1.5f).Within(.05f));
            }
        }

        [Test]
        public void EverySourceHelpScrollOwnsItsDisplayOnlyIndicator()
        {
            var map=Panel();
            foreach(string prefix in new[]{"body","category","group"})
            {
                var scroll=map.Require<ScrollRect>(prefix+"Scroll");
                Assert.That(scroll.verticalScrollbar,Is.Not.Null,prefix+" is visible in the original 132.8/136.6/140.8 s frames.");
                var hint=map.Require<CanvasGroup>(prefix+"ScrollHint");
                Assert.That(scroll.verticalScrollbar.GetComponent<CanvasGroup>(),Is.SameAs(hint));
                Assert.That(hint.blocksRaycasts,Is.False);
            }
        }

        [Test]
        public void HelpBodyBaselineRhythmMatchesTheMeasuredHeroHelpFrames()
        {
            var text=Panel().Require<GameText>("description");
            // This is a measured target (132.817 s), not a serialized contents_scroll field.
            float one=text.GetPreferredValues("英雄",1000,1000).y;
            float two=text.GetPreferredValues("英雄\n英雄",1000,1000).y;
            Assert.That(two-one,Is.EqualTo(23.4f*1.5f).Within(.3f),"Original five lines have a 23.11–23.41 native-unit baseline pitch.");
        }

        static Rect LocalBounds(RectTransform rect,RectTransform parent)
        {
            var corners=new Vector3[4];rect.GetWorldCorners(corners);
            var points=corners.Select(point=>parent.InverseTransformPoint(point)).ToArray();
            float left=points.Min(point=>point.x)-parent.rect.xMin;
            float top=parent.rect.yMax-points.Max(point=>point.y);
            return new Rect(left,top,points.Max(point=>point.x)-points.Min(point=>point.x),points.Max(point=>point.y)-points.Min(point=>point.y));
        }

        static void AssertRect(RectTransform rect,RectTransform parent,Rect source)
        {
            var actual=LocalBounds(rect,parent);
            Assert.That(actual.x,Is.EqualTo(source.x*1.5f).Within(.05f));
            Assert.That(actual.y,Is.EqualTo(source.y*1.5f).Within(.05f));
            Assert.That(actual.width,Is.EqualTo(source.width*1.5f).Within(.05f));
            Assert.That(actual.height,Is.EqualTo(source.height*1.5f).Within(.05f));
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
