using File = global::AstralOath.Editor.NameFiles;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private static void BuildHeroFormControls(RectTransform root, RectTransform shelter,
            List<(string Key, Object Target)> bindings)
        {
            // Follow the shelter row when the responsive roster changes its width.
            var button = InventoryAction(shelter, "SpecialtyButton", null, 28, 0, 1, 1, 0, out var label);
            var rect = (RectTransform)button.transform;
            rect.sizeDelta = new Vector2(0, 76);
            rect.anchoredPosition = new Vector2(0, -74);
            button.gameObject.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(button.gameObject);
            PrefabUtility.RecordPrefabInstancePropertyModifications(rect);

            var modal = Area(root, "SpecialtyModal", 0, 0, 1, 1);
            Paint(modal, null, Black(.70f), true);
            var prompt = SourceConfirmation(modal, "SpecialtyConfirm", 0, .5f, 1, 0);
            ((RectTransform)prompt.transform).sizeDelta = new Vector2(0, 585);
            PrefabUtility.RecordPrefabInstancePropertyModifications(prompt.transform);
            modal.gameObject.SetActive(false);

            bindings.Add(("specialtyButton", button));
            bindings.Add(("specialtyLabel", label));
            bindings.Add(("specialtyModal", modal.gameObject));
            bindings.Add(("specialtyConfirm", prompt));
        }

        // Narrow upgrade for existing inventories. Leave every old prefab override and ID intact.
        public static void AddHeroFormControls()
        {
            const string path = HeroInventoryPrefabPath;
            var original = Load<GameObject>(path).GetComponent<BindingMap>();
            RectTransform Shelter(BindingMap map) => (RectTransform)map.Require<GameObject>("growthOverview")
                .transform.Find(NodeLabel.Path("Growth sanctuary"));
            string Id(Object value)
            {
                if (!value || !AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out _, out long id))
                    throw new InvalidDataException("Missing persistent HeroInventory identity.");
                return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            var row = Shelter(original);
            if (!row) throw new InvalidDataException("HeroInventory is missing the growth shortcut.");
            if (row.Find(NodeLabel.Path("SpecialtyButton")) || original.transform.Find(NodeLabel.Path("SpecialtyModal")))
            {
                original.Require<GameButton>("specialtyButton");
                original.Require<GameText>("specialtyLabel");
                original.Require<GameObject>("specialtyModal");
                original.Require<BindingMap>("specialtyConfirm");
                return;
            }

            var fields = new Dictionary<string, string[]>
            {
                [Id(original.transform)] = new[] { "m_Children" },
                [Id(row)] = new[] { "m_Children" },
                [Id(original)] = new[] { "entries" }
            };
            var before = File.ReadAllBytes(path);
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var map = root.GetComponent<BindingMap>();
                var additions = new List<(string Key, Object Target)>();
                BuildHeroFormControls((RectTransform)root.transform, Shelter(map), additions);
                var serialized = new SerializedObject(map);
                var entries = serialized.FindProperty("entries");
                foreach (var (key, target) in additions)
                {
                    int index = entries.arraySize;
                    entries.arraySize = index + 1;
                    var entry = entries.GetArrayElementAtIndex(index);
                    entry.FindPropertyRelative("key").stringValue = key;
                    entry.FindPropertyRelative("component").objectReferenceValue = target;
                }
                serialized.ApplyModifiedPropertiesWithoutUndo();
                map.Validate();
                if (!before.SequenceEqual(File.ReadAllBytes(path)))
                    throw new InvalidOperationException("HeroInventory changed while authoring.");
                try
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path, out bool saved);
                    if (!saved) throw new IOException("Unable to save HeroInventory.");
                    var raw = File.ReadAllBytes(path);
                    var added = BagTabSaveGuard.RecordIds(raw);
                    added.ExceptWith(BagTabSaveGuard.RecordIds(before));
                    var merged = BagTabSaveGuard.Merge(before, raw, fields, added);
                    File.WriteAllBytes(path, merged);
                }
                catch
                {
                    File.WriteAllBytes(path, before);
                    throw;
                }
                finally { AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport); }
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}
