using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;

namespace AstralOath.Editor
{
    // Editor-only native axes;24 roles measured in the two real entrances at four ratios.
    public static class EnhanceLayoutAuthor
    {
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/EquipmentEnhancement.prefab";
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Guid = "13c818b709820cb40b851e0c3ff4887d";
        sealed class Target
        {
            internal readonly string Id, Path;
            internal readonly int Kind;
            internal Target(string id, string path, int kind) { Id = id; Path = path; Kind = kind; }
        }
        // Kind: fixedXY, fixedY/pointX, fullWidth/fixedY, topEdge/fullWidth, backgroundStretch.
        static readonly Target[] Targets = {
            new Target("905306648869308690", "MatQtyPopup5022/RegisterMaterial/QuantityTitle", 0),
            new Target("1307821283268972388", "MatQtyPopup5022/RegisterMaterial/TitleRule", 0),
            new Target("1568104031007597991", "MatQtyPopup5022/RegisterMaterial/QuantityInstruction", 0),
            new Target("3565661223014165383", "MatQtyPopup5022/RegisterMaterial/QuantityCount", 0),
            new Target("2050625249701751615", "MatQtyPopup5022/RegisterMaterial/QuantitySlider", 0),
            new Target("387640089265407725", "NativeDivider/Ornament0", 1),
            new Target("8632279173355867364", "NativeDivider/Ornament0", 1),
            new Target("954133605393673430", "NativeDivider/Ornament1", 1),
            new Target("598242383370141221", "NativeDivider/Ornament1", 1),
            new Target("3211521482145619849", "EquipmentInformation/StatusCD54", 2),
            new Target("4154205893987846149", "SelectedMaterial1/IngredientCount1", 2),
            new Target("7547844087389262590", "MatQtyPopup5022/RegisterMaterial/QuantitySlider/Track", 2),
            new Target("1102742826560959534", "EquipmentInformation/MainPropertyRule", 2),
            new Target("7473539088587077893", "SelectedMaterial2/IngredientCount2", 2),
            new Target("5264751307126906616", "EquipmentInformation/TitleRule", 2),
            new Target("3135976517867801674", "SelectedMaterial4/IngredientCount4", 2),
            new Target("685468456581688821", "SelectedMaterial3/IngredientCount3", 2),
            new Target("6939299011058864371", "SelectedMaterial0/IngredientCount0", 2),
            new Target("5894593867640379172", "EquipmentInformation/SubPropertyRule", 2),
            new Target("2170862667502545658", "EquipmentInformation/SetBacking", 2),
            new Target("7821649513994051939", "MatQtyPopup5022/RegisterMaterial", 1),
            new Target("6949804634616272550", "EnhancementTopBar", 3),
            new Target("5588311279811504144", "BodyBgViewportB80D/BodySourceBackground", 4),
            new Target("8510986448195464305", "BodyBgViewportB80D", 4),
        };
        static readonly string[] Ids = Targets.Select(target => target.Id).ToArray();
        static readonly string[] Fields = { "m_AnchorMin", "m_AnchorMax", "m_AnchoredPosition", "m_SizeDelta" };
        static Vector2[] Anchors(int kind)
        {
            if (kind == 0 || kind == 1) return new[] { Vector2.one * .5f, Vector2.one * .5f };
            if (kind == 2) return new[] { new Vector2(0, .5f), new Vector2(1, .5f) };
            if (kind == 3) return new[] { new Vector2(0, 1), Vector2.one };
            return new[] { Vector2.zero, Vector2.one };
        }
        static Vector2[] Geometry(RectTransform rect, int kind)
        {
            var parent = rect.parent as RectTransform;
            if (!parent || parent.rect.height <= 0 || rect.rect.width <= 0 || rect.rect.height <= 0)
                throw new InvalidOperationException("强化静态节点缺少真实正Y父尺寸或正自身矩形。");
            var anchors = Anchors(kind);
            if (kind != 0 && (rect.anchorMin.x != anchors[0].x || rect.anchorMax.x != anchors[1].x))
                throw new InvalidOperationException("强化非固定X角色试图改变原横向依赖。");
            if (kind == 0 && Vector2.Distance(parent.rect.size, new Vector2(1135.5f, 615)) > .003f)
                throw new InvalidOperationException("强化数量框固定角色父边界改变。");
            if (parent.rect.width == 0 && (kind != 1 || rect.anchorMin.x != .5f || rect.anchorMax.x != .5f || Mathf.Abs(parent.rect.height - 918) > .003f))
                throw new InvalidOperationException("强化零宽父轴不是已声明的918高竖装饰原点。");
            var position = rect.anchoredPosition; var delta = rect.sizeDelta;
            for (int axis = 0; axis < 2; axis++)
            {
                if (rect.anchorMin[axis] == anchors[0][axis] && rect.anchorMax[axis] == anchors[1][axis]) continue;
                if (parent.rect.size[axis] <= 0) throw new InvalidOperationException("禁止在零父轴估算布局。");
                float oldReference = rect.anchorMin[axis] + (rect.anchorMax[axis] - rect.anchorMin[axis]) * rect.pivot[axis];
                float newReference = anchors[0][axis] + (anchors[1][axis] - anchors[0][axis]) * rect.pivot[axis];
                position[axis] += parent.rect.size[axis] * (oldReference - newReference);
                delta[axis] = rect.rect.size[axis] - parent.rect.size[axis] * (anchors[1][axis] - anchors[0][axis]);
            }
            return new[] { anchors[0], anchors[1], position, delta };
        }
        internal static void ConfigureNew(RectTransform root)
        {
            WithFrame(root, () =>
            {
                var rects = root.GetComponentsInChildren<RectTransform>(true);
                var changes = new Dictionary<RectTransform, Vector2[]>();
                foreach (var group in Targets.GroupBy(target => target.Path))
                {
                    var found = rects.Where(rect => PathOf(rect, root) == group.Key).ToArray();
                    if (found.Length != group.Count() || group.Select(target => target.Kind).Distinct().Count() != 1)
                        throw new InvalidOperationException("强化创建路径数量或布局归属不一致：" + group.Key);
                    foreach (var rect in found) changes.Add(rect, Geometry(rect, group.First().Kind));
                }
                foreach (var change in changes)
                {
                    var rect = change.Key; var values = change.Value;
                    rect.anchorMin = values[0]; rect.anchorMax = values[1]; rect.anchoredPosition = values[2]; rect.sizeDelta = values[3];
                }
            });
        }
        static string PathOf(Transform rect, Transform root) => rect == root ? "" : rect.parent == root ? rect.name : PathOf(rect.parent, root) + "/" + rect.name;
        internal static void WithFrame(RectTransform root, Action action)
        {
            // The real two entrances were measured at logical height1080 in all four ratios.
            // Width1920 is only an authoring frame; all variable X vectors are retained exactly.
            var frame = (RectTransform)new GameObject("EnhanceFrame", typeof(RectTransform)).transform;
            // A prefab-contents root belongs to its isolated preview scene. Parenting it
            // under an object in the active scene transfers that ownership and makes
            // UnloadPrefabContents invalid even after detaching it again.
            if (frame.gameObject.scene != root.gameObject.scene)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(frame.gameObject, root.gameObject.scene);
            // The caller's ExecuteAlways layout components must remain in their real scene.
            // DontSaveInEditor temporarily removes this hierarchy from that scene when a
            // layout component is re-enabled. The frame is destroyed in finally below.
            frame.gameObject.hideFlags = HideFlags.HideInHierarchy; frame.sizeDelta = new Vector2(1920, 1080);
            var parent = root.parent; int sibling = root.GetSiblingIndex();
            var min = root.anchorMin; var max = root.anchorMax; var size = root.sizeDelta; var pivot = root.pivot;
            var position = root.anchoredPosition3D; var scale = root.localScale; var rotation = root.localRotation;
            void Restore() { root.anchorMin = min; root.anchorMax = max; root.pivot = pivot; root.sizeDelta = size; root.anchoredPosition3D = position; root.localScale = scale; root.localRotation = rotation; }
            try { root.SetParent(frame, false); Restore(); action(); }
            finally { root.SetParent(parent, false); root.SetSiblingIndex(sibling); Restore(); UnityEngine.Object.DestroyImmediate(frame.gameObject); }
        }
        [MenuItem("Tools/游戏主页/更新强化静态布局")]
        public static void Generate()
        {
            // No Load/Save roundtrip: patch24 source Rects and preserve all other raw bytes.
            var original = new[] { Page, Page + ".meta", Hero, Hero + ".meta" }.ToDictionary(AssetNamePaths.ResolveAsset,
                path => System.IO.File.ReadAllBytes(AssetNamePaths.ResolveAsset(path)));
            string path = AssetNamePaths.ResolveAsset(Page);
            var errors = new List<string>();
            Application.LogCallback observe = (message, stack, type) => { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message); };
            Application.logMessageReceived += observe;
            try
            {
                if (NameAssetDb.AssetPathToGUID(Page) != Guid) throw new InvalidOperationException("强化源GUID改变。");
                ValidateConsumer(original[AssetNamePaths.ResolveAsset(Hero)]);
                var source = NameAssetDb.LoadAssetAtPath<GameObject>(Page);
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
                var changes = new Dictionary<string, Vector2[]>();
                try
                {
                    WithFrame((RectTransform)instance.transform, () =>
                    {
                        var rects = instance.GetComponentsInChildren<RectTransform>(true).Select(rect => new { Rect = rect, Id = LocalId(rect) }).Where(value => Ids.Contains(value.Id)).ToArray();
                        if (rects.Length != 24 || rects.Select(role => role.Id).Distinct().Count() != 24)
                            throw new InvalidOperationException("强化24静态角色原fileID闭包不完整。");
                        foreach (var role in rects)
                        {
                            var target = Targets.Single(value => value.Id == role.Id);
                            if (PathOf(role.Rect, instance.transform) != target.Path) throw new InvalidOperationException("强化原身份路径改变：" + role.Id);
                            changes.Add(role.Id, Geometry(role.Rect, target.Kind));
                        }
                    });
                }
                finally { UnityEngine.Object.DestroyImmediate(instance); }
                byte[] merged = Merge(original[path], changes);
                System.IO.File.WriteAllBytes(path, merged); NameAssetDb.ImportAsset(Page, ImportAssetOptions.ForceSynchronousImport);
                foreach (var file in original)
                {
                    byte[] expected = file.Key == path ? merged : file.Value;
                    if (!System.IO.File.ReadAllBytes(file.Key).SequenceEqual(expected)) throw new InvalidOperationException("强化窄迁移触发未授权原文改写：" + file.Key);
                }
                if (errors.Count != 0) throw new InvalidOperationException("强化窄迁移出现Unity错误：" + errors[0]);
            }
            catch
            {
                foreach (var file in original) System.IO.File.WriteAllBytes(file.Key, file.Value);
                try { NameAssetDb.ImportAsset(Page, ImportAssetOptions.ForceSynchronousImport); }
                finally { foreach (var file in original) System.IO.File.WriteAllBytes(file.Key, file.Value); }
                throw;
            }
            finally { Application.logMessageReceived -= observe; }
        }
        static string LocalId(UnityEngine.Object value)
        {
            var source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source ? source : value, out string guid, out long id)) return "";
            return guid == Guid ? id.ToString(CultureInfo.InvariantCulture) : "";
        }

        // Pure24-document boundary; every other byte comes from execution start.
        static readonly Regex Header = new Regex(@"^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n");
        static readonly Regex Modification = new Regex(@"^    - target: \{fileID: (-?\d+), guid: ([a-f0-9]{32}), type: 3\}\r?\n      propertyPath: ([^\r\n]+)\r?\n", RegexOptions.Multiline);
        static void ValidateConsumer(byte[] bytes)
        {
            foreach (Match entry in Modification.Matches(new UTF8Encoding(false, true).GetString(bytes)))
                if (entry.Groups[2].Value == Guid && Ids.Contains(entry.Groups[1].Value) &&
                    Regex.IsMatch(entry.Groups[3].Value, @"^m_(AnchorMin|AnchorMax|AnchoredPosition|SizeDelta)\.[xy]$"))
                    throw new InvalidOperationException("强化继承入口存在24静态角色显式覆盖，须先审查而不能静默删除。");
        }
        static byte[] Merge(byte[] bytes, Dictionary<string, Vector2[]> changes)
        {
            if (changes.Count != 24 || !Ids.All(changes.ContainsKey)) throw new InvalidOperationException("强化迁移不是24原角色闭包。");
            foreach (var target in Targets)
            {
                var values = changes[target.Id]; var expected = Anchors(target.Kind);
                if (values.Length != 4 || values[0] != expected[0] || values[1] != expected[1]) throw new InvalidOperationException("强化24原角色锚点归属改变。");
            }
            return MergeRects(bytes, changes);
        }
        internal static byte[] MergeRects(byte[] bytes, Dictionary<string, Vector2[]> changes)
        {
            if (changes.Count == 0) throw new InvalidOperationException("强化原Rect迁移闭包为空。");
            var utf8 = new UTF8Encoding(false, true); var parts = Regex.Split(utf8.GetString(bytes), @"(?=^---)", RegexOptions.Multiline);
            var found = new HashSet<string>();
            for (int i = 1; i < parts.Length; i++)
            {
                var header = Header.Match(parts[i]);
                if (!header.Success) throw new InvalidOperationException("强化YAML文档头无效。");
                string id = header.Groups[2].Value;
                if (!changes.TryGetValue(id, out var values)) continue;
                if (!found.Add(id) || header.Groups[1].Value != "224" || header.Groups[3].Success || values.Length != 4 ||
                    !StandardAxis(values[0].x, values[1].x) || !StandardAxis(values[0].y, values[1].y) ||
                    values.Any(value => float.IsNaN(value.x) || float.IsNaN(value.y) || float.IsInfinity(value.x) || float.IsInfinity(value.y))) throw new InvalidOperationException("强化原Rect身份或固定布局值无效。");
                for (int field = 0; field < Fields.Length; field++)
                {
                    var pattern = new Regex(@"(?m)^  " + Fields[field] + @": [^\r\n]*(\r?\n|$)");
                    var matches = pattern.Matches(parts[i]);
                    if (matches.Count != 1) throw new InvalidOperationException("强化原Rect布局字段缺失或重复。");
                    string value = "{x: " + values[field].x.ToString("R", CultureInfo.InvariantCulture) + ", y: " + values[field].y.ToString("R", CultureInfo.InvariantCulture) + "}";
                    parts[i] = pattern.Replace(parts[i], match => "  " + Fields[field] + ": " + value + match.Groups[1].Value);
                }
            }
            if (found.Count != changes.Count) throw new InvalidOperationException("强化原Rect文档闭包不完整。");
            return utf8.GetBytes(string.Concat(parts));
        }
        static bool StandardAxis(float min, float max) => min == max && (min == 0 || min == .5f || min == 1) || min == 0 && max == 1;
    }
}
