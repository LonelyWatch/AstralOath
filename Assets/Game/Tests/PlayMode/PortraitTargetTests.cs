using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Bootstrap;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class PortraitTargetTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const string BoundTargetMessage = "Releasing render texture that is set as Camera.targetTexture";

        [UnityTest]
        public IEnumerator DisableDetachesTheCameraBeforeReleasingItsCreatedTarget() => CheckRelease(true);

        [UnityTest]
        public IEnumerator ExplicitReleaseDetachesTheCameraBeforeReleasingItsCreatedTarget() => CheckRelease(false);

        private static IEnumerator CheckRelease(bool disableOwner)
        {
            var owner = new GameObject("PortraitOwner", typeof(RectTransform), typeof(RawImage));
            var surface = owner.GetComponent<RawImage>();
            var portrait = owner.AddComponent<UISkeletonPortrait>();
            var stage = new GameObject("PortraitStage");
            var cameraObject = new GameObject("PortraitCamera");
            cameraObject.transform.SetParent(stage.transform, false);
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            var texture = new RenderTexture(32, 32, 16, RenderTextureFormat.ARGB32) { name = "PortraitTarget" };
            var messages = new ConcurrentQueue<string>();
            void Capture(string message, string trace, LogType type) => messages.Enqueue(message);

            try
            {
                Assert.That(texture.Create(), Is.True, "This PlayMode regression requires a created native RenderTexture.");
                Assert.That(texture.IsCreated(), Is.True);
                camera.targetTexture = texture;
                surface.texture = texture;
                Set(portrait, "output", surface);
                Set(portrait, "stage", stage);
                Set(portrait, "target", texture);
                Assert.That(camera.targetTexture, Is.SameAs(texture));

                Application.logMessageReceivedThreaded += Capture;
                if (disableOwner) owner.SetActive(false);
                else Release(portrait);

                // In PlayMode stage destruction is deferred. The live camera
                // must be detached synchronously, before RT.Release is called.
                Assert.That(camera.targetTexture, Is.Null, "Disabling/destroying the stage does not detach its RenderTexture binding.");
                Assert.That(surface.texture, Is.Null);
                Assert.That(Get(portrait, "stage"), Is.Null);
                Assert.That(Get(portrait, "target"), Is.Null);
                Assert.That(texture.IsCreated(), Is.False);
                Assert.That(messages.Any(message => message.Contains(BoundTargetMessage)), Is.False,
                    "Release must not emit Unity's camera-bound RenderTexture warning/error.");

                // A second release and the end-of-frame destruction must also
                // remain quiet; do not hide the regression with LogAssert.Expect.
                Release(portrait);
                yield return null;
                Assert.That(!stage && !camera && !texture, Is.True);
                Assert.That(messages.Any(message => message.Contains(BoundTargetMessage)), Is.False);
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Application.logMessageReceivedThreaded -= Capture;
                if (camera) camera.targetTexture = null;
                if (surface) surface.texture = null;
                Set(portrait, "stage", null);
                Set(portrait, "target", null);
                if (texture && texture.IsCreated()) texture.Release();
                if (texture) Object.Destroy(texture);
                if (stage) Object.Destroy(stage);
                if (owner) Object.Destroy(owner);
            }
        }

        private static object Get(UISkeletonPortrait portrait, string name)
        {
            var field = typeof(UISkeletonPortrait).GetField(name, Private);
            Assert.That(field, Is.Not.Null, name);
            return field.GetValue(portrait);
        }

        private static void Set(UISkeletonPortrait portrait, string name, object value)
        {
            var field = typeof(UISkeletonPortrait).GetField(name, Private);
            Assert.That(field, Is.Not.Null, name);
            field.SetValue(portrait, value);
        }

        private static void Release(UISkeletonPortrait portrait)
        {
            var method = typeof(UISkeletonPortrait).GetMethod("Release", Private);
            Assert.That(method, Is.Not.Null);
            method.Invoke(portrait, null);
        }
    }
}
