using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Editor
{
    internal static class ShopGlowAuthor
    {
        internal static void Configure(BindingMap map)
        {
            var parent=map.Require<Image>("icon").rectTransform;
            var root=parent.Find("ProductLight") as RectTransform;
            if(!root)
            {
                root=QuantityUiBuilder.Box(parent,"ProductLight",Vector2.zero,Vector2.zero);
                root.anchorMin=Vector2.zero;
                root.anchorMax=Vector2.one;
                var star=QuantityUiBuilder.Load<Sprite>("Assets/Game/Common/Res/SingleItemReward/ZodiacStar.png");
                var mote=QuantityUiBuilder.Load<Sprite>("Assets/Game/Modules/Mail/Res/Textures/Senders/FxPati03.png");
                for(int i=0;i<10;i++)
                {
                    var node=QuantityUiBuilder.Box(root,"Light"+i,Vector2.zero,Vector2.zero);
                    var spark=node.gameObject.AddComponent<Image>();
                    spark.sprite=i<2?star:mote;
                    spark.color=i<2?new Color32(255,230,192,255):new Color32(166,212,255,255);
                    spark.raycastTarget=false;
                    spark.maskable=true;
                }
                root.gameObject.SetActive(false);
            }
            ShopUiAuthor.Add(map,"productLight",root);
        }
    }
}
