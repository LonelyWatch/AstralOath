using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace AstralOath.Client.Home
{
    // Original identities remain data keys; neither filenames nor Unity Object.name are identifiers.
    [Serializable]
    public sealed class HelpCatalog
    {
        public const string Address = "home/help-catalog";
        public int schemaVersion;
        public string locale, defaultCategory;
        public Group[] groups;
        public Menu[] menus;
        public Category[] categories;
        public Page[] contents;
        public Shortcut[] shortcuts;
        public TextRow[] texts;
        public ImageRow[] images;
        public Issues issues;

        [Serializable] public sealed class Group { public string id, type, nameKey; public int sort; }
        [Serializable] public sealed class Menu { public string id, type, subType, groupId, nameKey, sourceImage, sourceSort; public int sort; }
        [Serializable] public sealed class Category { public string id, menuId, nameKey; public int sort; }
        [Serializable] public sealed class Page
        {
            public string id, categoryId, nameKey, descriptionKey, imageId, imageAddress, sourceMove, systemLock;
            public int sort;
        }
        [Serializable] public sealed class Shortcut { public string id, categoryId; }
        [Serializable] public sealed class TextRow { public string key, text, sourceText; }
        [Serializable] public sealed class ImageRow { public string id, address, assetPath, sourcePath, sourceSha256; public int width, height; }
        [Serializable] public sealed class Issues { public string[] missingTexts, missingImages, orphanCategories, orphanContents; }
        public sealed class Selection { public string groupId, menuId, categoryId; }

        Dictionary<string, Group> groupById;
        Dictionary<string, Menu> menuById;
        Dictionary<string, Category> categoryById;
        Dictionary<string, Shortcut> shortcutById;
        Dictionary<string, TextRow> textByKey;

        // Release switches use source identities. Keep the entire decoded catalog for
        // validation and image addressing, and enable a topic here when its entry opens.
        static readonly HashSet<string> ReleasedCategories = new HashSet<string>(StringComparer.Ordinal)
        {
            "contents_1", "contents_2", "contents_3", "contents_4", "contents_5",
            "contents_6", "contents_7", "contents_8", "contents_9",
            "infounit1_1", "infounit1_2", "infounit1_3", "infounit1_4", "infounit1_5", "infounit1_6", "infounit1_8",
            "growth_1", "growth_2", "growth_3", "growth_4",
            "infoinve1_1", "infoinve1_2", "infoinve1_3", "infoinve1_4", "infoinve1_5", "infoinve1_8",
            "infoinve2_1", "infoinve2_2", "infoinve2_3", "infoinve2_4", "infoinve2_7",
            "infoitem_1", "infoitem_2", "infoitem_3",
            "infogach_1", "infogach_4",
            "infodung_1", "infodung_3",
            "infoaren_1", "infoaren_2", "infoaren_5",
            "inforta_1", "inforta_2", "inforta_3", "inforta_4", "inforta_5", "inforta_6", "inforta_7",
            "inforta_10", "inforta_11"
        };

        static readonly HashSet<string> UnavailablePages = new HashSet<string>(StringComparer.Ordinal)
        {
            "infounit1_6_3", // Duplicate teams with a support hero
            "growth_2_2", "growth_2_3", // Spirit altar and rune synthesis
            "infoinve2_4_2", // Arcane enhancement
            "infogach_4_2", // Separate Moonlight grade-up summon
            "inforta_7_3", "inforta_7_4", "inforta_7_5", "inforta_7_6", // Additional mock battle modes
            "inforta_10_2" // Guild replay sharing
        };

        public HelpCatalog ForCurrentFeatures()
        {
            var view = (HelpCatalog)MemberwiseClone();
            view.contents = contents.Where(page => ReleasedCategories.Contains(page.categoryId) &&
                !UnavailablePages.Contains(page.id)).ToArray();
            var topics = new HashSet<string>(view.contents.Select(page => page.categoryId), StringComparer.Ordinal);
            view.categories = categories.Where(row => topics.Contains(row.id)).ToArray();
            var sections = new HashSet<string>(view.categories.Select(row => row.menuId), StringComparer.Ordinal);
            view.menus = menus.Where(row => sections.Contains(row.id)).ToArray();
            var tabs = new HashSet<string>(view.menus.Select(row => row.groupId), StringComparer.Ordinal);
            view.groups = groups.Where(row => tabs.Contains(row.id)).ToArray();
            view.shortcuts = shortcuts.Where(row => topics.Contains(row.categoryId)).ToArray();
            view.IndexNavigation();
            return view;
        }

        public static HelpCatalog Parse(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new FormatException("Help catalog is empty.");
            HelpCatalog catalog;
            try { catalog = JsonUtility.FromJson<HelpCatalog>(json); }
            catch (ArgumentException error) { throw new FormatException("Invalid help catalog JSON.", error); }
            if (catalog == null || catalog.schemaVersion != 1) throw new FormatException("Unsupported help catalog schema.");
            catalog.textByKey = Index(catalog.texts, row => row.key, "texts");
            Index(catalog.contents, row => row.id, "contents");
            Index(catalog.images, row => row.id, "images");
            catalog.IndexNavigation();
            return catalog;
        }

        void IndexNavigation()
        {
            groupById = Index(groups, row => row.id, "groups");
            menuById = Index(menus, row => row.id, "menus");
            categoryById = Index(categories, row => row.id, "categories");
            shortcutById = Index(shortcuts, row => row.id, "shortcuts");
            if (!TrySelection(defaultCategory, out _))
                throw new FormatException("Help default category has no valid source hierarchy or pages.");
        }

        static Dictionary<string, T> Index<T>(T[] values, Func<T, string> key, string table) where T : class
        {
            if (values == null) throw new FormatException("Missing help table: " + table);
            var result = new Dictionary<string, T>(StringComparer.Ordinal);
            foreach (var value in values)
            {
                if (value == null || string.IsNullOrEmpty(key(value)) || result.ContainsKey(key(value)))
                    throw new FormatException("Invalid or duplicate help identity in " + table + ".");
                result.Add(key(value), value);
            }
            return result;
        }

        public string Text(string key) => key != null && textByKey.TryGetValue(key, out var value) ? value.text ?? "" : "";
        public Group[] VisibleGroups(string context) => groups.Where(row => row.type == (context ?? "all"))
            .OrderBy(row => row.sort).ThenBy(row => row.id, StringComparer.Ordinal).ToArray();
        public Menu[] MenusFor(string groupId) => menus.Where(row => row.groupId == groupId)
            .OrderBy(row => row.sort).ThenBy(row => row.id, StringComparer.Ordinal).ToArray();
        public Category[] CategoriesFor(string menuId) => categories.Where(row => row.menuId == menuId && PagesFor(row.id).Length > 0)
            .OrderBy(row => row.sort).ThenBy(row => row.id, StringComparer.Ordinal).ToArray();
        public Page[] PagesFor(string categoryId) => contents.Where(row => row.categoryId == categoryId)
            .OrderBy(row => row.sort).ThenBy(row => row.id, StringComparer.Ordinal).ToArray();
        public Group GroupById(string id) => groupById.TryGetValue(id, out var row) ? row : null;
        public Category CategoryById(string id) => categoryById.TryGetValue(id, out var row) ? row : null;

        public Selection Resolve(string shortcutId)
        {
            string id = shortcutId ?? "";
            if (shortcutById.TryGetValue(id, out var shortcut)) id = shortcut.categoryId;
            if (TrySelection(id, out var found)) return found;
            if (menuById.TryGetValue(id, out var menu))
                foreach (var category in CategoriesFor(menu.id)) if (TrySelection(category.id, out found)) return found;
            if (groupById.ContainsKey(id))
                foreach (var child in MenusFor(id))
                    foreach (var category in CategoriesFor(child.id)) if (TrySelection(category.id, out found)) return found;
            TrySelection(defaultCategory, out found);
            return found;
        }

        bool TrySelection(string id, out Selection selection)
        {
            selection = null;
            if (id == null || !categoryById.TryGetValue(id, out var category) ||
                !menuById.TryGetValue(category.menuId, out var menu) || !groupById.ContainsKey(menu.groupId ?? "") ||
                PagesFor(id).Length == 0) return false;
            selection = new Selection { groupId = menu.groupId, menuId = menu.id, categoryId = id };
            return true;
        }
    }
}
