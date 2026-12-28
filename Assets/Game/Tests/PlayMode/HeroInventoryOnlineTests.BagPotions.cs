#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using EditorSceneManager = global::AstralOath.Editor.NameScenes;
using File = global::AstralOath.Editor.NameFiles;
#else
using File = global::System.IO.File;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Client.Mail;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed partial class HeroInventoryOnlineTests
    {
        [Serializable] private sealed class PotionFixture { public string url, token; }

        [UnityTest, Timeout(100000)]
        public IEnumerator CaptureCurrentEquipmentArtifactsMaterialsAndToolsWithoutSpending()
        {
            string bearer=Environment.GetEnvironmentVariable("ASTRAL_GROWTH_FIXTURE");
            string artifactBearer=Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_LAYOUT_FIXTURE");
            string url=Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_TEST_URL");
            Uri endpoint=null;
            if(string.IsNullOrEmpty(bearer)||string.IsNullOrEmpty(artifactBearer)||
                !Uri.TryCreate(url,UriKind.Absolute,out endpoint)||!endpoint.IsLoopback||endpoint.Port!=7868)
                Assert.Ignore("Read-only visual review requires this round's explicit isolated loopback7868 fixtures.");
            Assert.That(artifactBearer,Is.EqualTo(bearer),"All pages must describe the same isolated player.");
            using var scope=new BindingScope(CancellationToken.None);
            Task<string> Token(CancellationToken _) => Task.FromResult(bearer);
            using var heroes=new HeroInventoryApi(endpoint,Token,scope.Token);
            using var artifacts=new ArtifactInventoryApi(endpoint,Token,scope.Token);
            using var equipment=new EquipmentInventoryApi(endpoint,Token,scope.Token);
            var art=AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var beforeEquipment=equipment.FetchAsync(scope.Token);
            var beforeArtifacts=artifacts.FetchAsync(scope.Token);
            var beforeBag=heroes.FetchGrowthBagAsync(scope.Token);
            yield return Wait(()=>beforeEquipment.IsCompleted&&beforeArtifacts.IsCompleted&&beforeBag.IsCompleted,"Read-only baseline did not load.");
            string EquipmentIds(EquipmentInventorySnapshot value)=>string.Join("|",value.items.Select(row=>row.instanceId).OrderBy(id=>id,StringComparer.Ordinal));
            string ArtifactIds(ArtifactInventorySnapshot value)=>string.Join("|",value.artifacts.Select(row=>row.instanceId).OrderBy(id=>id,StringComparer.Ordinal));
            string BagCounts(HeroGrowthBagState value)=>string.Join("|",value.items.Where(row=>row.subcategory!="currency").OrderBy(row=>row.itemId,StringComparer.Ordinal).Select(row=>row.itemId+":"+row.quantity));
            string originalCapture=Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_CAPTURE_DIR");
            var repository=new DirectoryInfo(Application.dataPath);
            while(repository!=null&&!Directory.Exists(Path.Combine(repository.FullName,".git"))&&!File.Exists(Path.Combine(repository.FullName,".git")))repository=repository.Parent;
            Assert.That(repository,Is.Not.Null);
            string directory=Path.Combine(repository.FullName,".artifacts/entry-filter-review/MailBagAfter");
            Environment.SetEnvironmentVariable("ASTRAL_INVENTORY_CAPTURE_DIR",directory);
            try
            {
                var opening=OpenArtifactWindow(false,scope,heroes,artifacts,art,equipment);
                yield return Wait(()=>opening.IsCompleted,"Current bag window did not open.");
                var page=opening.GetAwaiter().GetResult();
                yield return PopulateCaptureWallet(page,endpoint,Token,scope);
                ClickVisibleCenter(page,"tabEquipment");
                yield return Wait(()=>!page.Require<BindingMap>("bagGrowth").gameObject.activeInHierarchy&&
                    page.Require<BindingMap>("gearBrowser").gameObject.activeInHierarchy,"Owned equipment tab did not appear.");
                yield return new WaitForSecondsRealtime(.35f);
                yield return Capture("01-equipment-current",2464,1200);
                ClickVisibleCenter(page,"tabArtifacts");
                bool emptyArtifacts=beforeArtifacts.GetAwaiter().GetResult().artifacts.Length==0;
                yield return Wait(()=>page.Require<GameText>("artifactCapacity").gameObject.activeInHierarchy&&
                    (emptyArtifacts?page.Require<GameObject>("artifactEmptyMessage").activeInHierarchy:VisibleRows(page,"artifactItems").Length>0),
                    "The actual owned artifact page (including an empty inventory) did not appear.");
                yield return new WaitForSecondsRealtime(.35f);
                yield return Capture("02-artifacts-current",2464,1200);
                var bag=page.Require<BindingMap>("bagGrowth");
                ClickVisibleCenter(page,"tabMaterials");
                yield return Wait(()=>bag.gameObject.activeInHierarchy&&bag.Require<GridLayoutGroup>("grid").transform.childCount>0,"Owned materials did not appear.");
                yield return new WaitForSecondsRealtime(.35f);
                yield return Capture("03-materials-current",2464,1200);
                string SpriteName(Image image){var sprite=image?image.sprite:null;return sprite?sprite.name:null;}
                File.WriteAllText(Path.Combine(directory,"BagIconDiagnostics.json"),Newtonsoft.Json.JsonConvert.SerializeObject(new{
                    items=beforeBag.GetAwaiter().GetResult().items.Where(row=>row.quantity>0).Select(row=>new{row.itemId,row.icon,row.quantity}),
                    icons=bag.Require<RectTransform>("icons").Cast<Transform>().Select(node=>new{name=node.name,
                        sprite=SpriteName(node.GetComponent<Image>())}),
                    detailSprite=SpriteName(bag.Require<Image>("icon")),detailEnabled=bag.Require<Image>("icon").enabled},Newtonsoft.Json.Formatting.Indented));
                ClickVisibleCenter(page,"tabTools");
                yield return Wait(()=>bag.gameObject.activeInHierarchy&&bag.Require<GameButton>("tab.all").gameObject.activeInHierarchy,"Tools tab did not appear.");
                yield return new WaitForSecondsRealtime(.35f);
                yield return Capture("04-tools-current",2464,1200);
                var afterEquipment=equipment.FetchAsync(scope.Token);
                var afterArtifacts=artifacts.FetchAsync(scope.Token);
                var afterBag=heroes.FetchGrowthBagAsync(scope.Token);
                yield return Wait(()=>afterEquipment.IsCompleted&&afterArtifacts.IsCompleted&&afterBag.IsCompleted,"Read-only final state did not load.");
                Assert.That(EquipmentIds(afterEquipment.GetAwaiter().GetResult()),Is.EqualTo(EquipmentIds(beforeEquipment.GetAwaiter().GetResult())));
                Assert.That(ArtifactIds(afterArtifacts.GetAwaiter().GetResult()),Is.EqualTo(ArtifactIds(beforeArtifacts.GetAwaiter().GetResult())));
                Assert.That(BagCounts(afterBag.GetAwaiter().GetResult()),Is.EqualTo(BagCounts(beforeBag.GetAwaiter().GetResult())));
                File.WriteAllText(Path.Combine(directory,"ReadOnlyReceipt.json"),"{\"readOnly\":true,\"width\":2464,\"height\":1200,\"pages\":4,\"inventoryIdsAndMaterialCountsUnchanged\":true}");
            }
            finally { Environment.SetEnvironmentVariable("ASTRAL_INVENTORY_CAPTURE_DIR",originalCapture); }
        }

        [UnityTest, Timeout(110000)]
        public IEnumerator AccountHeaderFollowsHomeBagAndBothArenaDirectories()
        {
            var endpoint=Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_TEST_URL");
            if(!Uri.TryCreate(endpoint,UriKind.Absolute,out var url)||!url.IsLoopback)Assert.Ignore("Requires an isolated loopback server.");
            priorEndpoint=Environment.GetEnvironmentVariable("ASTRAL_FOUNDATION_URL");
            priorSkipEntry=Environment.GetEnvironmentVariable("ASTRAL_TEST_SKIP_ENTRY");
            settingsChanged=true;
            Environment.SetEnvironmentVariable("ASTRAL_FOUNDATION_URL",endpoint);
            Environment.SetEnvironmentVariable("ASTRAL_TEST_SKIP_ENTRY","1");
            priorScene=SceneManager.GetActiveScene();
            home=EditorSceneManager.LoadSceneInPlayMode(HomePath,new LoadSceneParameters(LoadSceneMode.Additive));
            BindingMap Header(AccountHeaderPage page) => FindWindow(AccountHeader.InstancePrefix+page);
            IEnumerator Ready(string window, string key) => Wait(() =>
            {
                var map=FindWindow(window);
                if (!map) return false;
                var button=map.Require<GameButton>(key);
                return button.isActiveAndEnabled && button.IsInteractable();
            },window+" did not enable "+key);
            yield return Wait(()=>home.isLoaded && Header(AccountHeaderPage.Home) && Header(AccountHeaderPage.Home).Require<GameText>("flagsValue").text.Contains("/"),"Home did not receive the flag wallet.",25f);
            SceneManager.SetActiveScene(home);
            var flagLabel=Header(AccountHeaderPage.Home).Require<GameText>("flagsValue");
            flagLabel.ForceMeshUpdate();
            Assert.That(flagLabel.GetParsedText(),Does.Not.Contain("<color"),"Resource cap markup was visible as text.");
            yield return new WaitForSecondsRealtime(.75f);
            var attendance=FindWindow("MerurinAttendance");
            if(attendance){Click(attendance,"confirm");yield return Wait(()=>!FindWindow("MerurinAttendance"),"The calendar did not close.");}
            yield return Capture("header-home",2464,1200);
            Click(FindWindow("HomeWindow"),"bag");
            yield return Wait(()=>Header(AccountHeaderPage.Bag) && !Header(AccountHeaderPage.Bag).Require<GameText>("goldValue").text.Contains("—"),"Bag balance not ready.");
            var account=Header(AccountHeaderPage.Bag);
            Assert.That(account.Require<CanvasGroup>("mailGroup").interactable,Is.False);
            Assert.That(account.Require<CanvasGroup>("chatGroup").interactable,Is.True);
            yield return Ready("HeroInventory","tabArtifacts");
            yield return Capture("header-bag",2464,1200);
            var bag=FindWindow("HeroInventory");
            Click(bag,"tabArtifacts");
            yield return Wait(()=>account.Require<GameObject>("powderToken").activeSelf && account.Require<GameText>("powderValue").text!="—","Artifact powder did not load.");
            yield return Ready("HeroInventory","back");
            yield return Capture("header-artifacts",2464,1200);
            Click(bag,"back");
            yield return Wait(()=>FindWindow("HomeWindow") && !FindWindow("HeroInventory"),"Did not return to Home.");
            yield return Ready("HomeWindow","more");
            Click(FindWindow("HomeWindow"),"more");
            yield return Ready("HomeMoreMenu","feature.friends");
            var menu=FindWindow("HomeMoreMenu");
            yield return Wait(()=>menu.Require<RectTransform>("drawer").anchoredPosition.sqrMagnitude<.001f
                && menu.GetComponent<CanvasGroup>().blocksRaycasts,"Home menu did not finish sliding in.");
            yield return Capture("header-menu",2464,1200);
            ClickVisibleCenter(menu,"feature.friends");
            yield return Ready("FriendWindow","tab1");
            var directory=FindWindow("FriendWindow");
            yield return Wait(()=>directory.GetComponent<CanvasGroup>().blocksRaycasts
                && directory.GetComponent<CanvasGroup>().alpha>=.999f,"Friend directory did not finish opening.");
            ClickVisibleCenter(directory,"tab1");
            yield return Wait(()=>FindWindow("FriendWindow").Require<GameObject>("selected1").activeInHierarchy,
                "Friend recommendations did not open.");
            yield return Capture("header-friends",2464,1200);
            ClickVisibleCenter(FindWindow("FriendWindow"),"back");
            yield return Wait(()=>!FindWindow("FriendWindow"),"Friend directory did not close.");
            yield return Ready("HomeWindow","more");
            Click(FindWindow("HomeWindow"),"more");
            yield return Ready("HomeMoreMenu","heroes");
            Click(FindWindow("HomeMoreMenu"),"heroes");
            yield return Wait(()=>Header(AccountHeaderPage.Hero) && Header(AccountHeaderPage.Hero).Require<GameText>("energyValue").text.Contains("/") && VisibleRows(FindWindow("HeroInventory"),"rosterScroll").Length>0,"Hero header did not receive the wallet.");
            var roster=FindWindow("HeroInventory");
            yield return Ready("HeroInventory","growthHeroTab");
            yield return Capture("header-hero",2464,1200);
            Click(roster,"growthHeroTab");
            var growth=roster.Require<BindingMap>("growth");
            foreach(string section in new[]{"level","awakening","skill"})
            {
                yield return Ready("HeroInventory","growthOpen"+section);
                Click(roster,"growthOpen"+section);
                yield return Wait(()=>growth.Require<GameObject>("page").activeInHierarchy && Header(AccountHeaderPage.Growth) && Header(AccountHeaderPage.Growth).Require<GameText>("crystalsValue").text!="—","Growth did not receive the wallet.");
                yield return new WaitForSecondsRealtime(.28f);
                Assert.That(Header(AccountHeaderPage.Growth).Require<GameObject>("molaToken").activeSelf,Is.EqualTo(section=="skill"));
                yield return Capture("header-"+section,2464,1200);
                Click(growth,"back");
                yield return Wait(()=>!growth.Require<GameObject>("page").activeSelf,"Growth page stayed open.");
            }
            yield return Ready("HeroInventory","back");
            Click(roster,"back");
            yield return Wait(()=>FindWindow("HomeWindow") && !FindWindow("HeroInventory"),"Roster did not return to Home.");
            yield return Ready("HomeWindow","arena");
            Click(FindWindow("HomeWindow"),"arena");
            yield return Wait(()=>Header(AccountHeaderPage.Tower) && Header(AccountHeaderPage.Tower).Require<GameText>("flagsValue").text.Contains("/"),"Tower did not receive the flag wallet.");
            var towerFlags=Header(AccountHeaderPage.Tower).Require<GameText>("flagsValue");
            towerFlags.ForceMeshUpdate();
            Assert.That(towerFlags.GetParsedText(),Does.Not.Contain("<color"));
            yield return Ready("ArenaTower","simulation");
            yield return Capture("header-tower",2464,1200);
            Click(FindWindow("ArenaTower"),"simulation");
            yield return Wait(()=>Header(AccountHeaderPage.WorldArena) && !Header(AccountHeaderPage.WorldArena).Require<GameText>("goldValue").text.Contains("—"),"World Arena header did not load.");
            yield return Capture("header-world-arena",2464,1200);
        }

        [Test]
        public void AllEightFilmedHeaderStatesSharePrefabsAndUseTheRightWalletAndButtons()
        {
            var shared=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/AccountHeader.prefab");
            foreach(var file in new[]{("Home","HomeWindow"),("Home","HeroInventory"),("Arena","ArenaDirectory"),("Arena","ArenaTower")})
            {
                var root=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/"+file.Item1+"/Res/Prefab/"+file.Item2+".prefab");
                var headers=root.GetComponentsInChildren<BindingMap>(true).Where(m=>AccountHeader.TryGetPage(m,out _)).ToArray();
                Assert.That(headers.Length,Is.EqualTo(file.Item2=="HeroInventory"?3:file.Item2=="ArenaTower"?2:1));
                foreach(var node in headers)
                    Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(node.gameObject),Is.SameAs(shared));
            }
            var screen=UnityEngine.Object.Instantiate(shared).GetComponent<BindingMap>();
            try
            {
                foreach(AccountHeaderPage page in Enum.GetValues(typeof(AccountHeaderPage)))
                {
                    AccountHeader.ShowPage(screen,page);
                    var wanted=page switch {
                        AccountHeaderPage.Home=>"flags,energy,crystals",
                        AccountHeaderPage.ArtifactBag=>"powder,gold,crystals",
                        AccountHeaderPage.Skill=>"mola,gold,crystals",
                        AccountHeaderPage.Hero or AccountHeaderPage.Growth=>"energy,gold,crystals",
                        AccountHeaderPage.Tower or AccountHeaderPage.TowerFormation=>"flags,conquest,gold,crystals",
                        _=>"gold,crystals"
                    };
                    Assert.That(AccountHeader.WalletKeys.Where(k=>screen.Require<GameObject>(k+"Token").activeSelf),Is.EqualTo(wanted.Split(',')),page.ToString());
                    Assert.That(screen.Require<CanvasGroup>("chatGroup").interactable);
                    bool restricted=page==AccountHeaderPage.Growth||page==AccountHeaderPage.Skill||page==AccountHeaderPage.Bag||page==AccountHeaderPage.ArtifactBag;
                    Assert.That(screen.Require<CanvasGroup>("mailGroup").blocksRaycasts,Is.EqualTo(!restricted),page.ToString());
                    foreach (var action in AccountHeader.ActionKeys)
                    {
                        var group = screen.Require<CanvasGroup>(action + "Group");
                        bool currentBag = action == "bag" && (page == AccountHeaderPage.Bag || page == AccountHeaderPage.ArtifactBag);
                        bool enabled = !restricted || action == "chat" || action == "more";
                        Assert.That(group.interactable && group.blocksRaycasts, Is.EqualTo(enabled), page + "/" + action);
                        Assert.That(group.alpha, Is.EqualTo(enabled || currentBag ? 1f : .10f).Within(.015f), page + "/" + action);
                    }
                }
            }
            finally {UnityEngine.Object.DestroyImmediate(screen.gameObject);}
        }

        [UnityTest, Timeout(120000)]
        public IEnumerator BagTabsReadMaterialsAndApplyBothPotionsToEligibleOwnedHeroes()
        {
            var path=Environment.GetEnvironmentVariable("ASTRAL_BAG_FIXTURE");
            if(!File.Exists(path))Assert.Ignore("Requires an isolated bag test account.");
            var fixture=JsonUtility.FromJson<PotionFixture>(File.ReadAllText(path));
            Assert.That(Uri.TryCreate(fixture.url,UriKind.Absolute,out var endpoint) && endpoint.IsLoopback);
            using var scope=new BindingScope(CancellationToken.None);
            Task<string> Bearer(CancellationToken _) => Task.FromResult(fixture.token);
            using var heroes=new HeroInventoryApi(endpoint,Bearer,scope.Token);
            using var mail=new MailApi(endpoint,Bearer);
            var open=OpenArtifactWindow(false,scope,heroes,null,null);
            yield return Wait(()=>open.IsCompleted,"Bag did not open.");
            var page=open.GetAwaiter().GetResult();
            var bag=page.Require<BindingMap>("bagGrowth");
            var picker=page.Require<BindingMap>("bagPotionPicker");
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(picker.Require<Image>("filterGlyph").sprite),Is.EqualTo("_sorting2"));
            var live=picker.Require<RawImage>("live");
            Assert.That(live.material.GetVector("_RightFade").y,Is.LessThanOrEqualTo(1f),
                "The portrait must fade before its visible right edge.");
            // 固定布局把两个节点的锚点都归一到中心，比较窗口内的实际上下边缘。
            var skillBounds=new Vector3[4];
            var tooltipBounds=new Vector3[4];
            picker.Require<RectTransform>("skillAnchor0").GetWorldCorners(tooltipBounds);
            picker.Require<Image>("skill0").rectTransform.GetWorldCorners(skillBounds);
            Assert.That(tooltipBounds[1].y,Is.LessThan(skillBounds[0].y),"技能提示锚点应在技能图标下方。");
            BindingMap[] Rows(BindingMap owner) => owner.Require<GridLayoutGroup>("grid").transform
                .GetComponentsInChildren<BindingMap>().Where(row => row.transform.parent==owner.Require<GridLayoutGroup>("grid").transform).ToArray();
            var wallet=mail.SummaryAsync(scope.Token);
            yield return Wait(()=>wallet.IsCompleted,"Wallet did not load.");
            var header=page.GetComponentsInChildren<BindingMap>(true).Single(h=>h.name==global::AstralOath.Client.Core.NodeLabel.Format(AccountHeader.InstancePrefix+AccountHeaderPage.Bag));
            var balance=wallet.GetAwaiter().GetResult().balances;
            AccountHeader.Amount(header,"gold",balance.gold);
            AccountHeader.Amount(header,"crystals",balance.crystals);
            ClickVisibleCenter(page,"tabMaterials");
            yield return Wait(()=>Rows(bag).Length>0,"Owned materials did not appear.");
            yield return Capture("bag-materials-all",2464,1200);
            ClickVisibleCenter(bag,"tab.growth");
            foreach(var row in Rows(bag))
            {
                var face=row.Require<RectTransform>("art").Find(global::AstralOath.Client.Core.NodeLabel.Path("Penguin face")).GetComponent<BindingMap>();
                var visibleIcon=face.gameObject.activeInHierarchy ? face.Require<Image>("portrait") : row.Require<Image>("icon");
                Assert.That(visibleIcon.isActiveAndEnabled&&visibleIcon.sprite,Is.True,row.name);
            }
            Assert.That(Rows(bag).First().name,Is.EqualTo(global::AstralOath.Client.Core.NodeLabel.Format("ma_m8031")));
            var number=Rows(bag)[0].Require<GameText>("stat");
            Assert.That(number.fontStyle.HasFlag(TMPro.FontStyles.Bold),Is.False);
            yield return Capture("bag-materials",2464,1200);
            foreach(string category in new[]{"enhance","craft","currency"})
            {
                ClickVisibleCenter(bag,"tab."+category);
                Assert.That(bag.Require<Image>("lit."+category).gameObject.activeInHierarchy,Is.True);
                if(category=="craft")
                {
                    var shell=Rows(bag).Single(row=>row.name==global::AstralOath.Client.Core.NodeLabel.Format("ma_que006"));
                    Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(shell.Require<Image>("icon").sprite),Is.EqualTo("ma_que006"));
                    Assert.That(bag.Require<GameText>("name").text,Is.EqualTo("亚图斯阿纳克外壳"));
                    Assert.That(bag.Require<GameText>("category").text,Is.EqualTo("外壳"));
                    Assert.That(bag.Require<GameText>("owned").text,Does.Contain("863"));
                }
                yield return Capture("bag-materials-"+category,2464,1200);
            }
            ClickVisibleCenter(page,"tabTools");
            yield return Wait(()=>Rows(bag).Length>0,"Owned tools did not appear.");
            var read=heroes.FetchGrowthBagAsync(scope.Token);
            yield return Wait(()=>read.IsCompleted,"Could not read tools.");
            var items=read.GetAwaiter().GetResult().items;
            var ownedSnapshot=heroes.FetchAsync(scope.Token);
            yield return Wait(()=>ownedSnapshot.IsCompleted,"Could not read authoritative potion-candidate identities.");
            var ownedIds=ownedSnapshot.GetAwaiter().GetResult().heroes.Select(hero=>hero.instanceId).ToArray();
            Assert.That(ownedIds,Is.Not.Empty);
            var box=Rows(bag).FirstOrDefault(row=>row.name==global::AstralOath.Client.Core.NodeLabel.Format("sp_herobox_3"));
            if(box)
            {
                ClickVisibleCenter(box,"select");
                Assert.That(bag.Require<GameButton>("use").gameObject.activeInHierarchy, Is.True, "签到英雄券必须可以直接使用。");
                yield return Capture("bag-box-detail",2464,1200);
                var inspect=box.Require<GameButton>("select").GetComponent<GameLongPress>();
                var cursor=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current){pointerId=10};
                inspect.OnPointerDown(cursor);
                var detail=bag.Require<BindingMap>("itemTooltip");
                yield return Wait(()=>detail.gameObject.activeInHierarchy && detail.GetComponent<CanvasGroup>().alpha>=.999f,"Box detail did not finish opening.");
                Assert.That(detail.Require<GameText>("tooltipName").text,Is.EqualTo(items.Single(i=>global::AstralOath.Client.Core.NodeLabel.Format(i.itemId)==box.name).name));
                yield return Capture("bag-box-tooltip",2464,1200);
                inspect.OnPointerUp(cursor);
                yield return Wait(()=>!detail.gameObject.activeInHierarchy,"The previous box tooltip remained after releasing it.");
            }
            foreach(string action in new[]{"ascend","awaken"})
            {
                var potion=items.Single(item=>item.action==action);
                Assert.That(potion.quantity,Is.GreaterThan(0),action);
                ClickVisibleCenter(Rows(bag).Single(r=>r.name==global::AstralOath.Client.Core.NodeLabel.Format(potion.itemId)),"select");
                Assert.That(bag.Require<GameText>("name").text,Is.EqualTo(potion.name));
                if(action=="ascend")
                {
                    yield return Capture("bag-tools",2464,1200);
                    var itemRow=Rows(bag).Single(r=>r.name==global::AstralOath.Client.Core.NodeLabel.Format(potion.itemId));
                    var itemHold=itemRow.Require<GameButton>("select").GetComponent<GameLongPress>();
                    var itemPointer=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current){pointerId=9};
                    itemHold.OnPointerDown(itemPointer);
                    var itemDetail=bag.Require<BindingMap>("itemTooltip");
                    yield return Wait(()=>itemDetail.gameObject.activeInHierarchy && itemDetail.GetComponent<CanvasGroup>().alpha>=.999f &&
                        itemDetail.Require<GameText>("tooltipName").text==potion.name,"The selected potion tooltip did not finish opening.");
                    yield return Capture("bag-item-tooltip",2464,1200);
                    itemHold.OnPointerUp(itemPointer);
                }
                ClickVisibleCenter(bag,"use");
                yield return Wait(()=>picker.gameObject.activeSelf && Rows(picker).Length>0,"The potion picker had no eligible heroes.");
                yield return new WaitForSecondsRealtime(.25f);
                string originalHero=InstanceIdForRow(Rows(picker)[0].name,ownedIds);
                var beforeCancel=heroes.FetchGrowthAsync(originalHero,scope.Token);
                yield return Wait(()=>beforeCancel.IsCompleted,"Cancel fixture could not load.");
                ClickVisibleCenter(picker,"cancel");
                yield return Wait(()=>!picker.gameObject.activeSelf,"Cancel did not dismiss the potion picker.");
                var canceled=heroes.FetchGrowthAsync(originalHero,scope.Token);
                yield return Wait(()=>canceled.IsCompleted,"Cancel receipt could not load.");
                Assert.That(canceled.Result.items.Single(i=>i.itemId==potion.itemId).quantity,Is.EqualTo(potion.quantity));
                Assert.That(canceled.Result.stars,Is.EqualTo(beforeCancel.Result.stars));
                Assert.That(canceled.Result.awakenings,Is.EqualTo(beforeCancel.Result.awakenings));
                yield return Capture("bag-potion-"+action+"-cancel",2464,1200);
                ClickVisibleCenter(bag,"use");
                yield return Wait(()=>picker.gameObject.activeSelf && Rows(picker).Length>0,"The potion picker did not reopen.");
                yield return new WaitForSecondsRealtime(.25f);
                var rows=Rows(picker);
                string filterKey=action=="ascend"?"filter":"awakeningFilter";
                var filter=picker.Require<BindingMap>(filterKey);
                var sharedFilter=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/HeroRosterFilter.prefab");
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
                var nested=prefab.GetComponent<BindingMap>().Require<BindingMap>("bagPotionPicker").Require<BindingMap>(filterKey);
                Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(nested.gameObject),Is.SameAs(sharedFilter));
                ClickVisibleCenter(picker,"sort");
                yield return Wait(()=>filter.gameObject.activeInHierarchy && filter.GetComponent<CanvasGroup>()?.alpha>=.999f,
                    "Potion filter did not finish opening.");
                var elements=filter.Require<BindingMap>("element").Require<RectTransform>("options");
                ClickVisibleCenter(elements.Find(global::AstralOath.Client.Core.NodeLabel.Path("dark")).GetComponent<BindingMap>(),"button");
                Assert.That(Rows(picker).Length,Is.EqualTo(0),"No eligible fixture hero has the dark element.");
                ClickVisibleCenter(elements.Find(global::AstralOath.Client.Core.NodeLabel.Path("all")).GetComponent<BindingMap>(),"button");
                var rarity=filter.Require<BindingMap>("rarity");
                Assert.That(rarity.gameObject.activeInHierarchy,Is.EqualTo(action=="ascend"));
                if(action=="ascend")
                {
                    var options=rarity.Require<RectTransform>("options");
                    CollectionAssert.AreEqual(new[]{"all","5","4","3","2"}.Select(NodeLabel.Format),options.Cast<Transform>()
                        .Where(t=>t.gameObject.activeInHierarchy).Select(t=>t.name));
                    Assert.That(rarity.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Filter group heading")).GetComponent<GameText>().text,Is.EqualTo("级别"));
                    ClickVisibleCenter(options.Find(global::AstralOath.Client.Core.NodeLabel.Path("2")).GetComponent<BindingMap>(),"button");
                    Assert.That(Rows(picker),Is.Empty);
                    ClickVisibleCenter(options.Find(global::AstralOath.Client.Core.NodeLabel.Path("all")).GetComponent<BindingMap>(),"button");
                    ClickVisibleCenter(options.Find(global::AstralOath.Client.Core.NodeLabel.Path("3")).GetComponent<BindingMap>(),"button");
                    Assert.That(Rows(picker),Has.Length.EqualTo(1));
                    ClickVisibleCenter(options.Find(global::AstralOath.Client.Core.NodeLabel.Path("all")).GetComponent<BindingMap>(),"button");
                }
                else
                {
                    Assert.That(filter.Require<GameButton>("show_enhance").gameObject.activeInHierarchy,Is.False);
                    Assert.That(picker.Require<GameText>("order").text,Is.EqualTo("属性"));
                }
                yield return Capture("bag-filter-"+action,2464,1200);
                ClickVisibleCenter(filter,action=="ascend"?"sort_level":"sort_class");
                Assert.That(picker.Require<GameText>("order").text,Is.EqualTo(action=="ascend"?"等级":"职业"));
                ClickVisibleCenter(filter,action=="ascend"?"sort_stars":"sort_element");
                Click(filter,"close");
                yield return Wait(()=>!filter.gameObject.activeSelf,"Potion filter stayed open.");
                rows=Rows(picker);
                ClickVisibleCenter(rows[rows.Length-1],"choose");
                string heroId=InstanceIdForRow(rows[rows.Length-1].name,ownedIds);
                var skill=picker.Require<Image>("skill0");
                var gesture=skill.GetComponent<GameLongPress>();
                var tooltip=page.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Battle Inspection")).gameObject;
                var pointer=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current){pointerId=8};
                gesture.OnPointerDown(pointer);gesture.OnPointerUp(pointer);
                Assert.That(tooltip.activeSelf,Is.False);
                gesture.OnPointerDown(pointer);
                yield return Wait(()=>tooltip.activeInHierarchy && tooltip.GetComponent<CanvasGroup>().alpha>=.999f,"Held skill detail did not finish opening.");
                yield return Capture("bag-skill-"+action,2464,1200);
                gesture.OnPointerUp(pointer);
                yield return Wait(()=>!tooltip.activeSelf,"The held skill stayed open.");
                var state=heroes.FetchGrowthAsync(heroId,scope.Token);
                yield return Wait(()=>state.IsCompleted,"Selected hero could not load.");
                var before=state.GetAwaiter().GetResult();
                Assert.That(action=="ascend"?before.stars<6:before.stars==6 && before.awakenings<6,Is.True);
                yield return Capture("bag-potion-"+action,2464,1200);
                ClickVisibleCenter(picker,"confirm");
                var growth=page.Require<BindingMap>("growth");
                yield return Wait(()=>growth.Require<GameObject>("potionPrelude").activeInHierarchy,"The server-confirmed potion did not enter the promotion animation.");
                yield return new WaitForSecondsRealtime(.24f);
                yield return Capture("bag-potion-"+action+"-light",2464,1200);
                var resultPanel=growth.Require<GameObject>("result");
                yield return Wait(()=>resultPanel.activeInHierarchy && resultPanel.GetComponent<CanvasGroup>()?.alpha>=.999f,
                    "The shared promotion result did not finish opening.");
                Assert.That(picker.gameObject.activeSelf,Is.False);
                var rank=growth.Require<GameText>("resultRank").text;
                Assert.That(rank,Does.Contain((action=="ascend"?before.stars:before.awakenings).ToString()));
                Assert.That(rank,Does.Contain("6"));
                var caption=growth.Require<GameText>("resultRankCaption").text;
                Assert.That(caption,Does.Contain(action=="ascend"?"星":"觉醒"));
                yield return Capture("bag-potion-"+action+"-result",2464,1200);
                ClickVisibleCenter(growth,"closeResult");
                yield return Wait(()=>!growth.Require<GameObject>("result").activeSelf && !growth.Require<GameObject>("potionPrelude").activeSelf && bag.gameObject.activeInHierarchy,
                    "Closing the result did not restore supplies.");
                var check=heroes.FetchGrowthAsync(heroId,scope.Token);
                yield return Wait(()=>check.IsCompleted,"Could not verify the server receipt.");
                var after=check.GetAwaiter().GetResult();
                Assert.That(action=="ascend"?after.stars:after.awakenings,Is.EqualTo(6));
                Assert.That(after.items.Single(i=>i.itemId==potion.itemId).quantity,Is.EqualTo(potion.quantity-1));
                if(potion.quantity>1)Assert.That(bag.Require<GameText>("name").text,Is.EqualTo(potion.name));
                yield return Capture("bag-potion-"+action+"-inventory",2464,1200);
            }
        }
    }
}
#endif
