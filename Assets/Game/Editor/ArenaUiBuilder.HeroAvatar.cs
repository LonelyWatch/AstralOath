using System.Collections.Generic;
using AstralOath.Client.Common;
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
            const float w=26f*.53f/28f, h=34f*.53f/24f;
            var tens=Picture(badge,"Tens",CommonArt("EnhancementDigits/itxt_num0_b"),11f/28f-w/2,(1-h)/2,w,h,true);
            var ones=Picture(badge,"Units",CommonArt("EnhancementDigits/itxt_num1_b"),19f/28f-w/2,(1-h)/2,w,h,true);
            Bind(badge,("frame",frame),("element",element),("tens",tens),("ones",ones));
            Save(badge.gameObject,HeroLevelBadgePath);
            UIViewRegistry.ValidatePrefab<HeroLevelBadge>(Load<GameObject>(HeroLevelBadgePath));

            var avatar=Root("HeroAvatar");
            avatar.sizeDelta=new Vector2(126,126);
            Picture(avatar,"Native face ground",CommonArt("_hero_s_bg_ally"),.055f,.055f,.89f,.89f,true);
            var face=Picture(avatar,"Hero face",null,.055f,.055f,.89f,.89f,true);
            Picture(avatar,"Gold frame",CommonArt("_hero_s_frame_ally"),0,0,1,1,true);
            var role=Picture(avatar,"Class",null,-.026f,.025f,.315f,.315f,true);
            var level=PlaceLevelBadge(avatar,.674f,.039f,.357f,.302f);
            var rail=Area(avatar,"Grade stars",0,.76f,1,.245f);
            var keys=new List<(string,Object)> {("face",face),("role",role),("level",level),("stars",rail.gameObject)};
            for(int i=0;i<6;i++)
                keys.Add(("star"+i,Picture(rail,"Star "+i,CommonArt("HeroRoster/cm_icon_star"),i*.137f,0,.205f,1,true)));
            Bind(avatar,keys.ToArray());
            Save(avatar.gameObject,HeroAvatarPath);
            UIViewRegistry.ValidatePrefab<HeroAvatar>(Load<GameObject>(HeroAvatarPath));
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
