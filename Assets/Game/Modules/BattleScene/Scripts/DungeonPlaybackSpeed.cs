using System;
using System.Collections.Generic;
using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    // Only action presentation consumes this clock. Network/UI/entry clocks stay on wall time.
    internal sealed class DungeonPlaybackSpeed : IDisposable
    {
        bool fast;
        GameButton button;
        Image image;
        Sprite normal,pressed,fastNormal,fastPressed,oldImage;
        SpriteState oldStates;
        Selectable.Transition oldTransition;
        bool oldInteractable,oldRaycast;
        internal int Rate=>fast?2:1;
        internal float ActionDelta(float delta)=>Mathf.Max(0,delta)*Rate;
        internal void Toggle() { fast=!fast;Paint(); }

        // 绑定副本倍速。参数为顶栏按钮和图集字典，返回 void，保留原射线状态供退出还原。
        internal void Bind(GameButton control,IReadOnlyDictionary<string,Sprite> sprites)
        {
            Dispose();
            button=control;image=button.targetGraphic as Image;
            if(!image)throw new ArgumentException("Dungeon speed requires the authored HUD image.");
            normal=sprites["cm_hud_top_btn_speed"];pressed=sprites["cm_hud_top_btn_speed_p"];
            fastNormal=sprites["cm_hud_top_btn_speed2"];fastPressed=sprites["cm_hud_top_btn_speed2_p"];
            oldImage=image.sprite;oldStates=button.spriteState;oldTransition=button.transition;oldInteractable=button.interactable;
            oldRaycast=image.raycastTarget;
            image.raycastTarget=true;
            button.onClick.AddListener(Toggle);Paint();
        }

        internal void SetInteractable(bool value){if(button)button.interactable=value;}
        // 刷新倍速图与按压态。无参数，返回 void，移除前一次选择状态遗留的覆盖图。
        void Paint()
        {
            if(!button)return;
            button.transition=Selectable.Transition.SpriteSwap;image.overrideSprite=null;image.sprite=fast?fastNormal:normal;
            var state=button.spriteState;state.highlightedSprite=state.selectedSprite=state.disabledSprite=image.sprite;state.pressedSprite=fast?fastPressed:pressed;button.spriteState=state;
        }
        // 释放按钮并恢复原输入配置。无参数，返回 void，可重复调用。
        public void Dispose()
        {
            if(!button)return;button.onClick.RemoveListener(Toggle);button.spriteState=oldStates;button.transition=oldTransition;button.interactable=oldInteractable;
            if(image){image.overrideSprite=null;image.sprite=oldImage;image.raycastTarget=oldRaycast;}
            button=null;image=null;
        }
    }
}
