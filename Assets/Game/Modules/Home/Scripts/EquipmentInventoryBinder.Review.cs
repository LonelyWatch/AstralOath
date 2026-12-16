using System;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Home
{
    internal sealed partial class EquipmentInventoryBinder
    {
        private EquipmentInventoryItem[] reviewItems=Array.Empty<EquipmentInventoryItem>();

        private void BindEquipmentReview(BindingScope scope)
        {
            bagPane.Require<GameButton>("review").BindBack(scope,()=>{OpenEquipmentReview();return Task.CompletedTask;});
            bagPane.Require<GameButton>("cleanup").BindBack(scope,()=>{OpenEquipmentReview();return Task.CompletedTask;});
        }
        private void OpenEquipmentReview()
        {
            if(busy||snapshot==null||loadFailed||enhancementLifetime.IsCancellationRequested)return;
            enhancementWindows.ShowOverlay("equipment-review",opening=>
            {
                var view=new EquipmentReview(page.Require<BindingMap>("gearReview"));
                view.Root.transform.SetAsLastSibling();
                var binder=new EquipmentReviewBinder(view,opening,locale,()=>CloseEquipmentReview(),BindSlotArt,
                    ItemName,row=>L(row.grade)+L(row.slot),row=>L(row.kind),StatValue,
                    row=>SetProgress(row,true),SetArt);
                binder.SetItems(reviewItems);
                view.OpenScoped(panels,opening);
            });
        }
        private bool CloseEquipmentReview()
        {
            if(enhancementWindows==null||!enhancementWindows.IsOverlayOpen("equipment-review"))return false;
            enhancementWindows.CloseOverlay("equipment-review");return true;
        }
        private void SetEquipmentReviewItems(EquipmentInventoryItem[] visible)
        {
            reviewItems=visible;
            bagPane.Require<GameButton>("review").interactable=!busy&&snapshot!=null&&!loadFailed;
            bagPane.Require<GameButton>("cleanup").interactable=!busy&&snapshot!=null&&!loadFailed;
        }
    }
}
