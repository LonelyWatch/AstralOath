using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    // Native page roles measured through the real Binder at four ratios.
    // One owner follows the page width. Adornments stay relative to the original roles.
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public sealed class ArtifactUpLayout : LayoutGroup
    {
        [Serializable] sealed class Stats
        {
            public RectTransform root, grade, name, rule, heading, skillIcon, divider, rank, skill, nextRank, nextSkill;
            public RectTransform[] icons, labels, values, gains;
            internal IEnumerable<RectTransform> Rects => new[] { root, grade, name, rule, heading, skillIcon, divider, rank, skill, nextRank, nextSkill }.Concat(icons).Concat(labels).Concat(values).Concat(gains);
        }
        [Serializable] sealed class Materials
        {
            public RectTransform root, title, rail, fill, experience, gain, tray;
            public RectTransform[] slots, bars, tiles;
            internal IEnumerable<RectTransform> Rects => new[] { root, title, rail, fill, experience, gain, tray }.Concat(slots).Concat(bars).Concat(tiles);
        }
        [Serializable] sealed class Chrome
        {
            public RectTransform header, title, gold, balance, dial, portrait, level, status, sort, capacity, candidates;
            public RectTransform[] rails, ornaments;
            internal IEnumerable<RectTransform> Rects => new[] { header, title, gold, balance, dial, portrait, level, status, sort, capacity, candidates }.Concat(rails).Concat(ornaments);
        }
        [SerializeField] Stats stats;
        [SerializeField] Materials materials;
        [SerializeField] Chrome chrome;
        DrivenRectTransformTracker trayTracker;
        bool applying;
        public IEnumerable<RectTransform> OwnedRects => stats.Rects.Concat(materials.Rects).Concat(chrome.Rects);
        public void Configure(BindingMap map)
        {
            RectTransform Text(string key) => map.Require<GameText>(key).rectTransform;
            RectTransform Child(Transform root, string name) => root.GetComponentsInChildren<RectTransform>(true).Single(rect => rect.parent == root && rect.name == name);
            var left = Text("name").parent; var center = map.Require<RectTransform>("fill").parent; var header = Text("balance").parent;
            var keys = new[] { "attack", "health", "cap" };
            stats = new Stats { root = (RectTransform)left, grade = Text("grade"), name = Text("name"),
                icons = new[] { Child(left, "AttackIcon"), Child(left, "HealthIcon") }, labels = new[] { Child(left, "AttackLabel"), Child(left, "HealthLabel"), Child(left, "CapLabel") },
                values = keys.Select(Text).ToArray(), gains = keys.Select(key => Text(key + "Gain")).ToArray(), rule = Child(left, "SkillRule"), heading = Child(left, "SkillHeading"),
                skillIcon = Child(left, "SkillIcon"), divider = Child(left, "SkillDivider"), rank = Text("rank"), skill = Text("skill"), nextRank = Text("nextRank"), nextSkill = Text("nextSkill") };
            materials = new Materials { root = (RectTransform)center, title = Child(center, "LimitBreak"),
                slots = Enumerable.Range(0, 5).Select(i => Child(center, "LimitSlot" + i)).ToArray(), bars = Enumerable.Range(0, 5).Select(i => map.Require<Image>("break" + i).rectTransform).ToArray(),
                rail = Child(center, "ExperienceRail"), fill = map.Require<RectTransform>("fill"), experience = Text("exp"), gain = Text("gain"), tray = (RectTransform)map.Require<ScrollRect>("tray").transform,
                tiles = Enumerable.Range(0, 20).Select(i => (RectTransform)map.Require<GameButton>("remove" + i).transform).ToArray() };
            var rails = new[] { Child(map.transform, "LeftSeparator"), Child(map.transform, "RightSeparator") };
            chrome = new Chrome { header = (RectTransform)header, title = Child(header, "Title"), gold = Child(header, "GoldIcon"), balance = Text("balance"),
                rails = rails, ornaments = rails.SelectMany(rail => new[] { Child(rail, "UpperOrnament"), Child(rail, "LowerOrnament") }).ToArray(),
                dial = (RectTransform)map.Require<RectTransform>("stone").parent, portrait = map.Require<Image>("portrait").rectTransform, level = Text("level"), status = Text("status"),
                sort = (RectTransform)map.Require<GameButton>("sort").transform, capacity = Text("capacity"), candidates = (RectTransform)map.Require<ScrollRect>("candidates").transform };
            if (OwnedRects.Count() != 76 || OwnedRects.Distinct().Count() != 76 || OwnedRects.Any(rect => !rect)) throw new InvalidOperationException("神器强化76语义角色不完整。");
            Apply(); SetDirty();
        }
        public override void CalculateLayoutInputHorizontal() { base.CalculateLayoutInputHorizontal(); SetLayoutInputForAxis(0, 0, 0, 0); }
        public override void CalculateLayoutInputVertical() => SetLayoutInputForAxis(0, 0, 0, 1);
        public override void SetLayoutHorizontal() => Apply();
        public override void SetLayoutVertical() => Apply();
        protected override void OnEnable() { base.OnEnable(); Apply(); }
        protected override void OnDisable() { trayTracker.Clear(); base.OnDisable(); }
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); Apply(); }
        static Vector2 Center => Vector2.one * .5f;
        void Apply()
        {
            if (applying || stats == null || materials == null || chrome == null || stats.icons == null || materials.tiles == null || chrome.rails == null) return;
            Vector2 page = rectTransform.rect.size; if (page.x <= 0 || page.y <= 0 || OwnedRects.Any(rect => !rect)) return;
            applying = true;
            try
            {
                m_Tracker.Clear();
                Vector2 header = new Vector2(page.x, page.y * .09f);
                m_Tracker.Add(this, chrome.header, DrivenTransformProperties.Anchors | DrivenTransformProperties.AnchoredPosition | DrivenTransformProperties.SizeDelta);
                chrome.header.anchorMin = new Vector2(0, 1); chrome.header.anchorMax = Vector2.one;
                chrome.header.sizeDelta = new Vector2(0, header.y); chrome.header.anchoredPosition = new Vector2(0, -header.y * (1 - chrome.header.pivot.y));
                Box(chrome.title, new Vector2(0, .5f), new Vector2(header.x * .25f, header.y), Mathf.Max(96, header.x * .046f), 0);
                Box(chrome.gold, new Vector2(1, .5f), new Vector2(header.x * .035f, header.y * .72f), Mathf.Min(header.x * .593f, header.x * .79f - 264), header.y * .14f);
                Box(chrome.balance, new Vector2(1, .5f), new Vector2(211, header.y * .82f), Mathf.Min(header.x * .63f, header.x * .79f - 202), header.y * .08f);
                Vector2 left = new Vector2(page.x * .223f, page.y * .84f);
                Box(stats.root, new Vector2(0, .5f), left, page.x * .093f, page.y * .121f);
                Box(stats.grade, Center, new Vector2(left.x, left.y * .064f), 0, left.y * .011f);
                Box(stats.name, Center, new Vector2(left.x, left.y * .088f), 0, left.y * .051f);
                for (int i = 0; i < 3; i++)
                {
                    float top = left.y * (.151f + i * .062f);
                    if (i < 2) Box(stats.icons[i], Center, new Vector2(left.x * .068f, left.y * .06f), 0, top);
                    Box(stats.labels[i], Center, new Vector2(left.x * .46f, left.y * .06f), left.x * (i < 2 ? .08f : 0), top);
                    Box(stats.values[i], Center, new Vector2(left.x * .22f, left.y * .06f), left.x * .435f, top);
                    Box(stats.gains[i], Center, new Vector2(left.x * .26f, left.y * .06f), left.x * .694f, top);
                }
                Box(stats.rule, Center, new Vector2(left.x, left.y * .015f), 0, left.y * .354f);
                Box(stats.heading, Center, new Vector2(left.x * .88f, left.y * .059f), left.x * .08f, left.y * .371f);
                Box(stats.skillIcon, Center, new Vector2(left.x * .08f, left.y * .064f), 0, left.y * .37f);
                Box(stats.divider, Center, new Vector2(left.x, left.y * .012f), 0, left.y * .444f);
                Box(stats.rank, Center, new Vector2(left.x, left.y * .06f), 0, left.y * .466f);
                Box(stats.skill, Center, new Vector2(left.x, left.y * .182f), 0, left.y * .529f);
                Box(stats.nextRank, Center, new Vector2(left.x, left.y * .059f), 0, left.y * .767f);
                Box(stats.nextSkill, Center, new Vector2(left.x, left.y * .175f), 0, left.y * .826f);
                Vector2 middle = new Vector2(page.x * .228f, page.y * .419f);
                Box(materials.root, Center, middle, page.x * .376f, page.y * .55f);
                Box(materials.title, Center, new Vector2(middle.x, middle.y * .092f), 0, 0);
                for (int i = 0; i < 5; i++)
                {
                    float leftSlot = middle.x * (.255f + i * .09f);
                    Box(materials.slots[i], Center, new Vector2(middle.x * .101f, middle.y * .045f), leftSlot, middle.y * .096f);
                    Box(materials.bars[i], Center, new Vector2(middle.x * .101f, middle.y * .045f), leftSlot, middle.y * .096f);
                }
                // The original left pivot and Binder-controlled XP scale remain untouched.
                Box(materials.rail, Center, new Vector2(middle.x * .88f, middle.y * .033f), middle.x * .06f, middle.y * .197f);
                Box(materials.fill, Center, new Vector2(middle.x * .88f, middle.y * .033f), middle.x * .06f, middle.y * .197f);
                Box(materials.experience, Center, new Vector2(middle.x, middle.y * .117f), 0, middle.y * .154f);
                Box(materials.gain, Center, new Vector2(middle.x * .146f, middle.y * .106f), middle.x * .87f, middle.y * .158f);
                Box(materials.tray, Center, new Vector2(middle.x, middle.y * .445f), 0, middle.y * .29f);
                ArrangeTray();
                for (int i = 0; i < 2; i++)
                {
                    Vector2 rail = new Vector2(0, page.y * .846f);
                    Box(chrome.rails[i], Center, rail, page.x * (i == 0 ? .335f : .677f), page.y * .118f);
                    Point(chrome.ornaments[i * 2], new Vector2(459, 25.5f), new Vector2(0, rail.y * .75f));
                    Point(chrome.ornaments[i * 2 + 1], new Vector2(459, 25.5f), new Vector2(0, rail.y * .25f));
                }
                Point(chrome.dial, Vector2.zero, new Vector2(page.x * .49f, page.y * .651f));
                Box(chrome.portrait, Center, new Vector2(page.y * .177f, page.y * .177f), page.x * .49f - page.y * .0885f, page.y * .2605f);
                Box(chrome.level, Center, new Vector2(page.y * .056f, page.y * .034f), page.x * .49f + page.y * .024f, page.y * .275f);
                Box(chrome.status, Center, new Vector2(page.x * .36f, page.y * .06f), page.x * .32f, page.y * .81f);
                Box(chrome.sort, new Vector2(1, .5f), new Vector2(page.x * .09f, page.y * .056f), page.x * .73f, page.y * .121f);
                Box(chrome.capacity, new Vector2(1, .5f), new Vector2(page.x * .099f, page.y * .056f), page.x * .827f, page.y * .121f);
                Box(chrome.candidates, new Vector2(1, .5f), new Vector2(page.x * .231f, page.y * .802f), page.x * .692f, page.y * .198f);
                if (chrome.sort.Find("CapacityPlate") is RectTransform plate)
                {
                    plate.sizeDelta = new Vector2(page.x * .009f, 0);
                    plate.anchoredPosition = new Vector2(page.x * .1015f, 0);
                    var rule = (RectTransform)chrome.sort.Find("CandidateRule");
                    rule.sizeDelta = new Vector2(page.x * .157f, 11);
                    rule.anchoredPosition = new Vector2(page.x * .042f, -page.y * .019f);
                }
                if(DirectoryLayout.CanWrite(this))
                {
                    var bindings=GetComponent<BindingMap>();
                    if(bindings)
                    {
                        var submit=(RectTransform)bindings.Require<GameButton>("submit").transform;
                        DirectoryLayout.Place(submit,(RectTransform)submit.parent,0,.776f,1,.217f);
                        submit.GetComponent<ButtonDefaultLayout>()?.SetLayoutHorizontal();
                    }
                }
            }
            finally { applying = false; }
        }
        public void ArrangeTray()
        {
            trayTracker.Clear();
            if (materials == null || !materials.tray || materials.tiles == null) return;
            var scroll = materials.tray.GetComponent<ScrollRect>();
            if (!scroll || !scroll.content || !scroll.viewport || scroll.content.rect.width <= 0 || scroll.viewport.rect.height <= 0) return;
            // The viewport always shows two rows; business owns the content row count,
            // active slots and scroll offset. These cells only follow the real bounds.
            float width = scroll.content.rect.width, rowHeight = scroll.viewport.rect.height * .5f;
            for (int i = 0; i < materials.tiles.Length; i++)
                Box(materials.tiles[i], new Vector2(.5f, 1), new Vector2(width * .194f, rowHeight * .915f), width * (i % 5 * .201f), i / 5 * rowHeight, true);
        }
        void Box(RectTransform target, Vector2 anchor, Vector2 size, float left, float top, bool tray = false)
        {
            var parent = (RectTransform)target.parent;
            var driven = DrivenTransformProperties.Anchors | DrivenTransformProperties.AnchoredPosition | DrivenTransformProperties.SizeDelta;
            if (tray) trayTracker.Add(this, target, driven); else m_Tracker.Add(this, target, driven);
            target.anchorMin = target.anchorMax = anchor; target.sizeDelta = size;
            target.anchoredPosition = new Vector2(left + size.x * target.pivot.x - parent.rect.width * anchor.x,
                parent.rect.height * (1 - anchor.y) - top - size.y * (1 - target.pivot.y));
        }
        void Point(RectTransform target, Vector2 size, Vector2 pivotPoint)
        {
            var parent = (RectTransform)target.parent;
            m_Tracker.Add(this, target, DrivenTransformProperties.Anchors | DrivenTransformProperties.AnchoredPosition | DrivenTransformProperties.SizeDelta);
            target.anchorMin = target.anchorMax = Center; target.sizeDelta = size; target.anchoredPosition = pivotPoint - parent.rect.size * .5f;
        }
    }
}
