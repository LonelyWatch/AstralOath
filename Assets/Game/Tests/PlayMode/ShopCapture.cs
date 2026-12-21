#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Shop;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = global::AstralOath.Editor.NameAssetDb;
using Files = global::AstralOath.Editor.NameFiles;

namespace AstralOath.Client.Tests
{
    // Real prefabs/Binder/layout, deterministic local quotes. No HTTP, economic write, grant, or payment.
    public sealed class ShopCapture
    {
        sealed class Labels : ILocaleService
        {
            readonly Dictionary<string, string> values = JObject.Parse(Files.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"]
                .ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => values.TryGetValue(key, out var value) ? value : key;
        }
        sealed class Source : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : Object
            {
                string path = address == ShopWindow.Address ? "Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab"
                    : address == ShopMotionArt.Address ? "Assets/Game/Modules/Shop/Res/Effects/Motion/ShopMotionArt.asset"
                    : throw new InvalidOperationException("Unknown local capture asset: " + address);
                return Task.FromResult(Assets.LoadAssetAtPath<T>(path));
            }
        }
        static ShopOfferDto[] Rows(string name) => JsonConvert.DeserializeObject<ShopOfferDto[]>(Files.ReadAllText("Config/Shop/" + name + ".json"));

        [UnityTest,Timeout(45000)]
        public IEnumerator ConfiguredCatalogCardsOpenWithTheirOwnArtAndConditions()
        {
            var size=new Vector2Int(2348,1320);
            using var render=new AnchorRenderScope(size);
            var caster=render.Root.AddComponent<GraphicRaycaster>();
            using var lifetime=new BindingScope(default);
            using var windows=new WindowCoordinator(lifetime.Token);
            var registry=new UIViewRegistry();registry.Register<ShopWindow>();
            var open=registry.CreateAsync<ShopWindow>(new Source(),render.Root.transform,lifetime);
            yield return Wait(open);
            var view=open.GetAwaiter().GetResult();
            var map=view.Root.GetComponent<BindingMap>();
            var labels=new Labels();
            var binder=new ShopWindowBinder(view,labels,windows,new ShopExchangeRequests(),
                _=>throw new InvalidOperationException(),(_,__,___)=>throw new InvalidOperationException(),()=>Task.CompletedTask);
            var catalog=JObject.Parse(Files.ReadAllText("Assets/Game/Modules/Home/Configs/ArtifactCatalog.json"))["templates"]
                .ToDictionary(row=>(string)row["id"],row=>row);
            binder.ArtifactProduct=id=>(
                Assets.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Textures/Artifacts/Combat/"+char.ToUpperInvariant(id[0])+id.Substring(1)+".png"),
                (int)catalog[id]["stars"]);
            var now=new DateTimeOffset(2026,12,19,7,0,0,TimeSpan.Zero);
            var summoning=JObject.Parse(Files.ReadAllText("Server/Host/Summon/SummonBanners.json"));
            var banner=summoning["banners"]
                .Single(b=>(string)b["id"]=="ravi");
            string pickup=(string)banner["featuredArtifact"];
            var heroes=Assets.LoadAssetAtPath<Home.HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset")
                .heroes.ToDictionary(h=>h.id);
            var choices=summoning["heroes"].Select(id=>heroes[(string)id]).Where(h=>
                h.id!="c5071"&&h.elementId!="light"&&h.elementId!="dark"&&h.growth.nativeStars>=4)
                .GroupBy(h=>h.growth.nativeStars).OrderByDescending(g=>g.Key)
                .SelectMany(g=>g.Select(h=>(h.name,g.Key,(g.Key==5?15f:85f)/g.Count()))).ToArray();
            binder.TicketOdds=(ticket,ct)=>Task.FromResult(choices);
            bool claimed=false;
            var balances=new Dictionary<string,long>{
                {"gold",50513836},{"skystones",260},{"friendship",0},{"energy",970},{"leaf",32},
                {"voucher",6},{"goldTransmitStones",0},{"silverTransmitStones",0},{"powder",240},{"conquest_point",8186},
                {"bookmarks",72},{"epicBookmarks",381}
            };
            ShopPageDto Page(string id)
            {
                int rank=claimed?45:10;
                var offers=Rows(char.ToUpperInvariant(id[0])+id.Substring(1));
                foreach(var offer in offers)
                {
                    if(id=="arena")offer.currency="conquest_point";
                    if(offer.material!=null&&balances.TryGetValue(offer.material,out var owned))offer.owned=(int)owned;
                    if(offer.material=="ma_m8021")offer.owned=73;
                    offer.rankLocked=offer.requiredRank>rank;
                    offer.remaining=offer.limit;
                    int available=offer.price==0?1:(int)Math.Min(88,balances[offer.currency]/offer.price);
                    offer.maxQuantity=offer.rankLocked||offer.period=="directory"?0:
                        Math.Min(available,offer.limit>0?offer.limit:offer.currency=="voucher"?1:88);
                    if(claimed&&offer.id=="packs.rank10")offer.remaining=offer.maxQuantity=0;
                    if(offer.period=="rotation"||offer.period=="banner")
                    {
                        if(offer.period=="banner")offer.material=pickup;
                        offer.artifactId=offer.material;
                        offer.name=(string)catalog[offer.material]["name"];
                        offer.endsAtUtc=now.AddDays(12).AddHours(10).ToString("O");
                    }
                    if(offer.requiredRank>0&&!offer.rankLocked)offer.endsAtUtc=now.AddDays(7).ToString("O");
                }
                return new ShopPageDto{category=id,rank=rank,offers=offers,revision="local",serverTimeUtc=now.ToString("O"),
                    currencies=balances.Select(kv=>new ShopCurrencyDto{id=kv.Key,balance=kv.Value,naturalCap=kv.Key=="energy"?161:0}).ToArray()};
            }
            int writes=0;
            binder.ConfigureCommerce(new ShopIntents(),(id,_)=>Task.FromResult(Page(id)),(req,_)=>
            {
                writes++;throw new InvalidOperationException("Viewing a product must never exchange it.");
            },"normal");
            binder.ConfigureMotion(new Source());
            var errors=new List<string>();
            void Measure(string state)
            {
                // Visible boundaries measured in the 2348 x 1320 BT.709 reference.
                // Read the rendered result so font padding, masks and sprite feather count.
                if(state!="normal"&&state!="packs"&&state!="skystones"&&state!="powder")return;
                render.Camera.Render();
                var previous=RenderTexture.active;
                var patch=new Texture2D(600,1180,TextureFormat.RGB24,false);
                try
                {
                    RenderTexture.active=render.Target;
                    patch.ReadPixels(new Rect(520,20,600,1180),0,0);patch.Apply();
                    var pixels=patch.GetPixels32();
                    void Region(string label,RectInt region,Func<Color32,bool> mask,RectInt expected,int tolerance,int minInk=0,int maxInk=int.MaxValue)
                    {
                        int x1=int.MaxValue,y1=int.MaxValue,x2=0,y2=0,n=0;
                        for(int y=region.yMin;y<region.yMax;y++)
                        for(int x=region.xMin;x<region.xMax;x++)
                        {
                            if(!mask(pixels[(1299-y)*600+x-520]))continue;
                            x1=Math.Min(x1,x);y1=Math.Min(y1,y);x2=Math.Max(x2,x);y2=Math.Max(y2,y);n++;
                        }
                        if(n==0||n<minInk||n>maxInk||Math.Abs(x1-expected.x)>tolerance||Math.Abs(y1-expected.y)>tolerance||
                           Math.Abs(x2+1-expected.xMax)>tolerance||Math.Abs(y2+1-expected.yMax)>tolerance)
                            errors.Add(label+" pixels "+x1+","+y1+".."+x2+","+y2+" count="+n+" expected "+expected);
                    }
                    bool Green(Color32 c)=>c.g>33&&c.g>c.r*1.3f&&c.g>c.b*1.1f;
                    if(state=="powder")
                    {
                        // RGB medians from the displayed 08:59 recording, after its BT.709
                        // transfer. Sample empty sky and card ink away from text and lights.
                        CheckBackground(new RectInt(603,132,64,25),1,4,28);
                        CheckBackground(new RectInt(690,145,152,20),1,4,42);
                        CheckBackground(new RectInt(958,368,38,40),6,25,69);
                        CheckBackground(new RectInt(674,1194,135,24),36,50,104);
                        void CheckBackground(RectInt region,int red,int green,int blue)
                        {
                            var sample=new List<Color32>(region.width*region.height);
                            for(int y=region.yMin;y<region.yMax;y++)
                            for(int x=region.xMin;x<region.xMax;x++)sample.Add(pixels[(1299-y)*600+x-520]);
                            int Median(Func<Color32,byte> channel) => sample.Select(channel).OrderBy(v=>v).ElementAt(sample.Count/2);
                            var actual=new Vector3Int(Median(c=>c.r),Median(c=>c.g),Median(c=>c.b));
                            var expected=new Vector3Int(red,green,blue);
                            if(Math.Abs(actual.x-red)>5||Math.Abs(actual.y-green)>5||Math.Abs(actual.z-blue)>5)
                                errors.Add("Backdrop at "+region+" expected "+expected+" actual "+actual);
                        }
                    }
                    else if(state=="normal")
                    {
                        Region("first tab",new RectInt(641,140,185,90),c=>Math.Min(c.r,Math.Min(c.g,c.b))>162,
                            new RectInt(701,184,66,31),4);
                        Region("first title",new RectInt(570,287,342,50),c=>Math.Min(c.r,Math.Min(c.g,c.b))>188,
                            new RectInt(626,304,221,26),4,2100,2740);
                        Region("first button",new RectInt(570,620,328,83),Green,new RectInt(590,624,294,66),2);
                        Region("tab dot",new RectInt(548,120,132,124),c=>c.r>145&&c.g<145&&c.b<50,
                            new RectInt(602,144,21,20),3);
                    }
                    else if(state=="skystones")
                    {
                        Region("top-up ribbon",new RectInt(615,230,298,100),c=>c.r>90&&c.b>180&&c.g<116&&c.r>c.g*1.6f,
                            new RectInt(632,257,267,55),4,7400);
                        Region("top-up caption",new RectInt(615,230,298,100),c=>c.r>194&&c.g>180&&c.b<91,
                            new RectInt(718,266,96,26),4);
                        Region("top-up button",new RectInt(570,660,380,107),Green,new RectInt(596,680,338,74),2);
                    }
                    else
                    {
                        Region("pack header",new RectInt(589,312,491,110),c=>Math.Min(c.r,Math.Min(c.g,c.b))>175,
                            new RectInt(617,358,417,35),5,5000,6100);
                        Region("pack button",new RectInt(565,1128,546,122),Green,new RectInt(608,1144,434,86),2);
                        Region("pack quota",new RectInt(909,421,182,79),c=>Math.Min(c.r,Math.Min(c.g,c.b))>190,
                            new RectInt(952,450,102,48),4);
                    }
                }
                finally { RenderTexture.active=previous;Object.DestroyImmediate(patch); }
            }
            void CapturePage(string state)
            {
                render.Layer();Canvas.ForceUpdateCanvases();
                Measure(state);
                var path=Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
                if(!string.IsNullOrEmpty(path))
                    render.Capture(new AnchorRenderScope.Frame{state="Shop"+state,crop=new Rect(0,0,size.x,size.y)},path,null);
            }
            yield return Wait(windows.ShowPageAsync(binder.OpenAsync));
            foreach(string id in new[]{"normal","sky","transmit","powder","packs","skystones","arena"})
            {
                if(id!="normal")yield return Wait(binder.ChangeCategoryAsync(id,lifetime.Token));
                yield return new WaitForSecondsRealtime(.35f);
                var list=map.Require<ScrollRect>("list").content;
                CapturePage(id);
                if(id=="packs")
                {
                    claimed=true;
                    yield return Wait(binder.ChangeCategoryAsync(id,lifetime.Token));
                    yield return new WaitForSecondsRealtime(.35f);
                    CapturePage("packsClaimed");
                }
                Assert.That(map.Require<GameButton>("refresh").gameObject.activeInHierarchy,Is.EqualTo(id=="arena"));
                var rows=list.Cast<Transform>().Where(t=>t.gameObject.activeSelf).Select(t=>t.GetComponent<BindingMap>()).ToArray();
                var page=Page(id);
                Assert.That(rows.Length,Is.EqualTo(id=="arena"?7:page.offers.Length),id);
                if(id=="normal")
                    yield return Inspect(rows[1].Require<Image>("icon"),"normalHeld","energy",balances["energy"]);
                if(id=="packs")
                {
                    // A pack quote reports the primary material balance. Extras have only an id and amount,
                    // unless a separate wallet entry exists for that same material.
                    yield return Inspect(rows[0].Require<Image>("rewardIcon0"),"packsPrimaryHeld","ma_m8021",73);
                    yield return Inspect(rows[0].Require<Image>("rewardIcon1"),"packsHeld","ma_elemental_1",null);
                    yield return Inspect(rows[2].Require<Image>("rewardIcon1"),"packsCurrencyHeld","epicBookmarks",balances["epicBookmarks"]);
                }
                IEnumerator Inspect(Image picture,string capture,string material,long? owned)
                {
                    var pointer=MailPresentationTests.Press(caster,picture.rectTransform);
                    Assert.That(pointer.pointerPress,Is.EqualTo(picture.gameObject));
                    yield return new WaitForSecondsRealtime(.45f);
                    var tooltip=map.Require<BindingMap>("itemTooltip");
                    Assert.That(tooltip.gameObject.activeInHierarchy,Is.True);
                    Assert.That(tooltip.Require<GameText>("tooltipName").text,Is.EqualTo(labels.Resolve("shop.rewardName."+material)));
                    var body=tooltip.Require<GameText>("tooltipBody");
                    Assert.That(body.text,Is.Not.Empty,material);
                    Assert.That(body.isTextTruncated,Is.False,material);
                    Assert.That(tooltip.Require<GameObject>("tooltipOwnedFrame").activeSelf,Is.EqualTo(owned.HasValue));
                    Assert.That(tooltip.Require<GameText>("tooltipOwned").text,
                        Is.EqualTo(owned.HasValue?string.Format(labels.Resolve("commerce.ownedTooltip"),owned.Value):""));
                    Assert.That(tooltip.GetComponentsInChildren<Graphic>().Any(g=>g.raycastTarget),Is.False);
                    Assert.That(ExecuteEvents.GetEventHandler<IPointerDownHandler>(MailPresentationTests.Hit(caster,pointer)),
                        Is.EqualTo(picture.gameObject),"The held product must remain the top hit.");
                    CapturePage(capture);
                    MailPresentationTests.Release(caster,pointer);
                    Assert.That(pointer.eligibleForClick,Is.False);
                    Assert.That(tooltip.gameObject.activeSelf,Is.False);
                    Assert.That(writes,Is.Zero);
                }
                if(id=="powder")
                {
                    Assert.That(page.offers[0].artifactId,Is.EqualTo(pickup));
                    Assert.That(page.offers[0].period,Is.EqualTo("banner"));
                    Assert.That(rows[0].Require<GameText>("name").text,Is.EqualTo((string)catalog[pickup]["name"]));
                    Assert.That(page.offers[1].material,Is.EqualTo("bottle"));
                    Assert.That(page.offers[1].period,Is.EqualTo("month"));
                    Assert.That(page.offers[1].limit,Is.EqualTo(1));
                    Assert.That(rows[1].Require<GameText>("period").text,Is.EqualTo(labels.Resolve("shop.month")));
                    foreach(int stars in new[]{4,5})
                        Assert.That(page.offers.Count(o=>o.period=="rotation"&&(int)catalog[o.artifactId]["stars"]==stars),Is.EqualTo(4));
                }
                Assert.That(list.GetComponent<GridLayoutGroup>().constraintCount,Is.EqualTo(id=="packs"?1:2));
                for(int i=0;i<rows.Length;i++)
                {
                    var row=rows[i];var offer=page.offers[i];
                    Assert.That(row.Require<Image>("icon").sprite,Is.Not.Null,offer.id);
                    var light=row.Require<RectTransform>("productLight");
                    Assert.IsTrue(light.gameObject.activeInHierarchy,offer.id);
                    Assert.Greater(Mathf.Min(light.rect.width,light.rect.height),0,offer.id);
                    Assert.IsTrue(light.GetComponentsInChildren<Image>().Any(s=>s.canvasRenderer.GetAlpha()>.1f),offer.id);
                    Assert.That(row.Require<GameObject>("pack").activeSelf,Is.EqualTo(id=="packs"));
                    Assert.That(row.Require<RectTransform>("stars").gameObject.activeSelf,Is.EqualTo(!string.IsNullOrEmpty(offer.artifactId)),offer.id);
                    if(!string.IsNullOrEmpty(offer.artifactId))
                    {
                        Assert.That(row.Require<Image>("icon").sprite,Is.SameAs(binder.ArtifactProduct(offer.artifactId).icon));
                        Assert.That(row.Require<RectTransform>("stars").Cast<Transform>().Count(t=>t.gameObject.activeSelf),
                            Is.EqualTo((int)catalog[offer.artifactId]["stars"]));
                    }
                    if(id!="packs")continue;
                    Assert.That(row.Require<GameButton>("action").interactable,Is.EqualTo(!offer.rankLocked&&offer.remaining>0));
                    Assert.That(row.Require<BindingMap>("availableDot").gameObject.activeSelf,Is.EqualTo(offer.maxQuantity>0));
                    if(offer.remaining==0)
                    {
                        Assert.That(row.Require<GameText>("price").text,Is.EqualTo(labels.Resolve("shop.pack.received")));
                        Assert.That(row.Require<Image>("sale").enabled,Is.False,"A claimed pack cannot carry a Free sticker.");
                    }
                    for(int k=0;k<=(offer.extraRewards?.Length??0);k++)
                        Assert.That(row.Require<Image>("rewardIcon"+k).sprite,Is.Not.Null,offer.id+" "+k);
                }
                if(id=="packs")
                {
                    var rail=map.Require<ScrollRect>("list");
                    rail.horizontalNormalizedPosition=.45f;
                    yield return null;
                    CapturePage("packsScroll");
                    rail.horizontalNormalizedPosition=0;
                }
                if(id!="skystones"&&id!="powder"&&id!="packs"&&id!="normal")continue;
                rows[0].Require<GameButton>("action").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.3f);
                CapturePage(id+"Purchase");
                var purchase=map.Require<BindingMap>("purchase");
                Assert.That(purchase.gameObject.activeInHierarchy,Is.True,id);
                bool bundle=id=="packs"||id=="normal";
                Assert.That(purchase.Require<GameObject>("cash").activeInHierarchy,Is.EqualTo(bundle||id=="skystones"));
                Assert.That(purchase.Require<Image>("currencyIcon").gameObject.activeInHierarchy,Is.EqualTo(!bundle));
                var contents=purchase.Require<ScrollRect>("packRewards");
                Assert.That(contents.gameObject.activeInHierarchy,Is.EqualTo(bundle));
                if(bundle)
                {
                    Assert.That(contents.content.childCount,Is.EqualTo(1+page.offers[0].extraRewards.Length));
                    if(id=="packs")
                    {
                        var ticket=contents.content.GetChild(2).GetComponent<BindingMap>();
                        ticket.Require<GameButton>("chance").onClick.Invoke();
                        yield return null;
                        var details=purchase.Require<GameText>("chanceAmounts");
                        Assert.That(details.gameObject.activeInHierarchy,Is.True);
                        Assert.That(details.text,Does.Contain("15%").And.Contain("85%"));
                        CapturePage("packChances");
                        purchase.Require<GameButton>("chanceClose").onClick.Invoke();
                        yield return null;
                        Assert.That(details.gameObject.activeInHierarchy,Is.False);
                    }
                }
                purchase.Require<GameButton>("cancel").onClick.Invoke();
                yield return null;
                if(id=="normal")
                {
                    int flags=Array.FindIndex(page.offers,o=>o.id=="flags.friendship");
                    Assert.That(flags,Is.GreaterThanOrEqualTo(0));
                    Assert.That(page.offers[flags].maxQuantity,Is.Zero);
                    rows[flags].Require<GameButton>("action").onClick.Invoke();
                    yield return new WaitForSecondsRealtime(.3f);
                    Assert.That(purchase.Require<GameObject>("regular").activeInHierarchy,Is.True);
                    Assert.That(purchase.Require<GameButton>("confirm").interactable,Is.False);
                    Assert.That(purchase.Require<GameText>("price").text,Is.EqualTo("100"));
                    CapturePage("FlagsFriendship");
                    purchase.Require<GameButton>("cancel").onClick.Invoke();
                    yield return null;
                }
                if(id=="packs")
                {
                    var large=Array.FindIndex(page.offers,o=>!o.rankLocked&&(o.extraRewards?.Length??0)>=3);
                    Assert.That(large,Is.GreaterThanOrEqualTo(0));
                    rows[large].Require<GameButton>("action").onClick.Invoke();
                    yield return new WaitForSecondsRealtime(.3f);
                    contents.verticalNormalizedPosition=0;
                    CapturePage("packsDetailScroll");
                    purchase.Require<GameButton>("cancel").onClick.Invoke();
                    yield return null;
                }
            }
            Assert.That(writes,Is.Zero);
            Assert.That(errors,Is.Empty,string.Join("\n",errors));
        }


        [UnityTest]
        public IEnumerator RealShopAndWalletStatesRenderFromExplicitLocalQuotes()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_SHOP_CAPTURE");
            if (string.IsNullOrEmpty(output)) Assert.Ignore("ASTRAL_SHOP_CAPTURE is required for explicit visual evidence.");
            Assert.That(Path.GetFullPath(output).StartsWith("D:", StringComparison.OrdinalIgnoreCase), Is.True);
            string folder = Path.Combine(output, "Run" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(folder);
            var canvasObject = new GameObject("ShopCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.planeDistance = 1;
            var scaler = canvasObject.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 1;
            var cameraObject = new GameObject("ShopCamera", typeof(Camera)); var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(8, 15, 25, 255); camera.cullingMask = 1 << 30;
            var target = RenderTexture.GetTemporary(2464, 1200, 24); camera.targetTexture = target; canvas.worldCamera = camera;
            var events = EventSystem.current ? null : new GameObject("ShopEvents", typeof(EventSystem));
            var lifetime = new BindingScope(default); var windows = new WindowCoordinator(lifetime.Token);
            var labels = new Labels(); var intents = new ShopIntents(); var captures = new JArray(); int submits = 0;
            BindingMap captureShop = null, capturePurchase = null, captureWallet = null;
            string expectedCategory = "normal";
            int expectedRows = Rows("Normal").Length;
            long sky = 100, leaves = 88, friendship = 500;
            ShopPageDto Quote(string category)
            {
                var wallet = Rows("Wallet");
                var rows = category == "wallet" ? wallet : category == "normal"
                    ? Rows("Normal")
                    : category == "skystones" ? Rows("Skystones") : Rows("Arena");
                foreach (var row in rows)
                {
                    if(category=="arena")row.currency="conquest_point";
                    row.remaining = row.limit;
                    long balance = row.currency == "friendship" ? friendship : row.currency == "leaf" ? leaves : row.currency == "skystones" ? sky : 8186;
                    row.maxQuantity = row.payment == "cash" || row.period == "directory" ? 0 : (int)Math.Min(88, balance / Math.Max(1, row.price));
                    if(row.currency=="voucher")row.maxQuantity=1;
                    if (row.limit > 0) row.maxQuantity = Math.Min(row.maxQuantity, row.remaining);
                    row.owned = row.material == "energy" ? 150 : row.material == "flags" ? 5 : row.material == "skystones" ? (int)sky : 0;
                }
                return new ShopPageDto { balance = 8186, category = category, revision = "LocalCaptureQuote",
                    offers = rows, currencies = new[] {
                        new ShopCurrencyDto { id="friendship",balance=friendship }, new ShopCurrencyDto { id="leaf",balance=leaves },
                        new ShopCurrencyDto { id="voucher",balance=8186 },
                        new ShopCurrencyDto { id="skystones",balance=sky }, new ShopCurrencyDto { id="gold",balance=100000 },
                        new ShopCurrencyDto { id="energy",balance=150,naturalCap=150 }, new ShopCurrencyDto { id="flags",balance=5,naturalCap=5 } } };
            }
            Task<ShopReceiptDto> NeverSubmit(ShopExchangeDto command, CancellationToken token)
            { submits++; throw new InvalidOperationException("Visual fixture must never purchase or simulate a grant."); }
            try
            {
                var registry = new UIViewRegistry(); registry.Register<ShopWindow>();
                var creating = registry.CreateAsync<ShopWindow>(new Source(), canvasObject.transform, lifetime);
                yield return Wait(creating); var view = creating.GetAwaiter().GetResult(); var map = view.Root.GetComponent<BindingMap>();
                captureShop = map;
                var purchase = map.Require<BindingMap>("purchase");
                capturePurchase = purchase;
                int authoredGridTop = map.Require<ScrollRect>("list").content.GetComponent<GridLayoutGroup>().padding.top;
                var authoredGridCell = map.Require<ScrollRect>("list").content.GetComponent<GridLayoutGroup>().cellSize;
                var authoredGridSpacing = map.Require<ScrollRect>("list").content.GetComponent<GridLayoutGroup>().spacing;
                var binder = new ShopWindowBinder(view, labels, windows, new ShopExchangeRequests(), _ => Task.FromResult(Quote("normal")),
                    (_, __, ___) => throw new InvalidOperationException("Legacy purchase is forbidden."), () => Task.CompletedTask);
                binder.ConfigureCommerce(intents, (category, token) => Task.FromResult(Quote(category)), NeverSubmit, "normal");
                binder.ConfigureMotion(new Source());
                binder.FadePanel = WindowFade.ForPanels(lifetime.Token);
                binder.Navigate = (_, __) => throw new InvalidOperationException("Navigation is outside this local capture.");
                yield return Wait(windows.ShowPageAsync(binder.OpenAsync)); yield return Settle(); Capture("NormalCatalog");
                var normalViewport = new Vector3[4]; map.Require<ScrollRect>("list").viewport.GetWorldCorners(normalViewport);
                BindingMap Item(string name) => map.Require<ScrollRect>("list").content.Cast<Transform>()
                    .Where(node => node.gameObject.activeSelf).Select(node => node.GetComponent<BindingMap>())
                    .Single(row => row.Require<GameText>("name").text == name);
                var energy = Item(Quote("normal").offers.Single(row=>row.id=="normal.energy").name);
                var press = energy.Require<Image>("icon").GetComponent<GameLongPress>(); Assert.That(press, Is.Not.Null);
                var iconRect = energy.Require<Image>("icon").rectTransform;
                var pointer = new PointerEventData(EventSystem.current) { pointerId = -1, button = PointerEventData.InputButton.Left,
                    position = RectTransformUtility.WorldToScreenPoint(camera, iconRect.TransformPoint(iconRect.rect.center)) };
                press.OnPointerDown(pointer); yield return new WaitForSecondsRealtime(.5f);
                Assert.That(map.Require<BindingMap>("itemTooltip").gameObject.activeInHierarchy, Is.True);
                Capture("EnergyDetail"); press.OnPointerUp(pointer);
                energy.Require<GameButton>("action").onClick.Invoke(); yield return Settle(); Capture("EnergyPurchase");
                yield return ClosePurchase();
                Item(Quote("wallet").offers.Single(row => row.id == "energy.leaf").name).Require<GameButton>("action").onClick.Invoke();
                yield return Settle(); Capture("QuantityOne");
                purchase.Require<BindingMap>("quantity").Require<GameButton>("maximum").onClick.Invoke();
                yield return Settle(); Capture("QuantityMaximum");
                Assert.That(purchase.Require<BindingMap>("quantity").Require<GameText>("count").text, Is.EqualTo("88/88"));
                yield return ClosePurchase();
                yield return Wait(binder.ChangeCategoryAsync("skystones", lifetime.Token)); expectedCategory = "skystones"; expectedRows = Rows("Skystones").Length;
                yield return Settle(); Capture("SkystonesCatalog");
                if (Environment.GetEnvironmentVariable("ASTRAL_SHOP_MOTION_CAPTURE") == "1")
                {
                    double started = Time.realtimeSinceStartupAsDouble;
                    for (int frame = 0; frame <= 45; frame++)
                    {
                        double planned = started + frame * .2;
                        while (Time.realtimeSinceStartupAsDouble < planned) yield return null;
                        Capture("Motion" + frame.ToString("D2"), frame != 0 && frame != 23 && frame != 45);
                        yield return null;
                    }
                }
                foreach (var offer in Quote("skystones").offers)
                {
                    Item(offer.name).Require<GameButton>("action").onClick.Invoke();
                    yield return Settle();
                    Capture("Voucher"+offer.quantity);
                    Assert.That(purchase.Require<GameButton>("confirm").interactable,Is.True);
                    Assert.That(purchase.Require<Image>("currencyIcon").sprite,Is.SameAs(map.Require<Image>("art.voucher").sprite));
                    Assert.That(purchase.Require<GameText>("price").text,Is.EqualTo(offer.price.ToString("N0")));
                    yield return ClosePurchase();
                }
                yield return Wait(binder.ChangeCategoryAsync("normal", lifetime.Token)); expectedCategory = "normal"; expectedRows = Rows("Normal").Length;
                yield return Settle();
                Assert.That(map.Require<ScrollRect>("list").content.GetComponent<GridLayoutGroup>().padding.top, Is.EqualTo(authoredGridTop), "Leaving the adorned cash catalog restores native grid padding.");
                CheckRestoredList();
                yield return Wait(binder.ChangeCategoryAsync("arena", lifetime.Token)); yield return Settle(); CheckRestoredList();
                yield return Wait(binder.ChangeCategoryAsync("normal", lifetime.Token)); yield return Settle(); CheckRestoredList();
                var walletRoot = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/WalletBuy.prefab"), canvasObject.transform, false);
                lifetime.Add(() => { if (walletRoot) Object.DestroyImmediate(walletRoot); });
                var walletMap = walletRoot.GetComponent<BindingMap>();
                captureWallet = walletMap;
                foreach (string resource in new[] { "flags", "energy" })
                {
                    for (int low = 0; low < 2; low++)
                    {
                        sky = low == 1 ? 0 : 100; leaves = low == 1 ? 0 : 88; friendship = low == 1 ? 0 : 500;
                        yield return Wait(binder.ChangeCategoryAsync("normal", lifetime.Token));
                        Task opening = null;
                        windows.ShowOverlay("capture/wallet", scope => opening = new WalletBuyBinder(new WalletBuy(walletMap), labels, intents,
                            (_, __) => Task.FromResult(Quote("wallet")), NeverSubmit).OpenAsync(scope, resource, () => { windows.CloseOverlay("capture/wallet"); return Task.CompletedTask; }));
                        yield return Wait(opening); yield return Settle();
                        Assert.That(walletMap.Require<GameText>("status").text, Is.Empty, "Local wallet data must load before capturing.");
                        Capture(resource == "flags" ? low == 1 ? "FlagsInsufficient" : "FlagsFriendship" : low == 1 ? "EnergyInsufficient" : "EnergyLeaf");
                        if (low == 0) { walletMap.Require<GameButton>("option1").onClick.Invoke(); yield return Settle(); Capture(resource == "flags" ? "FlagsSkystones" : "EnergySkystones"); }
                        windows.CloseOverlay("capture/wallet"); yield return null;
                    }
                }
                Assert.That(submits, Is.Zero);
                foreach(var tier in Rows("Skystones"))Assert.That(intents.Pending(tier.id), Is.Null);
                var record = new JObject { ["fixture"] = true, ["source"] = "Actual current prefabs and ShopWindowBinder/WalletBuyBinder; local DTO quotes only",
                    ["width"] = 2464, ["height"] = 1200, ["submits"] = submits, ["cashPayments"] = 0, ["frames"] = captures,
                    ["limits"] = "No live service/account, payment, grants, audio, or full-background-CFX validation. Header balances are fixture data. Motion observations use JPEG90 except first/middle/last full PNG; JPEG is never a strict pixel pass. Planned .2s cadence uses real time, actual captured times are recorded and include encoding stalls." };
                var pins = new JObject();
                foreach (string path in new[] { "Assets/Game/Common/Res/Prefab/QuantitySelect.prefab", "Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab",
                    "Assets/Game/Modules/Shop/Res/Prefab/WalletBuy.prefab", "Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab",
                    "Assets/Game/Modules/Shop/Res/Effects/Motion/ShopMotionArt.asset", "Assets/Game/Modules/Shop/Res/Effects/Motion/CashSkeleton.json",
                    "Assets/Game/Modules/Shop/Res/Effects/Motion/CashDeco.png", "Assets/Game/Common/Res/Materials/SkeletonSurface.shader",
                    "Assets/Game/Common/Res/Prefab/PopupBackdrop.prefab", "Assets/Game/Common/Res/Prefab/PopupRule.prefab",
                    "Assets/Game/Common/Res/Prefab/PopupExchange.prefab", "Assets/Game/Common/Res/Prefab/PopupTitle.prefab",
                    "Assets/Game/Common/Res/Textures/Popup/Backdrop.png", "Assets/Game/Common/Res/Textures/Popup/Rule.png",
                    "Assets/Game/Common/Res/Textures/Popup/Exchange.png", "Assets/Game/Common/Res/Textures/Popup/GreenRound.png", "Assets/Game/Common/Res/Textures/Popup/GreenRoundP.png",
                    "Config/Shop/Wallet.json", "Config/Shop/Normal.json", "Config/Shop/Skystones.json" })
                {
                    using var hash = SHA256.Create();
                    pins[path] = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
                }
                record["sourcePins"] = pins;
                File.WriteAllText(Path.Combine(folder, "Capture.json"), record.ToString());
                File.WriteAllText(Path.Combine(output, "Latest.json"), new JObject { ["folder"] = folder, ["capture"] = Path.Combine(folder, "Capture.json") }.ToString());
                IEnumerator ClosePurchase() { purchase.Require<GameButton>("cancel").onClick.Invoke(); yield return Until(() => !windows.IsOverlayOpen("shop/purchase")); }
                void CheckRestoredList()
                {
                    var list = map.Require<ScrollRect>("list"); var grid = list.content.GetComponent<GridLayoutGroup>();
                    Assert.That(grid.cellSize, Is.EqualTo(authoredGridCell)); Assert.That(grid.spacing, Is.EqualTo(authoredGridSpacing));
                    Assert.That(grid.padding.top, Is.EqualTo(authoredGridTop));
                    var corners = new Vector3[4]; list.viewport.GetWorldCorners(corners);
                    for (int corner = 0; corner < 4; corner++) Assert.That(Vector2.Distance(RectTransformUtility.WorldToScreenPoint(camera, corners[corner]), RectTransformUtility.WorldToScreenPoint(camera, normalViewport[corner])), Is.LessThanOrEqualTo(.003f));
                    Assert.That(map.transform.Find(NodeLabel.Path("Exchange content") + "/" + NodeLabel.Path("Footer rule")).gameObject.activeSelf, Is.True);
                }
            }
            finally
            {
                windows.Dispose(); lifetime.Dispose(); camera.targetTexture = null; RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(canvasObject); Object.DestroyImmediate(cameraObject); if (events) Object.DestroyImmediate(events);
            }
            IEnumerator Settle()
            {
                yield return new WaitForSecondsRealtime(.24f);
                yield return Until(() => new[] { capturePurchase, captureWallet }.Where(map => map && map.gameObject.activeInHierarchy).All(map => Opacity(map.transform) >= .999f));
                Canvas.ForceUpdateCanvases(); yield return null;
            }
            float Opacity(Transform node)
            {
                float opacity = 1;
                while (node)
                {
                    var groups = node.GetComponents<CanvasGroup>();
                    foreach (var group in groups) opacity *= group.alpha;
                    if (groups.Any(group => group.ignoreParentGroups)) break;
                    node = node.parent;
                }
                return opacity;
            }
            void Layer(Transform node) { node.gameObject.layer = 30; foreach (Transform child in node) Layer(child); }
            void Capture(string name, bool jpeg = false)
            {
                Assert.That(captureShop, Is.Not.Null);
                Assert.That(captureShop.gameObject.activeInHierarchy, Is.True);
                Assert.That(captureShop.Require<GameObject>("selectedRail." + expectedCategory).activeSelf, Is.True, "The intended category must really be displayed.");
                Assert.That(captureShop.Require<GameText>("status").text, Is.Empty, "Do not save connection-failure or loading placeholders as successful page screenshots.");
                var shown = captureShop.Require<ScrollRect>("list").content.Cast<Transform>().Where(node => node.gameObject.activeSelf).ToArray();
                Assert.That(shown.Length, Is.EqualTo(expectedRows), "The actual category's complete product rows must exist before capture.");
                foreach (var row in shown) Assert.That(row.GetComponent<BindingMap>().Require<Image>("icon").sprite, Is.Not.Null);
                if (expectedCategory == "skystones")
                {
                    var tiers = new[] { 60, 155, 320, 990, 1800, 3800 };
                    var prices = new[] { "6", "18", "30", "98", "168", "328" };
                    for (int index = 0; index < tiers.Length; index++)
                    {
                        var row = shown[index].GetComponent<BindingMap>();
                        Assert.That(row.Require<GameText>("name").text, Is.EqualTo(tiers[index].ToString("N0") + "个天空石"));
                        Assert.That(row.Require<GameText>("price").text, Is.EqualTo(prices[index]));
                        Assert.That(row.Require<GameObject>("cashBonus").activeSelf, Is.True);
                        Assert.That(row.Require<GameText>("cashBonusLabel").text, Is.EqualTo("首充2倍"));
                    }
                    var centers = shown.Select(node => ((RectTransform)node).TransformPoint(((RectTransform)node).rect.center)).ToArray();
                    for (int index = 0; index < centers.Length; index += 2)
                    {
                        Assert.That(Mathf.Abs(centers[index].x - centers[index + 1].x), Is.LessThan(.01f));
                        Assert.That(centers[index].y, Is.GreaterThan(centers[index + 1].y));
                        if(index+2<centers.Length)Assert.That(centers[index + 2].x, Is.GreaterThan(centers[index].x));
                    }
                }
                var foreground = new JArray();
                foreach (var popup in new[] { capturePurchase, captureWallet }.Where(map => map && map.gameObject.activeInHierarchy))
                {
                    float opacity = Opacity(popup.transform);
                    Assert.That(opacity, Is.GreaterThanOrEqualTo(.999f), "A fading popup is not a settled foreground screenshot.");
                    var title = popup.Require<GameText>("title");
                    foreground.Add(new JObject { ["popup"] = popup.name, ["effectiveOpacity"] = opacity,
                        ["titleColor"] = title.color.ToString(), ["titleOutline"] = title.fontSharedMaterial.GetFloat(TMPro.ShaderUtilities.ID_OutlineWidth) });
                }
                Layer(canvasObject.transform); foreach (var button in canvasObject.GetComponentsInChildren<GameButton>(true)) button.FeedbackSound = GameUiFeedback.Sound.Silent;
                Canvas.ForceUpdateCanvases(); camera.Render(); var previous = RenderTexture.active;
                var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                string extension = jpeg ? ".jpg" : ".png";
                try
                {
                    RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                    File.WriteAllBytes(Path.Combine(folder, name + extension), jpeg ? pixels.EncodeToJPG(90) : pixels.EncodeToPNG());
                    if (name == "SkystonesCatalog")
                    {
                        if (Environment.GetEnvironmentVariable("ASTRAL_SHOP_CARD_PROBE") == "1") CheckCashCardSizes(shown);
                        CheckCashBanners(pixels, shown);
                    }
                }
                finally { RenderTexture.active = previous; Object.DestroyImmediate(pixels); }
                captures.Add(new JObject { ["name"] = name, ["path"] = Path.Combine(folder, name + extension), ["time"] = Time.unscaledTimeAsDouble,
                    ["realTime"] = Time.realtimeSinceStartupAsDouble, ["encoding"] = jpeg ? "JPEG90" : "PNG", ["lossy"] = jpeg,
                    ["fixtureSky"] = sky, ["fixtureLeaves"] = leaves, ["fixtureFriendship"] = friendship, ["foreground"] = foreground });
            }
            void CheckCashCardSizes(Transform[] shown)
            {
                var sprite = Assets.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Shop/Res/Textures/Arena/RenewBoxShopShort.png");
                Assert.That(sprite, Is.Not.Null);
                var rows = new JArray();
                foreach (var node in shown)
                {
                    var map = node.GetComponent<BindingMap>();
                    var frame = node.GetComponentsInChildren<Image>(true).Single(item => item.sprite == sprite);
                    var corners = new Vector3[4]; frame.rectTransform.GetWorldCorners(corners);
                    var viewport = captureShop.Require<ScrollRect>("list").viewport;
                    var screen = corners.Select(point => RectTransformUtility.WorldToScreenPoint(camera, point)).ToArray();
                    float width = screen.Max(point => point.x) - screen.Min(point => point.x), height = screen.Max(point => point.y) - screen.Min(point => point.y);
                    float left = screen.Min(point => point.x) + width * 8 / 232, top = target.height - screen.Max(point => point.y) + height * 8 / 282;
                    var frameRect = frame.rectTransform.rect;
                    // The original PNG has a transparent feather outside the native cell.
                    // Check its source alpha>=128 envelope, while retaining the full quad size.
                    var visible = new[] { new Vector2(8, 8), new Vector2(8, 274), new Vector2(224, 274), new Vector2(224, 8) }
                        .Select(point => frame.rectTransform.TransformPoint(new Vector3(frameRect.xMin + frameRect.width * point.x / 232,
                            frameRect.yMin + frameRect.height * point.y / 282))).ToArray();
                    bool Inside(Vector3 point) { var local = viewport.InverseTransformPoint(point); return local.x >= viewport.rect.xMin - .01f && local.x <= viewport.rect.xMax + .01f && local.y >= viewport.rect.yMin - .01f && local.y <= viewport.rect.yMax + .01f; }
                    rows.Add(new JObject { ["product"] = map.Require<GameText>("name").text, ["quadWidth"] = width, ["quadHeight"] = height,
                        ["visibleLeft"] = left, ["visibleTop"] = top, ["visibleWidth"] = width * 216 / 232, ["visibleHeight"] = height * 266 / 282,
                        ["glyphFontSize"] = map.Require<GameText>("name").fontSize, ["glyphWorldScale"] = map.Require<GameText>("name").rectTransform.lossyScale.x,
                        ["fullQuadInsideViewport"] = corners.All(Inside), ["insideViewport"] = visible.All(Inside),
                        ["screenQuad"] = new JArray(screen.Select(point => new JArray(point.x, point.y))) });
                }
                File.WriteAllText(Path.Combine(folder, "CashCardGeometry.json"), new JObject { ["fixture"] = true, ["source"] = "shop_item_short bg232x282; raw alpha>=128 bbox(8,8)-(224,274); source row1/row2 delta281. Ref028 edge peaks after144black crop: firstleft515 right875 top260 bottom703, columns515/902/1288/1675, secondrowtop728.", ["rows"] = rows }.ToString());
                foreach (JObject row in rows)
                {
                    Assert.That((float)row["quadWidth"], Is.EqualTo(232 * 1200 / 720f).Within(1), row["product"] + " actual frame keeps the native232 width at1200height.");
                    Assert.That((float)row["quadHeight"], Is.EqualTo(282 * 1200 / 720f).Within(1), row["product"] + " actual frame keeps the native282 height.");
                    Assert.That((float)row["visibleWidth"], Is.EqualTo(360).Within(4));
                    Assert.That((float)row["visibleHeight"], Is.EqualTo(443.3333f).Within(4));
                    Assert.That((bool)row["insideViewport"], Is.True, row["product"] + " original visible frame envelope must remain inside the actual cash viewport.");
                }
                Assert.That((float)rows[0]["visibleLeft"], Is.EqualTo(515).Within(4));
                Assert.That((float)rows[0]["visibleTop"], Is.EqualTo(260).Within(5));
                for (int index = 0; index < rows.Count; index += 2)
                {
                    if(index+2<rows.Count)Assert.That((float)rows[index + 2]["visibleLeft"] - (float)rows[index]["visibleLeft"], Is.EqualTo(232 * 1200 / 720f).Within(2));
                    Assert.That((float)rows[index + 1]["visibleTop"] - (float)rows[index]["visibleTop"], Is.EqualTo(281 * 1200 / 720f).Within(2));
                }
                Assert.That((float)rows[4]["visibleLeft"] + (float)rows[4]["visibleWidth"], Is.EqualTo(1648).Within(6));
                Assert.That(captureShop.Require<GameObject>("inspectionNote").activeSelf, Is.False);
                Assert.That(captureShop.transform.Find(NodeLabel.Path("Exchange content") + "/" + NodeLabel.Path("Footer rule")).gameObject.activeSelf, Is.False);
            }
            void CheckCashBanners(Texture2D image, Transform[] shown)
            {
                var viewport = captureShop.Require<ScrollRect>("list").viewport;
                Assert.That(viewport, Is.Not.Null);
                var rows = new JArray(); var data = image.GetPixels32();
                foreach (var node in shown)
                {
                    var row = node.GetComponent<BindingMap>(); var rect = (RectTransform)row.Require<GameObject>("cashBonus").transform;
                    var label = row.Require<GameText>("cashBonusLabel"); label.ForceMeshUpdate(true, true);
                    var corners = new Vector3[4]; rect.GetWorldCorners(corners);
                    var local = corners.Select(point => viewport.InverseTransformPoint(point)).ToArray();
                    bool Inside(Vector3 point) => point.x >= viewport.rect.xMin - .01f && point.x <= viewport.rect.xMax + .01f && point.y >= viewport.rect.yMin - .01f && point.y <= viewport.rect.yMax + .01f;
                    var glyphs = new JArray(); bool glyphInside = true; int glyphCount = 0;
                    foreach (var glyph in label.textInfo.characterInfo.Take(label.textInfo.characterCount).Where(item => item.isVisible))
                    {
                        glyphCount++;
                        var quad = new[] { glyph.bottomLeft, glyph.topLeft, glyph.topRight, glyph.bottomRight }.Select(point => label.transform.TransformPoint(point)).ToArray();
                        glyphInside &= quad.All(point => Inside(viewport.InverseTransformPoint(point)));
                        glyphs.Add(new JArray(quad.Select(point => new JArray(point.x, point.y))));
                    }
                    var screen = corners.Select(point => RectTransformUtility.WorldToScreenPoint(camera, point)).ToArray();
                    int x0 = Mathf.Clamp(Mathf.FloorToInt(screen.Min(point => point.x)), 0, image.width - 1), x1 = Mathf.Clamp(Mathf.CeilToInt(screen.Max(point => point.x)), 0, image.width - 1);
                    int y0 = Mathf.Clamp(Mathf.FloorToInt(screen.Min(point => point.y)), 0, image.height - 1), y1 = Mathf.Clamp(Mathf.CeilToInt(screen.Max(point => point.y)), 0, image.height - 1);
                    int yellow = 0;
                    for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++)
                    {
                        var pixel = data[y * image.width + x]; if (pixel.r >= 180 && pixel.g >= 150 && pixel.b < 100) yellow++;
                    }
                    rows.Add(new JObject { ["product"] = row.Require<GameText>("name").text, ["rectInside"] = local.All(Inside),
                        ["maxTopOverflow"] = local.Max(point => point.y) - viewport.rect.yMax, ["glyphCount"] = glyphCount, ["glyphInside"] = glyphInside,
                        ["yellowPixels"] = yellow, ["ribbonWorld"] = new JArray(corners.Select(point => new JArray(point.x, point.y))), ["glyphQuads"] = glyphs });
                }
                File.WriteAllText(Path.Combine(folder, "CashBannerGeometry.json"), new JObject { ["fixture"] = true, ["viewport"] = viewport.rect.ToString(), ["rows"] = rows }.ToString());
                string originalPath = Environment.GetEnvironmentVariable("ASTRAL_CASH_BANNER_BEFORE");
                if (!string.IsNullOrEmpty(originalPath))
                {
                    var original = (JArray)JObject.Parse(File.ReadAllText(originalPath))["rows"];
                    Assert.That(original.Count, Is.EqualTo(rows.Count));
                    for (int index = 0; index < rows.Count; index++)
                    {
                        Assert.That((string)rows[index]["product"], Is.EqualTo((string)original[index]["product"]));
                        var rect = (RectTransform)shown[index].GetComponent<BindingMap>().Require<GameObject>("cashBonus").transform;
                        var current = new Vector3[4]; rect.GetWorldCorners(current);
                        for (int corner = 0; corner < 4; corner++)
                        {
                            var old = (JArray)original[index]["ribbonWorld"][corner];
                            var oldScreen = RectTransformUtility.WorldToScreenPoint(camera, new Vector3((float)old[0], (float)old[1], current[corner].z));
                            var newScreen = RectTransformUtility.WorldToScreenPoint(camera, current[corner]);
                            Assert.That(Vector2.Distance(oldScreen, newScreen), Is.LessThanOrEqualTo(.003f), "Reserve headroom without moving card adornments: " + rows[index]["product"]);
                        }
                    }
                }
                foreach (JObject row in rows)
                {
                    Assert.That((bool)row["rectInside"], Is.True, row["product"] + " ribbon is clipped by the real list viewport.");
                    Assert.That((int)row["glyphCount"], Is.EqualTo(4), row["product"] + " must contain the real four-character bonus mesh.");
                    Assert.That((bool)row["glyphInside"], Is.True, row["product"] + " bonus glyphs are outside the viewport.");
                    Assert.That((int)row["yellowPixels"], Is.GreaterThanOrEqualTo(100), row["product"] + " visible bonus text has no actual yellow GPU pixels.");
                }
            }
        }
        static IEnumerator Wait(Task task) { Assert.That(task, Is.Not.Null); yield return Until(() => task.IsCompleted); task.GetAwaiter().GetResult(); }
        static IEnumerator Until(Func<bool> done) { float end = Time.realtimeSinceStartup + 8; while (!done()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end)); yield return null; } }
    }
}
#endif
