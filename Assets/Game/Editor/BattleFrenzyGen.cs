using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class BattleFrenzyGen
    {
        public const string PrefabPath = "Assets/Game/Modules/BattleScene/Res/Prefab/BattleFrenzy.prefab";
        private const string ArtPath = "Assets/Game/Modules/BattleScene/Res/Textures/Frenzy/";
        private const string CopyPath = "Assets/Game/Modules/BattleScene/Configs/BattleOnlineZhHans.json";
        private static readonly Vector2 TopRight = Vector2.one, Middle = Vector2.one * .5f;

        [MenuItem("Tools/战斗/生成狂热控件")]
        public static void Generate()
        {
            var manifest = JObject.Parse(File.ReadAllText("Config/BattleFrenzy/Art.json"));
            string source = Environment.GetEnvironmentVariable("ASTRAL_FRENZY_ART_SOURCE");
            if (string.IsNullOrWhiteSpace(source)) source = SourceOrigins.Resolve((string)manifest["sourceDirectory"]);
            var sprites = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            Directory.CreateDirectory(ArtPath);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            foreach (JObject row in manifest["rows"])
            {
                string name = (string)row["name"], input = Path.Combine(source, (string)row["source"]);
                byte[] bytes = File.ReadAllBytes(input);
                if (Hash(bytes) != (string)row["sha256"]) throw new InvalidDataException("Frenzy source image changed: " + input);
                string path = ArtPath + name + ".png";
                if (File.Exists(path) && !bytes.SequenceEqual(File.ReadAllBytes(path)))
                    throw new InvalidDataException("Existing Frenzy image differs from the frozen source: " + path);
                if (!File.Exists(path)) File.WriteAllBytes(path, bytes);
                NameAssetDb.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)NameImporter.GetAtPath(path);
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 100;
                importer.mipmapEnabled = false;
                importer.isReadable = false;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.spriteBorder = name == "FrenzyFrame" ? new Vector4(44, 48, 48, 44) :
                    name == "FrenzyPlate" || name == "FrenzyPress" ? new Vector4(15, 16, 15, 15) :
                    name == "FrenzyTitleRule" ? new Vector4(32, 4, 32, 4) :
                    name == "FrenzyFooterRule" ? new Vector4(5, 1, 5, 1) : Vector4.zero;
                importer.SaveAndReimport();
                sprites.Add(name, NameAssetDb.LoadAssetAtPath<Sprite>(path));
            }
            var font = NameAssetDb.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
            if (!font) throw new InvalidDataException("The actual DAUM-derived project font is required.");
            GameObject root = Build(font, sprites);
            try { NamePrefabs.SaveAsPrefabAsset(root, PrefabPath); }
            finally { Object.DestroyImmediate(root); }
            // Config is the editing entry. Preserve all other existing online-copy properties.
            var copy = JObject.Parse(NameFiles.ReadAllText(CopyPath));
            foreach (var property in JObject.Parse(File.ReadAllText("Config/BattleFrenzy/Copy.json")).Properties())
                copy[property.Name] = property.Value.DeepClone();
            NameFiles.WriteAllText(CopyPath, copy.ToString() + "\n", new System.Text.UTF8Encoding(false));
            NameAssetDb.ImportAsset(CopyPath, ImportAssetOptions.ForceSynchronousImport);
        }

        private static GameObject Build(TMP_FontAsset font, Dictionary<string, Sprite> art)
        {
            var root = new GameObject("BattleFrenzy", typeof(RectTransform));
            var rect = (RectTransform)root.transform;
            Fill(rect);
            var layout = Point(rect, "Layout", Middle, Vector2.zero, new Vector2(1920, 1080), Middle);
            var keys = new List<(string key, Object value)> { ("layout", layout) };
            var counter = Point(layout, "Counter", TopRight, new Vector2(-13.5f, -99), new Vector2(109.5f, 148.5f), TopRight);
            var toggle = Button(counter, art["FrenzyPlate"]);
            toggle.transition = Selectable.Transition.SpriteSwap;
            var state = toggle.spriteState; state.pressedSprite = art["FrenzyPress"]; toggle.spriteState = state;
            keys.Add(("counter", counter)); keys.Add(("toggle", toggle));
            var shade = Picture(counter, "FlameShade", art["FrenzyShade"], Vector2.zero, 45, 60, 84, 72);
            shade.rectTransform.localEulerAngles = new Vector3(0, 0, 90);
            var flame = Picture(counter, "Flame", art["FrenzyFlame"], Vector2.zero, 45, 60, 67.5f, 52.5f);
            flame.rectTransform.localEulerAngles = new Vector3(0, 0, 90);
            flame.type = Image.Type.Filled; flame.fillMethod = Image.FillMethod.Horizontal;
            flame.fillOrigin = (int)Image.OriginHorizontal.Left; flame.fillAmount = 0;
            keys.Add(("flame", flame));
            var remaining = Text(counter, "Remaining", font, Vector2.zero, 37.5f, 121.5f, 50, 45, 29.52f, new Color32(255, 255, 255, 127), Middle);
            remaining.alignment = TextAlignmentOptions.Center;
            keys.Add(("remaining", remaining));
            var clock = Picture(counter, "Clock", art["FrenzyClock"], Vector2.zero, 63.33f, 121.912f, 26.8632f, 30.7008f);
            clock.color = new Color32(255, 255, 255, 127);
            var stage = Text(counter, "Stage", font, Vector2.zero, 82.5f, 45, 44, 51, 35.28f, Color.white, Middle);
            stage.alignment = TextAlignmentOptions.Center; keys.Add(("stage", stage));

            var tooltip = Point(layout, "Tooltip", Middle, Vector2.zero, Vector2.zero, Middle);
            Fill(tooltip); keys.Add(("tooltip", tooltip.gameObject));
            var dismiss = Point(tooltip, "Dismiss", Middle, Vector2.zero, Vector2.zero, Middle);
            Fill(dismiss); keys.Add(("dismiss", Button(dismiss, null)));
            // Native authoring origin is (1305,589). The actual Ref250 frame centers
            // require(-8,+18)physical pixels at1200high, expressed as point offsets here.
            // Keep the original card size and transparent sprite padding unchanged.
            var panel = Point(tooltip, "Panel", TopRight, new Vector2(30.3f, -212.7f), new Vector2(672, 867), TopRight);
            keys.Add(("panel", panel));
            var inner = Point(panel, "PanelBlocker", TopRight, new Vector2(-621, -45), new Vector2(567, 765), new Vector2(0, 1));
            keys.Add(("panelBlocker", Button(inner, null)));
            var frame = Picture(panel, "Frame", art["FrenzyFrame"], Middle, 0, 0, 672, 867);
            frame.type = Image.Type.Sliced; frame.pixelsPerUnitMultiplier = 2f / 3f;
            keys.Add(("frame", frame));
            Picture(panel, "Mark", art["FrenzyMark"], TopRight, -577.5f, -87, 64.5f, 64.5f);
            keys.Add(("title", Text(panel, "Title", font, TopRight, -549, -91.5f, 365, 54, 29.16f, Color.white, new Vector2(0, .5f))));
            var nextTitle = Text(panel, "NextTitle", font, TopRight, -115.5f, -91.5f, 215, 49, 26.28f, new Color32(255, 255, 255, 76), new Vector2(1, .5f));
            nextTitle.alignment = TextAlignmentOptions.MidlineRight; keys.Add(("nextTitle", nextTitle));
            var nextClock = Picture(panel, "NextClock", art["FrenzyClock"], TopRight, -96, -91.5f, 29.4f, 33.6f);
            nextClock.color = new Color32(255, 255, 255, 76); keys.Add(("nextClock", nextClock.gameObject));
            var rule = Picture(panel, "TitleRule", art["FrenzyTitleRule"], TopRight, -337.5f, -133.5f, 528, 18);
            rule.type = Image.Type.Sliced; rule.pixelsPerUnitMultiplier = 2f / 3f; rule.color = new Color32(255, 255, 255, 127);
            rule.material = SharedSourceOverlay();
            var up = Picture(panel, "IncreaseMark", art["FrenzyUp"], TopRight, -573, -175.5f, 55.5f, 55.5f);
            up.color = new Color32(24, 167, 255, 255);
            var down = Picture(panel, "DecreaseMark", art["FrenzyDown"], TopRight, -573, -316.5f, 55.5f, 55.5f);
            down.color = new Color32(239, 36, 45, 255);
            keys.Add(("increase", Text(panel, "Increase", font, TopRight, -544.5f, -175.5f, 340, 49, 27, new Color32(101, 190, 255, 255), new Vector2(0, .5f))));
            keys.Add(("decrease", Text(panel, "Decrease", font, TopRight, -544.5f, -319.5f, 340, 49, 27, new Color32(255, 129, 119, 255), new Vector2(0, .5f))));
            Row(panel, keys, art, font, "Attack", -396, -147, -148, -148, true);
            Row(panel, keys, art, font, "Effectiveness", -396, -169, -170, -170, true);
            Row(panel, keys, art, font, "Health", -397, -244, -245, -244, false);
            Row(panel, keys, art, font, "Healing", -397, -267, -268, -267, false);
            Row(panel, keys, art, font, "Barrier", -397, -289, -290, -289, false);
            var footer = Picture(panel, "FooterRule", art["FrenzyFooterRule"], TopRight, -337.5f, -477, 528, 6);
            footer.type = Image.Type.Sliced; footer.pixelsPerUnitMultiplier = 2f / 3f;
            footer.color = new Color32(255, 255, 255, 102); footer.material = SharedSourceOverlay();
            var description = Text(panel, "Description", font, TopRight, -595.5f, -499.5f, 513, 312.75f, 27, new Color32(248, 53, 53, 255), new Vector2(0, 1));
            description.alignment = TextAlignmentOptions.TopLeft; description.enableWordWrapping = true;
            keys.Add(("description", description));
            // Same1200-high Ref250 word widths fit29/30 of the native authoring size.
            // Keep the existing regular font material: shared white-contour button/title
            // presets visibly introduced false white edges on these coloured labels.
            foreach (var caption in panel.GetComponentsInChildren<GameText>(true)) caption.fontSize *= 29f / 30f;
            var map = root.AddComponent<BindingMap>();
            var serialized = new SerializedObject(map); var entries = serialized.FindProperty("entries"); entries.arraySize = keys.Count;
            for (int i = 0; i < keys.Count; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("key").stringValue = keys[i].key;
                entry.FindPropertyRelative("component").objectReferenceValue = keys[i].value;
            }
            serialized.ApplyModifiedPropertiesWithoutUndo(); map.Validate(); tooltip.gameObject.SetActive(false);
            return root;
        }

        private static void Row(RectTransform panel, List<(string key, Object value)> keys, Dictionary<string, Sprite> art,
            TMP_FontAsset font, string role, float labelX, float labelY, float currentY, float nextY, bool up)
        {
            Color label = up ? new Color32(62, 121, 163, 255) : new Color32(156, 76, 70, 255);
            Color current = up ? new Color32(24, 167, 255, 221) : new Color32(255, 129, 119, 255);
            keys.Add(("label" + role, Text(panel, "Label" + role, font, TopRight, labelX * 1.5f, labelY * 1.5f, 280, 46, 26.64f, label, new Vector2(0, .5f))));
            keys.Add(("current" + role, Text(panel, "Current" + role, font, TopRight, -292.5f, currentY * 1.5f, 110, 46, 26.64f, current, new Vector2(0, .5f))));
            var arrow = Picture(panel, "Arrow" + role, art["FrenzyArrow"], TopRight, -187.5f, (currentY - 1) * 1.5f, 15 * .71f * 1.5f, 24 * .71f * 1.5f);
            arrow.color = new Color32(255, 255, 255, 76); arrow.material = SharedSourceOverlay();
            keys.Add(("next" + role, Text(panel, "Next" + role, font, TopRight, -160.5f, nextY * 1.5f, 105, 46, 26.64f, new Color32(255, 255, 255, 76), new Vector2(0, .5f))));
        }

        private static RectTransform Point(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size, Vector2 pivot)
        {
            var r = (RectTransform)new GameObject(name, typeof(RectTransform)).transform; r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = anchor; r.pivot = pivot; r.sizeDelta = size; r.anchoredPosition = position; return r;
        }
        private static void Fill(RectTransform r) { r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one; r.sizeDelta = Vector2.zero; r.anchoredPosition = Vector2.zero; }
        private static Image Picture(Transform parent, string name, Sprite sprite, Vector2 anchor, float x, float y, float width, float height)
        {
            var r = Point(parent, name, anchor, new Vector2(x, y), new Vector2(width, height), Middle);
            var image = r.gameObject.AddComponent<Image>(); image.sprite = sprite; image.raycastTarget = false; return image;
        }
        private static GameButton Button(RectTransform rect, Sprite sprite)
        {
            var image = rect.gameObject.AddComponent<Image>(); image.sprite = sprite; image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 2f / 3f; image.color = sprite ? Color.white : Color.clear; image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<GameButton>(); button.targetGraphic = image;
            button.transition = Selectable.Transition.None; button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.FeedbackSound = GameUiFeedback.Sound.Silent; return button;
        }
        private static GameText Text(Transform parent, string name, TMP_FontAsset font, Vector2 anchor, float x, float y,
            float width, float height, float size, Color color, Vector2 pivot)
        {
            var r = Point(parent, name, anchor, new Vector2(x, y), new Vector2(width, height), pivot);
            var text = r.gameObject.AddComponent<GameText>(); text.font = font; text.fontSize = size; text.color = color;
            text.fontStyle = FontStyles.Normal; text.alignment = TextAlignmentOptions.MidlineLeft;
            text.enableAutoSizing = false; text.enableWordWrapping = false; text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false; text.text = ""; return text;
        }
        private static Material SharedSourceOverlay()
        {
            var material = NameAssetDb.LoadAssetAtPath<Material>("Assets/Game/Common/Res/Materials/SourceOverlay.mat");
            if (!material || material.shader.name != "AstralOath/UI/SourceOverlay")
                throw new InvalidDataException("The existing shared source-alpha material is required.");
            return material;
        }
        private static string Hash(byte[] bytes) { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2", CultureInfo.InvariantCulture))); }
    }
}
