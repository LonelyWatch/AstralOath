using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using PrefabUtility = AstralOath.Editor.NamePrefabs;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static class EnhanceQuantity
    {
        public const string Path = "Assets/Game/Modules/Home/Res/Prefab/EquipmentEnhancement.prefab";

        [MenuItem("Tools/UI/接入强化共用数量条")]
        public static void Generate()
        {
            var root = PrefabUtility.LoadPrefabContents(Path);
            try
            {
                Configure(root.GetComponent<BindingMap>());
                foreach (var component in root.GetComponentsInChildren<Component>(true))
                    if (component && PrefabUtility.IsPartOfPrefabInstance(component)) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                PrefabUtility.SaveAsPrefabAsset(root, Path);
                UIViewRegistry.ValidatePrefab<EquipmentEnhancement>(QuantityUiBuilder.Load<GameObject>(Path));
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        public static void Configure(BindingMap map)
        {
            var data = new SerializedObject(map);
            var entries = data.FindProperty("entries");
            var existingIndices = Enumerable.Range(0, entries.arraySize).Where(i => entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == "quantity").ToArray();
            if (existingIndices.Length > 1) throw new InvalidOperationException("Enhancement has duplicate quantity bindings.");
            if (existingIndices.Length == 1)
            {
                // A shared prefab refresh can invalidate its consumers' old label aliases.
                // Resolve the owned map before validating or reading the whole consumer map.
                var existing = entries.GetArrayElementAtIndex(existingIndices[0]).FindPropertyRelative("component").objectReferenceValue as BindingMap;
                if (!existing || existing == map || !existing.transform.IsChildOf(map.transform))
                    throw new InvalidOperationException("Enhancement shared quantity binding is missing or outside its hierarchy.");
                var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(existing.gameObject);
                if (NameAssetDb.GetAssetPath(original) != QuantityUiBuilder.PrefabPath)
                    throw new InvalidOperationException("Enhancement quantity belongs to a different source prefab.");
                BindAliases(data, existing);
                Check(map, existing);
                return;
            }
            var oldSlider = map.Require<Slider>("quantitySlider");
            var oldCount = map.Require<GameText>("quantityCount");
            var parent = oldCount.transform.parent as RectTransform;
            var sliderRect = (RectTransform)oldSlider.transform;
            if (!parent || sliderRect.parent != parent || sliderRect.anchorMin != Vector2.one * .5f || sliderRect.anchorMax != Vector2.one * .5f)
                throw new InvalidOperationException("Original enhancement quantity row no longer has its measured center-owned parent.");
            var old = new List<GameObject> { oldCount.gameObject, oldSlider.gameObject };
            foreach (string key in new[] { "quantityMin", "quantityMinus", "quantityPlus", "quantityMax" })
            {
                var button = map.Require<GameButton>(key);
                if (button.transform.parent != parent) throw new InvalidOperationException("Original enhancement quantity button escaped its row.");
                old.Add(button.gameObject);
            }
            if (old.Distinct().Count() != 6) throw new InvalidOperationException("Original quantity objects overlap.");
            var root = (GameObject)PrefabUtility.InstantiatePrefab(QuantityUiBuilder.Load<GameObject>(QuantityUiBuilder.PrefabPath), parent);
            root.name = "QuantitySelect";
            var rect = (RectTransform)root.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = new Vector2(930, 165);
            // Preserve the actual original row center. Shared native rowY=-15 scales by165/110.
            rect.anchoredPosition = sliderRect.anchoredPosition + new Vector2(0, 22.5f);
            var quantity = root.GetComponent<BindingMap>();
            BindAliases(data, quantity);
            foreach (var item in old) Object.DestroyImmediate(item);
            Check(map, quantity);
        }

        static void BindAliases(SerializedObject data, BindingMap quantity)
        {
            var replacements = new Dictionary<string, Object>
            {
                ["quantity"] = quantity, ["quantitySlider"] = quantity.Require<Slider>("slider"),
                ["quantityCount"] = quantity.Require<GameText>("count")
            };
            foreach (var pair in new[] { ("quantityMin", "minimum"), ("quantityMinus", "minus"), ("quantityPlus", "plus"), ("quantityMax", "maximum") })
            {
                replacements.Add(pair.Item1, quantity.Require<GameButton>(pair.Item2));
                replacements.Add(pair.Item1 + "Label", quantity.Require<GameText>(pair.Item2 + "Label"));
            }
            data.Update(); var entries = data.FindProperty("entries");
            foreach (var replacement in replacements)
            {
                int index = -1;
                for (int i = 0; i < entries.arraySize; i++)
                    if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue == replacement.Key) index = i;
                if (index < 0) index = entries.arraySize++;
                var entry = entries.GetArrayElementAtIndex(index);
                entry.FindPropertyRelative("key").stringValue = replacement.Key;
                entry.FindPropertyRelative("component").objectReferenceValue = replacement.Value;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Check(BindingMap map, BindingMap quantity)
        {
            if (map.Require<Slider>("quantitySlider") != quantity.Require<Slider>("slider") ||
                map.Require<GameText>("quantityCount") != quantity.Require<GameText>("count") ||
                map.GetComponentsInChildren<Slider>(true).Length != 1)
                throw new InvalidOperationException("Enhancement must expose exactly one shared slider through its original aliases.");
            foreach (var pair in new[] { ("quantityMin", "minimum"), ("quantityMinus", "minus"), ("quantityPlus", "plus"), ("quantityMax", "maximum") })
                if (map.Require<GameButton>(pair.Item1) != quantity.Require<GameButton>(pair.Item2) ||
                    map.Require<GameText>(pair.Item1 + "Label") != quantity.Require<GameText>(pair.Item2 + "Label"))
                    throw new InvalidOperationException("Enhancement shared button alias changed: " + pair.Item1);
            map.Validate();
        }
    }
}
