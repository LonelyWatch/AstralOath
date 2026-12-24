using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(RectTransform))]
    public sealed class TowerPanelLayout:LayoutGroup
    {
        [SerializeField] RectTransform header,headerRule,season,seasonShadow,seasonEdge,seasonTitle,seasonLeft,seasonRight,rankEmblem,rank,progress,profileLeft,profileRight,currentStage,stageReward,storeIcon;
        [SerializeField] RectTransform navigation,arena,arenaIcon,arenaLabel,simulation,simulationIcon,simulationLabel,record,recordIcon,recordLabel;
        [SerializeField] RectTransform stage,headingIcon,heading,stageRule,status,formationHeader,formationRule;
        [SerializeField] RectTransform footer,formationSymbol,formationGlyph,powerTitle,powerGlyph,teamPower,opponentRank,opponentStage,opponentTier,footerRule,streak,streakPlus,reward,feedback;
        [SerializeField] RectTransform roster,sort,sortIcon,powerIcon,search,searchIcon,searchCaption,squads,squadRule,addSquad,addGlyph,addLabel,historyCross,historyHint,quill,versus,battle;
        [SerializeField] GameObject formationScene;
        bool applying,powerIsBound;
        public IEnumerable<RectTransform> OwnedRects=>new[]{header,headerRule,season,seasonShadow,seasonEdge,seasonTitle,seasonLeft,seasonRight,rankEmblem,rank,progress,profileLeft,profileRight,currentStage,stageReward,storeIcon,navigation,arena,arenaIcon,arenaLabel,simulation,simulationIcon,simulationLabel,record,recordIcon,recordLabel,stage,headingIcon,heading,stageRule,status,formationHeader,formationRule,footer,formationSymbol,formationGlyph,powerTitle,powerGlyph,teamPower,opponentRank,opponentStage,opponentTier,footerRule,streak,streakPlus,reward,feedback,roster,sort,sortIcon,powerIcon,search,searchIcon,searchCaption,squads,squadRule,addSquad,addGlyph,addLabel,historyCross,historyHint,quill,versus,battle};
        public void Configure(BindingMap map)
        {
            if(map.transform!=transform)throw new InvalidOperationException("Tower panel layout must own its actual page root.");
            RectTransform Find(string path)=>(RectTransform)transform.Find(NodeLabel.Path(path));
            RectTransform Profile(string path)=>Find("Season profile"+(path==""?"":"/"+path));
            RectTransform Nav(string path)=>Find("Mode navigation"+(path==""?"":"/"+path));
            var overlay=map.Require<GameObject>("overlay").GetComponent<BindingMap>();formationScene=overlay.Require<GameObject>("scene");
            var shared=overlay.GetComponentsInChildren<FormationLayout>(true).FirstOrDefault()?.GetComponent<BindingMap>();
            RectTransform Form(string path)=>(RectTransform)(formationScene.transform.Find(NodeLabel.Path(path))??(shared?shared.transform.Find(NodeLabel.Path(path)):null));
            RectTransform Info(string path)
            {
                var suffix="Formation information"+(path==""?"":"/"+path);
                return (RectTransform)(formationScene.transform.Find(NodeLabel.Path(suffix))??(shared?shared.transform.Find(NodeLabel.Path(suffix)):null));
            }
            header=Find("Header");headerRule=Find("Header/Bottom border");season=Profile("");seasonShadow=Profile("Season shadow");seasonEdge=Profile("Season edge");seasonTitle=Profile("Season");seasonLeft=Profile("Season separator left");seasonRight=Profile("Season separator right");rankEmblem=Profile("Rank emblem");rank=map.Require<GameText>("rank").rectTransform;progress=map.Require<GameText>("progress").rectTransform;profileLeft=Profile("Profile separator left");profileRight=Profile("Profile separator right");currentStage=map.Require<GameText>("currentStage").rectTransform;stageReward=map.Require<GameText>("stageReward").rectTransform;storeIcon=(RectTransform)map.Require<GameButton>("shop").transform.Find(NodeLabel.Format("Store icon"));
            navigation=Nav("");arena=Nav("Arena");arenaIcon=Nav("Arena/Opponent swords");arenaLabel=Nav("Arena/Arena");simulation=(RectTransform)map.Require<GameButton>("simulation").transform;simulationIcon=Nav("Simulation/Icon");simulationLabel=Nav("Simulation/Label");record=(RectTransform)map.Require<GameButton>("record").transform;recordIcon=Nav("Record/Icon");recordLabel=Nav("Record/Label");
            stage=Find("Stage directory");headingIcon=Find("Stage directory/Opponent heading icon");heading=Find("Stage directory/Heading");stageRule=Find("Stage directory/Opponent header separator");status=map.Require<GameText>("status").rectTransform;formationHeader=Form("Formation header");formationRule=Form("Formation header/Header edge");
            footer=Info("");formationSymbol=Info("Formation symbol");formationGlyph=Info("Formation symbol/Formation");powerTitle=Info("Combat power");powerGlyph=Info("Team symbol");teamPower=overlay.Require<GameText>("teamSize").rectTransform;opponentRank=overlay.Require<GameText>("opponentRank").rectTransform;opponentStage=overlay.Require<GameText>("title").rectTransform;opponentTier=overlay.Require<GameText>("enemyInfo").rectTransform;footerRule=Info("Footer divider");streak=overlay.Require<GameText>("streak").rectTransform;streakPlus=Info("Win streak plus");reward=overlay.Require<GameText>("reward").rectTransform;feedback=overlay.Require<GameText>("feedback").rectTransform;
            roster=Form("Owned heroes");sort=(RectTransform)overlay.Require<GameButton>("sort").transform;sortIcon=Form("Owned heroes/Sort owned heroes/Filter icon");powerIcon=overlay.Require<Image>("orderPowerIcon").rectTransform;search=(RectTransform)overlay.Require<GameButton>("search").transform;searchIcon=Form("Owned heroes/Search heroes/Magnifier");searchCaption=overlay.Require<GameText>("searchCaption").rectTransform;squads=Form("Squad navigation");squadRule=Form("Squad navigation/List end");addSquad=(RectTransform)overlay.Require<GameButton>("addSquad").transform;addGlyph=Form("Squad navigation/Add squad/Add");addLabel=Form("Squad navigation/Add squad/Add squad");historyCross=(RectTransform)overlay.Require<GameObject>("history").transform.Find(NodeLabel.Format("Close cross"));historyHint=(RectTransform)overlay.Require<GameObject>("history").transform.Find(NodeLabel.Format("Tap to close"));quill=(RectTransform)overlay.Require<GameButton>("rename").transform.Find(NodeLabel.Format("Quill"));versus=Form("Versus");battle=Form("Battle command");
            if(OwnedRects.Count()!=64||OwnedRects.Any(rect=>!rect)||OwnedRects.Distinct().Count()!=64||!formationScene)throw new InvalidOperationException("Tower requires64 original semantic panel roles.");Arrange();SetDirty();
        }
        public override void CalculateLayoutInputHorizontal(){base.CalculateLayoutInputHorizontal();SetLayoutInputForAxis(0,0,0,0);}
        public override void CalculateLayoutInputVertical()=>SetLayoutInputForAxis(0,0,0,1);
        public override void SetLayoutHorizontal()=>Arrange();
        public override void SetLayoutVertical()=>Arrange();
        protected override void OnEnable(){base.OnEnable();Arrange();}
        protected override void OnRectTransformDimensionsChange(){base.OnRectTransformDimensionsChange();Arrange();}
        // 根据安全区和父容器刷新竞技场页面布局。无参数。返回 void，直接调整已绑定节点。
        public void Arrange()
        {
            if(applying||OwnedRects.Count()!=64||OwnedRects.Any(rect=>!rect)||rectTransform.rect.width<=0||rectTransform.rect.height<=0)return;
#if UNITY_EDITOR
            if(UnityEditor.EditorUtility.IsPersistent(this))return;
#endif
            applying=true;
            try
            {
                m_Tracker.Clear();
                // Header, page columns and footer remain responsive to their real parent;
                // all content keeps its own font, slice border and transform scale.
                Bounds(header,0,0,1,.092f,new Vector2(0,1),Vector2.one);FillX(headerRule,0,.98f,1,.015f);
                Bounds(season,0,.092f,.193f,.908f,Vector2.zero,Vector2.up);Bounds(seasonShadow,0,0,.93f,1,Vector2.zero,Vector2.one);Bounds(seasonEdge,0,.007f,1,1.009f,Vector2.zero,Vector2.one);Box(seasonTitle,.075f,.035f,.80f,.066f);Box(seasonLeft,.068f,.127f,.40f,.013f);Box(seasonRight,.468f,.127f,.40f,.013f);Box(rankEmblem,.207f,.156f,.535f,.215f);Box(rank,.082f,.346f,.79f,.055f);Box(progress,.067f,.397f,.82f,.055f);Box(profileLeft,.08f,.532f,.395f,.019f);Box(profileRight,.475f,.532f,.395f,.019f);Box(currentStage,.07f,.564f,.81f,.06f);Box(stageReward,.06f,.622f,.84f,.10f);Box(storeIcon,.055f,.20f,.17f,.60f);
                Bounds(navigation,.814f,.092f,.186f,.908f,Vector2.right,Vector2.one);FillX(arena,0,0,1,.144f);Box(arenaIcon,.075f,.23f,.14f,.54f);Box(arenaLabel,.245f,.05f,.71f,.90f);FillX(simulation,0,.144f,1,.144f);Box(simulationIcon,.075f,.23f,.14f,.54f);Box(simulationLabel,.245f,.05f,.71f,.90f);FillX(record,0,.288f,1,.144f);Box(recordIcon,.075f,.23f,.14f,.54f);Box(recordLabel,.245f,.05f,.71f,.90f);
                Bounds(stage,.203f,.096f,.597f,.89f,Vector2.zero,Vector2.one);Box(headingIcon,0,.024f,.045f,.07f);Box(heading,.055f,.010f,.70f,.10f);FillX(stageRule,0,.121f,1,.012f);Box(status,.02f,.768f,.96f,.073f);
                Bounds(formationHeader,0,0,1,.092f,new Vector2(0,1),Vector2.one);FillX(formationRule,0,.995f,1,.012f);
                if(teamPower.GetComponentInParent<FormationLayout>(true))
                {
                Bounds(footer,.109f,.693f,.701f,.297f,new Vector2(.5f,0),new Vector2(.5f,0));Box(opponentRank,.73f,.027f,.26f,.17f);Box(opponentStage,.72f,.167f,.27f,.14f);Box(opponentTier,.71f,.292f,.28f,.14f);FillX(footerRule,0,.511f,1,.012f);Box(streak,.061f,.573f,.25f,.15f);Box(streakPlus,.013f,.632f,.035f,.18f);Box(reward,.061f,.724f,.30f,.16f);
                // Shared preparation controls are owned by FormationLayout on the nested source.
                Box(historyCross,.47f,.953f,.018f,.025f);Box(historyHint,.488f,.938f,.16f,.05f);
                FixedPoint(versus,.466f,.56f,new Vector2(310.5f,310.5f));
                }
                else
                {
                Bounds(footer,.109f,.693f,.701f,.297f,new Vector2(.5f,0),new Vector2(.5f,0));Box(formationSymbol,.239f,.125f,.072f,.316f);Box(formationGlyph,.13f,.13f,.74f,.74f);Box(powerTitle,.35f,.10f,.31f,.16f);Box(powerGlyph,.326f,.098f,.025f,.13f);Box(teamPower,.326f,.218f,.40f,.26f);Box(opponentRank,.73f,.027f,.26f,.17f);Box(opponentStage,.72f,.167f,.27f,.14f);Box(opponentTier,.71f,.292f,.28f,.14f);FillX(footerRule,0,.511f,1,.012f);Box(streak,.061f,.573f,.25f,.15f);Box(streakPlus,.013f,.632f,.035f,.18f);Box(reward,.061f,.724f,.30f,.16f);Box(feedback,.335f,.565f,.34f,.27f);
                Bounds(roster,.817f,.092f,.183f,.908f,Vector2.right,Vector2.one);Box(sort,.030f,.012f,.473f,.061f);Box(sortIcon,.01f,.16f,.17f,.68f);Box(search,.52f,.01f,.46f,.072f);Box(searchIcon,.037f,.13f,.21f,.74f);Box(searchCaption,.27f,0,.67f,1);
                // The existing roster-filter writer takes the power icon when Formation
                // first shows. Keep its later caption-following39px rectangle untouched.
                if(formationScene.activeInHierarchy)powerIsBound=true;if(!powerIsBound)Box(powerIcon,.78f,.18f,.18f,.64f);
                Bounds(squads,0,.092f,.096f,.908f,Vector2.zero,Vector2.up);FillX(squadRule,0,.834f,1,.012f);FillX(addSquad,0,.838f,1,.159f);Box(addGlyph,.35f,.11f,.30f,.38f);Box(addLabel,.02f,.53f,.96f,.35f);
                Box(historyCross,.47f,.953f,.018f,.025f);Box(historyHint,.488f,.938f,.16f,.05f);Box(quill,.10f,.10f,.80f,.80f);
                FixedPoint(versus,.466f,.56f,new Vector2(310.5f,310.5f));FixedPoint(battle,.677f,.92f,new Vector2(378,108));
                }
                var bindings=GetComponent<BindingMap>();
                var shop=(RectTransform)bindings.Require<GameButton>("shop").transform;
                var challenge=(RectTransform)bindings.Require<GameButton>("challenge").transform;
                DirectoryLayout.Place(shop,(RectTransform)shop.parent,.075f,.817f,.805f,.094f);DirectoryLayout.Place(challenge,(RectTransform)challenge.parent,.363f,.873f,.274f,.097f);
                shop.GetComponent<ButtonDefaultLayout>()?.SetLayoutHorizontal();challenge.GetComponent<ButtonDefaultLayout>()?.SetLayoutHorizontal();
                var shopCaption=shop.GetComponent<BindingMap>().Require<GameText>("label").rectTransform;
                DirectoryLayout.Place(shopCaption,(RectTransform)shopCaption.parent,.19f,0,.75f,1);
                if(!teamPower.GetComponentInParent<FormationLayout>(true))
                {
                var command=bindings.Require<GameObject>("overlay").GetComponent<BindingMap>().Require<GameButton>("confirm");
                var local=command.GetComponent<BindingMap>();
                Local(local.Require<Image>("costIcon").rectTransform,.015f,.11f,.206f,.747f);
                Local(local.Require<GameText>("cost").rectTransform,.185f,.155f,.245f,.70f);
                Local(local.Require<Image>("costPlate").rectTransform,.119f,.21f,.338f,.605f);
                Local(local.Require<GameText>("label").rectTransform,.455f,0,.516f,1);
                void Local(RectTransform rect,float left,float top,float width,float height)=>DirectoryLayout.Place(rect,(RectTransform)rect.parent,left,top,width,height);
                }
            }
            finally{applying=false;}
        }
        void Box(RectTransform rect,float left,float top,float width,float height)=>Bounds(rect,left,top,width,height,Vector2.one*.5f,Vector2.one*.5f);
        void FillX(RectTransform rect,float left,float top,float width,float height)=>Bounds(rect,left,top,width,height,new Vector2(0,.5f),new Vector2(1,.5f));
        void Bounds(RectTransform rect,float left,float top,float width,float height,Vector2 min,Vector2 max)
        {
            var size=((RectTransform)rect.parent).rect.size;var lower=new Vector2(left,1-top-height);var upper=new Vector2(left+width,1-top);var reference=lower+Vector2.Scale(upper-lower,rect.pivot);var anchor=min+Vector2.Scale(max-min,rect.pivot);Track(rect);rect.anchorMin=min;rect.anchorMax=max;rect.anchoredPosition=Vector2.Scale(reference-anchor,size);rect.sizeDelta=Vector2.Scale(upper-lower-(max-min),size);
        }
        void FixedPoint(RectTransform rect,float x,float top,Vector2 size)
        {
            var parent=((RectTransform)rect.parent).rect.size;Track(rect);rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=size;rect.anchoredPosition=Vector2.Scale(new Vector2(x,1-top)-Vector2.one*.5f,parent)+Vector2.Scale(rect.pivot-Vector2.one*.5f,size);
        }
        void Track(RectTransform rect)=>m_Tracker.Add(this,rect,DrivenTransformProperties.Anchors|DrivenTransformProperties.AnchoredPosition|DrivenTransformProperties.SizeDelta);
    }
}
