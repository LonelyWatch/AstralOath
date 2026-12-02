using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using UnityEngine;

namespace AstralOath.Client.Home
{
    // Display only. No equipment API, model inference, economic action or mutable selection.
    public sealed class EquipmentReviewBinder
    {
        private const string Prefix="home.gear.review.";
        private readonly EquipmentReview view;
        private readonly BindingScope scope;
        private readonly ILocaleService locale;
        private readonly Action<EquipmentItemCardBinder,EquipmentInventoryItem> bindCard;
        private readonly Func<EquipmentInventoryItem,string> itemName,gradeName,setLabel;
        private readonly Func<EquipmentStatValue,string> statName,statValue;
        private readonly Func<EquipmentInventoryItem,Sprite> setIcon;
        private readonly EquipmentItemCardBinder[] cards=new EquipmentItemCardBinder[3];
        private IReadOnlyList<EquipmentInventoryItem> items=Array.Empty<EquipmentInventoryItem>();

        public EquipmentReviewBinder(EquipmentReview view,BindingScope scope,ILocaleService locale,Action close,
            Action<EquipmentItemCardBinder,EquipmentInventoryItem> bindCard,Func<EquipmentInventoryItem,string> itemName,
            Func<EquipmentInventoryItem,string> gradeName,Func<EquipmentStatValue,string> statName,
            Func<EquipmentStatValue,string> statValue,Func<EquipmentInventoryItem,string> setLabel,
            Func<EquipmentInventoryItem,Sprite> setIcon)
        {
            this.view=view;this.scope=scope;this.locale=locale;this.bindCard=bindCard;
            this.itemName=itemName;this.gradeName=gradeName;this.statName=statName;
            this.statValue=statValue;this.setLabel=setLabel;this.setIcon=setIcon;
            foreach(string key in new[]{"close","dismiss"})view.Map.Require<GameButton>(key).BindBack(scope,()=>{close();return Task.CompletedTask;});
            foreach(string key in new[]{"refresh","skip"})view.Map.Require<GameButton>(key).interactable=false;
            for(int i=0;i<3;i++)
            {
                var column=view.Map.Require<BindingMap>("column"+i);
                cards[i]=new EquipmentItemCardBinder(column.Require<BindingMap>("card"));
                cards[i].Select.interactable=false;
                foreach(string key in new[]{"lock","remove","delete","extract","keep"})column.Require<GameButton>(key).interactable=false;
            }
            locale.TextChanged+=Paint;scope.Add(()=>locale.TextChanged-=Paint);
            Paint();
        }

        public void SetItems(IReadOnlyList<EquipmentInventoryItem> orderedItems)
        {
            items=orderedItems??Array.Empty<EquipmentInventoryItem>();Paint();
        }

        private void Paint()
        {
            if(scope.Token.IsCancellationRequested||!view.Root)return;
            var map=view.Map;
            foreach(string key in new[]{"title","notice","empty"})map.Require<GameText>(key).text=locale.Resolve(Prefix+key);
            foreach(string key in new[]{"close","refresh","skip"})map.Require<GameText>(key+"Label").text=locale.Resolve(Prefix+key);
            int count=Math.Min(3,items.Count);map.Require<GameText>("empty").gameObject.SetActive(count==0);
            for(int i=0;i<3;i++)
            {
                var column=map.Require<BindingMap>("column"+i);column.gameObject.SetActive(i<count);
                if(i>=count)continue;
                var item=items[i];bindCard(cards[i],item);
                column.Require<GameText>("name").text=itemName(item);
                var grade=column.Require<GameText>("grade");grade.text=gradeName(item);
                grade.color=item.grade switch
                {"good"=>new Color32(121,203,104,255),"rare"=>new Color32(116,181,243,255),
                 "heroic"=>new Color32(218,122,234,255),"epic"=>new Color32(238,87,62,255),_=>new Color32(200,193,180,255)};
                column.Require<GameText>("set").text=setLabel(item);
                var icon=column.Require<UnityEngine.UI.Image>("setIcon");icon.sprite=setIcon(item);icon.enabled=icon.sprite;
                Row(column.Require<BindingMap>("main"),item.mainStat);
                for(int s=0;s<4;s++)Row(column.Require<BindingMap>("sub"+s),item.substats!=null&&s<item.substats.Length?item.substats[s]:null);
                string score=item.mainStat!=null&&item.substats!=null?
                    EquipmentScoreCalculator.Calculate(item.ToPiece()).ToString(CultureInfo.InvariantCulture):locale.Resolve(Prefix+"unavailable");
                new EquipmentStatRowBinder(column.Require<BindingMap>("score")).Set(locale.Resolve("home.hero_inventory.sort_equipment_score"),score);
                foreach(string key in new[]{"remove","keep"})column.Require<GameText>(key+"Label").text=locale.Resolve(Prefix+key);
            }
        }
        private void Row(BindingMap row,EquipmentStatValue value)
        {
            row.gameObject.SetActive(value!=null);
            if(value!=null)new EquipmentStatRowBinder(row).Set(statName(value),statValue(value));
        }
    }
}
