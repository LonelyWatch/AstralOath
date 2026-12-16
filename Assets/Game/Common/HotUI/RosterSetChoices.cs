using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Common
{
    // The roster and the equipment manager share the same two-column, scrollable set selector.
    public sealed class RosterSetChoices
    {
        private readonly Dictionary<string, Image> checks = new Dictionary<string, Image>(StringComparer.Ordinal);
        private readonly Image allPlate, allCheck;

        public RosterSetChoices(GameObject root, BindingScope owner, ILocaleService locale,
            IReadOnlyList<string> ids, Func<string, Sprite> icon, Action<string> select)
        {
            var all = root.transform.Find(NodeLabel.Path("Set contents/Set all")).GetComponent<GameButton>();
            allPlate = all.transform.Find(NodeLabel.Path("Set all selected")).GetComponent<Image>();
            allCheck = all.transform.Find(NodeLabel.Path("All checkmark")).GetComponent<Image>();
            Listen(all, null);

            var content = root.GetComponentInChildren<ScrollRect>(true).content;
            var authored = content.GetComponentsInChildren<GameButton>(true).ToDictionary(button => button.name);
            var template = content.GetChild(0);
            Transform extra = null;
            int next = 0;
            foreach (var id in ids)
            {
                string name = NodeLabel.Format("Set " + id);
                if (!authored.TryGetValue(name, out var button))
                {
                    if (!extra || next == extra.childCount)
                    {
                        var row = Object.Instantiate(template, content, false);
                        row.name = NodeLabel.Format("Set row " + row.GetSiblingIndex());
                        foreach (Transform cell in row) cell.gameObject.SetActive(false);
                        owner.Add(() =>
                        {
                            if (!row) return;
                            row.gameObject.SetActive(false);
                            row.SetParent(null, false);
                            Object.Destroy(row.gameObject);
                        });
                        extra = row;
                        next = 0;
                    }
                    button = extra.GetChild(next++).GetComponent<GameButton>();
                    button.name = name;
                    button.gameObject.SetActive(true);
                }
                var cellIcon = button.transform.Find(NodeLabel.Path("Set icon")).GetComponent<Image>();
                var label = button.transform.Find(NodeLabel.Path("Set name")).GetComponent<GameText>();
                var check = button.transform.Find(NodeLabel.Path("Set selected")).GetComponent<Image>();
                cellIcon.sprite = icon(id);
                cellIcon.enabled = cellIcon.sprite;
                cellIcon.color = label.color = Color.white;
                label.Bind(locale, owner, "arena.draft.filter.set." + id);
                checks.Add(id, check);
                button.interactable = true;
                Listen(button, id);
            }

            void Listen(GameButton button, string key)
            {
                UnityAction action = () => select(key);
                button.onClick.AddListener(action);
                owner.Add(() => { if (button) button.onClick.RemoveListener(action); });
            }
        }

        public void Draw(Func<string, bool> selected)
        {
            bool all = true;
            foreach (var pair in checks)
            {
                pair.Value.enabled = selected(pair.Key);
                if (pair.Value.enabled) all = false;
            }
            allCheck.enabled = allPlate.enabled = all;
        }
    }
}
