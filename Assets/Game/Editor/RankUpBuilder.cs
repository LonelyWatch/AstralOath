using AstralOath.Client.Common;
using AstralOath.Client.FoundationDemo;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using AssetDatabase = AstralOath.Editor.NameAssetDb;
using PrefabUtility = AstralOath.Editor.NamePrefabs;

namespace AstralOath.Editor
{
    public static class RankUpBuilder
    {
        public const string Path = "Assets/Game/Modules/FoundationDemo/Res/Prefab/RankUp.prefab";
        private const string Gradient = "Assets/Game/Common/Res/Textures/FeatureNotice/RenewPopupBg2.png";
        private const string Emblem = "Assets/Game/Modules/Home/Res/Textures/Inventory/Growth/UpgradeStar.png";

        [MenuItem("Tools/UI/生成 Rank 升级界面")]
        public static void Generate()
        {
            var root = new GameObject("RankUp", typeof(RectTransform), typeof(CanvasGroup));
            try
            {
                var rect = (RectTransform)root.transform;
                Stretch(rect);
                var background = Fill("Background", new Color32(9, 16, 27, 255));
                background.raycastTarget = false;
                var gradient = Fill("Gradient", Color.white);
                gradient.sprite = QuantityUiBuilder.Load<Sprite>(Gradient);
                gradient.raycastTarget = false;
                var input = Fill("Continue", Color.clear);
                var button = input.gameObject.AddComponent<GameButton>();
                button.targetGraphic = input;
                button.transition = Selectable.Transition.None;

                var font = QuantityUiBuilder.Load<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset");
                const float emblemCenter = 124;
                var emblem = QuantityUiBuilder.Box(rect, "Emblem", new Vector2(0, emblemCenter),
                    new Vector2(248, 234)).gameObject.AddComponent<Image>();
                emblem.sprite = QuantityUiBuilder.Load<Sprite>(Emblem);
                emblem.preserveAspect = true;
                emblem.raycastTarget = false;
                var title = Label("Title", 281, 44, new Color32(144, 214, 224, 255));
                var rank = Label("Rank", emblemCenter, 95, Color.white);
                rank.rectTransform.sizeDelta = new Vector2(128, 112);
                rank.enableAutoSizing = true;
                rank.fontSizeMin = 43;
                rank.fontSizeMax = 95;
                var energy = BottomLabel("Energy", 152, 34, new Color32(223, 237, 243, 255));
                var continueLabel = BottomLabel("ContinueLabel", 68, 27, new Color32(158, 184, 201, 255));

                QuantityUiBuilder.Bind(root, ("background", background), ("gradient", gradient), ("emblem", emblem),
                    ("title", title), ("rank", rank),
                    ("energy", energy), ("continue", button), ("continueLabel", continueLabel));
                PrefabUtility.SaveAsPrefabAsset(root, Path);
                UIViewRegistry.ValidatePrefab<RankUp>(QuantityUiBuilder.Load<GameObject>(Path));
                AssetDatabase.SaveAssets();

                Image Fill(string name, Color color)
                {
                    var child = QuantityUiBuilder.Box(rect, name, Vector2.zero, Vector2.zero);
                    Stretch(child);
                    var image = child.gameObject.AddComponent<Image>();
                    image.color = color;
                    return image;
                }

                GameText Label(string name, float y, float size, Color color)
                {
                    var text = QuantityUiBuilder.Text(rect, name, font, new Vector2(0, y), new Vector2(650, size * 1.4f), size);
                    text.color = color;
                    text.richText = false;
                    return text;
                }

                GameText BottomLabel(string name, float y, float size, Color color)
                {
                    var text = Label(name, y, size, color);
                    var label = text.rectTransform;
                    label.anchorMin = label.anchorMax = new Vector2(.5f, 0);
                    label.anchoredPosition = new Vector2(0, y);
                    return text;
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
