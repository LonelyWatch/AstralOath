#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Assets = global::AstralOath.Editor.NameAssetDb;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonRecentTests
    {
        // 无参数。返回 IEnumerator，在实际关卡页验证固定入口、列表顺序、跨分类隔离及无历史的兼容布局。
        [UnityTest]
        public IEnumerator LastChallengeStaysAboveTheScrollingDifficulties()
        {
            const string root = "Assets/Game/Modules/Dungeons/";
            var words = JObject.Parse(Assets.LoadAssetAtPath<TextAsset>(root + "Configs/Labels.json").text)["rows"]
                .ToDictionary(r => (string)r["key"], r => (string)r["text"]);
            var locale = new LocaleService(new Dictionary<string, IReadOnlyDictionary<string,string>> { ["zh"] = words }, "zh", "ja", "ja");
            var canvas = new GameObject("MenuCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)).GetComponent<Canvas>();
            var camera = new GameObject("MenuCamera", typeof(Camera)).GetComponent<Camera>();
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var original = RenderTexture.active;
            using var owner = new BindingScope(CancellationToken.None);
            try
            {
                camera.targetTexture = target;
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1;
                var prefab = Assets.LoadAssetAtPath<GameObject>(root + "Res/Prefab/DungeonMenu.prefab");
                var map = Object.Instantiate(prefab, canvas.transform, false).GetComponent<BindingMap>();
                var scroll = map.Require<ScrollRect>("stageScroll");
                var frame = (RectTransform)scroll.transform;
                var origin = frame.anchoredPosition;
                var size = frame.sizeDelta;
                var types = DungeonSelection.Categories.SelectMany(DungeonSelection.Types).ToArray();
                var ranks = new[] { 1, 1, 10, 20, 30, 40, 50, 60 };
                var stages = types.SelectMany(type => Enumerable.Range(0, ranks.Length).Reverse().Select(n =>
                    new DungeonStageDto
                    {
                        typeId = type, id = type + "_" + (n == 0 ? "starter" : ranks[n].ToString()), difficulty = n,
                        displayName = n == 0 ? "入门" : "难度" + n, energyCost = 8, unlockRank = ranks[n],
                        unlocked = true, battleAvailable = true, equipmentAvailable = true, cleared = n < 7, sweepUnlocked = n < 7
                    })).ToArray();
                var recent = stages.Single(s => s.id == "equipment_50");
                JsonUtility.FromJsonOverwrite("{\"recent\":true}", recent);
                var page = new DungeonPageDto { stages = stages, rank = 70, energy = 200 };
                var services = new DungeonUiServices { Art = Assets.LoadAssetAtPath<DungeonUiArt>(root + "Res/DungeonArt.asset"),
                    ReadPage = _ => Task.FromResult(page), BindHeader = (header, _) => {
                        AccountHeader.ShowPage(header, AccountHeaderPage.Hero);
                        AccountHeader.Amount(header, "energy", 200, 120);
                        AccountHeader.Amount(header, "gold", 50000);
                        AccountHeader.Amount(header, "crystals", 1000);
                    } };
                DungeonStageDto picked = null;
                var binder = new DungeonMenuBinder(new DungeonMenu(map), locale, services,
                    (stage, _) => { picked = stage; return Task.CompletedTask; }, () => Task.CompletedTask);
                yield return null;
                var open = binder.OpenAsync(owner, stages[0]);
                while (!open.IsCompleted) yield return null;
                open.GetAwaiter().GetResult();
                yield return null;
                Canvas.ForceUpdateCanvases();
                var fixedRow = frame.parent.Find("RecentStage");
                Assert.That(fixedRow, Is.Not.Null, "已挑战的副本应在同一个背景框里显示固定入口");
                var heading = frame.parent.Find("RecentTitle").GetComponent<GameText>();
                Assert.That(heading.text, Is.EqualTo("最近挑战"));
                Assert.That(heading.rectTransform.position.y, Is.EqualTo(map.Require<GameText>("typeTitle").rectTransform.position.y).Within(.001f));
                var row = fixedRow.GetComponent<BindingMap>();
                Assert.That(row.Require<GameText>("title").text, Is.EqualTo(recent.displayName));
                Assert.That(row.Require<Image>("completed").gameObject.activeSelf, Is.True);
                Assert.That(row.Require<GameObject>("selected").activeSelf, Is.False);
                Assert.That(frame.rect.height, Is.LessThan(size.y));
                var rect = (RectTransform)fixedRow;
                Assert.That(rect.localPosition.y + rect.rect.yMin, Is.GreaterThan(frame.localPosition.y + frame.rect.yMax));
                Assert.That(scroll.content.Cast<Transform>().Where(t => t.gameObject.activeSelf).Select(t => t.name),
                    Is.EqualTo(Enumerable.Range(0, 8).Select(i => "Difficulty" + i)));
                var position = fixedRow.position;
                Capture(camera, target, "RecentTop");
                scroll.verticalNormalizedPosition = 0;
                yield return null;
                Assert.That(scroll.content.anchoredPosition.y, Is.GreaterThan(100));
                Assert.That(fixedRow.position, Is.EqualTo(position));
                Capture(camera, target, "RecentBottom");
                row.Require<GameButton>("button").onClick.Invoke();
                Assert.That(picked, Is.SameAs(recent));
                map.Require<ScrollRect>("typeScroll").content.Find("Type1").GetComponent<BindingMap>()
                    .Require<GameButton>("button").onClick.Invoke();
                yield return null;
                Assert.That(frame.parent.Find("RecentStage"), Is.Null);
                Assert.That(frame.sizeDelta, Is.EqualTo(size));
                Assert.That(frame.anchoredPosition, Is.EqualTo(origin));
                Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(0).Within(1));
                Assert.That(frame.parent.Find("RecentTitle"), Is.Null);
                Capture(camera, target, "NoHistory");

                // 每一类使用不同记录，覆盖入门、已完成和未通关。滚动到底仍可点击最后一关。
                int[] last = { 6, 0, 1, 2, 5, 3, 4, 7 };
                Assert.That(types.Length, Is.EqualTo(last.Length));
                var buttons = map.Require<ScrollRect>("typeScroll").content;
                var corners = new Vector3[4];
                for (int i = 0; i < types.Length; ++i)
                {
                    var expected = stages.Single(s => s.typeId == types[i] && s.difficulty == last[i]);
                    JsonUtility.FromJsonOverwrite("{\"recent\":true}", expected);
                    buttons.Find("Type" + i).GetComponent<BindingMap>().Require<GameButton>("button").onClick.Invoke();
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    var pin = frame.parent.Find("RecentStage").GetComponent<BindingMap>();
                    Assert.That(pin.Require<GameText>("title").text, Is.EqualTo(expected.displayName), types[i]);
                    Assert.That(pin.Require<GameText>("cost").text, Is.EqualTo(string.Format(words["dungeon.energy"], 8)));
                    Assert.That(pin.Require<Image>("completed").gameObject.activeSelf, Is.EqualTo(expected.cleared));
                    Assert.That(pin.transform.position, Is.EqualTo(position));
                    Assert.That(scroll.content.Cast<Transform>().Where(t => t.gameObject.activeSelf).Select(t => t.name),
                        Is.EqualTo(Enumerable.Range(0, 8).Select(n => "Difficulty" + n)));
                    scroll.verticalNormalizedPosition = 0;
                    yield return null;
                    var bottom = (RectTransform)scroll.content.Find("Difficulty7");
                    bottom.GetWorldCorners(corners);
                    Assert.That(frame.InverseTransformPoint(corners[0]).y, Is.EqualTo(frame.rect.yMin).Within(1), types[i]);
                    Assert.That(frame.InverseTransformPoint(corners[2]).y, Is.LessThan(frame.rect.yMax), types[i]);
                    picked = null;
                    bottom.GetComponent<BindingMap>().Require<GameButton>("button").onClick.Invoke();
                    Assert.That(picked, Is.SameAs(stages.Single(s => s.typeId == types[i] && s.difficulty == 7)));
                    picked = null;
                    pin.Require<GameButton>("button").onClick.Invoke();
                    Assert.That(picked, Is.SameAs(expected), types[i]);
                }
                owner.Dispose();
                yield return null;
                Assert.That(frame.parent.Find("RecentStage"), Is.Null);
                Assert.That(frame.parent.Find("RecentTitle"), Is.Null);
                Assert.That(frame.sizeDelta, Is.EqualTo(size));
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = original;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(canvas.gameObject);
                Object.Destroy(camera.gameObject);
            }
        }

        // Camera camera 是界面相机，RenderTexture target 是目标纹理，string name 为截图名。无返回值，仅按需留存验收帧。
        static void Capture(Camera camera, RenderTexture target, string name)
        {
            var folder = Environment.GetEnvironmentVariable("ASTRAL_DUNGEON_RECENT_DIR");
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            var previous = RenderTexture.active;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; Object.Destroy(image); }
        }
    }
}
#endif
