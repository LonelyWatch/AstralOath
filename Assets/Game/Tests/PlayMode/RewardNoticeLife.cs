#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.FoundationDemo;
using AstralOath.Client.Shop;
using UnityEngine.EventSystems;
using Files = global::AstralOath.Editor.NameFiles;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class RewardNoticeLife
    {
        sealed class Assets:IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope scope) where T:Object =>
                Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Common/Res/Prefab/RewardNotice.prefab"));
        }

        private sealed class ProductLabels : ILocaleService
        {
            readonly Dictionary<string,string> text=Newtonsoft.Json.Linq.JObject.Parse(
                Files.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"]
                .ToDictionary(row=>(string)row["key"],row=>(string)row["text"]);
            public string TextLocale=>"zh-Hans";
            public string VoiceLocale=>"ja";
            public event Action TextChanged { add{} remove{} }
            public void SelectText(string value){}
            public void SelectVoice(string value){}
            public string Resolve(string key)=>text[key];
        }

        [UnityTest]
        public IEnumerator ShopBundleUsesTheActualDeliveryTooltipAndReleasesItOnPointerUp()
        {
            using var render=new AnchorRenderScope(new Vector2Int(2348,1320));
            using var lifetime=new BindingScope(default);
            var registry=new UIViewRegistry();registry.Register<RewardNotice>();
            var task=registry.CreateAsync<RewardNotice>(new Assets(),render.Root.transform,lifetime);
            while(!task.IsCompleted)yield return null;
            var view=task.GetAwaiter().GetResult();
            var binder=new RewardNoticeBinder(view);
            var rewards=AssetDatabase.LoadAssetAtPath<AstralOath.Client.Home.RookieRewardArt>(
                "Assets/Game/Modules/Home/Res/Attendance/RookieRewardArt.asset");
            var map=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab")
                .GetComponent<BindingMap>();
            var labels=new ProductLabels();
            var pack=Newtonsoft.Json.JsonConvert.DeserializeObject<ShopOfferDto[]>(
                Files.ReadAllText("Config/Shop/Packs.json")).Single(p=>p.id=="packs.rank10.free");
            var receipt=new ShopReceiptDto
            {
                deliveryId="local", rewards=new[]{new ShopRewardDto{id=pack.material,quantity=pack.quantity}}
                    .Concat(pack.extraRewards).ToArray()
            };
            var data=StartupNavigation.ShopBundle(labels,rewards,map,pack.name,receipt);
            var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab");
            StartupNavigation.AttachRewardIntro(data,source.GetComponent<BindingMap>());
            binder.Open(lifetime,data,()=>{});
            yield return new WaitForSecondsRealtime(.25f);
            render.Layer();Canvas.ForceUpdateCanvases();
            OpacityTests.CaptureOverReference(render,"ShopGift","DeliveryFlash");
            var flash=view.Root.GetComponentsInChildren<RawImage>().FirstOrDefault(x=>x.enabled&&x.texture);
            Assert.IsNotNull(flash,"Reward title needs the animated light strip");
            Assert.That(flash.raycastTarget,Is.False);
            Debug.Log("Delivery frame "+flash.uvRect);
            yield return new WaitForSecondsRealtime(.35f);
            OpacityTests.CaptureOverReference(render,"ShopGift","DeliveryTail");
            yield return new WaitForSecondsRealtime(.72f);
            Assert.IsFalse(flash.enabled);
            yield return new WaitForSecondsRealtime(1.65f);
            render.Layer();Canvas.ForceUpdateCanvases();
            var press=view.Root.GetComponentInChildren<GameLongPress>();
            Assert.IsNotNull(press);
            var pointer=new PointerEventData(EventSystem.current){pointerId=1,position=new Vector2(1173,586)};
            press.OnPointerDown(pointer);
            yield return new WaitForSecondsRealtime(.23f);
            yield return null;
            render.Layer();Canvas.ForceUpdateCanvases();
            var tip=render.Root.GetComponentsInChildren<BindingMap>()
                .Single(x=>x.name.Contains("ItemTooltip"));
            var panel=tip.Require<RectTransform>("tooltipPanel");
            var corners=new Vector3[4];panel.GetWorldCorners(corners);
            var top=render.Camera.WorldToScreenPoint(corners[1]);
            var description=tip.Require<GameText>("tooltipBody");
            OpacityTests.CaptureOverReference(render,"ShopGift","DeliveryHeld");
            press.OnPointerUp(pointer);
            yield return null;
            Assert.IsFalse(tip.gameObject.activeSelf);
            OpacityTests.CaptureOverReference(render,"ShopGift","DeliveryReleased");
            var label=view.Root.GetComponent<BindingMap>().Require<GameText>("message");
            Assert.That(label.textInfo.lineCount,Is.EqualTo(2));
            Assert.That(label.textInfo.lineInfo[0].length*1320/1080,Is.InRange(654,708));
            Assert.That(tip.Require<GameText>("tooltipName").textInfo.lineCount,Is.EqualTo(2));
            Assert.That(tip.Require<Image>("tooltipItemBackground").sprite,Is.SameAs(press.transform.parent.GetComponent<Image>().sprite));
            Assert.That(top.x,Is.EqualTo(1316).Within(6));
            Assert.That(1320-top.y,Is.EqualTo(594).Within(6));
            Assert.That(description.text,Does.Contain("20只老练企鹅").And.Contain("250朵下级精灵之花").And.Contain("1张4-5★英雄召唤券"));
            Assert.IsFalse(description.isTextTruncated);

            var direct=StartupNavigation.ShopBundle(labels,rewards,map,string.Empty,new ShopReceiptDto
            {
                rewards=new[]{new ShopRewardDto{id="energy",quantity=40},new ShopRewardDto{id="gold",quantity=150000}}
            });
            binder.Open(lifetime,direct,()=>{});
            yield return new WaitForSecondsRealtime(.32f);
            render.Layer();Canvas.ForceUpdateCanvases();
            Assert.IsTrue(!flash,"The previous opening must release its effect layers");
            var drops=view.Root.GetComponentsInChildren<GameLongPress>();
            Assert.That(drops.Length,Is.EqualTo(2));
            drops[1].OnPointerDown(pointer);
            yield return new WaitForSecondsRealtime(.2f);
            var current=render.Root.GetComponentsInChildren<BindingMap>().Single(x=>x.name.Contains("ItemTooltip"));
            Assert.That(current.Require<GameText>("tooltipName").text,Is.EqualTo("金币"));
            Assert.That(current.Require<GameText>("tooltipBody").text,Does.Contain("强化"));
            Assert.That(current.Require<GameText>("tooltipBody").isTextTruncated,Is.False);
            Assert.That(direct.Items[0].Description,Does.Contain("行动力"));
            var bookmarkPack=StartupNavigation.ShopBundle(labels,rewards,map,string.Empty,new ShopReceiptDto
            {
                rewards=new[]{new ShopRewardDto{id="bookmarks",quantity=50},new ShopRewardDto{id="stigma",quantity=400}}
            });
            Assert.That(bookmarkPack.Items[0].Description,Does.Contain("召唤"));
            Assert.That(bookmarkPack.Items[1].Description,Does.Contain("圣树"));
            Assert.That(current.GetComponentsInChildren<Graphic>().Any(g=>g.raycastTarget),Is.False);
            drops[1].OnPointerUp(pointer);
            Assert.That(view.Root.activeSelf,Is.True);
            Assert.That(current.gameObject.activeSelf,Is.False);
            Assert.That(label.textInfo.lineCount,Is.EqualTo(1));
            OpacityTests.CaptureOverReference(render,"ShopGift","DailyReceipt");
            var quantity=view.Root.GetComponent<BindingMap>().Require<RectTransform>("grid").GetChild(1)
                .GetComponent<BindingMap>().Require<GameText>("quantity");
            Assert.That(quantity.text,Is.EqualTo(150000.ToString("N0")));
            Assert.That(quantity.preferredWidth*1320/1080,Is.InRange(146,161),"Daily gold should fit the visible tile");
        }

        [UnityTest]
        public IEnumerator ReceiptBindsProductInspectionToOnlyTheCurrentOpening()
        {
            using var render=new AnchorRenderScope(new Vector2Int(2348,1320));
            using var lifetime=new BindingScope(default);
            var registry=new UIViewRegistry();registry.Register<RewardNotice>();
            var task=registry.CreateAsync<RewardNotice>(new Assets(),render.Root.transform,lifetime);
            while(!task.IsCompleted)yield return null;
            var view=task.GetAwaiter().GetResult();
            var binder=new RewardNoticeBinder(view);
            var rewards=AssetDatabase.LoadAssetAtPath<AstralOath.Client.Home.RookieRewardArt>(
                "Assets/Game/Modules/Home/Res/Attendance/RookieRewardArt.asset");
            var gift=new RewardNoticeBinder.Item{Icon=rewards.Icon("gm_gift")};
            bool released=false;
            RectTransform held=null;
            gift.BindInspection=(scope,origin)=>
            {
                held=origin;
                scope.Add(()=>released=true);
            };
            var data=new RewardNoticeBinder.Presentation
            {
                Title="获得奖励",Message="已成功购买「达成Rank10纪念免费礼包」商品！\n立即发放的商品可通过邮件领取。",
                CloseLabel="点击关闭",CompactRow=true,MailedPackage=true,Items=new[]{gift}
            };
            using(var opening=new BindingScope(lifetime.Token))
            {
                binder.Open(opening,data,()=>{});
                yield return new WaitForSecondsRealtime(.32f);
                render.Layer();Canvas.ForceUpdateCanvases();
                Assert.IsTrue(held&&held.GetComponent<Image>().raycastTarget);
                Assert.AreEqual(gift.Icon,held.GetComponent<Image>().sprite);
                OpacityTests.CaptureOverReference(render,"ShopGift");
                var center=render.Camera.WorldToScreenPoint(held.TransformPoint(held.rect.center));
                // The 15-20-40 recording at 00:45 places the package below the two-line message.
                Assert.That(1320f-center.y,Is.EqualTo(733).Within(9));
            }
            Assert.IsTrue(released);
        }

        [UnityTest]
        public IEnumerator CompactRewardShowsOneRowAndRestoresNormalBackdrop()
        {
            using var render=new AnchorRenderScope(new Vector2Int(2348,1320));
            using var lifetime=new BindingScope(default);
            render.Camera.backgroundColor=Color.white;
            var registry=new UIViewRegistry();registry.Register<RewardNotice>();
            var task=registry.CreateAsync<RewardNotice>(new Assets(),render.Root.transform,lifetime);
            while(!task.IsCompleted)yield return null;
            var view=task.GetAwaiter().GetResult();
            var map=view.Root.GetComponent<BindingMap>();
            var binder=new RewardNoticeBinder(view);
            var icons=new[]{"Modules/Home/Res/Textures/Inventory/Growth/MaElemental1","Modules/Home/Res/Textures/Inventory/Growth/TokenHero1","Common/Res/Textures/ItemIcon/TokenGold"};
            var data=new RewardNoticeBinder.Presentation
            {
                Title="获得奖励",Message="通过时间图书馆传送英雄，并获得下列奖励。",CloseLabel="点击关闭",
                Items=icons.Select((id,i)=>new RewardNoticeBinder.Item{Icon=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/"+id+".png"),Quantity=new[]{"4","1","800"}[i]}).ToArray()
            };
            var equipment=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment/ItembgEquip1.png");
            Assert.That(equipment,Is.Not.Null);
            for(int i=0;i<2;i++)
            {
                var item=data.Items[i];
                item.Frame=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/ItemCard/ItembgStuff"+(i+2)+".png");
                Assert.That(item.Frame,Is.Not.Null);
                item.HasMaterialFrame=true;
            }
            float ProjectedSize(Image image)
            {
                var rect=image.rectTransform;
                return render.Camera.WorldToScreenPoint(rect.TransformPoint(rect.rect.max)).x-
                       render.Camera.WorldToScreenPoint(rect.TransformPoint(rect.rect.min)).x;
            }
            var originalItems=data.Items;
            var content=map.Require<RectTransform>("grid");
            var scroll=content.GetComponentInParent<ScrollRect>(true);
            var initialHeight=scroll.viewport.rect.height;
            var initialMinimum=content.GetComponent<LayoutElement>().minHeight;
            data.CompactRow=true;
            foreach(int count in new[]{7,4})
            {
                using var opening=new BindingScope(lifetime.Token);
                data.Items=Enumerable.Range(0,count).Select(i=>originalItems[i%3]).ToArray();
                binder.Open(opening,data,()=>{});
                yield return new WaitForSecondsRealtime(.32f);
                render.Layer();Canvas.ForceUpdateCanvases();
                Assert.That(content.anchoredPosition.y,Is.EqualTo(0).Within(1));
                if(count==7)
                {
                    scroll.verticalNormalizedPosition=0;
                    Assert.That(content.anchoredPosition.y,Is.EqualTo(150).Within(1));
                    scroll.velocity=Vector2.up*500;
                }
                else Assert.That(content.rect.height,Is.EqualTo(scroll.viewport.rect.height).Within(1));
            }
            Assert.That(scroll.velocity,Is.EqualTo(Vector2.zero));
            Assert.That(scroll.viewport.rect.height,Is.EqualTo(initialHeight));
            Assert.That(content.GetComponent<LayoutElement>().minHeight,Is.EqualTo(initialMinimum));
            data.Items=originalItems;
            foreach(bool compact in new[]{true,false})
            {
                using var opening=new BindingScope(lifetime.Token);
                data.CompactRow=compact;
                if(!compact)data.Items[2].Frame=equipment;
                binder.Open(opening,data,()=>{});
                yield return new WaitForSecondsRealtime(.32f);
                render.Layer();Canvas.ForceUpdateCanvases();
                int level=OpacityTests.WhiteAtCorner(render);
                var height=map.Require<Image>("banner").rectTransform.rect.height;
                Debug.Log($"Reward {compact} corner {level} height {height}");
                OpacityTests.CaptureOverReference(render,compact?"TransferReward":"OtherReward");
                Assert.That(level,Is.EqualTo(compact?29:128).Within(5));
                Assert.That(height,Is.EqualTo(compact?711:870).Within(2));
                var grid=map.Require<RectTransform>("grid");
                Assert.That(grid.childCount,Is.EqualTo(3));
                var viewport=(RectTransform)map.Require<GameObject>("gridRoot").transform;
                var banner=map.Require<Image>("banner").rectTransform;
                Assert.That(viewport.anchoredPosition.y+banner.anchoredPosition.y,
                    Is.EqualTo(compact?-28.5f:-1.5f).Within(1));
                // 01:58.5 at 2348 x 1320. The visible face is 84 of 96 texels.
                for(int i=0;i<3;i++)
                {
                    var row=grid.GetChild(i).GetComponent<BindingMap>();
                    var frame=row.Require<Image>("frame");
                    var icon=row.Require<Image>("icon");
                    var face=ProjectedSize(frame)*(frame.sprite==equipment?1f:84f/96f);
                    Assert.That(face,Is.EqualTo(155).Within(2),"Visible reward plate "+i);
                    Assert.That(ProjectedSize(icon),Is.EqualTo(155).Within(2),"Preserve reward icon size "+i);
                }
                if(compact)
                {
                    float step=grid.GetChild(1).localPosition.x-grid.GetChild(0).localPosition.x;
                    Assert.That(step*2348f/1920f,Is.EqualTo(192.5f).Within(2));
                }
            }
            data.Items=new[]{new RewardNoticeBinder.Item{Icon=data.Items[2].Icon,Quantity="800"}};
            data.ItemCaption="金币";
            foreach(var sprite in new Sprite[]{null,equipment})
            {
                using var opening=new BindingScope(lifetime.Token);
                data.Items[0].Frame=sprite;
                binder.Open(opening,data,()=>{});
                yield return new WaitForSecondsRealtime(.32f);
                render.Layer();Canvas.ForceUpdateCanvases();
                var background=map.Require<Image>("itemBackground");
                Assert.That(ProjectedSize(background)*(sprite?1f:84f/96f),Is.EqualTo(132).Within(2));
                Assert.That(ProjectedSize(map.Require<Image>("itemIcon")),Is.EqualTo(132).Within(2));
            }
        }

        [UnityTest]
        public IEnumerator SharedAvatarBadgeAndSixActualDisplayRowsSurviveOpenCloseAndReopen()
        {
            var canvas=new GameObject("NoticeLifeCanvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
            var texture=new Texture2D(16,16);var sprite=Sprite.Create(texture,new Rect(0,0,16,16),Vector2.one*.5f);
            var clip=AudioClip.Create("NoticeLifeSound",48000*3,1,48000,false);
            var initial=Object.FindObjectsOfType<UiAudioPlayback>().ToHashSet();
            var property=typeof(UiAudioPlayback).GetProperty("AcquireClipLease",BindingFlags.Public|BindingFlags.Static);
            var prior=(Func<AudioClip,Action>)property.GetValue(null);
            int acquired=0,released=0,closed=0;
            UiAudioPlayback.AcquireClipLease=value=>
            {
                if(value!=clip)return prior?.Invoke(value);
                acquired++;return ()=>released++;
            };
            using var lifetime=new BindingScope(CancellationToken.None);
            BindingScope opening=null;
            try
            {
                var registry=new UIViewRegistry();registry.Register<RewardNotice>();
                var task=registry.CreateAsync<RewardNotice>(new Assets(),canvas.transform,lifetime);
                while(!task.IsCompleted)yield return null;
                var view=task.GetAwaiter().GetResult();var map=view.Root.GetComponent<BindingMap>();
                map.Require<AudioSource>("audio").mute=true;
                var binder=new RewardNoticeBinder(view);
                var data=new RewardNoticeBinder.Presentation{Title="Fixture",Avatar=sprite,Level=12,Stars=3,
                    Items=Enumerable.Range(0,6).Select(i=>new RewardNoticeBinder.Item{Icon=sprite,Quantity=(i+1).ToString()}).ToArray(),Sound=clip};
                opening=new BindingScope(lifetime.Token);binder.Open(opening,data,()=>closed++);
                yield return new WaitForSecondsRealtime(.25f);Canvas.ForceUpdateCanvases();
                Assert.That(view.Root.activeInHierarchy,Is.True);
                var avatar=map.Require<BindingMap>("avatar");
                Assert.That(avatar.Require<Image>("face").enabled,Is.True,"A sprite assigned to the source's initially empty avatar must become visible.");
                Assert.That(avatar.Require<BindingMap>("level").Require<GameText>("value").text,Is.EqualTo("12"));
                var grid=map.Require<RectTransform>("grid");
                Assert.That(grid.GetComponent<GridLayoutGroup>().constraintCount,Is.EqualTo(3));
                Assert.That(grid.Cast<Transform>().Count(row=>row.gameObject.activeSelf),Is.EqualTo(6));
                Assert.That(grid.Cast<RectTransform>().Select(row=>Mathf.RoundToInt(row.anchoredPosition.y)).Distinct().Count(),Is.EqualTo(2));
                Assert.That(acquired,Is.EqualTo(1));
                map.Require<GameButton>("dismiss").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.4f);
                Assert.That(closed,Is.EqualTo(1));Assert.That(view.Root.activeSelf,Is.False);
                Assert.That(grid.childCount,Is.Zero);Assert.That(released,Is.EqualTo(1));
                opening.Dispose();opening=new BindingScope(lifetime.Token);
                data.Items=data.Items.Take(3).ToArray();binder.Open(opening,data,()=>closed++);
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(grid.childCount,Is.EqualTo(3),"Reopening must not retain the six previous rows.");
                lifetime.Dispose();
                yield return new WaitForSecondsRealtime(UiAudioPlayback.FadeSeconds+.15f);
                Assert.That(released,Is.EqualTo(2),"Parent cancellation ends the sound even before opening.Dispose.");
                Assert.That(closed,Is.EqualTo(1),"Cancellation does not invoke the normal close callback or any grant.");
                Assert.That(Object.FindObjectsOfType<UiAudioPlayback>().Where(value=>!initial.Contains(value)),Is.Empty);
            }
            finally
            {
                opening?.Dispose();lifetime.Dispose();UiAudioPlayback.AcquireClipLease=prior;
                foreach(var active in Object.FindObjectsOfType<UiAudioPlayback>().Where(value=>!initial.Contains(value)))Object.DestroyImmediate(active.gameObject);
                Object.DestroyImmediate(canvas);Object.DestroyImmediate(sprite);Object.DestroyImmediate(texture);Object.DestroyImmediate(clip);
            }
        }
    }
}
#endif
