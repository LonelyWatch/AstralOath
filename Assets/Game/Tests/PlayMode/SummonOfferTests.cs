#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Client.Summon;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using Page = AstralOath.Client.Tests.SummonClarityTests.Page;

namespace AstralOath.Client.Tests
{
    public sealed class SummonOfferTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const string Preview = "Summon.FeaturedSkillPreview";
        private static readonly Vector2Int Source = new Vector2Int(2348, 1320);
        private static readonly Vector2Int VideoViewport = new Vector2Int(2464, 1200);

        // 无参数，返回 IEnumerator。验证神器单卡演出使用初始攻血、居中卡面和通用详情路径，打开详情不会翻页。
        [UnityTest, Timeout(45000)]
        public IEnumerator ArtifactRevealCentersCardAndRoutesToMaximum()
        {
            using var render = new AnchorRenderScope(VideoViewport);
            var locale = SummonClarityTests.Chinese();
            using var page = new Page(null, render, locale, choiceOnly: true);
            string inspected = null;
            ArtifactInformation detail = null;
            page.binder.OpenInformation = (hero, id, _) =>
            {
                inspected = hero ? null : id;
                var registry = new UIViewRegistry();
                registry.Register<ArtifactInformation>();
                detail = OpenDetail(registry, page);
                var catalog = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
                new ArtifactInformationBinder(detail, catalog.Find(id), locale, page.scope, () => detail.Hide(), showMaximum: true);
                return Task.CompletedTask;
            };
            var show = page.binder.PlayTicketAsync(page.scope, new ChoiceBoxReceipt
                { kind = "artifact", templateId = "efa03", itemId = "artifactTicket45", stars = 4 }, false);
            var next = page.map.Require<GameButton>("next");
            var until = Time.realtimeSinceStartupAsDouble + 30;
            while (!show.IsCompleted && !next.isActiveAndEnabled && Time.realtimeSinceStartupAsDouble < until) yield return null;
            if (show.IsCompleted) show.GetAwaiter().GetResult();
            Assert.That(next.isActiveAndEnabled, Is.True);
            yield return new WaitForSecondsRealtime(1.65f);
            Capture(render, "ArtifactReveal");
            var stage = page.map.Require<GameObject>("revealPanel");
            var card = stage.transform.Find("ArtifactReveal") as RectTransform;
            Assert.That(card && card.gameObject.activeInHierarchy, Is.True);
            Assert.That(Mathf.Abs(card.anchoredPosition.x), Is.LessThan(6f));
            Assert.That(card.rect.height, Is.InRange(880f, 900f));
            Assert.That(card.Find("Attack").GetComponent<GameText>().text, Is.EqualTo("18"));
            Assert.That(card.Find("Health").GetComponent<GameText>().text, Is.EqualTo("27"));
            Assert.That(page.map.Require<GameText>("revealName").text, Is.EqualTo("皎月梦夜"));
            Assert.That(page.map.Require<GameText>("revealStars").text, Is.EqualTo("英雄神器级别"));
            Assert.That(page.map.Require<GameText>("revealLabel").text, Does.Contain("专用"));
            page.map.Require<GameButton>("revealDetails").onClick.Invoke();
            Assert.That(inspected, Is.EqualTo("efa03"));
            yield return new WaitForSecondsRealtime(.35f);
            Capture(render, "ArtifactMaximum");
            var info = detail.Root.GetComponent<BindingMap>();
            Assert.That(info.Require<GameText>("maxAttack").text, Is.EqualTo("234"));
            Assert.That(info.Require<GameText>("maxHealth").text, Is.EqualTo("351"));
            Assert.That(info.Require<GameText>("maxDescription").text, Does.Contain("20%"));
            detail.Hide();
            Assert.That(page.map.Require<GameObject>("revealSpeech").activeSelf, Is.False);
            Assert.That(show.IsCompleted, Is.False);
            next.onClick.Invoke();
            while (!show.IsCompleted && Time.realtimeSinceStartupAsDouble < until) yield return null;
            show.GetAwaiter().GetResult();
            Assert.That(!card || !card.gameObject.activeSelf, Is.True);
        }

        private static void Offer(SummonState state)
        {
            var start = new DateTimeOffset(2026, 12, 19, 1, 50, 26, TimeSpan.Zero);
            state.serverTimeUtc = start.ToString("O");
            state.skystones = 260;
            state.bookmarks = 55;
            state.wishHeroes = new[] { "c1002", "c1006", "c1007", "c1009", "c1015", "c1016", "c1019" };
            state.banners[0].bookmarksPerDraw = 5;
            state.banners = state.banners.Append(new SummonBanner
            {
                id = "ravi", revision = "test", payment = "bookmarks",
                endUtc = start.AddDays(19).AddHours(9).AddMinutes(7.8).ToString("O"),
                featuredHero = "c1019", featuredArtifact = "efw01", misses = 0,
                bookmarksPerDraw = 5, guaranteeAfter = 120, entries = Array.Empty<SummonEntry>(),
                featuredHeroes = new[] { new SummonFeature
                    { heroId = "c1019", skillId = "c1019.s3", poster = "ravi", background = "forest" } }
            }).ToArray();
        }

        private static void Capture(AnchorRenderScope render, string state)
        {
            var output = Environment.GetEnvironmentVariable("ASTRAL_SUMMON_CAPTURE_DIR");
            if (string.IsNullOrEmpty(output)) return;
            render.Layer();
            Canvas.ForceUpdateCanvases();
            var size = render.Resolution;
            render.Capture(new AnchorRenderScope.Frame { state = state, crop = new Rect(0, 0, size.x, size.y) }, output, null);
        }

        // Compare the same white glyphs in the upper left against the recorded
        // frames. Reading the output catches both missing and double conversion.
        private static int HeaderWhite(AnchorRenderScope render)
        {
            render.Layer();
            Canvas.ForceUpdateCanvases();
            var previous = RenderTexture.active;
            var pixels = new Texture2D(300, 110, TextureFormat.RGB24, false);
            try
            {
                render.Camera.Render();
                RenderTexture.active = render.Target;
                pixels.ReadPixels(new Rect(0, render.Resolution.y - 110, 300, 110), 0, 0);
                pixels.Apply();
                var samples = pixels.GetPixels32().Select(p => Math.Min(p.r, Math.Min(p.g, p.b))).ToArray();
                Array.Sort(samples);
                return samples[samples.Length * 99 / 100];
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        [UnityTest]
        public IEnumerator SummonBackdropsMatchRecordedHeaderTransmission()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Backdrop brightness requires GPU readback.");
            using var render = new AnchorRenderScope(Source);
            using var page = new Page(Offer, render, SummonClarityTests.Chinese());
            void Tap(string key) => page.map.Require<GameButton>(key).onClick.Invoke();
            yield return null;
            Assert.That(HeaderWhite(render), Is.GreaterThanOrEqualTo(248));
            Tap("info");
            yield return null;
            Capture(render, "ShadeInfo");
            int info = HeaderWhite(render);
            Tap("infoClose");
            yield return null;

            // Bypass only the storage request. Keep the real panel and its contents.
            var binder = typeof(SummonWindowBinder);
            binder.GetField("storage", Private).SetValue(page.binder, new SummonStorage
                { capacity = 30, heroRoom = 44, artifactRoom = 100, items = Array.Empty<SummonReward>() });
            binder.GetMethod("ShowPanel", Private).Invoke(page.binder, new object[] { "storagePanel" });
            binder.GetMethod("RenderStorage", Private).Invoke(page.binder, null);
            yield return null;
            Capture(render, "ShadeStorage");
            Assert.That(page.map.Require<GameObject>("storageEmpty").activeInHierarchy, Is.True);
            Assert.That(page.map.Require<RectTransform>("storageItems").childCount, Is.Zero);
            Tap("storageArtifact");
            Capture(render, "StorageArtifact");
            Assert.That(page.map.Require<GameObject>("storageArtifactSelected").activeInHierarchy, Is.True);
            Tap("storageHero");
            int storage = HeaderWhite(render);
            Tap("storageClose");
            yield return null;
            Tap("ten");
            yield return null;
            Capture(render, "ShadeConfirm");
            int confirm = HeaderWhite(render);
            var heroRow = page.map.Require<GameObject>("confirmHeroRow");
            Assert.That(heroRow.activeInHierarchy, Is.False, "Single featured ten-draw uses the compact price dialog.");
            var bounds = render.Corners((RectTransform)heroRow.transform.parent);
            Assert.That(bounds[2].y - bounds[0].y, Is.EqualTo(913f).Within(5));
            Assert.That(page.map.Require<GameText>("confirmCost").text, Is.EqualTo("50"));
            Tap("confirmNo");
            yield return null;
            Assert.That(HeaderWhite(render), Is.GreaterThanOrEqualTo(248));
            Assert.That(info, Is.EqualTo(26).Within(4), "information");
            Assert.That(storage, Is.EqualTo(39).Within(4), "storage");
            Assert.That(confirm, Is.EqualTo(29).Within(4), "confirmation");
        }

        [UnityTest]
        public IEnumerator StorageStagesTenDistinctInstancesAndNeverClaimsOnTap()
        {
            foreach (var size in new[] { Source, new Vector2Int(2464, 1200), new Vector2Int(1536, 1152) })
            {
                using var render = new AnchorRenderScope(size);
                using var page = new Page(Offer, render, SummonClarityTests.Chinese());
                var map = page.map;
                GameButton Button(string key) => map.Require<GameButton>(key);
                void Tap(string key) => Button(key).onClick.Invoke();
                string Selected() => map.Require<GameText>("storageCount").text;
                var items = Enumerable.Range(0, 12).Select(i => new SummonReward
                {
                    kind = i == 11 ? "hero" : "artifact", stars = 3, instanceId = "slot" + i,
                    templateId = i == 11 ? "c3052" : "ef302", inStorage = true
                }).ToArray();
                var type = typeof(SummonWindowBinder);
                type.GetField("storage", Private).SetValue(page.binder, new SummonStorage { capacity = 400, heroRoom = 44, artifactRoom = 100, items = items });
                type.GetMethod("ShowPanel", Private).Invoke(page.binder, new object[] { "storagePanel" });
                type.GetMethod("RenderStorage", Private).Invoke(page.binder, null);
                Tap("storageArtifact");
                yield return null;
                Capture(render, "StorageList");
                var sheet = (RectTransform)map.Require<GameText>("storageTitle").transform.parent;
                var bounds = render.Corners(sheet);
                Assert.That(bounds[0].x, Is.GreaterThan(0f));
                Assert.That(bounds[2].x, Is.LessThan(size.x));
                if (size == Source)
                {
                    Assert.That(bounds[2].x - bounds[0].x, Is.EqualTo(1746f).Within(12));
                    Assert.That(bounds[2].y - bounds[0].y, Is.EqualTo(1022f).Within(12));
                }
                Assert.That(Button("storageConfirm").interactable, Is.False);
                var rows = map.Require<RectTransform>("storageItems");
                void Select(int i) => rows.GetChild(i).GetComponent<BindingMap>().Require<GameButton>("button").onClick.Invoke();
                Select(0);
                Select(1);
                Assert.That(Selected(), Does.EndWith("1/10"), "Single mode replaces the current selection.");
                Tap("storageBatch");
                Select(0);
                Assert.That(Selected(), Does.EndWith("2/10"), "Two instances of one template must remain distinct.");
                map.Require<RectTransform>("storageSlots").GetChild(0).GetComponent<GameButton>().onClick.Invoke();
                Assert.That(Selected(), Does.EndWith("1/10"));
                Tap("storageAll");
                Select(10);
                Assert.That(Selected(), Does.EndWith("10/10"));
                Assert.That(Button("storageConfirm").interactable, Is.True);
                yield return new WaitForSecondsRealtime(.3f);
                Capture(render, "StorageSelected");
                var notice = map.Require<GameObject>("noticeToast");
                Assert.That(notice.activeInHierarchy, Is.True);
                Assert.That(notice.transform.GetSiblingIndex(), Is.GreaterThan(
                    map.Require<GameObject>("storagePanel").transform.GetSiblingIndex()),
                    "The overlay must not obscure the selection warning.");
                Tap("storageHero");
                Assert.That(Selected(), Does.EndWith("0/10"), "Do not submit hidden selections after switching tabs.");
                Tap("storageAll");
                Assert.That(Selected(), Does.EndWith("1/10"));
                Tap("storageClear");
                Assert.That(Selected(), Does.EndWith("0/10"));
                Assert.That(Button("storageClear").interactable, Is.False);
                Assert.That(Button("storageConfirm").interactable, Is.False);
                Assert.That(rows.childCount, Is.EqualTo(12));
                var library = (SummonStorage)type.GetField("storage", Private).GetValue(page.binder);
                library.artifactRoom = 3;
                Tap("storageArtifact");
                Tap("storageAll");
                Assert.That(Selected(), Does.EndWith("3/10"), "Respect the current inventory room.");
                Assert.That(map.Require<GameText>("storageRoom").text, Does.EndWith("3"));
            }
        }

        [UnityTest]
        public IEnumerator HeaderAndRateTableRespectRecordedAlignment()
        {
            using var render = new AnchorRenderScope(Source);
            using var page = new Page(Offer, render, SummonClarityTests.Chinese());
            yield return null;
            var bounds = render.Corners((RectTransform)page.map.Require<GameButton>("help").transform);
            Assert.That((bounds[0].x + bounds[2].x) * .5f, Is.EqualTo(365f).Within(5));
            page.map.Require<GameButton>("info").onClick.Invoke();
            yield return null;
            var band = page.map.Require<GameText>("infoHeroTotal").transform.parent.GetChild(1).GetComponent<Image>();
            var preview = page.map.Require<GameButton>("infoPreview");
            Assert.That(preview.GetComponentsInChildren<Image>(true).Count(img => img.sprite != null),
                Is.GreaterThanOrEqualTo(2), "Include the preview lens on the rate card.");
            Assert.That(band.material, Is.Not.EqualTo(band.defaultMaterial),
                "Rate column headers must use the display-space overlay used by the other transparent plates.");
        }

        [UnityTest]
        public IEnumerator OfferUsesServerMinuteAndNamesTheGuaranteedHero()
        {
            foreach (var size in new[] { Source, new Vector2Int(2464, 1200), new Vector2Int(1536, 1152) })
            {
                using var render = new AnchorRenderScope(size);
                using var page = new Page(Offer, render, SummonClarityTests.Chinese());
                yield return null;
                yield return null;
                Capture(render, "Offer");
                Assert.That(page.map.Require<GameText>("bannerTitle").isActiveAndEnabled, Is.True);
                var timer = page.map.Require<GameText>("eventCountdown");
                var pity = page.map.Require<GameText>("pity");
                Assert.That(timer.text, Is.EqualTo("19天 9小时 7分后结束"));
                Assert.That(pity.text, Does.Contain("萝菲").And.Contain("120次"));
                Assert.That(pity.text, Does.Contain("<color="));
                Assert.That(timer.color.b, Is.GreaterThan(timer.color.r));
                Assert.That(timer.fontSizeMax, Is.InRange(25f, 27f));
                Assert.That(pity.fontSizeMax, Is.InRange(25f, 27f));
                Assert.That(timer.fontSharedMaterial.IsKeywordEnabled("OUTLINE_ON"), Is.True);
                Assert.That(page.map.Require<GameText>("singleLabel").text, Is.EqualTo("召唤1次"));
                Assert.That(pity.isTextOverflowing || timer.isTextOverflowing, Is.False);
                page.map.Require<GameButton>("covenant").onClick.Invoke();
                yield return page.WaitForBanner();
                yield return null;
                Assert.That(page.map.Require<GameObject>("eventTimerRow").activeSelf, Is.False);
                Assert.That(pity.text, Is.Empty);
            }
        }

        [UnityTest]
        public IEnumerator WishNamesRemainReadableOnWhiteCostumes()
        {
            using var render = new AnchorRenderScope(Source);
            using var page = new Page(Offer, render, SummonClarityTests.Chinese());
            page.map.Require<GameButton>("covenant").onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            yield return null;
            Capture(render, "Seven");
            var count = page.map.Require<GameText>("wishButtonLabel");
            count.ForceMeshUpdate();
            Assert.That(count.GetParsedText(), Is.EqualTo("愿望单（7/14）"));
            Assert.That(count.textInfo.characterInfo[4].color, Is.EqualTo(count.textInfo.characterInfo[0].color));
            var strip = render.Corners(page.map.Require<RectTransform>("wishCaptionStrip"));
            Assert.That(strip[2].x - strip[0].x, Is.EqualTo(Source.x).Within(4));
            for (int i = 0; i < 7; i++)
            {
                var label = page.map.Require<GameText>("wishHero" + i + "Name");
                Assert.That(label.fontSharedMaterial.GetFloat("_OutlineWidth"), Is.InRange(.32f, .36f));
                // In the mobile SDF pass the difference controls the white strokes independently
                // of the outer boundary. Do not swallow thin strokes to widen the outline.
                float inner = label.fontSharedMaterial.GetFloat("_FaceDilate") - label.fontSharedMaterial.GetFloat("_OutlineWidth");
                Assert.That(inner, Is.InRange(-.07f, -.02f));
                Assert.That(label.isTextOverflowing, Is.False);
                var owned = page.map.Require<GameText>("wishHero" + i + "Owned");
                Assert.That(owned.fontSharedMaterial.IsKeywordEnabled("OUTLINE_ON"), Is.True);
            }
        }

        [UnityTest]
        public IEnumerator FullWishlistHighlightsTheWholeCount()
        {
            using var render = new AnchorRenderScope(Source);
            using var page = new Page(state =>
            {
                Offer(state);
                // Slots 2, 3 and 5 match the recorded 06:34 frame.
                state.wishHeroes = new[] { "c1076", "c1002", "c1102", "c1009", "c1095", "c1016", "c1019" };
                state.wishArtifacts = new[] { "efw01", "efw02", "efw03", "efw04", "efw05", "efw06", "efw07" };
            }, render, SummonClarityTests.Chinese());
            page.map.Require<GameButton>("covenant").onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            yield return null;
            Capture(render, "SevenFull");
            var pickupCaption = page.map.Require<GameText>("featuredHero").transform.parent;
            Assert.That(pickupCaption.gameObject.activeInHierarchy, Is.False,
                "The pickup category plate and glow must disappear with the label.");
            var label = page.map.Require<GameText>("wishButtonLabel");
            label.ForceMeshUpdate();
            var text = label.GetParsedText();
            int start = text.IndexOf('（');
            Assert.That(start, Is.Positive);
            Assert.That(text.Substring(start), Is.EqualTo("（14/14）"));
            for (int i = 0; i < text.Length; i++)
            {
                Color32 ink = label.textInfo.characterInfo[i].color;
                if (i < start) Assert.That(Math.Abs(ink.g - ink.r), Is.LessThan(10), text);
                else Assert.That(ink.g - ink.r, Is.GreaterThan(50), "Count character " + text[i]);
            }
        }

        [UnityTest]
        public IEnumerator WishPortraitsLeaveTheAccountHeaderClear()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Portrait coverage requires GPU readback.");
            using var render = new AnchorRenderScope(Source);
            using var page = new Page(Offer, render, SummonClarityTests.Chinese());
            page.map.Require<GameButton>("covenant").onClick.Invoke();
            yield return page.WaitForBanner();
            yield return null;
            yield return null;
            var strip = page.map.Require<RectTransform>("wishPortraitStrip");
            render.Layer();
            var previous = RenderTexture.active;
            const int height = 640;
            var pixels = new Texture2D(Source.x, height, TextureFormat.RGB24, false);
            Color32[] Read()
            {
                Canvas.ForceUpdateCanvases();
                render.Camera.Render();
                RenderTexture.active = render.Target;
                pixels.ReadPixels(new Rect(0, Source.y - height, Source.x, height), 0, 0);
                pixels.Apply();
                return pixels.GetPixels32();
            }
            try
            {
                // Only the portraits change between the two renders, even when the currency text changes.
                var visible = Read();
                strip.gameObject.SetActive(false);
                var blank = Read();
                int intrusions = 0, hardEdge = 0;
                for (int i = 0; i < 7; i++)
                {
                    var rect = page.map.Require<RawImage>("wishHero" + i).rectTransform;
                    Assert.That(rect.localScale.x, Is.EqualTo(rect.localScale.y).Within(.001f));
                    int occupied = 0, top = height;
                    for (int y = 0; y < height; y++)
                    for (int x = 525 + 250 * i; x < 775 + 250 * i; x++)
                    {
                        int offset = (height - y - 1) * Source.x + x;
                        var a = visible[offset];
                        var b = blank[offset];
                        if (Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) < 48) continue;
                        top = Math.Min(top, y);
                        if (y < 100) intrusions++;
                        // The blade at the top of the last two slots must blend into
                        // the sky immediately below the divider at source row 123.
                        if (x > 1820 && y >= 123 && y < 130) hardEdge++;
                        else if (y >= 300) occupied++;
                    }
                    Debug.Log($"Wish slot {i} top={top} body={occupied}");
                    Assert.That(occupied, Is.GreaterThan(12000), "Missing or over-shrunk portrait " + i);
                }
                Assert.That(intrusions, Is.LessThan(100), "Portraits extend into the account controls.");
                Assert.That(hardEdge, Is.LessThan(100), "A solid portrait edge meets the header divider.");
            }
            finally
            {
                strip.gameObject.SetActive(true);
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static readonly string[] TicketKinds = { "hero", "artifact" };

        /// <summary>参数 kind 是券的奖励类别。返回逐帧测试，验证通用演出正常结束、未写卡池回执和结果页。</summary>
        [UnityTest, Timeout(45000)]
        public IEnumerator TicketRewardUsesRevealWithoutBannerReceipt([ValueSource(nameof(TicketKinds))] string kind)
        {
            using var render = new AnchorRenderScope(Source);
            using var page = new Page(null, render, SummonClarityTests.Chinese(), choiceOnly: true);
            var grant = new ChoiceBoxReceipt { kind = kind, templateId = kind == "hero" ? "c5071" : "efr02",
                itemId = kind == "hero" ? "heroTicket45" : "artifactTicket5", stars = 5 };
            var show = page.binder.PlayTicketAsync(page.scope, grant, true);
            var next = page.map.Require<GameButton>("next");
            var until = Time.realtimeSinceStartupAsDouble + 30;
            while (!show.IsCompleted && !next.isActiveAndEnabled && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.That(page.map.Require<GameObject>("revealPanel").activeInHierarchy, Is.True);
            Assert.That(page.map.Require<GameText>("revealName").text, Is.Not.Empty);
            page.map.Require<GameButton>("revealDismiss").onClick.Invoke();
            next.onClick.Invoke();
            while (!show.IsCompleted && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.That(show.IsCompleted, Is.True);
            show.GetAwaiter().GetResult();
            Assert.That(page.map.Require<GameObject>("resultPanel").activeInHierarchy, Is.False);
            Assert.That(typeof(SummonWindowBinder).GetField("lastReceipt", Private).GetValue(page.binder), Is.Null);
        }

        // 参数 artifact（bool）指示神器或普通英雄。返回 IEnumerator，逐帧核对头像一次齐备、过滤、取消和复用。
        [UnityTest, Timeout(45000)]
        public IEnumerator SharedTicketSelection([Values(false,true)] bool artifact)
        {
            using var render = new AnchorRenderScope(Source);
            using var page = new Page(null, render, SummonClarityTests.Chinese(), choiceOnly:true);
            var ids = artifact
                ? AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset")
                    .Catalog.Templates.Where(x=>x.Stars==5).Select(x=>x.Id).Take(21).ToArray()
                : AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset")
                    .heroes.Where(x=>x.growth?.nativeStars==5 && x.elementId is not ("light" or "dark")).Select(x=>x.id).Take(24).ToArray();
            Assert.Greater(ids.Length,artifact ? 3 : 9);
            // 将截图所用莉莉亚斯放在第二行首位，复查职业、双灵魂和选框。
            if (!artifact)
            {
                var roster = ids.Where(id=>id!="c1089").Take(23).ToList();
                roster.Insert(3,"c1089");
                ids=roster.ToArray();
            }
            var options = new ChoiceBoxOptions { kind=artifact?"artifact":"hero", quantity=1,
                itemId=artifact?"rookie_artifact_choice":"rookie_hero_choice", templateIds=ids };
            var bag = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            bool sent=false;
            var show=page.binder.OpenChoiceAsync(page.scope,options,new[] {ids[0]},
                bag.GetComponent<BindingMap>().Require<GameObject>("transferPrompt"), (_,_)=>{
                    sent=true; return Task.FromResult<ChoiceBoxReceipt>(null);
                });
            yield return null;
            if(show.IsFaulted)show.GetAwaiter().GetResult();
            var panel=page.view.Root.transform.Find("ChoiceBox/Selection");
            var grid=panel.Find("Candidates/Roster");
            Assert.AreEqual(ids.Length, grid.childCount);
            var scroll=grid.parent.GetComponent<ScrollRect>();
            if (ids.Length > 9) Assert.Greater(scroll.content.rect.height,scroll.viewport.rect.height);
            else Assert.AreEqual(scroll.viewport.rect.height,scroll.content.rect.height);
            var catalog = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var heroes = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset").heroes;
            foreach (Transform tile in grid)
            {
                var map = tile.Find("Face").GetComponent<BindingMap>();
                Assert.IsNotNull(map,"候选必须复用通用预制，不能只放一张图片");
                Assert.IsNotNull(map.Require<Image>(artifact ? "icon" : "face").sprite);
                string id = ids[tile.GetSiblingIndex()];
                string job = artifact ? catalog.Find(id).template.HeroClass : heroes.Single(h=>h.id==id).heroClass;
                var role = map.Require<Image>("role");
                Assert.That(role.enabled,Is.EqualTo(!string.IsNullOrEmpty(job)),id);
                if (string.IsNullOrEmpty(job)) Assert.That(role.sprite,Is.Null,id);
                else Assert.That(role.sprite,Is.SameAs(heroes.First(h=>h.heroClass==job).role),id);
                if (artifact) Assert.That(map.Require<Image>("icon").sprite,Is.SameAs(catalog.Find(id).combatIcon),id);
                Assert.IsFalse(map.GetComponentsInChildren<Graphic>(true).Any(x=>x.raycastTarget),"子控件不能截获选中或滚动");
                if (!artifact)
                {
                    Assert.IsNotNull(map.GetComponent<AuthoredHeightLayout>());
                    Assert.IsFalse(map.Require<BindingMap>("level").gameObject.activeSelf);
                    Assert.IsTrue(map.Require<Image>("star4").enabled);
                    Assert.IsFalse(map.Require<Image>("star5").enabled);
                }
            }
            Assert.IsNotNull(panel.Find("Help/Glyph").GetComponent<Image>().sprite);
            Assert.IsNotNull(panel.Find("Filter/Glyph").GetComponent<Image>().sprite);
            Assert.AreNotSame(panel.Find("Check").GetComponent<Image>().sprite,panel.Find("Inspect").GetComponent<Image>().sprite);
            panel.Find("Help").GetComponent<GameButton>().onClick.Invoke();
            Assert.IsTrue(panel.Find("Rules").gameObject.activeSelf);
            panel.Find("Help").GetComponent<GameButton>().onClick.Invoke();
            Assert.IsFalse(panel.Find("Rules").gameObject.activeSelf);
            var next=grid.GetChild(1);
            panel.Find("OnlyNew").GetComponent<GameButton>().onClick.Invoke();
            Assert.IsFalse(grid.GetChild(0).gameObject.activeSelf);
            Assert.IsTrue(next.Find("Selection").gameObject.activeSelf);
            panel.Find("OnlyNew").GetComponent<GameButton>().onClick.Invoke();
            Assert.AreSame(next,grid.GetChild(1));
            panel.Find("Filter").GetComponent<GameButton>().onClick.Invoke();
            Assert.IsTrue(panel.Find("Filters").gameObject.activeSelf);
            panel.Find("Filters/Apply").GetComponent<GameButton>().onClick.Invoke();
            yield return null;
            if (!artifact)
            {
                grid.GetChild(3).GetComponent<GameButton>().onClick.Invoke();
                yield return null;
                Assert.AreEqual("莉莉亚斯",panel.Find("Name").GetComponent<GameText>().text);
                var skill=panel.Find("Skill0").GetComponentInChildren<BindingMap>();
                Assert.True(skill.Require<Image>("soul").enabled);
                Assert.True(skill.Require<Image>("soul").transform.Find("ExtraSoul").GetComponent<Image>().enabled);
                Assert.AreSame(page.map.Require<BindingMap>("moonAvatar").Require<Image>("gold").sprite,
                    panel.Find("Grade/Star").GetComponent<Image>().sprite);
                Assert.IsTrue(panel.Find("Imprint/Lock").gameObject.activeInHierarchy);
                Assert.Less(panel.Find("Intro").GetComponent<GameText>().color.r,.8f);
            }
            Capture(render,artifact?"ArtifactChoice":"HeroChoice");
            var intro=(RectTransform)panel.Find("Intro");
            var title=(RectTransform)panel.Find("Name");
            Assert.Less(intro.anchoredPosition.y+intro.rect.height/2,title.anchoredPosition.y-title.rect.height/2);
            if (artifact)
            {
                var grade = (RectTransform)panel.Find("Grade");
                var clip = (RectTransform)panel.Find("ArtClip");
                var card = (RectTransform)clip.Find("Artwork");
                Assert.Less(grade.anchoredPosition.x + grade.rect.width/2,
                    clip.anchoredPosition.x + card.anchoredPosition.x - card.rect.width/2, "神器星级应避开卡面");
            }
            scroll.verticalNormalizedPosition=0;
            grid.GetChild(ids.Length-1).GetComponent<GameButton>().onClick.Invoke();
            Assert.IsTrue(grid.GetChild(ids.Length-1).Find("Selection").gameObject.activeSelf);
            yield return null;
            Capture(render,artifact?"ArtifactChoiceEnd":"HeroChoiceEnd");
            panel.Find("Choose").GetComponent<GameButton>().onClick.Invoke();
            Assert.IsTrue(panel.parent.Find("Confirmation").gameObject.activeSelf);
            var pickedName=panel.Find("Name").GetComponent<GameText>().text;
            Assert.That(panel.parent.Find("Confirmation").GetComponentInChildren<BannerTextLayout>()
                .GetComponent<BindingMap>().Require<GameText>("body").text,Does.Contain(pickedName));
            panel.parent.Find("Confirmation").GetComponentInChildren<BannerTextLayout>()
                .GetComponent<BindingMap>().Require<GameButton>("cancel").onClick.Invoke();
            panel.Find("Cancel").GetComponent<GameButton>().onClick.Invoke();
            while(!show.IsCompleted)yield return null;
            show.GetAwaiter().GetResult();
            Assert.IsFalse(sent);
        }

        // 无参数，返回 IEnumerator。背包用过同一个确认弹板再开自选箱时，克隆层不能继承透明、禁用的退出状态。
        [UnityTest, Timeout(45000)]
        public IEnumerator ChoiceConfirmationAfterTicketFadeStillReceivesClicks()
        {
            using var render = new AnchorRenderScope(Source);
            using var page = new Page(null, render, SummonClarityTests.Chinese(), choiceOnly: true);
            var bag = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var template = UnityEngine.Object.Instantiate(bag.GetComponent<BindingMap>().Require<GameObject>("transferPrompt"),
                page.canvas.transform, false);
            var panels = new UIPanelBase.Panels(page.scope.Token);
            var enter = panels.SetVisibleAsync(template, true);
            while (!enter.IsCompleted) yield return null;
            Assert.That(enter.GetAwaiter().GetResult(), Is.True);
            var leave = panels.SetVisibleAsync(template, false);
            while (!leave.IsCompleted) yield return null;
            Assert.That(leave.GetAwaiter().GetResult(), Is.True);
            var source = template.GetComponent<CanvasGroup>();
            Assert.That(source.alpha, Is.Zero);
            Assert.That(source.interactable, Is.False);
            var options = new ChoiceBoxOptions { kind = "hero", itemId = "rookie_hero_choice", quantity = 1,
                templateIds = new[] { "c1089", "c1017" } };
            bool sent = false;
            var selection = page.binder.OpenChoiceAsync(page.scope, options, Array.Empty<string>(), template, (_, _) =>
            {
                sent = true;
                return Task.FromResult<ChoiceBoxReceipt>(null);
            });
            yield return new WaitForSecondsRealtime(.45f);
            if (selection.IsFaulted) selection.GetAwaiter().GetResult();
            var stage = page.view.Root.transform.Find("ChoiceBox/Selection");
            stage.Find("Choose").GetComponent<GameButton>().onClick.Invoke();
            var modal = stage.parent.Find("Confirmation");
            var popup = modal.GetComponent<CanvasGroup>();
            Assert.That(modal.gameObject.activeInHierarchy, Is.True);
            Assert.That(popup.alpha, Is.EqualTo(1f), "透明的全屏确认层会吞掉所有点按");
            Assert.That(popup.blocksRaycasts, Is.True);
            Capture(render, "TicketConfirmationAfterFade");
            var panel = modal.GetComponentInChildren<BannerTextLayout>().GetComponent<BindingMap>();
            Assert.That(panel.Require<GameButton>("confirm").IsInteractable(), Is.True);
            var cancel = panel.Require<GameButton>("cancel");
            Assert.That(cancel.IsInteractable(), Is.True);
            cancel.onClick.Invoke();
            Assert.That(modal.gameObject.activeSelf, Is.False);
            Assert.That(source.alpha, Is.Zero, "不能反向修改背包里已关闭的原弹板");
            Assert.That(source.interactable, Is.False);
            var choose = stage.Find("Choose").GetComponent<GameButton>();
            Assert.That(choose.IsInteractable(), Is.True);
            choose.onClick.Invoke();
            Assert.That(modal.gameObject.activeInHierarchy && cancel.IsInteractable(), Is.True);
            cancel.onClick.Invoke();
            Assert.That(modal.gameObject.activeSelf, Is.False);
            stage.Find("Cancel").GetComponent<GameButton>().onClick.Invoke();
            var until = Time.realtimeSinceStartupAsDouble + 2;
            while (!selection.IsCompleted && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.That(selection.IsCompleted, Is.True);
            selection.GetAwaiter().GetResult();
            Assert.That(sent, Is.False);
        }

        private static readonly Vector2Int[] ChoiceSizes = { Source, new(2464, 1200), new(1536, 1152) };

        /// <summary>参数 size 为待验证的窗口分辨率。返回 IEnumerator，验证弹板、取消、重复点击与独立获得演出。</summary>
        [UnityTest, Timeout(45000)]
        public IEnumerator MoonlightChoicePreviewsSixAndRevealsOnlyTheConfirmedHero([ValueSource(nameof(ChoiceSizes))] Vector2Int size)
        {
            using var render = new AnchorRenderScope(size);
            using var page = new Page(null, render, SummonClarityTests.Chinese(), choiceOnly: true);
            var options = new ChoiceBoxOptions { kind = "hero", itemId = "moonlight_hero_choice", quantity = 1,
                templateIds = new[] { "c2007", "c2012", "c2047", "c1022", "c2006", "c2050" } };
            var pending = new TaskCompletionSource<ChoiceBoxReceipt>();
            int attempts = 0;
            string confirmed = null;
            var bag = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var template = bag.GetComponent<BindingMap>().Require<GameObject>("transferPrompt");
            var show = page.binder.OpenChoiceAsync(page.scope, options, new[] { "c2050" }, template, (id, token) =>
            {
                attempts++;
                confirmed = id;
                return pending.Task;
            });
            yield return null;
            var stage = page.view.Root.transform.Find("ChoiceBox/Selection");
            Assert.That(stage, Is.Not.Null);
            Assert.That(stage.Find("Candidates/Roster").childCount, Is.EqualTo(6));
            stage.Find("Candidates/Roster/c2050").GetComponent<GameButton>().onClick.Invoke();
            Assert.That(stage.Find("Candidates/Roster/c2050/Selection").gameObject.activeSelf, Is.True);
            Assert.That(attempts, Is.Zero);
            yield return null;
            Capture(render, "MoonlightBook");
            Assert.That(stage.Find("OnlyNew"),Is.Not.Null);
            Assert.That(stage.Find("Filter"),Is.Not.Null);
            Assert.That(stage.GetComponentInChildren<ScrollRect>(),Is.Not.Null);
            var onlyNew=stage.Find("OnlyNew").GetComponent<GameButton>();
            onlyNew.onClick.Invoke();
            Assert.False(stage.Find("Candidates/Roster/c2050").gameObject.activeSelf);
            onlyNew.onClick.Invoke();
            stage.Find("Candidates/Roster/c2050").GetComponent<GameButton>().onClick.Invoke();
            stage.Find("Choose").GetComponent<GameButton>().onClick.Invoke();
            Assert.That(attempts, Is.Zero);
            Capture(render, "MoonlightBookConfirm");
            var modal = stage.parent.Find("Confirmation");
            Assert.That(modal, Is.Not.Null, "确认弹板应在全屏层，独立于缩放的选人面板。");
            var confirmation = modal.GetComponentInChildren<BannerTextLayout>().GetComponent<BindingMap>();
            var sourcePanel = bag.GetComponent<BindingMap>().Require<BindingMap>("transferQuestion");
            Assert.That(confirmation, Is.Not.SameAs(sourcePanel));
            foreach (string key in new[] { "cancel", "confirm" })
                Assert.That(confirmation.Require<GameButton>(key).image.sprite, Is.SameAs(sourcePanel.Require<GameButton>(key).image.sprite));
            Assert.That(((RectTransform)confirmation.transform).rect.width, Is.EqualTo(((RectTransform)modal).rect.width).Within(1f));
            Assert.That(confirmation.Require<GameText>("title").text, Is.EqualTo("5★月光英雄自选箱"));
            Assert.That(stage.Find("Heading").GetComponent<GameText>().text, Is.EqualTo("5★月光英雄自选箱"));
            Assert.That(confirmation.Require<GameText>("body").text, Does.Contain("幻影的泰妮布里雅"));
            Assert.That(confirmation.Require<GameText>("cancelLabel").text, Is.EqualTo("取消"));
            Assert.That(confirmation.Require<GameText>("confirmLabel").text, Is.EqualTo("确认"));
            Assert.That(((RectTransform)modal).rect.size, Is.EqualTo(((RectTransform)stage.parent).rect.size));
            confirmation.Require<GameButton>("cancel").onClick.Invoke();
            Assert.That(modal.gameObject.activeSelf, Is.False);
            Assert.That(attempts, Is.Zero);
            stage.Find("Choose").GetComponent<GameButton>().onClick.Invoke();
            var confirm = confirmation.Require<GameButton>("confirm");
            confirm.onClick.Invoke();
            confirm.onClick.Invoke();
            Assert.That(attempts, Is.EqualTo(1));
            Assert.That(confirmed, Is.EqualTo("c2050"));
            pending.SetResult(new ChoiceBoxReceipt { itemId = options.itemId, kind = "hero", templateId = confirmed, stars = 5 });
            var next = page.map.Require<GameButton>("next");
            var until = Time.realtimeSinceStartupAsDouble + 30;
            while (!show.IsCompleted && !next.isActiveAndEnabled && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.That(page.map.Require<GameObject>("revealSpeech").activeInHierarchy, Is.True);
            Assert.That(page.map.Require<GameObject>("revealNew").activeSelf, Is.False);
            Assert.That(page.map.Require<GameText>("revealName").text, Does.Contain("泰妮布里雅"));
            yield return null;
            Capture(render, "MoonlightBookReveal");
            page.map.Require<GameButton>("revealDismiss").onClick.Invoke();
            next.onClick.Invoke();
            while (!show.IsCompleted && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Assert.That(show.IsCompleted, Is.True);
            show.GetAwaiter().GetResult();
            Assert.That(page.map.Require<GameObject>("resultPanel").activeInHierarchy, Is.False);
            Assert.That(typeof(SummonWindowBinder).GetField("lastReceipt", Private).GetValue(page.binder), Is.Null);
        }

        [UnityTest, Timeout(45000)]
        public IEnumerator DuplicateHeroPlaysAcquisitionLineFromTheCurrentRoster()
        {
            using var render = new AnchorRenderScope(Source);
            using var page = new Page(null, render, SummonClarityTests.Chinese());
            var receipt = new SummonReceipt
            {
                bannerId = "covenant", count = 1, payment = "free",
                results = new[] { new SummonReward { position = 1, kind = "hero", templateId = "c5071", stars = 5 } }
            };
            var show = (Task)typeof(SummonWindowBinder).GetMethod("ShowReceipt", Private).Invoke(page.binder,
                new object[] { receipt, page.scope.Token, false });
            var next = page.map.Require<GameButton>("next");
            var deadline = Time.realtimeSinceStartupAsDouble + 30;
            var player = typeof(SummonWindowBinder).GetField("player", Private).GetValue(page.binder);
            var elapsed = player.GetType().GetField("elapsed", Private);
            var clock = -1f;
            var phase = 0;
            var probe = new Texture2D(4, 4, TextureFormat.RGB24, false);
            int peak = 0, valley = 255;
            bool observedTransition = false;
            try
            {
                while (!next.isActiveAndEnabled && !show.IsCompleted && Time.realtimeSinceStartupAsDouble < deadline)
                {
                    yield return null;
                    float time = (float)elapsed.GetValue(player);
                    if (time < clock) phase++;
                    clock = time;
                    if ((phase == 1 && time > 3.1f) || (phase == 2 && time < .5f))
                    {
                        var surface = (RenderTexture)page.map.Require<RawImage>("effectCanvas").texture;
                        var previous = RenderTexture.active;
                        try
                        {
                            RenderTexture.active = surface;
                            probe.ReadPixels(new Rect(surface.width / 5, surface.height / 2, 4, 4), 0, 0);
                            probe.Apply();
                            var sample = (Color32)probe.GetPixel(1, 1);
                            int brightness = Math.Min(sample.r, Math.Min(sample.g, sample.b));
                            if (phase == 1)
                            {
                                peak = Math.Max(peak, brightness);
                                if (peak >= 250) valley = Math.Min(valley, brightness);
                            }
                            else observedTransition = true;
                        }
                        finally { RenderTexture.active = previous; }
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(probe); }
            TestContext.WriteLine($"White transition at (20%,50%) peak {peak} minimum {valley}");
            Assert.That(peak, Is.GreaterThanOrEqualTo(250));
            Assert.That(observedTransition, Is.True);
            Assert.That(valley, Is.GreaterThanOrEqualTo(245), "Do not fade out and flash again at the reveal cut.");
            Capture(render, "DuplicateHero");
            Assert.That(next.isActiveAndEnabled, Is.True);
            var speech = page.map.Require<GameObject>("revealSpeech");
            Assert.That(speech.activeInHierarchy, Is.True);
            var line = page.map.Require<GameText>("revealQuote").text;
            Assert.That(line, Is.Not.Empty.And.Not.Contain("summon."));
            var cue = typeof(SummonWindowBinder).GetField("acquisitionVoice", Private);
            Assert.That(cue?.GetValue(page.binder), Is.Not.Null, "The active hero has no baked clip. Play the roster get event.");
            page.map.Require<GameButton>("revealDismiss").onClick.Invoke();
            Assert.That(cue.GetValue(page.binder), Is.Null);
            next.onClick.Invoke();
            while (!show.IsCompleted) yield return null;
            show.GetAwaiter().GetResult();
            Assert.That(page.map.Require<GameObject>("resultPanel").activeInHierarchy, Is.True);
        }

        // 验证愿望单满七项时走通用底部提示且不改写计数。无参数，返回 IEnumerator，逐帧驱动真实界面。
        [UnityTest]
        public IEnumerator WishlistLimitUsesNoticeAndPreservesSelection()
        {
            using var render = new AnchorRenderScope(Source);
            var locale = SummonClarityTests.Chinese();
            using var page = new Page(state => state.wishHeroCandidates = state.wishHeroes.Append("c2049").ToArray(), render, locale);
            var map = page.map;
            map.Require<GameButton>("wish").onClick.Invoke();
            yield return null;
            var count = map.Require<GameText>("wishCount");
            var original = count.text;
            var visible = count.gameObject.activeSelf;
            var cards = map.Require<RectTransform>("wishItems").Cast<Transform>()
                .Select(card => card.GetComponent<BindingMap>()).ToArray();
            var extra = cards.Single(card => !card.Require<Image>("selected").enabled);
            extra.Require<GameButton>("button").onClick.Invoke();
            yield return null;
            var notice = map.Require<GameObject>("noticeToast");
            Assert.That(notice.activeInHierarchy, Is.True);
            Assert.That(notice.transform.GetSiblingIndex(), Is.GreaterThan(map.Require<GameObject>("wishPanel").transform.GetSiblingIndex()));
            Assert.That(notice.GetComponentsInChildren<GameText>().Select(label => label.text), Does.Contain(locale.Resolve("summon.wish.full")));
            Assert.That(count.text, Is.EqualTo(original));
            Assert.That(count.gameObject.activeSelf, Is.EqualTo(visible));
            yield return new WaitForSecondsRealtime(.3f);
            Capture(render, "WishFullNotice");
            Assert.That(cards.Count(card => card.Require<Image>("selected").enabled), Is.EqualTo(7));
            Assert.That(extra.Require<Image>("selected").enabled, Is.False);
        }

        [UnityTest]
        public IEnumerator WishlistKeepsCardInstancesAndTheFilteredSelection()
        {
            using var render = new AnchorRenderScope(Source);
            using var page = new Page(null, render, SummonClarityTests.Chinese());
            void Tap(string key) => page.map.Require<GameButton>(key).onClick.Invoke();
            Tap("wish");
            yield return null;
            var cards = page.map.Require<RectTransform>("wishItems");
            var stable = cards.GetChild(1).GetComponent<BindingMap>();
            var toggled = cards.GetChild(0).GetComponent<BindingMap>();
            var sprite = stable.Require<Image>("icon").sprite;
            Assert.That(sprite, Is.Not.Null);
            toggled.Require<GameButton>("button").onClick.Invoke();
            Assert.That(cards.childCount, Is.EqualTo(7), "Only the selected marker changes.");
            Assert.That(toggled.Require<Image>("selected").enabled, Is.False);
            yield return null;
            Assert.That(stable && stable.gameObject.activeInHierarchy, Is.True);
            Assert.That(stable.Require<Image>("icon").sprite, Is.SameAs(sprite));
            Tap("wishFilter");
            yield return new WaitForSecondsRealtime(.35f);
            Capture(render, "WishCommonFilter");
            var filter = page.map.Require<GameObject>("wishFilters").GetComponent<BindingMap>();
            Assert.That(filter, Is.Not.Null);
            Assert.That(filter.Require<BindingMap>("element").gameObject.activeInHierarchy, Is.True);
            Assert.That(filter.Require<BindingMap>("class").gameObject.activeInHierarchy, Is.True);
            var options = filter.Require<BindingMap>("class").Require<RectTransform>("options");
            GameButton Role(string key) => options.Cast<Transform>().Single(option =>
                global::AstralOath.Client.Core.NodeLabel.Original(option.name) == key).GetComponent<BindingMap>().Require<GameButton>("button");
            Role("knight").onClick.Invoke();
            Assert.That(cards.Cast<Transform>().Count(child => child.gameObject.activeSelf), Is.InRange(1, 6));
            Role("all").onClick.Invoke();
            Assert.That(cards.Cast<Transform>().Count(child => child.gameObject.activeSelf), Is.EqualTo(7));
            filter.Require<GameButton>("close").onClick.Invoke();
            yield return null;
            Assert.That(page.map.Require<GameObject>("wishPanel").activeInHierarchy, Is.True);
        }

        // 无参数，返回 IEnumerator。验证免费单抽、史诗不足时的十连退回、召唤设置及二十抽入口。
        [UnityTest]
        public IEnumerator DailySingleUsesFreeQuoteAndDoesNotAffectTenOrOpenLegacyOptions()
        {
            using var render = new AnchorRenderScope(VideoViewport);
            using var page = new Page(state =>
            {
                var pool = state.banners[0];
                pool.dailyFree = state.freeAvailable = true;
                pool.bookmarksPerDraw = 5;
                pool.allowsEpicBookmarks = true;
                state.freeRemaining = 2;
                state.epicBookmarks = 15;
                state.drawTotal = 32;
                state.stoneClaimed = 1;
            }, render, SummonClarityTests.Chinese());
            void Tap(string key) => page.map.Require<GameButton>(key).onClick.Invoke();
            yield return null;
            Capture(render, "DailyFree");
            Tap("single");
            Assert.That(page.map.Require<GameText>("confirmCost").text, Is.EqualTo("0"));
            Assert.That(page.map.Require<GameText>("freeLabel").text, Is.EqualTo("免费2次"));
            Tap("confirmNo");
            yield return null;
            Tap("ten");
            Assert.That(page.map.Require<GameText>("confirmCost").text, Is.EqualTo("50"));
            Tap("confirmNo");
            yield return null;
            Tap("settings");
            yield return null;
            var settings = page.map.Require<GameObject>("settingsPanel");
            Assert.That(settings.activeInHierarchy, Is.True);
            Assert.That(settings.GetComponentsInChildren<GameButton>().Count(x => x.name.StartsWith("AutoChoice")), Is.EqualTo(14));
            Capture(render, "AutoSettings");
            Tap("settingsClose");
            yield return null;
            Assert.That(page.map.Require<GameObject>("settingsPanel").activeSelf, Is.False);
            Assert.That(page.map.Require<GameButton>("epic").GetComponentInChildren<GameText>().text, Is.EqualTo("12/20"));
            Tap("epic");
            Tap("ten");
            var quote = (SummonRequest)typeof(SummonWindowBinder).GetField("quote", Private).GetValue(page.binder);
            Assert.That(quote.payment, Is.EqualTo("bookmarks"));
        }

        // 无参数，返回 IEnumerator。验证两档报价、确认页及顶栏都与实际扣款的史诗书签一致。
        [UnityTest]
        public IEnumerator CovenantEpicBookmarksUseSharedIconsAndQuote()
        {
            using var render = new AnchorRenderScope(VideoViewport);
            using var page = new Page(state =>
            {
                state.banners[0].allowsEpicBookmarks = true;
                state.banners[0].bookmarksPerDraw = 5;
                state.epicBookmarks = 60;
                state.bookmarks = 16;
                state.goldTransmitStones = 13;
                state.skystones = 9458;
                state.drawTotal = 20;
            }, render, SummonClarityTests.Chinese());
            yield return null;
            var icon = page.map.Require<Image>("epicCoin").sprite;
            Assert.That(icon.name, Is.EqualTo("ToEpic"));
            Assert.That(page.map.Require<GameText>("mysticBalance").text, Is.EqualTo("60"));
            Assert.That(page.map.Require<GameButton>("epic").GetComponentInChildren<GameText>().text, Is.EqualTo("20/20"));
            Capture(render, "CovenantEpic");
            foreach (string key in new[] { "single", "ten" })
            {
                Assert.That(page.map.Require<Image>(key + "Coin").sprite, Is.SameAs(icon));
                page.map.Require<GameButton>(key).onClick.Invoke();
                Assert.That(page.map.Require<Image>("confirmCoin").sprite, Is.SameAs(icon));
                var quote = (SummonRequest)typeof(SummonWindowBinder).GetField("quote", Private).GetValue(page.binder);
                Assert.That(quote.payment, Is.EqualTo("epic_bookmarks"));
                page.map.Require<GameButton>("confirmNo").onClick.Invoke();
                yield return null;
            }
        }

        private sealed class DelayedArt : IAssetService
        {
            public TaskCompletionSource<bool> Hold;
            public double reads;
            public async Task<T> LoadAsync<T>(string address, BindingScope scope) where T : UnityEngine.Object
            {
                if (Hold != null) await Hold.Task;
                scope.Token.ThrowIfCancellationRequested();
                var start = Time.realtimeSinceStartupAsDouble;
                try { return global::AstralOath.Editor.TestCharacterArt.Read<T>(address); }
                finally { reads += Time.realtimeSinceStartupAsDouble - start; }
            }
        }

        [UnityTest]
        public IEnumerator LeavingAPosterDefersItsUnusedCastUntilTheSwitchHasSettled()
        {
            var art = new DelayedArt();
            using var render = new AnchorRenderScope(Source);
            using var page = new Page(Offer, render, SummonClarityTests.Chinese(), art);
            var outgoing = typeof(SummonWindowBinder).GetField("featuredSkill", Private).GetValue(page.binder);
            Assert.That(outgoing, Is.Not.Null);
            art.Hold = new TaskCompletionSource<bool>();
            page.map.Require<GameButton>("covenant").onClick.Invoke();
            try
            {
                yield return new WaitForSecondsRealtime(.45f);
                Assert.That(page.map.Require<RawImage>("upPortrait").isActiveAndEnabled, Is.True);
                Assert.That(typeof(SummonSkillLoop.Player).GetField("warmup", Private).GetValue(outgoing), Is.Null,
                    "An outgoing poster should not load hundreds of MB of unused skill audio.");
            }
            finally { art.Hold.SetResult(true); }
            yield return page.WaitForBanner();
            Assert.That(page.map.Require<GameObject>("wishRoster").activeInHierarchy, Is.True);
        }

        [UnityTest]
        public IEnumerator SwitchingPoolsKeepsTheOldPortraitUntilAllNewOnesAreReady()
        {
            var art = new DelayedArt();
            using var render = new AnchorRenderScope(Source);
            using var page = new Page(Offer, render, SummonClarityTests.Chinese(), art);
            yield return null;
            var actor = page.map.Require<RawImage>("upPortrait");
            Assert.That(actor.isActiveAndEnabled && actor.texture, Is.True);
            art.Hold = new TaskCompletionSource<bool>();
            art.reads = 0d;
            page.map.Require<GameButton>("covenant").onClick.Invoke();
            yield return null;
            var start = Time.realtimeSinceStartupAsDouble;
            int collections = GC.CollectionCount(0);
            try { Assert.That(actor.isActiveAndEnabled && actor.texture, Is.True, "Blank frame before the new portraits arrive."); }
            finally { art.Hold.SetResult(true); }
            double release = Time.realtimeSinceStartupAsDouble - start;
            double previous = start, slowest = 0;
            int peakCount = -1, peakGc = -1;
            bool staged = false;
            do
            {
                yield return null;
                double now = Time.realtimeSinceStartupAsDouble;
                int ready = Enumerable.Range(0, 7).Count(i => page.Image(i).texture);
                if (slowest < now - previous)
                {
                    peakCount = ready;
                    peakGc = GC.CollectionCount(0) - collections;
                    slowest = now - previous;
                }
                previous = now;
                collections = GC.CollectionCount(0);
                if (ready > 0 && ready < 7)
                {
                    staged = true;
                    Assert.That(actor.isActiveAndEnabled && actor.texture, Is.True);
                }
            }
            while (actor.isActiveAndEnabled && previous - start < 8);
            Debug.Log($"SUMMON_SWITCH maxFrameMs={slowest * 1000:F2} wallMs={(previous - start) * 1000:F2} " +
                $"assetDbMs={art.reads * 1000:F2} releaseMs={release * 1000:F2} readyAtPeak={peakCount} peakGc={peakGc}");
            Assert.That(actor.isActiveAndEnabled, Is.False);
            for (int i = 0; i < 7; i++) Assert.That(page.Image(i).isActiveAndEnabled && page.Image(i).texture, Is.True);
            Assert.That(staged, Is.True, "Do not build seven new portrait players in one visible frame.");

            // The reverse trip must also defer decoding, including for a single
            // featured hero whose asset is available synchronously on the UI thread.
            art.Hold = null;
            start = previous = Time.realtimeSinceStartupAsDouble;
            slowest = 0;
            page.map.Require<GameButton>("iseria").onClick.Invoke();
            Assert.That(page.Image(0).isActiveAndEnabled && page.Image(0).texture, Is.True,
                "Do not synchronously parse a featured hero inside the click.");
            while (!actor.isActiveAndEnabled && previous - start < 8d)
            {
                yield return null;
                double now = Time.realtimeSinceStartupAsDouble;
                slowest = Math.Max(slowest, now - previous);
                previous = now;
            }
            Debug.Log($"SUMMON_RETURN maxFrameMs={slowest * 1000:F2} wallMs={(previous - start) * 1000:F2}");
            Assert.That(actor.isActiveAndEnabled && actor.texture, Is.True);
        }

        [UnityTest]
        public IEnumerator PosterIgnoresClicksButRateCardsStillOpenTheMatchingCatalog()
        {
            using var render = new AnchorRenderScope(Source);
            using var page = new Page(state =>
            {
                Offer(state);
                state.banners.Last().entries = new[]
                {
                    new SummonEntry { kind = "hero", templateId = "c1019", stars = 5, weight = 1, featured = true },
                    new SummonEntry { kind = "artifact", templateId = "ef302", stars = 3, weight = 1 }
                };
            }, render, SummonClarityTests.Chinese());
            string hit = null;
            page.binder.OpenInformation = (hero, id, ct) =>
            {
                hit = (hero ? "hero " : "artifact ") + id;
                return Task.CompletedTask;
            };
            void Tap(string key) => page.map.Require<GameButton>(key).onClick.Invoke();
            Tap("inspectFeatured");
            Assert.That(hit, Is.Null);
            Assert.That(page.map.Require<GameButton>("inspectFeatured").isActiveAndEnabled, Is.False);
            Tap("inspectArtifact");
            Assert.That(hit, Is.EqualTo("artifact efw01"));
            Tap("info");
            yield return null;
            Assert.That(page.map.Require<GameObject>("infoRates").activeInHierarchy, Is.True);
            Assert.That(page.map.Require<GameText>("infoHeroName").text, Is.EqualTo("萝菲"));
            Assert.That(page.map.Require<GameText>("infoArtifactName").text, Is.Not.Empty);
            Tap("infoArtifactInspect");
            Assert.That(hit, Is.EqualTo("artifact efw01"));
            Tap("infoHeroInspect");
            Assert.That(hit, Is.EqualTo("hero c1019"));
            Capture(render, "PickupRates");
            Tap("infoNotesTab");
            Assert.That(page.map.Require<GameObject>("infoNotes").activeInHierarchy, Is.True);
            Tap("infoRatesTab");
            yield return null;
            foreach (var kind in new[] { "Hero", "Artifact" })
            {
                var column = page.map.Require<RectTransform>("info" + kind + "Column");
                var button = column.GetComponentsInChildren<GameButton>().Single(b => b.enabled);
                button.onClick.Invoke();
                Assert.That(hit, Is.EqualTo(kind == "Hero" ? "hero c1019" : "artifact ef302"));
                Assert.That(page.map.Require<GameObject>("infoPanel").activeInHierarchy, Is.True);
            }
        }

        [UnityTest, Timeout(45000)]
        public IEnumerator InformationDoesNotFreezeThePlayingSkill()
        {
            int? saved = PlayerPrefs.HasKey(Preview) ? PlayerPrefs.GetInt(Preview) : (int?)null;
            PlayerPrefs.SetInt(Preview, 1);
            try
            {
                using var render = new AnchorRenderScope(Source);
                using var page = new Page(Offer, render, SummonClarityTests.Chinese());
                var output = page.map.Require<RawImage>("featuredSkillCanvas");
                double deadline = Time.realtimeSinceStartupAsDouble + 20;
                double last = Time.realtimeSinceStartupAsDouble, started = last, worst = 0, peak = 0, built = -1;
                var current = typeof(SummonWindowBinder).GetField("featuredSkill", Private);
                var stage = typeof(SummonSkillLoop.Player).GetField("battle", Private);
                var audio = typeof(SummonSkillLoop.Player).GetField("warmAudio", Private);
                int collections = GC.CollectionCount(0);
                string slowFrames = "";
                int stagingFrames = 0;
                System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(
                    typeof(global::AstralOath.Client.Bootstrap.FmodCharacterAudioService).TypeHandle);
                var bank = UnityEngine.Profiling.Recorder.Get("Astral.Audio.LoadBankMemory");
                var init = UnityEngine.Profiling.Recorder.Get("Astral.Audio.InitializeNative");
                bool recordBanks = bank.enabled, recordInit = init.enabled;
                bank.enabled = init.enabled = true;
                double peakBank = 0, peakInit = 0;
                try
                {
                    while ((!output.enabled || output.color.a < .8f) && Time.realtimeSinceStartupAsDouble < deadline)
                    {
                        yield return null;
                        var now = Time.realtimeSinceStartupAsDouble;
                        peak = Math.Max(peak, now - last);
                        if (now - started > 2.4d) worst = Math.Max(worst, now - last);
                        if (built < 0 && output.texture is RenderTexture) built = now - started;
                        var active = current.GetValue(page.binder);
                        double bankMs = bank.elapsedNanoseconds * 1e-6, initMs = init.elapsedNanoseconds * 1e-6;
                        peakBank = Math.Max(peakBank, bankMs);
                        peakInit = Math.Max(peakInit, initMs);
                        if (now - last > .025d)
                        {
                            var phase = active == null ? "open" : stage.GetValue(active) == null ? "poster"
                                : built < 0 ? "models" : output.enabled ? "visible" : "effects";
                            bool ready = active != null && (audio.GetValue(active) as Task)?.IsCompleted == true;
                            slowFrames += $" [{phase} t={now - started:F2}s {(now - last) * 1000:F1}ms gc={GC.CollectionCount(0) - collections} audio={ready} bankMs={bankMs:F2} initMs={initMs:F2}]";
                        }
                        collections = GC.CollectionCount(0);
                        if (active != null && stage.GetValue(active) != null && built < 0 && !output.enabled)
                            stagingFrames++;
                        last = now;
                    }
                }
                finally { bank.enabled = recordBanks; init.enabled = recordInit; }
                Debug.Log($"SUMMON_CAST preparedAfterMs={built * 1000:F2} maxFrameMs={peak * 1000:F2} lateMaxFrameMs={worst * 1000:F2} peakBank={peakBank:F2} peakInit={peakInit:F2}{slowFrames}");
                Assert.That(output.enabled, Is.True);
                Assert.That(stagingFrames, Is.GreaterThanOrEqualTo(2), "The poster must cover multiple stages of the offscreen warm-up.");
                Assert.That(built, Is.Positive);
                page.map.Require<GameButton>("info").onClick.Invoke();
                yield return null;
                var player = current.GetValue(page.binder);
                double Elapsed() => (double)player.GetType().GetField("elapsed", Private).GetValue(player);
                var first = Elapsed();
                Capture(render, "OverlayStart");
                yield return new WaitForSecondsRealtime(.32f);
                Capture(render, "OverlayLater");
                Assert.That(page.map.Require<GameObject>("infoPanel").activeInHierarchy, Is.True);
                Assert.That(Elapsed(), Is.GreaterThan(first + .15d));
                page.map.Require<GameButton>("infoClose").onClick.Invoke();
                yield return null;
                Assert.That(page.map.Require<GameObject>("infoPanel").activeSelf, Is.False);
                Assert.That(Elapsed(), Is.GreaterThan(first));
                page.map.Require<GameButton>("info").onClick.Invoke();
                var previewButton = page.map.Require<GameButton>("infoPreview");
                Assert.That(previewButton.gameObject.activeInHierarchy, Is.True);
                previewButton.onClick.Invoke();
                yield return null;
                Assert.That(page.map.Require<GameObject>("infoPanel").activeSelf, Is.False);
                Assert.That(Elapsed(), Is.InRange(3.2d, 4.6d));
                Assert.That(page.map.Require<GameObject>("mainPage").activeSelf, Is.True);

                // A summary replaces the whole stage. Its back action starts a fresh
                // poster, never a frozen frame from the preceding skill.
                var receipt = new SummonReceipt
                {
                    bannerId = "ravi", revision = "test", payment = "bookmarks", count = 1, cost = 5, misses = 1,
                    results = new[] { new SummonReward { position = 1, kind = "artifact", templateId = "ef302", stars = 3 } }
                };
                var play = (Task)typeof(SummonWindowBinder).GetMethod("ShowReceipt", Private)
                    .Invoke(page.binder, new object[] { receipt, page.scope.Token, false });
                page.map.Require<GameButton>("skip").onClick.Invoke();
                while (!play.IsCompleted) yield return null;
                play.GetAwaiter().GetResult();
                page.map.Require<GameButton>("resultClose").onClick.Invoke();
                Assert.That(output.enabled, Is.False);
                var art = page.map.Require<CanvasGroup>("featuredOfferLayer");
                // Canvas renders triggered synchronously while rebinding the poster
                // may already have advanced the realtime player by part of a frame.
                Assert.That(Elapsed(), Is.LessThan(0d));
                Assert.That(art.alpha, Is.EqualTo(Mathf.SmoothStep(0f, 1f, (float)(1d + Elapsed() / .36d))).Within(.002f));
                yield return new WaitForSecondsRealtime(.48f);
                Assert.That(art.alpha, Is.EqualTo(1f).Within(.01f));
            }
            finally
            {
                if (saved.HasValue) PlayerPrefs.SetInt(Preview, saved.Value);
                else PlayerPrefs.DeleteKey(Preview);
            }
        }

        [UnityTest, Timeout(45000)]
        public IEnumerator SummaryShowsUpdatedGuaranteeAndMaxStatsBesideCurrent()
        {
            using var render = new AnchorRenderScope(Source);
            var locale = SummonClarityTests.Chinese();
            using var page = new Page(Offer, render, locale);
            var ids = new[] { "c1017", "ef315", "c3062", "c3052", "ef312", "ef302", "ef302", "c3031", "ef312", "ef321" };
            var receipt = new SummonReceipt
            {
                bannerId = "ravi", revision = "test", payment = "bookmarks", count = 10, cost = 50, misses = 10,
                results = ids.Select((id, i) => new SummonReward
                    { position = i + 1, kind = id[0] == 'c' ? "hero" : "artifact", templateId = id, stars = id=="c1017"?4:3, isNew = i != 3 && i != 0 }).ToArray()
            };
            var play = (Task)typeof(SummonWindowBinder).GetMethod("ShowReceipt", Private)
                .Invoke(page.binder, new object[] { receipt, page.scope.Token, false });
            page.map.Require<GameButton>("skip").onClick.Invoke();
            while (!play.IsCompleted) yield return null;
            play.GetAwaiter().GetResult();
            yield return null;
            Capture(render, "Again");
            var first = (RectTransform)page.map.Require<RectTransform>("resultItems").GetChild(0);
            var bounds = render.Corners(first);
            var card = first.GetComponent<BindingMap>();
            var mask = card.Require<Image>("icon").GetComponentInParent<RectMask2D>();
            var bottom = first.InverseTransformPoint(mask.rectTransform.TransformPoint(mask.rectTransform.rect.min)).y;
            Assert.That(bottom + mask.padding.y - first.rect.yMin, Is.EqualTo(3f).Within(.1f),
                "Achates' portrait must stop at the coloured lower edge of the frame.");
            foreach (var element in new[] { "fire", "ice", "wind", "light", "dark" })
                Assert.That(card.Require<Image>("background_" + element).rectTransform.offsetMin.y,
                    Is.EqualTo(3f).Within(.1f), element);
            Assert.That(bounds[2].x - bounds[0].x, Is.EqualTo(Source.x * .265f).Within(5));
            var registry = new UIViewRegistry();
            registry.Register<ArtifactInformation>();
            var view = OpenDetail(registry, page);
            var catalog = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var item = catalog.Find("ef302");
            new ArtifactInformationBinder(view, item, locale, page.scope, () => { }, showMaximum: true);
            yield return new WaitForSecondsRealtime(.35f);
            Capture(render, "TwoColumns");
            Assert.That(page.map.Require<GameText>("resultGuarantee").text, Does.Contain("110").And.Contain("萝菲"));
            var map = view.Root.GetComponent<BindingMap>();
            var grade = map.Require<GameText>("grade");
            Assert.That(grade.color.b, Is.GreaterThan(grade.color.r));
            Assert.That(map.Require<GameText>("maxAttack").text, Is.EqualTo(item.template.AttackAt(30).ToString()));
            Assert.That(map.Require<GameText>("maxHealth").text, Is.EqualTo(item.template.HealthAt(30).ToString()));
            Assert.That(map.Require<GameText>("maxDescription").text, Does.Contain("20%"));
            Assert.That(map.Require<GameText>("description").text, Does.Contain("10%"));
            var a = render.Corners((RectTransform)map.Require<GameText>("name").transform.parent);
            var b = render.Corners((RectTransform)map.Require<GameText>("maxAttack").transform.parent);
            Assert.That(a[2].x, Is.LessThan(b[0].x));
            Assert.That((a[0].x + b[2].x) / 2, Is.EqualTo(Source.x * .5f).Within(3f));
        }

        // bottom 指明点下方空白或右侧空白。返回逐帧任务，用单指松手、关闭和取消验证未兑换。
        [UnityTest, Timeout(45000)]
        public IEnumerator ChoiceSkillHoldReturnsToSelection([Values(false, true)] bool bottom)
        {
            using var render = new AnchorRenderScope(bottom ? VideoViewport : Source);
            var locale = SummonClarityTests.Chinese();
            using var page = new Page(null, render, locale, choiceOnly: true);
            render.Root.AddComponent<GraphicRaycaster>();
            var events = EventSystem.current ? EventSystem.current : render.Root.AddComponent<EventSystem>();
            var registry = new UIViewRegistry();
            registry.Register<HeroInformation>();
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var bag = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var options = new ChoiceBoxOptions { kind = "hero", itemId = "rookie_hero_choice", quantity = 1,
                templateIds = new[] { "c1089", "c1017" } };
            var social = typeof(AstralOath.Client.FoundationDemo.FoundationEntry).Assembly.GetType(
                "AstralOath.Client.FoundationDemo.SocialPanel", true);
            BindingMap detail = null;
            page.binder.OpenInformation = (hero, id, token) =>
            {
                Assert.That(hero, Is.True);
                var portal = Activator.CreateInstance(social, Private, null,
                    new object[] { page.canvas.transform, 185, token }, null);
                var root = (Transform)social.GetProperty("Parent", Private).GetValue(portal);
                root.GetComponent<Canvas>().worldCamera = render.Camera;
                Func<BindingScope, Task> open = async scope =>
                {
                    var create = social.GetMethod("CreateViewAsync", Private).MakeGenericMethod(typeof(HeroInformation));
                    var view = await (Task<HeroInformation>)create.Invoke(portal, new object[] { registry, new SummonClarityTests.Assets(), scope });
                    detail = view.Root.GetComponent<BindingMap>();
                    new HeroInformationBinder(view, art.heroes.Single(row => row.id == id),
                        global::AstralOath.Editor.TestCharacterArt.Open(scope), locale, scope,
                        () => social.GetMethod("Close", Private).Invoke(portal, null), instanceStars: 5);
                };
                return (Task)social.GetMethod("OpenAsync", Private).Invoke(portal, new object[] { open });
            };
            bool sent = false;
            var selection = page.binder.OpenChoiceAsync(page.scope, options, Array.Empty<string>(),
                bag.GetComponent<BindingMap>().Require<GameObject>("transferPrompt"), (_, _) =>
                {
                    sent = true;
                    return Task.FromResult<ChoiceBoxReceipt>(null);
                });
            yield return new WaitForSecondsRealtime(.45f);
            if (selection.IsFaulted) selection.GetAwaiter().GetResult();
            var stage = page.view.Root.transform.Find("ChoiceBox/Selection");
            Assert.That(stage, Is.Not.Null);
            string suffix = bottom ? "Bottom" : "Side";
            Capture(render, "Choice" + suffix);
            var inspect = stage.Find("Skill0").GetComponentInChildren<BindingMap>().Require<GameButton>("button");
            var start = Down(Center(inspect.transform), inspect);
            yield return new WaitForSecondsRealtime(.38f);
            var choiceTip = stage.parent.Find(NodeLabel.Path("Battle Inspection"));
            Assert.That(choiceTip && choiceTip.gameObject.activeInHierarchy, Is.True, "选人页长按应直接显示技能说明");
            Capture(render, "ChoiceHold" + suffix);
            Up(start);
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(choiceTip.gameObject.activeInHierarchy, Is.False);
            Assert.That(detail, Is.Null, "长按松手不能再触发常驻的英雄详情");
            Assert.That(selection.IsCompleted, Is.False);
            Up(Down(Center(inspect.transform), inspect));
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(detail && detail.gameObject.activeInHierarchy, Is.True);
            var info = detail.transform.Find(NodeLabel.Path("Battle Inspection"));
            var skill = detail.Require<GameButton>("skill2");
            var hold = Down(Center(skill.transform), skill);
            yield return new WaitForSecondsRealtime(.38f);
            Assert.That(info.gameObject.activeInHierarchy, Is.True);
            Capture(render, "Hold" + suffix);
            Up(hold);
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(info.gameObject.activeInHierarchy, Is.False);
            Assert.That(detail.gameObject.activeInHierarchy, Is.True);
            Capture(render, "Released" + suffix);
            // 仍要拦住正文里的点按，避免误关或操作到下方的领取按钮。
            var inside = new PointerEventData(events) { position = Vector2.Scale(new Vector2(.6f, .15f), render.Resolution) };
            var bodyHits = new System.Collections.Generic.List<RaycastResult>();
            events.RaycastAll(inside, bodyHits);
            var face = bodyHits.First(hit => hit.gameObject.transform.IsChildOf(page.canvas.transform)).gameObject;
            Assert.That(face.transform.IsChildOf(detail.transform.Find("Information")), Is.True);
            Vector2 outside = bottom ? new Vector2(.5f, .05f) : new Vector2(.95f, .5f);
            Up(Down(Vector2.Scale(outside, render.Resolution), detail.Require<GameButton>("close")));
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(detail && detail.gameObject.activeInHierarchy, Is.False);
            Assert.That(stage.gameObject.activeInHierarchy && !selection.IsCompleted, Is.True);
            Capture(render, "Return" + suffix);
            var cancel = stage.Find("Cancel").GetComponent<GameButton>();
            Up(Down(Center(cancel.transform), cancel));
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(selection.IsCompleted, Is.True);
            selection.GetAwaiter().GetResult();
            Assert.That(sent, Is.False);

            // 取实际按钮中心在测试相机内的屏幕坐标。
            Vector2 Center(Transform node) => RectTransformUtility.WorldToScreenPoint(render.Camera,
                node.TransformPoint(((RectTransform)node).rect.center));

            // 对位置做真实射线检测，验证命中的按钮并模拟同一手指按下。
            PointerEventData Down(Vector2 point, GameButton expected)
            {
                render.Layer();
                Canvas.ForceUpdateCanvases();
                var pointer = new PointerEventData(events) { pointerId = 0, position = point, eligibleForClick = true };
                var hits = new System.Collections.Generic.List<RaycastResult>();
                events.RaycastAll(pointer, hits);
                var hit = hits.First(result => result.gameObject.transform.IsChildOf(page.canvas.transform));
                pointer.pointerCurrentRaycast = pointer.pointerPressRaycast = hit;
                pointer.pointerPress = ExecuteEvents.ExecuteHierarchy(hit.gameObject, pointer, ExecuteEvents.pointerDownHandler);
                Assert.That(pointer.pointerPress, Is.SameAs(expected.gameObject), $"point={point}, hit={hit.gameObject.name}");
                return pointer;
            }

            // 按原指针释放，仅为未被长按消费的手势派发点击。
            void Up(PointerEventData pointer)
            {
                ExecuteEvents.Execute(pointer.pointerPress, pointer, ExecuteEvents.pointerUpHandler);
                if (pointer.eligibleForClick) ExecuteEvents.Execute(pointer.pointerPress, pointer, ExecuteEvents.pointerClickHandler);
            }
        }

        private static ArtifactInformation OpenDetail(UIViewRegistry registry, Page page) =>
            registry.CreateAsync<ArtifactInformation>(new SummonClarityTests.Assets(), page.canvas.transform, page.scope)
                .GetAwaiter().GetResult();
    }
}
#endif
