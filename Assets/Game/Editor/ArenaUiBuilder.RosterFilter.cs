using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        public static void GenerateRosterFilterViews()
        {
            GenerateTowerOpponentViews();
            BuildHomeHeroArt();
            NameAssetDb.SaveAssets();
        }

        [Serializable] private sealed class FilterStatusManifest { public FilterStatusMapping[] statuses; }
        [Serializable] private sealed class FilterStatusMapping { public string kind, group, asset; }
        [Serializable] private sealed class FilterChoiceFile { public RosterFilterChoice[] choices; }
        [Serializable] private sealed class RosterFilterChoice { public string id,group,key,icon,labelKey; public int order; }

        private static RosterFilterChoice[] RosterFilterChoices() => JsonUtility.FromJson<FilterChoiceFile>(
            global::AstralOath.Editor.NameFiles.ReadAllText(Arena+"Configs/FilterChoices.json")).choices;

        private static Material RosterFilterDisabled()
        {
            const string path=Arena+"Res/Materials/FilterDisabled.mat";
            var material=NameAssetDb.LoadAssetAtPath<Material>(path);
            if(!material)
            {
                if(!NameAssetDb.IsValidFolder(Arena+"Res/Materials"))NameAssetDb.CreateFolder(Arena+"Res","Materials");
                material=new Material(Load<Shader>("Assets/Game/Modules/Arena/Resources/DraftPortrait.shader"));
                NameAssetDb.CreateAsset(material,path);
            }
            // Existing UI shader supports straight-alpha input, stencil/RectMask and desaturation.
            // No world status texture or material is edited.
            material.EnableKeyword("SOURCE_GAMMA_RAMPS");material.SetFloat("_StraightInput",1);
            material.SetFloat("_Desaturation",1);material.SetFloat("_WhiteFlash",0);
            material.SetFloat("_SoftEffectEdges",0);material.SetFloat("_BlendCardLight",0);material.SetFloat("_PreserveBanLight",1);
            material.SetVector("_RightFade",new Vector4(1,2,0,0));material.SetVector("_RampGeometry",new Vector4(0,0,1,0));
            material.SetVector("_FirstRampInk",Vector4.zero);material.SetVector("_SecondRampInk",Vector4.zero);
            UnityEditor.EditorUtility.SetDirty(material);return material;
        }

        private static void RosterEffectAvailability(BindingMap choice,bool supported)
        {
            choice.Require<GameButton>("button").interactable=supported;
            if(supported)return;
            choice.Require<GameText>("label").color=FilterMuted;
            var icon=choice.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Filter choice icon"));
            if(icon)
            {
                var image=icon.GetComponent<Image>();image.material=RosterFilterDisabled();image.color=new Color(1,1,1,.55f);
            }
        }

        private static Dictionary<string,Sprite> RosterStatusIcons()
        {
            var profile=Load<BattleUnitPresentationProfile>("Assets/Game/Modules/BattleScene/Res/Configs/UnitPresentation.asset");
            var glyphs=profile.StatusGlyphs.Where(sprite=>sprite).ToDictionary(sprite=>SourceAssetKey.Of(sprite)+".png",StringComparer.Ordinal);
            return JsonUtility.FromJson<FilterStatusManifest>(profile.StatusManifest.text).statuses
                .ToDictionary(row=>"status_"+row.kind,row=>glyphs[row.asset],StringComparer.Ordinal);
        }

        private static readonly (string Key,string Source,string Asset)[] FilterSets =
        {
            ("attack","att","SetAttack"),("defense","def","SetDefense"),("health","max_hp","SetHealth"),
            ("speed","speed",null),("critical","cri",null),("destruction","cri_dmg","SetDestruction"),
            ("hit","acc","SetHit"),("resistance","res","SetResistance"),("lifesteal","vampire","SetLifesteal"),
            ("counter","counter","SetCounter"),("unity","coop","SetUnity"),("immunity","immune","SetImmunity"),
            ("rage","rage","SetRage"),("penetration","penetrate","SetPenetration"),("revenge","revenge","SetRevenge"),
            ("injury","scar","SetInjury"),("protection","shield","SetProtection"),("torrent","torrent","SetTorrent"),
            ("riposte","riposte","SetRiposte"),("revenant","revenant","SetRevenant")
        };

        private static Sprite RosterSetFrame()
        {
            // sorting_filter_equip_set(_renewal).csb: ImageView cap (44,44,24,24), source 116x116.
            // Cocos top-left Y becomes Unity's bottom=48/top=44. Keep the global 40px import unchanged.
            const string path=Arena+"Res/Textures/RosterSetFrame.asset";
            var source=CommonArt("_box_black_white");
            var pivot=new Vector2(source.pivot.x/source.rect.width,source.pivot.y/source.rect.height);
            var frame=Sprite.Create(source.texture,source.rect,pivot,source.pixelsPerUnit,0,SpriteMeshType.FullRect,new Vector4(44,48,48,44));
            frame.name="RosterSetFrame";
            var existing=NameAssetDb.LoadAssetAtPath<Sprite>(path);
            if(!existing){NameAssetDb.CreateAsset(frame,path);return frame;}
            UnityEditor.EditorUtility.CopySerialized(frame,existing);Object.DestroyImmediate(frame);
            UnityEditor.EditorUtility.SetDirty(existing);return existing;
        }

        private static RectTransform BuildRosterSetChoices(RectTransform panel,List<(string,Object)> controls)
        {
            var root=Area(panel,"Select equipment sets",.318f,.008f,.545f,1.225f);
            // The PNG's asymmetric outer shadow is outside its visible white rule. Keep content bounds
            // aligned with the visible native window, and give the original shadow its own outset.
            var low=new Vector2(32,37)*HomeDesignScale;var high=new Vector2(36,31)*HomeDesignScale;
            root.offsetMin-=low;root.offsetMax+=high;
            var frame=Paint(root,RosterSetFrame(),Color.white,true,true);
            frame.pixelsPerUnitMultiplier=2f/3f;
            var contents=Area(root,"Set contents",0,0,1,1);
            contents.offsetMin=low;contents.offsetMax=-high;
            var all=Button(Area(contents,"Set all",.012f,.025f,.976f,.085f),null,Color.clear);
            all.transition=Selectable.Transition.None;
            var allRect=(RectTransform)all.transform;
            var allSelected=Picture(allRect,"Set all selected",Art("_btn_small_white"),0,0,1,1);
            allSelected.type=Image.Type.Sliced;allSelected.color=new Color32(31,70,26,255);
            controls.Add(("setAllSelected",allSelected));
            Picture(allRect,"All checkbox",CommonArt("cm_checkbg"),.022f,.14f,.053f,.72f,true);
            var allCheck=Picture(allRect,"All checkmark",CommonArt("cm_checkicon2"),.022f,.14f,.053f,.72f,true);
            Picture(allRect,"All symbol",Art("icon_menu_all"),.067f,.025f,.070f,.95f,true);
            FilterText(allRect,"All label","set.all",27,.14f,0,.84f,1,Color.white);
            controls.Add(("set.all",all));controls.Add(("setCheck.all",allCheck));
            var list=Scroll(contents,"Equipment set choices",.025f,.118f,.95f,.88f);
            var column=list.content.GetComponent<VerticalLayoutGroup>();
            column.spacing=8;column.childControlWidth=column.childForceExpandWidth=true;
            column.childControlHeight=true;column.childForceExpandHeight=false;
            RectTransform line=null;
            for(int index=0;index<FilterSets.Length;index++)
            {
                var set=FilterSets[index];
                if(index%2==0)
                {
                    line=Area(list.content,"Set row "+(index/2),0,0,0,0);
                    line.gameObject.AddComponent<LayoutElement>().preferredHeight=72;
                    var pair=line.gameObject.AddComponent<HorizontalLayoutGroup>();pair.spacing=10;
                    pair.childControlWidth=pair.childControlHeight=true;
                    pair.childForceExpandWidth=pair.childForceExpandHeight=true;
                }
                var row=Area(line,"Set "+set.Key,0,0,0,0);
                row.gameObject.AddComponent<LayoutElement>().flexibleWidth=1;
                var button=Button(row,null,Color.clear);
                button.transition=Selectable.Transition.None;
                bool supported=set.Key is "speed" or "critical";
                button.interactable=supported;
                Picture(row,"Set checkbox",CommonArt("cm_checkbg"),.022f,.17f,.105f,.66f,true);
                var check=Picture(row,"Set selected",CommonArt("cm_checkicon2"),.022f,.17f,.105f,.66f,true);
                check.enabled=false;
                var sprite=set.Asset==null?InventoryArt("Equipment/icon_set_"+set.Source):FilterSprite(set.Asset);
                var icon=Picture(row,"Set icon",sprite,.125f,.17f,.12f,.66f,true);
                var ink=supported?Color.white:FilterMuted;
                icon.color=ink;
                Text(row,"Set name",FilterLabelPrefix+"set."+set.Key,28,.26f,0,.72f,1,ink,TextAlignmentOptions.MidlineLeft);
                controls.Add(("set."+set.Key,button));controls.Add(("setCheck."+set.Key,check));
            }
            return root;
        }

        private static Image RosterPopupFrame(RectTransform root,string name)
        {
            // Original sorting_filter_stat_list and sorting_filter_unit_add use the same native cap.
            // Keep this child separate: the two potion instances hide it and reuse the sort controls inline.
            var rect=Area(root,name,0,0,1,1);
            rect.offsetMin=-new Vector2(32,37)*HomeDesignScale;
            rect.offsetMax=new Vector2(36,31)*HomeDesignScale;
            var image=Paint(rect,RosterSetFrame(),Color.white,true,true);
            image.pixelsPerUnitMultiplier=2f/3f;
            return image;
        }

        private static void BuildRosterEffectChoice(RectTransform parent,string key,string name,Sprite icon,bool general)
        {
            var row=Area(parent,key,0,0,0,0);var button=Button(row,null,Color.clear);
            button.transition=Selectable.Transition.None;
            var selected=Picture(row,"Selected filter state",Art("_btn_small_white"),0,0,1,1);
            selected.type=Image.Type.Sliced;selected.color=new Color32(31,70,26,255);selected.enabled=false;
            float x=general ? .008f : .17f,w=general ? .13f : .27f;
            Picture(row,"Effect checkbox",CommonArt("cm_checkbg"),x,.20f,w,.60f,true);
            var check=Picture(row,"Effect checkmark",CommonArt("cm_checkicon2"),x,.20f,w,.60f,true);
            check.enabled=false;
            if(icon)Picture(row,"Filter choice icon",icon,.55f,.20f,.32f,.60f,true);
            var label=Text(row,"Filter option",null,23,general ? .175f : 0,0,general ? .81f : 1,1,
                alignment:TextAlignmentOptions.MidlineLeft);
            label.text=name??"";label.gameObject.SetActive(general||!icon);
            Bind(row,("button",button),("on",selected),("label",label),("check",check));
            if(key=="all")row.gameObject.SetActive(false);
        }
    }
}
