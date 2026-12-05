#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AstralOath.Client.Arena;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    // One existing portrait only. This is a renderer fixture, not a match, an
    // available-hero change, or a claim that C1034 matches the reference actors.
    public sealed class DraftBackdropProbe
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const string Base = "Assets/Game/Modules/CharacterPresentation/Res/Characters/C1034/";
        const string Skeleton = Base + "Animations/Portrait/C1034Spine.json";
        const string Atlas = Base + "Atlas/Portrait/C1034Atlas.txt";
        const string Page = Base + "Textures/Portrait/C1034.png";
        const int Width = 2464, Height = 1200;

        [UnityTest]
        public IEnumerator ExistingNativeGalaxySurvivesTheWatchingPortraitCamera()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_DRAFT_BACKDROP");
            Assert.That(string.IsNullOrWhiteSpace(output), Is.False, "ASTRAL_DRAFT_BACKDROP is required.");
            output = Path.GetFullPath(output);
            Assert.That(output.StartsWith("D:\\", StringComparison.OrdinalIgnoreCase), Is.True);
            output = Path.Combine(output, "Run" + DateTime.UtcNow.ToString("MMddHHmmss") + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(output);
            var proof = new JObject { ["fixture"] = "Existing C1034 native portrait only; no new hero or background",
                ["heroId"] = "c1034", ["complete"] = false, ["size"] = new JArray(Width, Height) };
            var pins = new JArray(); proof["sources"] = pins;
            var paths = new[] { Skeleton, Atlas, Page };
            var hashes = paths.Select(Sha).ToArray();
            object portrait = null, backgroundSlot = null, attachment = null;
            Action restoreBackground = null;
            ISkeletonPlayer player = null;
            GameObject canvasObject = null, cameraObject = null;
            RenderTexture target = null;
            try
            {
                var skeletonAsset = Load<TextAsset>(Skeleton, "7ecbfd45a75ff0e41bb07ac2d80d50cb", pins);
                var atlasAsset = Load<TextAsset>(Atlas, "555704858d731f347ba7881044aeebcb", pins);
                var page = Load<Texture2D>(Page, "3cac8035f4876b049baffabe0cc4cfa2", pins);
                // This is the authored atlas region behind the hero, not an
                // arbitrary gray or purple pixel from the body/weapon.
                StringAssert.Contains("Bmang123", atlasAsset.text);
                StringAssert.Contains("size: 1314, 816", atlasAsset.text);
                var type = typeof(ArenaDraftBinder).Assembly.GetType("AstralOath.Client.Arena.ArenaDraftPortrait", true);
                var source = (SkeletonPlayerSource)type.GetMethod("CreateSource", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { skeletonAsset, atlasAsset, page });
                Assert.That(source, Is.Not.Null);

                canvasObject = new GameObject("BackdropCanvas", typeof(RectTransform), typeof(Canvas));
                canvasObject.layer = 29;
                var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
                var canvasRect = (RectTransform)canvasObject.transform; canvasRect.sizeDelta = new Vector2(Width, Height);
                cameraObject = new GameObject("BackdropCamera", typeof(Camera));
                var camera = cameraObject.GetComponent<Camera>(); camera.enabled = false;
                camera.transform.position = new Vector3(0, 0, -10); camera.orthographic = true;
                camera.orthographicSize = Height / 2f; camera.aspect = Width / (float)Height;
                camera.nearClipPlane = .1f; camera.farClipPlane = 30; camera.cullingMask = 1 << 29;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
                camera.allowHDR = camera.allowMSAA = false; canvas.worldCamera = camera;
                target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
                target.Create(); camera.targetTexture = target;
                var surfaceObject = new GameObject("NativePortrait", typeof(RectTransform), typeof(RawImage));
                surfaceObject.layer = 29; surfaceObject.transform.SetParent(canvasObject.transform, false);
                var surface = surfaceObject.GetComponent<RawImage>(); surface.color = Color.white;
                surface.rectTransform.anchorMin = Vector2.zero; surface.rectTransform.anchorMax = Vector2.one;
                surface.rectTransform.offsetMin = surface.rectTransform.offsetMax = Vector2.zero;
                Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases();
                portrait = Activator.CreateInstance(type, Members, null,
                    new object[] { surface, false, null, null, false, false, false, false, false, true }, null);
                Assert.That((bool)type.GetMethod("Show", Members).Invoke(portrait, new object[] { source, null, null }), Is.True);
                player = (ISkeletonPlayer)Field(portrait, "player");
                Assert.That(player.Version, Is.EqualTo("2.1.27"));
                Assert.That(UnityEditor.EditorUtility.IsPersistent(player.Root), Is.False);
                var stage = (GameObject)Field(portrait, "stage");
                Assert.That(stage, Is.Not.Null);
                Assert.That(stage.hideFlags, Is.EqualTo(HideFlags.HideAndDontSave));
                Assert.That(UnityEditor.EditorUtility.IsPersistent(stage), Is.False);
                Assert.That(player.Root.transform.parent, Is.SameAs(stage.transform), "The real offscreen portrait owns the runtime mesh.");
                Assert.That(player.Root.scene, Is.EqualTo(stage.scene));
                proof["previewOwnership"] = new JObject { ["rootSceneValid"] = player.Root.scene.IsValid(),
                    ["stageSceneValid"] = stage.scene.IsValid(), ["hideFlags"] = stage.hideFlags.ToString(),
                    ["meshParentIsStage"] = true, ["persistent"] = false };
                player.Seek(.75f); // Fixed original idle pose; no business feedback or match clock.
                type.GetMethod("Tick", Members).Invoke(portrait, new object[] { 0f });
                var nativeCamera = (Camera)Field(portrait, "camera");
                Assert.That(nativeCamera.transform.parent, Is.SameAs(stage.transform), "Camera and mesh belong to the same preview owner.");
                Assert.That(nativeCamera.orthographicSize, Is.EqualTo(720f / (130f * 2f)));
                Assert.That(surface.enabled && surface.texture, Is.True);
                var runtime = Field(player, "runtime"); var skeleton = Field(runtime, "skeleton");
                proof["displayedAttachments"] = Attachments(skeleton, player.Root.transform, nativeCamera);
                proof["meshVertices"] = player.Root.GetComponent<MeshFilter>().sharedMesh.vertexCount;
                nativeCamera.Render(); camera.Render();
                var full = Read(target, Path.Combine(output, "NativeGalaxy.png"));
                backgroundSlot = skeleton.GetType().GetMethod("FindSlot").Invoke(skeleton, new object[] { "Bmang124" });
                Assert.That(backgroundSlot, Is.Not.Null, "Exact original galaxy/cape slot.");
                attachment = Property(backgroundSlot, "Attachment");
                Assert.That(attachment, Is.Not.Null);
                Assert.That((string)Property(attachment, "Name"), Is.EqualTo("Bmang123"));
                // The native Slot.Attachment setter clears the FFD count/time.
                // Preserve the evaluated .75s deformation, not just its mesh
                // object, so hiding a slot cannot change the restored pose.
                var deformBuffer = (float[])Property(backgroundSlot, "AttachmentVertices");
                var deformation = (float[])deformBuffer.Clone();
                int deformationCount = Convert.ToInt32(Property(backgroundSlot, "AttachmentVerticesCount"));
                float attachmentTime = Convert.ToSingle(Property(backgroundSlot, "AttachmentTime"));
                float poseTime = player.Time;
                restoreBackground = () =>
                {
                    SetProperty(backgroundSlot, "Attachment", attachment);
                    Array.Copy(deformation, deformBuffer, deformation.Length);
                    SetProperty(backgroundSlot, "AttachmentVertices", deformBuffer);
                    SetProperty(backgroundSlot, "AttachmentVerticesCount", deformationCount);
                    SetProperty(backgroundSlot, "AttachmentTime", attachmentTime);
                };
                proof["evaluatedPose"] = new JObject { ["playerTime"] = poseTime,
                    ["attachmentTime"] = attachmentTime, ["ffdCount"] = deformationCount,
                    ["ffdValues"] = new JArray(deformation) };
                // body27/body15 is below the original watching camera, not an
                // on-screen positive control. Keep it measured and unchanged;
                // use the native visible face geometry as the body control.
                var lowerBody = skeleton.GetType().GetMethod("FindSlot").Invoke(skeleton, new object[] { "body27" });
                var lowerBodyVertices = Vertices(lowerBody);
                proof["offscreenBody27Vertices"] = new JArray(lowerBodyVertices);
                proof["offscreenBody27Roi"] = RectJson(Roi(lowerBodyVertices, player.Root.transform, nativeCamera));
                var bodySlot = skeleton.GetType().GetMethod("FindSlot").Invoke(skeleton, new object[] { "face2" });
                Assert.That(bodySlot, Is.Not.Null, "The actual original face is the visible body positive control.");
                Assert.That((string)Property(Property(bodySlot, "Attachment"), "Name"), Is.EqualTo("face"));
                var backgroundVertices = Vertices(backgroundSlot); var bodyVertices = Vertices(bodySlot);
                var backgroundRoi = Roi(backgroundVertices, player.Root.transform, nativeCamera);
                var bodyRoi = Roi(bodyVertices, player.Root.transform, nativeCamera);
                proof["backgroundSlot"] = "Bmang124"; proof["atlasRegion"] = "Bmang123";
                proof["bodySlot"] = "face2"; proof["bodyRegion"] = "face";
                proof["backgroundVertices"] = new JArray(backgroundVertices); proof["bodyVertices"] = new JArray(bodyVertices);
                proof["backgroundRoi"] = RectJson(backgroundRoi); proof["bodyRoi"] = RectJson(bodyRoi);
                proof["watchCamera"] = new JObject { ["orthographicSize"] = nativeCamera.orthographicSize,
                    ["position"] = new JArray(nativeCamera.transform.localPosition.x, nativeCamera.transform.localPosition.y, nativeCamera.transform.localPosition.z),
                    ["nativeTarget"] = new JArray(nativeCamera.targetTexture.width, nativeCamera.targetTexture.height) };
                Assert.That(backgroundRoi.width * backgroundRoi.height, Is.GreaterThan(10000));
                Assert.That(bodyRoi.width * bodyRoi.height, Is.GreaterThan(100));
                Color32[] hidden;
                try
                {
                    // Only a runtime skeleton attachment is changed, never the
                    // persistent JSON, page, prefab or any selectable hero list.
                    backgroundSlot.GetType().GetProperty("Attachment").SetValue(backgroundSlot, null);
                    Redraw(player); nativeCamera.Render(); camera.Render();
                    hidden = Read(target, Path.Combine(output, "WithoutGalaxy.png"));
                    Assert.That(player.Time, Is.EqualTo(poseTime), "A/B must not advance the native clock.");
                    Assert.That(Vertices(bodySlot).SequenceEqual(bodyVertices), Is.True, "A/B may not move or remove body geometry.");
                    Assert.That(Vertices(lowerBody).SequenceEqual(lowerBodyVertices), Is.True, "The original offscreen body geometry also remains exact.");
                }
                finally
                {
                    restoreBackground();
                    Redraw(player);
                }
                Assert.That(Property(backgroundSlot, "Attachment"), Is.SameAs(attachment));
                Assert.That(Convert.ToInt32(Property(backgroundSlot, "AttachmentVerticesCount")), Is.EqualTo(deformationCount));
                Assert.That(((float[])Property(backgroundSlot, "AttachmentVertices")).SequenceEqual(deformation), Is.True);
                Assert.That(Convert.ToSingle(Property(backgroundSlot, "AttachmentTime")), Is.EqualTo(attachmentTime));
                Assert.That(player.Time, Is.EqualTo(poseTime));
                proof["restoredPoseTime"] = player.Time; proof["restoredFfdExact"] = true;
                Assert.That(Vertices(backgroundSlot).SequenceEqual(backgroundVertices), Is.True, "Restore exact native attachment geometry.");
                nativeCamera.Render(); camera.Render(); var restored = Read(target, null);
                Assert.That(restored.SequenceEqual(full), Is.True, "The original runtime attachment must be exactly restored.");
                int purple = 0, bodyPixels = 0;
                for (int y = 0; y < Height; y++) for (int x = 0; x < Width; x++)
                {
                    int i = y * Width + x; var a = full[i]; var b = hidden[i];
                    if (backgroundRoi.Contains(new Vector2(x + .5f, y + .5f)) && a.r >= 24 && a.b >= 32 && a.b >= a.g + 6 &&
                        Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) >= 24) purple++;
                    if (bodyRoi.Contains(new Vector2(x + .5f, y + .5f)) && Math.Max(b.r, Math.Max(b.g, b.b)) >= 32) bodyPixels++;
                }
                proof["actualPurpleContributionPixels"] = purple; proof["bodyPixelsWithGalaxyHidden"] = bodyPixels;
                proof["restoredExact"] = true;
                Assert.That(purple, Is.GreaterThan(1000), "A visible native purple background contribution must reach the GPU; body pixels alone cannot pass.");
                Assert.That(bodyPixels, Is.GreaterThan(100), "The native body must still render independently when the background attachment is hidden.");
                proof["renderChecksPassed"] = true;
            }
            finally
            {
                restoreBackground?.Invoke();
                (portrait as IDisposable)?.Dispose();
                if (cameraObject) cameraObject.GetComponent<Camera>().targetTexture = null;
                if (canvasObject) Object.DestroyImmediate(canvasObject);
                if (cameraObject) Object.DestroyImmediate(cameraObject);
                if (target) { target.Release(); Object.DestroyImmediate(target); }
                proof["sourceBytesUnchanged"] = paths.Select(Sha).SequenceEqual(hashes);
                proof["cleanupRequested"] = true;
                File.WriteAllText(Path.Combine(output, "Geometry.json"), proof.ToString());
                Assert.That((bool)proof["sourceBytesUnchanged"], Is.True, "A/B must never write the source assets.");
            }
            yield return null;
            Assert.That(player.Root == null, Is.True, "The owned native stage and mesh must be destroyed after disposal.");
            proof["cleanupCompleted"] = true; proof["complete"] = true;
            File.WriteAllText(Path.Combine(output, "Geometry.json"), proof.ToString());
        }

        static T Load<T>(string path, string expectedGuid, JArray pins) where T : Object
        {
            var value = Assets.LoadAssetAtPath<T>(path); Assert.That(value, Is.Not.Null, path);
            Assert.That(UnityEditor.AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out string guid, out long id), Is.True);
            Assert.That(guid, Is.EqualTo(expectedGuid));
            pins.Add(new JObject { ["path"] = path, ["guid"] = guid, ["fileID"] = id, ["sha256"] = Sha(path) });
            return value;
        }
        static object Field(object value, string name)
        {
            for (var type = value.GetType(); type != null; type = type.BaseType)
            { var field = type.GetField(name, Members); if (field != null) return field.GetValue(value); }
            throw new MissingFieldException(value.GetType().FullName, name);
        }
        static object Property(object value, string name) => value.GetType().GetProperty(name).GetValue(value);
        static void SetProperty(object value, string name, object data) => value.GetType().GetProperty(name).SetValue(value, data);
        static void Redraw(ISkeletonPlayer player) => player.GetType().GetMethod("Redraw", Members).Invoke(player, null);
        static JArray Attachments(object skeleton, Transform root, Camera camera)
        {
            var rows = new JArray();
            foreach (var slot in (IEnumerable)Property(skeleton, "DrawOrder"))
            {
                var attachment = Property(slot, "Attachment");
                var row = new JObject { ["slot"] = (string)Property(Property(slot, "Data"), "Name"),
                    ["attachment"] = attachment == null ? JValue.CreateNull() : new JValue((string)Property(attachment, "Name")) };
                if (attachment != null)
                {
                    row["type"] = attachment.GetType().Name;
                    row["alpha"] = Convert.ToSingle(Property(slot, "A"));
                    if (attachment.GetType().Name == "RegionAttachment" || attachment.GetType().Name == "MeshAttachment" ||
                        attachment.GetType().Name == "SkinnedMeshAttachment")
                    {
                        var vertices = Vertices(slot); row["vertices"] = new JArray(vertices);
                        row["roi"] = RectJson(Roi(vertices, root, camera));
                    }
                }
                rows.Add(row);
            }
            return rows;
        }
        static float[] Vertices(object slot)
        {
            var a = Property(slot, "Attachment"); Assert.That(a, Is.Not.Null);
            int count = ((float[])Property(a, "UVs")).Length; Assert.That(count, Is.GreaterThanOrEqualTo(6));
            var vertices = new float[count];
            var method = a.GetType().GetMethods().Single(m => m.Name == "ComputeWorldVertices" && m.GetParameters().Length == 2);
            object owner = method.GetParameters()[0].ParameterType.IsInstanceOfType(slot) ? slot : Property(slot, "Bone");
            Assert.That(method.GetParameters()[0].ParameterType.IsInstanceOfType(owner), Is.True);
            method.Invoke(a, new object[] { owner, vertices });
            Assert.That(vertices.All(v => !float.IsNaN(v) && !float.IsInfinity(v)), Is.True);
            return vertices;
        }
        static Rect Roi(float[] vertices, Transform root, Camera camera)
        {
            float minX = Width, minY = Height, maxX = 0, maxY = 0;
            for (int i = 0; i < vertices.Length; i += 2)
            {
                var p = camera.WorldToViewportPoint(root.TransformPoint(new Vector3(vertices[i], vertices[i + 1], 0)));
                minX = Mathf.Min(minX, p.x * Width); maxX = Mathf.Max(maxX, p.x * Width);
                minY = Mathf.Min(minY, p.y * Height); maxY = Mathf.Max(maxY, p.y * Height);
            }
            return Rect.MinMaxRect(Mathf.Clamp(minX, 0, Width), Mathf.Clamp(minY, 0, Height),
                Mathf.Clamp(maxX, 0, Width), Mathf.Clamp(maxY, 0, Height));
        }
        static JArray RectJson(Rect r) => new JArray(r.x, r.y, r.width, r.height);
        static Color32[] Read(RenderTexture target, string path)
        {
            var before = RenderTexture.active; var pixels = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            try
            {
                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0); pixels.Apply();
                var data = pixels.GetPixels32(); if (path != null) File.WriteAllBytes(path, pixels.EncodeToPNG()); return data;
            }
            finally { RenderTexture.active = before; Object.DestroyImmediate(pixels); }
        }
        static string Sha(string path)
        {
            using var file = File.OpenRead(global::AstralOath.Editor.AssetNamePaths.Resolve(path));
            using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "").ToLowerInvariant();
        }
    }
}
#endif
