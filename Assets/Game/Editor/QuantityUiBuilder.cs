using System;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase = AstralOath.Editor.NameAssetDb;
using PrefabUtility = AstralOath.Editor.NamePrefabs;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class QuantityUiBuilder
    {
        public const string PrefabPath = "Assets/Game/Common/Res/Prefab/QuantitySelect.prefab";
        const string Common = "Assets/Game/Common/Res/";
        const string Art = Common + "Textures/Quantity/";

        public static void UpgradeProgress()
        {
            PrepareTrack();
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                var slider = root.GetComponent<BindingMap>().Require<Slider>("slider");
                ConfigureProgress(slider, slider.transform.Find("Track").GetComponent<Image>());
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static void PrepareTrack()
        {
            var track = (TextureImporter)NameImporter.GetAtPath(Art + "SliderTrack.png");
            var border = new Vector4(6, 2, 6, 2);
            if (track.spriteBorder != border)
            {
                track.spriteBorder = border;
                track.SaveAndReimport();
            }
            var progress = (TextureImporter)NameImporter.GetAtPath(Art + "SliderProgress.png");
            progress.userData = "AstralOath.ImportOverride";
            progress.textureType = TextureImporterType.Sprite;
            progress.spriteImportMode = SpriteImportMode.Single;
            progress.spritePixelsPerUnit = 100;
            progress.alphaIsTransparency = true;
            progress.mipmapEnabled = false;
            progress.textureCompression = TextureImporterCompression.Uncompressed;
            progress.wrapMode = TextureWrapMode.Clamp;
            progress.npotScale = TextureImporterNPOTScale.None;
            foreach (string platform in new[] { "Standalone", "Android" })
                progress.SetPlatformTextureSettings(track.GetPlatformTextureSettings(platform));
            progress.SaveAndReimport();
        }

        static void ConfigureProgress(Slider slider, Image track)
        {
            // Keep the source end caps, but render its two-pixel outline at one UI unit.
            track.pixelsPerUnitMultiplier = 2;
            track.material = Load<Material>(SourceOverlay.MaterialPath);
            var area = slider.fillRect ? slider.fillRect :
                Box(track.rectTransform, "Progress", Vector2.zero, Vector2.zero);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = area.offsetMax = Vector2.zero;
            var fill = area.GetComponent<Image>() ?? area.gameObject.AddComponent<Image>();
            fill.sprite = Load<Sprite>(Art + "SliderProgress.png");
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.raycastTarget = false;
            slider.fillRect = area;
            fill.fillAmount = slider.normalizedValue;
        }

        [MenuItem("Tools/UI/生成通用数量条")]
        public static void Generate()
        {
            PrepareTrack();
            var root = new GameObject("QuantitySelect", typeof(RectTransform));
            try
            {
                var rect = (RectTransform)root.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
                rect.sizeDelta = new Vector2(930, 165);
                var content = Box(rect, "Content", Vector2.zero, new Vector2(620, 110));
                var scale = root.AddComponent<AuthoredHeightLayout>();
                var serialized = new SerializedObject(scale);
                serialized.FindProperty("content").objectReferenceValue = content;
                serialized.FindProperty("authoredHeight").floatValue = 110;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                var font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
                var count = Text(content, "Count", font, Vector2.up * 27, new Vector2(288, 48), 38);
                count.fontStyle = FontStyles.Bold;
                var minimum = Button(content, "Minimum", new Vector2(-269, -15), new Vector2(82, 52), font);
                var minus = Button(content, "Minus", new Vector2(-195, -15), new Vector2(64, 52), font);
                var plus = Button(content, "Plus", new Vector2(196, -15), new Vector2(64, 52), font);
                var maximum = Button(content, "Maximum", new Vector2(269, -15), new Vector2(82, 52), font);
                var sliderRect = Box(content, "Slider", new Vector2(0, -15), new Vector2(321, 52));
                var input = sliderRect.gameObject.AddComponent<Image>();
                input.color = Color.clear;
                input.canvasRenderer.cullTransparentMesh = false;
                var track = Box(sliderRect, "Track", Vector2.zero, new Vector2(299, 12)).gameObject.AddComponent<Image>();
                track.sprite = Load<Sprite>(Common + "Textures/Quantity/SliderTrack.png");
                track.type = Image.Type.Sliced;
                track.raycastTarget = false;
                var handleArea = Box(sliderRect, "HandleArea", Vector2.zero, new Vector2(299, 40));
                // Keep the source40px PNG footprint; its white core is only21px, with the rest shadow/alpha.
                var handle = Box(handleArea, "Handle", Vector2.zero, new Vector2(40, 0)).gameObject.AddComponent<Image>();
                handle.sprite = Load<Sprite>(Common + "Textures/Quantity/SliderHandle.png");
                handle.raycastTarget = true;
                var slider = sliderRect.gameObject.AddComponent<Slider>();
                slider.handleRect = handle.rectTransform;
                slider.targetGraphic = handle;
                slider.direction = Slider.Direction.LeftToRight;
                slider.wholeNumbers = true;
                slider.minValue = 1; slider.maxValue = 88; slider.SetValueWithoutNotify(1);
                slider.transition = Selectable.Transition.None;
                ConfigureProgress(slider, track);
                Bind(root, ("minimum", minimum.Button), ("minimumLabel", minimum.Label),
                    ("minus", minus.Button), ("minusLabel", minus.Label), ("plus", plus.Button), ("plusLabel", plus.Label),
                    ("maximum", maximum.Button), ("maximumLabel", maximum.Label), ("slider", slider), ("count", count));
                LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                UIViewRegistry.ValidatePrefab<QuantitySelect>(Load<GameObject>(PrefabPath));
            }
            finally { Object.DestroyImmediate(root); }
        }

        static (GameButton Button, GameText Label) Button(RectTransform parent, string name, Vector2 position, Vector2 size, TMP_FontAsset font)
        {
            var rect = Box(parent, name, position, size);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = Load<Sprite>(Common + "Textures/BtnSmallBlack.png");
            image.type = Image.Type.Sliced;
            var button = rect.gameObject.AddComponent<GameButton>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.SpriteSwap;
            var state = button.spriteState;
            state.pressedSprite = Load<Sprite>(Common + "Textures/BtnSmallBlackP.png");
            button.spriteState = state;
            var label = Text(rect, "Label", font, Vector2.zero, size - new Vector2(8, 0), 23);
            return (button, label);
        }

        internal static RectTransform Box(RectTransform parent, string name, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        internal static GameText Text(RectTransform parent, string name, TMP_FontAsset font, Vector2 position, Vector2 size, float fontSize)
        {
            var label = Box(parent, name, position, size).gameObject.AddComponent<GameText>();
            label.font = font; label.fontSize = fontSize; label.color = Color.white;
            label.alignment = TextAlignmentOptions.Center; label.enableWordWrapping = false;
            label.raycastTarget = false;
            return label;
        }

        internal static void Bind(GameObject root, params (string Key, Object Value)[] values)
        {
            var map = root.AddComponent<BindingMap>();
            var data = new SerializedObject(map);
            var entries = data.FindProperty("entries");
            entries.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("key").stringValue = values[i].Key;
                entry.FindPropertyRelative("component").objectReferenceValue = values[i].Value;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            map.Validate();
        }

        internal static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path)
            ?? throw new InvalidOperationException("Missing commerce asset " + path);
    }
}
