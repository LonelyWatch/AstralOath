using System;
using System.Collections.Generic;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.BattleScene
{
    // Keep scene controls enabled while a modal covers them: disabling their parents
    // would invoke GameButton.OnDisable and discard their current scoped bindings.
    internal sealed class DungeonHudCover : IDisposable
    {
        readonly Group[] combat;
        readonly Group top;
        bool showingEntry,previousIgnore,previousRaycasts;
        readonly Group skills;
        bool combatVisible=true,skillsVisible=true;
        internal DungeonHudCover(BindingMap hud)
        {
            Group Find(string name)
            {
                var node=hud.transform.Find(NodeLabel.Path(name));
                if(!node)throw new InvalidOperationException("Missing dungeon HUD owner: "+name);
                return new Group(node.gameObject);
            }
            combat=new[]{Find("Active Unit"),Find("Combat Readiness"),Find("Unit Status"),Find("Soul Gauge")};
            skills=Find("Skills");
            top=Find("Top Bar");
        }
        internal void Show(bool combatVisible,bool topVisible,bool outcome=false)
        {
            this.combatVisible=combatVisible;
            foreach(var group in combat)group.Cover(!combatVisible);
            skills.Cover(!combatVisible||!skillsVisible);
            top.Cover(!topVisible, outcome && topVisible);
        }
        internal void SetPlayerSkillsVisible(bool visible){skillsVisible=visible;skills.Cover(!combatVisible||!skillsVisible);}
        // The dungeon run displays the strip over the otherwise invisible combat HUD.
        // Bypass only the parent fade, keeping the entry input gate closed.
        internal void ShowEntryTop(bool visible)
        {
            var strip=top.Canvas;
            if(!strip||visible==showingEntry)return;
            showingEntry=visible;
            if(visible)
            {
                previousIgnore=strip.ignoreParentGroups;
                previousRaycasts=strip.blocksRaycasts;
                strip.ignoreParentGroups=true;
                strip.blocksRaycasts=false;
            }
            else
            {
                strip.ignoreParentGroups=previousIgnore;
                strip.blocksRaycasts=previousRaycasts;
            }
        }
        public void Dispose(){ShowEntryTop(false);skillsVisible=true;Show(true,true);}

        sealed class Group
        {
            readonly GameObject root;
            readonly CanvasGroup canvas;
            internal CanvasGroup Canvas=>canvas;
            readonly Dictionary<MeshRenderer,bool> meshes=new Dictionary<MeshRenderer,bool>();
            float alpha;
            bool input,raycasts,covered,dimmed;
            internal Group(GameObject root)
            {
                this.root=root;canvas=root.GetComponent<CanvasGroup>();
                if(!canvas)canvas=root.AddComponent<CanvasGroup>();
                // These groups have the same lifetime as their scene nodes. A presentation
                // restores their state; it never schedules a delayed component destruction.
            }
            internal void Cover(bool value,bool dim=false)
            {
                if(!root || value==covered && dim==dimmed)return;
                // The inactive top strip peaks near 60/255 in the same CLEAR
                // frame where white actor highlights reach 110/255.
                if(!covered && !dimmed)alpha=canvas.alpha;
                float dimScale=QualitySettings.activeColorSpace==ColorSpace.Linear ? .22f : .38f;
                canvas.alpha=value ? 0 : dim ? alpha*dimScale : alpha;
                dimmed=dim;
                if(value==covered)return;
                covered=value;
                if(value)
                {
                    input=canvas.interactable;raycasts=canvas.blocksRaycasts;
                    canvas.interactable=false;canvas.blocksRaycasts=false;
                    foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                    {meshes.Add(renderer,renderer.enabled);renderer.enabled=false;}
                }
                else
                {
                    canvas.interactable=input;canvas.blocksRaycasts=raycasts;
                    foreach(var item in meshes)if(item.Key)item.Key.enabled=item.Value;
                    meshes.Clear();
                }
            }
        }
    }
}
