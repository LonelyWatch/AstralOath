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
            public int writes; public long version=1,flags=70,flagCap=5;public MailReward[] bulkRewards;public TaskCompletionSource<MailLetter> readGate;
            public Replies()
            {
                for(int i=0;i<5;i++)
                {
                    bool gm=i>=3;bool gift=i==3;
                    var reward=new MailReward{kind=gift?"bundle":"energy",key=gift?"gm_gift":"energy",name=gift?"邮件礼物箱":"行动力",icon=gift?"gm_gift":"to_stamina",quantity=gift?1:i==4?50:100};
                    inbox.Add(new MailLetter{deliveryId=i.ToString(),letterType=gm?"gm":"standard",senderName=gm?"GM亚卡":"送货员梅露铃",senderIcon=gm?"npc1010_s":"npc1004_s",title=gift?"继承者，特别的礼物到啦":"继承者！午餐时间的礼物到啦",body="亲爱的继承者，请查收随信送来的礼物。\n<color=red>这是纯文本，不解释为标签。</color>",expiresAt=DateTimeOffset.UtcNow.AddDays(6).ToString("O"),deliveredAt=DateTimeOffset.UtcNow.ToString("O"),outcome="active",bulkEligible=!gm,attachments=new[]{reward},rewards=new[]{reward},presentation=gift?"gmGift":"item",cover=gift?"gm_gift":""});
                }
            }
            public MailSummary Summary()=>new MailSummary{version=version,effectiveCount=inbox.Count,capacity=100,serverUtc=DateTimeOffset.UtcNow.ToString("O"),energy=new MailEnergy{balance=2000+(5-inbox.Count)*50,naturalCap=360,revision=version},balances=new MailBalances{revision=version,flags=flags,flagCap=flagCap,gold=148608996,crystals=9098}};
            public Task<MailSummary> SummaryAsync(CancellationToken token)=>Task.FromResult(Summary());
            public Task<MailPage> ListAsync(bool h,string c,CancellationToken token)=>Task.FromResult(new MailPage{items=(h?history:inbox).ToArray(),summary=Summary()});
            public Task<MailLetter> ReadAsync(string id,CancellationToken token)=>readGate?.Task??Task.FromResult(inbox.Concat(history).First(m=>m.deliveryId==id));
            public Task<MailClaimReceipt> ClaimAsync(MailClaimRequest r,CancellationToken token)
            {
                writes++;var mail=inbox.First(m=>m.deliveryId==r.deliveryId);inbox.Remove(mail);mail.outcome="claimed";mail.historyAt=DateTimeOffset.UtcNow.ToString("O");history.Insert(0,mail);version++;
                var rewards=mail.presentation=="gmGift"?new[]{new MailReward{name="传说神器强化石",icon="charm_artifact_3",quantity=2},new MailReward{name="誓约书签",icon="to_covenant",quantity=5},new MailReward{name="上级神器强化石",icon="charm_artifact_2",quantity=5}}:mail.rewards;
                return Task.FromResult(new MailClaimReceipt{requestId=r.requestId,claimed=new[]{r.deliveryId},rewards=rewards,summary=Summary(),presentation=mail.presentation,cover=mail.cover});
            }
            public Task<MailClaimReceipt> ClaimAllAsync(MailClaimAllRequest r,CancellationToken token)
            {
                if(!inbox.Any(m=>r.deliveryIds.Contains(m.deliveryId)&&m.bulkEligible))return Task.FromException<MailClaimReceipt>(new MailRequestException(System.Net.HttpStatusCode.Conflict,"no_eligible_mail"));
                writes++;var selected=inbox.Where(m=>r.deliveryIds.Contains(m.deliveryId)&&m.bulkEligible).ToArray();
                foreach(var m in selected){inbox.Remove(m);m.outcome="claimed";m.historyAt=DateTimeOffset.UtcNow.ToString("O");history.Insert(0,m);}version++;
                return Task.FromResult(new MailClaimReceipt{requestId=r.requestId,claimed=selected.Select(m=>m.deliveryId).ToArray(),rewards=bulkRewards??new[]{new MailReward{name="行动力",icon="to_stamina",quantity=300}},summary=Summary(),presentation="bundle"});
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
            public Page(MailSession session)
            {
                root=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Controlled Mail presentation"),typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;root.GetComponent<Canvas>().sortingOrder=1000;
                var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
                var registry=new UIViewRegistry();registry.Register<MailWindow>();view=registry.CreateAsync<MailWindow>(new Assets(),root.transform,scope).GetAwaiter().GetResult();
                binder=new MailWindowBinder(view,scope,null,session,()=>{},(_,__)=>Task.CompletedTask);binder.InitializeAsync(scope.Token).GetAwaiter().GetResult();
            }
            public T Get<T>(string key)where T:Object=>view.Map.Require<T>(key);
            public void Click(string key){var b=Get<GameButton>(key);Assert.That(b.interactable&&b.gameObject.activeInHierarchy,Is.True,key);b.onClick.Invoke();}
            public void Row(string id){var child=Get<ScrollRect>("scroll").content.Cast<Transform>().First(t=>t.name==global::AstralOath.Client.Core.NodeLabel.Format("Mail "+id));child.GetComponent<BindingMap>().Require<GameButton>("action").onClick.Invoke();}
            public void Dispose(){scope.Dispose();Object.Destroy(root);}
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
            var pointer=new UnityEngine.EventSystems.PointerEventData(null){pointerId=1,eligibleForClick=true};
            hold.OnPointerDown(pointer);
            yield return new WaitForSecondsRealtime(.2f);
            var tip=page.root.GetComponentsInChildren<BindingMap>().Single(x=>x.name.Contains("ItemTooltip"));
            Assert.That(tip.Require<GameText>("tooltipBody").text,Does.Contain("5★英雄自选箱").And.Contain("生命之叶").And.Contain("史诗书签").And.Contain("20"));
            Assert.That(tip.Require<GameText>("tooltipBody").isTextTruncated,Is.False);
            Assert.That(tip.GetComponentsInChildren<Graphic>().Any(g=>g.raycastTarget),Is.False);
            hold.OnPointerUp(pointer);
            Assert.That(pointer.eligibleForClick,Is.False);
            Assert.That(tip.gameObject.activeSelf,Is.False);
            row.Require<GameButton>("attachment").onClick.Invoke();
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

        [UnityTest]
        public IEnumerator ClaimedBundleKeepsTheSharedRewardOpenWhileInspectingEachItem()
        {
            var api=new Replies();
            var letter=api.inbox[0];
            letter.presentation="bundle";
            letter.attachments=letter.rewards=new[]{
                letter.rewards[0],
                new MailReward{kind="currency",key="bookmarks",name="誓约书签",icon="to_covenant",quantity=5}
            };
            using var session=new MailSession(api);
            using var page=new Page(session);
            var registry=new UIViewRegistry();
            registry.Register<RewardNotice>();
            const BindingFlags members=BindingFlags.Instance|BindingFlags.NonPublic;
            var navigation=typeof(FoundationDemo.StartupNavigation);
            var host=System.Runtime.Serialization.FormatterServices.GetUninitializedObject(navigation);
            navigation.GetField("views",members).SetValue(host,registry);
            navigation.GetField("assets",members).SetValue(host,new Assets());
            navigation.GetField("parent",members).SetValue(host,page.root.transform);
            Task opened=null;
            page.binder.PresentReward=(data,token)=>opened=(Task)navigation.GetMethod("ShowTransferReward",members)
                .Invoke(host,new object[]{data,token});
            page.Row("0");
            yield return new WaitForSecondsRealtime(.42f);
            Assert.That(opened,Is.Not.Null);
            if(opened.IsCompleted)opened.GetAwaiter().GetResult();
            var portal=page.root.transform.GetChild(page.root.transform.childCount-1);
            var map=portal.GetComponentInChildren<BindingMap>();
            var grid=map.Require<RectTransform>("grid");
            Assert.That(grid.childCount,Is.EqualTo(2));
            for(int i=0;i<2;i++)
            {
                var press=grid.GetChild(i).GetComponentInChildren<GameLongPress>();
                var pointer=new UnityEngine.EventSystems.PointerEventData(null){pointerId=i,eligibleForClick=true};
                press.OnPointerDown(pointer);
                yield return new WaitForSecondsRealtime(.2f);
                var tip=portal.GetComponentsInChildren<BindingMap>().Single(x=>x.name.Contains("ItemTooltip"));
                Assert.That(tip.Require<GameText>("tooltipName").text,Is.EqualTo(letter.rewards[i].name));
                Assert.That(tip.Require<Image>("tooltipIcon").sprite,Is.SameAs(press.GetComponent<Image>().sprite));
                Assert.That(tip.GetComponentsInChildren<Graphic>().Any(g=>g.raycastTarget),Is.False);
                press.OnPointerUp(pointer);
                Assert.That(tip.gameObject.activeSelf,Is.False);
                Assert.That(pointer.eligibleForClick,Is.False);
                Assert.That(opened.IsCompleted,Is.False);
            }
            map.Require<GameButton>("dismiss").onClick.Invoke();
            yield return new WaitForSecondsRealtime(.45f);
            Assert.That(opened.IsCompleted,Is.True);
            opened.GetAwaiter().GetResult();
            Assert.That(api.writes,Is.EqualTo(1));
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
        [UnityTest,Timeout(40000)]
        public IEnumerator CaptureCurrentMailWalletAndSixRewardSourceLayoutWithoutRealServiceWrites()
        {
            var api=new Replies{bulkRewards=new[]{
                new MailReward{icon="charm_artifact_2",quantity=3},new MailReward{icon="to_covenant",quantity=5},
                new MailReward{icon="to_stamina",quantity=2},new MailReward{icon="charm_artifact_3",quantity=10},
                new MailReward{icon="to_crystal",quantity=20},new MailReward{icon="to_gold",quantity=100000}}};
            using var session=new MailSession(api);using var page=new Page(session);
            var repository=new DirectoryInfo(Application.dataPath);
            while(repository!=null&&!global::System.IO.Directory.Exists(Path.Combine(repository.FullName,".git"))&&!global::System.IO.File.Exists(Path.Combine(repository.FullName,".git")))repository=repository.Parent;
            Assert.That(repository,Is.Not.Null);
            string folder=Path.Combine(repository.FullName,".artifacts/entry-filter-review/MailBagAfter");
            const string environment="ASTRAL_MAIL_FOLLOW_CAPTURE";
            string prior=Environment.GetEnvironmentVariable(environment);Environment.SetEnvironmentVariable(environment,folder);
            try
            {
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
                global::System.IO.File.WriteAllText(Path.Combine(folder,"MailCaptureReceipt.json"),
                    "{\"fixture\":\"in-memory actual MailWindow prefab and Binder\",\"realServiceWrites\":0,\"flagsBefore\":70,\"flagsAfter\":3,\"flagCapAfter\":7,\"rewards\":6,\"columns\":3,\"rows\":2}");
            }
            finally{Environment.SetEnvironmentVariable(environment,prior);}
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
