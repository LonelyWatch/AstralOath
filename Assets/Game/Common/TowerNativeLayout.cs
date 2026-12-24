using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    // The page owns responsive screen regions; cloned rows own only their contents.
    // Native ScrollRect/VLG and the Arena binder continue to own row roots and motion.
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class TowerNativeLayout:UIBehaviour,ILayoutGroup,ILayoutElement
    {
        public enum Kind { Page,StageRow,SquadRow }
        [SerializeField] Kind kind;
        [SerializeField] RectTransform stagePrototype,squadPrototype,stageColumn,squadScroll,ownedScroll,sortLabel,pen,focusAction,renameInput,renameViewport,playerRank,playerName,playerTier;
        [SerializeField] RectTransform[] allyPads=Array.Empty<RectTransform>(),enemyPads=Array.Empty<RectTransform>(),commands=Array.Empty<RectTransform>();
        [SerializeField] RectTransform selected,stageLabel,stageState,captain,npc,inspect,inspectIcon,squadName;
        [SerializeField] RectTransform[] defenders=Array.Empty<RectTransform>();
        bool applying,formationBound;float playerInset;
        RectTransform rectTransform=>(RectTransform)transform;
        public float minWidth=>0;public float preferredWidth=>0;public float flexibleWidth=>0;public float minHeight=>0;public float preferredHeight=>0;public float flexibleHeight=>0;public int layoutPriority=>0;
        void SetDirty(){if(IsActive())LayoutRebuilder.MarkLayoutForRebuild(rectTransform);}
        public Kind Profile=>kind;
        public IEnumerable<RectTransform> OwnedRects=>kind==Kind.Page?new[]{stagePrototype,squadPrototype,stageColumn,squadScroll,ownedScroll,sortLabel,pen,focusAction,renameInput,renameViewport,playerRank,playerName,playerTier}.Concat(allyPads).Concat(enemyPads).Concat(commands):kind==Kind.StageRow?new[]{selected,stageLabel,stageState,captain,npc,inspect,inspectIcon}.Concat(defenders):new[]{selected,squadName};
        public void ConfigurePage(BindingMap map)
        {
            kind=Kind.Page;var ui=map.Require<GameObject>("overlay").GetComponent<BindingMap>();var scene=ui.Require<GameObject>("scene").transform;RectTransform Find(string name)=>(RectTransform)scene.Find(NodeLabel.Format(name));stagePrototype=(RectTransform)map.Require<GameObject>("row").transform;squadPrototype=(RectTransform)ui.Require<GameObject>("squadRow").transform;stageColumn=(RectTransform)map.Require<ScrollRect>("list").transform.parent;squadScroll=(RectTransform)ui.Require<ScrollRect>("squads").transform;ownedScroll=(RectTransform)ui.Require<ScrollRect>("list").transform;sortLabel=ui.Require<GameText>("order").rectTransform;pen=(RectTransform)ui.Require<GameButton>("rename").transform;focusAction=(RectTransform)ui.Require<GameButton>("rosterAction").transform;var input=ui.Require<TMPro.TMP_InputField>("renameInput");renameInput=(RectTransform)input.transform;renameViewport=input.textViewport;playerRank=ui.Require<GameText>("playerRank").rectTransform;playerName=ui.Require<GameText>("playerName").rectTransform;playerTier=ui.Require<GameText>("playerTier").rectTransform;allyPads=Enumerable.Range(0,4).Select(i=>(RectTransform)ui.Require<GameButton>("position"+i).transform.parent).ToArray();enemyPads=Enumerable.Range(1,4).Select(i=>Find("enemy position "+i)).ToArray();commands=Enumerable.Range(0,4).Select(i=>(RectTransform)ui.Require<GameObject>("commands"+i).transform).ToArray();Require(25);Arrange();SetDirty();
        }
        public void ConfigureStage(BindingMap map)
        {
            kind=Kind.StageRow;selected=(RectTransform)map.Require<GameObject>("selected").transform;stageLabel=map.Require<GameText>("label").rectTransform;stageState=map.Require<GameText>("state").rectTransform;captain=(RectTransform)map.Require<Image>("leader").GetComponentInParent<BindingMap>(true).transform.parent;npc=(RectTransform)transform.Find(NodeLabel.Format("NPC marker"));inspect=(RectTransform)map.Require<GameButton>("inspect").transform;inspectIcon=map.Require<Image>("inspectIcon").rectTransform;defenders=Enumerable.Range(0,4).Select(i=>(RectTransform)map.Require<GameButton>("defender"+i).transform.parent).ToArray();Require(11);Arrange();SetDirty();
        }
        public void ConfigureSquad(BindingMap map){kind=Kind.SquadRow;selected=map.Require<Image>("selection").rectTransform;squadName=map.Require<GameText>("name").rectTransform;Require(2);Arrange();SetDirty();}
        void Require(int count){if(OwnedRects.Count()!=count||OwnedRects.Any(rect=>!rect)||OwnedRects.Distinct().Count()!=count)throw new InvalidOperationException("Tower native semantic role closure changed: "+kind);}
        public void BeginFormation(){formationBound=true;}
        public float PlayerLabelBaseLeft=>playerRank.localPosition.x+playerRank.rect.xMin-playerInset;
        public void PlacePlayerLabels(float inset)
        {
            playerInset=inset;if(kind!=Kind.Page||!playerRank||!playerName||!playerTier)return;Box(playerRank,.0115f,.027f,.22f,.17f);Box(playerName,.0115f,.167f,.233f,.14f);Box(playerTier,.0115f,.292f,.23f,.14f);foreach(var label in new[]{playerRank,playerName,playerTier})label.anchoredPosition+=Vector2.right*inset;
        }
        public void CalculateLayoutInputHorizontal(){}
        public void CalculateLayoutInputVertical(){}
        public void SetLayoutHorizontal()=>Arrange();
        public void SetLayoutVertical()=>Arrange();
        protected override void OnEnable(){base.OnEnable();Arrange();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Arrange();}
        public void Arrange()
        {
            int count=kind==Kind.Page?25:kind==Kind.StageRow?11:2;if(applying||OwnedRects.Count()!=count||OwnedRects.Any(rect=>!rect)||rectTransform.rect.width<=0||rectTransform.rect.height<=0)return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            applying=true;
            try
            {
                if(kind==Kind.StageRow)
                {
                    Box(selected,0,.395f,1,.605f);Box(stageLabel,.148f,.20f,.248f,.33f);Box(stageState,.148f,.565f,.247f,.34f);Point(captain,.076f,.51f,108,108);Point(npc,.041f,.234f,46.5f,46.5f);for(int i=0;i<4;i++)Box(defenders[i],.403f+.123f*i,.113f,.122f,.778f);Box(inspect,.899f,.30f,.076f,.40f);Box(inspectIcon,.19f,.19f,.62f,.62f);
                }
                else if(kind==Kind.SquadRow){Box(selected,0,0,116f/84.5f,1);Box(squadName,.035f,0,.93f,1);}
                else
                {
                    // Only the inactive source prototypes are page children. Actual clones retain
                    // their native162/90 root geometry and use their own row-layout instance.
                    Box(stagePrototype,0,0,1,.17f);Box(stageColumn,.11f,0,.78f,1);PlacePlayerLabels(playerInset);
                    bool shared=allyPads[0].GetComponentInParent<FormationLayout>(true);
                    if(!shared){Box(squadPrototype,0,0,1,.092f);Box(squadScroll,0,0,1,.827f);Box(ownedScroll,0,.074f,1,.926f);Box(sortLabel,.20f,0,.61f,1);Box(renameInput,.124f,.25f,.75f,.143f);Box(renameViewport,.034f,.03f,.932f,.94f);if(!formationBound){Point(pen,.118f,.157f,68,68);Point(focusAction,.772f,.387f,115,106);}}
                    for(int i=0;i<4;i++)
                    {
                        if(!shared)FormationLayout.PlaceArenaSeat(allyPads[i],commands[i],i,false);
                        FormationLayout.PlaceArenaSeat(enemyPads[i],null,i,true);
                    }
                    stagePrototype.GetComponent<TowerNativeLayout>().Arrange();squadPrototype.GetComponent<TowerNativeLayout>().Arrange();
                }
            }
            finally{applying=false;}
        }
        static void Box(RectTransform rect,float x,float y,float width,float height)
        {
            var parent=(RectTransform)rect.parent;var size=parent.rect.size;rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=new Vector2(size.x*width,size.y*height);rect.anchoredPosition=new Vector2(size.x*(x+width*rect.pivot.x-.5f),size.y*(.5f-y-height*(1-rect.pivot.y)));
        }
        static void Point(RectTransform rect,float x,float y,float width,float height)
        {
            var size=((RectTransform)rect.parent).rect.size;rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=new Vector2(width,height);rect.anchoredPosition=new Vector2(size.x*(x-.5f),size.y*(.5f-y));
        }
    }
}
