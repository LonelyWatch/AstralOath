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
        bool canToggle;

        internal DungeonAutoSkills(BindingMap map,DungeonWaveArt art,Func<BattleSnapshot> snapshot,IReadOnlyDictionary<string,Sprite> sprites)
        {
            this.art=art;this.snapshot=snapshot;this.sprites=sprites;
            if(!art.autoSkillOn||!art.autoSkillOff)throw new InvalidOperationException("Dungeon automatic skills require their original on/off tabs.");
            surface=map.Require<CanvasGroup>("auto");surface.ignoreParentGroups=true;
            for(int i=0;i<4;i++)
            {
                int slot=i;buttons[i]=map.Require<GameButton>("autoButton"+i);faces[i]=map.Require<Image>("autoFace"+i);states[i]=map.Require<Image>("autoState"+i);
                slotImages[i]=buttons[i].GetComponentsInChildren<Image>(true);
                clicks[i]=()=>{if(canToggle&&identities[slot]!=null){if(!disabled.Add(identities[slot]))disabled.Remove(identities[slot]);Refresh(surface.alpha>0,canToggle);}};
                buttons[i].onClick.AddListener(clicks[i]);
            }
            Refresh(false,false);
        }

        internal void Refresh(bool visible,bool interactable)
        {
            canToggle=interactable;surface.alpha=visible?1:0;surface.interactable=visible&&interactable;surface.blocksRaycasts=visible&&interactable;
            var units=snapshot().Units.Where(unit=>unit.Slot.Side==BattleSide.Ally).OrderBy(unit=>unit.Slot.Position).ToArray();
            for(int i=0;i<4;i++)
            {
                var unit=i<units.Length?units[i]:null;identities[i]=unit?.InstanceId;
                foreach(var image in slotImages[i])image.enabled=unit!=null;
                faces[i].sprite=unit!=null&&sprites.TryGetValue(unit.DefinitionId+"_s",out var face)?face:null;
                faces[i].enabled=faces[i].sprite;states[i].enabled=unit!=null;
                states[i].sprite=unit!=null&&disabled.Contains(unit.InstanceId)?art.autoSkillOff:art.autoSkillOn;
                buttons[i].interactable=visible&&interactable&&unit?.IsAlive==true;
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
            if(surface){surface.alpha=0;surface.interactable=false;surface.blocksRaycasts=false;}disabled.Clear();
        }
    }
}
