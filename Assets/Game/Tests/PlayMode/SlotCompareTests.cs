#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Assets = global::AstralOath.Editor.NameAssetDb;
using Art = global::AstralOath.Editor.TestCharacterArt;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SlotCompareTests
    {
        const string Home = "Assets/Game/Modules/Home/";

        // 24px patches from the supplied 1200-high frames, excluding the 144px safe area.
        // Avoid glyphs, portraits and moving highlights. Check actual rendered RGB, including
        // any changes in sprite sampling, color space, opacity, shader or sibling order.
        internal static void CheckShade(AnchorRenderScope render, params (int x,int y,int r,int g,int b)[] patches)
        {
            if (render.Resolution != new Vector2Int(2464,1200) ||
                SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            render.Layer();
            Canvas.ForceUpdateCanvases();
            var prior = RenderTexture.active;
            var sample = new Texture2D(24,24,TextureFormat.RGB24,false);
            try
            {
                render.Camera.Render();
                RenderTexture.active = render.Target;
                foreach (var (x,y,r,g,b) in patches)
                {
                    sample.ReadPixels(new Rect(x-12,1200-y-12,24,24),0,0,false);
                    var pixels = sample.GetPixels32();
                    var mean = new Vector3(pixels.Sum(c => c.r),pixels.Sum(c => c.g),pixels.Sum(c => c.b)) / pixels.Length;
                    var delta = mean - new Vector3(r,g,b);
                    Assert.That(Mathf.Max(Mathf.Abs(delta.x),Mathf.Abs(delta.y),Mathf.Abs(delta.z)),
                        Is.LessThanOrEqualTo(7f), $"Backdrop near ({x},{y}) was {mean}, expected ({r},{g},{b}).");
                }
            }
            finally { RenderTexture.active = prior; Object.DestroyImmediate(sample); }
        }

        static EquipmentInventoryItem Ring(int id) => new EquipmentInventoryItem
        {
            instanceId = "Ring" + id, templateId = "dungeon_85_epic_ring_speed",
            setId = "speed", slot = "ring", grade = "epic", itemLevel = 85,
            equippedHeroId = id == 0 ? "Target" : null, enhancementSupported = true,
            mainStat = new EquipmentStatValue { kind = id == 0 ? "healthPct" : "attackPct", value = 1300 },
            substats = new[] {
                new EquipmentStatValue {kind="attackPct",value=800}, new EquipmentStatValue {kind="defensePct",value=800},
                new EquipmentStatValue {kind="speed",value=4}, new EquipmentStatValue {kind="critChanceBp",value=500} }
        };

        [UnityTest, Timeout(90000)]
        public IEnumerator CompareWornAndSelectedAtThreeWidths()
        {
            bool valid = true;
            foreach (var size in new[]{new Vector2Int(2464,1200),new Vector2Int(1920,1080),new Vector2Int(1280,960)})
            {
                using var render = new AnchorRenderScope(size);
                using var scope = new BindingScope(default);
                var endpoint = new Uri("http://127.0.0.1:1/");
                using var api = new EquipmentInventoryApi(endpoint, _ => throw new InvalidOperationException(), scope.Token);
                using var artifact = new ArtifactInventoryApi(endpoint, _ => throw new InvalidOperationException(), scope.Token);
                var root = Object.Instantiate(Assets.LoadAssetAtPath<GameObject>(Home+"Res/Prefab/HeroInventory.prefab"), render.Root.transform, false);
                var view = new HeroInventory();
                typeof(UIBaseView).GetMethod("Attach", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(view, new object[] {root});
                var hero = new HeroInventoryItem {instanceId = "Target", templateId = "c1001", level = 50, stars = 5};
                var art = Assets.LoadAssetAtPath<HomeHeroArt>(Home+"Configs/HomeHeroArt.asset");
                var binder = new HeroInventoryBinder(view, art, Art.Open(scope), SummonClarityTests.Chinese(),
                    _ => throw new InvalidOperationException(), () => Task.CompletedTask,
                    artifactArt: Assets.LoadAssetAtPath<ArtifactArtCatalog>(Home+"Configs/ArtifactArtCatalog.asset"),
                    artifactApi: artifact, equipmentApi: api);
                var items = Enumerable.Range(0,9).Select(Ring).ToArray();
                var task = binder.OpenAsync(true,scope,new HeroInventorySnapshot {heroes=new[]{hero},used=1,capacity=500},
                    new ArtifactInventorySnapshot {artifacts=Array.Empty<ArtifactInventoryItem>(),capacity=400},
                    new EquipmentInventorySnapshot {version=9,used=items.Length,capacity=500,items=items,materials=new EquipmentEnhancementBalances()});
                while (!task.IsCompleted) yield return null;
                task.GetAwaiter().GetResult();
                var page = root.GetComponent<BindingMap>();
                var slot = page.Require<BindingMap>("gearBrowser").Require<BindingMap>("singleSlot");
                void Shot(string state)
                {
                    string directory = Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_CAPTURE_DIR");
                    if (string.IsNullOrEmpty(directory)) return;
                    render.Layer();
                    Canvas.ForceUpdateCanvases();
                    render.Capture(new AnchorRenderScope.Frame {state=state, crop=new Rect(0,0,size.x,size.y)}, directory, null);
                }
                page.Require<GameButton>("gearOpen_ring").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.4f);
                Shot("SlotPopup");
                CheckShade(render,(1209,487,26,12,12),(1285,354,38,14,14),(1420,683,26,12,12));
                Assert.That(slot.Require<Image>("popupPlate").material.IsKeywordEnabled("REFERENCE_BLACK_LEVEL"), Is.False,
                    "Worn leather must retain the same low tones as the loadout detail.");
                Assert.That(slot.Require<BindingMap>("popupItem").Require<GameText>("name").fontSharedMaterial.IsKeywordEnabled("UNDERLAY_ON"), Is.True);
                slot.Require<GameButton>("change").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.4f);
                Shot("SlotWorn");
                CheckShade(render,(440,740,11,15,27),(1114,356,27,55,109),(2355,572,1,2,7));
                var list = slot.Require<ScrollRect>("candidates");
                var row = list.content.GetChild(1).GetComponent<BindingMap>();
                row.Require<GameButton>("select").onClick.Invoke();
                yield return null;
                Shot("SlotCompare");
                Assert.That(row.Require<Image>("highlight").enabled,Is.True);
                Assert.That(slot.Require<GameText>("capacity").text, Is.EqualTo("9/500"));
                foreach (var map in new[] { row, slot.Require<BindingMap>("current"), slot.Require<BindingMap>("candidate") })
                    Assert.That(map.Require<BindingMap>("card").Require<GameButton>("select").KeepBrightnessWhenDisabled,Is.True);
                var body = list.transform.parent;
                var veil = body.Find(NodeLabel.Path("Current equipment shade")).GetComponent<Image>();
                Assert.That(veil.transform.position.x, Is.GreaterThan(slot.Require<BindingMap>("current").transform.position.x));
                Assert.That(body.Find("CandidateListShade").GetComponent<Image>().color.a, Is.GreaterThan(veil.color.a));
                var icon = (RectTransform)body.Find("SortPlate/Symbol");
                var caption = (RectTransform)body.Find("CurrentSorting");
                var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(body,icon);
                Assert.That(bounds.max.x, Is.LessThanOrEqualTo(RectTransformUtility.CalculateRelativeRectTransformBounds(body,caption).min.x));
                Assert.That(slot.Require<BindingMap>("current").Require<GameObject>("detail").activeInHierarchy, Is.True);
                Assert.That(slot.Require<BindingMap>("candidate").Require<GameObject>("detail").activeInHierarchy, Is.True);
                foreach (string key in new[]{"equip","unequip"})
                {
                    var action = (RectTransform)slot.Require<GameButton>(key).transform;
                    var column = (RectTransform)action.parent;
                    valid &= action.rect.width >= column.rect.width * .92f;
                }
            }
            Assert.That(valid, Is.True, "The primary action must span its column below the enhancement action.");
        }
    }
}
#endif
