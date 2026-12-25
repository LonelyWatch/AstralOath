using System.Collections.Generic;
using AstralOath.Client.Common;
using AstralOath.Client.Dungeons;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Editor
{
    public static partial class DungeonUiAuthor
    {
        const string RewardControls=Common+"Textures/Formation/Controls/";
        static GameObject BuildReward(DungeonUiArt art)
        {
            var keys=new List<(string,Object)>();var root=Page("DungeonReward",art,false,out var body,keys);
            var left=Picture(body,"ResultLeft",Load<Sprite>(Backdrops+"ResultLeft.png"),Vector2.zero,new Vector2(700.92f,1069.2f));
            left.rectTransform.anchorMin=left.rectTransform.anchorMax=left.rectTransform.pivot=new Vector2(0,1);left.rectTransform.anchoredPosition=Vector2.zero;
            SourceOverlay.Apply(left);
            var right=Picture(body,"ResultRight",Load<Sprite>(Backdrops+"ResultRight.png"),Vector2.zero,new Vector2(504,768));
            right.rectTransform.anchorMin=right.rectTransform.anchorMax=right.rectTransform.pivot=Vector2.right;right.rectTransform.anchoredPosition=Vector2.zero;
            SourceOverlay.Apply(right);
            var title=Text(body,"Outcome",Vector2.zero,new Vector2(1,1),28);title.gameObject.SetActive(false);keys.Add(("title",title));
            // Same c2007 portrait: measured settled13:46 crop, rather than fitting its feet into the page.
            var mvp=Box(body,"MvpImage",new Vector2(-180,-242),new Vector2(1604.8f,1523.2f)).gameObject.AddComponent<RawImage>();mvp.raycastTarget=false;keys.Add(("mvpImage",mvp));
            var badge=Picture(body,"MvpBadge",Load<Sprite>(RewardControls+"BtnSmallWhite.png"),new Vector2(-774,286),new Vector2(126,73.5f));badge.color=new Color32(190,143,73,255);badge.type=Image.Type.Sliced;
            var mvpLabel=Text(badge.rectTransform,"Label",Vector2.zero,new Vector2(126,70),46);mvpLabel.color=Color.black;keys.Add(("mvpLabel",mvpLabel));
            // result_base n_mvp/txt_mvp_name: source font50, scale1.04 and white1px outline.
            var name=Text(body,"MvpName",new Vector2(-835.5f,247.5f),new Vector2(517.92f,287.04f),78,TextAlignmentOptions.TopLeft);name.rectTransform.pivot=new Vector2(0,1);name.color=Color.white;SourceTextAuthor.Apply(name,50,1.04f,1,Color.white,"StatTitleOutline");name.enableWordWrapping=true;keys.Add(("mvpName",name));
            keys.Add(("account",RewardAccount(body,keys)));
            var sidebar=Box(body,"RewardPane",new Vector2(678.75f,0),new Vector2(562.5f,1080));
            RewardRule(sidebar,"LeftRule",new Vector2(-281.25f,-1.5f),1059,true);
            var bag=Box(sidebar,"Inventory",new Vector2(-210,433),new Vector2(108,92));
            var bagIcon=Picture(bag,"Icon",Load<Sprite>("Assets/Game/Modules/Home/Res/Textures/Header/CmHudTopBtnBag.png"),new Vector2(-8,0),new Vector2(67,67));bagIcon.preserveAspect=true;bagIcon.raycastTarget=true;
            var inventory=bag.gameObject.AddComponent<GameButton>();inventory.targetGraphic=bagIcon;keys.Add(("inventory",inventory));
            keys.Add(("rewardCount",WhiteNumber(sidebar,"RewardCount",new Vector2(-120,431),new Vector2(100,70),51)));
            var separator=Picture(sidebar,"InventoryRule",Load<Sprite>(RewardControls+"Bar2.png"),new Vector2(-57.75f,432),new Vector2(126,15));separator.type=Image.Type.Sliced;separator.pixelsPerUnitMultiplier=1/1.5f;separator.color=new Color32(146,109,62,127);separator.rectTransform.localRotation=Quaternion.Euler(0,0,90);
            var heading=Text(sidebar,"RewardsTitle",new Vector2(104.25f,469.5f),new Vector2(320,45),29);keys.Add(("rewardTitle",heading));
            var arrange=Button(sidebar,"Arrange","Black",new Vector2(105,408),new Vector2(295.5f,69));keys.Add(("arrange",arrange.Require<GameButton>("button")));keys.Add(("arrangeLabel",arrange.Require<GameText>("label")));
            RewardRule(sidebar,"TopRule",new Vector2(-.75f,358.5f),513,false);
            var rewards=Scroll(sidebar,"Rewards",new Vector2(0,-9),new Vector2(525,735),false,out var list);
            var grid=list.gameObject.AddComponent<GridLayoutGroup>();grid.cellSize=new Vector2(110,110);grid.spacing=new Vector2(18,14);grid.padding=new RectOffset(16,6,8,8);grid.constraint=GridLayoutGroup.Constraint.FixedColumnCount;grid.constraintCount=4;
            list.gameObject.AddComponent<ContentSizeFitter>().verticalFit=ContentSizeFitter.FitMode.PreferredSize;
            keys.Add(("rewardScroll",rewards));
            var gear = EquipmentRewardItem(list);
            RewardItemExtras(gear, true);
            keys.Add(("rewardTemplate", gear));
            var item = ReadyRewardItem(list, 128f);
            RewardItemExtras(item, false);
            keys.Add(("itemTemplate", item));
            RewardRule(sidebar,"BottomRule",new Vector2(2.25f,-384),513,false);
            var normal=Box(body,"NormalActions",Vector2.zero,new Vector2(1920,1080));keys.Add(("normalActions",normal.gameObject));
            var details=Button(normal,"Details","Gold",new Vector2(550.5f,-456),new Vector2(228,108));keys.Add(("details",details.Require<GameButton>("button")));keys.Add(("detailsLabel",details.Require<GameText>("label")));
            var confirm=Button(normal,"Confirm","Green",new Vector2(793.5f,-456),new Vector2(264,108));keys.Add(("confirm",confirm.Require<GameButton>("button")));keys.Add(("confirmLabel",confirm.Require<GameText>("label")));
            var sale=Box(body,"SellActions",Vector2.zero,new Vector2(1920,1080));keys.Add(("sellActions",sale.gameObject));
            keys.Add(("selectedCount",Text(sale,"SelectedCount",new Vector2(678.75f,-354),new Vector2(510,42),30)));
            var sell=Button(sale,"Sell","Blue",new Vector2(678.75f,-456),new Vector2(504,108));keys.Add(("sell",sell.Require<GameButton>("button")));keys.Add(("sellLabel",sell.Require<GameText>("label")));sale.gameObject.SetActive(false);
            var references=Box(body,"ArtworkReferences",Vector2.zero,Vector2.zero);references.gameObject.SetActive(false);
            keys.Add(("arrangeWhite",Picture(references,"ArrangeWhite",Load<Sprite>(RewardControls+"BtnSmallWhite.png"),Vector2.zero,Vector2.one)));
            for(int i=0;i<4;i++)keys.Add(("hero"+i,RewardHero(body,i)));
            BuildRewardTerminal(root,keys);
            var notice=Nest((RectTransform)root.transform,Common+"Prefab/GameToast.prefab","Notice",Vector2.zero,Vector2.zero);Fill((RectTransform)notice.transform);notice.gameObject.SetActive(false);keys.Add(("notice",notice.gameObject));
            Bind(root,keys.ToArray());ConfigureOutcome(root);return root;
        }
        // Incremental generator for projects with an existing authored result page.
        public static void InstallOutcome()
        {
            const string path=Prefabs+"DungeonReward.prefab";
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                ConfigureOutcome(root);
                PrefabUtility.SaveAsPrefabAsset(root,path,out bool saved);
                if(!saved)throw new System.IO.IOException("Could not save "+path);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }

        static void ConfigureOutcome(GameObject root)
        {
            var map=root.GetComponent<BindingMap>();
            var body=map.Require<RectTransform>("layout");
            var title=map.Require<GameText>("title");
            title.rectTransform.anchoredPosition=new Vector2(0,-42);
            title.rectTransform.sizeDelta=new Vector2(940,82);
            title.fontSize=34;
            MergeReadyBindings(map,new List<(string,Object)>
            {
                ("backdrop",root.transform.Find("Backdrop").gameObject),
                ("leftDecor",body.Find("ResultLeft").gameObject),
                ("rightDecor",body.Find("ResultRight").gameObject),
                ("rewardPane",body.Find("RewardPane").gameObject)
            });
        }

        static BindingMap RewardAccount(RectTransform body,List<(string,Object)> page)
        {
            var account=Box(body,"Account",new Vector2(-704,470),new Vector2(496,124));
            var avatar=Nest(account,Common+"Prefab/PlayerAvatar.prefab","Avatar",new Vector2(-195,0),new Vector2(110,110));
            avatar.Require<Image>("owner").gameObject.SetActive(false);avatar.Require<Image>("badge").gameObject.SetActive(false);
            var prefix=Picture(account,"RankPrefix",Load<Sprite>("Assets/Game/Modules/Home/Res/Textures/Header/HeroRank.png"),new Vector2(-114,32),new Vector2(93,34));prefix.preserveAspect=true;
            var rank=LevelNumber(account,"Rank",new Vector2(-40,32),new Vector2(68,36),34);page.Add(("rank",rank));
            var progress=Picture(account,"Progress",Load<Sprite>(HomeArt+"Growth/ProgressBg.png"),new Vector2(2,0),new Vector2(246,12));progress.type=Image.Type.Sliced;
            var fill=Picture(progress.rectTransform,"Fill",Load<Sprite>(HomeArt+"Growth/ProgressBar.png"),Vector2.zero,new Vector2(242,8));fill.type=Image.Type.Filled;fill.fillMethod=Image.FillMethod.Horizontal;fill.fillOrigin=0;fill.fillAmount=0;
            var percent=Text(account,"Percent",new Vector2(2,0),new Vector2(245,28),23);percent.color=Color.white;
            var xp=Text(account,"AccountExperience",new Vector2(2,-31),new Vector2(246,34),28,TextAlignmentOptions.MidlineLeft);page.Add(("accountExp",xp));
            Bind(account.gameObject,("face",avatar.Require<Image>("portrait")),("progress",fill),("progressRoot",progress.gameObject),("percent",percent));return account.GetComponent<BindingMap>();
        }
        static BindingMap RewardHero(RectTransform body,int index)
        {
            // Original result_character strip: no invented friendship or hero XP rewards.
            var row=Box(body,"Hero"+index,new Vector2(-783+index*330,-423),new Vector2(321,198));
            var avatar=Nest(row,Common+"Prefab/HeroAvatar.prefab","Avatar",new Vector2(-86,0),new Vector2(135,135));
            avatar.Require<Image>("role").gameObject.SetActive(false);avatar.Require<BindingMap>("level").gameObject.SetActive(false);avatar.Require<GameObject>("stars").SetActive(false);
            var name=Text(row,"Name",new Vector2(70,35),new Vector2(208,42),29,TextAlignmentOptions.MidlineLeft);name.color=Color.white;SourceTextAuthor.Apply(name,24,.8f,1,new Color32(26,26,26,255),"DungeonTabOutline");
            var prefix=Picture(row,"LevelPrefix",Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Draft/TeamBadges/HeroLv.png"),new Vector2(-5,-8),new Vector2(44,30));prefix.preserveAspect=true;
            var level=LevelNumber(row,"Level",new Vector2(89,-8),new Vector2(148,36),35);
            var experience=Text(row,"Experience",new Vector2(70,-45),new Vector2(208,35),27,TextAlignmentOptions.MidlineLeft);experience.gameObject.SetActive(false);
            var smallMvp=Picture(row,"Mvp",Load<Sprite>(RewardControls+"BtnSmallWhite.png"),new Vector2(-86,-75),new Vector2(58,30));smallMvp.color=new Color32(190,143,73,255);smallMvp.type=Image.Type.Sliced;
            var text=Text(smallMvp.rectTransform,"Label",Vector2.zero,new Vector2(58,30),23);text.text="MVP";text.color=Color.black;smallMvp.gameObject.SetActive(false);
            Bind(row.gameObject,("avatar",avatar),("name",name),("level",level),("experience",experience),("mvp",smallMvp.gameObject));return row.GetComponent<BindingMap>();
        }
        // row（BindingMap）是结算格，equipment（bool）表示是否可展示装备选中态。返回 void，遮罩同时用于入场扫光和整理禁用。
        static void RewardItemExtras(BindingMap row, bool equipment)
        {
            var shade = Picture((RectTransform)row.transform, "UnsellableShade", null, Vector2.zero, Vector2.zero);
            Fill(shade.rectTransform);
            shade.color = new Color(0,0,0,.64f);
            shade.gameObject.SetActive(false);
            var bindings = new List<(string, Object)> { ("unsellable", shade.gameObject) };
            if (equipment)
            {
                var card = row.transform.GetChild(0).GetComponent<BindingMap>();
                bindings.Add(("chosen", card.Require<Image>("selectedPlate").gameObject));
                bindings.Add(("chosenHighlight", card.Require<Image>("highlight").gameObject));
            }
            MergeReadyBindings(row, bindings);
        }
        static GameText LevelNumber(RectTransform parent,string name,Vector2 position,Vector2 size,int pixels)
        {
            var text=Text(parent,name,position,size,pixels,TextAlignmentOptions.MidlineLeft);var digits=Load<TMP_FontAsset>(Common+"Fonts/HeroLevelDigits.asset");text.font=digits;text.fontSharedMaterial=digits.material;text.fontStyle=FontStyles.Normal;text.color=Color.white;text.enableAutoSizing=false;text.overflowMode=TextOverflowModes.Overflow;text.margin=Vector4.zero;return text;
        }
        static GameText WhiteNumber(RectTransform parent,string name,Vector2 position,Vector2 size,int pixels)
        {
            var text=Text(parent,name,position,size,pixels);var digits=Load<TMP_FontAsset>(Common+"Fonts/WhiteDigits.asset");text.font=digits;text.fontSharedMaterial=digits.material;text.fontStyle=FontStyles.Normal;text.color=Color.white;return text;
        }
        static void RewardRule(RectTransform parent,string name,Vector2 position,float length,bool vertical)
        {
            if(vertical)
            {
                ReadySplitRule(parent,name,position,length,true);
                // result_base uses the same mirrored Bar4 source, with its own opacity.
                foreach(var image in parent.GetChild(parent.childCount-1).GetComponentsInChildren<Image>())image.color=new Color32(146,109,62,204);
                return;
            }
            var line=Picture(parent,name,Load<Sprite>(RewardControls+"Bar2.png"),position,new Vector2(length,15));line.color=new Color32(146,109,62,178);line.type=Image.Type.Sliced;line.pixelsPerUnitMultiplier=1/1.5f;
        }
        static void BuildRewardTerminal(GameObject root,List<(string,Object)> keys)
        {
            var terminal=Box((RectTransform)root.transform,"Terminal",Vector2.zero,Vector2.zero);
            Fill(terminal);
            var local=new List<(string,Object)>();
            foreach(var (key,name,price) in new[]{("leave","Leave",false),("lobby","Lobby",false),("repeat","Repeat",true),("next","Next",true)})
            {
                var map=Button(terminal,name,price?"GreenCost":"Gold",Vector2.zero,new Vector2(408,96));
                local.Add((key,map.Require<GameButton>("button")));
                local.Add((key+"Label",map.Require<GameText>("label")));
                if(price)local.Add((key+"Cost",map.Require<GameText>("cost")));
            }
            Bind(terminal.gameObject,local.ToArray());
            var actions=terminal.GetComponent<BindingMap>();
            LayoutTerminal(actions);
            terminal.gameObject.SetActive(false);
            keys.Add(("terminal",actions));
        }

        // Refresh the settled result_base actions without replacing the reward panel or its nested controls.
        public static void RefreshTerminal()
        {
            const string path=Prefabs+"DungeonReward.prefab";
            var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var terminal=root.GetComponent<BindingMap>().Require<BindingMap>("terminal");
                LayoutTerminal(terminal);
                terminal.Validate();
                foreach(var component in terminal.GetComponentsInChildren<Component>(true))
                    if(component&&PrefabUtility.IsPartOfPrefabInstance(component))PrefabUtility.RecordPrefabInstancePropertyModifications(component);
                PrefabUtility.SaveAsPrefabAsset(root,path,out bool saved);
                if(!saved)throw new System.IO.IOException("Could not save "+path);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
        }

        static void LayoutTerminal(BindingMap terminal)
        {
            // result_base, 1280x720 including the transparent rim. Expand keeps the two corners independent.
            var leave=Action("leave",false,23,20,175,72,103.25f,40);
            Action("lobby",false,196,20,145,72,71.05f,40);
            var repeat=Action("repeat",true,22,20,280,72,202,40);
            var next=Action("next",true,23,94,279,65,200.88f,35);
            var parent=(RectTransform)leave.transform;
            var arrow=parent.Find("BackArrow");
            var back=arrow?arrow.GetComponent<Image>():Picture(parent,"BackArrow",null,Vector2.zero,Vector2.zero);
            back.sprite=Load<Sprite>("Assets/Game/Modules/Arena/Res/Textures/LobbyIcons/CmIconEtcback.png");
            Place(back.rectTransform,new Vector2(-80.28f,6.06f),new Vector2(38.4f,39.6f));
            back.color=new Color32(171,135,89,255);

            // Keep the common price bindings and supply each action's normal/pressed pair.
            var black=Load<GameObject>(Common+"Prefab/Styles/Black/ConfirmButton.prefab").GetComponent<GameButton>();
            Price(repeat,leave,false);
            Price(next,black,true);
            next.image.color=new Color32(140,140,140,255);

            GameButton Action(string key,bool right,float inset,float bottom,float width,float height,float captionX,float captionY)
            {
                var button=terminal.Require<GameButton>(key);
                CommonButtonAuthor.ExcludeDefault(button);
                var rect=(RectTransform)button.transform;
                rect.anchorMin=rect.anchorMax=right?Vector2.right:Vector2.zero;
                rect.anchoredPosition=new Vector2((right?-1:1)*(inset+width*.5f),bottom+height*.5f)*1.5f;
                rect.sizeDelta=new Vector2(width,height)*1.5f;
                var label=terminal.Require<GameText>(key+"Label");
                bool small=key=="next";
                Place(label.rectTransform,new Vector2(captionX-width*.5f,captionY-height*.5f)*1.5f,new Vector2(180,66));
                label.fontStyle=small?FontStyles.Normal:FontStyles.Bold;
                label.fontSize=label.fontSizeMax=small?28f:31.5f;
                label.fontSizeMin=18;
                label.enableAutoSizing=true;
                // The pressed sprite carries its own depression; captions and prices remain in place.
                button.DimOnPress=false;
                return button;
            }

            void Price(GameButton action,GameButton skin,bool small)
            {
                action.image.sprite=skin.image.sprite;
                action.spriteState=skin.spriteState;
                var map=action.GetComponent<BindingMap>();
                var plate=map.Require<Image>("costPlate");
                plate.sprite=small?Load<Sprite>(RewardControls+"Bar2.png"):black.image.sprite;
                plate.color=small?new Color32(255,255,255,76):new Color32(127,127,127,255);
                plate.rectTransform.localRotation=Quaternion.Euler(0,0,small?90:0);
                Place(plate.rectTransform,small?new Vector2(-17.25f,1.5f):new Vector2(-91.5f,.75f),small?new Vector2(58.5f,15):new Vector2(165,67.5f));
                var icon=map.Require<Image>("costIcon");
                icon.sprite=Load<Sprite>(Common+"Textures/ItemIcon/Energy.png");
                Place(icon.rectTransform,new Vector2(-165,small?3.75f:3),new Vector2(83.16f,83.16f));
                var cost=map.Require<GameText>("cost");
                Place(cost.rectTransform,new Vector2(-82,3),new Vector2(111,60));
                cost.color=new Color32(255,220,78,255);
                cost.fontSize=cost.fontSizeMax=28.8f;
                cost.fontSizeMin=15;
                cost.enableAutoSizing=true;
            }
        }
    }
}
