using System;
using System.Collections.Generic;
using AstralOath.Client.Common;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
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
                if (root.transform.Find("SweepPanel"))
                {
                    map.Require<Image>("sweepIcon");
                    map.Require<BindingMap>("sweepPanel").Require<BindingMap>("banner");
                    return;
                }
                var oldAction = layout.Find("Sweep");
                var oldPanel = layout.Find("SweepPanel");
                if (oldAction || oldPanel)
                {
                    // Retire only the original blue text button and its boxed InfoModal.
                    if (!oldAction || !oldPanel || map.Require<GameButton>("sweep").transform != oldAction ||
                        map.Require<GameObject>("sweepRoot") != oldPanel.gameObject ||
                        PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(oldPanel.gameObject) != InfoModalAuthor.Path)
                        throw new InvalidOperationException("Unexpected legacy dungeon sweep controls.");
                    Object.DestroyImmediate(oldAction.gameObject);
                    Object.DestroyImmediate(oldPanel.gameObject);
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
            // battle_ready.csb, n_btn_quick0/btn_quick_on, in the 1.5x design canvas.
            var action = Button(layout, "Sweep", "Black", Vector2.zero, new Vector2(97.5f, 102));
            var rect = (RectTransform)action.transform;
            rect.anchorMin = rect.anchorMax = Vector2.right;
            rect.anchoredPosition = new Vector2(-60, 85.5f);
            var caption = action.Require<GameText>("label");
            caption.gameObject.SetActive(false);
            var icon = Picture(rect, "QuickBattle", Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Tower/IconMenuQuick.png"),
                new Vector2(.975f, 4.5f), new Vector2(84, 84));
            icon.preserveAspect = true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(rect);
            PrefabUtility.RecordPrefabInstancePropertyModifications(caption.gameObject);
            links.Add(("sweep", action.Require<GameButton>("button")));
            links.Add(("sweepLabel", caption));
            links.Add(("sweepIcon", icon));

            // A viewport sibling avoids clipping the banner to the 16:9 formation rectangle.
            var overlay = Box((RectTransform)layout.parent, "SweepPanel", Vector2.zero, Vector2.zero);
            Fill(overlay);
            var backdrop = Picture(overlay, "Backdrop", null, Vector2.zero, Vector2.zero);
            Fill(backdrop.rectTransform);
            backdrop.material = Load<Material>(Common + "Materials/SourceBackdrop.mat");
            backdrop.raycastTarget = true;
            var close = backdrop.gameObject.AddComponent<GameButton>();
            close.transition = Selectable.Transition.None;
            close.targetGraphic = backdrop;
            var hint = Text(overlay, "CloseHint", new Vector2(0, 30), new Vector2(700, 48), 28);
            hint.rectTransform.anchorMin = hint.rectTransform.anchorMax = new Vector2(.5f, 0);
            hint.color = new Color32(180, 180, 180, 255);
            var banner = Nest(overlay, Common + "Prefab/SourceConfirmation.prefab", "Banner",
                Vector2.zero, new Vector2(0, 680));
            var area = (RectTransform)banner.transform;
            area.anchorMin = new Vector2(0, .5f);
            area.anchorMax = new Vector2(1, .5f);
            var quantity = Nest(area, Common + "Prefab/QuantitySelect.prefab", "QuantitySelect",
                new Vector2(0, -104), new Vector2(868, 154));
            var cost = Text(area, "Energy", new Vector2(0, 86), new Vector2(860, 60), 32);
            Bind(overlay.gameObject, ("banner", banner), ("close", close), ("closeHint", hint),
                ("title", banner.Require<GameText>("title")), ("summary", banner.Require<GameText>("body")),
                ("quantity", quantity), ("cost", cost), ("confirm", banner.Require<GameButton>("confirm")),
                ("confirmLabel", banner.Require<GameText>("confirmLabel")), ("cancel", banner.Require<GameButton>("cancel")),
                ("cancelLabel", banner.Require<GameText>("cancelLabel")));
            PrefabUtility.RecordPrefabInstancePropertyModifications(area);
            PrefabUtility.RecordPrefabInstancePropertyModifications(quantity.transform);
            overlay.gameObject.SetActive(false);
            links.Add(("sweepPanel", overlay.GetComponent<BindingMap>()));
            links.Add(("sweepRoot", overlay.gameObject));
        }
    }
}
