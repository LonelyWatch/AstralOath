using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public sealed class EnhanceMatLayout : LayoutGroup
    {
        [Serializable] sealed class Row
        {
            public RectTransform root, quality, icon, name, experience, quantityLabel, quantity;
            internal IEnumerable<RectTransform> Rects => new[] { root, quality, icon, name, experience, quantityLabel, quantity };
        }
        [Serializable] sealed class Slot
        {
            public RectTransform root, quality, icon, flash;
            internal IEnumerable<RectTransform> Rects => new[] { root, quality, icon, flash };
        }
        [SerializeField] Row[] rows;
        [SerializeField] Slot[] slots;
        [Serializable] sealed class Details
        {
            public RectTransform info, thumbnail, grade, name, mainIcon, mainName, mainValue, mainGain, scoreLabel, score, set;
            public RectTransform[] subNames, subValues, sweeps, dividers;
            public RectTransform title, help, gold, balance, dial, card, gain, rail, fill, experience, nextLevel, arcane, arcaneLabel, materialsTitle, headingRule, shade, overflowBox, overflow, overflowIcon, autoBox, powderRule;
            internal IEnumerable<RectTransform> Rects => new[] { info, thumbnail, grade, name, mainIcon, mainName, mainValue, mainGain, scoreLabel, score, set,
                title, help, gold, balance, dial, card, gain, rail, fill, experience, nextLevel, arcane, arcaneLabel, materialsTitle, headingRule, shade, overflowBox, overflow, overflowIcon, autoBox, powderRule }
                .Concat(subNames ?? Array.Empty<RectTransform>()).Concat(subValues ?? Array.Empty<RectTransform>()).Concat(sweeps ?? Array.Empty<RectTransform>()).Concat(dividers ?? Array.Empty<RectTransform>());
        }
        [SerializeField] Details details;
        bool applying;

        public IEnumerable<RectTransform> OwnedRects => rows.SelectMany(row => row.Rects).Concat(slots.SelectMany(slot => slot.Rects));
        bool HasPage => details != null && details.subNames?.Length == 4 && details.subValues?.Length == 4 && details.sweeps?.Length == 5 && details.dividers?.Length == 2 && details.Rects.All(rect => rect);
        public IEnumerable<RectTransform> PageRects => HasPage ? details.Rects : Enumerable.Empty<RectTransform>();
        public void ConfigurePage(BindingMap map)
        {
            RectTransform Text(string key) => map.Require<GameText>(key).rectTransform;
            RectTransform Child(Transform parent, string name) => parent.GetComponentsInChildren<RectTransform>(true).Single(rect => rect.parent == parent && rect.name == name);
            var header = Text("title").parent; var auto = map.Require<GameObject>("autoPopup").transform;
            var overflow = Text("overflow");
            details = new Details { info = (RectTransform)Text("name").parent, thumbnail = (RectTransform)map.Require<BindingMap>("thumbnail").transform.parent.parent,
                grade = Text("grade"), name = Text("name"), mainIcon = map.Require<Image>("mainIcon").rectTransform, mainName = Text("mainName"), mainValue = Text("mainValue"), mainGain = Text("mainGain"),
                scoreLabel = Text("scoreLabel"), score = Text("score"), set = Text("set"), subNames = Enumerable.Range(0, 4).Select(i => Text("subName" + i)).ToArray(), subValues = Enumerable.Range(0, 4).Select(i => Text("subValue" + i)).ToArray(),
                sweeps = Enumerable.Range(0, 5).Select(i => map.Require<RawImage>(i < 4 ? "subSweep" + i : "scoreSweep").rectTransform).ToArray(),
                dividers = map.GetComponentsInChildren<RectTransform>(true).Where(rect => rect.parent == map.transform && rect.name == "NativeDivider").OrderBy(rect => rect.GetSiblingIndex()).ToArray(),
                title = Text("title"), help = Child(header, "Help"), gold = Child(header, "Gold"), balance = Text("balance"), dial = (RectTransform)map.Require<RectTransform>("stone").parent,
                card = (RectTransform)map.Require<BindingMap>("card").transform.parent.parent, gain = Text("gain"), rail = Child(map.transform, "ExperienceRail"), fill = map.Require<RectTransform>("fill"),
                experience = Text("experience"), nextLevel = Text("nextLevel"), arcane = Child(map.transform, "ArcaneEnhancement"), arcaneLabel = Text("arcaneLabel"), materialsTitle = Text("materialsTitle"),
                headingRule = Child(map.transform, "MaterialHeadingRule"), shade = Child(map.transform, "MaterialShade"), overflowBox = (RectTransform)overflow.parent, overflow = overflow,
                overflowIcon = Child(overflow.parent, "Info"), autoBox = (RectTransform)auto, powderRule = Child(auto, "PowderRule") };
            if (details.dividers.Length != 2 || PageRects.Count() != 47 || PageRects.Distinct().Count() != 47 || PageRects.Any(rect => !rect)) throw new InvalidOperationException("强化页面47语义角色不完整或重复。");
            Apply(); SetDirty();
        }
        public void Configure(BindingMap map)
        {
            rows = new Row[4]; slots = new Slot[5];
            for (int i = 0; i < rows.Length; i++)
            {
                var binding = map.Require<BindingMap>("row" + i); var icon = binding.Require<Image>("icon").rectTransform;
                rows[i] = new Row { root = (RectTransform)binding.transform, icon = icon,
                    quality = binding.GetComponentsInChildren<Image>(true).Single(image => image.transform.parent == binding.transform && image.rectTransform != icon).rectTransform,
                    name = binding.Require<GameText>("name").rectTransform, experience = binding.Require<GameText>("experience").rectTransform,
                    quantityLabel = binding.Require<GameText>("quantityLabel").rectTransform, quantity = binding.Require<GameText>("quantity").rectTransform };
            }
            for (int i = 0; i < slots.Length; i++) slots[i] = new Slot { root = (RectTransform)map.Require<GameButton>("remove" + i).transform,
                quality = map.Require<Image>("ingredientQuality" + i).rectTransform, icon = map.Require<Image>("ingredient" + i).rectTransform,
                flash = map.Require<Image>("ingredientFlash" + i).rectTransform };
            Apply(); SetDirty();
        }
        public override void CalculateLayoutInputHorizontal() { base.CalculateLayoutInputHorizontal(); SetLayoutInputForAxis(0, 0, 0, 0); }
        public override void CalculateLayoutInputVertical() => SetLayoutInputForAxis(0, 0, 0, 1);
        public override void SetLayoutHorizontal() => Apply();
        public override void SetLayoutVertical() => Apply();
        protected override void OnEnable() { base.OnEnable(); Apply(); }
        protected override void OnRectTransformDimensionsChange() { base.OnRectTransformDimensionsChange(); Apply(); }
        void Apply()
        {
            if (applying || rows == null || rows.Length != 4 || slots == null || slots.Length != 5 || rows.Any(row => row == null) || slots.Any(slot => slot == null) || OwnedRects.Any(rect => !rect)) return;
            Vector2 page = rectTransform.rect.size; if (page.x <= 0 || page.y <= 0) return;
            applying = true;
            try
            {
                m_Tracker.Clear();
                if (HasPage) { ApplyPage(page); ApplyActions(page); }
                // Four right-side material rows share icon, description and quantity columns.
                Vector2 rowSize = new Vector2(page.x * .253f, page.y * .12f);
                for (int i = 0; i < rows.Length; i++)
                {
                    var row = rows[i];
                    Box(row.root, new Vector2(1, .5f), rowSize, page.x * .667f, page.y * (.181f + i * .132f));
                    Box(row.quality, Center, new Vector2(rowSize.y * 1.12f, rowSize.y * 1.12f), rowSize.x * -.012f, rowSize.y * -.055f);
                    Box(row.icon, Center, new Vector2(rowSize.y * .97f, rowSize.y * .97f), rowSize.x * .004f, rowSize.y * .02f);
                    float descriptionX = Mathf.Max(rowSize.x * .268f, rowSize.y * 1.14f);
                    float quantityX = rowSize.x * .79f;
                    float descriptionWidth = quantityX - descriptionX - 28;
                    Box(row.name, Center, new Vector2(descriptionWidth, rowSize.y * .40f), descriptionX, rowSize.y * .055f);
                    Box(row.experience, Center, new Vector2(descriptionWidth - 42, rowSize.y * .44f), descriptionX + 42, rowSize.y * .48f);
                    Box(row.quantityLabel, Center, new Vector2(rowSize.x * .24f, rowSize.y * .30f), quantityX, rowSize.y * .17f);
                    // Preserve the source value's small right outset and TMP autosizing;
                    // this layout never changes font size, material or transform scale.
                    Box(row.quantity, Center, new Vector2(rowSize.x * .29f, rowSize.y * .50f), quantityX, rowSize.y * .39f);
                }
                // The selected strip always owns five cells. The Binder supplies up to four
                // materials today; keeping the fifth cell does not invent another material.
                // Keep the slots centred under the dial. Aspect ratios wider than 16:9 must
                // not stretch the strip or the square icons across the entire centre column.
                float scale = Mathf.Min(page.x / 1920f, page.y / 1080f);
                Vector2 cell = new Vector2(81f * scale, page.y * .104f);
                float pitch = 93f * scale;
                float stripLeft = page.x * .49f - (cell.x + pitch * (slots.Length - 1)) * .5f;
                float stripTop = page.y * .6185f;
                for (int i = 0; i < slots.Length; i++)
                {
                    var slot = slots[i]; Box(slot.root, Center, cell, stripLeft + pitch * i, stripTop);
                    Box(slot.quality, Center, new Vector2(cell.x * .98f, cell.y * .75f), cell.x * .01f, cell.y * .015f);
                    Box(slot.icon, Center, new Vector2(cell.x * .88f, cell.y * .68f), cell.x * .06f, cell.y * .05f);
                    Box(slot.flash, Center, new Vector2(cell.x * 1.7f, cell.y * 1.35f), cell.x * -.35f, cell.y * -.31f);
                }
            }
            finally { applying = false; }
        }
        static Vector2 Center => Vector2.one * .5f;
        void ApplyPage(Vector2 page)
        {
            var d = details;
            Vector2 left = new Vector2(page.x * .224f, page.y * .84f);
            Box(d.info, new Vector2(0, .5f), left, page.x * .094f, page.y * .123f);
            Box(d.thumbnail, Center, new Vector2(left.x * .30f, left.y * .158f), left.x * -.018f, left.y * -.002f);
            float descriptionLeft = left.x * .30f;
            Box(d.grade, Center, new Vector2(left.x * .68f, left.y * .05f), descriptionLeft, left.y * .025f);
            Box(d.name, Center, new Vector2(left.x * .70f, left.y * .06f), descriptionLeft, left.y * .073f);
            // The main-value row and four attribute rows keep separate name/value/gain
            // columns. Text remains unscaled and the Binder owns its content and color.
            float mainTop = left.y * .205f;
            Box(d.mainIcon, Center, new Vector2(left.x * .074f, left.y * .055f), 0, left.y * .206f);
            Box(d.mainName, Center, new Vector2(left.x * .45f, left.y * .06f), left.x * .084f, mainTop);
            Box(d.mainValue, Center, new Vector2(left.x * .28f, left.y * .06f), left.x * .515f, mainTop);
            Box(d.mainGain, Center, new Vector2(left.x * .185f, left.y * .06f), left.x * .815f, mainTop);
            for (int i = 0; i < 4; i++)
            {
                float top = left.y * (.306f + i * .0415f);
                Box(d.subNames[i], Center, new Vector2(left.x * .58f, left.y * .043f), 0, top);
                Box(d.subValues[i], Center, new Vector2(left.x * .41f, left.y * .043f), left.x * .59f, top);
            }
            Box(d.scoreLabel, Center, new Vector2(left.x * .7f, left.y * .055f), 0, left.y * .514f);
            Box(d.score, Center, new Vector2(left.x * .45f, left.y * .055f), left.x * .55f, left.y * .514f);
            Box(d.set, Center, new Vector2(left.x * .765f, left.y * .064f), left.x * .11f, left.y * .57f);
            for (int i = 0; i < 5; i++)
            {
                float rowCenter = i < 4 ? .3275f + i * .0415f : .5415f;
                // Baked source sweep frames have fixed logical size and a one-third
                // pivot. The animation retains exclusive enabled/UV ownership.
                PointAt(d.sweeps[i], new Vector2(662.3232f, 248.3712f), new Vector2(left.x * .85f, left.y * (1 - rowCenter)));
            }
            Vector2 header = ((RectTransform)d.title.parent).rect.size;
            Box(d.title, new Vector2(0, .5f), new Vector2(header.x * .30f, header.y), header.x * .047f, 0);
            Box(d.help, new Vector2(0, .5f), new Vector2(header.x * .042f, header.y * .76f), header.x * .155f, header.y * .12f);
            Box(d.gold, new Vector2(1, .5f), new Vector2(header.x * .032f, header.y * .76f), header.x * .615f, header.y * .12f);
            Box(d.balance, new Vector2(1, .5f), new Vector2(header.x * .125f, header.y), header.x * .65f, 0);
            for (int i = 0; i < 2; i++) Box(d.dividers[i], Center, new Vector2(0, page.y * .85f), page.x * (i == 0 ? .337f : .648f), page.y * .115f);
            PointAt(d.dial, Vector2.zero, new Vector2(page.x * .49f, page.y * .651f));
            Box(d.card, Center, new Vector2(page.x * .067f, page.y * .132f), page.x * .4565f, page.y * .283f);
            // XP scale remains Binder-controlled around the original left pivot.
            float railWidth = page.x * .196f;
            Box(d.rail, Center, new Vector2(railWidth, page.y * .014f), page.x * .379f, page.y * .556f);
            Box(d.fill, Center, new Vector2(railWidth, page.y * .014f), page.x * .379f, page.y * .556f);
            Box(d.experience, Center, new Vector2(railWidth, page.y * .032f), page.x * .379f, page.y * .546f);
            Box(d.nextLevel, Center, new Vector2(page.x * .035f, page.y * .04f), page.x * .573f, page.y * .546f);
            Box(d.gain, Center, new Vector2(page.x * .215f, page.y * .047f), page.x * .3825f, page.y * .504f);
            Box(d.arcane, Center, new Vector2(page.x * .23f, page.y * .088f), page.x * .35f, page.y * .77f);
            Box(d.arcaneLabel, Center, new Vector2(page.x * .23f, page.y * .088f), page.x * .35f, page.y * .77f);
            Box(d.materialsTitle, new Vector2(1, .5f), new Vector2(page.x * .28f, page.y * .055f), page.x * .665f, page.y * .11f);
            Box(d.headingRule, new Vector2(1, .5f), new Vector2(page.x * .25f, page.y * .008f), page.x * .665f, page.y * .161f);
            // The right backdrop stretches vertically beneath the unchanged header.
            m_Tracker.Add(this, d.shade, DrivenTransformProperties.Anchors | DrivenTransformProperties.AnchoredPosition | DrivenTransformProperties.SizeDelta);
            d.shade.anchorMin = new Vector2(1, 0); d.shade.anchorMax = Vector2.one;
            Vector2 shadeSize = new Vector2(page.x * .352f, page.y * .908f);
            d.shade.sizeDelta = shadeSize - new Vector2(0, page.y);
            d.shade.anchoredPosition = new Vector2(page.x * .648f + shadeSize.x * d.shade.pivot.x - page.x,
                page.y * .908f - shadeSize.y * (1 - d.shade.pivot.y) - page.y * d.shade.pivot.y);
            Vector2 overflow = new Vector2(page.x * .257f, page.y * .14f);
            Box(d.overflowBox, new Vector2(1, .5f), overflow, page.x * .661f, page.y * .715f);
            Box(d.overflowIcon, Center, new Vector2(overflow.x * .075f, overflow.y * .36f), overflow.x * .03f, overflow.y * .30f);
            Box(d.overflow, Center, new Vector2(overflow.x * .82f, overflow.y * .76f), overflow.x * .165f, overflow.y * .12f);
            Vector2 menu = new Vector2(page.x * .178f, page.y * .525f);
            Box(d.autoBox, new Vector2(1, .5f), menu, page.x * .701f, page.y * .338f);
            Box(d.powderRule, Center, new Vector2(menu.x * .90f, menu.y * .018f), menu.x * .05f, menu.y * .174f);
        }
        void ApplyActions(Vector2 page)
        {
            if(!DirectoryLayout.CanWrite(this))return;var bindings=GetComponent<BindingMap>();if(!bindings)return;
            void Control(string key,Vector2 size,float left,float top)
            {
                var rect=(RectTransform)bindings.Require<GameButton>(key).transform;
                var parent=(RectTransform)rect.parent;rect.anchorMin=rect.anchorMax=Center;rect.sizeDelta=size;
                rect.anchoredPosition=new Vector2(left+size.x*rect.pivot.x-parent.rect.width*.5f,parent.rect.height*.5f-top-size.y*(1-rect.pivot.y));
                rect.GetComponent<ButtonDefaultLayout>()?.SetLayoutHorizontal();
            }
            float footerTop=page.y*.875f,footerHeight=page.y*.092f;
            Control("clear",new Vector2(page.x*.097f,footerHeight),page.x*.349f,footerTop);
            Control("submit",new Vector2(page.x*.178f,footerHeight),page.x*.452f,footerTop);
            Control("auto",new Vector2(page.x*.178f,footerHeight),page.x*.701f,footerTop);
            var menu=details.autoBox.rect.size;
            Control("powderOnly",new Vector2(menu.x*.90f,menu.y*.115f),menu.x*.05f,menu.y*.025f);
            for(int row=0;row<5;row++)Control("auto"+(15-row*3),new Vector2(menu.x*.92f,menu.y*.14f),menu.x*.04f,menu.y*(.22f+row*.15f));
        }
        void PointAt(RectTransform rect, Vector2 size, Vector2 pivotPoint)
        {
            var parent = (RectTransform)rect.parent;
            m_Tracker.Add(this, rect, DrivenTransformProperties.Anchors | DrivenTransformProperties.AnchoredPosition | DrivenTransformProperties.SizeDelta);
            rect.anchorMin = rect.anchorMax = Center; rect.sizeDelta = size; rect.anchoredPosition = pivotPoint - parent.rect.size * .5f;
        }
        void Box(RectTransform rect, Vector2 anchor, Vector2 size, float left, float top)
        {
            var parent = (RectTransform)rect.parent;
            m_Tracker.Add(this, rect, DrivenTransformProperties.Anchors | DrivenTransformProperties.AnchoredPosition | DrivenTransformProperties.SizeDelta);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.sizeDelta = size;
            // Preserve each original pivot, including future authored role variants.
            rect.anchoredPosition = new Vector2(left + size.x * rect.pivot.x - parent.rect.width * anchor.x,
                parent.rect.height * (1 - anchor.y) - top - size.y * (1 - rect.pivot.y));
        }
    }
}
