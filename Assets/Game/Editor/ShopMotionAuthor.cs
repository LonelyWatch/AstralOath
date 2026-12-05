using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Shop;
using AstralOath.Client.Skeletons;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Newtonsoft.Json.Linq;
using Object = UnityEngine.Object;
using PrefabUtility = AstralOath.Editor.NamePrefabs;
using Q = AstralOath.Editor.QuantityUiBuilder;

namespace AstralOath.Editor
{
    public static class ShopMotionAuthor
    {
        public const string ArtPath = "Assets/Game/Modules/Shop/Res/Effects/Motion/ShopMotionArt.asset";
        const string Art = "Assets/Game/Modules/Shop/Res/Effects/Motion/";
        const string MaterialPath = "Assets/Game/Common/Res/Materials/SkeletonSurface.mat";
        const string Window = "Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab";
        const string OriginalPage = "uieff_shop_iap_crystal_deco.sct";
        const string StaticPath = Art + "SkyStoneDeco.png";
        const string OverlayPath = "Assets/Game/Common/Res/Materials/SourceOverlay.mat";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        // Existing CFX bounds, player, PMA/additive material and nine-second clock are not touched.
        [MenuItem("Tools/商店/仅接入天空石静态装饰")]
        public static void GenerateStatic()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_SHOP_STATIC_AUTHOR");
            DirectoryInfo workspace = null;
            for (var folder = new DirectoryInfo(Application.dataPath).Parent; folder != null; folder = folder.Parent)
                if (File.Exists(Path.Combine(folder.FullName, "AGENTS.md"))) workspace = folder;
            if (workspace == null || string.IsNullOrEmpty(output) || !Path.IsPathRooted(output) ||
                !Path.GetFullPath(output).StartsWith(Path.Combine(workspace.FullName, ".artifacts") + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any()))
                throw new InvalidDataException("Static shop output must be a fresh absolute workspace .artifacts directory.");

            var prefab = Q.Load<GameObject>(Window); var map = prefab.GetComponent<BindingMap>();
            var animated = map.Require<RawImage>("commerceMotion");
            var native = animated.transform.parent as RectTransform;
            if (!native || native.name != "NativeContent" || native.parent.name != "ShopMotion" ||
                native.rect.size != new Vector2(1280, 720)) throw new InvalidDataException("The existing native CFX owner changed.");
            var sprite = Q.Load<Sprite>(StaticPath); var material = Q.Load<Material>(OverlayPath);
            if (Hash(File.ReadAllBytes(Physical(StaticPath))) != "1aae265b96ea01604f969ee45081bc360bc3509b08f77fd94b7119b11fff4600" ||
                sprite.rect.size != new Vector2(649, 117)) throw new InvalidDataException("The original static image changed.");
            string file = Physical(Window), meta = file + ".meta";
            byte[] before = File.ReadAllBytes(file), beforeMeta = File.ReadAllBytes(meta);
            string raw = Utf8.GetString(before), candidate = raw;
            var preserved = Directory.GetFiles(Physical(Art.TrimEnd('/'))).Where(p => !p.EndsWith("SkyStoneDeco.png", StringComparison.Ordinal) &&
                !p.EndsWith("SkyStoneDeco.png.meta", StringComparison.Ordinal)).ToDictionary(p => p, p => Hash(File.ReadAllBytes(p)));
            var images = prefab.GetComponentsInChildren<Image>(true).Where(i => i.name == "SkyStoneDeco").ToArray();
            var ids = new JObject();
            if (images.Length != 0)
            {
                if (images.Length != 1) throw new InvalidDataException("Static layer is not unique.");
                ValidateStatic(map, images[0], animated, sprite, material);
            }
            else
            {
                if (raw.Contains("key: commerceMotionBase")) throw new InvalidDataException("Partial static binding exists.");
                long nativeId = Local(native), animatedId = Local(animated.rectTransform), mapId = Local(map);
                long go = NewId("GameObject"), rect = NewId("RectTransform"), canvas = NewId("CanvasRenderer"), image = NewId("Image");
                foreach (long id in new[] { go, rect, canvas, image })
                    if (id <= 0 || Regex.IsMatch(raw, @"(?m)^--- !u!\d+ &" + id + @"(?:\r?$| )")) throw new InvalidDataException("New static identity collides: " + id);
                string nl = raw.Contains("\r\n") ? "\r\n" : "\n";
                string parentDoc = Doc(raw, nativeId), mapDoc = Doc(raw, mapId);
                string child = "  - {fileID: " + animatedId + "}";
                if (Regex.Matches(parentDoc, @"(?m)^" + Regex.Escape(child) + @"\r?$").Count != 1)
                    throw new InvalidDataException("Expected the existing CFX child once in the native owner.");
                string changedParent = parentDoc.Replace(child, "  - {fileID: " + rect + "}" + nl + child);
                if (!Regex.IsMatch(mapDoc, @"(?s)\n  entries:.*\n    component: \{fileID: \d+\}\s*\z"))
                    throw new InvalidDataException("Unexpected BindingMap serialization.");
                string end = mapDoc.Substring(mapDoc.TrimEnd('\r', '\n').Length);
                string changedMap = mapDoc.TrimEnd('\r', '\n') + nl + "  - key: commerceMotionBase" + nl + "    component: {fileID: " + image + "}" + end;
                candidate = raw.Replace(parentDoc, changedParent).Replace(mapDoc, changedMap);
                var imageScript = MonoScript.FromMonoBehaviour(prefab.GetComponentsInChildren<Image>(true).First(i => i.GetType() == typeof(Image)));
                if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(imageScript, out string scriptGuid, out long scriptId) || scriptId != 11500000)
                    throw new InvalidDataException("The standard UGUI Image script identity is missing.");
                if (!candidate.EndsWith(nl, StringComparison.Ordinal)) throw new InvalidDataException("Expected terminated existing prefab documents.");
                candidate += StaticDocuments(go, rect, canvas, image, nativeId, native.gameObject.layer, scriptGuid, sprite, material).Replace("\r\n", "\n").Replace("\n", nl);
                ids = new JObject { ["native"] = nativeId, ["bindingMap"] = mapId, ["gameObject"] = go, ["rect"] = rect, ["canvas"] = canvas, ["image"] = image };
            }
            Directory.CreateDirectory(output);
            File.WriteAllBytes(Path.Combine(output, "BeforeShop.prefab"), before);
            File.WriteAllBytes(Path.Combine(output, "BeforeShop.prefab.meta"), beforeMeta);
            byte[] after = Utf8.GetBytes(candidate);
            if (!after.SequenceEqual(before))
            {
                File.WriteAllBytes(Path.Combine(output, "CandidateShop.prefab"), after);
                try
                {
                    File.WriteAllBytes(file, after);
                    AssetDatabase.ImportAsset(Window, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    if (!File.ReadAllBytes(file).SequenceEqual(after) || !File.ReadAllBytes(meta).SequenceEqual(beforeMeta) ||
                        preserved.Any(p => Hash(File.ReadAllBytes(p.Key)) != p.Value)) throw new InvalidDataException("Unexpected write outside static four documents, native child list and binding.");
                    var saved = Q.Load<GameObject>(Window).GetComponent<BindingMap>();
                    ValidateStatic(saved, saved.Require<Image>("commerceMotionBase"), saved.Require<RawImage>("commerceMotion"), sprite, material);
                }
                catch
                {
                    File.WriteAllBytes(file, before); File.WriteAllBytes(meta, beforeMeta);
                    AssetDatabase.ImportAsset(Window, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
                    throw;
                }
            }
            File.WriteAllText(Path.Combine(output, "Applied.json"), new JObject { ["status"] = after.SequenceEqual(before) ? "AlreadyCorrectNoAssetWriteOrImport" : "AddedStaticImageOnly",
                ["asset"] = Window, ["beforeSHA256"] = Hash(before), ["afterSHA256"] = Hash(after), ["metaSHA256"] = Hash(beforeMeta), ["ids"] = ids,
                ["cfXFilesPreserved"] = JObject.FromObject(preserved), ["noFullSave"] = true }.ToString(), Utf8);
        }

        [MenuItem("Tools/商店/接入原版天空石装饰")]
        public static void Generate()
        {
            var root = PrefabUtility.LoadPrefabContents(Window);
            try { ConfigureNew(root.GetComponent<BindingMap>()); PrefabUtility.SaveAsPrefabAsset(root, Window); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        public static void ConfigureNew(BindingMap map)
        {
            var art = EnsureArt();
            var root = map.transform.Find("ShopMotion") as RectTransform;
            if (!root)
            {
                root = CommerceUiBuilder.Fill((RectTransform)map.transform, "ShopMotion");
                root.SetSiblingIndex(1);
                var native = Q.Box(root, "NativeContent", Vector2.zero, new Vector2(1280, 720));
                var layout = root.gameObject.AddComponent<AuthoredHeightLayout>();
                var serialized = new SerializedObject(layout);
                serialized.FindProperty("content").objectReferenceValue = native;
                serialized.FindProperty("authoredHeight").floatValue = 720;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                var output = Q.Box(native, "CashDecoration", Vector2.zero, Vector2.zero).gameObject.AddComponent<RawImage>();
                output.raycastTarget = false;
            }
            var surface = root.Find("NativeContent/CashDecoration").GetComponent<RawImage>();
            // Original shop_skystone_base_renew: n_skystone640/66 at.9, child n_eff_skystone143/598.
            // Assigning this CFX to that native anchor is an explicit candidate, pending actual video comparison.
            surface.rectTransform.anchoredPosition = new Vector2(128.7f, 244.2f) + art.bounds.center * .9f;
            surface.rectTransform.sizeDelta = art.bounds.size * .9f;
            surface.material = art.composite;
            Add(map, "commerceMotionRoot", root.gameObject); Add(map, "commerceMotion", surface);
            ConfigureStatic(map, surface);
            root.gameObject.SetActive(false);
        }

        static void ConfigureStatic(BindingMap map, RawImage animated)
        {
            var native = (RectTransform)animated.transform.parent;
            var node = native.Find("SkyStoneDeco") as RectTransform;
            if (!node) node = Q.Box(native, "SkyStoneDeco", new Vector2(118.8f, 241.5f), new Vector2(584.1f, 105.3f));
            var image = node.GetComponent<Image>() ?? node.gameObject.AddComponent<Image>();
            node.anchorMin = node.anchorMax = node.pivot = new Vector2(.5f, .5f);
            node.anchoredPosition = new Vector2(118.8f, 241.5f); node.sizeDelta = new Vector2(584.1f, 105.3f);
            image.sprite = Q.Load<Sprite>(StaticPath); image.material = Q.Load<Material>(OverlayPath);
            image.type = Image.Type.Simple; image.color = Color.white; image.raycastTarget = false;
            node.SetSiblingIndex(Mathf.Min(node.GetSiblingIndex(), animated.transform.GetSiblingIndex()));
            Add(map, "commerceMotionBase", image);
        }

        static void ValidateStatic(BindingMap map, Image image, RawImage animated, Sprite sprite, Material material)
        {
            var r = image.rectTransform;
            if (map.Require<Image>("commerceMotionBase") != image || r.parent != animated.transform.parent || r.GetSiblingIndex() >= animated.transform.GetSiblingIndex() ||
                image.sprite != sprite || image.material != material || image.color != Color.white || image.type != Image.Type.Simple || image.raycastTarget ||
                r.anchorMin != new Vector2(.5f, .5f) || r.anchorMax != new Vector2(.5f, .5f) || r.pivot != new Vector2(.5f, .5f) ||
                r.anchoredPosition != new Vector2(118.8f, 241.5f) || r.sizeDelta != new Vector2(584.1f, 105.3f))
                throw new InvalidDataException("The static original image contract changed.");
        }

        static long Local(Object value)
        {
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out string guid, out long id) || guid != AssetDatabase.AssetPathToGUID(Window) || id <= 0)
                throw new InvalidDataException("Expected an owned persistent ShopWindow component.");
            return id;
        }
        static long NewId(string role) { using var sha = SHA256.Create(); return BitConverter.ToInt64(sha.ComputeHash(Utf8.GetBytes(Window + "/ShopMotion/NativeContent/SkyStoneDeco/" + role)), 0) & long.MaxValue; }
        static string Doc(string raw, long id)
        {
            var matches = Regex.Matches(raw, @"(?ms)^--- !u!\d+ &" + id + @"\r?\n.*?(?=^--- !u!|\z)");
            if (matches.Count != 1) throw new InvalidDataException("Expected one existing saved document: " + id);
            return matches[0].Value;
        }
        static string Physical(string asset) => Path.Combine(Application.dataPath, asset.Substring("Assets/".Length));
        static string Hash(byte[] bytes) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }

        static string StaticDocuments(long go, long rect, long canvas, long image, long parent, int layer, string script, Sprite sprite, Material material)
        {
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite, out string spriteGuid, out long spriteId) ||
                !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(material, out string materialGuid, out long materialId)) throw new InvalidDataException("Static art identities are missing.");
            return @"--- !u!1 &@GO@
GameObject:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  serializedVersion: 6
  m_Component:
  - component: {fileID: @RECT@}
  - component: {fileID: @CANVAS@}
  - component: {fileID: @IMAGE@}
  m_Layer: @LAYER@
  m_Name: SkyStoneDeco
  m_TagString: Untagged
  m_Icon: {fileID: 0}
  m_NavMeshLayer: 0
  m_StaticEditorFlags: 0
  m_IsActive: 1
--- !u!224 &@RECT@
RectTransform:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  m_GameObject: {fileID: @GO@}
  m_LocalRotation: {x: 0, y: 0, z: 0, w: 1}
  m_LocalPosition: {x: 0, y: 0, z: 0}
  m_LocalScale: {x: 1, y: 1, z: 1}
  m_ConstrainProportionsScale: 0
  m_Children: []
  m_Father: {fileID: @PARENT@}
  m_LocalEulerAnglesHint: {x: 0, y: 0, z: 0}
  m_AnchorMin: {x: 0.5, y: 0.5}
  m_AnchorMax: {x: 0.5, y: 0.5}
  m_AnchoredPosition: {x: 118.8, y: 241.5}
  m_SizeDelta: {x: 584.1, y: 105.3}
  m_Pivot: {x: 0.5, y: 0.5}
--- !u!222 &@CANVAS@
CanvasRenderer:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  m_GameObject: {fileID: @GO@}
  m_CullTransparentMesh: 1
--- !u!114 &@IMAGE@
MonoBehaviour:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  m_GameObject: {fileID: @GO@}
  m_Enabled: 1
  m_EditorHideFlags: 0
  m_Script: {fileID: 11500000, guid: @SCRIPT@, type: 3}
  m_Name: 
  m_EditorClassIdentifier: 
  m_Material: {fileID: @MATERIALID@, guid: @MATERIALGUID@, type: 2}
  m_Color: {r: 1, g: 1, b: 1, a: 1}
  m_RaycastTarget: 0
  m_RaycastPadding: {x: 0, y: 0, z: 0, w: 0}
  m_Maskable: 1
  m_OnCullStateChanged:
    m_PersistentCalls:
      m_Calls: []
  m_Sprite: {fileID: @SPRITEID@, guid: @SPRITEGUID@, type: 3}
  m_Type: 0
  m_PreserveAspect: 0
  m_FillCenter: 1
  m_FillMethod: 4
  m_FillAmount: 1
  m_FillClockwise: 1
  m_FillOrigin: 0
  m_UseSpriteMesh: 0
  m_PixelsPerUnitMultiplier: 1
".Replace("@GO@", go.ToString()).Replace("@RECT@", rect.ToString()).Replace("@CANVAS@", canvas.ToString()).Replace("@IMAGE@", image.ToString())
                .Replace("@PARENT@", parent.ToString()).Replace("@LAYER@", layer.ToString()).Replace("@SCRIPT@", script)
                .Replace("@SPRITEID@", spriteId.ToString()).Replace("@SPRITEGUID@", spriteGuid).Replace("@MATERIALID@", materialId.ToString()).Replace("@MATERIALGUID@", materialGuid);
        }

        static ShopMotionArt EnsureArt()
        {
            var material = NameAssetDb.LoadAssetAtPath<Material>(MaterialPath);
            var shader = Q.Load<Shader>("Assets/Game/Common/Res/Materials/SkeletonSurface.shader");
            if (!material) { material = new Material(shader) { name = "SkeletonSurface" }; NameAssetDb.CreateAsset(material, MaterialPath); }
            if (material.shader != shader) throw new InvalidOperationException("Shared skeleton surface material ownership changed.");
            var skeleton = Q.Load<TextAsset>(Art + "CashSkeleton.json"); var atlas = Q.Load<TextAsset>(Art + "CashAtlas.txt");
            var page = Q.Load<Texture2D>(Art + "CashDeco.png");
            var source = new SkeletonPlayerSource(skeleton.text, atlas.text, new Dictionary<string, Texture2D> { [OriginalPage] = page }, true);
            var stage = new GameObject("ShopMotionSample") { hideFlags = HideFlags.HideAndDontSave };
            ISkeletonPlayer player = null;
            Rect bounds;
            try
            {
                player = new SkeletonPlayerFactory().Create(source, stage.transform);
                if (player.Version != "3.8.99" || player.Animations.Count != 1 || player.Animations[0].Name != "animation")
                    throw new InvalidOperationException("Original cash CFX skeleton identity or animation changed.");
                foreach (var renderer in player.Root.GetComponentsInChildren<Renderer>(true)) renderer.forceRenderingOff = true;
                player.Play("animation", false);
                var filter = player.Root.GetComponent<MeshFilter>();
                Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity), max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
                int frames = Mathf.CeilToInt(player.Duration * 30);
                for (int frame = 0; frame <= frames; frame++)
                {
                    player.Seek(Mathf.Min(frame / 30f, player.Duration));
                    if (filter.sharedMesh.vertexCount == 0) continue;
                    var box = filter.sharedMesh.bounds;
                    min = Vector2.Min(min, (Vector2)box.min / source.Scale); max = Vector2.Max(max, (Vector2)box.max / source.Scale);
                }
                if (frames < 2 || !float.IsFinite(min.x) || !float.IsFinite(min.y) || max.x <= min.x || max.y <= min.y)
                    throw new InvalidOperationException("Native source motion produced no positive sampled geometry.");
                min -= Vector2.one * 8; max += Vector2.one * 8;
                bounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            }
            finally { player?.Dispose(); Object.DestroyImmediate(stage); }
            var art = NameAssetDb.LoadAssetAtPath<ShopMotionArt>(ArtPath);
            if (!art) { art = ScriptableObject.CreateInstance<ShopMotionArt>(); art.name = "ShopMotionArt"; NameAssetDb.CreateAsset(art, ArtPath); }
            art.skeleton = skeleton; art.atlas = atlas; art.page = page; art.pageName = OriginalPage;
            art.animationName = "animation"; art.composite = material; art.bounds = bounds;
            EditorUtility.SetDirty(art); NameAssetDb.SaveAssetIfDirty(art); NameAssetDb.SaveAssetIfDirty(material);
            return art;
        }

        static void Add(BindingMap map, string key, Object value)
        {
            var data = new SerializedObject(map); var entries = data.FindProperty("entries");
            for (int i = 0; i < entries.arraySize; i++)
                if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == key)
                {
                    if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("component").objectReferenceValue != value)
                        throw new InvalidOperationException("Shop motion binding ownership changed: " + key);
                    return;
                }
            int index = entries.arraySize++; var entry = entries.GetArrayElementAtIndex(index);
            entry.FindPropertyRelative("key").stringValue = key; entry.FindPropertyRelative("component").objectReferenceValue = value;
            data.ApplyModifiedPropertiesWithoutUndo(); map.Validate();
        }
    }
}
