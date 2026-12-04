using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System.Collections.Generic;
using System.IO;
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
        private const string HeroLevelBadgePath=Common+"Prefab/HeroLevelBadge.prefab";
        private const string HeroAvatarPath=Common+"Prefab/HeroAvatar.prefab";

        private static void GenerateHeroAvatarControls()
        {
            var badge=Root("HeroLevelBadge");
            badge.anchorMin=badge.anchorMax=Vector2.one*.5f;
            badge.sizeDelta=new Vector2(30,27);
            var artwork=Area(badge,"AuthoredArtwork",0,0,1,1);
            artwork.anchorMin=artwork.anchorMax=new Vector2(.5f,.5f);
            artwork.sizeDelta=new Vector2(30,27);
            artwork.anchoredPosition=Vector2.zero;
            var scaleLayout=badge.gameObject.AddComponent<AuthoredHeightLayout>();
            var settings=new SerializedObject(scaleLayout);
            settings.FindProperty("content").objectReferenceValue=artwork;
            settings.FindProperty("authoredHeight").floatValue=27;
            settings.ApplyModifiedPropertiesWithoutUndo();
            // mob_icon.csb/n_info: the 24x21 element sits (-.99,+1) from
            // the 30x27 frame. Preserve this source group when a consumer
            // changes the badge rectangle; stretching Images alone left the
            // single GameText at an unrelated fixed size.
            var frame=Picture(artwork,"Frame",null,0,0,1,1);
            var element=Picture(artwork,"Element",null,0,0,1,1);
            element.rectTransform.anchorMin=element.rectTransform.anchorMax=new Vector2(.5f,.5f);
            element.rectTransform.sizeDelta=new Vector2(24,21);
            element.rectTransform.anchoredPosition=new Vector2(-.99f,1);
            frame.enabled=element.enabled=false;
            // The nested source l1/l2 transforms give .55-scale 26x34
            // quads with 7.7 units of pitch, centered (-.04,+1) on the frame.
            // hp_bar.csb's .53/8 layout belongs to the separate battle HUD.
            var value=BitmapNumeralLabel(Text(artwork,"Level value",null,34f*.55f,0,0,1,1,
                Color.white,TextAlignmentOptions.CenterGeoAligned),EnhancementBitmapDigits(),
                (7.7f-16f*.55f)/(34f*.55f*.01f));
            value.rectTransform.anchoredPosition=new Vector2(-.04f,1);
            value.text="01";
            Bind(badge,("frame",frame),("element",element),("value",value));
            Save(badge.gameObject,HeroLevelBadgePath);
            UIViewRegistry.ValidatePrefab<HeroLevelBadge>(Load<GameObject>(HeroLevelBadgePath));
            GenerateHeroAvatar();
        }

        [MenuItem("Tools/游戏主页/生成通用英雄头像")]
        public static void GenerateHeroAvatar()
        {
            // Existing consumers override concrete child/instance IDs. Reparent those objects
            // in place rather than replacing the hierarchy when adding the design group.
            if (AssetDatabase.LoadAssetAtPath<GameObject>(HeroAvatarPath))
            {
                var existing=PrefabUtility.LoadPrefabContents(HeroAvatarPath);
                try
                {
                    ConfigureHeroAvatar((RectTransform)existing.transform,existing.GetComponent<BindingMap>());
                    if (!PrefabUtility.SaveAsPrefabAsset(existing,HeroAvatarPath)) throw new IOException("无法保存 "+HeroAvatarPath);
                }
                finally { PrefabUtility.UnloadPrefabContents(existing); }
            }
            else
            {
                var created=CreateHeroAvatar();
                ConfigureHeroAvatar(created,created.GetComponent<BindingMap>());
                Save(created.gameObject,HeroAvatarPath);
            }
            UIViewRegistry.ValidatePrefab<HeroAvatar>(Load<GameObject>(HeroAvatarPath));
        }

        private static RectTransform CreateHeroAvatar()
        {
            var avatar=Root("HeroAvatar");
            Picture(avatar,"Native face ground",CommonArt("_hero_s_bg_ally"),0,0,0,0,true);
            var face=Picture(avatar,"Hero face",null,0,0,0,0,true);
            Picture(avatar,"Gold frame",CommonArt("_hero_s_frame_ally"),0,0,1,1,true);
            var role=Picture(avatar,"Class",null,0,0,0,0,true);
            var levelObject=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(HeroLevelBadgePath),avatar);
            var level=levelObject.GetComponent<BindingMap>();
            var rail=Area(avatar,"Grade stars",0,0,0,0);
            var keys=new List<(string,Object)> {("face",face),("role",role),("level",level),("stars",rail.gameObject)};
            keys.Add(("gold", Picture(avatar,"Gold star art",CommonArt("HeroRoster/cm_icon_star"),0,0,0,0)));
            keys.Add(("awakened", Picture(avatar,"Awakened star art",CommonArt("HeroRoster/cm_icon_star_j"),0,0,0,0)));
            for(int i=0;i<6;i++)
                keys.Add(("star"+i,Picture(rail,"Star "+i,CommonArt("HeroRoster/cm_icon_star"),0,0,0,0,true)));
            Bind(avatar,keys.ToArray());
            return avatar;
        }

        private static void ConfigureHeroAvatar(RectTransform avatar,BindingMap map)
        {
            map.Validate();
            HeroAvatarRect(avatar,Vector2.one*126,Vector2.zero);
            var artwork=avatar.Find(global::AstralOath.Client.Core.NodeLabel.Path("AvatarArtwork")) as RectTransform;
            if (!artwork) artwork=Area(avatar,"AvatarArtwork",0,0,0,0);
            HeroAvatarRect(artwork,Vector2.one*126,Vector2.zero);
            var children=new List<Transform>();
            foreach(Transform child in avatar) if(child!=artwork) children.Add(child);
            foreach(var child in children) child.SetParent(artwork,false);

            var layout=avatar.GetComponent<AuthoredHeightLayout>();
            if (!layout) layout=avatar.gameObject.AddComponent<AuthoredHeightLayout>();
            var settings=new SerializedObject(layout);
            settings.FindProperty("content").objectReferenceValue=artwork;
            settings.FindProperty("authoredHeight").floatValue=126;
            settings.ApplyModifiedPropertiesWithoutUndo();
            layout.SetLayoutVertical();

            HeroAvatarRect((RectTransform)artwork.Find(global::AstralOath.Client.Core.NodeLabel.Path("Native face ground")),Vector2.one*112.14f,Vector2.zero);
            HeroAvatarRect(map.Require<Image>("face").rectTransform,Vector2.one*112.14f,Vector2.zero);
            HeroAvatarRect(map.Require<Image>("role").rectTransform,Vector2.one*39.69f,new Vector2(-46.431f,40.005f));
            var frame=(RectTransform)artwork.Find(global::AstralOath.Client.Core.NodeLabel.Path("Gold frame"));
            // The frame genuinely fills the concrete126 artwork rectangle.
            frame.anchorMin=Vector2.zero;frame.anchorMax=Vector2.one;frame.offsetMin=frame.offsetMax=Vector2.zero;
            var level=map.Require<BindingMap>("level");
            HeroAvatarRect((RectTransform)level.transform,new Vector2(44.982f,38.052f),new Vector2(44.415f,39.06f));
            level.GetComponent<AuthoredHeightLayout>().SetLayoutVertical();
            RecordInventoryButton(level.gameObject);
            var rail=(RectTransform)map.Require<GameObject>("stars").transform;
            HeroAvatarRect(rail,new Vector2(126,30.87f),new Vector2(0,-48.195f));
            rail.localScale=Vector3.one;
            // mob_icon.csb's original pitch/quad expressed in this126-unit design group.
            const float pitch=16f*.64f/.70f;
            const float width=30f*.90f*.64f/.70f;
            for(int i=0;i<6;i++)
                HeroAvatarRect(map.Require<Image>("star"+i).rectTransform,new Vector2(width,30.87f),new Vector2(-63+width*.5f+i*pitch,0));
            foreach(string key in new[]{"gold","awakened"})
                HeroAvatarRect(map.Require<Image>(key).rectTransform,Vector2.zero,Vector2.zero);
        }

        private static void HeroAvatarRect(RectTransform rect,Vector2 size,Vector2 position)
        {
            rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
            rect.sizeDelta=size;rect.anchoredPosition=position;
        }

        private static RectTransform GradeRow(RectTransform parent, string name, float x, float y, float width, float height)
        {
            var row = Area(parent, name, x, y, width, height);
            for (int i = 0; i < 6; i++)
                Picture(row, "Star " + i, CommonArt("HeroRoster/cm_icon_star"), i * 20f / 130f, 0f, 30f / 130f, 1f, true);
            return row;
        }

        // Bitmap numerals carry the original fill and dark edge in their atlas.
        // Instance spacing preserves source placement without changing font metrics.
        private static GameText BitmapNumeralLabel(GameText label,TMP_FontAsset bitmap,float spacing=0)
        {
            label.font=bitmap;
            label.fontSharedMaterial=bitmap.material;
            label.fontStyle=FontStyles.Normal;
            label.richText=false;
            label.enableAutoSizing=false;
            label.enableWordWrapping=false;
            label.overflowMode=TextOverflowModes.Overflow;
            label.characterSpacing=spacing;
            label.margin=Vector4.zero;
            return label;
        }

        private static BindingMap PlaceLevelBadge(RectTransform parent,float x,float y,float w,float h)
        {
            var go=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(HeroLevelBadgePath),parent);
            Place((RectTransform)go.transform,x,y,w,h);
            RecordInventoryButton(go);
            return go.GetComponent<BindingMap>();
        }

        private static void SetTowerBadgeFrame(BindingMap badge)
        {
            // The arena supplies its frame. The shared control only depends on Common assets.
            var frame=badge.Require<Image>("frame");
            frame.sprite=TowerArt("battle_pvp_hud_bar_bg");
            frame.enabled=true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(frame);
        }
    }
}
