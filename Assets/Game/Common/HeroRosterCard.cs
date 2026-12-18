using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Scripting;

namespace AstralOath.Client.Common
{
    [Preserve]
    public sealed class HeroRosterCard : UIBaseView
    {
        public override string PrefabPath=>"common/hero-roster-card";
        public HeroRosterCard() { }
        public HeroRosterCard(BindingMap row)=>BindTo(row.gameObject);
        public GameButton Button=>Bindings.Require<GameButton>("button");
        public RectTransform Rect=>(RectTransform)Root.transform;

        public static void FitPortrait(Image image)
        {
            if(!image.sprite)return;
            var rect=image.rectTransform;
            float right=rect.anchoredPosition.x+rect.rect.width*(1-rect.pivot.x);
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,image.sprite.rect.width);
            rect.anchoredPosition=new Vector2(right-image.sprite.rect.width*(1-rect.pivot.x),rect.anchoredPosition.y);
        }

        private NotificationBadgeBinder enhancement;

        public void DisplayPower(string name,Sprite portrait,Sprite role,Sprite element,int stars,int combatPower,
            int skillPlus=0,bool favorite=false,bool representative=false)
        {
            Bindings.Require<GameText>("name").text=name;
            var face=Bindings.Require<Image>("portrait");
            Set(face,portrait); FitPortrait(face);
            Set(Bindings.Require<Image>("role"),role);
            var affinity=Bindings.Require<Image>("element");
            Set(affinity,element);
            var number=Mathf.Max(0,combatPower).ToString(System.Globalization.CultureInfo.InvariantCulture);
            float elementX=32+11*Mathf.Min(number.Length,7)+2;
            PlaceLeft(affinity.rectTransform,elementX);
            var star=Bindings.Require<Image>("baseStar").sprite;
            for(int i=0;i<6;i++)
            {
                var image=Bindings.Require<Image>("star"+i);
                PlaceLeft(image.rectTransform,elementX+33+10*i);
                Set(image,i<stars?star:null);
            }
            var bonus=Bindings.Require<BindingMap>("skillPlus");
            (enhancement??=new NotificationBadgeBinder(bonus)).Set(false,skillPlus);
            PlaceLeft((RectTransform)bonus.transform,elementX+33+10*Mathf.Clamp(stars-1,0,5)+24);
            Bindings.Require<Image>("favoritePlate").enabled=Bindings.Require<Image>("favorite").enabled=favorite;
            Bindings.Require<Image>("representative").enabled=representative;
            var power=Bindings.Require<GameText>("power");
            power.text=number;
            power.enabled=true;
            Bindings.Require<GameText>("rosterLevel").enabled=false;
            Bindings.Require<GameText>("speed").enabled=false;
        }
        private static void PlaceLeft(RectTransform rect,float x)
        {
            rect.anchoredPosition=new Vector2(x+rect.rect.width*rect.pivot.x-FocusedRosterScroll.CardSize.x*.5f,
                rect.anchoredPosition.y);
        }
        public void Mark(bool focused,bool inSquad)
        {
            Bindings.Require<Image>("selection").enabled=focused;
            var check=Bindings.Require<Image>("pickedIcon");
            var icon=check.rectTransform;
            icon.anchorMin=icon.anchorMax=icon.pivot=Vector2.one*.5f;
            icon.sizeDelta=new Vector2(28.88f,25.76f);
            icon.anchoredPosition=Bindings.Require<Image>("representative").enabled?new Vector2(117f,-16f):new Vector2(149.815f,21.84f);
            check.gameObject.SetActive(inSquad);
        }

        private static void Set(Image image,Sprite sprite)
        {
            image.sprite=sprite;
            image.enabled=sprite!=null;
        }
    }
}
