using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private static void ApplyHeroRosterPresentation(List<(string Key, Object Target)> bindings)
        {
            T Find<T>(string key) where T : Object => (T)bindings.First(entry => entry.Key == key).Target;
            void Remove(Transform parent, string name)
            {
                var previous = parent.Find(global::AstralOath.Client.Core.NodeLabel.Path(name));
                if (previous) Object.DestroyImmediate(previous.gameObject);
            }

            var detail = Find<RectTransform>("rosterDetail");
            Remove(Find<RectTransform>("rosterShading"), "Summary shadow");
            var header = Find<RectTransform>("rosterHeaderComposition");
            var controls = (RectTransform)header.Find(global::AstralOath.Client.Core.NodeLabel.Path("Roster controls"));
            bindings.RemoveAll(entry => entry.Key == "gearSets" || entry.Key.StartsWith("heroSet")
                || entry.Key == "heroIdentityShade" || entry.Key == "rosterTools" || entry.Key == "rosterFilterButton"
                || entry.Key == "rosterSearchButton" || entry.Key == "rosterSearchCaption" || entry.Key == "rosterSortCaption" || entry.Key == "search"
                || entry.Key == "searchHint" || entry.Key == "rosterPowerIcon");
            foreach (var name in new[] { "No set icon", "No equipment set", "Active equipment sets", "Hero identity shade" })
                Remove(detail, name);
            foreach (var name in new[] { "Search heroes", "Sorting icon", "Sort caption", "Open search", "Filter roster" })
                Remove(controls, name);
            Remove(header, "Roster tools");

            // unit_detail.csb left_equipment(74,0)/n_dim, in 1280x720 source coordinates.
            Image Shadow(string name, string sprite, Vector2 center, Vector2 size, float angle)
            {
                var image = Picture(detail,name,RosterArt("SourceShadows/"+sprite),0,0,0,0);
                var rect = image.rectTransform;
                rect.anchorMin = rect.anchorMax = Vector2.zero;
                rect.pivot = new Vector2(.5f,.5f);
                rect.sizeDelta = size * HomeDesignScale;
                rect.anchoredPosition = center * HomeDesignScale;
                rect.localEulerAngles = new Vector3(0,0,angle);
                // These local copies include source node opacity in their linear black coverage.
                image.color = Color.white;
                rect.SetAsFirstSibling();
                return image;
            }
            Remove(detail,"Hero summary glow");
            Shadow("Hero summary glow","_grow",new Vector2(154,399),new Vector2(164*3.19f,167*7),0);
            // Cocos positive rotations are clockwise; Unity's Z rotation is counterclockwise.
            var shade = Shadow("Hero identity shade","_grow_s",new Vector2(154,361.998f),new Vector2(20*38.8f,113*5),90);
            bindings.Add(("heroIdentityShade", shade));

            var readingInk = Resources.Load<Material>(global::AstralOath.Client.Common.SourceAssetKey.LabelFor("AstralOathPlayerNameShadow"));
            Remove(detail, "Attribute contrast");
            foreach (var entry in bindings.Where(item => item.Key.StartsWith("detailStat")))
            {
                var stat = (GameText)entry.Target;
                stat.fontSharedMaterial = readingInk;
                stat.color = new Color32(219, 227, 238, 255);
            }
            var inspect = detail.Find(global::AstralOath.Client.Core.NodeLabel.Path("Inspect equipment")).GetComponent<Image>();
            inspect.type = Image.Type.Sliced;
            inspect.preserveAspect = false;

            var sets = Area(detail, "Active equipment sets", .072f, .855f, .215f, .113f);
            for (int i = 0; i < 3; ++i)
            {
                float row = i / 3f;
                var icon = Picture(sets, "Set icon " + i, RosterArt("cm_icon_etcbp"), 0, row + .025f, .074f, .265f, true);
                icon.color = RosterMuted;
                var label = Text(sets, "Set name " + i, InventoryPrefix + "roster_no_set", 23, .105f, row, .89f, .32f, RosterMuted);
                bindings.Add(("heroSetIcon" + i, icon));
                bindings.Add(("heroSetLabel" + i, label));
            }

            var searchButton = Button(Area(controls, "Open search", .738f, .102f, .084f, .76f), CommonArt("_btn_small_black"), Color.white);
            PressSmallBlack(searchButton);
            Picture((RectTransform)searchButton.transform, "Search icon", Art("cm_icon_etczoomer"), .065f, .18f, .23f, .64f, true);
            var searchCaption = Text((RectTransform)searchButton.transform, "Caption", InventoryPrefix + "roster_search", 24, .29f, .03f, .65f, .94f,
                alignment: TextAlignmentOptions.Center);
            searchCaption.richText = false;
            var filter = Button(Area(controls, "Filter roster", .826f, .102f, .088f, .76f), CommonArt("_btn_small_black"), Color.white);
            PressSmallBlack(filter);
            Picture((RectTransform)filter.transform, "Filter icon", Art("_sorting2"), .06f, .18f, .22f, .64f, true);
            var caption = Text((RectTransform)filter.transform, "Sort caption", InventoryPrefix + "roster_sort_level", 24,
                .29f, .03f, .66f, .94f, alignment: TextAlignmentOptions.Center);
            var power=Picture((RectTransform)filter.transform,"SortPowerIcon",FilterSprite("FilterCombat"),.78f,.15f,.18f,.70f,true);
            power.enabled=false;
            bindings.Add(("rosterSortCaption", caption));
            bindings.Add(("rosterPowerIcon",power));
            bindings.Add(("rosterSearchButton", searchButton));
            bindings.Add(("rosterSearchCaption", searchCaption));
            bindings.Add(("rosterFilterButton", filter));

            var tools = Area(header, "Roster tools", 0, 0, 1, 1);
            var popup = new List<(string Key, Object Target)>();
            var search = NestedHeroSearch(tools, false);
            popup.Add(("searchPanel",search.gameObject));
            popup.Add(("searchPanelDismiss",search.Require<GameButton>("dismiss")));
            popup.Add(("clear",search.Require<GameButton>("clear")));
            popup.Add(("submit",search.Require<GameButton>("submit")));
            bindings.Add(("search",search.Require<TMP_InputField>("input")));
            bindings.Add(("searchHint",search.Require<GameText>("hint")));
            var sharedFilter = NestedRosterFilter(tools, true);
            popup.Add(("filters", sharedFilter.gameObject));
            popup.Add(("filtersDismiss", sharedFilter.Require<GameButton>("close")));
            Bind(tools, popup.ToArray());
            bindings.Add(("rosterTools", tools.GetComponent<BindingMap>()));
        }
    }
}
