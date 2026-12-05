#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Shop;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    // Real purchase Binder, saved nested identity and actual layout. No HTTP, payment, audio or glyph expansion.
    public sealed class CashCardTests
    {
        const string Purchase = "Assets/Game/Modules/Shop/Res/Prefab/ShopPurchase.prefab";
        const string CardGuid = "75cf87a677ef6274ab9860c81ea0645a";
        const string ShellGuid = "3404d4dd3afe4e77b5e60fa9b0854c6f";
        const string GradeGuid = "de085695212852d8bc362ec19419b58c";

        sealed class Labels : ILocaleService
        {
            readonly Dictionary<string, string> rows = JObject.Parse(File.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"]
                .ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => rows.TryGetValue(key, out var text) ? text : key;
        }

        [Test]
        public void DefaultEquipmentCardKeepsItsLayoutAfterTheInstanceProfileIsRemoved()
        {
            var prefab = Assets.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(CardGuid));
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.GetComponent<EquipmentCardLayout>().ItemProfile, Is.False, "The shared source must retain its original equipment default.");
            var instance = Object.Instantiate(prefab);
            try
            {
                var map = instance.GetComponent<BindingMap>();
                var layout = instance.GetComponent<EquipmentCardLayout>();
                var rect = (RectTransform)instance.transform;
                foreach (bool square in new[] { false, true })
                foreach (var size in new[] { new Vector2(86,111), new Vector2(129,129), new Vector2(152,196) })
                {
                    rect.sizeDelta = size; layout.SetSquareArtwork(square); layout.SetLayoutHorizontal(); layout.SetLayoutVertical();
                    var before = LayoutValues(map);
                    layout.SetItemProfile(true); layout.SetLayoutHorizontal(); layout.SetLayoutVertical();
                    layout.SetItemProfile(false); layout.SetLayoutHorizontal(); layout.SetLayoutVertical();
                    Assert.That(LayoutValues(map), Is.EqualTo(before).Within(.003f), "Original equipment and square-art geometry must survive the optional instance profile: " + square + "/" + size);
                    Assert.That(layout.SquareArtwork, Is.EqualTo(square));
                }
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [UnityTest]
        public IEnumerator CashRewardsReuseSquareArtAndTheSharedDarkQuantityCard()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_CASH_CARD_QA");
            Assert.That(output, Is.Not.Null.And.Not.Empty, "Set a fresh explicit artifact output directory.");
            Assert.That(Path.IsPathRooted(output), Is.True);
            string folder = Path.Combine(output, "Card" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(folder);
            var original = Assets.LoadAssetAtPath<GameObject>(Purchase);
            Assert.That(original, Is.Not.Null, "Existing real ShopPurchase is required.");
            var expectedShell = Assets.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(ShellGuid));
            var expectedGrade = Assets.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(GradeGuid));
            Assert.That(expectedShell, Is.Not.Null); Assert.That(expectedGrade, Is.Not.Null);
            Assert.That(expectedGrade.rect.size, Is.EqualTo(new Vector2(96, 96)), "Original grade PNG is square, not a complete tall quantity card.");
            Assert.That(Hash(expectedShell), Is.EqualTo("286d6c1dab8c6596bd56d9f3c3067ef8ec70e2f263e9e04aa1b243189b87ea4f"));
            Assert.That(Hash(expectedGrade), Is.EqualTo("c165dd77d8a632779d35005ba62b74889e79cfcf99a80a384834e635b3184ec7"));
            var errors = new List<string>(); var identities = new JArray(); var samples = new JArray();
            var savedCash = original.GetComponent<BindingMap>().Require<GameObject>("cash");
            for (int index = 0; index < 2; index++)
            {
                var row = savedCash.transform.Find("CashContent/Reward" + index);
                Assert.That(row, Is.Not.Null, "Existing saved reward row is missing.");
                var cards = Cards(row);
                string guid = cards.Length == 1 ? SourceGuid(cards[0].gameObject) : "";
                identities.Add(new JObject { ["row"] = index, ["cards"] = cards.Length, ["sourceGuid"] = guid });
                Check(cards.Length == 1 && guid == CardGuid, errors, "Reward" + index + " must contain one real nested Common EquipmentItemCard GUID " + CardGuid + "; actual=" + guid + ", count=" + cards.Length);
            }

            int submits = 0;
            var host = new GameObject("CashCardHost", typeof(RectTransform), typeof(Canvas));
            host.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            host.GetComponent<Canvas>().enabled = false; // Geometry evidence, not a rendered page or font acceptance.
            var root = Object.Instantiate(original, host.transform);
            root.SetActive(false); var map = root.GetComponent<BindingMap>();
            try
            {
                foreach (var viewport in new[] { new Vector2(1920,1080), new Vector2(2464,1200), new Vector2(3440,1440), new Vector2(1280,1024) })
                {
                    ((RectTransform)host.transform).sizeDelta = viewport;
                    using var scope = new BindingScope(default);
                    var offer = new ShopOfferDto { id = "CardFixture", payment = "cash", material = "skystones", name = "CardFixture", currency = "CNY",
                        quantity = 155, bonusQuantity = 30, displayPrice = "30", limit = 0, remaining = 0, maxQuantity = 0 };
                    new ShopPurchaseBinder(new ShopPurchase(map), new Labels(), new ShopIntents(), (_, __) =>
                    { submits++; throw new InvalidOperationException("The cash-card fixture must not submit."); }).Open(scope,
                        new ShopPageDto { revision = "CardFixture", offers = new[] { offer } }, offer,
                        Assets.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Shop/Res/Textures/Commerce/SkySmall.png"), null,
                        () => Task.CompletedTask, _ => Task.CompletedTask, null);
                    Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases();
                    var cash = map.Require<GameObject>("cash");
                    Assert.That(cash.activeInHierarchy, Is.True, "Measure the real cash presentation.");
                    var content = (RectTransform)cash.transform.Find("CashContent");
                    for (int index = 0; index < 2; index++)
                    {
                        var row = content.Find("Reward" + index);
                        var count = map.Require<GameText>("cashCount" + index);
                        Assert.That(count.text, Is.EqualTo(index == 0 ? "30" : "155"), "Keep the real Binder's existing quantity aliases.");
                        Assert.That(count.gameObject.activeInHierarchy, Is.True);
                        var cards = Cards(row);
                        var card = cards.Length == 1 ? cards[0] : null;
                        var grade = card ? card.Require<Image>("gradeFrame") : row.GetComponentsInChildren<Image>(true).Single(image => image.name == "ItemFrame");
                        var icon = card ? card.Require<Image>("icon") : grade.transform.Find("Icon").GetComponent<Image>();
                        var shell = card ? card.Require<GameButton>("select").targetGraphic as Image : null;
                        Rect gradeBox = Bounds(content, grade.rectTransform), iconBox = Bounds(content, icon.rectTransform), countBox = Bounds(content, count.rectTransform);
                        Assert.That(Math.Min(gradeBox.width, gradeBox.height), Is.GreaterThan(0), "Actual parent layout must be resolved before card assertions.");
                        Assert.That(Math.Min(countBox.width, countBox.height), Is.GreaterThan(0));
                        // Byte-pinned96px grade PNG has alpha>=128 only within[6,6..90,90]. The source text box
                        // can overlap transparent padding; its whole box must remain below the visible plate.
                        Rect visibleGrade = Rect.MinMaxRect(gradeBox.xMin + gradeBox.width * (6f/96), gradeBox.yMin + gradeBox.height * (6f/96),
                            gradeBox.xMax - gradeBox.width * (6f/96), gradeBox.yMax - gradeBox.height * (6f/96));
                        Rect shellBox = shell ? Bounds(content, shell.rectTransform) : default;
                        samples.Add(new JObject { ["viewport"] = new JArray(viewport.x, viewport.y), ["row"] = index, ["sharedCard"] = card != null,
                            ["grade"] = Box(gradeBox), ["icon"] = Box(iconBox), ["quantity"] = Box(countBox), ["shell"] = shell ? Box(shellBox) : null,
                            ["visibleGrade"] = Box(visibleGrade),
                            ["gradeGuid"] = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(grade.sprite)),
                            ["shellGuid"] = shell ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(shell.sprite)) : "" });
                        string role = viewport + "/Reward" + index;
                        Check(grade.sprite == expectedGrade, errors, role + " must retain original square grade art.");
                        Check(Math.Abs(gradeBox.width - gradeBox.height) <= .003f, errors, role + " stretches square grade art: " + gradeBox.size);
                        Check(Math.Abs(iconBox.width - iconBox.height) <= .003f && icon.preserveAspect, errors, role + " must keep the original icon square and preserve its aspect.");
                        Check(shell && shell.sprite == expectedShell && shell.type == Image.Type.Sliced, errors, role + " is missing the existing sliced Common dark shell/footer.");
                        if (!card || !shell) continue;
                        Check(card.Require<GameText>("stat") == count, errors, role + " cashCount must alias the shared quantity role, not a duplicate label.");
                        Check(Math.Abs(shellBox.height / shellBox.width - 129f / 100f) <= .003f, errors, role + " must retain original100x129 tall shell proportions.");
                        Check(Math.Abs(gradeBox.width / shellBox.width - 96f / 100f) <= .003f, errors, role + " must keep source96px grade inside the separate100px shell.");
                        Check(countBox.yMax <= visibleGrade.yMin + .003f, errors, role + " quantity overlaps the visible brown grade art instead of its lower dark section.");
                        Check(Contains(shellBox, countBox) && Contains(shellBox, gradeBox), errors, role + " quantity and square grade must remain within the shared shell.");
                        Check(count.transform.IsChildOf(card.transform), errors, role + " shared card owns its count.");
                    }
                }
                Assert.That(samples.Count, Is.EqualTo(8)); Assert.That(submits, Is.Zero);
                File.WriteAllText(Path.Combine(folder, "Geometry.json"), new JObject { ["fixture"] = "Real ShopPurchaseBinder, four viewports, two cash rows; node/resource evidence only; no payment/glyph/visual pass claimed.",
                    ["savedIdentities"] = identities, ["samples"] = samples, ["failures"] = new JArray(errors) }.ToString());
                Assert.That(errors, Is.Empty, "All8 actual row measurements saved. " + string.Join("\n", errors));
            }
            finally { Object.DestroyImmediate(host); }
        }

        static BindingMap[] Cards(Transform row) => row.GetComponentsInChildren<BindingMap>(true).Where(map => map.GetComponent<EquipmentCardLayout>()).ToArray();
        static string SourceGuid(GameObject instance)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromSource(instance);
            return source ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)) : "";
        }
        static string Hash(Sprite sprite)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite)))).Replace("-", "").ToLowerInvariant();
        }
        static void Check(bool valid, List<string> errors, string message) { if (!valid) errors.Add(message); }
        static Rect Bounds(RectTransform parent, RectTransform rect)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            var points = corners.Select(parent.InverseTransformPoint).ToArray();
            return Rect.MinMaxRect(points.Min(point => point.x), points.Min(point => point.y), points.Max(point => point.x), points.Max(point => point.y));
        }
        static bool Contains(Rect outer, Rect inner) => inner.xMin >= outer.xMin - .003f && inner.yMin >= outer.yMin - .003f && inner.xMax <= outer.xMax + .003f && inner.yMax <= outer.yMax + .003f;
        static JArray Box(Rect rect) => new JArray(rect.xMin, rect.yMin, rect.width, rect.height);
        static float[] LayoutValues(BindingMap map)
        {
            var rects = new[] { map.Require<RectTransform>("art"), map.Require<Image>("icon").rectTransform,
                map.Require<Image>("setIcon").rectTransform, map.Require<GameText>("level").rectTransform,
                (RectTransform)map.Require<BindingMap>("wearer").transform, (RectTransform)map.Require<BindingMap>("badge").transform,
                map.Require<Image>("highlight").rectTransform, (RectTransform)map.Require<GameText>("stat").transform.parent };
            return rects.SelectMany(rect => new[] { rect.anchorMin.x, rect.anchorMin.y, rect.anchorMax.x, rect.anchorMax.y,
                rect.anchoredPosition.x, rect.anchoredPosition.y, rect.sizeDelta.x, rect.sizeDelta.y }).ToArray();
        }
    }
}
#endif
