#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class ReleaseNotesTests
    {
        // 启动层不依赖登录后的资源服务。通过正式入口打开，检查长短公告、触屏滚动边界和关闭生命周期。
        private static ScrollRect Open(GameObject canvas, BindingScope scope, string body, Action close)
        {
            var type = typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.ReleaseNotesBinder");
            Assert.That(type, Is.Not.Null);
            var open = type.GetMethod("Open", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(open, Is.Not.Null);
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
            Assert.That(font, Is.Not.Null);
            open.Invoke(null, new object[] { canvas.transform, scope, font, "最新消息", "版本更新公告", body, close });
            Canvas.ForceUpdateCanvases();
            var labels = canvas.GetComponentsInChildren<GameText>();
            Assert.That(labels.Count(x => x.text == "最新消息"), Is.EqualTo(1));
            Assert.That(labels.Count(x => x.text == "版本更新公告"), Is.EqualTo(1));
            var scroll = canvas.GetComponentsInChildren<ScrollRect>().Single();
            Assert.That(scroll.horizontal, Is.False);
            Assert.That(scroll.vertical, Is.True);
            Assert.That(scroll.viewport.GetComponent<RectMask2D>(), Is.Not.Null);
            Assert.That(scroll.content.GetComponentInChildren<GameText>().text, Is.EqualTo(body));
            return scroll;
        }

        // 可选离屏验收。只渲染本公告层，不启用声音，不改屏幕分辨率。
        private static void Capture(GameObject canvas)
        {
            string directory = Environment.GetEnvironmentVariable("ASTRAL_RELEASE_NOTES_DIR");
            if (string.IsNullOrWhiteSpace(directory)) return;
            const int width = 2608, height = 1200;
            var camera = new GameObject("NotesCamera", typeof(Camera)).GetComponent<Camera>();
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.enabled = false;
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(36, 45, 59, 255);
                camera.targetTexture = target;
                foreach (var node in canvas.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 31;
                var surface = canvas.GetComponent<Canvas>();
                surface.renderMode = RenderMode.ScreenSpaceCamera;
                surface.worldCamera = camera;
                surface.planeDistance = 1;
                surface.scaleFactor = height / 1080f;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory, "ReleaseNotes.png"), pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.Destroy(pixels);
                UnityEngine.Object.Destroy(camera.gameObject);
            }
        }

        // 无参数，返回 IEnumerator。核对本次公告涵盖实际变更，正文能独立滚动且只关闭一次。
        [UnityTest]
        public IEnumerator LongArticleScrollsIndependentlyAndClosesOnce()
        {
            var canvas = new GameObject(NodeLabel.Format("Notes test canvas"), typeof(RectTransform), typeof(Canvas));
            try
            {
                using var scope = new BindingScope(default);
                int closes = 0;
                var json = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Home/Configs/entry-theme.json");
                string body = Newtonsoft.Json.Linq.JObject.Parse(json.text)["noticeBody"]?.ToString().Replace("\\n","\n");
                Assert.That(body, Does.Contain("R86").And.Contain("R83").And.Contain("刻印记忆"));
                Assert.That(body, Does.Contain("神器强化石").And.Contain("金币副本").And.Contain("第 200 关")
                    .And.Contain("沙漠宝石巴萨尔").And.Contain("知识罐"));
                Assert.That(body, Does.Contain("R88").And.Contain("0.4.3").And.Contain("分屏").And.Contain("旧版资源包"));
                var scroll = Open(canvas, scope, body, () => ++closes);
                yield return null;
                Assert.That(scroll.content.rect.height, Is.GreaterThan(scroll.viewport.rect.height));
                Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(1f).Within(.001f));
                Assert.That(scroll.verticalScrollbar.isActiveAndEnabled, Is.True);
                Assert.That(scroll.verticalScrollbar.size, Is.InRange(.01f, .95f));
                Capture(canvas);
                var labels = canvas.GetComponentsInChildren<GameText>().Where(x => x.text != body).ToArray();
                var before = labels.Select(t => t.transform.position).ToArray();
                scroll.verticalNormalizedPosition = 0f;
                Canvas.ForceUpdateCanvases();
                Assert.That(scroll.content.anchoredPosition.y,
                    Is.EqualTo(scroll.content.rect.height - scroll.viewport.rect.height).Within(1f));
                CollectionAssert.AreEqual(before, labels.Select(t => t.transform.position).ToArray());
                var buttons = canvas.GetComponentsInChildren<GameButton>();
                var close = buttons.Single(x => x.name == NodeLabel.Format("Close release notes"));
                close.onClick.Invoke();
                close.onClick.Invoke();
                Assert.That(closes, Is.EqualTo(1));
                Assert.That(scroll.gameObject.activeInHierarchy, Is.False);
                scope.Dispose();
                yield return null;
                Assert.That(canvas.transform.childCount, Is.Zero);
            }
            finally { UnityEngine.Object.Destroy(canvas); }
        }

        [UnityTest]
        public IEnumerator ShortArticleHasNoScrollThumbAndCancellationDoesNotAcknowledge()
        {
            var canvas = new GameObject(NodeLabel.Format("Notes test canvas"), typeof(RectTransform), typeof(Canvas));
            try
            {
                using var scope = new BindingScope(default);
                int closes = 0;
                var scroll = Open(canvas, scope, "短公告。", () => ++closes);
                yield return null;
                Assert.That(scroll.content.rect.height, Is.LessThanOrEqualTo(scroll.viewport.rect.height));
                Assert.That(scroll.verticalScrollbar && scroll.verticalScrollbar.isActiveAndEnabled, Is.False);
                scope.Dispose();
                Assert.That(scroll.gameObject.activeInHierarchy, Is.False);
                yield return null;
                Assert.That(canvas.transform.childCount, Is.Zero);
                Assert.That(closes, Is.Zero);
            }
            finally { UnityEngine.Object.Destroy(canvas); }
        }
    }
}
#endif
