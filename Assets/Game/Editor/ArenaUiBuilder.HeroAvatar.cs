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
        private const string HeroLevelBadgePath=Common+"Prefab/HeroLevelBadge.prefab";
        private const string HeroAvatarPath=Common+"Prefab/HeroAvatar.prefab";

        private static void GenerateHeroAvatarControls()
        {
            var badge=Root("HeroLevelBadge");
            badge.sizeDelta=new Vector2(28,24);
            var frame=Picture(badge,"Frame",null,0,0,1,1);
            var element=Picture(badge,"Element",null,.075f,.075f,.85f,.85f);
            frame.enabled=element.enabled=false;
            // hp_bar.csb places 26x34 digit sprites at 0.53 scale with eight units between their centers.
            var value=BitmapNumeralLabel(Text(badge,"Level value",null,34f*.53f,1f/28f,0,1,1,
                Color.white,TextAlignmentOptions.CenterGeoAligned),EnhancementBitmapDigits(),
                (8f-16f*.53f)/(34f*.53f*.01f));
            value.text="01";
            Bind(badge,("frame",frame),("element",element),("value",value));
            Save(badge.gameObject,HeroLevelBadgePath);
            UIViewRegistry.ValidatePrefab<HeroLevelBadge>(Load<GameObject>(HeroLevelBadgePath));
            GenerateHeroAvatar();
        }

        [MenuItem("Tools/游戏主页/生成通用英雄头像")]
        public static void GenerateHeroAvatar()
        {
            var avatar=Root("HeroAvatar");
            avatar.sizeDelta=new Vector2(126,126);
            Picture(avatar,"Native face ground",CommonArt("_hero_s_bg_ally"),.055f,.055f,.89f,.89f,true);
            var face=Picture(avatar,"Hero face",null,.055f,.055f,.89f,.89f,true);
            Picture(avatar,"Gold frame",CommonArt("_hero_s_frame_ally"),0,0,1,1,true);
            var role=Picture(avatar,"Class",null,-.026f,.025f,.315f,.315f,true);
            var level=PlaceLevelBadge(avatar,.674f,.039f,.357f,.302f);
            var rail=Area(avatar,"Grade stars",0,.76f,1,.245f);
            var keys=new List<(string,Object)> {("face",face),("role",role),("level",level),("stars",rail.gameObject)};
            keys.Add(("gold", Picture(avatar,"Gold star art",CommonArt("HeroRoster/cm_icon_star"),0,0,0,0)));
            keys.Add(("awakened", Picture(avatar,"Awakened star art",CommonArt("HeroRoster/cm_icon_star_j"),0,0,0,0)));
            // mob_icon.csb defines the 16-unit pitch and 30px star against a 126px round frame.
            const float frameWidth = 126f * .70f;
            const float pitch = 16f * .64f / frameWidth;
            const float width = 30f * .90f * .64f / frameWidth;
            for(int i=0;i<6;i++)
                keys.Add(("star"+i,Picture(rail,"Star "+i,CommonArt("HeroRoster/cm_icon_star"),i*pitch,0,width,1,true)));
            Bind(avatar,keys.ToArray());
            Save(avatar.gameObject,HeroAvatarPath);
            UIViewRegistry.ValidatePrefab<HeroAvatar>(Load<GameObject>(HeroAvatarPath));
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
