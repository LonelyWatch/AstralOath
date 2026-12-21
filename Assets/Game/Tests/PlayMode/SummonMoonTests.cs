#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Summon;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class SummonMoonTests
    {
        [UnityTest, Timeout(60000)]
        public IEnumerator MysticProfileTracksTheVisibleFeatureAndClosesWithoutAReceipt()
        {
            var pool = Pair();
            pool.featuredHeroes = pool.featuredHeroes.Take(1).ToArray();
            pool.entries = pool.entries.Take(1).ToArray();
            using var render = new AnchorRenderScope(new Vector2Int(2464, 1200));
            using var page = new SummonClarityTests.Page(state =>
            {
                state.mysticMedals = 530;
                state.banners[0].bookmarksPerDraw = 5;
                state.banners = state.banners.Append(pool).ToArray();
            }, render, SummonClarityTests.Chinese());
            var map = page.map;
            string Text(string key) => map.Require<GameText>(key).text;
            void Click(string key) => map.Require<GameButton>(key).onClick.Invoke();
            var panel = map.Require<GameObject>("moonPanel");
            var avatar = map.Require<BindingMap>("moonAvatar");
            var face = avatar.Require<Image>("face");
            var tag = map.Require<GameText>("bannerTitle").transform.parent.GetComponent<Image>();
            var caption = (RectTransform)map.Require<GameText>("featuredHero").transform.parent;
            void VerifyProfile(int grade)
            {
                Assert.That(panel.activeInHierarchy, Is.True);
                Assert.That(Text("moonName"), Is.Not.Empty.And.EqualTo(Text("featuredHero")));
                Assert.That(Text("bannerTitle"), Is.EqualTo(pool.title));
                Assert.That(avatar.Require<Image>("role").sprite, Is.SameAs(map.Require<Image>("featuredRole").sprite));
                Assert.That(map.Require<Image>("moonElement").sprite, Is.SameAs(map.Require<Image>("featuredElement").sprite));
                Assert.That(face.sprite, Is.Not.Null);
                for (int i = 0; i < 6; i++)
                    Assert.That(avatar.Require<Image>("star" + i).isActiveAndEnabled, Is.EqualTo(i < grade));
            }
            yield return null;
            yield return null;
            VerifyProfile(5);
            var overlay = map.Require<Image>("moonBanner");
            var bannerPortrait = map.Require<Image>("iseriaPoster");
            Assert.That(overlay.gameObject.activeInHierarchy && overlay.sprite, Is.True);
            Assert.That(overlay.transform.GetSiblingIndex(), Is.LessThan(bannerPortrait.transform.GetSiblingIndex()));
            Assert.That(bannerPortrait.preserveAspect, Is.True);
            Assert.That(overlay.transform.parent.GetComponent<Mask>(), Is.Not.Null);
            var offer = map.Require<CanvasGroup>("featuredOfferLayer");
            var inspect = map.Require<GameButton>("moonInspect");
            offer.alpha = 0;
            Canvas.ForceUpdateCanvases();
            Assert.That(inspect.IsInteractable(), Is.False, "A hidden preview must not intercept clicks during skill playback.");
            offer.alpha = 1;
            Canvas.ForceUpdateCanvases();
            Assert.That(inspect.IsInteractable(), Is.True);
            var gradient = map.Require<Image>("moonGradient");
            Assert.That(gradient.rectTransform.sizeDelta, Is.EqualTo(new Vector2(2400f, 1173.6f)));
            Assert.That(gradient.rectTransform.anchoredPosition.x, Is.EqualTo(-956.8f).Within(.1f));
            Assert.That(map.Require<RawImage>("featuredBackdropImage").texture, Is.SameAs(map.Require<Image>("moonBackdrop").sprite.texture));
            Assert.That(((RectTransform)map.Require<CanvasGroup>("moonSlot").transform).anchoredPosition.x, Is.EqualTo(-408f).Within(1f));
            Assert.That(map.Require<CanvasGroup>("moonSlot2").gameObject.activeSelf, Is.False);
            Assert.That(map.Require<GameObject>("moonDivider").activeSelf, Is.False);
            Assert.That(map.Require<GameObject>("moonLight").activeInHierarchy, Is.True);
            var firstFace = face.sprite;
            var moonTag = tag.sprite;
            float moonY = caption.anchoredPosition.y;
            Click("iseria");
            yield return page.WaitForBanner();
            yield return null;
            VerifyProfile(5);
            Assert.That(face.sprite, Is.SameAs(firstFace));
            Click("moonInspect");
            yield return null;
            Assert.That(map.Require<GameObject>("revealPanel").activeInHierarchy, Is.True);
            Assert.That(Text("revealName"), Is.EqualTo(Text("moonName")));
            Assert.That(Text("nextLabel"), Is.EqualTo("返回"));
            Assert.That(map.Require<GameObject>("revealNew").activeSelf, Is.False);
            Click("next");
            yield return null;
            VerifyProfile(5);
            Assert.That(map.Require<GameObject>("resultPanel").activeSelf, Is.False);
            Assert.That(Text("mysticBalance"), Is.EqualTo("530"));
            Click("covenant");
            yield return page.WaitForBanner();
            yield return null;
            Assert.That(panel.activeSelf, Is.False);
            Assert.That(tag.sprite, Is.Not.SameAs(moonTag));
            Assert.That(caption.anchoredPosition.y, Is.GreaterThan(moonY));
            Click("iseria");
            yield return page.WaitForBanner();
            yield return null;
            VerifyProfile(5);
            Assert.That(caption.anchoredPosition.y, Is.EqualTo(moonY).Within(.1f));
            Assert.That(tag.sprite, Is.SameAs(moonTag));
            Click("moonInspect");
            yield return null;
            Assert.That(map.Require<GameObject>("revealPanel").activeInHierarchy, Is.True);
            Assert.That(Text("revealName"), Is.EqualTo(Text("moonName")));
            Assert.That(Text("nextLabel"), Is.EqualTo("返回"));
            Click("next");
            yield return null;
            VerifyProfile(5);
        }

        private static SummonBanner Pair()
        {
            return new SummonBanner
            {
                id = "rotation_test", revision = "dec", title = "月光召唤", payment = "mystic_medals",
                featuredHero = "c2049", bookmarksPerDraw = 50, guaranteeAfter = 200,
                featuredHeroes = new[]
                {
                    new SummonFeature { heroId = "c2049", skillId = "c2049.s3", background = "arena", poster = "hero" },
                    new SummonFeature { heroId = "c1001", skillId = "c1001.s3", background = "arena", poster = "hero" }
                },
                entries = new[]
                {
                    new SummonEntry { kind = "hero", templateId = "c2049", stars = 5, featured = true },
                    new SummonEntry { kind = "hero", templateId = "c1001", stars = 3, featured = true }
                }
            };
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator MysticPairShowsBothGradesAndInspectsEachMember()
        {
            var pool = Pair();
            using var render = new AnchorRenderScope(new Vector2Int(2464, 1200));
            using var page = new SummonClarityTests.Page(state =>
            {
                state.mysticMedals = 530;
                state.banners[0].bookmarksPerDraw = 5;
                state.banners = state.banners.Append(pool).ToArray();
            }, render, SummonClarityTests.Chinese());
            var map = page.map;
            string Text(string key) => map.Require<GameText>(key).text;
            void Click(string key) => map.Require<GameButton>(key).onClick.Invoke();
            var left = map.Require<CanvasGroup>("moonSlot");
            var right = map.Require<CanvasGroup>("moonSlot2");
            var light = map.Require<GameObject>("moonLight");
            var light2 = map.Require<GameObject>("moonLight2");
            yield return null;
            yield return null;
            Assert.That(left.gameObject.activeInHierarchy && right.gameObject.activeInHierarchy, Is.True);
            Assert.That(((RectTransform)left.transform).anchoredPosition.x, Is.EqualTo(-590f).Within(2f));
            Assert.That(((RectTransform)right.transform).anchoredPosition.x, Is.EqualTo(-233f).Within(2f));
            Assert.That(map.Require<GameObject>("moonDivider").activeInHierarchy, Is.True);
            Assert.That(Text("moonName"), Is.Not.Empty.And.EqualTo(Text("featuredHero")));
            Assert.That(Text("moonName2"), Is.Not.Empty.And.Not.EqualTo(Text("moonName")));
            Assert.That(light.activeInHierarchy && !light2.activeInHierarchy, Is.True);
            Assert.That(left.alpha, Is.GreaterThan(right.alpha));
            var first = map.Require<BindingMap>("moonAvatar");
            var second = map.Require<BindingMap>("moonAvatar2");
            Assert.That(first.Require<Image>("face").sprite, Is.Not.Null);
            Assert.That(second.Require<Image>("face").sprite, Is.Not.Null.And.Not.SameAs(first.Require<Image>("face").sprite));
            for (int i = 0; i < 6; i++)
            {
                Assert.That(first.Require<Image>("star" + i).isActiveAndEnabled, Is.EqualTo(i < 5));
                Assert.That(second.Require<Image>("star" + i).isActiveAndEnabled, Is.EqualTo(i < 3));
            }
            string output = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            if (!string.IsNullOrEmpty(output))
            {
                render.Layer();
                Canvas.ForceUpdateCanvases();
                render.Capture(new AnchorRenderScope.Frame { state = "MysticPair", crop = new Rect(0, 0, 2464, 1200) }, output, null);
            }
            Click("moonInspect2");
            yield return null;
            Assert.That(Text("revealName"), Is.EqualTo(Text("moonName2")));
            Assert.That(Text("nextLabel"), Is.EqualTo("返回"));
            Click("next");
            yield return null;
            Click("moonSelect2");
            yield return page.WaitForBanner();
            yield return null;
            Assert.That(Text("featuredHero"), Is.EqualTo(Text("moonName2")));
            Assert.That(!light.activeInHierarchy && light2.activeInHierarchy, Is.True);
            Assert.That(right.alpha, Is.GreaterThan(left.alpha));
            Click("moonInspect");
            yield return null;
            Assert.That(Text("revealName"), Is.EqualTo(Text("moonName")));
            Click("next");
            yield return null;
            Click("moonSelect");
            yield return page.WaitForBanner();
            yield return null;
            Assert.That(Text("featuredHero"), Is.EqualTo(Text("moonName")));
            Assert.That(Text("mysticBalance"), Is.EqualTo("530"));
            Click("covenant");
            yield return page.WaitForBanner();
            yield return null;
            Assert.That(map.Require<GameObject>("moonPanel").activeSelf, Is.False);
            Click("iseria");
            yield return page.WaitForBanner();
            yield return null;
            Assert.That(left.gameObject.activeInHierarchy && right.gameObject.activeInHierarchy, Is.True);
        }
    }
}
#endif
