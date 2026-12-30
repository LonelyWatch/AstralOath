#if UNITY_EDITOR
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.TestTools;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class HeroActionUiTests
    {
        const string HeroPage = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";

        [Test]
        public void TransferStartsClosedAndProvidesTwelveSlotsAndExplicitConfirmation()
        {
            var page=AssetDatabase.LoadAssetAtPath<GameObject>(HeroPage).GetComponent<BindingMap>();
            var transfer=page.Require<BindingMap>("transfer");
            Assert.That(transfer.gameObject.activeSelf,Is.False);
            Assert.That(page.Require<GameObject>("transferPrompt").activeSelf,Is.False);
            var prompt=page.Require<BindingMap>("transferQuestion");
            Assert.That(prompt.Require<GameButton>("confirm"),Is.Not.SameAs(prompt.Require<GameButton>("cancel")));
            for(int i=0;i<12;i++)
            {
                var slot=transfer.Require<RectTransform>("slot"+i);
                Assert.That(slot.GetComponentInChildren<Image>(true).sprite,Is.Not.Null);
                if(i==0) continue;
                var previous=transfer.Require<RectTransform>("slot"+(i%3==0?i-3:i-1));
                if(i%3==0) Assert.That(slot.anchorMax.y,Is.LessThan(previous.anchorMin.y));
                else Assert.That(slot.anchorMin.x,Is.GreaterThan(previous.anchorMax.x));
            }
            var art=page.Require<BindingMap>("bagGrowth").Require<RectTransform>("icons");
            Assert.That(art.Find(NodeLabel.Path("token_hero1")).GetComponent<Image>().sprite,Is.Not.Null);
        }

        // 无参数，返回 IEnumerator。等待英雄页布局及立绘切换完成，检查收起列表时底部入口、切换方向和纹理回收。
        [UnityTest,Timeout(30000)]
        public IEnumerator RosterPortraitSlidesByVisibleOrderAndReleasesThePreviousFrame()
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            using var render=new AnchorRenderScope(new Vector2Int(2348,1320));
            using var scope=new BindingScope(default);
            var instance=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HeroPage),render.Root.transform,false);
            var page=instance.GetComponent<BindingMap>();
            var view=new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach",flags).Invoke(view,new object[]{instance});
            var art=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var heroes=new[]{
                new HeroInventoryItem{instanceId="SwapC",templateId="c1027",level=1,stars=5},
                new HeroInventoryItem{instanceId="SwapA",templateId="c2007",level=27,stars=5},
                new HeroInventoryItem{instanceId="SwapB",templateId="c3052",level=5,stars=3}
            };
            var roster=new HeroInventorySnapshot{capacity=100,used=heroes.Length,heroes=heroes};
            var binder=new HeroInventoryBinder(view,art,global::AstralOath.Editor.TestCharacterArt.Open(scope),
                SummonClarityTests.Chinese(),_=>Task.FromResult(roster),()=>Task.CompletedTask);
            var open=binder.OpenAsync(true,scope,roster,null);
            while(!open.IsCompleted)yield return null;
            open.GetAwaiter().GetResult();
            var rows=(HeroInventoryItem[])typeof(HeroInventoryBinder).GetField("visible",flags).GetValue(binder);
            var scroll=page.Require<ScrollRect>("rosterScroll");
            var portrait=page.Require<RawImage>("detailPortrait");
            while(!portrait.texture)yield return null;
            var origin=portrait.rectTransform.anchoredPosition;
            void Click(int i)=>scroll.content.GetComponentsInChildren<GameButton>()
                .Single(b=>b.transform.parent==scroll.content&&b.name==NodeLabel.Format(rows[i].instanceId)).onClick.Invoke();
            Click(0);
            Assert.That(portrait.rectTransform.anchoredPosition,Is.EqualTo(origin));
            var capture=System.Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
            void Record(string label)
            {
                if(string.IsNullOrEmpty(capture))return;
                render.Layer();
                render.Capture(new AnchorRenderScope.Frame{state=label,crop=new Rect(0,0,2348,1320)},capture,null);
            }
            yield return new WaitForSecondsRealtime(.4f);
            Record("RosterStart");
            var footer=page.Require<RectTransform>("rosterCollapsedFooter");
            // path（string）是相对页脚的节点路径。返回 Rect，表示扣除原图透明边后在录屏左上角坐标系中的可见边界。
            Rect FooterBounds(string path)
            {
                var part=(RectTransform)footer.Find(NodeLabel.Path(path));
                var corners=render.Corners(part);
                var bounds=Rect.MinMaxRect(corners[0].x,1320f-corners[2].y,corners[2].x,1320f-corners[0].y);
                if(path=="Reset equipment"||path=="Transfer hero")
                {
                    float pixel=render.Canvas.scaleFactor/part.GetComponent<Image>().pixelsPerUnitMultiplier;
                    // BtnSmallBlack 的 36×34 源图中可见范围为 x=2..31、y=1..28。
                    bounds.xMin+=2f*pixel;
                    bounds.xMax-=4f*pixel;
                    bounds.yMin+=pixel;
                    bounds.yMax-=5f*pixel;
                }
                return bounds;
            }
            var reset=FooterBounds("Reset equipment");
            var send=FooterBounds("Transfer hero");
            Assert.That(reset.x,Is.EqualTo(1824f).Within(3f),"01:33 的装备回退按钮应与英雄列表分隔线左端对齐。");
            Assert.That(reset.width,Is.EqualTo(104f).Within(3f));
            Assert.That(send.x,Is.EqualTo(1945f).Within(3f));
            Assert.That(send.width,Is.EqualTo(364f).Within(3f));
            foreach(var rect in new[]{reset,send})
            {
                Assert.That(rect.y,Is.EqualTo(1177f).Within(3f));
                Assert.That(rect.height,Is.EqualTo(97f).Within(3f));
            }
            Assert.That(FooterBounds("Footer divider").center.y,Is.EqualTo(1148f).Within(3f));
            // 还原图标在完整纹理中的位置，避免仅放大矩形，箭头本身仍然偏小或偏高。
            var undo=FooterBounds("Reset equipment/Reset icon");
            var arrows=FooterBounds("Transfer hero/Transfer icon");
            Assert.That(undo.x+undo.width*.46f,Is.EqualTo(1876f).Within(3f));
            Assert.That(undo.width*.72f,Is.EqualTo(65f).Within(3f));
            Assert.That(arrows.x+arrows.width*59f/120f,Is.EqualTo(1991f).Within(3f));
            Assert.That(arrows.y+arrows.height*42f/114f,Is.EqualTo(1227f).Within(3f));
            Assert.That(arrows.width*56f/120f,Is.EqualTo(52f).Within(3f));
            Assert.That(FooterBounds("Transfer hero/Transfer caption").center.x,Is.EqualTo(2165f).Within(3f));
            foreach(var step in new[]{(index:1,sign:-1),(index:2,sign:-1),(index:0,sign:1)})
            {
                var previous=portrait.texture;
                Click(step.index);
                while(!portrait.texture)yield return null;
                var offset=portrait.rectTransform.anchoredPosition-origin;
                Assert.That(offset.x*step.sign,Is.GreaterThan(0),"The incoming portrait must enter from the selected side.");
                Assert.That(offset.y,Is.LessThan(0));
                var retained=portrait.transform.parent.GetComponentsInChildren<RawImage>().Single(i=>i!=portrait&&i.enabled);
                Assert.That(retained.texture,Is.SameAs(previous),"Keep the existing pixels until the new actor takes over.");
                Assert.That(portrait.canvasRenderer.GetAlpha(),Is.LessThan(1));
                while(portrait.canvasRenderer.GetAlpha()<.25f)yield return null;
                Assert.That(portrait.canvasRenderer.GetAlpha(),Is.LessThan(.65f));
                Assert.That(retained.canvasRenderer.GetAlpha(),Is.GreaterThan(.35f));
                Record("RosterIn"+step.index);
                while(retained&&retained.enabled)yield return null;
                Record("RosterEnd"+step.index);
                Assert.That(portrait.rectTransform.anchoredPosition,Is.EqualTo(origin));
                Assert.That(portrait.canvasRenderer.GetAlpha(),Is.EqualTo(1f));
                Assert.False(retained&&retained.enabled);
                Assert.False(previous&&((RenderTexture)previous).IsCreated());
            }
            var initialFrame=portrait.texture;
            Click(2);Click(0);
            Assert.That(portrait.transform.parent.GetComponentsInChildren<RawImage>()
                .Single(i=>i!=portrait&&i.enabled).texture,Is.SameAs(initialFrame));
            scope.Dispose();
            yield return null;
            Assert.False(portrait.transform.parent.GetComponentsInChildren<RawImage>(true).Any(i=>i.texture));
        }

        sealed class TransferPreviewWire : HttpMessageHandler
        {
            public int Posts;
            public string Heroes;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if(request.Method==HttpMethod.Post)Posts++;
                Assert.That(request.Method,Is.EqualTo(HttpMethod.Get),"Preview and cancellation cannot commit a transfer.");
                Assert.That(request.RequestUri.AbsolutePath,Is.EqualTo("/api/inventory/heroes"));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(Heroes)});
            }
        }

        // 无参数，返回 IEnumerator。等待传送页和确认框完成切换，验证选取与撤销保留滚动位置、受保护英雄和取消时不提交。
        [UnityTest,Timeout(30000)]
        public IEnumerator TransferPreviewProtectsMarkedHeroesAndCancelsWithoutPosting()
        {
            const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
            var size=new Vector2Int(2348,1320);
            using var render = new AnchorRenderScope(size);
            using var scope = new BindingScope(default);
            var instance=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HeroPage),render.Root.transform,false);
            var page=instance.GetComponent<BindingMap>();
            var view=new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach",flags).Invoke(view,new object[]{instance});
            var art=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            // Five-star heroes remain manually eligible, outside the 2-4 star auto-selection.
            var heroes=Enumerable.Range(0,9).Select(i=>new HeroInventoryItem {
                instanceId="Transfer"+i,templateId=art.heroes[i].id,stars=i==8?4:i>=4?5:3,level=5,
                canTransfer=i==0||i>=4,locked=i==1,favorite=i==2,representative=i==3,
                transferGold=800,transferStones=1,transferFlower="ma_elemental_1",transferFlowers=4
            }).ToArray();
            var roster=new HeroInventorySnapshot{capacity=1000,used=heroes.Length,heroes=heroes};
            var binder=new HeroInventoryBinder(view,art,global::AstralOath.Editor.TestCharacterArt.Open(scope),
                SummonClarityTests.Chinese(),_=>Task.FromResult(roster),()=>Task.CompletedTask);
            var open=binder.OpenAsync(true,scope,roster,null);
            while (!open.IsCompleted)yield return null;
            open.GetAwaiter().GetResult();
            var wire=new TransferPreviewWire{Heroes=JsonUtility.ToJson(roster)};
            using var api=new HeroInventoryApi(new System.Uri("http://127.0.0.1:1"),_=>Task.FromResult("test"),default);
            var field=typeof(HeroInventoryApi).GetField("http",flags);
            ((HttpClient)field.GetValue(api)).Dispose();
            field.SetValue(api,new HttpClient(wire));
            var network=typeof(HeroInventoryBinder).GetField("growthApi",flags);
            network.SetValue(binder,api);
            var entry=page.Require<GameButton>("openTransfer");
            var transfer=page.Require<BindingMap>("transfer");
            var selected=(List<string>)typeof(HeroInventoryBinder).GetField("transferSelection",flags).GetValue(binder);
            var scroll=page.Require<ScrollRect>("rosterScroll");
            void Click(int i) => scroll.content.GetComponentsInChildren<GameButton>()
                .Single(b=>b.transform.parent==scroll.content && b.gameObject.name==NodeLabel.Format(heroes[i].instanceId))
                .onClick.Invoke();
            void Record(string label)
            {
                var path=System.Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
                if(string.IsNullOrEmpty(path))return;
                render.Layer();
                render.Capture(new AnchorRenderScope.Frame {state=label,crop=new Rect(0,0,size.x,size.y)},path,null);
            }
            yield return new WaitForSecondsRealtime(.4f);
            Assert.That(entry.isActiveAndEnabled,Is.True);
            float ViewportBottom()=>render.Camera.WorldToScreenPoint(scroll.viewport.TransformPoint(scroll.viewport.rect.min)).y;
            float rosterInset=ViewportBottom();
            Assert.That(rosterInset,Is.GreaterThan(150f),"The normal hero list keeps its footer.");
            entry.onClick.Invoke();
            float deadline=Time.realtimeSinceStartup+6;
            while (!transfer.gameObject.activeSelf || !entry.interactable)
            {
                Assert.That(Time.realtimeSinceStartup,Is.LessThan(deadline),"Transfer page was not opened.");
                yield return null;
            }
            yield return null;
            // 传送资格优先，同等级按名称。固定像素样本按获得顺序还原录像中的原阵容。
            var initialRows=(HeroInventoryItem[])typeof(HeroInventoryBinder).GetField("visible",flags).GetValue(binder);
            var expected=heroes.OrderByDescending(h=>h.canTransfer).ThenByDescending(h=>h.level)
                .ThenBy(h=>art.heroes.Single(a=>a.id==h.templateId).name, RosterFilterControls.HeroNameComparer);
            CollectionAssert.AreEqual(expected.Select(h=>h.instanceId),initialRows.Select(h=>h.instanceId));
            Record("TransferNameOrder");
            page.Require<GameButton>("rosterFilterButton").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            var filter=page.Require<BindingMap>("rosterTools").Require<GameObject>("filters").GetComponent<BindingMap>();
            filter.Require<GameButton>("sort_acquired").onClick.Invoke();
            filter.Require<GameButton>("sort_acquired").onClick.Invoke();
            filter.Require<GameButton>("close").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.35f);
            var focus=scroll.GetComponent<FocusedRosterScroll>();
            focus.Focus(0);
            yield return null;
            var sampleRows=(HeroInventoryItem[])typeof(HeroInventoryBinder).GetField("visible",flags).GetValue(binder);
            Assert.That(sampleRows.First(h=>!h.canTransfer).instanceId,Is.EqualTo(heroes[1].instanceId));
            Record("TransferEmpty");
            focus.Focus(3);
            yield return null;
            var candidates=(HeroInventoryItem[])typeof(HeroInventoryBinder).GetField("visible",flags).GetValue(binder);
            int choice=System.Array.FindIndex(heroes,h=>h.instanceId==candidates[3].instanceId);
            float offset=scroll.content.anchoredPosition.y;
            Assert.That(offset,Is.GreaterThan(0f));
            Record("TransferScrolled");
            var lockedRow=scroll.content.Find(NodeLabel.Format(heroes[1].instanceId));
            var padlock=lockedRow?.Find("RosterLock")?.GetComponent<Image>();
            Assert.That(padlock && padlock.isActiveAndEnabled && padlock.sprite==art.rosterLock,Is.True);
            Click(choice);
            yield return null;
            CollectionAssert.AreEqual(new[]{heroes[choice].instanceId},selected);
            float afterPick=scroll.content.anchoredPosition.y;
            Record("TransferPicked");
            // 独立复现取消路径，让选取失败时也能检查取消是否回到首行。
            focus.Focus(3);
            yield return null;
            transfer.Require<RectTransform>("slot0").GetComponentInChildren<GameButton>().onClick.Invoke();
            yield return null;
            Assert.That(selected,Is.Empty);
            float afterCancel=scroll.content.anchoredPosition.y;
            Record("TransferRemoved");
            Assert.That(new[]{afterPick,afterCancel},Is.EqualTo(new[]{offset,offset}).Within(.5f),
                "选入和移出传送槽都应保留当前滚动位置。");
            focus.Focus(0);
            yield return null;
            Click(0);
            CollectionAssert.AreEqual(new[]{heroes[0].instanceId},selected);
            Assert.That(transfer.Require<GameText>("count0").text,Is.EqualTo("800"));
            yield return null;
            Record("TransferOne");
            var eligible=scroll.content.GetComponentsInChildren<GameButton>()
                .First(b=>b.transform.parent==scroll.content && heroes.Skip(4).Any(h=>b.name==NodeLabel.Format(h.instanceId)));
            var activeShade=eligible.GetComponent<BindingMap>().Require<Image>("focusShade");
            Assert.That(activeShade.enabled&&activeShade.color.a>.5f,Is.False,"Eligible heroes must not use the protected mask.");
            var sort=page.Require<GameButton>("rosterFilterButton");
            var options=transfer.Require<GameButton>("options");
            var gear=options.GetComponentsInChildren<Image>().Single(x=>x.transform.parent==options.transform);
            var caption=page.Require<GameText>("rosterSortCaption");
            float X(RectTransform rect)=>render.Camera.WorldToScreenPoint(rect.TransformPoint(rect.rect.center)).x;
            float ratio=gear.rectTransform.rect.width/((RectTransform)options.transform).rect.width;
            Debug.Log($"Transfer toolbar gear={ratio} sortAlpha={sort.image.color.a} captionX={X(caption.rectTransform)}");
            Assert.That(ratio,Is.InRange(.92f,1.01f),"The gear texture contains its own margins.");
            Assert.That(sort.image.color.a,Is.LessThan(.01f),"01:41 shows an unboxed sort control.");
            Assert.That(X(caption.rectTransform),Is.EqualTo(1950f).Within(12f));
            Debug.Log($"Transfer viewport bottom={ViewportBottom()} roster inset={rosterInset}");
            Assert.That(ViewportBottom(),Is.EqualTo(0f).Within(2f),"The hidden roster footer must not clip the transfer list.");
            // 01:41, the clear section below the search bar. The missing
            // roster vignette read blue 98. A full black duplicate read 23.
            render.Layer();
            render.Camera.Render();
            var prior=RenderTexture.active;
            var sky=new Texture2D(95,57,TextureFormat.RGB24,false);
            var rewards=new Texture2D(384,1,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active=render.Target;
                // 01:41 at 2348 x 1320. Measure the lit plates, excluding the sprite shadows.
                rewards.ReadPixels(new Rect(128,size.y-1204,384,1),0,0);
                rewards.Apply();
                var pixels=rewards.GetPixels32();
                for(int i=0;i<3;i++)
                {
                    int center=64+Mathf.RoundToInt(126.5f*i);
                    int left=center-62,right=center+62;
                    while(left<right && pixels[left].r<28)left++;
                    while(right>left && pixels[right].r<28)right--;
                    Assert.That(right-left+1,Is.InRange(114,117),"Transfer resource plate "+i);
                    Assert.That((left+right)*.5f,Is.EqualTo(center).Within(1.5f));
                    var icon=transfer.Require<Image>("icon"+i).rectTransform;
                    var corners=new Vector3[4];
                    icon.GetWorldCorners(corners);
                    float width=render.Camera.WorldToScreenPoint(corners[2]).x-render.Camera.WorldToScreenPoint(corners[0]).x;
                    Assert.That(width,Is.EqualTo(115.5f).Within(1.5f),"Do not enlarge the item with the frame.");
                }
                sky.ReadPixels(new Rect(2065,size.y-214,95,57),0,0);
                sky.Apply();
                var blue=sky.GetPixels32().Select(c=>(int)c.b).OrderBy(c=>c).ToArray();
                Assert.That(blue[blue.Length/2],Is.InRange(43,59),"Transfer candidate sky at 01:41");
                sky.ReadPixels(new Rect(1834,size.y-193,95,57),0,0);
                sky.Apply();
                var ink=sky.GetPixels32().Select(c=>(int)c.g).OrderBy(c=>c).ToArray();
                Assert.That(ink[ink.Length*98/100],Is.InRange(118,154),"Subdued sort ink at 01:41");
                // First protected row at 01:41. Its class icon and name are around
                // 79/255, even in Linear projects, while eligible heroes stay bright.
                sky.ReadPixels(new Rect(1910,size.y-1077,95,57),0,0);
                sky.Apply();
                var protectedInk=sky.GetPixels32().Select(c=>(int)c.g).OrderBy(c=>c).ToArray();
                Assert.That(protectedInk[protectedInk.Length*98/100],Is.InRange(66,91),"Protected hero ink at 01:41");
            }
            finally
            {
                RenderTexture.active=prior;
                Object.DestroyImmediate(rewards);
                Object.DestroyImmediate(sky);
            }
            transfer.Require<GameButton>("options").onClick.Invoke();
            yield return null;
            Record("TransferFilterDefault");
            var fourStars=transfer.Require<GameButton>("stars0");
            Assert.That(fourStars.image.sprite,Is.EqualTo(transfer.Require<Image>("optionOff").sprite));
            fourStars.onClick.Invoke();
            yield return null;
            Assert.That(fourStars.image.sprite,Is.EqualTo(transfer.Require<Image>("optionOn").sprite));
            Record("TransferFilter");
            var autoPanel=transfer.Require<GameObject>("filter");
            Assert.That(autoPanel.GetComponentsInChildren<Image>().Any(sprite=>sprite.sprite &&
                SourceAssetKey.Of(sprite.sprite)==SourceAssetKey.Resolve("filter_main_bg") && sprite.type==Image.Type.Sliced),
                Is.True,"Auto-selection retains the common framed gradient from 01:46");
            transfer.Require<GameButton>("options").onClick.Invoke();
            var protectedRow=scroll.content.GetComponentsInChildren<GameButton>()
                .Single(b=>b.transform.parent==scroll.content && b.gameObject.name==NodeLabel.Format(heroes[1].instanceId));
            var mask=protectedRow.GetComponent<BindingMap>().Require<Image>("focusShade");
            Assert.That(mask.enabled && mask.color.a>.5f,Is.True,"Protected heroes stay shaded after layout.");
            var slot=transfer.Require<RectTransform>("slot0");
            var occupied=slot.GetComponentInChildren<GameButton>();
            var card=(RectTransform)occupied.transform;
            // The 361x112 sprite includes a transparent gutter. Only the 334x97 visible
            // plate fills the slot and receives clicks. Adjacent cells cannot overlap.
            Assert.That(card.localScale.x*334,Is.EqualTo(slot.rect.width).Within(1));
            Assert.That(card.localScale.y*97,Is.EqualTo(slot.rect.height).Within(1));
            Assert.That(occupied.GetComponent<Image>().raycastPadding,Is.EqualTo(new Vector4(18,9,9,6)));
            occupied.onClick.Invoke();
            Assert.That(selected,Is.Empty);
            Click(1);
            Assert.That(selected,Is.Empty,"Manually selecting a locked hero must be ignored.");
            Click(4);
            CollectionAssert.AreEqual(new[]{heroes[4].instanceId},selected,"A normal five-star hero remains manually selectable.");
            transfer.Require<GameButton>("auto").onClick.Invoke();
            CollectionAssert.AreEquivalent(new[]{heroes[0].instanceId,heroes[8].instanceId},selected);
            transfer.Require<GameButton>("options").onClick.Invoke();
            fourStars.onClick.Invoke();
            transfer.Require<GameButton>("auto").onClick.Invoke();
            CollectionAssert.AreEqual(new[]{heroes[0].instanceId},selected);
            yield return new WaitForSecondsRealtime(1.9f);
            transfer.Require<GameButton>("submit").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.45f);
            var dialog=page.Require<GameObject>("transferPrompt");
            Assert.That(dialog.activeInHierarchy,Is.True);
            Assert.That(dialog.GetComponent<Image>().material.shader.name,Is.EqualTo("AstralOath/UI/SourceOverlay"));
            Record("TransferConfirm");
            // At 01:45 the warning is 68 px above centre, leaving a clear gap
            // above the buttons. Test final text positions after layout and fade.
            var question=page.Require<BindingMap>("transferQuestion");
            float GlyphCentre(string key)
            {
                var frame=new AnchorRenderScope.Frame();
                render.Glyphs(frame,key,question.Require<GameText>(key));
                var rows=frame.quads.SelectMany(q=>q.corners).Select(p=>size.y-p.y).ToArray();
                Assert.That(rows,Is.Not.Empty,key);
                return (rows.Min()+rows.Max())*.5f;
            }
            Assert.That(GlyphCentre("body"),Is.EqualTo(592f).Within(6));
            Assert.That(GlyphCentre("confirmLabel"),Is.EqualTo(843f).Within(5));
            Assert.That(GlyphCentre("cancelLabel"),Is.EqualTo(843f).Within(5));
            // The recording at 105s retains 36/255 of the white back arrow. Check the
            // rendered pixel, including the actual material, stacked fades and color space.
            render.Layer();
            render.Camera.Render();
            var previous=RenderTexture.active;
            var arrow=new Texture2D(52,78,TextureFormat.RGB24,false);
            try
            {
                RenderTexture.active=render.Target;
                arrow.ReadPixels(new Rect(34,1222,52,78),0,0);
                arrow.Apply();
                var levels=arrow.GetPixels32().Select(c=>(int)c.g).OrderBy(x=>x).ToArray();
                Assert.That(levels[levels.Length*95/100],Is.InRange(33,39),
                    "The transfer confirmation should leave the header barely visible.");
            }
            finally
            {
                RenderTexture.active=previous;
                Object.DestroyImmediate(arrow);
            }
            page.Require<BindingMap>("transferQuestion").Require<GameButton>("cancel").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(dialog.activeSelf,Is.False);
            CollectionAssert.AreEqual(new[]{heroes[0].instanceId},selected);
            Assert.That(wire.Posts,Is.Zero);
            network.SetValue(binder,null);
            var back=(Task)typeof(HeroInventoryBinder).GetMethod("NavigateBack",flags).Invoke(binder,null);
            while(!back.IsCompleted)yield return null;
            back.GetAwaiter().GetResult();
            Assert.That(transfer.gameObject.activeSelf,Is.False);
            Assert.That(sort.image.color.a,Is.EqualTo(1f),"The normal roster keeps its sort button border.");
            Assert.That(ViewportBottom(),Is.EqualTo(rosterInset).Within(2f),"Restore the footer when leaving transfer.");
        }

        [UnityTest,Timeout(30000)]
        public IEnumerator AwakeningSkyContinuesBehindTheHeroHeader()
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            using var render=new AnchorRenderScope(new Vector2Int(2348,1320));
            using var scope=new BindingScope(default);
            var instance=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HeroPage),render.Root.transform,false);
            var page=instance.GetComponent<BindingMap>();
            var view=new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach",flags).Invoke(view,new object[]{instance});
            var art=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var hero=new HeroInventoryItem{instanceId="Sky",templateId="c1001",level=1,stars=3,locked=true};
            var roster=new HeroInventorySnapshot{capacity=100,used=1,heroes=new[]{hero}};
            var binder=new HeroInventoryBinder(view,art,global::AstralOath.Editor.TestCharacterArt.Open(scope),
                SummonClarityTests.Chinese(),_=>Task.FromResult(roster),()=>Task.CompletedTask);
            var open=binder.OpenAsync(true,scope,roster,null);
            while(!open.IsCompleted)yield return null;
            open.GetAwaiter().GetResult();
            void Set(string name,object value)=>typeof(HeroInventoryBinder).GetField(name,flags).SetValue(binder,value);
            void Record(string name)
            {
                var capture=System.Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
                if(string.IsNullOrEmpty(capture))return;
                render.Layer();
                render.Capture(new AnchorRenderScope.Frame{state=name,crop=new Rect(0,0,2348,1320)},capture,null);
            }
            page.Require<GameButton>("growthHeroTab").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.4f);
            var lockedIcon=page.Require<Image>("heroOn2");
            Assert.That(lockedIcon.isActiveAndEnabled,Is.True);
            Record("LockedHero");
            Assert.That(page.Require<GameButton>("heroMark2").KeepBrightnessWhenDisabled,Is.True);
            var growth=page.Require<BindingMap>("growth");
            var root=(RectTransform)growth.Require<GameObject>("page").transform;
            root.gameObject.SetActive(true);
            growth.Require<GameText>("title").text="拉斯";
            Set("section","awakening");
            Set("selected",hero);
            Set("growthState",new HeroGrowthState{stars=3,items=System.Array.Empty<HeroGrowthItem>(),
                skills=System.Array.Empty<HeroGrowthSkill>(),awakeningSteps=Enumerable.Range(1,6)
                    .Select(n=>new HeroGrowthAwakening{rank=n,attackFlat=20,healthFlat=60}).ToArray()});
            typeof(HeroInventoryBinder).GetMethod("PaintGrowth",flags).Invoke(binder,null);
            yield return new WaitForSecondsRealtime(.45f);
            Record("AwakeSky");
            var sky=growth.Require<RawImage>("zodiacSky");
            Assert.That(sky.texture,Is.Not.Null);
            var frame=root.InverseTransformPoint(sky.rectTransform.TransformPoint(sky.rectTransform.rect.max));
            Assert.That(frame.y,Is.EqualTo(root.rect.yMax).Within(1),"The live starfield must extend under the account bar.");
            Assert.That(root.InverseTransformPoint(sky.rectTransform.TransformPoint(sky.rectTransform.rect.min)).y,
                Is.EqualTo(root.rect.yMin).Within(1));
            Assert.That(sky.raycastTarget,Is.False);
        }

        // 无参数。返回 void，验证切换实例时三种英雄标记的白底黑图同步切换，关闭后筛选事件解绑。
        [Test]
        public void HeroPreferencesFollowTheSelectedInstanceAndFilterCheckboxIsScoped()
        {
            using var render = new AnchorRenderScope(new Vector2Int(1920,1080));
            var instance=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HeroPage),render.Root.transform,false);
            var page=instance.GetComponent<BindingMap>();
            var view=new HeroInventory();
            const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Public;
            typeof(UIBaseView).GetMethod("Attach",flags).Invoke(view,new object[]{instance});
            var art=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var scope=global::AstralOath.Editor.TestCharacterArt.Scope(instance);
            var images=global::AstralOath.Editor.TestCharacterArt.Open(scope);
            var locale=new LocaleService(new System.Collections.Generic.Dictionary<string,System.Collections.Generic.IReadOnlyDictionary<string,string>>
                {{"zh-Hans",new System.Collections.Generic.Dictionary<string,string>{{"home.heroAction.rarity","{0}★"}}}},"zh-Hans","ja","ja");
            var binder=new HeroInventoryBinder(view,art,images,locale,null,null);
            void Set(string name,object value)=>typeof(HeroInventoryBinder).GetField(name,flags).SetValue(binder,value);
            void Run(string name,params object[] args)=>typeof(HeroInventoryBinder).GetMethod(name,flags).Invoke(binder,args);
            Set("inventoryMap",page);
            Run("BindHeroActions",scope);
            for(int i=0;i<4;i++)
            {
                Set("selected",new HeroInventoryItem { representative=i==0,favorite=i==1,locked=i==2 });
                Run("PaintHeroActions");
                for(int j=0;j<3;j++)
                {
                    Assert.That(page.Require<Image>("heroPlate"+j).enabled,Is.EqualTo(i==j),"标记底板 "+j);
                    Assert.That(page.Require<Image>("heroOn"+j).enabled,Is.EqualTo(i==j));
                    var icon=page.Require<Image>("heroIcon"+j);
                    Assert.That(icon.enabled,Is.EqualTo(i!=j));
                    // 未选中时显示半亮图标，已选中时使用预制中的黑色图标。
                    var brightness=QualitySettings.activeColorSpace==ColorSpace.Linear
                        ?Mathf.LinearToGammaSpace(icon.color.a):icon.color.a;
                    Assert.That(brightness,Is.EqualTo(.50f).Within(.01f));
                    Assert.That(page.Require<Image>("heroPlate"+j).color,Is.EqualTo(Color.white));
                    Assert.That(page.Require<Image>("heroOn"+j).color,Is.EqualTo(Color.black));
                }
            }
            var transfer=page.Require<BindingMap>("transfer");
            // BindForWindow deliberately ignores hidden controls. Simulate opening the
            // transfer page without invoking a network call or granting anything.
            for(var parent=transfer.transform;parent;parent=parent.parent)parent.gameObject.SetActive(true);
            Assert.That(transfer.Require<GameButton>("options").isActiveAndEnabled,Is.True);
            transfer.Require<GameButton>("options").onClick.Invoke();
            Assert.That(transfer.Require<GameObject>("filter").activeSelf,Is.True);
            transfer.Require<GameButton>("exclude").onClick.Invoke();
            Assert.That(transfer.Require<Image>("check").enabled,Is.True);
            scope.Dispose();
            Assert.That(transfer.gameObject.activeSelf,Is.False);
            transfer.gameObject.SetActive(true);
            transfer.Require<GameButton>("exclude").onClick.Invoke();
            Assert.That(transfer.Require<Image>("check").enabled,Is.True,"Closing the page should remove click listeners.");
        }
    }
}
#endif
