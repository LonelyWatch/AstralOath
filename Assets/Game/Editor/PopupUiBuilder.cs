using System;
using System.IO;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Q = AstralOath.Editor.QuantityUiBuilder;
using Prefabs = AstralOath.Editor.NamePrefabs;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class PopupUiBuilder
    {
        public const string BackdropPath = "Assets/Game/Common/Res/Prefab/PopupBackdrop.prefab";
        public const string RulePath = "Assets/Game/Common/Res/Prefab/PopupRule.prefab";
        public const string ExchangePath = "Assets/Game/Common/Res/Prefab/PopupExchange.prefab";
        public const string TitlePath = "Assets/Game/Common/Res/Prefab/PopupTitle.prefab";
        public const string RuleSpritePath = "Assets/Game/Common/Res/Textures/Popup/Rule.png";
        public const string BackdropSpritePath = "Assets/Game/Common/Res/Textures/Popup/Backdrop.png";
        const string Common = "Assets/Game/Common/Res/";
        public const float NativeButtonScale = .53f;

        [MenuItem("Tools/UI/生成公共购买弹板")]
        public static void Generate()
        {
            BuildBackdrop();
            BuildRule();
            BuildExchange();
            BuildTitle();
            foreach (string style in new[] { "RoundedGold", "Green", "GreenCost" }) BuildButton(style);
        }

        public static string ButtonPath(string style) => Common + "Prefab/Styles/" +
            (style == "RoundedGold" ? "PopupGold" : style == "Green" ? "PopupGreen" : style == "GreenCost" ? "PopupCost" : throw new ArgumentOutOfRangeException(nameof(style))) +
            "/" + (style == "RoundedGold" ? "CancelButton" : "ConfirmButton") + ".prefab";

        [MenuItem("Tools/UI/生成购买价格按钮")]
        public static void GenerateCostButton() => BuildButton("GreenCost");

        static void BuildBackdrop()
        {
            var root = new GameObject("PopupBackdrop", typeof(RectTransform), typeof(VerticalLayoutGroup));
            try
            {
                Fill((RectTransform)root.transform);
                var group = root.GetComponent<VerticalLayoutGroup>();
                group.childControlWidth = group.childControlHeight = true;
                group.childForceExpandWidth = true; group.childForceExpandHeight = false;
                LayoutElement Row(string name, float weight)
                {
                    var rect = Q.Box((RectTransform)root.transform, name, Vector2.zero, Vector2.zero);
                    var element = rect.gameObject.AddComponent<LayoutElement>();
                    element.minHeight = element.preferredHeight = 0; element.flexibleHeight = weight;
                    return element;
                }
                var top = Row("TopSpace", 110.5f); var frame = Row("Frame", 499); var bottom = Row("BottomSpace", 110.5f);
                var image = frame.gameObject.AddComponent<Image>(); image.raycastTarget = false;
                // Same original banner, gamma-premultiplied material and1080/native scale used by reward panels.
                ResultBannerArt.Apply(image);
                image.sprite = Q.Load<Sprite>(BackdropSpritePath);
                Q.Bind(root, ("top", top), ("frame", frame), ("bottom", bottom), ("surface", image));
                Prefabs.SaveAsPrefabAsset(root, BackdropPath);
                UIViewRegistry.ValidatePrefab<PopupBackdrop>(Q.Load<GameObject>(BackdropPath));
            }
            finally { Object.DestroyImmediate(root); }
        }

        static void BuildRule()
        {
            var root = new GameObject("PopupRule", typeof(RectTransform), typeof(Image));
            try
            {
                var rect = (RectTransform)root.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f; rect.sizeDelta = new Vector2(640, 12);
                var image = root.GetComponent<Image>(); image.sprite = Q.Load<Sprite>(RuleSpritePath);
                image.type = Image.Type.Sliced; image.pixelsPerUnitMultiplier = 1;
                image.color = new Color32(255, 255, 255, 127); image.raycastTarget = false;
                SourceOverlay.Apply(image);
                Q.Bind(root, ("image", image));
                Prefabs.SaveAsPrefabAsset(root, RulePath);
                UIViewRegistry.ValidatePrefab<PopupRule>(Q.Load<GameObject>(RulePath));
            }
            finally { Object.DestroyImmediate(root); }
        }

        static void BuildButton(string style)
        {
            string file = style == "RoundedGold" ? "CancelButton" : "ConfirmButton";
            string original = Common + "Prefab/Styles/" + style + "/" + file + ".prefab";
            string path = ButtonPath(style);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            var root = (GameObject)Prefabs.InstantiatePrefab(Q.Load<GameObject>(original));
            try
            {
                root.name = file;
                if (style == "Green" || style == "GreenCost")
                {
                    var button = root.GetComponent<BindingMap>().Require<GameButton>("button");
                    var image = (Image)button.targetGraphic;
                    image.sprite = Q.Load<Sprite>(Common + "Textures/Popup/GreenRound.png");
                    var states = button.spriteState;
                    states.pressedSprite = Q.Load<Sprite>(Common + "Textures/Popup/GreenRoundP.png");
                    button.spriteState = states;
                    Prefabs.RecordPrefabInstancePropertyModifications(button);
                }
                // Override only this variant. The original1080 designs keep their.795/1.5 cap ownership.
                foreach (var image in root.GetComponentsInChildren<Image>(true))
                    if (image.type == Image.Type.Sliced)
                    {
                        image.pixelsPerUnitMultiplier = 1 / NativeButtonScale;
                        Prefabs.RecordPrefabInstancePropertyModifications(image);
                    }
                Prefabs.SaveAsPrefabAsset(root, path);
            }
            finally { Object.DestroyImmediate(root); }
        }

        public static BindingMap Backdrop(RectTransform parent, float top, float body, float bottom)
        {
            var root = (GameObject)Prefabs.InstantiatePrefab(Q.Load<GameObject>(BackdropPath), parent);
            root.name = "PopupBackdrop"; Fill((RectTransform)root.transform);
            var map = root.GetComponent<BindingMap>();
            map.Require<LayoutElement>("top").flexibleHeight = top;
            map.Require<LayoutElement>("frame").flexibleHeight = body;
            map.Require<LayoutElement>("bottom").flexibleHeight = bottom;
            return map;
        }

        public static Image Rule(RectTransform parent, Vector2 position, float width)
        {
            var root = (GameObject)Prefabs.InstantiatePrefab(Q.Load<GameObject>(RulePath), parent);
            root.name = "TitleRule";
            var rect = (RectTransform)root.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = position; rect.sizeDelta = new Vector2(width, 12);
            return root.GetComponent<BindingMap>().Require<Image>("image");
        }

        static void BuildExchange()
        {
            var root = new GameObject("PopupExchange", typeof(RectTransform), typeof(Image));
            try
            {
                var rect = (RectTransform)root.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f; rect.sizeDelta = new Vector2(44, 89);
                var image = root.GetComponent<Image>();
                image.sprite = Q.Load<Sprite>(Common + "Textures/Popup/Exchange.png");
                image.type = Image.Type.Sliced; image.preserveAspect = false; image.raycastTarget = false;
                image.color = new Color32(255, 255, 255, 25); image.material = Q.Load<Material>(SourceOverlay.MaterialPath);
                Q.Bind(root, ("image", image));
                Prefabs.SaveAsPrefabAsset(root, ExchangePath);
                UIViewRegistry.ValidatePrefab<PopupExchange>(Q.Load<GameObject>(ExchangePath));
            }
            finally { Object.DestroyImmediate(root); }
        }

        public static Image Exchange(RectTransform parent, Vector2 position)
        {
            var root = (GameObject)Prefabs.InstantiatePrefab(Q.Load<GameObject>(ExchangePath), parent);
            root.name = "PopupExchange";
            ((RectTransform)root.transform).anchoredPosition = position;
            return root.GetComponent<BindingMap>().Require<Image>("image");
        }

        static void BuildTitle()
        {
            var root = new GameObject("PopupTitle", typeof(RectTransform), typeof(GameText));
            try
            {
                var rect = (RectTransform)root.transform;
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
                rect.sizeDelta = new Vector2(600, 48);
                // pvp_config_buy txt_title:50*.62x/.63y. Actual1200px probe
                // preserves height49 andwhite ink4606; width+8px remains recorded.
                rect.localScale = new Vector3(31 / 31.5f, 1, 1);
                var title = root.GetComponent<GameText>(); title.font = Q.Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
                title.fontSharedMaterial = Q.Load<Material>(Common + "Materials/RewardTitle.mat");
                title.fontStyle = FontStyles.Normal; title.fontWeight = FontWeight.Regular;
                title.fontSize = 31.5f; title.color = Color.white; title.alignment = TextAlignmentOptions.Center;
                title.enableWordWrapping = false; title.raycastTarget = false;
                Q.Bind(root, ("title", title));
                Prefabs.SaveAsPrefabAsset(root, TitlePath);
                UIViewRegistry.ValidatePrefab<PopupTitle>(Q.Load<GameObject>(TitlePath));
            }
            finally { Object.DestroyImmediate(root); }
        }

        public static GameText Title(RectTransform parent, Vector2 position, Vector2 size)
        {
            var root = (GameObject)Prefabs.InstantiatePrefab(Q.Load<GameObject>(TitlePath), parent);
            root.name = "Title";
            var rect = (RectTransform)root.transform; rect.anchoredPosition = position; rect.sizeDelta = size;
            return root.GetComponent<BindingMap>().Require<GameText>("title");
        }

        static void Fill(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
