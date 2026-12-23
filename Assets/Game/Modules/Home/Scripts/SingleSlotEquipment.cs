using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class SingleSlotEquipment : UIBaseView
    {
        public override string PrefabPath => "home/single-slot-equipment";
        internal BindingMap Map => Bindings;
        internal GameObject Comparison => Bindings.Require<GameObject>("comparison");
        internal GameObject Popup => Bindings.Require<GameObject>("popup");
        internal ScrollRect Candidates => Bindings.Require<ScrollRect>("candidates");
        internal GameObject Row => Bindings.Require<GameObject>("row");
        public SingleSlotEquipment() { }
        internal SingleSlotEquipment(BindingMap map) => BindTo(map.gameObject);

        // The two columns share the same card template as the inspection popup.
        // Style only the comparison surface, leaving the leather popup independent.
        internal void StyleComparison(BindingMap browser)
        {
            var body = Candidates.transform.parent;
            if (body.Find("SortPlate")) return;
            void Shade(Transform parent, string name, float gammaOpacity)
            {
                var image = parent.Find(NodeLabel.Path(name)).GetComponent<Image>();
                float alpha = QualitySettings.activeColorSpace == ColorSpace.Linear
                    ? 1f - Mathf.GammaToLinearSpace(1f - gammaOpacity) : gammaOpacity;
                image.color = new Color(0, 0, 0, alpha);
            }
            Shade(Comparison.transform, "Equipment title", .08f);
            // Reference transmission in linear light is about 86% under the
            // selected item and 20% under the candidate list.
            Shade(body, "Current equipment shade", .064f);
            Shade(body, "Candidate list shade", .515f);
            body.Find("CandidateListEdge").GetComponent<Image>().color = new Color32(140,148,158,32);

            var bag = browser.Require<BindingMap>("bagPane");
            var sort = bag.Require<GameButton>("sort").transform;
            var capacity = bag.Require<GameText>("capacity").transform.parent;
            HeaderPlate(body.Find("CurrentSorting").GetComponent<GameText>(), sort, "Sort icon", "SortPlate");
            HeaderPlate(Map.Require<GameText>("capacity"), capacity, "Equipment capacity icon", "CapacityPlate");
            Candidates.content.GetComponent<VerticalLayoutGroup>().spacing = 7.5f;
            foreach (string key in new[] { "current", "candidate" })
            {
                var column = Map.Require<BindingMap>(key);
                column.Require<BindingMap>("card").Require<GameButton>("select").KeepBrightnessWhenDisabled = true;
                var detail = column.Require<GameObject>("detail").transform;
                // On a linear canvas the original 5/255 white tint rounds to zero
                // as an 8-bit alpha. Keep one alpha step and reduce the tint.
                var set = detail.Find("SetBand").GetComponent<Image>();
                set.color = QualitySettings.activeColorSpace == ColorSpace.Linear
                    ? new Color32(177,190,214,1) : new Color32(255,255,255,5);
                var info = column.Require<GameObject>("empty").transform.Find("Information").GetComponent<Image>();
                var symbol = Object.Instantiate(info, set.transform, false);
                symbol.name = "SetInformation";
                symbol.raycastTarget = false;
                symbol.color = new Color32(142,153,171,100);
                var rect = symbol.rectTransform;
                rect.anchorMin = rect.anchorMax = new Vector2(1,.5f);
                rect.sizeDelta = new Vector2(44,44);
                rect.anchoredPosition = new Vector2(-36,0);
                foreach (string field in new[] { "label", "value" })
                {
                    var main = column.Require<BindingMap>("main").Require<GameText>(field);
                    main.fontSize = field == "label" ? 37 : 41;
                    if (field == "value") main.margin = new Vector4(0,0,-4,0);
                    column.Require<BindingMap>("score").Require<GameText>(field).fontSize = 30;
                    for (int i=0; i<4; ++i)
                        column.Require<BindingMap>("sub"+i).Require<GameText>(field).fontSize = 28;
                }
                column.Require<BindingMap>("score").GetComponent<LayoutElement>().preferredHeight = 58;
                column.Require<GameText>("set").fontSize = 30;
                var name = column.Require<GameText>("name");
                name.enableAutoSizing = true;
                name.fontSizeMin = 20;
                name.fontSizeMax = 30;
            }
            foreach (string key in new[] { "equip", "unequip", "currentEnhance", "candidateEnhance" })
            {
                var label = Map.Require<GameButton>(key).GetComponentInChildren<GameText>(true);
                bool primary = key == "equip" || key == "unequip";
                label.fontSize = primary ? 32 : 30;
                float lift = primary ? 7 : 4;
                label.margin = new Vector4(0,-lift,0,lift);
            }
            Map.GetComponent<SingleSlotLayout>().Arrange();
        }

        static void HeaderPlate(GameText label, Transform source, string icon, string name)
        {
            var surface = source.GetComponent<Image>();
            var plate = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            plate.transform.SetParent(label.transform.parent,false);
            plate.transform.SetSiblingIndex(label.transform.GetSiblingIndex());
            plate.sprite = surface.sprite;
            plate.type = Image.Type.Sliced;
            plate.color = surface.color;
            plate.pixelsPerUnitMultiplier = surface.pixelsPerUnitMultiplier;
            plate.raycastTarget = false;
            var glyph = Object.Instantiate(source.Find(NodeLabel.Path(icon)).GetComponent<Image>(),plate.transform,false);
            glyph.name = "Symbol";
            glyph.raycastTarget = false;
            glyph.preserveAspect = true;
            label.enableAutoSizing = true;
            label.fontSizeMin = 14;
            label.fontSizeMax = 27;
        }

        public override void Validate()
        {
            _ = Comparison; _ = Popup; _ = Candidates; _ = Row;
            Bindings.Require<Image>("popupPlate");
            foreach (var key in new[] { "back", "equip", "unequip", "change", "popupRemove", "dismiss", "retry",
                "popupEnhance", "currentEnhance", "candidateEnhance" })
                Bindings.Require<GameButton>(key);
            foreach (var key in new[] { "current", "candidate", "popupItem" })
            {
                var item = Bindings.Require<BindingMap>(key);
                item.Require<BindingMap>("card");
                item.Require<BindingMap>("main");
                item.Require<GameText>("description");
                item.Require<BindingMap>("score");
                for (int i = 0; i < 4; i++) item.Require<BindingMap>("sub" + i);
            }
        }
    }
}
