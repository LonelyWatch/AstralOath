using System;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Client.Tests
{
    public sealed class PcWindowTests
    {
        [Test]
        public void DesktopDefaultsUseRequestedClientPixels()
        {
            Assert.That(PlayerSettings.defaultScreenWidth, Is.EqualTo(2348));
            Assert.That(PlayerSettings.defaultScreenHeight, Is.EqualTo(1320));
        }

        [Test]
        public void DesktopWindowRemainsResizableAndAllowsFullscreen()
        {
            Assert.That(PlayerSettings.fullScreenMode, Is.EqualTo(FullScreenMode.Windowed));
            Assert.That(PlayerSettings.resizableWindow, Is.True);
            Assert.That(PlayerSettings.allowFullscreenSwitch, Is.True);
        }

        [Test]
        public void FirstFullscreenReturnUsesTheSameDefaultSize()
        {
            var root = new GameObject("WindowPolicyTest");
            try
            {
                var display = root.AddComponent<DesktopDisplayMode>();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                Assert.That(typeof(DesktopDisplayMode).GetField("windowWidth", flags).GetValue(display), Is.EqualTo(WindowAspect.DefaultWidth));
                Assert.That(typeof(DesktopDisplayMode).GetField("windowHeight", flags).GetValue(display), Is.EqualTo(WindowAspect.DefaultHeight));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void NativeWindowOwnerDoesNotInitializeInsideTheEditor()
        {
            var methods = typeof(PcWindow).GetMethods(BindingFlags.Static | BindingFlags.Instance |
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            Assert.That(methods.Any(method => method.GetCustomAttributes(typeof(RuntimeInitializeOnLoadMethodAttribute), false).Length != 0), Is.False);
        }
    }
}
