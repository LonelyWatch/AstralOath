using System;
using System.Collections.Generic;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class RosterPanelLayout:LayoutGroup,ILayoutSelfController
    {
        public enum PanelProfile { Default,Promotion,Awakening }
        [SerializeField] private BindingMap bindings;
        [SerializeField] private PanelProfile profile;
        [SerializeField] private bool formation;
        private bool applying;
        private static readonly string[] Traits={"element","class","rarity"};
        private static readonly string[] Sorts={"stars","level","name","bond","imprint","acquired"};
        private static readonly string[] Abilities={"attack","defense","health","speed","critChance","critDamage","effectiveness","resistance"};
        private static readonly string[] Checks={"hideMax","onlyLocked","hideBond15","sameGroup"};

        public void Configure(BindingMap value,PanelProfile kind)
        {
            if(!value||value.Require<RectTransform>("panel")!=rectTransform||transform.parent!=value.transform)
                throw new InvalidOperationException("Roster slot layout requires its actual filter panel and root bindings.");
            bindings=value;profile=kind;
            OwnedRects();RemainingRects();BoundaryRects();ApplyLayout();SetDirty();
        }
        public void SetFormation(bool value){formation=value;ApplyLayout();SetDirty();}

        // Only existing outer roles are owned here. The previously verified graphic
        // interiors, popup bounds and text-following power caption remain independent.
        public RectTransform[] OwnedRects()
        {
            if(!bindings)throw new InvalidOperationException("Roster slot bindings are missing.");
            var result=new List<RectTransform>();
            for(int group=0;group<Traits.Length;group++)
            {
                var map=bindings.Require<BindingMap>(Traits[group]);var root=(RectTransform)map.transform;
                var options=map.Require<RectTransform>("options");
                if(options.parent!=root||options.childCount!=(group==1?7:6))
                    throw new InvalidOperationException("Roster trait slots changed.");
                result.Add(root);result.Add(Heading(root,"Heading shade"));result.Add(Heading(root,"Filter group heading"));result.Add(options);
                for(int slot=0;slot<options.childCount;slot++)
                {
                    var choice=options.GetChild(slot).GetComponent<BindingMap>();
                    if(!choice||choice.Require<GameButton>("button").transform!=choice.transform)
                        throw new InvalidOperationException("Roster trait slot binding changed.");
                    result.Add((RectTransform)choice.transform);
                }
            }
            foreach(string slot in Sorts)result.Add((RectTransform)bindings.Require<GameButton>("sort_"+SortKey(slot)).transform);
            result.Add((RectTransform)bindings.Require<GameButton>("showAbility").transform);
            result.Add((RectTransform)bindings.Require<GameButton>("sort_power").transform);
            if(result.Count!=39||new HashSet<RectTransform>(result).Count!=39)
                throw new InvalidOperationException("Roster static slot ownership must contain exactly39 unique roles.");
            return result.ToArray();
        }

        // Separate selector keeps the original39 authoring transaction closed. These
        // eight ability slots and45 Main roles are the next fixed ownership boundary.
        public RectTransform[] RemainingRects()
        {
            var result=new List<RectTransform>();result.AddRange(MainHeadings());
            var unavailable=(RectTransform)bindings.Require<GameObject>("draft.sets").transform;
            result.Add(Role(unavailable,"Equipment availability"));result.Add(Role(unavailable,"Equipment filter disabled"));
            result.Add((RectTransform)bindings.Require<GameButton>("chooseSet").transform);
            result.Add(bindings.Require<Image>("setBadge").rectTransform);result.Add(bindings.Require<GameText>("setCaption").rectTransform);
            foreach(string key in new[]{"resetSet","resetEffects"})
            {var row=(RectTransform)bindings.Require<GameButton>(key).transform;result.Add(row);result.Add(Role(row,"Reset graphic"));}
            foreach(string group in new[]{"enhance","weaken","general"})
            {
                result.Add((RectTransform)bindings.Require<GameButton>("show_"+group).transform);
                result.Add(bindings.Require<Image>("effectBadge_"+group).rectTransform);
                result.Add(bindings.Require<GameText>("count_"+group).rectTransform);result.Add(bindings.Require<GameText>("effectName_"+group).rectTransform);
            }
            foreach(string key in Checks)
            {
                var row=(RectTransform)bindings.Require<GameButton>(key).transform;result.Add(row);
                foreach(string name in new[]{"Checkbox","Checkbox label","Checkmark"})result.Add(Role(row,name));
            }
            result.Add((RectTransform)bindings.Require<GameButton>("compact").transform);
            result.Add(Role(rectTransform,"Options divider"));result.Add(Role(rectTransform,"Sort column divider"));
            result.Add(bindings.Require<GameText>("abilityCaption").rectTransform);
            var ability=bindings.Require<GameObject>("abilityList").transform;
            foreach(string key in Abilities)
            {
                var row=(RectTransform)bindings.Require<GameButton>("sort_"+key).transform;
                if(row.parent!=ability)throw new InvalidOperationException("Ability slot escaped its native column.");
                result.Add(row);
            }
            var set=new HashSet<RectTransform>(result);
            if(result.Count!=53||set.Count!=53||set.Overlaps(OwnedRects()))throw new InvalidOperationException("Roster remaining53 role set changed.");
            return result.ToArray();
        }

        public RectTransform[] BoundaryRects()
        {
            var result=new List<RectTransform>{rectTransform,(RectTransform)bindings.Require<GameObject>("abilityList").transform,(RectTransform)bindings.Require<GameObject>("effectList").transform};
            foreach(string group in new[]{"enhance","weaken","general"})
                result.Add(bindings.Require<BindingMap>(group).GetComponentInChildren<ScrollRect>(true).GetComponent<RectTransform>());
            var sets=(RectTransform)bindings.Require<GameObject>("sets").transform;result.Add(sets);
            var all=(RectTransform)bindings.Require<GameButton>("set.all").transform;result.Add(all);
            foreach(string name in new[]{"All checkbox","All checkmark","All symbol","All label"})result.Add(Role(all,name));
            result.Add(sets.GetComponentInChildren<ScrollRect>(true).GetComponent<RectTransform>());
            var unique=new HashSet<RectTransform>(result);
            if(unique.Count!=13||unique.Overlaps(OwnedRects())||unique.Overlaps(RemainingRects()))throw new InvalidOperationException("Roster13 boundary ownership changed.");
            return result.ToArray();
        }

        public override void CalculateLayoutInputHorizontal()
        {base.CalculateLayoutInputHorizontal();SetLayoutInputForAxis(0,0,0,0);}
        public override void CalculateLayoutInputVertical()=>SetLayoutInputForAxis(0,0,0,1);
        public override void SetLayoutHorizontal()=>ApplyLayout();
        public override void SetLayoutVertical()=>ApplyLayout();
        protected override void OnEnable(){base.OnEnable();ApplyLayout();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();ApplyLayout();}

        private void ApplyLayout()
        {
            // ExecuteAlways also encounters loaded prefab assets. Only instances or
            // explicit PrefabContents scenes may receive driven geometry writes.
            if(applying||!bindings)return;
#if UNITY_EDITOR
            if(EditorAssetBoundary())return;
#endif
            if(!gameObject.scene.IsValid())return;
            var parentRoot=rectTransform.parent as RectTransform;
            if(!parentRoot||parentRoot.rect.width<=0||parentRoot.rect.height<=0)return;
            if((int)profile<0||(int)profile>2)throw new InvalidOperationException("Unknown roster panel profile.");
            applying=true;
            try
            {
                OwnedRects();
                RemainingRects();
                BoundaryRects();
                m_Tracker.Clear();
                Vector2 surface=parentRoot.rect.size;
                // Native stretch propagates parent resizing to this local owner.
                // Its dimension callback then recomputes the profile's actual margins.
                if(profile==PanelProfile.Promotion)Fill(rectTransform,surface,.073f,.224f,1f-.073f-.769f,1f-.224f-.50f);
                else if(profile==PanelProfile.Awakening)Fill(rectTransform,surface,.303f,.224f,1f-.303f-.539f,1f-.224f-.342f);
                else if(formation)Fill(rectTransform,surface,.185f,.176f,1f-.185f-.77f,1f-.176f-.59f);
                else Fill(rectTransform,surface,.015f,.136f,1f-.015f-.94f,1f-.136f-.566f);
                Vector2 panel=rectTransform.rect.size;
                ApplyBoundaries(panel);
                // Three native trait bands share a column and stable option slots.
                // Potion profiles change the column/band rhythm; no active-child compaction.
                for(int group=0;group<Traits.Length;group++)
                {
                    var map=bindings.Require<BindingMap>(Traits[group]);var root=(RectTransform)map.transform;
                    float left=profile==PanelProfile.Default?.318f:.324f;
                    float top=profile==PanelProfile.Default?.037f+group*.228f:.035f+group*.265f;
                    float width=profile==PanelProfile.Default?.412f:.421f,height=profile==PanelProfile.Default?.208f:.235f;
                    if(profile==PanelProfile.Awakening&&group<2)
                    {left=.029f;top=.046f+group*.388f;width=.612f;height=.337f;}
                    Fraction(root,panel,left,top,width,height);
                    Vector2 band=root.rect.size;
                    Box(Heading(root,"Heading shade"),new Vector2(band.x*.53f,25.5f),new Vector2(-band.x*.235f,band.y*.4f-12.75f));
                    Box(Heading(root,"Filter group heading"),new Vector2(band.x*.9f,26.13f),new Vector2(-band.x*.05f,band.y*.4f-3.75f));
                    var options=map.Require<RectTransform>("options");Fraction(options,band,0,.435f,1,.54f);
                    Vector2 strip=options.rect.size;
                    for(int index=0;index<options.childCount;index++)
                    {
                        // Promotion omits six-star selection, while its hidden original slot
                        // retains its old geometry. Awakening keeps the hidden rarity band intact.
                        int slot=profile==PanelProfile.Promotion&&group==2&&index>=2?index-1:index;
                        Fraction((RectTransform)options.GetChild(index),strip,slot*.144f,0,.135f,1);
                    }
                }
                for(int index=0;index<Sorts.Length;index++)
                {
                    var row=(RectTransform)bindings.Require<GameButton>("sort_"+SortKey(Sorts[index])).transform;
                    if(profile==PanelProfile.Default)Fraction(row,panel,.765f,.033f+index*.108f,.217f,.095f);
                    else if(index==3||index==4)Fraction(row,panel,.766f,.031f+index*.126f+.004f,.216f,.113f);
                    else if(profile==PanelProfile.Promotion)Fraction(row,panel,.760f,.031f+index*.126f,.234f,.118f);
                    else
                    {
                        int slot=index==0?0:index==1?2:index==2?3:1;
                        Fraction(row,panel,.654f,.044f+slot*.184f,.332f,.173f);
                    }
                }
                // The ordinary ability trigger keeps its reserved seventh slot even when
                // an inline potion list hides it; the popup itself is outside this owner.
                Fraction((RectTransform)bindings.Require<GameButton>("showAbility").transform,panel,.765f,.033f+6*.108f,.217f,.095f);
                var power=(RectTransform)bindings.Require<GameButton>("sort_power").transform;
                Vector2 parent=((RectTransform)power.parent).rect.size;
                if(profile==PanelProfile.Default)Fraction(power,parent,.035f,.028f,.93f,.1042f);
                else if(profile==PanelProfile.Promotion)Fraction(power,parent,.760f,.031f+6*.126f,.234f,.118f);
                else Fraction(power,parent,.654f,.044f+4*.184f,.332f,.173f);
                ApplyRemaining(panel);
                bindings.Require<GameButton>("showAbility").GetComponent<CaptionIconLayout>()?.RefreshGeometry();
            }
            finally{applying=false;}
        }
        private void ApplyBoundaries(Vector2 panel)
        {
            var ability=(RectTransform)bindings.Require<GameObject>("abilityList").transform;
            if(profile==PanelProfile.Default)Fraction(ability,panel,.747f,-.005f,.283f,1.085f);
            else Fill(ability,panel,0,0,0,0);
            var effects=(RectTransform)bindings.Require<GameObject>("effectList").transform;
            Fraction(effects,panel,.318f,.144f,.372f,.758f);
            foreach(string group in new[]{"enhance","weaken","general"})
            {
                var scroll=bindings.Require<BindingMap>(group).GetComponentInChildren<ScrollRect>(true);
                Fill((RectTransform)scroll.transform,((RectTransform)scroll.transform.parent).rect.size,.022f,.025f,.018f,.005f);
            }
            var sets=(RectTransform)bindings.Require<GameObject>("sets").transform;
            // Original32/37 and36/31 native shadow outsets, at1.5 design scale.
            Box(sets,new Vector2(panel.x*.545f+102,panel.y*1.225f+102),
                new Vector2(panel.x*(.318f+.545f*.5f-.5f)+3,panel.y*(.5f-.008f-1.225f*.5f)-4.5f));
            var all=(RectTransform)bindings.Require<GameButton>("set.all").transform;
            var contents=all.parent as RectTransform;
            if(!contents||contents.parent!=sets||contents.name!=NodeLabel.Path("Set contents"))throw new InvalidOperationException("Set contents ownership changed.");
            Fraction(all,contents.rect.size,.012f,.025f,.976f,.085f);
            Fraction(Role(all,"All checkbox"),all.rect.size,.022f,.14f,.053f,.72f);
            Fraction(Role(all,"All checkmark"),all.rect.size,.022f,.14f,.053f,.72f);
            Fraction(Role(all,"All symbol"),all.rect.size,.067f,.025f,.070f,.95f);
            FillText(Role(all,"All label"),all.rect.size,.14f,.02f);
            var list=sets.GetComponentInChildren<ScrollRect>(true);
            Fill((RectTransform)list.transform,contents.rect.size,.025f,.118f,.025f,.002f);
        }
        private void Fill(RectTransform target,Vector2 parent,float left,float top,float right,float bottom)
        {Track(target);target.anchorMin=Vector2.zero;target.anchorMax=Vector2.one;target.offsetMin=new Vector2(parent.x*left,parent.y*bottom);target.offsetMax=new Vector2(-parent.x*right,-parent.y*top);}
#if UNITY_EDITOR
        private bool editorBoundaryLogged;
        private bool EditorAssetBoundary()
        {
            var actual=GetComponent<RectTransform>();
            bool owner=UnityEditor.EditorUtility.IsPersistent(this),target=UnityEditor.EditorUtility.IsPersistent(rectTransform),map=UnityEditor.EditorUtility.IsPersistent(bindings);
            if(!editorBoundaryLogged&&Environment.GetEnvironmentVariable("ASTRAL_FILTER_ASSET_DIAG")=="1")
            {
                editorBoundaryLogged=true;int dirty=0,persistent=0;
                foreach(var child in bindings.GetComponentsInChildren<RectTransform>(true)){if(UnityEditor.EditorUtility.IsDirty(child))dirty++;if(UnityEditor.EditorUtility.IsPersistent(child))persistent++;}
                Debug.Log("AOLayoutBoundary RosterPanel owner="+GetInstanceID()+" ownerPersistent="+owner+" targetPersistent="+target+" mapPersistent="+map+" cachedRectMatches="+(actual==rectTransform)+" sceneValid="+gameObject.scene.IsValid()+" scene="+gameObject.scene.name+" playing="+Application.IsPlaying(gameObject)+" path="+UnityEditor.AssetDatabase.GetAssetPath(this)+" ownerDirty="+UnityEditor.EditorUtility.IsDirty(this)+" goDirty="+UnityEditor.EditorUtility.IsDirty(gameObject)+" rectDirty="+UnityEditor.EditorUtility.IsDirty(actual)+" mapDirty="+UnityEditor.EditorUtility.IsDirty(bindings)+" dirtyRects="+dirty+" persistentRects="+persistent,this);
            }
            return owner||target||map;
        }
#endif
        private void ApplyRemaining(Vector2 panel)
        {
            var headings=MainHeadings();
            for(int index=0;index<2;index++)
            {
                var title=headings[index*2];var shade=headings[index*2+1];
                if(profile!=PanelProfile.Default&&index==1)
                {Fraction(title,panel,.025f,.054f,.265f,.114f);Fraction(shade,panel,.025f,.086f,.215f,.038f);}
                else
                {
                    float top=index==0?.058f:.290f;
                    Box(shade,new Vector2(panel.x*.276f*.82f,25.5f),new Vector2(panel.x*(.021f+.276f*.82f*.5f-.5f),panel.y*(.5f-top)-12.75f));
                    Box(title,new Vector2(panel.x*.276f,26.13f),new Vector2(panel.x*(.025f+.276f*.5f-.5f),panel.y*(.5f-top)+(index==0?9:12)-12.75f));
                }
            }
            var unavailable=(RectTransform)bindings.Require<GameObject>("draft.sets").transform;
            Fraction(Role(unavailable,"Equipment availability"),unavailable.rect.size,.032f,.124f,.24f,.093f);
            Fraction(Role(unavailable,"Equipment filter disabled"),unavailable.rect.size,.020f,.122f,.28f,.098f);
            var sets=(RectTransform)bindings.Require<GameButton>("chooseSet").transform;
            Fraction(sets,panel,.020f,.122f,.28f,.098f);
            Fraction(bindings.Require<Image>("setBadge").rectTransform,sets.rect.size,.014f,0,.13f,1);
            FillText(bindings.Require<GameText>("setCaption").rectTransform,sets.rect.size,.142f,.048f);
            for(int index=0;index<2;index++)
            {
                var row=(RectTransform)bindings.Require<GameButton>(index==0?"resetSet":"resetEffects").transform;
                if(index==1&&profile!=PanelProfile.Default)Fraction(row,panel,.258f,.061f,.045f,.093f);
                else Fraction(row,panel,.255f,index==0?.026f:.257f,.044f,.078f);
                Fraction(Role(row,"Reset graphic"),row.rect.size,.21f,.19f,.58f,.62f);
            }
            int groupIndex=0;
            foreach(string group in new[]{"enhance","weaken","general"})
            {
                var row=(RectTransform)bindings.Require<GameButton>("show_"+group).transform;
                Fraction(row,panel,.020f,profile==PanelProfile.Default?.362f+groupIndex*.111f:.166f+groupIndex*.145f,.28f,profile==PanelProfile.Default?.103f:.119f);
                Fraction(bindings.Require<Image>("effectBadge_"+group).rectTransform,row.rect.size,.035f,.19f,.082f,.62f);
                Fraction(bindings.Require<GameText>("count_"+group).rectTransform,row.rect.size,.034f,.08f,.085f,.84f);
                FillText(bindings.Require<GameText>("effectName_"+group).rectTransform,row.rect.size,.142f,.068f);groupIndex++;
            }
            for(int index=0;index<Checks.Length;index++)
            {
                var row=(RectTransform)bindings.Require<GameButton>(Checks[index]).transform;
                if(index==1&&profile!=PanelProfile.Default)Fraction(row,panel,.027f,.867f,.249f,.079f);
                else
                {
                    float left=index==1?.269f:index==2?.505f:.028f;
                    float width=index==0?.224f:index==1?.226f:index==2?.225f:.42f;
                    Fraction(row,panel,left,index==3?.895f:.795f,width,.063f);
                }
                Fraction(Role(row,"Checkbox"),row.rect.size,.02f,.10f,.093f,.80f);
                Fraction(Role(row,"Checkmark"),row.rect.size,.02f,.10f,.093f,.80f);
                FillText(Role(row,"Checkbox label"),row.rect.size,.135f,.015f);
            }
            var compact=(RectTransform)bindings.Require<GameButton>("compact").transform;
            Track(compact);compact.anchorMin=compact.anchorMax=new Vector2(1,0);
            compact.sizeDelta=new Vector2(399,93);compact.anchoredPosition=new Vector2(-panel.x*.001f,0);
            Fraction(Role(rectTransform,"Options divider"),panel,profile==PanelProfile.Default?.019f:.018f,profile==PanelProfile.Default?.752f:.83f,profile==PanelProfile.Default?.714f:.72f,.014f);
            var divider=Role(rectTransform,"Sort column divider");
            if(profile==PanelProfile.Awakening)Fraction(divider,panel,.648f,.05f,.001f,.9f);
            else Box(divider,new Vector2(1.5f,panel.y*.917f),new Vector2(panel.x*(.749f-.5f),panel.y*(.5f-.042f-.917f*.5f)));
            var caption=bindings.Require<GameText>("abilityCaption").rectTransform;
            FillText(caption,((RectTransform)caption.parent).rect.size,.05f,.11f);
            for(int index=0;index<Abilities.Length;index++)
            {
                var row=(RectTransform)bindings.Require<GameButton>("sort_"+Abilities[index]).transform;
                Fraction(row,((RectTransform)row.parent).rect.size,.035f,.028f+(index+1)*.1042f,.93f,.1042f);
            }
        }
        private RectTransform[] MainHeadings()
        {
            var titles=new List<RectTransform>();var shades=new List<RectTransform>();
            foreach(Transform child in transform)
            {
                if(child.name==NodeLabel.Path("Filter group heading"))titles.Add((RectTransform)child);
                if(child.name==NodeLabel.Path("Heading shade"))shades.Add((RectTransform)child);
            }
            if(titles.Count!=2||shades.Count!=2)throw new InvalidOperationException("Roster equipment/effect heading bands changed.");
            return new[]{titles[0],shades[0],titles[1],shades[1]};
        }
        private static RectTransform Role(RectTransform parent,string name)
        {var result=parent.Find(NodeLabel.Path(name)) as RectTransform;if(!result)throw new InvalidOperationException("Missing roster Main role: "+name);return result;}
        private void Track(RectTransform target)=>m_Tracker.Add(this,target,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
        private void FillText(RectTransform target,Vector2 parent,float left,float right)
        {Track(target);target.anchorMin=Vector2.zero;target.anchorMax=Vector2.one;target.offsetMin=new Vector2(parent.x*left,0);target.offsetMax=new Vector2(-parent.x*right,0);}
        private string SortKey(string key)=>profile==PanelProfile.Awakening?(key=="stars"?"element":key=="level"?"class":key):key;
        private static RectTransform Heading(RectTransform parent,string name)
        {
            var rect=parent.Find(NodeLabel.Path(name)) as RectTransform;
            if(!rect)throw new InvalidOperationException("Missing roster band heading role: "+name);
            return rect;
        }
        private void Fraction(RectTransform target,Vector2 parent,float left,float top,float width,float height)
        {
            Box(target,new Vector2(parent.x*width,parent.y*height),
                new Vector2(parent.x*(left+width*.5f-.5f),parent.y*(.5f-top-height*.5f)));
        }
        private void Box(RectTransform target,Vector2 size,Vector2 center)
        {
            m_Tracker.Add(this,target,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
            target.anchorMin=target.anchorMax=Vector2.one*.5f;
            target.sizeDelta=size;target.anchoredPosition=center+Vector2.Scale(target.pivot-Vector2.one*.5f,size);
        }
    }
}
