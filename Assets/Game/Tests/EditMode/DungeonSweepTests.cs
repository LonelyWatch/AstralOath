using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonSweepTests
    {
        const string Path = "Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab";
        BindingMap ready;
        BindingScope scope;
        DungeonPageDto page;
        DungeonUiServices services;

        // 创建真实备战预制与首次通关后已解锁扫荡的目录。无参数，返回 void，供每项用例独立使用。
        [SetUp] public void SetUp()
        {
            ready = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Path)).GetComponent<BindingMap>();
            ((RectTransform)ready.transform).sizeDelta = new Vector2(1920, 1080);
            scope = new BindingScope(CancellationToken.None);
            page = JsonUtility.FromJson<DungeonPageDto>(@"{""revision"":73,""sweepRequiredWins"":1,""sweepRank"":1,""sweepLimit"":100,
                ""rank"":10,""energy"":15,""stages"":[{""id"":""gold_1"",""displayName"":""Gold 1"",""typeId"":""gold"",
                ""energyCost"":4,""unlockRank"":1,""battleAvailable"":true,""unlocked"":true,
                ""cleared"":true,""sweepUnlocked"":true,""sweepStreak"":0,""fixedRewards"":[]}]}");
            services = new DungeonUiServices
            {
                ReadPage = _ => Task.FromResult(page),
                ReadHeroes = _ => Task.FromResult(new[]{new DungeonHeroDto{instanceId="a",templateId="c1001",name="A",level=1,stars=3}}),
                ReadSquads = _ => Task.FromResult(new DungeonSquadsDto{selectedSquad=1,
                    squads=new[]{new DungeonSquadDto{number=1,name="First",heroInstanceIds=new[]{"a","","",""}}}}),
                ReadEnemies = (_, __) => Task.FromResult(Array.Empty<DungeonEnemyDto>()),
                CreateFormationRendering = (_, __, ___) => Task.FromResult(new FormationRendering{ShowTeam=_=>{}})
            };
        }

        [TearDown] public void TearDown()
        {
            scope?.Dispose();
            if (ready) Object.DestroyImmediate(ready.gameObject);
        }

        IEnumerator Open()
        {
            var view = new DungeonReady(ready);
            var open = new DungeonReadyBinder(view, new Copy(), services, () => Task.CompletedTask)
                .OpenAsync(scope, page.stages[0]);
            while (!open.IsCompleted) yield return null;
            open.GetAwaiter().GetResult();
            // The shared banner uses persistent one-shot audio in PlayMode only.
            var panel = ready.Require<BindingMap>("sweepPanel");
            panel.Require<GameButton>("cancel").FeedbackSound = GameUiFeedback.Sound.Silent;
            panel.Require<GameButton>("confirm").FeedbackSound = GameUiFeedback.Sound.Silent;
            var button = ready.Require<GameButton>("sweep");
            Assert.That(button.isActiveAndEnabled && button.interactable, Is.True);
            button.onClick.Invoke();
        }

        [TestCase(1280,960)]
        [TestCase(1920,1080)]
        [TestCase(2560,1080)]
        public void HeadingStaysBetweenBackAndHelpOnTheSameHeaderLine(int width, int height)
        {
            var root = (RectTransform)ready.transform;
            root.sizeDelta = new Vector2(width, height);
            ready.gameObject.SetActive(true);
            ready.Require<RectTransform>("layout").localScale = Vector3.one * Mathf.Min(width/1920f, height/1080f);
            var title = ready.Require<GameText>("title").rectTransform;
            var back = (RectTransform)ready.Require<GameButton>("back").transform;
            var help = (RectTransform)ready.Require<BindingMap>("header").Require<GameButton>("help").transform;
            Rect Area(RectTransform item)
            {
                var corners = new Vector3[4];
                item.GetWorldCorners(corners);
                var a = root.InverseTransformPoint(corners[0]);
                var b = root.InverseTransformPoint(corners[2]);
                return Rect.MinMaxRect(a.x, a.y, b.x, b.y);
            }
            var label = Area(title);
            Assert.That(label.center.y, Is.EqualTo(Area(back).center.y).Within(.5f));
            Assert.That(label.center.y, Is.EqualTo(Area(help).center.y).Within(.5f));
            Assert.That(label.xMin, Is.GreaterThan(Area(back).xMax));
            Assert.That(label.xMax, Is.LessThan(Area(help).xMin));
        }

        [Test] public void SweepUsesTheQuickBattleButtonFromTheReadyScreen()
        {
            var button = ready.Require<GameButton>("sweep");
            var icon = ready.Require<Image>("sweepIcon");
            Assert.That(icon.transform.parent, Is.EqualTo(button.transform));
            Assert.That(icon.raycastTarget, Is.False);
            Assert.That(icon.preserveAspect, Is.True);
            Assert.That(SourceAssetKey.Of(icon.sprite), Is.EqualTo("icon_menu_quick"));
            Assert.That(SourceAssetKey.Of(((Image)button.targetGraphic).sprite), Is.EqualTo("_btn_small_black"));
            Assert.That(SourceAssetKey.Of(button.spriteState.pressedSprite), Is.EqualTo("_btn_small_black_p"));
            Assert.That(ready.Require<GameText>("sweepLabel").gameObject.activeSelf, Is.False);
            Assert.That(((RectTransform)button.transform).sizeDelta, Is.EqualTo(new Vector2(97.5f, 102)));
            Assert.That(icon.rectTransform.sizeDelta, Is.EqualTo(new Vector2(84, 84)));
        }

        [TestCase(1280,960)]
        [TestCase(1920,1080)]
        [TestCase(2560,1080)]
        public void SharedSweepBannerReachesBothScreenEdgesEvenWhenTheFormationIsLetterboxed(int width, int height)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>();
            var original = source.Require<BindingMap>("sweepPanel").Require<BindingMap>("banner");
            Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(original.gameObject),
                Is.EqualTo("Assets/Game/Common/Res/Prefab/SourceConfirmation.prefab"));
            var panel = ready.Require<BindingMap>("sweepPanel");
            var banner = panel.Require<BindingMap>("banner");
            Assert.That(panel.Require<GameButton>("confirm"), Is.SameAs(banner.Require<GameButton>("confirm")));
            Assert.That(panel.Require<GameButton>("cancel"), Is.SameAs(banner.Require<GameButton>("cancel")));
            var root = (RectTransform)ready.transform;
            root.sizeDelta = new Vector2(width, height);
            ready.Require<RectTransform>("layout").localScale = Vector3.one * Mathf.Min(width/1920f, height/1080f);
            var surface = banner.Require<Image>("surface");
            Assert.That(surface.type, Is.EqualTo(Image.Type.Sliced));
            Assert.That(surface.sprite, Is.Not.Null);
            var corners = new Vector3[4];
            surface.rectTransform.GetWorldCorners(corners);
            Assert.That(root.InverseTransformPoint(corners[0]).x, Is.EqualTo(root.rect.xMin).Within(.5f));
            Assert.That(root.InverseTransformPoint(corners[2]).x, Is.EqualTo(root.rect.xMax).Within(.5f));
        }

        // 验证一级玩家首次通关前只能看说明，首次通关即能选次数。无参数，返回 IEnumerator 推进备战页。
        [UnityTest] public IEnumerator FirstRankUnlocksAfterOneClear()
        {
            page.rank = 1;
            var stage = page.stages[0];
            stage.cleared = stage.sweepUnlocked = false;
            yield return Open();
            Assert.That(ready.Require<Image>("sweepIcon").color.r, Is.LessThan(.5f));
            var panel = ready.Require<BindingMap>("sweepPanel");
            Assert.That(panel.gameObject.activeInHierarchy, Is.True);
            Assert.That(panel.Require<GameText>("summary").text, Is.EqualTo("首次通关本关后即可扫荡。"));
            Assert.That(panel.Require<BindingMap>("quantity").gameObject.activeInHierarchy, Is.False);
            Assert.That(panel.Require<GameButton>("confirm").gameObject.activeInHierarchy, Is.False);
            Assert.That(((RectTransform)panel.Require<GameButton>("cancel").transform).anchoredPosition.x, Is.Zero);
            Assert.That(panel.Require<GameText>("summary"), Is.SameAs(panel.Require<BindingMap>("banner").Require<GameText>("body")));
            stage.sweepStreak = 1;
            stage.cleared = stage.sweepUnlocked = true;
            panel.Require<GameButton>("cancel").onClick.Invoke();
            Assert.That(ready.Require<Image>("sweepIcon").color, Is.EqualTo(Color.white));
            ready.Require<GameButton>("sweep").onClick.Invoke();
            var cancel = (RectTransform)panel.Require<GameButton>("cancel").transform;
            var confirm = (RectTransform)panel.Require<GameButton>("confirm").transform;
            Assert.That(confirm.gameObject.activeInHierarchy, Is.True);
            Assert.That(cancel.anchoredPosition.x, Is.EqualTo(-confirm.anchoredPosition.x));
            Assert.That(cancel.anchoredPosition.x, Is.LessThan(0));
        }

        // 验证历史通关资格不依赖连胜相关字段，体力上限仍生效。无参数，返回 IEnumerator 推进备战页。
        [UnityTest] public IEnumerator PreviousUnlockSurvivesStreakResetAndSliderRespectsAvailableEnergy()
        {
            page.rank = 1;
            page.sweepRequiredWins = 0;
            yield return Open();
            var panel = ready.Require<BindingMap>("sweepPanel");
            var quantity = panel.Require<BindingMap>("quantity");
            var slider = quantity.Require<Slider>("slider");
            Assert.That(slider.isActiveAndEnabled, Is.True);
            Assert.That(slider.minValue, Is.EqualTo(1));
            Assert.That(slider.maxValue, Is.EqualTo(3));
            quantity.Require<GameButton>("maximum").onClick.Invoke();
            Assert.That(slider.value, Is.EqualTo(3));
            Assert.That(panel.Require<GameText>("cost").text, Is.EqualTo("12 / 15"));
            panel.Require<GameButton>("close").onClick.Invoke();
            Assert.That(panel.gameObject.activeSelf, Is.False);
            ready.Require<GameButton>("sweep").onClick.Invoke();
            Assert.That(slider.value, Is.EqualTo(1));
        }

        [UnityTest] public IEnumerator ServerBatchCapAndRightEdgeAreRespected()
        {
            page.energy = 10000;
            yield return Open();
            var quantity = ready.Require<BindingMap>("sweepPanel").Require<BindingMap>("quantity");
            Assert.That(quantity.Require<Slider>("slider").maxValue, Is.EqualTo(100));
            var next = (RectTransform)ready.Require<GameButton>("sweep").transform;
            var start = ready.Require<BindingMap>("formation").Require<GameButton>("confirm").transform;
            var outer = ready.Require<RectTransform>("layout");
            var startBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(outer, start.parent);
            var sweepBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(outer, next);
            Assert.That(sweepBounds.min.x, Is.GreaterThan(startBounds.max.x));
            Assert.That(sweepBounds.max.x, Is.LessThanOrEqualTo(outer.rect.xMax));
            Assert.That(sweepBounds.center.y, Is.EqualTo(startBounds.center.y).Within(2));
        }

        // 验证高等级和其他关卡的通关不能解锁本关。无参数，返回 IEnumerator 推进备战页。
        [UnityTest] public IEnumerator CurrentStageMustHaveEarnedItsOwnUnlock()
        {
            page.rank = 70;
            var stage = page.stages[0];
            stage.cleared = stage.sweepUnlocked = false;
            page.stages = new[] { stage, new DungeonStageDto { id = "gold_2", cleared = true, sweepUnlocked = true } };
            yield return Open();
            var panel = ready.Require<BindingMap>("sweepPanel");
            Assert.That(panel.Require<GameText>("summary").text, Is.EqualTo("首次通关本关后即可扫荡。"));
            Assert.That(panel.Require<GameButton>("confirm").gameObject.activeSelf, Is.False);
            panel.Require<GameButton>("cancel").onClick.Invoke();
            Assert.That(panel.gameObject.activeSelf, Is.False);
        }

        // 目录出现旧资格时，服务端拒绝后必须停止购买并提示刷新。无参数，返回 IEnumerator 推进请求回调。
        [UnityTest] public IEnumerator RejectedUnlockClosesPurchaseAndDoesNotInventProgress()
        {
            services.Sweep = (_, __, ___) => throw new System.IO.IOException("dungeon_sweep_locked");
            yield return Open();
            var panel = ready.Require<BindingMap>("sweepPanel");
            panel.Require<GameButton>("confirm").onClick.Invoke();
            Assert.That(panel.Require<GameText>("summary").text, Is.EqualTo("本关尚未解锁扫荡，请重新进入关卡查看通关状态。"));
            Assert.That(panel.Require<GameButton>("confirm").gameObject.activeSelf, Is.False);
            Assert.That(panel.Require<BindingMap>("quantity").gameObject.activeSelf, Is.False);
            panel.Require<GameButton>("cancel").onClick.Invoke();
            Assert.That(ready.Require<Image>("sweepIcon").color.r, Is.LessThan(.5f));
        }

        [UnityTest] public IEnumerator DoublePressSendsOneCommandAndDisplaysTheReceiptAfterClosingThePicker()
        {
            var pending = new TaskCompletionSource<DungeonSweepResult>();
            int sent = 0, shown = 0;
            long header = -1;
            services.ShowEnergy = (map, amount, cap) => header = amount;
            DungeonSweepRequest body = null;
            services.Sweep = (stage, request, ct) => { ++sent; body = request; return pending.Task; };
            yield return Open();
            var panel = ready.Require<BindingMap>("sweepPanel");
            var quantity = panel.Require<BindingMap>("quantity");
            quantity.Require<GameButton>("maximum").onClick.Invoke();
            var confirm = panel.Require<GameButton>("confirm");
            confirm.onClick.Invoke();
            confirm.onClick.Invoke();
            panel.Require<GameButton>("close").onClick.Invoke();
            Assert.That(panel.gameObject.activeSelf, Is.True, "Cannot tear down the operation in flight.");
            Assert.That(quantity.Require<Slider>("slider").interactable, Is.False);
            Assert.That(sent, Is.EqualTo(1));
            Assert.That(body.count, Is.EqualTo(3));
            Assert.That(body.revision, Is.EqualTo(73));
            Assert.That(Guid.TryParseExact(body.requestId, "N", out _), Is.True);
            bool ownerAlive = false, closedBeforeReceipt = false;
            pending.SetResult(new DungeonSweepResult
            {
                rank=11, energy=2, naturalEnergyCap=104,
                ShowRewards = owner =>
                {
                    ++shown;
                    ownerAlive = !owner.Token.IsCancellationRequested;
                    closedBeforeReceipt = !panel.gameObject.activeSelf;
                    return Task.CompletedTask;
                }
            });
            yield return null;
            Assert.That(shown, Is.EqualTo(1));
            Assert.That(ownerAlive && closedBeforeReceipt, Is.True);
            Assert.That(page.rank, Is.EqualTo(11));
            Assert.That(header, Is.EqualTo(2));
            var team = ready.Require<BindingMap>("formation");
            Assert.That(team.Require<GameText>("flagCost").text, Is.EqualTo("4/2"));
            Assert.That(team.Require<GameButton>("confirm").interactable, Is.False);
            ready.Require<GameButton>("sweep").onClick.Invoke();
            Assert.That(panel.Require<GameText>("summary").text, Is.EqualTo("dungeon.sweep.energy"));
            Assert.That(panel.Require<GameButton>("confirm").gameObject.activeSelf, Is.False);
        }

        [UnityTest] public IEnumerator LostResponseRetriesTheSameReceiptEvenAfterTheQuantityDialogWasReopened()
        {
            int calls = 0, shown = 0;
            string first = null, retry = null;
            services.Sweep = (stage, request, ct) =>
            {
                ++calls;
                if (calls == 1)
                {
                    first = JsonUtility.ToJson(request);
                    throw new System.IO.IOException("request_timeout");
                }
                retry = JsonUtility.ToJson(request);
                services.ReadPage = _ => Task.FromResult(new DungeonPageDto{rank=10,energy=7,naturalEnergyCap=100});
                return Task.FromResult(new DungeonSweepResult{rank=10,energy=7,naturalEnergyCap=100,
                    ShowRewards = _ => { ++shown; return Task.CompletedTask; }});
            };
            yield return Open();
            var panel = ready.Require<BindingMap>("sweepPanel");
            var quantity = panel.Require<BindingMap>("quantity");
            quantity.Require<GameButton>("plus").onClick.Invoke();
            panel.Require<GameButton>("confirm").onClick.Invoke();
            Assert.That(panel.Require<GameText>("summary").text, Is.EqualTo("dungeon.sweep.retry"));
            Assert.That(page.energy, Is.EqualTo(15));
            panel.Require<GameButton>("cancel").onClick.Invoke();
            ready.Require<GameButton>("sweep").onClick.Invoke();
            Assert.That(quantity.Require<Slider>("slider").value, Is.EqualTo(2));
            Assert.That(quantity.Require<Slider>("slider").interactable, Is.False);
            panel.Require<GameButton>("confirm").onClick.Invoke();
            Assert.That(calls, Is.EqualTo(2));
            Assert.That(retry, Is.EqualTo(first));
            Assert.That(shown, Is.EqualTo(1));
            Assert.That(page.energy, Is.EqualTo(7));
        }

        // Each page gets a fresh services object. Navigation owns the account and realm.
        sealed class Login : IAssetService
        {
            readonly object navigation;
            const System.Reflection.BindingFlags Flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            public Login()
            {
                var type = System.Reflection.Assembly.Load("AstralOath.Client.FoundationDemo")
                    .GetType("AstralOath.Client.FoundationDemo.StartupNavigation", true);
                navigation = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
                type.GetField("assets", Flags).SetValue(navigation, this);
                type.GetField("locale", Flags).SetValue(navigation, new Copy());
            }
            public Task<T> LoadAsync<T>(string address, BindingScope owner) where T : Object
            {
                var path = address == DungeonUiArt.Address ? "Res/DungeonArt.asset" : "Configs/Labels.json";
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Dungeons/" + path));
            }
            public DungeonUiServices Compose(BindingScope owner)
            {
                var method = navigation.GetType().GetMethod("DungeonServices", Flags);
                var task = (Task<(DungeonUiServices Services, ILocaleService Copy)>)method.Invoke(navigation, new object[]{owner,false});
                Assert.That(task.IsCompleted, Is.True);
                return task.GetAwaiter().GetResult().Services;
            }
        }

        IEnumerator Reenter(Login login)
        {
            scope.Dispose();
            Object.DestroyImmediate(ready.gameObject);
            ready = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Path)).GetComponent<BindingMap>();
            scope = new BindingScope(CancellationToken.None);
            var previous = services;
            services = login.Compose(scope);
            Assert.That(services, Is.Not.SameAs(previous));
            services.ReadPage = previous.ReadPage;
            services.ReadSquads = previous.ReadSquads;
            services.ReadHeroes = previous.ReadHeroes;
            services.ReadEnemies = previous.ReadEnemies;
            services.Sweep = previous.Sweep;
            services.CreateFormationRendering = previous.CreateFormationRendering;
            services.BindFormationFilter = null;
            services.BindFormationPortrait = null;
            services.Art = null;
            yield return Open();
        }

        [UnityTest] public IEnumerator LostReceiptOutlivesThePageAndIgnoresNewPriceRevisionAndDepletedEnergy()
        {
            var login = new Login();
            int requests = 0, notices = 0;
            string first = null, retry = null;
            services.Sweep = (stage, request, ct) =>
            {
                ++requests;
                if (requests == 1)
                {
                    first = JsonUtility.ToJson(request);
                    throw new System.IO.IOException("request_timeout");
                }
                retry = JsonUtility.ToJson(request);
                // Another stage spent more energy after this old receipt was committed.
                return Task.FromResult(new DungeonSweepResult{rank=10,energy=11,naturalEnergyCap=100,
                    ShowRewards = _ => { ++notices; return Task.CompletedTask; }});
            };
            yield return Reenter(login);
            var panel = ready.Require<BindingMap>("sweepPanel");
            panel.Require<BindingMap>("quantity").Require<GameButton>("maximum").onClick.Invoke();
            panel.Require<GameButton>("confirm").onClick.Invoke();
            Assert.That(requests, Is.EqualTo(1));
            page.energy = 3;
            page.revision = 77;
            page.stages[0].energyCost = 20;
            yield return Reenter(login);
            Assert.That(requests, Is.EqualTo(1), "Reopening must not submit a new spend.");
            panel = ready.Require<BindingMap>("sweepPanel");
            Assert.That(panel.Require<GameText>("summary").text, Is.EqualTo("dungeon.sweep.retry"));
            var slider = panel.Require<BindingMap>("quantity").Require<Slider>("slider");
            Assert.That(slider.value, Is.EqualTo(3));
            Assert.That(slider.interactable, Is.False);
            Assert.That(panel.Require<GameText>("cost").text, Is.EqualTo("original 3 / 12"));
            panel.Require<GameButton>("confirm").onClick.Invoke();
            Assert.That(retry, Is.EqualTo(first));
            Assert.That(retry, Does.Not.Contain("expectedEnergyCost"));
            Assert.That(page.energy, Is.EqualTo(3), "A recovered receipt must not roll back the live balance.");
            Assert.That(notices, Is.EqualTo(1));
            yield return Reenter(login);
            Assert.That(ready.Require<BindingMap>("sweepPanel").Require<GameText>("summary").text, Is.EqualTo("dungeon.sweep.energy"));
            Assert.That(requests, Is.EqualTo(2));
        }

        [UnityTest] public IEnumerator PendingSweepIsIsolatedByLoginAndStageUntilAnExplicitRetry()
        {
            var firstLogin = new Login();
            int calls = 0;
            services.Sweep = (_, __, ___) => { ++calls; throw new System.IO.IOException("network_unavailable"); };
            yield return Reenter(firstLogin);
            ready.Require<BindingMap>("sweepPanel").Require<GameButton>("confirm").onClick.Invoke();
            yield return Reenter(new Login());
            Assert.That(ready.Require<BindingMap>("sweepPanel").Require<GameText>("summary").text, Is.EqualTo("Gold 1"));
            page.stages[0].id = "gold_2";
            yield return Reenter(firstLogin);
            Assert.That(ready.Require<BindingMap>("sweepPanel").Require<GameText>("summary").text, Is.EqualTo("Gold 1"));
            page.stages[0].id = "gold_1";
            yield return Reenter(firstLogin);
            Assert.That(ready.Require<BindingMap>("sweepPanel").Require<GameText>("summary").text, Is.EqualTo("dungeon.sweep.retry"));
            Assert.That(calls, Is.EqualTo(1));
        }

        [UnityTest] public IEnumerator ARejectedRetryCannotTurnIntoANewPurchaseWithoutANewPicker()
        {
            var login = new Login();
            int calls = 0;
            services.Sweep = (_, __, ___) =>
            {
                ++calls;
                throw new System.IO.IOException(calls == 1 ? "request_timeout" : "dungeon_config_changed");
            };
            yield return Reenter(login);
            ready.Require<BindingMap>("sweepPanel").Require<GameButton>("confirm").onClick.Invoke();
            page.revision = 74;
            yield return Reenter(login);
            var panel = ready.Require<BindingMap>("sweepPanel");
            var retry = panel.Require<GameButton>("confirm");
            retry.onClick.Invoke();
            Assert.That(panel.Require<GameText>("summary").text, Is.EqualTo("dungeon.sweep.unavailable"));
            Assert.That(retry.gameObject.activeSelf, Is.False);
            retry.onClick.Invoke();
            panel.Require<GameButton>("cancel").onClick.Invoke();
            ready.Require<GameButton>("sweep").onClick.Invoke();
            Assert.That(panel.Require<GameText>("summary").text, Is.EqualTo("Gold 1"));
            Assert.That(panel.Require<BindingMap>("quantity").Require<Slider>("slider").interactable, Is.True);
            Assert.That(calls, Is.EqualTo(2));
        }

        [UnityTest] public IEnumerator RejectedBatchCanBeReducedWithoutGrantingOrChargingAnything()
        {
            services.Sweep = (_, __, ___) => throw new System.IO.IOException("equipment_inventory_full");
            yield return Open();
            var panel = ready.Require<BindingMap>("sweepPanel");
            var quantity = panel.Require<BindingMap>("quantity");
            quantity.Require<GameButton>("maximum").onClick.Invoke();
            panel.Require<GameButton>("confirm").onClick.Invoke();
            Assert.That(panel.Require<GameText>("summary").text, Is.EqualTo("dungeon.sweep.inventory"));
            Assert.That(quantity.Require<Slider>("slider").interactable, Is.True);
            quantity.Require<GameButton>("minus").onClick.Invoke();
            Assert.That(panel.Require<GameText>("cost").text, Is.EqualTo("8 / 15"));
            Assert.That(page.energy, Is.EqualTo(15));
            Assert.That(panel.gameObject.activeSelf, Is.True);
        }

        [UnityTest] public IEnumerator AResponseAfterLeavingThePageCannotPushARewardOverAnotherWindow()
        {
            int shown = 0;
            var pending = new TaskCompletionSource<DungeonSweepResult>();
            CancellationToken token = default;
            services.Sweep = (_, __, ct) => { token = ct; return pending.Task; };
            yield return Open();
            ready.Require<BindingMap>("sweepPanel").Require<GameButton>("confirm").onClick.Invoke();
            scope.Dispose();
            Assert.That(token.IsCancellationRequested, Is.True);
            pending.SetResult(new DungeonSweepResult{rank=10,energy=11,naturalEnergyCap=100,
                ShowRewards = _ => { ++shown; return Task.CompletedTask; }});
            yield return null;
            Assert.That(page.energy, Is.EqualTo(15));
            Assert.That(shown, Is.Zero);
        }

        [UnityTest] public IEnumerator LossUsesRefundInTheReceiptAndDoesNotRecalculateItLocally()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReward.prefab");
            var root = Object.Instantiate(source);
            using var receiptScope = new BindingScope(CancellationToken.None);
            try
            {
                var map = root.GetComponent<BindingMap>();
                var receipt = new DungeonRewardDto{battleId="lost",outcome="enemy_win",rank=10,energyRefund=3};
                var open = new DungeonRewardBinder(new DungeonReward(map),new Copy(),services,()=>Task.CompletedTask)
                    .OpenAsync(receiptScope, receipt);
                while (!open.IsCompleted) yield return null;
                open.GetAwaiter().GetResult();
                var title = map.Require<GameText>("title");
                Assert.IsTrue(title.gameObject.activeInHierarchy);
                Assert.That(title.text, Is.EqualTo("refund 3"));
                Assert.IsFalse(map.Require<GameObject>("rewardPane").activeSelf);
            }
            finally { receiptScope.Dispose(); Object.DestroyImmediate(root); }
        }

        sealed class Copy : ILocaleService
        {
            readonly JToken labels = JObject.Parse(System.IO.File.ReadAllText("Assets/Game/Modules/Dungeons/Configs/Labels.json"))["rows"];
            public string TextLocale => "zh-CN";
            public string VoiceLocale => "ja-JP";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string locale) { }
            public void SelectVoice(string locale) { }
            // 为测试提供可区分的文案模板。key（string）为稳定键，返回 string 格式串或原键。
            public string Resolve(string key) => key switch
            {
                "dungeon.sweep.requirements" or "dungeon.sweep.locked" => (string)labels.Single(row => (string)row["key"] == key)["text"],
                "dungeon.sweep.cost" => "{0} / {1}",
                "dungeon.refund" => "refund {0}",
                "dungeon.sweep.original" => "original {0} / {1}",
                _ => key
            };
        }
    }
}
