using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    // Per-battle client intent preferences. Commands still use the normal authoritative route.
    internal sealed class DungeonAutoSkills : IDisposable
    {
        readonly CanvasGroup surface;
        readonly GameButton[] buttons=new GameButton[4];
        readonly Image[] faces=new Image[4],states=new Image[4];
        readonly UnityAction[] clicks=new UnityAction[4];
        readonly Image[][] slotImages=new Image[4][];
        readonly string[] identities=new string[4];
        readonly HashSet<string> disabled=new HashSet<string>(StringComparer.Ordinal);
        readonly Func<BattleSnapshot> snapshot;
        readonly IReadOnlyDictionary<string,Sprite> sprites;
        readonly DungeonWaveArt art;
        BattleSnapshot rendered;
        readonly RectTransform strip;
        readonly Vector2 resting;
        float slideTime;
        const float SlideSeconds=.18f;

        internal DungeonAutoSkills(BindingMap map,DungeonWaveArt art,Func<BattleSnapshot> snapshot,IReadOnlyDictionary<string,Sprite> sprites)
        {
            this.art=art;this.snapshot=snapshot;this.sprites=sprites;
            if(!art.autoSkillOn||!art.autoSkillOff)throw new InvalidOperationException("Dungeon automatic skills require their original on/off tabs.");
            surface=map.Require<CanvasGroup>("auto");surface.ignoreParentGroups=true;
            strip=(RectTransform)surface.transform;resting=strip.anchoredPosition;
            for(int i=0;i<4;i++)
            {
                int slot=i;buttons[i]=map.Require<GameButton>("autoButton"+i);faces[i]=map.Require<Image>("autoFace"+i);states[i]=map.Require<Image>("autoState"+i);
                slotImages[i]=buttons[i].GetComponentsInChildren<Image>(true);
                clicks[i]=()=>Toggle(slot);
                buttons[i].onClick.AddListener(clicks[i]);
            }
            Refresh(false,false,false);
        }

        void Toggle(int slot)
        {
            var button=buttons[slot];
            string id=identities[slot];
            if(id==null||!surface.blocksRaycasts||!button.isActiveAndEnabled||!button.IsInteractable())return;
            if(!disabled.Add(id))disabled.Remove(id);
            states[slot].sprite=disabled.Contains(id)?art.autoSkillOff:art.autoSkillOn;
        }

        // delta 为界面帧间隔秒数，返回 void。短距离缓出，切换时不挪动其他 HUD。
        internal void Tick(float delta)
        {
            if(slideTime<=0f)return;
            slideTime=Mathf.Max(0f,slideTime-delta);
            float t=slideTime/SlideSeconds;
            strip.anchoredPosition=resting-Vector2.up*(42f*t*t*t);
        }

        // autoBattle、visible、interactable 控制自动意图、可见状态与输入，返回 void。
        internal void Refresh(bool autoBattle,bool visible,bool interactable)
        {
            bool show=autoBattle&&visible;
            bool canToggle=show&&interactable;
            float alpha=show?1f:0f;
            var current=show?snapshot():null;
            // This runs every frame. Rebind the immutable roster only when it or the HUD mode changes.
            if(ReferenceEquals(current,rendered)&&surface.alpha==alpha&&surface.interactable==canToggle&&surface.blocksRaycasts==canToggle)return;
            if(show && rendered==null) { slideTime=SlideSeconds;Tick(0f); }
            else if(!show) { slideTime=0f;strip.anchoredPosition=resting; }
            rendered=current;
            surface.alpha=alpha;
            surface.interactable=surface.blocksRaycasts=canToggle;
            if(!show)
            {
                foreach(var button in buttons)button.interactable=false;
                return;
            }
            var units=current.Units.Where(unit=>unit.Slot.Side==BattleSide.Ally).OrderBy(unit=>unit.Slot.Position).ToArray();
            for(int i=0;i<4;i++)
            {
                var unit=i<units.Length?units[i]:null;identities[i]=unit?.InstanceId;
                foreach(var image in slotImages[i])image.enabled=unit!=null;
                faces[i].sprite=unit!=null&&sprites.TryGetValue(unit.DefinitionId+"_s",out var face)?face:null;
                faces[i].enabled=faces[i].sprite;states[i].enabled=unit!=null;
                states[i].sprite=unit!=null&&disabled.Contains(unit.InstanceId)?art.autoSkillOff:art.autoSkillOn;
                buttons[i].interactable=canToggle&&unit?.IsAlive==true;
            }
        }

        internal BattleAiChoice Choose(BattleAiPolicy ai,BattleSnapshot state)=>Choose(ai,state,disabled);
        internal static BattleAiChoice Choose(BattleAiPolicy ai,BattleSnapshot state,ISet<string> disabled)
        {
            var actor=state.GetUnit(state.CurrentActorId);
            if(actor?.Slot.Side==BattleSide.Ally&&disabled.Contains(actor.InstanceId)&&!ai.IsForcedAction(state))
                return ai.ChooseTarget(state,actor.Form.SkillIds[0]);
            return ai.ChooseAction(state);
        }

        public void Dispose()
        {
            for(int i=0;i<4;i++)if(buttons[i])buttons[i].onClick.RemoveListener(clicks[i]);
            if(strip)strip.anchoredPosition=resting;
            if(surface){surface.alpha=0;surface.interactable=false;surface.blocksRaycasts=false;}disabled.Clear();
        }
    }
}
