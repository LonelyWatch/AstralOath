using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string EquipmentStatRowPath = Common + "Prefab/EquipmentStatRow.prefab";
        private const float ManagementStatWidth = 421.344f;

        private enum StatColumnProfile { Default, Current, Preview, MainIcon }

        private static void BuildEquipmentStatRow()
        {
            if (global::UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(EquipmentStatRowPath))
            {
                var existing = PrefabUtility.LoadPrefabContents(EquipmentStatRowPath);
                try
                {
                    var map = existing.GetComponent<BindingMap>();
                    var texts = new[] { map.Require<GameText>("label"), map.Require<GameText>("value") };
                    var styleHashes = texts.Select(text => new SerializedObject(text)
                        .FindProperty("m_TextStyleHashCode").intValue).ToArray();
                    ConfigureStatColumns(map, StatColumnProfile.Default);
                    // TMP resolves its cached Normal style while measuring the layout. This
                    // geometry migration does not change the authored text style cache.
                    for (int i = 0; i < texts.Length; i++)
                    {
                        var serialized = new SerializedObject(texts[i]);
                        serialized.FindProperty("m_TextStyleHashCode").intValue = styleHashes[i];
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                    }
                    if (!PrefabUtility.SaveAsPrefabAsset(existing, EquipmentStatRowPath))
                        throw new System.IO.IOException("无法保存装备属性行布局。");
                }
                finally { PrefabUtility.UnloadPrefabContents(existing); }
                UIViewRegistry.ValidatePrefab<EquipmentStatRow>(Load<GameObject>(EquipmentStatRowPath));
                return;
            }
            var row = Root("EquipmentStatRow");
            PlaceHeroControl(row, .5f, .5f, 310, 28);
            var label = Text(row, "Label", null, 21, 0, 0, 1, 1, Color.white, TextAlignmentOptions.MidlineLeft);
            var value = Text(row, "Value", null, 21, 0, 0, 1, 1, Color.white, TextAlignmentOptions.MidlineRight);
            Bind(row, ("label", label), ("value", value));
            ConfigureStatColumns(row.GetComponent<BindingMap>(), StatColumnProfile.Default);
            Save(row.gameObject, EquipmentStatRowPath);
            UIViewRegistry.ValidatePrefab<EquipmentStatRow>(Load<GameObject>(EquipmentStatRowPath));
        }

        private static void ConfigureStatColumns(BindingMap map, StatColumnProfile profile)
        {
            var row = (RectTransform)map.transform;
            var label = map.Require<GameText>("label").rectTransform;
            var value = map.Require<GameText>("value").rectTransform;
            // Filling children vertically must not opt the row into taking spare height
            // from its owning VerticalLayoutGroup. Keep the owner's existing preferred height.
            var sizing = row.GetComponent<LayoutElement>() ?? row.gameObject.AddComponent<LayoutElement>();
            sizing.flexibleHeight = 0;
            PrefabUtility.RecordPrefabInstancePropertyModifications(sizing);
            var layout = row.GetComponent<HorizontalLayoutGroup>() ?? row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset();
            layout.spacing = 0;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            layout.childScaleWidth = layout.childScaleHeight = false;
            var gap = StatColumnSpacer(row, "ColumnGap", 1);
            SetStatColumn(label, 69);
            SetStatColumn(gap, 1);
            SetStatColumn(value, 30);
            if (profile != StatColumnProfile.Default)
            {
                SetStatColumn(gap, 0, ignore: true);
                var leading = StatColumnSpacer(row, "ColumnLeading", 0);
                if (profile == StatColumnProfile.Current)
                {
                    // The management composition is fixed at 2217.6px; all three actual viewports
                    // measure this row as 421.344px. Preserve its existing 1% text-box overlap.
                    layout.spacing = -.01f * ManagementStatWidth;
                    SetStatColumn(leading, .15f * ManagementStatWidth, fixedWidth: true);
                    SetStatColumn(label, .51f * ManagementStatWidth, fixedWidth: true);
                    SetStatColumn(value, .36f * ManagementStatWidth, fixedWidth: true);
                }
                else if (profile == StatColumnProfile.Preview)
                {
                    SetStatColumn(leading, 12.5f);
                    SetStatColumn(value, 36);
                    SetStatColumn(StatColumnSpacer(row, "ColumnTrailing", row.childCount), 51.5f);
                    // The inactive title is not driven by HLayout, but keeps its original rectangle.
                    label.anchorMin = new Vector2(0, 0);
                    label.anchorMax = new Vector2(0, 1);
                    label.anchoredPosition = new Vector2(.395f * ManagementStatWidth, 0);
                    label.sizeDelta = new Vector2(.51f * ManagementStatWidth, 0);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(label);
                }
                else
                {
                    SetStatColumn(leading, 10);
                    SetStatColumn(label, 60);
                }
            }
            foreach (Transform child in row)
                if (child != label && child != value && child.GetComponent<Image>())
                {
                    var exclusion = child.GetComponent<LayoutElement>() ?? child.gameObject.AddComponent<LayoutElement>();
                    exclusion.ignoreLayout = true;
                    PrefabUtility.RecordPrefabInstancePropertyModifications(exclusion);
                }
            PrefabUtility.RecordPrefabInstancePropertyModifications(layout);
            LayoutRebuilder.ForceRebuildLayoutImmediate(row);
        }

        private static RectTransform StatColumnSpacer(RectTransform row, string name, int sibling)
        {
            var spacer = (RectTransform)row.Find(name);
            if (!spacer)
            {
                spacer = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
                spacer.SetParent(row, false);
                spacer.anchorMin = spacer.anchorMax = new Vector2(.5f, .5f);
                spacer.sizeDelta = spacer.anchoredPosition = Vector2.zero;
            }
            spacer.SetSiblingIndex(sibling);
            return spacer;
        }

        private static void SetStatColumn(RectTransform rect, float width, bool fixedWidth = false, bool ignore = false)
        {
            var column = rect.GetComponent<LayoutElement>() ?? rect.gameObject.AddComponent<LayoutElement>();
            column.ignoreLayout = ignore;
            column.minWidth = column.preferredWidth = fixedWidth ? width : 0;
            column.flexibleWidth = fixedWidth ? 0 : width;
            column.minHeight = column.preferredHeight = 0;
            column.flexibleHeight = 1;
            column.layoutPriority = 1;
            PrefabUtility.RecordPrefabInstancePropertyModifications(column);
        }

        [MenuItem("Tools/游戏主页/更新装备属性行布局")]
        public static void GenerateStatRowLayout()
        {
            // Edit the existing source and owning prefabs. Never rebuild an equipment page.
            BuildEquipmentStatRow();
            var source = Load<GameObject>(EquipmentStatRowPath);
            string[] paths = { SingleSlotPath, EquipmentReviewPath, HeroInventoryPrefabPath };
            int[] expected = { 18, 18, 64 };
            for (int i = 0; i < paths.Length; i++)
            {
                var root = PrefabUtility.LoadPrefabContents(paths[i]);
                try
                {
                    var rows = root.GetComponentsInChildren<BindingMap>(true).Where(map =>
                        PrefabUtility.GetCorrespondingObjectFromOriginalSource(map.gameObject) == source).ToArray();
                    if (rows.Length != expected[i])
                        throw new InvalidOperationException("装备属性行入口数量变化：" + paths[i] + "/" + rows.Length);
                    foreach (var row in rows)
                    {
                        string key = StatRowOwnerKey(root, row);
                        var profile = key.StartsWith("manageCurrent_", StringComparison.Ordinal) ? StatColumnProfile.Current :
                            key.StartsWith("managePreview_", StringComparison.Ordinal) ? StatColumnProfile.Preview :
                            key == "manageItemStat0" ? StatColumnProfile.MainIcon : StatColumnProfile.Default;
                        foreach (string textKey in new[] { "label", "value" })
                            RevertStatTextGeometry(row.Require<GameText>(textKey).rectTransform);
                        if (profile != StatColumnProfile.Default) ConfigureStatColumns(row, profile);
                    }
                    if (!PrefabUtility.SaveAsPrefabAsset(root, paths[i]))
                        throw new System.IO.IOException("无法保存装备属性行入口：" + paths[i]);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
        }

        private static string StatRowOwnerKey(GameObject root, BindingMap row)
        {
            foreach (var map in root.GetComponentsInChildren<BindingMap>(true))
            {
                var entries = new SerializedObject(map).FindProperty("entries");
                for (int i = 0; i < entries.arraySize; i++)
                {
                    var entry = entries.GetArrayElementAtIndex(i);
                    if (entry.FindPropertyRelative("component").objectReferenceValue == row)
                        return entry.FindPropertyRelative("key").stringValue;
                }
            }
            throw new InvalidOperationException("装备属性行缺少原入口绑定：" + row.name);
        }

        private static void RevertStatTextGeometry(RectTransform rect)
        {
            foreach (string name in new[] { "m_AnchorMin", "m_AnchorMax", "m_AnchoredPosition", "m_SizeDelta" })
            {
                var property = new SerializedObject(rect).FindProperty(name);
                if (property.prefabOverride)
                    global::UnityEditor.PrefabUtility.RevertPropertyOverride(property, InteractionMode.AutomatedAction);
            }
        }

        private static GameObject AddEquipmentStatRow(Transform parent, string name)
        {
            var source = Load<GameObject>(EquipmentStatRowPath);
            var row = (GameObject)PrefabUtility.InstantiatePrefab(source, parent);
            row.name = global::AstralOath.Client.Core.NodeLabel.Format(name);
            PrefabUtility.RecordPrefabInstancePropertyModifications(row);
            return row;
        }

        private static BindingMap AddEquipmentScoreRow(RectTransform parent, float x, float y, float w, float h)
        {
            var row = AddEquipmentStatRow(parent, "Equipment score");
            Place((RectTransform)row.transform,x,y,w,h);
            var map = row.GetComponent<BindingMap>();
            foreach (string key in new[] { "label", "value" })
            {
                var text = map.Require<GameText>(key);
                text.fontSize = 25;
                text.fontStyle = FontStyles.Bold;
                text.color = new Color32(255,212,99,255);
                PrefabUtility.RecordPrefabInstancePropertyModifications(text);
            }
            PrefabUtility.RecordPrefabInstancePropertyModifications(row.transform);
            return map;
        }

        private static RectTransform EquipmentStatList(RectTransform parent, float x, float y, float w, float h)
        {
            var list = Area(parent,"Secondary properties and score",x,y,w,h);
            var layout = list.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            layout.childControlWidth = layout.childForceExpandWidth = true;
            return list;
        }
    }
}
