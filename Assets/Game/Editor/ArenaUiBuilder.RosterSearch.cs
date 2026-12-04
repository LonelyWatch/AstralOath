using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System.Collections.Generic;
using AstralOath.Client.Common;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        private const string HeroSearchPath=Home+"Res/Prefab/HeroSearchPanel.prefab";

        private static BindingMap NestedHeroSearch(RectTransform parent,bool formation)
        {
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(HeroSearchPath)) Save(BuildHeroSearch(),HeroSearchPath);
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(HeroSearchPath),parent);
            var map=instance.GetComponent<BindingMap>();
            if(formation)
            {
                var layout=map.GetComponent<SearchPanelLayout>();
                if(!layout)throw new System.InvalidOperationException("Generate the shared search layout before its formation consumer.");
                layout.SetFormation(true);
                PrefabUtility.RecordPrefabInstancePropertyModifications(layout);
            }
            instance.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            return map;
        }

        private static GameObject BuildHeroSearch()
        {
            var overlay=Root("HeroSearchPanel");
            var dismiss=Button(Area(overlay,"Outside",0,0,1,1),null,Color.clear);
            dismiss.transition=Selectable.Transition.None;
            var search=Area(overlay,"Panel",.617f,.161f,.30f,.55f);
            var frame=Area(search,"Native frame",0,0,1,1);
            frame.offsetMin=-Vector2.one*32f*HomeDesignScale;
            frame.offsetMax=Vector2.one*32f*HomeDesignScale;
            Paint(frame,RosterArt("SourceSearch/_box_black_gold"),Color.white,true,true).pixelsPerUnitMultiplier=1f/HomeDesignScale;
            var popup=new List<(string,Object)> {("panel",search),("dismiss",dismiss)};
            var input = BuildRosterSearch(search, out var hint);
            var inputPlate = input.GetComponent<Image>();
            inputPlate.sprite = RosterArt("SourceSearch/_btn_white");
            inputPlate.type = Image.Type.Sliced;
            inputPlate.pixelsPerUnitMultiplier = 1f / HomeDesignScale;
            input.textComponent.color = new Color32(30,27,24,255);
            hint.color = new Color32(84,81,77,255);
            hint.text = labels[InventoryPrefix+"roster_search_input_hint"];
            input.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Search icon")).gameObject.SetActive(false);
            Place(input.textViewport,.045f,.03f,.80f,.94f);
            hint.alignment = TextAlignmentOptions.MidlineLeft;
            Place((RectTransform)input.transform, .035f, .04f, .66f, .145f);
            var clear = Button(Area(search, "Clear search", .603f, .04f, .085f, .145f), null, Color.clear);
            Picture((RectTransform)clear.transform, "Clear", Art("cm_icon_etcclose"), .20f, .2f, .60f, .60f, true)
                .color = new Color32(67,55,47,255);
            popup.Add(("clear", clear));
            var submit = Action(search,"submit",InventoryPrefix+"roster_search",22,.715f,.04f,.25f,.145f,
                out _,CommonArt("_btn_green"),Color.white);
            popup.Add(("submit",submit));
            Paint(Area(search,"History divider",.035f,.205f,.93f,.008f),Art("_bar_2"),new Color32(255,255,255,45),sliced:true);
            Text(search,"Recent searches",InventoryPrefix+"roster_recent_searches",19,.045f,.22f,.79f,.08f,RosterMuted);
            Text(search,"Empty search history",InventoryPrefix+"roster_empty_history",19,
                .06f,.55f,.88f,.15f,RosterMuted,TextAlignmentOptions.Center);
            popup.Add(("input",input));
            popup.Add(("hint",hint));
            Bind(overlay,popup.ToArray());
            SearchAnchorAuthor.ConfigureNew(overlay.GetComponent<BindingMap>());
            return overlay.gameObject;
        }
    }
}
