#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using File = global::System.IO.File;
using Directory = global::System.IO.Directory;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Mail;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Client.Tests
{
    // Controlled authority for client interaction/layout only; real DB/native acceptance is separate.
    public sealed class MailPresentationTests
    {
        private sealed class Replies : IMailApi
        {
            public readonly List<MailLetter> inbox=new List<MailLetter>(),history=new List<MailLetter>();
            public string boostUntil;
            public int writes; public long version=1,flags=70,flagCap=5;public MailReward[] bulkRewards;public TaskCompletionSource<MailLetter> readGate;
            public Replies()
            {
                for(int i=0;i<5;i++)
                {
                    bool gm=i>=3;bool gift=i==3;
                    var reward=new MailReward{kind=gift?"bundle":"energy",key=gift?"gm_gift":"energy",name=gift?"邮件礼物箱":"行动力",icon=gift?"gm_gift":"to_stamina",quantity=gift?1:i==4?50:100};
                    if(gift)
                    {
                        var catalog=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("Config/Mail/Catalog.json"));
                        var gifts=catalog["bundles"].Single(b=>(string)b["id"]==reward.key)["attachments"];
                        reward.children=gifts.Select(g=>
                        {
                            var item=catalog["resources"].Single(r=>(string)r["key"]==(string)g["key"]).ToObject<MailReward>();
                            item.quantity=(int)g["quantity"];
                            return item;
                        }).ToArray();
                    }
                    inbox.Add(new MailLetter{deliveryId=i.ToString(),letterType=gm?"gm":"standard",senderName=gm?"GM亚卡":"送货员梅露铃",senderIcon=gm?"npc1010_s":"npc1004_s",title=gift?"继承者，特别的礼物到啦":"继承者！午餐时间的礼物到啦",body="亲爱的继承者，请查收随信送来的礼物。\n<color=red>这是纯文本，不解释为标签。</color>",expiresAt=DateTimeOffset.UtcNow.AddDays(6).ToString("O"),deliveredAt=DateTimeOffset.UtcNow.ToString("O"),outcome="active",bulkEligible=!gm,attachments=new[]{reward},rewards=new[]{reward},presentation=gift?"gmGift":"item",cover=gift?"gm_gift":""});
                }
            }
            public MailSummary Summary()=>new MailSummary{version=version,effectiveCount=inbox.Count,capacity=100,serverUtc=DateTimeOffset.UtcNow.ToString("O"),dailyGoldBoostUntil=boostUntil,energy=new MailEnergy{balance=2000+(5-inbox.Count)*50,naturalCap=360,revision=version},balances=new MailBalances{revision=version,flags=flags,flagCap=flagCap,gold=148608996,crystals=9098}};
            public Task<MailSummary> SummaryAsync(CancellationToken token)=>Task.FromResult(Summary());
            public Task<MailPage> ListAsync(bool h,string c,CancellationToken token)=>Task.FromResult(new MailPage{items=(h?history:inbox).ToArray(),summary=Summary()});
            public Task<MailLetter> ReadAsync(string id,CancellationToken token)=>readGate?.Task??Task.FromResult(inbox.Concat(history).First(m=>m.deliveryId==id));
            public Task<MailClaimReceipt> ClaimAsync(MailClaimRequest r,CancellationToken token)
            {
                writes++;var mail=inbox.First(m=>m.deliveryId==r.deliveryId);inbox.Remove(mail);mail.outcome="claimed";mail.historyAt=DateTimeOffset.UtcNow.ToString("O");history.Insert(0,mail);version++;
                var rewards=mail.presentation=="gmGift"?mail.attachments.Single().children:mail.rewards;
                return Task.FromResult(new MailClaimReceipt{requestId=r.requestId,claimed=new[]{r.deliveryId},rewards=rewards,summary=Summary(),presentation=mail.presentation,cover=mail.cover});
            }
            public Task<MailClaimReceipt> ClaimAllAsync(MailClaimAllRequest r,CancellationToken token)
            {
                if(!inbox.Any(m=>r.deliveryIds.Contains(m.deliveryId)&&m.bulkEligible))return Task.FromException<MailClaimReceipt>(new MailRequestException(System.Net.HttpStatusCode.Conflict,"no_eligible_mail"));
                writes++;var selected=inbox.Where(m=>r.deliveryIds.Contains(m.deliveryId)&&m.bulkEligible).ToArray();
                foreach(var m in selected){inbox.Remove(m);m.outcome="claimed";m.historyAt=DateTimeOffset.UtcNow.ToString("O");history.Insert(0,m);}version++;
                return Task.FromResult(new MailClaimReceipt{requestId=r.requestId,claimed=selected.Select(m=>m.deliveryId).ToArray(),rewards=bulkRewards??new[]{new MailReward{kind="energy",key="energy",name="行动力",icon="to_stamina",quantity=300}},summary=Summary(),presentation="bundle"});
            }
            public Task WatchAsync(Action<long> changed,CancellationToken token)=>Task.Delay(Timeout.Infinite,token);
            public void Dispose(){}
        }
        private sealed class Assets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope scope)where T:Object=>
                Task.FromResult(AssetDatabase.LoadAssetAtPath<T>(address==RewardNotice.Address
                    ?"Assets/Game/Common/Res/Prefab/RewardNotice.prefab"
                    :"Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab"));
        }
        private sealed class Page : IDisposable
        {
            public readonly GameObject root;public readonly BindingScope scope=new BindingScope(CancellationToken.None);public readonly MailWindow view;public readonly MailWindowBinder binder;
            public Task receipt;
            // MailSession session 为受控邮件会话，Action<MailWindowBinder> configure 为可选图标装配。构造函数初始化测试窗口，无返回值。
            public Page(MailSession session, Action<MailWindowBinder> configure=null)
            {
                root=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Controlled Mail presentation"),typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;root.GetComponent<Canvas>().sortingOrder=1000;
                var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
                var registry=new UIViewRegistry();registry.Register<MailWindow>();view=registry.CreateAsync<MailWindow>(new Assets(),root.transform,scope).GetAwaiter().GetResult();
                binder=new MailWindowBinder(view,scope,null,session,()=>{},(_,__)=>Task.CompletedTask);
                binder.ExtraItemIcon=AssetDatabase.LoadAssetAtPath<Home.RookieRewardArt>(
                    "Assets/Game/Modules/Home/Res/Attendance/RookieRewardArt.asset").Icon;
                configure?.Invoke(binder);
                binder.InitializeAsync(scope.Token).GetAwaiter().GetResult();
            }
            public void UseSharedRewards()
            {
                // The real mail window sorts below the shared reward portal.
                root.GetComponent<Canvas>().sortingOrder=100;
                var registry=new UIViewRegistry();
                registry.Register<RewardNotice>();
                const BindingFlags members=BindingFlags.Instance|BindingFlags.NonPublic;
                var navigation=typeof(FoundationDemo.StartupNavigation);
                var host=System.Runtime.Serialization.FormatterServices.GetUninitializedObject(navigation);
                navigation.GetField("views",members).SetValue(host,registry);
                navigation.GetField("assets",members).SetValue(host,new Assets());
                navigation.GetField("parent",members).SetValue(host,root.transform);
                binder.PresentReward=(data,token)=>receipt=(Task)navigation.GetMethod("ShowTransferReward",members)
                    .Invoke(host,new object[]{data,token});
            }
            public T Get<T>(string key)where T:Object=>view.Map.Require<T>(key);
            public void Click(string key){var b=Get<GameButton>(key);Assert.That(b.interactable&&b.gameObject.activeInHierarchy,Is.True,key);b.onClick.Invoke();}
            public void Row(string id){var child=Get<ScrollRect>("scroll").content.Cast<Transform>().First(t=>t.name==global::AstralOath.Client.Core.NodeLabel.Format("Mail "+id));child.GetComponent<BindingMap>().Require<GameButton>("action").onClick.Invoke();}
            public void Dispose(){scope.Dispose();Object.Destroy(root);}
        }

        // Follow uGUI press and click routing separately, including parent buttons behind a held item.
        internal static GameObject Hit(GraphicRaycaster caster,PointerEventData pointer)
        {
            Canvas.ForceUpdateCanvases();
            var hits=new List<RaycastResult>();
            caster.Raycast(pointer,hits);
            Assert.That(hits,Is.Not.Empty,"The requested point must hit a real UI surface.");
            pointer.pointerCurrentRaycast=hits[0];
            return hits[0].gameObject;
        }

        internal static PointerEventData Press(GraphicRaycaster caster,RectTransform rect,int id=1,float x=.5f,float y=.5f)
        {
            Canvas.ForceUpdateCanvases();
            var local=Rect.NormalizedToPoint(rect.rect,new Vector2(x,y));
            var screen=RectTransformUtility.WorldToScreenPoint(caster.eventCamera,rect.TransformPoint(local));
            var pointer=new PointerEventData(EventSystem.current){pointerId=id,position=screen,pressPosition=screen,eligibleForClick=true};
            var hit=Hit(caster,pointer);
            pointer.pointerPressRaycast=pointer.pointerCurrentRaycast;
            pointer.pointerPress=ExecuteEvents.ExecuteHierarchy(hit,pointer,ExecuteEvents.pointerDownHandler);
            pointer.pointerClick=ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
            return pointer;
        }

        internal static void Release(GraphicRaycaster caster,PointerEventData pointer)
        {
            var click=ExecuteEvents.GetEventHandler<IPointerClickHandler>(Hit(caster,pointer));
            ExecuteEvents.Execute(pointer.pointerPress,pointer,ExecuteEvents.pointerUpHandler);
            if(pointer.eligibleForClick&&click&&click==pointer.pointerClick)
                ExecuteEvents.Execute(click,pointer,ExecuteEvents.pointerClickHandler);
        }

        // 无参数，返回 IEnumerator，检查邮件渲染前已按模板请求真实附件标识，而非回退到第一个神器。
        [UnityTest]
        public IEnumerator RegisteredAttachmentIconsLoadBeforeRendering()
        {
            var api = new Replies();
            var relic = new MailReward { kind="artifact", key="ef302", icon="art3_2", quantity=1, name="迷惑之蛋" };
            api.inbox[0].attachments = api.inbox[0].rewards = new[] { relic };
            using var session = new MailSession(api);
            var art = AssetDatabase.LoadAssetAtPath<Home.RookieRewardArt>("Assets/Game/Modules/Home/Res/Attendance/RookieRewardArt.asset");
            var sentinel = art.Icon("token_gold");
            Assert.IsNotNull(sentinel);
            bool ready = false;
            using var page = new Page(session, binder =>
            {
                binder.PrepareRewardArt = items => { ready = items.Any(item => item.key == relic.key); return Task.CompletedTask; };
                binder.ExtraItemIcon = icon => ready && icon == relic.icon ? sentinel : art.Icon(icon);
            });
            var row = page.Get<ScrollRect>("scroll").content.Cast<Transform>().Single(t =>
                t.name == global::AstralOath.Client.Core.NodeLabel.Format("Mail 0")).GetComponent<BindingMap>();
            Assert.AreSame(sentinel,row.Require<BindingMap>("rewardItem").Require<Image>("icon").sprite);
            Assert.Zero(api.writes);
            yield return null;
        }

        [UnityTest]
        public IEnumerator RookieAttachmentOpensItemizedLetterWithoutClaiming()
        {
            var api = new Replies();
            var letter = api.inbox[0];
            letter.templateId = "rookieAttendance";
            letter.body = "5★英雄自选箱 ×1\n生命之叶 ×1\n史诗书签 ×20";
            letter.attachments = new[] {
                new MailReward { kind="material", key="rookie_hero_choice", name="5★英雄自选箱", icon="sp_promotion_5starbox", quantity=1 },
                new MailReward { kind="currency", key="leif", name="生命之叶", icon="token_light", quantity=1 },
                new MailReward { kind="currency", key="epicBookmarks", name="史诗书签", icon="token_ticket_rare_2", quantity=20 }
            };
            using var session = new MailSession(api);
            using var page = new Page(session);
            var row = page.Get<ScrollRect>("scroll").content.Cast<Transform>().Single(t =>
                t.name == global::AstralOath.Client.Core.NodeLabel.Format("Mail 0")).GetComponent<BindingMap>();
            Assert.That(row.Require<Image>("icon").sprite, Is.SameAs(page.Get<Image>("art_gm_gift").sprite));
            Assert.That(row.Require<GameText>("quantity").text, Is.Empty);
            yield return new WaitForSecondsRealtime(.35f);
            var hold=row.Require<GameButton>("attachment").GetComponent<GameLongPress>();
            var caster=page.root.GetComponent<GraphicRaycaster>();
            var pointer=Press(caster,(RectTransform)hold.transform);
            Assert.That(pointer.pointerPress,Is.EqualTo(hold.gameObject));
            yield return new WaitForSecondsRealtime(.2f);
            var tip=page.root.GetComponentsInChildren<BindingMap>().Single(x=>x.name.Contains("ItemTooltip"));
            Assert.That(tip.Require<GameText>("tooltipBody").text,Does.Contain("5★英雄自选箱").And.Contain("生命之叶").And.Contain("史诗书签").And.Contain("20"));
            Assert.That(tip.Require<GameText>("tooltipBody").isTextTruncated,Is.False);
            Assert.That(tip.GetComponentsInChildren<Graphic>().Any(g=>g.raycastTarget),Is.False);
            Assert.That(ExecuteEvents.GetEventHandler<IPointerDownHandler>(Hit(caster,pointer)),Is.EqualTo(hold.gameObject));
            yield return Frame(page.root,"bundle-held",2348,1320,"ASTRAL_MAIL_REVIEW_DIR");
            yield return null;
            Release(caster,pointer);
            Assert.That(pointer.eligibleForClick,Is.False);
            Assert.That(tip.gameObject.activeSelf,Is.False);
            Assert.That(page.Get<GameObject>("detail").activeSelf,Is.False);
            Release(caster,Press(caster,(RectTransform)hold.transform));
            yield return null;
            Assert.That(page.Get<GameObject>("detail").activeSelf, Is.True);
            Assert.That(page.Get<GameText>("detailBody").text, Is.EqualTo(letter.body));
            Assert.That(page.Get<Image>("detailIcon").sprite,Is.SameAs(page.Get<Image>("art_gm_gift").sprite));
            Assert.That(page.Get<GameButton>("detailAttachment").GetComponent<GameLongPress>().Held,Is.Not.Null);
            yield return new WaitForSecondsRealtime(.23f);
            yield return Frame(page.root, "letter", 2348, 1320);
            Assert.That(api.writes, Is.Zero);
        }

        [UnityTest]
        public IEnumerator IndividualAttachmentsAndHeldTipsUseTheSameGradeWithoutRecoloringOtherRows()
        {
            var api=new Replies();
            var items=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("Config/Mail/Catalog.json"))["resources"];
            string[] keys={"mysticMedals","skystones","energy"};
            for(int i=0;i<keys.Length;i++)
            {
                var reward=items.Single(x=>(string)x["key"]==keys[i]).ToObject<MailReward>();
                reward.quantity=10;
                api.inbox[i].attachments=api.inbox[i].rewards=new[]{reward};
            }
            using var session=new MailSession(api);
            using var page=new Page(session);
            yield return new WaitForSecondsRealtime(.35f);
            var caster=page.root.GetComponent<GraphicRaycaster>();
            var scroll=page.Get<ScrollRect>("scroll");
            int[] grades={4,3,1};
            for(int i=0;i<keys.Length;i++)
            {
                var row=scroll.content.Cast<Transform>().Single(t=>t.name==NodeLabel.Format("Mail "+i)).GetComponent<BindingMap>();
                var icon=row.Require<Image>("icon");
                var plate=icon.transform.parent.GetComponent<Image>().sprite;
                Assert.That(plate.name,Is.EqualTo("ItembgStuff"+grades[i]));
                var held=Press(caster,icon.rectTransform);
                yield return new WaitForSecondsRealtime(.25f);
                var tip=page.root.GetComponentsInChildren<BindingMap>().Single(x=>x.name.Contains("ItemTooltip"));
                Assert.That(tip.Require<Image>("tooltipItemBackground").sprite,Is.SameAs(plate));
                Release(caster,held);
            }
            Assert.That(api.writes,Is.Zero);
            yield return Frame(page.root,"Attachments",2348,1320,"ASTRAL_MAIL_REVIEW_DIR");
        }

        // 用内存邮件验证真实行布局和寄件人圆形遮罩。无参数，返回 IEnumerator，指定目录后保存与录屏同尺寸的帧。
        [UnityTest]
        public IEnumerator MailAttachmentRowMatchesCalendarRecording()
        {
            var api=new Replies();
            var catalog=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("Config/Mail/Catalog.json"))["resources"];
            var samples=new (string key,int count,int days,string title)[]{
                ("energy",50,6,"继承者！晚餐时间的礼物到啦"),
                ("mysticMedals",1,27,"亲爱的继承者，神秘奖牌已送达，请查收"),
                ("energy",300,7,"继承者！临时维护补偿已送达，请查收哦~"),
                ("galaxyBookmarks",50,7,"回归纪念签到  第12日奖励~")};
            for(int i=0;i<samples.Length;i++)
            {
                var (key,count,days,title)=samples[i];
                var letter=api.inbox[i];
                var reward=catalog.Single(x=>(string)x["key"]==key).ToObject<MailReward>();
                reward.quantity=count;
                letter.attachments=letter.rewards=new[]{reward};
                letter.title=title;letter.expiresAt=DateTimeOffset.UtcNow.AddDays(days).AddMinutes(-1).ToString("O");
                letter.senderName=i<3?"GM亚卡":"送货员梅露铃";
                letter.senderIcon=i<3?"npc1010_s":"npc1004_s";
                letter.letterType=i<3?"gm":"standard";
                letter.bulkEligible=i>=3;letter.presentation="item";letter.cover="";
            }
            using var session=new MailSession(api);
            using var page=new Page(session);
            yield return new WaitForSecondsRealtime(.4f);
            yield return Frame(page.root,"MailRows",2464,1200,"ASTRAL_MAIL_REVIEW_DIR");
            var rows=page.Get<ScrollRect>("scroll").content;
            Assert.That(rows.GetComponent<VerticalLayoutGroup>().spacing,Is.EqualTo(19.5f).Within(.1f));
            var courier=rows.Cast<Transform>().Single(t=>t.name==NodeLabel.Format("Mail 3")).GetComponent<BindingMap>();
            foreach(var face in new[]{courier.Require<Image>("avatar"),page.Get<Image>("detailAvatar")})
            {
                var clip=face.transform.parent.GetComponent<Mask>();
                Assert.That(clip && clip.enabled && clip.GetComponent<Image>().enabled && !clip.showMaskGraphic,Is.True);
                var frame=face.GetComponentInParent<BindingMap>(true).Require<Image>("frame").rectTransform;
                var rect=(RectTransform)clip.transform;
                Assert.That(Vector3.Distance(frame.position,rect.position),Is.LessThan(1f));
                Assert.That(rect.rect.width*rect.lossyScale.x/(frame.rect.width*frame.lossyScale.x),Is.InRange(.86f,.93f));
            }
            var row=rows.Cast<Transform>().Single(t=>t.name==NodeLabel.Format("Mail 2")).GetComponent<BindingMap>();
            var amount=row.Require<GameText>("quantity");
            Assert.That(amount.text,Is.EqualTo("300"));
            Assert.That(amount.rectTransform.anchoredPosition.y,Is.EqualTo(-56f).Within(.1f));
            Assert.That(row.Require<Image>("icon").transform.IsChildOf(row.Require<BindingMap>("rewardItem").transform),Is.True);
            Assert.That(api.writes,Is.Zero);
        }

        // 无参数，返回协程。单独领取重铸材料时保留目录分类、传说底图、图标和实际数量。
        [UnityTest]
        public IEnumerator SingleReforgeMailUsesMaterialIdentity()
        {
            var api = new Replies();
            var rewards = AssetDatabase.LoadAssetAtPath<Home.RookieRewardArt>("Assets/Game/Modules/Home/Res/Attendance/RookieRewardArt.asset");
            var crystal = new MailReward { key="reforge_crystal",icon="reforge_crystal",kind="material",name="星辉熔晶",quantity=200 };
            api.inbox[0].attachments = api.inbox[0].rewards = new[] { crystal };
            using var session = new MailSession(api);
            using var page = new Page(session, binder => binder.ExtraItemIcon = rewards.Icon);
            yield return new WaitForSecondsRealtime(.35f);
            page.Row("0");
            yield return null;
            var top = page.Get<GameObject>("singleReward").GetComponent<BindingMap>();
            Assert.That(top.gameObject.activeInHierarchy, Is.True);
            var tile = top.Require<BindingMap>("item");
            Assert.That(tile.Require<Image>("frame").sprite, Is.SameAs(top.Require<Image>("rewardGrade5").sprite));
            Assert.That(tile.Require<Image>("icon").sprite, Is.SameAs(rewards.Icon(crystal.icon)));
            Assert.That(tile.Require<GameText>("quantity").text, Is.EqualTo("200"));
            Assert.That(top.Require<GameText>("kind").text, Is.EqualTo("重铸材料"));
        }

        // 无参数，返回 IEnumerator。邮件单件回执应复用奖励格并按邮件的物品标识选择底图。
        // 无参数，返回协程。检查大额补偿的分组数字、知识罐图标和领取后奖励展示，验证真实预制不截断。
        [UnityTest]
        public IEnumerator GoldMakeupAndBottleUseFullQuantitiesAndSharedArtwork()
        {
            var api = new Replies();
            var resources = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("Config/Mail/Catalog.json"))["resources"];
            var gold = resources.Single(x => (string)x["key"] == "gold").ToObject<MailReward>();
            var jar = resources.Single(x => (string)x["key"] == "bottle").ToObject<MailReward>();
            gold.quantity = 50000000;
            jar.quantity = 1;
            api.inbox[0].title = "金币副本奖励补发";
            api.inbox[0].attachments = api.inbox[0].rewards = new[]{gold};
            api.inbox[1].title = jar.name;
            api.inbox[1].attachments = api.inbox[1].rewards = new[]{jar};
            using var session = new MailSession(api);
            using var page = new Page(session);
            yield return new WaitForSecondsRealtime(.4f);
            yield return Frame(page.root, "GoldAndBottle", 2348, 1320, "ASTRAL_MAIL_REVIEW_DIR");
            var rows = page.Get<ScrollRect>("scroll").content;
            var row = rows.Cast<Transform>().Single(t => t.name == NodeLabel.Format("Mail 0")).GetComponent<BindingMap>();
            var jarRow = rows.Cast<Transform>().Single(t => t.name == NodeLabel.Format("Mail 1")).GetComponent<BindingMap>();
            var amount = row.Require<GameText>("quantity");
            amount.ForceMeshUpdate();
            Assert.That(amount.text, Is.EqualTo("50,000,000"));
            Assert.That(amount.isTextTruncated, Is.False, "inbox");
            Assert.That(jarRow.Require<Image>("icon").sprite.name, Is.EqualTo("KnowledgeBottle"));
            page.Row("0");
            yield return new WaitForSecondsRealtime(.36f);
            yield return Frame(page.root, "GoldReceipt", 2348, 1320, "ASTRAL_MAIL_REVIEW_DIR");
            var item = page.Get<GameObject>("singleReward").GetComponent<BindingMap>().Require<BindingMap>("item");
            var label = item.Require<GameText>("quantity");
            label.ForceMeshUpdate();
            Assert.That(label.text, Is.EqualTo("50,000,000"));
            Assert.That(label.isTextTruncated, Is.False, "reward");
        }

        [UnityTest]
        public IEnumerator SingleReceiptUsesSharedItemGrade()
        {
            var api=new Replies();
            var items=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("Config/Mail/Catalog.json"))["resources"];
            var medal=items.Single(x=>(string)x["key"]=="mysticMedals").ToObject<MailReward>();
            medal.quantity=50;
            api.inbox[0].attachments=api.inbox[0].rewards=new[]{medal};
            using var session=new MailSession(api);
            using var page=new Page(session);
            yield return new WaitForSecondsRealtime(.35f);
            page.Row("0");
            yield return null;
            var top=page.Get<GameObject>("singleReward").GetComponent<BindingMap>();
            Assert.That(top.gameObject.activeInHierarchy,Is.True);
            var tile=top.Require<BindingMap>("item");
            Assert.That(tile.Require<Image>("frame").sprite,Is.SameAs(top.Require<Image>("rewardGrade4").sprite));
            Assert.That(tile.Require<GameText>("quantity").text,Is.EqualTo("50"));
        }

        [UnityTest]
        public IEnumerator MailTabsMeetTheirDividerAndSingleClaimKeepsTheBulkButtonGreen()
        {
            var api=new Replies();
            using var session=new MailSession(api);
            using var page=new Page(session);
            yield return new WaitForSecondsRealtime(.35f);
            var image=page.Get<Image>("inboxSelected");
            var rect=image.rectTransform;
            var tabs=(RectTransform)rect.parent;
            Assert.That(rect.rect.width/tabs.rect.width,Is.InRange(1.32f,1.38f));
            Assert.That(page.Get<Image>("inboxIcon").color.a,Is.GreaterThan(page.Get<Image>("historyIcon").color.a));
            var bulk=page.Get<GameButton>("claimAll");
            var normal=bulk.image.overrideSprite;
            var shown=new TaskCompletionSource<bool>();
            RewardNoticeBinder.Presentation displayed=null;
            page.binder.PresentReward=(data,token)=>{displayed=data;return shown.Task;};
            page.Row("0");
            yield return null;
            Assert.That(api.writes,Is.EqualTo(1));
            Assert.That(displayed,Is.Not.Null);
            Assert.That(displayed.Items.Length,Is.EqualTo(1));
            Assert.That(displayed.Items[0].Name,Is.EqualTo("行动力"));
            Assert.That(displayed.Items[0].Quantity,Is.EqualTo("100"));
            Assert.That(page.Get<GameObject>("singleReward").activeSelf,Is.False);
            Assert.That(bulk.image.overrideSprite,Is.SameAs(normal));
            page.Click("claimAll");
            Assert.That(page.Get<GameObject>("confirmation").activeSelf,Is.False);
            shown.SetResult(true);
            yield return null;
            page.Click("history");
            yield return null;
            Assert.That(page.Get<Image>("inboxIcon").color.a,Is.LessThan(page.Get<Image>("historyIcon").color.a));
        }

        // 验证当前每日邮件和六项奖励的长按信息。无参数，返回 IEnumerator 逐帧推进邮件操作。
        [UnityTest]
        public IEnumerator DailyQuestParcelShowsSixRewardsAndTheirDetails() => SystemParcel(false);

        [UnityTest]
        public IEnumerator PreviouslyDeliveredDailyQuestParcelStillShowsItsFrozenRewards() => SystemParcel(true);

        [UnityTest]
        public IEnumerator TowerWeeklyParcelContainsBothCurrencies() => SystemParcel(false, weekly:true);

        private IEnumerator SystemParcel(bool previouslyDelivered, bool weekly=false)
        {
            var api=new Replies();
            var letter=api.inbox[0];
            var data=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(weekly
                ? "Config/ArenaTower/WeeklyMail.json" : "Config/Mail/DailyQuest.json"));
            letter.title=(string)data["title"];
            letter.templateId=weekly?"towerWeekly":"dailyQuest";
            letter.presentation="bundle";
            var rewards=weekly?new List<MailReward>():data["rewards"].ToObject<List<MailReward>>();
            if(weekly)
            {
                var silver=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("Config/ArenaTower/Catalog.json"))["ranks"]
                    .Single(rank=>(int)rank["requiredScore"]==1000);
                var items=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("Config/Mail/Catalog.json"))["resources"];
                foreach(var (key,field) in new[] {("skystones","weeklySkystones"),("mysticMedals","weeklyMedals")})
                {
                    var item=items.Single(r=>(string)r["key"]==key).ToObject<MailReward>();
                    item.quantity=(int)silver[field];
                    rewards.Add(item);
                }
            }
            if(previouslyDelivered)
            {
                // 旧投递冻结了当时的七项配置，不能从现行配置拼接。
                rewards=new List<MailReward>
                {
                    new MailReward{key="friendship",name="友情点数",icon="token_friendpoint",quantity=50},
                    new MailReward{key="gold",name="金币",icon="to_gold",quantity=140000},
                    new MailReward{key="skystones",name="天空石",icon="to_crystal",quantity=65},
                    new MailReward{key="bookmarks",name="誓约书签",icon="to_covenant",quantity=1},
                    new MailReward{key="silverTransmitStones",name="银光传承石",icon="token_hero1",quantity=1},
                    new MailReward{key="reputation",name="声誉",icon="token_clan",quantity=80},
                    new MailReward{key="dailyGoldBoost",name="每日成就增益",icon="sp_daily_achieve_1",quantity=1}
                };
            }
            letter.attachments=letter.rewards=rewards.ToArray();
            foreach(var item in letter.rewards)
                item.kind=item.key switch { "bookmarks" or "skystones" or "mysticMedals" or "goldTransmitStones"=>"currency","dailyGoldBoost"=>"buff",_=>"material" };
            using var session=new MailSession(api);
            using var page=new Page(session);
            page.UseSharedRewards();
            yield return new WaitForSecondsRealtime(.35f);
            var row=page.Get<ScrollRect>("scroll").content.Cast<Transform>().Single(t=>
                t.name==NodeLabel.Format("Mail 0")).GetComponent<BindingMap>();
            var caster=page.root.GetComponent<GraphicRaycaster>();
            var held=Press(caster,(RectTransform)row.Require<GameButton>("attachment").transform);
            yield return new WaitForSecondsRealtime(.25f);
            var contents=page.root.GetComponentsInChildren<BindingMap>().Single(x=>x.name.Contains("ItemTooltip"));
            var body=contents.Require<GameText>("tooltipBody");
            body.ForceMeshUpdate();
            Assert.That(body.textInfo.lineCount,Is.EqualTo(weekly?2:previouslyDelivered?7:6));
            Assert.That(body.isTextTruncated,Is.False);
            if(weekly) Assert.That(body.text,Does.Contain("天空石 ×225").And.Contain("神秘奖牌 ×40"));
            else if(previouslyDelivered)Assert.That(body.text,Does.Contain("金币 ×140,000").And.Not.Contain("金光传承石"));
            else Assert.That(body.text,Does.Contain("金币 ×300,000").And.Contain("金光传承石 ×1"));
            if(previouslyDelivered)
                Assert.That(body.text,Does.Contain("声誉 ×80").And.Contain("每日成就增益 ×1"));
            else
                Assert.That(body.text,Does.Not.Contain("声誉").And.Not.Contain("增益"));
            yield return Frame(page.root,weekly?"WeeklyHeld":previouslyDelivered?"daily-quest-old-held":"daily-quest-held",2348,1320,"ASTRAL_MAIL_REVIEW_DIR");
            Release(caster,held);
            Assert.That(api.writes,Is.Zero);
            var end=DateTimeOffset.UtcNow.AddHours(1);
            if(previouslyDelivered) api.boostUntil=end.ToString("O");
            page.Row("0");
            yield return new WaitForSecondsRealtime(.45f);
            var portal=page.root.transform.GetChild(page.root.transform.childCount-1);
            var map=portal.GetComponentInChildren<BindingMap>();
            var grid=map.Require<RectTransform>("grid");
            var scroll=grid.GetComponentInParent<ScrollRect>();
            Assert.That(grid.childCount,Is.EqualTo(letter.rewards.Length));
            yield return Frame(page.root,weekly?"WeeklyClaimed":previouslyDelivered?"old-seven":"daily-quest-claimed",2348,1320,"ASTRAL_MAIL_REVIEW_DIR");
            if(!weekly)CheckCompactGrid(map,letter.rewards.Length);
            caster=portal.GetComponent<GraphicRaycaster>();
            for(int i=0;i<grid.childCount;i++)
            {
                var item=letter.rewards[i];
                if(i==6)
                {
                    scroll.verticalNormalizedPosition=0;
                    yield return null;
                    yield return Frame(page.root,"old-seven-end",2348,1320,"ASTRAL_MAIL_REVIEW_DIR");
                }
                var tile=grid.GetChild(i).GetComponent<BindingMap>();
                var icon=tile.Require<Image>("icon");
                Assert.That(icon.enabled&&icon.sprite,Is.True,item.key);
                var background=tile.Require<Image>("frame").sprite;
                if(item.key=="skystones" || item.key=="bookmarks")
                    Assert.That(background.name,Is.EqualTo("ItembgStuff3"),item.key);
                if(item.key=="mysticMedals")
                    Assert.That(background.name,Is.EqualTo("ItembgStuff4"),item.key);
                if(item.key=="goldTransmitStones")
                    Assert.That(background.name,Is.EqualTo("ItembgStuff5"),item.key);
                Assert.That(tile.Require<GameText>("quantity").text,Is.EqualTo(item.quantity.ToString("N0",System.Globalization.CultureInfo.InvariantCulture)));
                var press=Press(caster,icon.rectTransform);
                yield return new WaitForSecondsRealtime(.25f);
                var tip=portal.GetComponentsInChildren<BindingMap>().Single(x=>x.name.Contains("ItemTooltip"));
                Assert.That(tip.Require<GameText>("tooltipName").text,Is.EqualTo(item.name));
                Assert.That(tip.Require<Image>("tooltipIcon").sprite,Is.SameAs(icon.sprite));
                Assert.That(tip.Require<GameText>("tooltipBody").text,Is.Not.Empty);
                Assert.That(tip.Require<Image>("tooltipItemBackground").sprite,Is.SameAs(background));
                if(weekly) yield return Frame(page.root,"Inspect"+i,2348,1320,"ASTRAL_MAIL_REVIEW_DIR");
                if(item.key=="dailyGoldBoost")
                {
                    Assert.That(tip.Require<GameText>("tooltipBody").text,Does.Contain("10%").And.Contain("1小时"));
                    Assert.That(tip.Require<GameText>("tooltipOwned").text,Does.Contain(end.ToLocalTime().ToString("MM-dd HH:mm",System.Globalization.CultureInfo.InvariantCulture)));
                    yield return Frame(page.root,"daily-quest-boost",2348,1320,"ASTRAL_MAIL_REVIEW_DIR");
                }
                Release(caster,press);
                Assert.That(tip.gameObject.activeSelf,Is.False);
                Assert.That(page.receipt.IsCompleted,Is.False);
            }
            Release(caster,Press(caster,map.Require<GameText>("title").rectTransform));
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(page.receipt.IsCompleted,Is.True);
            page.receipt.GetAwaiter().GetResult();
            Assert.That(api.writes,Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator OrdinaryParcelListsAllFiveItemsAndMatchesInventoryIcons()
        {
            var api=new Replies();
            var letter=api.inbox[0];
            letter.title="活动奖励";
            letter.templateId="event_reward";
            letter.presentation="bundle";
            letter.attachments=letter.rewards=new[]{
                new MailReward{kind="currency",key="mysticMedals",icon="token_ticket_special",name="神秘奖牌",quantity=1500},
                new MailReward{kind="currency",key="galaxyBookmarks",icon="token_ticket_moon",name="银河书签",quantity=5},
                new MailReward{kind="currency",key="bookmarks",icon="to_covenant",name="誓约书签",quantity=15},
                new MailReward{kind="currency",key="leif",icon="token_light",name="生命之叶",quantity=10},
                new MailReward{kind="material",key="gold",icon="to_gold",name="金币",quantity=150000}
            };
            using var session=new MailSession(api);
            using var page=new Page(session);
            page.UseSharedRewards();
            yield return new WaitForSecondsRealtime(.35f);
            var row=page.Get<ScrollRect>("scroll").content.Cast<Transform>().First(t=>
                t.name==NodeLabel.Format("Mail 0")).GetComponent<BindingMap>();
            var caster=page.root.GetComponent<GraphicRaycaster>();
            var origin=(RectTransform)row.Require<GameButton>("attachment").transform;
            Assert.That(row.Require<Image>("icon").sprite,Is.SameAs(page.Get<Image>("art_gm_gift").sprite));
            var press=Press(caster,origin);
            yield return new WaitForSecondsRealtime(.25f);
            var tip=page.root.GetComponentsInChildren<BindingMap>().Single(x=>x.name.Contains("ItemTooltip"));
            var body=tip.Require<GameText>("tooltipBody");
            body.ForceMeshUpdate();
            Assert.That(body.text,Does.Contain("神秘奖牌 ×1,500").And.Contain("金币 ×150,000"));
            Assert.That(body.textInfo.lineCount,Is.EqualTo(5));
            Assert.That(body.isTextTruncated,Is.False);
            yield return Frame(page.root,"ordinary-bundle-held",2348,1320,"ASTRAL_MAIL_REVIEW_DIR");
            yield return null;
            Release(caster,press);
            Release(caster,Press(caster,origin));
            yield return new WaitForSecondsRealtime(.25f);
            page.Click("detailAttachment");
            yield return new WaitForSecondsRealtime(.25f);
            var clicked=page.Get<GameText>("tooltipBody");
            clicked.ForceMeshUpdate();
            Assert.That(clicked.textInfo.lineCount,Is.EqualTo(5));
            Assert.That(clicked.isTextTruncated,Is.False);
            page.Click("tooltipClose");
            page.Click("detailClose");
            Assert.That(api.writes,Is.Zero);
            page.Row("0");
            yield return new WaitForSecondsRealtime(.45f);
            var portal=page.root.transform.GetChild(page.root.transform.childCount-1);
            Assert.That(portal.GetComponent<Canvas>().sortingOrder,Is.GreaterThan(page.root.GetComponent<Canvas>().sortingOrder));
            var map=portal.GetComponentInChildren<BindingMap>();
            var grid=map.Require<RectTransform>("grid");
            Assert.That(grid.childCount,Is.EqualTo(5));
            foreach(Transform item in grid)Assert.That(item.GetComponent<BindingMap>().Require<Image>("icon").enabled);
            Assert.That(grid.GetChild(0).GetComponent<BindingMap>().Require<Image>("icon").sprite,Is.SameAs(page.Get<Image>("art_to_mystic").sprite));
            Assert.That(grid.GetChild(1).GetComponent<BindingMap>().Require<Image>("icon").sprite,Is.SameAs(page.Get<Image>("art_to_galaxy").sprite));
            yield return Frame(page.root,"ordinary-bundle-receipt",2348,1320,"ASTRAL_MAIL_REVIEW_DIR");
            yield return null;
            caster=portal.GetComponent<GraphicRaycaster>();
            var first=grid.GetChild(0).GetComponent<BindingMap>().Require<Image>("icon");
            var tap=Press(caster,first.rectTransform);
            Assert.That(tap.pointerPress,Is.SameAs(first.gameObject));
            Assert.That(tap.pointerClick,Is.SameAs(map.Require<GameButton>("gridDismiss").gameObject));
            Release(caster,tap);
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(page.receipt.IsCompleted,Is.True);
            page.receipt.GetAwaiter().GetResult();
            Assert.That(api.writes,Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ClaimedBundleKeepsTheSharedRewardOpenWhileInspectingEachItem()
        {
            var api=new Replies();
            var letter=api.inbox[0];
            letter.presentation="bundle";
            letter.templateId="shopPack";
            var pack=Newtonsoft.Json.JsonConvert.DeserializeObject<Shop.ShopOfferDto[]>(
                File.ReadAllText("Config/Shop/Packs.json")).Single(p=>p.id=="packs.rank10.free");
            var labels=SummonClarityTests.Chinese();
            letter.title=pack.name;
            letter.attachments=letter.rewards=new[]{new Shop.ShopRewardDto{id=pack.material,quantity=pack.quantity}}
                .Concat(pack.extraRewards).Select(r=>new MailReward{kind="material",key=r.id,quantity=r.quantity,
                    name=labels.Resolve("shop.rewardName."+r.id),icon=r.id switch
                    {
                        "ma_m8021"=>"icon_ma_m8021","heroTicket45"=>"sp_herobox_3",_=>r.id
                    }}).ToArray();
            letter.body=string.Join("\n",letter.attachments.Select(item=>item.name+" ×"+item.quantity));
            using var session=new MailSession(api);
            using var page=new Page(session);
            page.UseSharedRewards();
            page.Row("0");
            yield return new WaitForSecondsRealtime(.32f);
            Assert.That(api.writes,Is.Zero);
            var mailCaster=page.root.GetComponent<GraphicRaycaster>();
            var attachment=page.Get<GameButton>("detailAttachment");
            var held=Press(mailCaster,(RectTransform)attachment.transform);
            Assert.That(held.pointerPress,Is.EqualTo(attachment.gameObject));
            yield return new WaitForSecondsRealtime(.2f);
            var contents=page.root.GetComponentsInChildren<BindingMap>().Single(x=>x.name.Contains("ItemTooltip"));
            Assert.That(contents.Require<GameText>("tooltipBody").text,Is.EqualTo(letter.body));
            Assert.That(contents.Require<GameText>("tooltipBody").isTextTruncated,Is.False);
            yield return Frame(page.root,"shop-pack-detail-held",2348,1320,"ASTRAL_MAIL_REVIEW_DIR");
            yield return null;
            Release(mailCaster,held);
            Assert.That(page.Get<GameObject>("detail").activeInHierarchy,Is.True);
            page.Click("detailClaim");
            yield return new WaitForSecondsRealtime(.42f);
            var opened=page.receipt;
            Assert.That(opened,Is.Not.Null);
            if(opened.IsCompleted)opened.GetAwaiter().GetResult();
            var portal=page.root.transform.GetChild(page.root.transform.childCount-1);
            var map=portal.GetComponentInChildren<BindingMap>();
            var caster=portal.GetComponent<GraphicRaycaster>();
            var grid=map.Require<RectTransform>("grid");
            Assert.That(grid.childCount,Is.EqualTo(letter.rewards.Length));
            yield return Frame(page.root,"shop-pack-receipt",2348,1320,"ASTRAL_MAIL_REVIEW_DIR");
            yield return null;
            for(int i=0;i<letter.rewards.Length;i++)
            {
                var row=grid.GetChild(i).GetComponent<BindingMap>();
                var icon=row.Require<Image>("icon");
                var press=icon.GetComponent<GameLongPress>();
                var pointer=i==0 ? Press(caster,icon.rectTransform,-1)
                    : Press(caster,row.Require<GameText>("quantity").rectTransform,2,.5f,.12f);
                Assert.That(pointer.pointerPress,Is.EqualTo(press.gameObject),"Both the icon and the bottom of the amount belong to this item.");
                yield return new WaitForSecondsRealtime(.2f);
                var tip=portal.GetComponentsInChildren<BindingMap>().Single(x=>x.name.Contains("ItemTooltip"));
                Assert.That(tip.Require<GameText>("tooltipName").text,Is.EqualTo(letter.rewards[i].name));
                Assert.That(tip.Require<GameText>("tooltipBody").text,Is.Not.Empty);
                Assert.That(tip.Require<GameText>("tooltipBody").isTextTruncated,Is.False);
                Assert.That(icon.sprite,Is.Not.Null);
                Assert.That(tip.Require<Image>("tooltipIcon").sprite,Is.SameAs(press.GetComponent<Image>().sprite));
                Assert.That(tip.GetComponentsInChildren<Graphic>().Any(g=>g.raycastTarget),Is.False);
                Assert.That(ExecuteEvents.GetEventHandler<IPointerDownHandler>(Hit(caster,pointer)),Is.EqualTo(press.gameObject));
                yield return Frame(page.root,"shop-pack-held-"+i,2348,1320,"ASTRAL_MAIL_REVIEW_DIR");
                yield return null;
                Release(caster,pointer);
                Assert.That(tip.gameObject.activeSelf,Is.False);
                Assert.That(pointer.eligibleForClick,Is.False);
                Assert.That(opened.IsCompleted,Is.False);
            }
            var title=Press(caster,map.Require<GameText>("title").rectTransform);
            Assert.That(title.pointerClick,Is.EqualTo(map.Require<GameButton>("dismiss").gameObject));
            Release(caster,title);
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(opened.IsCompleted,Is.True);
            opened.GetAwaiter().GetResult();
            Assert.That(api.writes,Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ClaimReceiptKeepsRemainingButtonsAtOriginalBrightness()
        {
            var api = new Replies();
            using var session = new MailSession(api);
            using var page = new Page(session);
            var closed = new TaskCompletionSource<bool>();
            page.binder.PresentReward = (_,__) => closed.Task;
            page.Row("0");
            try
            {
                yield return null;
                var row = page.Get<ScrollRect>("scroll").content.Cast<Transform>()
                    .First(t => t.gameObject.activeSelf && t.name == NodeLabel.Format("Mail 1")).GetComponent<BindingMap>();
                var action = row.Require<GameButton>("action");
                var label = row.Require<GameText>("actionLabel");
                Assert.That(label.text, Is.EqualTo("领取"));
                Assert.That(action.interactable, Is.False);
                foreach (var part in label.GetComponentsInChildren<Graphic>())
                    Assert.That(part.canvasRenderer.GetColor().r, Is.EqualTo(1).Within(.01f), part.name);
                closed.SetResult(true);
                yield return null;
                Assert.That(action.interactable, Is.True);
                foreach (var part in label.GetComponentsInChildren<Graphic>())
                    Assert.That(part.canvasRenderer.GetColor().r, Is.EqualTo(1).Within(.01f), part.name);
            }
            finally { closed.TrySetResult(true); }
        }

        [UnityTest]
        public IEnumerator SingleBulkAndGmClaimShareAReceiptThatDismissesFromBlankSpace()
        {
            var api=new Replies();
            using var session=new MailSession(api);
            using var page=new Page(session);
            page.UseSharedRewards();
            foreach(string kind in new[]{"single","bulk","gm"})
            {
                int writes=api.writes;
                page.receipt=null;
                if(kind=="single")page.Row("0");
                else if(kind=="bulk"){page.Click("claimAll");page.Click("confirmOk");}
                else
                {
                    page.Row("3");
                    yield return new WaitForSecondsRealtime(.32f);
                    page.Click("detailClaim");
                    yield return new WaitForSecondsRealtime(.35f);
                    Assert.That(page.Get<GameObject>("rewardCoverCard").activeInHierarchy,Is.True);
                    Assert.That(page.receipt,Is.Null);
                    page.Click("rewardClose");
                }
                yield return new WaitForSecondsRealtime(.42f);
                Assert.That(page.receipt,Is.Not.Null,kind);
                if(page.receipt.IsCompleted)page.receipt.GetAwaiter().GetResult();
                var portal=page.root.transform.GetChild(page.root.transform.childCount-1);
                var map=portal.GetComponentInChildren<BindingMap>();
                var grid=map.Require<RectTransform>("grid");
                Assert.That(grid.childCount,Is.EqualTo(kind=="gm"?3:1));
                var caster=portal.GetComponent<GraphicRaycaster>();
                foreach(Transform child in grid)
                {
                    var icon=child.GetComponent<BindingMap>().Require<Image>("icon");
                    var press=Press(caster,icon.rectTransform);
                    Assert.That(press.pointerPress,Is.EqualTo(icon.gameObject));
                    yield return new WaitForSecondsRealtime(.2f);
                    var tip=portal.GetComponentsInChildren<BindingMap>().Single(x=>x.name.Contains("ItemTooltip"));
                    Assert.That(tip.Require<Image>("tooltipIcon").sprite,Is.SameAs(icon.sprite));
                    Assert.That(tip.Require<GameText>("tooltipName").text,Is.Not.Empty);
                    Assert.That(tip.Require<GameText>("tooltipBody").text,Is.Not.Empty,kind);
                    Assert.That(tip.Require<GameText>("tooltipBody").isTextTruncated,Is.False,kind);
                    Release(caster,press);
                    Assert.That(press.eligibleForClick,Is.False);
                    Assert.That(tip.gameObject.activeSelf,Is.False);
                    Assert.That(page.receipt.IsCompleted,Is.False);
                }
                yield return Frame(page.root,kind+"-receipt",2348,1320,"ASTRAL_MAIL_REVIEW_DIR");
                yield return null;
                var blank=kind=="bulk"?Press(caster,(RectTransform)map.Require<GameObject>("gridRoot").transform,1,.08f,.5f)
                    : Press(caster,(RectTransform)map.transform,1,.08f,.92f);
                Assert.That(blank.pointerClick,Is.SameAs(map.Require<GameButton>(kind=="bulk"?"gridDismiss":"dismiss").gameObject));
                Release(caster,blank);
                yield return new WaitForSecondsRealtime(.45f);
                Assert.That(page.receipt.IsCompleted,Is.True);
                page.receipt.GetAwaiter().GetResult();
                Assert.That(api.writes,Is.EqualTo(writes+1));
            }
        }

        [UnityTest]
        public IEnumerator LetterListArrivesFromAboveWithoutMovingItsScrollContent()
        {
            using var session = new MailSession(new Replies());
            using var page = new Page(session);
            var scroll = page.Get<ScrollRect>("scroll");
            var area = scroll.viewport;
            var start = area.anchoredPosition;
            var input = area.GetComponent<CanvasGroup>();
            Assert.That(input && !input.blocksRaycasts, Is.True, "A moving viewport must not turn a held pointer into a drag.");
            yield return new WaitForSecondsRealtime(.38f);
            var resting = area.anchoredPosition;
            Assert.That(input.blocksRaycasts, Is.True);
            Assert.That(start.y, Is.GreaterThan(resting.y + 1f));
            Assert.That(start.x, Is.EqualTo(resting.x).Within(.01f));
            Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(1f).Within(.01f));
            page.Click("history");
            Assert.That(area.anchoredPosition, Is.EqualTo(resting), "Refreshing the list must not replay page entry.");
        }

        [UnityTest,Timeout(60000)]
        public IEnumerator SortNoticeExpiresAndReplacementGetsItsOwnLifetime()
        {
            var api=new Replies();using var session=new MailSession(api);using var page=new Page(session);
            yield return new WaitForSecondsRealtime(.25f);
            page.Click("sort");Assert.That(page.Get<GameObject>("messageChrome").activeSelf,Is.True);
            yield return Frame(page.root,"notice-visible",1920,1080);
            yield return new WaitForSecondsRealtime(1.2f);
            page.Click("sort");
            yield return new WaitForSecondsRealtime(1.1f);
            Assert.That(page.Get<GameObject>("messageChrome").activeSelf,Is.True,"新消息不能被上一条的计时器关闭");
            yield return new WaitForSecondsRealtime(1.1f);
            Assert.That(page.Get<GameObject>("messageChrome").activeSelf,Is.False,"提示应在两秒后自动关闭");
            yield return Frame(page.root,"notice-dismissed",1920,1080);
        }
        [UnityTest,Timeout(60000)]
        public IEnumerator LateDetailReplyCannotReopenAfterSwitchingTabs()
        {
            var api=new Replies{readGate=new TaskCompletionSource<MailLetter>()};using var session=new MailSession(api);using var page=new Page(session);
            page.Row("3");page.Click("history");api.readGate.SetResult(api.inbox.First(m=>m.deliveryId=="3"));yield return null;
            Assert.That(page.Get<GameObject>("detail").activeSelf,Is.False,"离开页签后旧Read不得重开正文");
        }
        [UnityTest,Timeout(60000)]
        public IEnumerator MixedFiveMailCancelBulkGmGiftEnergyEmptyAndHistory()
        {
            var api=new Replies();using var session=new MailSession(api);using var page=new Page(session);
            yield return new WaitForSecondsRealtime(.25f);yield return Frame(page.root,"inbox5",1920,1080);
            yield return Frame(page.root,"inbox5-4k",3840,2160);yield return Frame(page.root,"inbox5-narrow",1280,960);
            page.Click("claimAll");Assert.That(page.Get<GameObject>("confirmation").activeSelf,Is.True);yield return new WaitForSecondsRealtime(.20f);yield return Frame(page.root,"bulk-confirm",1920,1080);
            yield return Frame(page.root,"bulk-confirm-4k",3840,2160);yield return Frame(page.root,"bulk-confirm-narrow",1280,960);
            page.Click("confirmCancel");Assert.That(api.writes,Is.Zero);Assert.That(session.Summary.effectiveCount,Is.EqualTo(5));
            page.Click("claimAll");page.Click("confirmOk");yield return null;Assert.That(session.Summary.effectiveCount,Is.EqualTo(2));Assert.That(api.writes,Is.EqualTo(1));
            yield return new WaitForSecondsRealtime(.20f);yield return Frame(page.root,"bulk-result2",1920,1080);page.Click("rewardClose");
            page.Click("claimAll");page.Click("confirmOk");yield return null;Assert.That(session.Summary.effectiveCount,Is.EqualTo(2));Assert.That(page.Get<GameText>("message").text,Is.EqualTo(MailLabels.Text("noEligible")));
            page.Row("3");yield return new WaitForSecondsRealtime(.20f);Assert.That(session.Summary.effectiveCount,Is.EqualTo(2));Assert.That(page.Get<GameText>("detailBody").richText,Is.False);yield return Frame(page.root,"gm-detail2",1920,1080);
            page.Click("detailAttachment");yield return new WaitForSecondsRealtime(.20f);Assert.That(page.Get<GameObject>("detail").activeSelf,Is.True);Assert.That(page.Get<GameObject>("tooltip").activeSelf,Is.True);yield return Frame(page.root,"gm-attachment-retains-detail",1920,1080);page.Click("tooltipClose");
            page.Click("detailClaim");yield return new WaitForSecondsRealtime(.20f);Assert.That(session.Summary.effectiveCount,Is.EqualTo(1));Assert.That(api.writes,Is.EqualTo(2));yield return Frame(page.root,"gm-gift-cover",1920,1080);
            page.Click("rewardClose");Assert.That(page.Get<GameObject>("reward").activeSelf,Is.True);Assert.That(api.writes,Is.EqualTo(2),"封面点击不得二次发奖");yield return Frame(page.root,"gm-gift-items",1920,1080);var quantity=page.Get<GameText>("rewardQuantity0");quantity.ForceMeshUpdate();Assert.That(quantity.textInfo.characterCount,Is.GreaterThan(0));Assert.That(quantity.textInfo.characterInfo[0].isVisible,Is.True,"两阶段奖励2/5/5数量必须实际绘出");page.Click("rewardClose");
            page.Row("4");yield return new WaitForSecondsRealtime(.20f);page.Click("detailClaim");yield return null;Assert.That(session.Summary.effectiveCount,Is.Zero);Assert.That(page.Get<GameButton>("claimAll").interactable,Is.False);yield return Sequence(page.root,"single-bluebar");yield return Frame(page.root,"energy-empty0",1920,1080);
            page.Click("history");yield return null;Assert.That(api.history.Count,Is.EqualTo(5));page.Row("3");yield return new WaitForSecondsRealtime(.20f);page.Click("detailClaim");Assert.That(api.writes,Is.EqualTo(3));Assert.That(page.Get<GameText>("message").text,Is.EqualTo(MailLabels.Text("already")));yield return Frame(page.root,"history-gm-replay",1920,1080);
        }
        private static Replies SixRewards() => new Replies{bulkRewards=new[]{
                new MailReward{icon="charm_artifact_2",quantity=3},new MailReward{icon="to_covenant",quantity=5},
                new MailReward{icon="to_stamina",quantity=2},new MailReward{icon="charm_artifact_3",quantity=10},
                new MailReward{icon="to_crystal",quantity=20},new MailReward{icon="to_gold",quantity=100000}}};

        [UnityTest]
        public IEnumerator SharedBulkReceiptFitsTwoRowsBetweenRules()
        {
            var api=SixRewards();
            using var session=new MailSession(api);
            using var page=new Page(session);
            page.UseSharedRewards();
            yield return new WaitForSecondsRealtime(.35f);
            page.Click("claimAll");
            page.Click("confirmOk");
            yield return new WaitForSecondsRealtime(.45f);
            var portal=page.root.transform.GetChild(page.root.transform.childCount-1);
            var map=portal.GetComponentInChildren<BindingMap>();
            yield return Frame(page.root,"bulk-six",2464,1200,"ASTRAL_MAIL_REVIEW_DIR");
            CheckCompactGrid(map,6);
            Assert.That(api.writes,Is.EqualTo(1));
        }

        // 177.4 s, six items in a 2464 x 1200 viewport. Measure in 1080-high canvas units.
        private static void CheckCompactGrid(BindingMap map,int count)
        {
            var banner=map.Require<Image>("banner").rectTransform;
            var grid=map.Require<RectTransform>("grid");
            var viewport=grid.GetComponentInParent<ScrollRect>().viewport;
            Assert.That(grid.childCount,Is.EqualTo(count));
            // The original frame starts at 119 and ends at 593 on a 720-high canvas.
            Assert.That(banner.rect.height,Is.EqualTo(474*1.5f).Within(1));
            Assert.That(banner.anchoredPosition.y,Is.EqualTo(6).Within(1));
            Assert.That(grid.rect.height-viewport.rect.height,Is.EqualTo(count>6?150:0).Within(1));
            if(count>6)
            {
                var next=grid.GetChild(6).GetComponent<BindingMap>().Require<Image>("frame").rectTransform;
                float top=viewport.InverseTransformPoint(next.position).y+next.rect.height*42/96;
                Assert.That(top,Is.LessThanOrEqualTo(viewport.rect.yMin),"The next face should not bleed into the lower margin.");
            }
            for(int i=0;i<Math.Min(count,6);i++)
            {
                var tile=grid.GetChild(i).GetComponent<BindingMap>();
                var frame=tile.Require<Image>("frame").rectTransform;
                var center=banner.InverseTransformPoint(frame.position);
                Assert.That(center.x,Is.EqualTo((i%3-1)*157.5f-1.7f).Within(1));
                Assert.That(center.y+banner.anchoredPosition.y,Is.EqualTo(51-i/3*150).Within(2));
                Assert.That(frame.rect.width*84/96,Is.EqualTo(127).Within(1));
                var amount=tile.Require<GameText>("quantity");
                amount.ForceMeshUpdate();
                Assert.That(amount.isTextTruncated,Is.False);
                Assert.That(amount.preferredWidth,Is.LessThanOrEqualTo(129));
                var bottom=viewport.InverseTransformPoint(amount.transform.TransformPoint(amount.rectTransform.rect.min)).y;
                Assert.That(bottom,Is.GreaterThanOrEqualTo(viewport.rect.yMin));
            }
        }

        [UnityTest,Timeout(40000)]
        public IEnumerator CaptureCurrentMailWalletAndSixRewardSourceLayoutWithoutRealServiceWrites()
        {
            var api=SixRewards();
            using var session=new MailSession(api);using var page=new Page(session);
            const string environment="ASTRAL_MAIL_FOLLOW_CAPTURE";
            string folder=Environment.GetEnvironmentVariable(environment);
            yield return new WaitForSecondsRealtime(.3f);
            Assert.That(page.Get<GameText>("flags").text,Does.Contain("70"));
            yield return Frame(page.root,"05-mail-flags70",2464,1200,environment);
            api.flags=3;api.flagCap=7;api.version++;
            typeof(MailWindowBinder).GetMethod("OnSummary",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
                .Invoke(page.binder,new object[]{api.Summary()});
            Assert.That(page.Get<GameText>("flags").text,Does.Contain("/7"));
            yield return Frame(page.root,"06-mail-flags3",2464,1200,environment);
            page.Click("claimAll");page.Click("confirmOk");yield return new WaitForSecondsRealtime(.4f);
            Assert.That(api.writes,Is.EqualTo(1),"This is one in-memory fixture receipt, not a real backend claim.");
            var rows=Enumerable.Range(0,6).Select(i=>(RectTransform)page.Get<GameObject>("rewardTile"+i).transform).ToArray();
            Assert.That(rows.Select(row=>row.anchoredPosition.x).Distinct().Count(),Is.EqualTo(3));
            Assert.That(rows.Select(row=>row.anchoredPosition.y).Distinct().Count(),Is.EqualTo(2));
            yield return Frame(page.root,"07-mail-six-rewards",2464,1200,environment);
            if(!string.IsNullOrEmpty(folder))global::System.IO.File.WriteAllText(Path.Combine(folder,"MailCaptureReceipt.json"),
                "{\"fixture\":\"in-memory actual MailWindow prefab and Binder\",\"realServiceWrites\":0,\"flagsBefore\":70,\"flagsAfter\":3,\"flagCapAfter\":7,\"rewards\":6,\"columns\":3,\"rows\":2}");
        }

        private static IEnumerator Sequence(GameObject root,string name)
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_MAIL_CAPTURE_DIR");if(string.IsNullOrEmpty(folder))yield break;
            int oldRate=Time.captureFramerate;float started=Time.unscaledTime;var times=new System.Text.StringBuilder("frame,elapsedSeconds\n");Time.captureFramerate=30;
            try{for(int i=0;i<70;i++){times.Append(i).Append(',').Append((Time.unscaledTime-started).ToString("R",System.Globalization.CultureInfo.InvariantCulture)).Append('\n');yield return Frame(root,name+"-"+i.ToString("D3"),960,540);}}
            finally{Time.captureFramerate=oldRate;File.WriteAllText(Path.Combine(folder,name+"-times.csv"),times.ToString());}
        }
        internal static IEnumerator Frame(GameObject root,string name,int width,int height,string captureDirectoryVariable="ASTRAL_MAIL_CAPTURE_DIR")
        {
            string folder=Environment.GetEnvironmentVariable(captureDirectoryVariable);if(string.IsNullOrEmpty(folder))yield break;Directory.CreateDirectory(folder);
            var canvas=root.GetComponent<Canvas>();var camera=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Mail capture camera"),typeof(Camera)).GetComponent<Camera>();var target=RenderTexture.GetTemporary(width,height,24);var previous=RenderTexture.active;var frame=new Texture2D(width,height,TextureFormat.RGB24,false);
            try{camera.targetTexture=target;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;Canvas.ForceUpdateCanvases();yield return null;camera.Render();RenderTexture.active=target;frame.ReadPixels(new Rect(0,0,width,height),0,0);frame.Apply();File.WriteAllBytes(Path.Combine(folder,name+".png"),frame.EncodeToPNG());}
            finally{canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.worldCamera=null;RenderTexture.active=previous;RenderTexture.ReleaseTemporary(target);Object.Destroy(frame);Object.Destroy(camera.gameObject);}
        }
    }
}
#endif
