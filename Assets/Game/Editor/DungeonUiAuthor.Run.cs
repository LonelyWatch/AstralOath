using System;
using System.Collections.Generic;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class DungeonUiAuthor
    {
        // Upgrade just the ready page. Existing formation overrides and node identities stay intact.
        public static void AddSweep()
        {
            const string path = Prefabs + "DungeonReady.prefab";
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var map = root.GetComponent<BindingMap>();
                var layout = map.Require<RectTransform>("layout");
                if (layout.Find("Sweep") || layout.Find("SweepPanel"))
                {
                    map.Require<GameButton>("sweep");
                    map.Require<BindingMap>("sweepPanel").Require<BindingMap>("quantity");
                    return;
                }
                var links = new List<(string, Object)>();
                BuildSweep(layout, links);
                MergeReadyBindings(map, links);
                if (!PrefabUtility.SaveAsPrefabAsset(root, path))
                    throw new InvalidOperationException("Could not save the dungeon sweep controls.");
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        static void BuildSweep(RectTransform layout, List<(string, Object)> links)
        {
            // FormationLayout places the PvE action at (.831, .08) on the 1920 x 1080 surface.
            var action = Button(layout, "Sweep", "Blue", Vector2.zero, new Vector2(108, 96));
            var rect = (RectTransform)action.transform;
            rect.anchorMin = rect.anchorMax = Vector2.right;
            rect.anchoredPosition = new Vector2(-61, 86.4f);
            var caption = action.Require<GameText>("label");
            caption.enableWordWrapping = false;
            caption.enableAutoSizing = true;
            caption.fontSizeMin = 22;
            caption.fontSizeMax = 31;
            PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
            PrefabUtility.RecordPrefabInstancePropertyModifications(caption);
            links.Add(("sweep", action.Require<GameButton>("button")));
            links.Add(("sweepLabel", caption));

            var panel = InfoModalAuthor.Nest(layout, "SweepPanel", new Vector2(1020, 632));
            var area = panel.Require<RectTransform>("content");
            var summary = Text(area, "Summary", new Vector2(0, 175), new Vector2(890, 90), 32);
            summary.color = Color.white;
            summary.enableWordWrapping = true;
            var quantity = Nest(area, Common + "Prefab/QuantitySelect.prefab", "QuantitySelect",
                new Vector2(0, 54), new Vector2(868, 154));
            var cost = Text(area, "Energy", new Vector2(0, -54), new Vector2(860, 60), 32);
            var confirm = Button(area, "Confirm", "Green", new Vector2(166, -161), new Vector2(298, 90));
            var cancel = Button(area, "Cancel", "Gold", new Vector2(-166, -161), new Vector2(298, 90));
            MergeReadyBindings(panel, new List<(string, Object)>
            {
                ("summary", summary), ("quantity", quantity), ("cost", cost),
                ("confirm", confirm.Require<GameButton>("button")), ("confirmLabel", confirm.Require<GameText>("label")),
                ("cancel", cancel.Require<GameButton>("button")), ("cancelLabel", cancel.Require<GameText>("label"))
            });
            PrefabUtility.RecordPrefabInstancePropertyModifications(panel.Require<RectTransform>("panel"));
            PrefabUtility.RecordPrefabInstancePropertyModifications(panel);
            links.Add(("sweepPanel", panel));
            links.Add(("sweepRoot", panel.gameObject));
        }
    }
}
