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
        internal void Show(bool combatVisible,bool topVisible)
        {
            this.combatVisible=combatVisible;
            foreach(var group in combat)group.Cover(!combatVisible);
            skills.Cover(!combatVisible||!skillsVisible);
            top.Cover(!topVisible);
        }
        internal void SetPlayerSkillsVisible(bool visible){skillsVisible=visible;skills.Cover(!combatVisible||!skillsVisible);}
        public void Dispose(){skillsVisible=true;Show(true,true);}

        sealed class Group
        {
            readonly GameObject root;
            readonly CanvasGroup canvas;
            readonly Dictionary<MeshRenderer,bool> meshes=new Dictionary<MeshRenderer,bool>();
            float alpha;
            bool input,raycasts,covered;
            internal Group(GameObject root)
            {
                this.root=root;canvas=root.GetComponent<CanvasGroup>();
                if(!canvas)canvas=root.AddComponent<CanvasGroup>();
                // These groups have the same lifetime as their scene nodes. A presentation
                // restores their state; it never schedules a delayed component destruction.
            }
            internal void Cover(bool value)
            {
                if(value==covered||!root)return;
                covered=value;
                if(value)
                {
                    alpha=canvas.alpha;input=canvas.interactable;raycasts=canvas.blocksRaycasts;
                    canvas.alpha=0;canvas.interactable=false;canvas.blocksRaycasts=false;
                    foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                    {meshes.Add(renderer,renderer.enabled);renderer.enabled=false;}
                }
                else
                {
                    canvas.alpha=alpha;canvas.interactable=input;canvas.blocksRaycasts=raycasts;
                    foreach(var item in meshes)if(item.Key)item.Key.enabled=item.Value;
                    meshes.Clear();
                }
            }
        }
    }
}
