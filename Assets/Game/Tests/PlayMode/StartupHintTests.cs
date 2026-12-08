using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class StartupHintTests
    {
        [UnityTest]
        public IEnumerator BootResourceHintBelongsToTheRequestLifetime()
        {
            var root = new GameObject("BootHintTest", typeof(RectTransform));
            var label = root.AddComponent<GameText>();
            var scope = new BindingScope(default);
            var locale = new LocaleService(new Dictionary<string, IReadOnlyDictionary<string, string>>
            {
                ["zh-Hans"] = new Dictionary<string, string> { ["boot.loading"] = "正在加载测试资源" }
            }, "zh-Hans", "ja", "ja");
            var type = typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.EntryHintDelay");
            var method = type.GetMethod("BindLoading", BindingFlags.Static | BindingFlags.NonPublic);
            try
            {
                Assert.That(method, Is.Not.Null, "All bootstrap resource reads need a lifetime-owned delayed hint.");
                var stop = (Action)method.Invoke(null, new object[] { label, locale, scope, "boot.loading" });
                Assert.That(label.text, Is.Empty);
                yield return new WaitForSecondsRealtime(.12f);
                Assert.That(label.text, Is.Empty);
                stop();
                label.text = "Ready";
                yield return new WaitForSecondsRealtime(.30f);
                Assert.That(label.text, Is.EqualTo("Ready"), "A completed read cannot overwrite its successor.");
                scope.Dispose();
                scope = new BindingScope(default);
                method.Invoke(null, new object[] { label, locale, scope, "boot.loading" });
                yield return new WaitForSecondsRealtime(.42f);
                Assert.That(label.text, Is.EqualTo(locale.Resolve("boot.loading")));
                scope.Dispose();
                label.text = "Closed";
                yield return new WaitForSecondsRealtime(.40f);
                Assert.That(label.text, Is.EqualTo("Closed"));
            }
            finally { scope.Dispose(); UnityEngine.Object.Destroy(root); }
        }

        [UnityTest]
        public IEnumerator CheckingAndAuthenticationHintsDoNotFlashBeforeTheSharedThreshold()
        {
            var root = new GameObject("StartupHintTest", typeof(RectTransform), typeof(Canvas));
            var type = typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.EntryScreen");
            IDisposable screen = null;
            try
            {
                screen = (IDisposable)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new object[] { root.transform, null }, null);
                foreach (string method in new[] { "ShowChecking", "ShowAuthBusy" })
                {
                    type.GetMethod(method).Invoke(screen, null);
                    Assert.That(Hints(), Is.Empty, "A quick startup read must not flash loading text.");
                    yield return new WaitForSecondsRealtime(.12f);
                    Assert.That(Hints(), Is.Empty);
                    yield return new WaitForSecondsRealtime(.30f);
                    Assert.That(Hints(), Is.Not.Empty, "A sustained wait still needs its real status.");
                    type.GetMethod("Hide").Invoke(screen, null);
                    yield return null;
                }
                type.GetMethod("ShowChecking").Invoke(screen, null);
                type.GetMethod("Hide").Invoke(screen, null);
                yield return new WaitForSecondsRealtime(.40f);
                Assert.That(Hints(), Is.Empty, "A dismissed startup page cannot publish its old hint.");
            }
            finally { screen?.Dispose(); UnityEngine.Object.Destroy(root); }
            string[] Hints() => root.GetComponentsInChildren<GameText>()
                .Where(text => text.text.Contains("正在") || text.text.Contains("请稍候"))
                .Select(text => text.text).ToArray();
        }
    }
}
