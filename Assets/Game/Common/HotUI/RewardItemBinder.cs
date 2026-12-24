using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public static class RewardItemBinder
    {
        // 绘制单个奖励。tile 为物品格，art 为品质底图集合，id 为物品标识，icon 为图标，
        // amount 为格式化后的数量，caption 为可选说明，frame 为装备等特殊底图。返回 void，不改变物品数量。
        public static void Show(BindingMap tile,BindingMap art,string id,Sprite icon,string amount,string caption=null,Sprite frame=null)
        {
            tile.Require<Image>("frame").sprite=frame?frame:ItemFrames.Resolve(art,id,icon);
            var image=tile.Require<Image>("icon");
            image.sprite=icon;
            image.enabled=icon;
            tile.Require<GameText>("quantity").text=amount??"";
            tile.Require<GameText>("caption").text=caption??"";
        }
    }
}
