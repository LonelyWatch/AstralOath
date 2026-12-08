using System;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEditor;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    // Narrow authoring entry: retain the existing window and every existing node identity.
    public static class GmIconAuthor
    {
        const string Path = "Assets/Game/Modules/FoundationDemo/Res/Prefab/DevelopmentGmWindow.prefab";
        public static void Configure(GameButton row)
        {
            if (!row) throw new ArgumentNullException(nameof(row));
            var found = row.transform.Find(NodeLabel.Path("ItemIcon"));
            var icon = found ? found.GetComponent<Image>() : null;
            if (!found)
            {
                var host = new GameObject(NodeLabel.Format("ItemIcon"), typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                host.transform.SetParent(row.transform, false);
                icon = host.GetComponent<Image>();
            }
            if (!icon) throw new InvalidOperationException("The GM item artwork slot must remain a UGUI Image.");
            icon.preserveAspect = true; icon.raycastTarget = false;
            icon.color = Color.white;
            var caption = row.GetComponentInChildren<GameText>(true);
            var count = row.transform.Find(NodeLabel.Path("Owned"))?.GetComponent<GameText>();
            if (!count)
            {
                var host = new GameObject(NodeLabel.Format("Owned"), typeof(RectTransform), typeof(CanvasRenderer), typeof(GameText));
                host.transform.SetParent(row.transform, false); count = host.GetComponent<GameText>();
            }
            count.font = caption.font; count.fontSharedMaterial = caption.fontSharedMaterial;
            count.fontSize = 16; count.alignment = TextAlignmentOptions.Center;
            count.color = new Color32(236, 216, 162, 255); count.richText = false; count.raycastTarget = false;
            caption.fontSize = 18; caption.alignment = TextAlignmentOptions.Center;
            caption.enableWordWrapping = true; caption.overflowMode = TextOverflowModes.Ellipsis;
            caption.margin = Vector4.zero; caption.richText = false;
            var outline = row.GetComponent<Outline>() ?? row.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color32(235, 188, 73, 255); outline.effectDistance = new Vector2(3, -3);
            outline.useGraphicAlpha = false; outline.enabled = false;
            var element = row.GetComponent<LayoutElement>() ?? row.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = element.preferredHeight = 180;
            var layout = row.GetComponent<GmRowLayout>() ?? row.gameObject.AddComponent<GmRowLayout>();
            layout.ConfigureCard(caption.rectTransform, icon.rectTransform, count.rectTransform);
        }
        public static void ConfigureGrid(ScrollRect items)
        {
            var old = items.content.GetComponent<VerticalLayoutGroup>();
            if (old) Object.DestroyImmediate(old);
            var grid = items.content.GetComponent<GridLayoutGroup>() ?? items.content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = Vector2.one * 180; grid.spacing = Vector2.one * 8;
            grid.padding = new RectOffset(4, 4, 4, 4); grid.constraint = GridLayoutGroup.Constraint.Flexible;
            grid.startAxis = GridLayoutGroup.Axis.Horizontal; grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.childAlignment = TextAnchor.UpperLeft;
            var fitter = items.content.GetComponent<ContentSizeFitter>() ?? items.content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained; fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            items.horizontal = false; items.vertical = true;
        }
        [MenuItem("Tools/游戏主页/更新 GM 方形物品图")]
        public static void RefreshRows()
        {
            string path = AssetNamePaths.ResolveAsset(Path);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var map = root.GetComponent<BindingMap>();
                Configure(map.Require<GameButton>("row"));
                ConfigureGrid(map.Require<ScrollRect>("items"));
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}
