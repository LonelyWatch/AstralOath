#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed partial class HeroInventoryOnlineTests
    {
        [UnityTest]
        public IEnumerator EquipmentManagerKeepsSixWornSlotsAndSourceSetDetailsAligned()
        {
            if (!Uri.TryCreate(Environment.GetEnvironmentVariable("ASTRAL_EQUIPMENT_TEST_URL"),UriKind.Absolute,out var endpoint) || !endpoint.IsLoopback)
                Assert.Ignore("Requires the isolated training equipment service.");
            using var scope = new AstralOath.Client.Core.BindingScope(CancellationToken.None);
            using var arena = new Arena.ArenaApi(endpoint,scope.Token);
            var login = arena.GetSessionTokenAsync("Six slots QA",scope.Token);
            yield return Wait(() => login.IsCompleted,"Guest login did not complete.");
            string bearer = login.GetAwaiter().GetResult();
            Task<string> Token(CancellationToken _) => Task.FromResult(bearer);
            using var heroes = new HeroInventoryApi(endpoint,Token,scope.Token);
            using var equipment = new EquipmentInventoryApi(endpoint,Token,scope.Token);
            var roster = heroes.FetchAsync(scope.Token);
            var read = equipment.FetchAsync(scope.Token);
            yield return Wait(() => roster.IsCompleted && read.IsCompleted,"Could not read the training account.");
            var hero = roster.GetAwaiter().GetResult().heroes[0];
            var snapshot = read.GetAwaiter().GetResult();
            var slots = new[] { "weapon","helmet","armor","necklace","ring","boots" };
            foreach (string slot in slots)
            {
                var item = snapshot.items.First(value => value.slot == slot);
                var equip = equipment.ChangeAsync("equip",Guid.NewGuid().ToString("N"),hero.instanceId,item.instanceId,slot,snapshot.version,scope.Token);
                yield return Wait(() => equip.IsCompleted,"Could not prepare the worn " + slot + ".");
                snapshot = equip.GetAwaiter().GetResult();
            }
            var opening = OpenArtifactWindow(true,scope,heroes,null,null,equipment);
            yield return Wait(() => opening.IsCompleted,"Could not open six-slot equipment management.");
            var page = opening.GetAwaiter().GetResult();
            Click(page,"gearManage");
            var browser = page.Require<BindingMap>("gearBrowser");
            foreach (string slot in slots)
            {
                Assert.That(browser.Require<BindingMap>("manageCurrent_" + slot).Require<Image>("item").enabled,Is.True,slot);
                Assert.That(browser.Require<BindingMap>("managePreview_" + slot).Require<BindingMap>("wornCard").GetComponent<CanvasGroup>().alpha,Is.EqualTo(.45f));
            }
            yield return Capture("equipment-manager-six-worn",1478,720);
            var replacement = snapshot.items.Single(value => value.slot == "weapon" && string.IsNullOrEmpty(value.equippedHeroId));
            Click(VisibleRows(browser,"items").Single(row => row.name == global::AstralOath.Client.Core.NodeLabel.Format(replacement.instanceId)),"select");
            Assert.That(browser.Require<GameText>("manageSetEffect").text,Does.Contain("12%"));
            Assert.That(browser.Require<GameText>("manageSet").text,Does.Contain("(3/2)"),
                "Candidate details must count the target hero's proposed pieces, not the unowned candidate's former wearer.");
            foreach (string slot in slots)
                Assert.That(browser.Require<BindingMap>("managePreview_" + slot).Require<Image>("item").isActiveAndEnabled,Is.True,slot);
            yield return Capture("equipment-manager-six-preview",1478,720);
            yield return Capture("equipment-manager-six-preview-1080p",1920,1080);
            Click(browser,"manageReset");
            Assert.That(browser.Require<GameObject>("detail").activeSelf,Is.False);
            Assert.That(browser.Require<BindingMap>("manageCurrent_weapon").Require<Image>("item").isActiveAndEnabled,Is.True);
        }

        [UnityTest]
        public IEnumerator ManagementTransferConfirmationShowsEveryNoteAndCancelsWithoutMutation()
        {
            var url = Environment.GetEnvironmentVariable("ASTRAL_EQUIPMENT_TEST_URL");
            if (!Uri.TryCreate(url,UriKind.Absolute,out var endpoint) || !endpoint.IsLoopback)
                Assert.Ignore("Requires the isolated training equipment service.");
            using var scope = new AstralOath.Client.Core.BindingScope(CancellationToken.None);
            using var arena = new Arena.ArenaApi(endpoint,scope.Token);
            var login = arena.GetSessionTokenAsync("Gear transfer QA",scope.Token);
            yield return Wait(() => login.IsCompleted,"Guest login did not complete.");
            string bearer = login.GetAwaiter().GetResult();
            Task<string> Token(CancellationToken _) => Task.FromResult(bearer);
            using var heroes = new HeroInventoryApi(endpoint,Token,scope.Token);
            using var equipment = new EquipmentInventoryApi(endpoint,Token,scope.Token);
            var roster = heroes.FetchAsync(scope.Token);
            var read = equipment.FetchAsync(scope.Token);
            yield return Wait(() => roster.IsCompleted && read.IsCompleted,"Could not read the training account.");
            var owned = roster.GetAwaiter().GetResult().heroes;
            var inventory = read.GetAwaiter().GetResult();
            var weapons = inventory.items.Where(item => item.slot == "weapon").ToArray();
            var first = equipment.ChangeAsync("equip",Guid.NewGuid().ToString("N"),owned[0].instanceId,
                weapons[0].instanceId,"weapon",inventory.version,scope.Token);
            yield return Wait(() => first.IsCompleted,"Could not equip the first hero.");
            var second = equipment.ChangeAsync("equip",Guid.NewGuid().ToString("N"),owned[1].instanceId,
                weapons[1].instanceId,"weapon",first.GetAwaiter().GetResult().version,scope.Token);
            yield return Wait(() => second.IsCompleted,"Could not equip the second hero.");
            long version = second.GetAwaiter().GetResult().version;
            var opening = OpenArtifactWindow(true,scope,heroes,null,null,equipment);
            yield return Wait(() => opening.IsCompleted,"Could not open equipment management.");
            var page = opening.GetAwaiter().GetResult();
            Click(page,"gearManage");
            var browser = page.Require<BindingMap>("gearBrowser");
            Click(VisibleRows(browser,"items").Single(row => row.name == global::AstralOath.Client.Core.NodeLabel.Format(weapons[1].instanceId)),"select");
            Click(browser,"apply");
            yield return new WaitForSecondsRealtime(.4f);
            var notes = browser.Require<GameText>("manageChange");
            Assert.That(notes.text.Split('\n').Length,Is.GreaterThanOrEqualTo(2));
            Canvas.ForceUpdateCanvases();
            notes.ForceMeshUpdate();
            Assert.That(notes.isTextOverflowing,Is.False,"Replacement and transfer notes must both be readable.");
            yield return Capture("equipment-manager-transfer-confirm",1478,720);
            Click(browser,"manageCancel");
            read = equipment.FetchAsync(scope.Token);
            yield return Wait(() => read.IsCompleted,"Could not verify cancelled transfer.");
            var after = read.GetAwaiter().GetResult();
            Assert.That(after.version,Is.EqualTo(version));
            Assert.That(after.items.Single(item => item.instanceId == weapons[0].instanceId).equippedHeroId,Is.EqualTo(owned[0].instanceId));
            Assert.That(after.items.Single(item => item.instanceId == weapons[1].instanceId).equippedHeroId,Is.EqualTo(owned[1].instanceId));
        }

        [UnityTest]
        public IEnumerator WornBagFiltersOpensTheWearerAndReturnsToItsRows()
        {
            string url = Environment.GetEnvironmentVariable("ASTRAL_EQUIPMENT_TEST_URL");
            if (!Uri.TryCreate(url, UriKind.Absolute, out var endpoint) || !endpoint.IsLoopback)
                Assert.Ignore("Requires a loopback service with training equipment.");
            using var scope = new AstralOath.Client.Core.BindingScope(CancellationToken.None);
            using var arena = new Arena.ArenaApi(endpoint, scope.Token);
            var login = arena.GetSessionTokenAsync("Worn bag QA", scope.Token);
            yield return Wait(() => login.IsCompleted, "Guest login did not complete.");
            string bearer = login.GetAwaiter().GetResult();
            Task<string> Token(CancellationToken _) => Task.FromResult(bearer);
            using var heroes = new HeroInventoryApi(endpoint, Token, scope.Token);
            using var api = new EquipmentInventoryApi(endpoint, Token, scope.Token);
            var opening = OpenArtifactWindow(false, scope, heroes, null, null, api);
            yield return Wait(() => opening.IsCompleted, "The worn bag did not open.");
            var page = opening.GetAwaiter().GetResult();
            var filters = page.Require<BindingMap>("wornFilters");
            Click(page, "bagSort");
            Assert.That(filters.gameObject.activeInHierarchy, Is.True);
            Click(filters.Require<BindingMap>("element_ice"), "button");
            Assert.That(VisibleRows(page, "bagScroll").Single().Require<GameText>("name").text, Is.EqualTo("安洁莉卡"));
            Click(filters.Require<BindingMap>("element_all"), "button");
            Click(filters, "sort_acquired");
            if (filters.gameObject.activeSelf) Click(filters, "close");
            Click(page, "filter_knight");
            var row = VisibleRows(page, "bagScroll").Single();
            Assert.That(row.Require<GameText>("name").text, Is.EqualTo("拉斯"));
            Click(row, "bagManage");
            var browser = page.Require<BindingMap>("gearBrowser");
            Assert.That(browser.Require<GameObject>("pickerSurface").activeInHierarchy, Is.True);
            Click(browser, "close");
            Assert.That(page.Require<GameObject>("roster").activeInHierarchy, Is.True);
            Assert.That(page.Require<GameText>("detailName").text, Is.EqualTo("拉斯"));
            Click(page, "back");
            Assert.That(page.Require<GameObject>("bag").activeInHierarchy, Is.True);
            Assert.That(VisibleRows(page, "bagScroll").Single().name, Is.EqualTo(global::AstralOath.Client.Core.NodeLabel.Format(row.name)));
            Click(page, "filter_all");
            Assert.That(VisibleRows(page, "bagScroll").Length, Is.EqualTo(3));
            Click(page, "bagSort");
            Assert.That(filters.gameObject.activeSelf, Is.True);
            Click(filters, "close");
        }

        [UnityTest]
        public IEnumerator EquipmentManagerCommitsSixSlotsWithOneInventoryVersion()
        {
            var url = Environment.GetEnvironmentVariable("ASTRAL_EQUIPMENT_TEST_URL");
            if (!Uri.TryCreate(url,UriKind.Absolute,out var endpoint) || !endpoint.IsLoopback)
                Assert.Ignore("Requires a loopback service with seven training items.");
            using var scope = new AstralOath.Client.Core.BindingScope(CancellationToken.None);
            using var arena = new Arena.ArenaApi(endpoint,scope.Token);
            var login = arena.GetSessionTokenAsync("Gear batch QA",scope.Token);
            yield return Wait(() => login.IsCompleted,"Guest login did not complete.");
            var bearer = login.GetAwaiter().GetResult();
            Task<string> Token(CancellationToken _) => Task.FromResult(bearer);
            using var heroes = new HeroInventoryApi(endpoint,Token,scope.Token);
            using var equipment = new EquipmentInventoryApi(endpoint,Token,scope.Token);
            using var artifacts = new ArtifactInventoryApi(endpoint,Token,scope.Token);
            var artifactRead = artifacts.FetchAsync(scope.Token);
            yield return Wait(() => artifactRead.IsCompleted,"Could not confirm the fixture's artifact progress.");
            var artifactSnapshot = artifactRead.GetAwaiter().GetResult();
            Assert.That(artifactSnapshot.artifacts,Is.Empty,"This project's CP fixture has confirmed no equipped artifact.");
            var artifactArt = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var opening = OpenArtifactWindow(true,scope,heroes,artifacts,artifactArt,equipment,initialArtifacts: artifactSnapshot);
            yield return Wait(() => opening.IsCompleted,"Hero screen did not open.");
            var page = opening.GetAwaiter().GetResult();
            var browser = page.Require<BindingMap>("gearBrowser");
            var read = equipment.FetchAsync(scope.Token);
            yield return Wait(() => read.IsCompleted,"Could not read gear.");
            var before = read.GetAwaiter().GetResult();
            var slots = new[]{"weapon","helmet","armor","necklace","ring","boots"};
            var selected = slots.Select(slot => before.items.First(i=>i.slot==slot)).ToArray();
            Click(page,"gearManage");
            foreach(var piece in selected)
            {
                Click(browser,"filter_"+piece.slot);
                Click(VisibleRows(browser,"items").Single(row=>row.name==global::AstralOath.Client.Core.NodeLabel.Format(piece.instanceId)),"select");
            }
            var preview=browser.Require<BindingMap>("managePreview_attack").Require<GameText>("value").text;
            Click(browser,"apply");
            yield return new WaitForSecondsRealtime(.4f);
            var summary = browser.Require<GameText>("manageSummary");
            Assert.That(summary.text, Does.Contain("6").And.Contain("武器").And.Contain("鞋子"));
            summary.ForceMeshUpdate();
            Assert.That(summary.isTextOverflowing, Is.False);
            yield return Capture("equipment-six-confirm",1478,720);
            string quote=browser.Require<GameText>("manageQuoteAfter").text;
            Click(browser,"manageCancel");
            read=equipment.FetchAsync(scope.Token);
            yield return Wait(()=>read.IsCompleted,"Could not verify cancel.");
            Assert.That(read.GetAwaiter().GetResult().version,Is.EqualTo(before.version));
            Click(browser,"apply");
            Click(browser,"manageConfirm");
            yield return Wait(()=>!browser.Require<GameObject>("dialog").activeSelf,"The equipment transaction did not complete.");
            read=equipment.FetchAsync(scope.Token);
            yield return Wait(()=>read.IsCompleted,"Could not verify loadout.");
            var after=read.GetAwaiter().GetResult();
            Assert.That(after.version,Is.EqualTo(before.version+1));
            var owners=selected.Select(piece=>after.items.Single(i=>i.instanceId==piece.instanceId).equippedHeroId).ToArray();
            Assert.That(owners.All(id=>!string.IsNullOrEmpty(id)) && owners.Distinct().Count()==1,Is.True,
                "Confirming six choices must equip all six to the same hero.");
            Assert.That(browser.Require<BindingMap>("manageCurrent_attack").Require<GameText>("value").text,Is.EqualTo(preview));
            Assert.That(browser.Require<GameButton>("apply").interactable,Is.False);
            Assert.That(quote,Is.Not.EqualTo("—"));
            yield return Capture("equipment-six-applied",1478,720);
        }

        [UnityTest]
        public IEnumerator EquipmentManagerPreviewsCancelsAndConfirmsOneRealChange()
        {
            var url = Environment.GetEnvironmentVariable("ASTRAL_EQUIPMENT_TEST_URL");
            if (!Uri.TryCreate(url,UriKind.Absolute,out var endpoint) || !endpoint.IsLoopback)
                Assert.Ignore("Requires a loopback service with seven training items.");
            using var scope = new AstralOath.Client.Core.BindingScope(CancellationToken.None);
            using var arena = new Arena.ArenaApi(endpoint,scope.Token);
            var login = arena.GetSessionTokenAsync("Gear manager QA",scope.Token);
            yield return Wait(() => login.IsCompleted,"Guest login did not complete.");
            var bearer = login.GetAwaiter().GetResult();
            Task<string> Token(CancellationToken _) => Task.FromResult(bearer);
            using var heroes = new HeroInventoryApi(endpoint,Token,scope.Token);
            using var equipment = new EquipmentInventoryApi(endpoint,Token,scope.Token);
            using var artifacts = new ArtifactInventoryApi(endpoint,Token,scope.Token);
            var artifactRead = artifacts.FetchAsync(scope.Token);
            yield return Wait(() => artifactRead.IsCompleted,"Could not confirm the fixture's artifact progress.");
            var artifactSnapshot = artifactRead.GetAwaiter().GetResult();
            Assert.That(artifactSnapshot.artifacts,Is.Empty,"This project's CP fixture has confirmed no equipped artifact.");
            var artifactArt = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var opening = OpenArtifactWindow(true,scope,heroes,artifacts,artifactArt,equipment,initialArtifacts: artifactSnapshot);
            yield return Wait(() => opening.IsCompleted,"Hero screen did not open.");
            var page = opening.GetAwaiter().GetResult();
            var browser = page.Require<BindingMap>("gearBrowser");
            var read = equipment.FetchAsync(scope.Token);
            yield return Wait(() => read.IsCompleted,"Could not read gear.");
            var before = read.GetAwaiter().GetResult();
            var weapons = before.items.Where(i => i.slot == "weapon" && string.IsNullOrEmpty(i.equippedHeroId))
                .OrderBy(i => i.mainStat.value).ToArray();
            var weapon = weapons.Last();
            Click(page,"gearManage");
            Assert.That(browser.Require<GameObject>("pickerSurface").activeInHierarchy,Is.True);
            foreach (string slot in new[] {"weapon","helmet","armor","necklace","ring","boots"})
            {
                var rect = (RectTransform)browser.Require<BindingMap>("managePreview_" + slot).transform;
                Assert.That(float.IsNaN(rect.anchoredPosition.y) || float.IsInfinity(rect.anchoredPosition.y),Is.False,slot);
            }
            Assert.That(browser.Require<GameObject>("detail").activeSelf,Is.False);
            Assert.That(browser.Require<GameText>("managePrompt").isActiveAndEnabled,Is.True);
            Assert.That(browser.Require<GameButton>("apply").interactable,Is.False);
            Assert.That(browser.Require<GameButton>("apply").targetGraphic.color.r,Is.LessThan(.6f));
            Assert.That(browser.Require<BindingMap>("managePreview_attack").gameObject.activeSelf,Is.False,
                "The original empty selection shows its prompt, then reveals proposed values after choosing an item.");
            Assert.That(browser.Require<Image>("manageDetailPlate").sprite,Is.Not.Null);
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(browser.Require<BindingMap>("managePreview_weapon").Require<Image>("frame").sprite),Is.EqualTo("cm_item_slot"));
            yield return Capture("equipment-manager-before",1478,720);
            yield return CheckManagementFilters(browser);
            Click(browser,"managePreviewSelect_helmet");
            Assert.That(VisibleRows(browser,"items").Length,Is.EqualTo(1));
            Assert.That(browser.Require<Image>("active_helmet").enabled, Is.True);
            Click(browser,"filter_weapon");
            Assert.That(VisibleRows(browser,"items").Length,Is.EqualTo(2));
            Click(VisibleRows(browser,"items").Single(m => m.name == global::AstralOath.Client.Core.NodeLabel.Format(weapon.instanceId)),"select");
            var current = browser.Require<BindingMap>("manageCurrent_weapon").Require<Image>("item");
            var preview = browser.Require<BindingMap>("managePreview_weapon").Require<Image>("item");
            Assert.That(current.enabled,Is.False);
            Assert.That(preview.isActiveAndEnabled && preview.sprite,Is.True);
            var previewFrame = browser.Require<BindingMap>("managePreview_weapon").Require<Image>("frame");
            Assert.That(previewFrame.rectTransform.rect.width,Is.GreaterThan(20));
            Assert.That(previewFrame.rectTransform.rect.height,Is.GreaterThan(20));
            Assert.That(browser.Require<GameText>("manageDescription").text,Is.Not.Empty);
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(browser.Require<Image>("manageDetailPlate").sprite),Is.EqualTo("_box_equip_" +
                (Array.IndexOf(new[] { "normal","good","rare","heroic","epic" },weapon.grade) + 1)));
            Assert.That(browser.Require<GameText>("manageSetEffect").text,Is.Not.Empty);
            Assert.That(int.TryParse(browser.Require<BindingMap>("manageScore").Require<GameText>("value").text,out _),Is.True);
            string proposed = browser.Require<BindingMap>("managePreview_attack").Require<GameText>("value").text;
            var difference = browser.Require<GameText>("manageDelta_attack");
            var arrow = difference.transform.parent.Find("StatArrow0").GetComponent<Image>();
            Assert.That(difference.text,Does.Match("^[1-9][0-9,]*$"));
            Assert.That(arrow.enabled && Mathf.Approximately(arrow.rectTransform.localEulerAngles.z,0f), Is.True);
            Assert.That((Color32)difference.color,Is.EqualTo(new Color32(255,149,41,255)));
            yield return Capture("equipment-manager-preview",1478,720);
            yield return Capture("equipment-manager-preview-1080p",1920,1080);
            yield return Capture("equipment-manager-preview-4x3",1280,960);
            yield return Capture("equipment-manager-preview-21x9",1920,823);
            Click(browser,"apply");
            Assert.That(browser.Require<GameObject>("managementQuote").activeInHierarchy,Is.True);
            // Target changed from per-stat 53 -> 83 to versioned project CP for the same owned fixture.
            Assert.That(browser.Require<GameText>("manageQuoteBefore").text,Is.EqualTo("1,103"));
            Assert.That(browser.Require<GameText>("manageQuoteAfter").text,Is.EqualTo("1,240"));
            var deltaText = browser.Require<GameText>("manageQuoteDelta");
            Assert.That(deltaText.text,Is.EqualTo("137"));
            Assert.That(browser.Require<GameText>("manageQuoteBeforeTitle").text,Is.EqualTo("战斗力"));
            Assert.That(browser.Require<GameText>("manageQuoteAfterTitle").text,Is.EqualTo("战斗力"));
            Assert.That(browser.Require<Image>("manageQuoteDeltaArrow").enabled,Is.True);
            yield return Capture("equipment-manager-confirm",1478,720);
            Click(browser,"manageCancel");
            read = equipment.FetchAsync(scope.Token);
            yield return Wait(() => read.IsCompleted,"Could not verify cancel.");
            Assert.That(read.GetAwaiter().GetResult().version,Is.EqualTo(before.version));
            Assert.That(current.enabled,Is.False);
            Click(browser,"apply");
            Click(browser,"manageConfirm");
            yield return Wait(() => current.enabled && !browser.Require<GameObject>("dialog").activeSelf,"Server did not acknowledge the change.");
            Assert.That(browser.Require<GameObject>("detail").activeSelf,Is.False);
            Assert.That(browser.Require<GameObject>("pickerSurface").activeInHierarchy,Is.True);
            Assert.That(proposed,Is.EqualTo(browser.Require<BindingMap>("manageCurrent_attack").Require<GameText>("value").text));
            read = equipment.FetchAsync(scope.Token);
            yield return Wait(() => read.IsCompleted,"Could not verify stored loadout.");
            var after = read.GetAwaiter().GetResult();
            Assert.That(after.version,Is.EqualTo(before.version + 1));
            Assert.That(after.items.Single(i => i.instanceId == weapon.instanceId).equippedHeroId,Is.Not.Null.And.Not.Empty);
            yield return Capture("equipment-manager-applied",1478,720);
            Click(VisibleRows(browser,"items").Single(m => m.name == global::AstralOath.Client.Core.NodeLabel.Format(weapons.First().instanceId)),"select");
            Assert.That(difference.text,Does.Match("^[1-9][0-9,]*$"));
            Assert.That(arrow.enabled && Mathf.Approximately(arrow.rectTransform.localEulerAngles.z,180f), Is.True);
            Assert.That((Color32)difference.color,Is.EqualTo(new Color32(56,148,240,255)));
            Click(browser,"manageReset");
            Assert.That(browser.Require<GameObject>("detail").activeSelf,Is.False);
        }
    }
}
#endif
