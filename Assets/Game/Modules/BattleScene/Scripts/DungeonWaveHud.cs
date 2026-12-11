using System;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    internal sealed class DungeonWaveHud : IDisposable
    {
        readonly GameObject root,plate;
        readonly bool plateVisible;
        readonly GameText counter;
        readonly Vector2 anchorMin,anchorMax,position,size;
        readonly float fontSize;
        readonly TextAlignmentOptions alignment;
        internal DungeonWaveHud(BindingMap hud,DungeonWaveArt art)
        {
            var parent=(RectTransform)hud.transform.Find(NodeLabel.Path("Top Bar"));
            if(!parent||!art.topBackdrop||!art.waveSwords||!art.lootIcon)throw new InvalidOperationException("Dungeon wave counters require their original HUD artwork.");
            counter=hud.Require<GameText>("wave");var rect=counter.rectTransform;
            anchorMin=rect.anchorMin;anchorMax=rect.anchorMax;position=rect.anchoredPosition;size=rect.sizeDelta;
            fontSize=counter.fontSize;alignment=counter.alignment;
            plate=parent.Find(NodeLabel.Path("Wave Plate"))?.gameObject;
            if(plate){plateVisible=plate.activeSelf;plate.SetActive(false);}
            root=new GameObject("DungeonWaveHud",typeof(RectTransform));root.transform.SetParent(parent,false);root.transform.SetAsFirstSibling();
            var owner=(RectTransform)root.transform;owner.anchorMin=owner.anchorMax=owner.pivot=Vector2.one*.5f;owner.sizeDelta=new Vector2(1920,1080);owner.anchoredPosition=Vector2.zero;
            Image Image(string name,Sprite sprite,Vector2 at,Vector2 bounds)
            {var image=Rect(owner,name,at,bounds).gameObject.AddComponent<Image>();image.sprite=sprite;image.raycastTarget=false;return image;}
            Image("CounterBackdrop",art.topBackdrop,new Vector2(-800,507),new Vector2(380,70));
            Image("WaveSwords",art.waveSwords,new Vector2(-737,511),new Vector2(42,42));
            Image("LootIcon",art.lootIcon,new Vector2(-896,511),new Vector2(44,49));
            var count=Rect(owner,"LootCount",new Vector2(-851,509),new Vector2(60,45)).gameObject.AddComponent<GameText>();
            count.font=counter.font;count.fontSharedMaterial=counter.fontSharedMaterial;count.fontSize=32;count.color=Color.white;count.raycastTarget=false;count.alignment=TextAlignmentOptions.Center;
            // This project awards only the terminal receipt. It has no fabricated intermediate drops.
            count.text="0";
            rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.anchoredPosition=new Vector2(-687,509);rect.sizeDelta=new Vector2(92,45);
            counter.fontSize=34;counter.alignment=TextAlignmentOptions.Center;
        }
        static RectTransform Rect(Transform parent,string id,Vector2 position,Vector2 size)
        {var rect=new GameObject(id,typeof(RectTransform)).GetComponent<RectTransform>();rect.SetParent(parent,false);rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;rect.anchoredPosition=position;rect.sizeDelta=size;return rect;}
        public void Dispose()
        {
            if(counter){var rect=counter.rectTransform;rect.anchorMin=anchorMin;rect.anchorMax=anchorMax;rect.anchoredPosition=position;rect.sizeDelta=size;counter.fontSize=fontSize;counter.alignment=alignment;}
            if(plate)plate.SetActive(plateVisible);
            if(root){root.SetActive(false);UnityEngine.Object.Destroy(root);}
        }
    }
}
