using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System.Collections.Generic;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using AstralOath.Client.PlayerProfile;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        public const string FriendPath = ProfileRes + "Prefab/FriendWindow.prefab";

        [MenuItem("Tools/游戏主页/生成好友")]
        public static void BuildFriends()
        {
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            var root = Root("FriendWindow");
            var keys = new List<(string Key, Object Target)>();
            void Link(string key, Object item) => keys.Add((key, item));
            var bg = Area(root, "Warm lights", 0, 0, 1, 1).gameObject.AddComponent<RawImage>();
            // Empty directory, video 1 at 12:13.5. Only the background colour samples
            // are stored. All rows, names and player data belong to the live bindings.
            bg.texture = Load<Texture2D>(ProfileRes+"FriendHall.asset");
            bg.raycastTarget = true;
            var design = ProfileDesign(root, "Friend design", new Vector2(1920, 1080));
            Link("board",design);
            var success=design.gameObject.AddComponent<AudioSource>();
            success.playOnAwake=false;
            success.clip=Load<AudioClip>(ProfileRes+"FriendSent.wav");
            Link("success",success);
            var header = Area(root, "Toolbar", 0, 0, 1, 0);
            header.pivot=Vector2.up;
            header.sizeDelta=new Vector2(0,99);
            header.anchoredPosition=Vector2.zero;
            // The toolbar shares the hall lights. A second opaque tint flattens their gradient.
            Paint(header, null, new Color32(0,0,0,18));
            SourceOverlay.Apply(Picture(header,"Upper falloff",ProfileArt("RecordShade"),0,0,1,1));
            var bar = PlaceAccountHeader(header, AccountHeaderPage.Hero);
            var help = bar.Require<GameButton>("help").gameObject;
            help.SetActive(false);
            PrefabUtility.RecordPrefabInstancePropertyModifications(help);
            Link("back", SharedHeaderBack(header));
            FriendText(header, "Title", 66, 0, 170, 66, 25, "title").fontStyle = FontStyles.Bold;
            var baseline=Area(header, "Rule",0,1,1,0);
            baseline.sizeDelta=new Vector2(0,1.5f);
            Paint(baseline, null, new Color(1,1,1,.026f));

            var left = FriendRect(design, "Account", 0, 66, 290, 654);
            var cover = FriendButton(left, "Identity", 19, 79, 252, 229);
            Link("profile", cover);
            Link("avatar", FriendAvatar(left,91,118,108));
            FriendBubble(left,22,81,249,40,Link);
            var player=FriendText(left,"Player",12,222,266,33,22,center:true);
            player.enableWordWrapping=false;
            player.overflowMode=TextOverflowModes.Ellipsis;
            Link("name",player);
            var xp = FriendRect(left, "Experience", 20, 267, 250, 12);
            SourceOverlay.Apply(Paint(xp,Load<Sprite>(Home+"Res/Textures/Inventory/Growth/ProgressBg.png"),Color.white));
            var track=Area(xp,"Fill",0,0,1,1);
            track.offsetMin=new Vector2(2,3);
            track.offsetMax=new Vector2(-2,-3);
            var fill=Paint(track,Load<Sprite>(Home+"Res/Textures/Inventory/Growth/ProgressBar.png"),new Color32(147,110,60,255));
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            Link("progress", fill);
            Link("exp", FriendText(left,"Experience label",20,259,250,27,15,center:true));
            Link("rank", FriendRank(left,34,281,222,37,28,true));
            var account=FriendAction(left, "Settings", "account", 20, 323, 253, 54, "Black");
            Link("account",account);
            Paint(FriendRect((RectTransform)account.transform.parent,"Gear",7,6,46,46),
                Load<Sprite>(Arena+"Res/Textures/LobbyControls/IconQuickSetting.png"),new Color32(151,141,137,255)).preserveAspect=true;
            var divider=FriendRect(left,"Profile divider",20,395,250,12);
            SeasonLine(divider,"Ornament","_bar_1",0,0,.5f,1,new Color32(110,78,43,255));
            Link("code", FriendText(left, "Uid", 9, 417, 272, 42, 20, center:true));
            var hint = FriendText(left, "Hint", 22, 461, 246, 86, 17, "accountHint", true);
            hint.enableWordWrapping = true;
            hint.color = new Color32(174,156,148,255);
            Link("selfProfile", FriendAction(left,"Personal card","profile",20,574,253,55,"Gold"));
            var rail=FriendRect(left,"Rail",290,12,0,632);
            Link("rail",rail);
            foreach(bool top in new[]{true,false})
            {
                var half=Area(rail,top?"Upper edge":"Lower edge",0,top?0:.5f,0,.5f);
                var square=Area(half,"Length",0,0,0,1);
                var fit=square.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode=AspectRatioFitter.AspectMode.HeightControlsWidth;
                fit.aspectRatio=1;
                var line=Area(square,"Gold",0,.5f,1,0);
                line.sizeDelta=new Vector2(0,25.5f);
                line.localRotation=Quaternion.Euler(0,0,top?-90:90);
                Paint(line,Art("_bar_4"),new Color32(139,102,59,255),sliced:true).pixelsPerUnitMultiplier=2f/3f;
            }

            var drawer = FriendRect(design, "Tabs", 1002, 66, 278, 654);
            var blue=FriendRect(drawer,"Background",0,0,278,654);
            Link("tabBackground",blue);
            blue.anchoredPosition=new Vector2(-10,0);
            // The source is a horizontal strip: 10 clear columns, 2 for the rim, then 14 for the body.
            // A nine-slice stretches the two rim columns across the entire icon column.
            var strip=Load<Texture2D>(Common+"Textures/Formation/Controls/BoxBlue2.png");
            void Paper(string name, float left, float width, Rect uv)
            {
                var part=Area(blue,name,0,0,width>0 ? 0 : 1,1);
                part.offsetMin=new Vector2(left,0);
                part.offsetMax=new Vector2(width>0 ? left+width : 0,0);
                var surface=part.gameObject.AddComponent<RawImage>();
                surface.texture=strip;
                surface.uvRect=uv;
                surface.raycastTarget=false;
                surface.color=new Color32(255,224,220,255);
            }
            Paper("Rim",10,2,new Rect(10f/26,0,2f/26,1));
            Paper("Body",12,0,new Rect(.5f,0,.5f,1));
            for (int i=0;i<4;i++)
            {
                var tab = FriendButton(drawer,"Section "+i,0,98*i,278,98);
                Link("tab"+i,tab);
                var slot = (RectTransform)tab.transform;
                var selected = Area(slot,"Active",0,0,1,1);
                Paint(selected,null,new Color32(4,13,34,255));
                var glow=Area(selected,"Light",0,0,1,1);
                glow.offsetMin=new Vector2(-33f,-14f);
                glow.offsetMax=new Vector2(0,14f);
                Paint(glow,Art("directory_tab"),Color.white,sliced:true).pixelsPerUnitMultiplier=2f/3f;
                Link("selected"+i,selected.gameObject);
                var separator=Area(slot,"Lower edge",0,1,1,0);
                separator.sizeDelta=new Vector2(0,1.5f);
                Paint(separator,ProfileArt("RecordWhite"),new Color32(35,47,66,255));
                FriendTabSymbol(slot,i);
                FriendText(slot,"Name",70,3,205,98,21,"tab"+i).color=new Color32(246,246,247,255);
                if(i<2) continue;
                var badge=BuildMailEntryBadge(slot);
                badge.Counter.anchoredPosition=new Vector2(25,61)*1.5f;
                badge.Counter.sizeDelta=new Vector2(46,45);
                badge.Count.fontSize=23;
                Link("count"+i,badge.Count);
                Link("badge"+i,badge.Counter);
            }

            var center = FriendRect(design, "Directory", 290, 66, 712, 654);
            var heading=FriendText(center,"Heading",20,4,274,71,27.5f);
            heading.fontStyle=FontStyles.Bold;
            heading.color=new Color32(246,246,247,255);
            Link("title",heading);
            var total = FriendText(center,"Count",267,11,265,62,19);
            total.alignment = TextAlignmentOptions.MidlineRight;
            total.color = new Color32(170,158,155,255);
            Link("total",total);
            FriendRule(center,18,71,676);
            var sorting = FriendButton(center,"Sort",543,18,152,45,true);
            Link("sort",sorting);
            var order=(RectTransform)sorting.transform;
            var subdued=new Color32(166,157,153,255);
            Paint(FriendRect(order,"Sort icon",25,12,25,21),Load<Sprite>(MailRes+"Textures/Controls/Sorting.png"),subdued);
            var sortLabel=FriendText(order,"Order",54,0,90,45,20);
            sortLabel.color=subdued;
            Link("sortText",sortLabel);
            var filter = FriendRect(center,"Search",0,0,712,154);
            Link("filter",filter.gameObject);
            var refresh = FriendButton(filter,"Refresh",540,17,156,49,true);
            Link("refresh",refresh);
            Paint(FriendRect((RectTransform)refresh.transform,"Cycle",16,12,23,23),
                Load<Sprite>(Arena+"Res/Textures/LobbyIcons/CmIconEtcrepeat.png"),new Color32(134,126,124,255)).preserveAspect=true;
            FriendText((RectTransform)refresh.transform,"Text",43.5f,-.5f,100,47,19,"refresh",true)
                .color=new Color32(151,144,141,255);
            var mode = FriendButton(filter,"Search by",19,85,199,57,true);
            Link("mode",mode);
            var searchBy=FriendText((RectTransform)mode.transform,"Mode",14,-1.5f,138,57,20);
            searchBy.color=subdued;
            Link("modeText",searchBy);
            Paint(FriendRect((RectTransform)mode.transform,"Arrow",161,22,20,13),
                Load<Sprite>(Home+"Res/Textures/Inventory/Equipment/Management/CmIconEtcarrow.png"),Color.white).preserveAspect=true;
            var field=ProfileInput(FriendRect(filter,"Field",220,83,321,61),"Query",32,0,0,1,1);
            field.targetGraphic.color=new Color32(249,249,247,255);
            field.placeholder.color=new Color32(70,52,46,255);
            field.textViewport.anchorMin=Vector2.zero;
            field.textViewport.anchorMax=Vector2.one;
            field.textViewport.offsetMin=new Vector2(28.26f,8.075f);
            field.textViewport.offsetMax=new Vector2(-19.26f,-.075f);
            ((TMP_Text)field.placeholder).fontSize=30;
            Link("query",field);
            Link("search",FriendAction(filter,"Search now","search",545,86,149,54,"Green"));
            FriendRule(filter,18,151,676);

            var scroll = Scroll(center,"Rows",0,0,1,1);
            scroll.content.GetComponent<VerticalLayoutGroup>().spacing=0;
            Link("scrollHint",HelpScrollHint(scroll));
            var barRect=(RectTransform)scroll.verticalScrollbar.transform;
            barRect.anchoredPosition=new Vector2(-39,0);
            Link("list",scroll);
            Link("row",FriendTemplate(center));
            var empty = FriendRect(center,"Empty",20,302,672,76);
            Paint(FriendRect(empty,"Info",321,0,27,27),Load<Sprite>(Common+"Textures/Formation/Controls/CmIconEtcinfor.png"),
                new Color32(156,138,131,255));
            var emptyText=FriendText(empty,"Text",0,23,672,48,17,"empty",true);
            emptyText.color=new Color32(165,148,139,255);
            Link("empty",empty.gameObject);
            Link("emptyText",emptyText);
            Link("retry",FriendAction(center,"Retry","retry",276,381,160,52,"Gold"));

            var sheet=Area(root,"Dropdowns",0,0,1,1);
            var holder=ProfileDesign(sheet,"Choices",new Vector2(1920,1080));
            Link("choices",holder);
            Link("sheet",sheet.gameObject);
            var dismiss=Button(Area(sheet,"Dismiss",0,0,1,1),null,Color.clear);
            dismiss.transform.SetAsFirstSibling();
            Link("dismiss",dismiss);
            for(int i=0;i<2;i++)
            {
                bool sort=i==0;
                string menu=sort?"sort":"mode";
                var pop=FriendRect(holder,menu,sort?676:310,sort?125:205,sort?307:198,sort?162:112);
                // The nine-slice includes a 32-unit shadow outside the white edge.
                var rim=FriendRect(pop,"Rim",-32,-32,(sort?307:198)+64,(sort?162:112)+64);
                Paint(rim,Load<Sprite>(Common+"Textures/Popup/BoxBlackWhite.png"),Color.white,false,true).pixelsPerUnitMultiplier=2f/3f;
                Link(menu+"Menu",pop.gameObject);
                for(int j=0;j<(sort?3:2);j++)
                {
                    string key=menu+j;
                    var option=FriendButton(pop,key,6,6+j*50,sort?295:186,49);
                    Link(key,option);
                    var body=(RectTransform)option.transform;
                    var highlight=(Image)option.targetGraphic;
                    highlight.sprite=ProfileArt("SmallWhite");
                    highlight.type=Image.Type.Sliced;
                    highlight.pixelsPerUnitMultiplier=2f/3f;
                    Link(key+"Text",FriendText(body,"Option",12,0,sort?186:165,49,20,key));
                    if(!sort) continue;
                    // The artwork holds both arrows. Each half has its own hit area.
                    var pair=FriendRect(body,"Direction",208.25f,0,84,49);
                    Image Arrow(string name,string sprite)
                    {
                        var icon=Picture(pair,name,Art(sprite),0,0,1,1,true);
                        icon.rectTransform.offsetMin=new Vector2(0,-6);
                        icon.rectTransform.offsetMax=new Vector2(0,6);
                        return icon;
                    }
                    Link(key+"Up",Arrow("Ascending","cm_btn_sorting_up"));
                    Link(key+"Down",Arrow("Descending","cm_btn_sorting_down"));
                    Link(key+"Asc",Button(Area(pair,"Select up",0,0,.5f,1),null,Color.clear));
                    Link(key+"Desc",Button(Area(pair,"Select down",.5f,0,.5f,1),null,Color.clear));
                }
            }
            sheet.gameObject.SetActive(false);
            Link("messageChrome",CreateDirectoryToast(root));
            Link("friendConfirm",FriendConfirmation(root));
            Bind(root,keys.ToArray());
            Save(root.gameObject,FriendPath);
            UIViewRegistry.ValidatePrefab<FriendWindow>(Load<GameObject>(FriendPath));
            AssetDatabase.SaveAssets();
        }

        static BindingMap FriendConfirmation(RectTransform root)
        {
            var cover=Area(root,"Remove friend",0,0,1,1);
            Paint(cover,null,new Color(0,0,0,.85f),true);
            var prompt=SourceConfirmation(cover,"Question",0,.5f,1,0);
            var rect=(RectTransform)prompt.transform;
            rect.sizeDelta=new Vector2(0,486);
            RecordInventoryButton(prompt.gameObject);
            cover.gameObject.SetActive(false);
            return prompt;
        }

        // friend.csb uses a complete 100x100 image for each tab, including the cutout
        // around the envelope or lens. Notification counts are separate live controls.
        static void FriendTabSymbol(RectTransform slot,int index)
        {
            var (name,x,y)=index switch
            {
                0 => ("FriendList",21.25f,30.5f),
                1 => ("FriendSearch",22.5f,32f),
                2 => ("FriendSent",22.25f,31.75f),
                3 => ("FriendReceived",24.25f,32.75f),
                _ => throw new System.ArgumentOutOfRangeException(nameof(index))
            };
            var sprite=Load<Sprite>(ProfileRes+"Textures/Controls/"+name+".png");
            Paint(FriendRect(slot,"Symbol",x,y,40,40),sprite,Color.white).preserveAspect=true;
        }

        static Image FriendAvatar(RectTransform host,float x,float y,float size)
        {
            var outer=FriendRect(host,"Portrait",x,y,size,size);
            var disc=Area(outer,"Disc",0,0,1,1);
            disc.offsetMin=Vector2.one*(size*.045f*1.5f);
            disc.offsetMax=-disc.offsetMin;
            Paint(disc,ProfileArt("PortraitBackground"),Color.white);
            disc.gameObject.AddComponent<Mask>().showMaskGraphic=true;
            var face=Picture(disc,"Face",null,0,0,1,1,true);
            Picture(outer,"Gold rim",ProfileArt("PortraitFrame"),0,0,1,1,true);
            return face;
        }

        static BindingMap FriendTemplate(RectTransform center)
        {
            var row=FriendRect(center,"Player row",0,0,712,130);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight=195;
            var keys=new List<(string Key,Object Target)>();
            void Link(string key,Object item)=>keys.Add((key,item));
            var image=FriendAvatar(row,16.5f,38,104);
            Link("avatar",image);
            Link("avatarButton",FriendButton(row,"Inspect",18,35,100,100));
            var name=FriendText(row,"Name",132,38,170,29,21);
            name.enableWordWrapping=false;
            name.overflowMode=TextOverflowModes.Ellipsis;
            Link("name",name);
            Link("rank",FriendRank(row,132,64,172,28,21,false));
            var active=FriendText(row,"Last online",322,33,133,61,17);
            active.lineSpacing=10;
            active.color=new Color32(142,118,93,255);
            active.enableWordWrapping=true;
            Link("activity",active);
            var rule=Area(row,"Rule",.5f,.5f,0,0);
            rule.anchoredPosition=new Vector2(-73.7f,1.95f);
            rule.sizeDelta=new Vector2(82.5f,12);
            rule.localRotation=Quaternion.Euler(0,0,90);
            Paint(rule,Load<Sprite>(Common+"Textures/Formation/Controls/Bar2.png"),new Color32(91,65,45,255),sliced:true).pixelsPerUnitMultiplier=2f/3f;
            FriendBubble(row,135,98,526,41,Link);
            Link("profile",FriendAction(row,"View player","profile",465,37,110,54,"Gold"));
            Link("request",FriendAction(row,"Send","invite",582,37,110,54,"Green"));
            Link("accept",FriendAction(row,"Accept","accept",525,37,101,54,"Green"));
            var cancel=FriendButton(row,"Withdraw",630,35,64,58,true);
            Paint(FriendRect((RectTransform)cancel.transform,"Cross",18,15,28,28),
                Load<Sprite>(Common+"Textures/Formation/Controls/CmIconEtcclose.png"),new Color32(165,154,148,255));
            Link("cancel",cancel);
            var sent=FriendRect(row,"Applied",582,37,110,54);
            Paint(sent, ProfileArt("SmallWhite"),new Color(1,1,1,.024f),false,true);
            Paint(FriendRect(sent,"Check",41,16,28,22),Load<Sprite>(Common+"Textures/HeroRoster/CmIconCheckB.png"),new Color32(135,126,124,255));
            Link("sent",sent.gameObject);
            Bind(row,keys.ToArray());
            row.gameObject.SetActive(false);
            return row.GetComponent<BindingMap>();
        }

        static RectTransform FriendRect(RectTransform host,string name,float x,float y,float w,float h)
            => ProfileFixed(host,name,x*1.5f,y*1.5f,w*1.5f,h*1.5f);

        static void FriendRule(RectTransform host,float x,float y,float width)
        {
            var image=Paint(FriendRect(host,"Divider",x,y-4,width,8),Load<Sprite>(Common+"Textures/Formation/Controls/Bar2.png"),new Color32(151,112,71,255),false,true);
            image.pixelsPerUnitMultiplier=1f/1.5f;
        }

        static GameText FriendText(RectTransform host,string name,float x,float y,float w,float h,float size,
            string key=null,bool center=false)
        {
            var label=Text(host,name,null,size*1.5f,0,0,1,1,Color.white,center?TextAlignmentOptions.Center:TextAlignmentOptions.MidlineLeft);
            ProfilePlace(label.rectTransform,x*1.5f,y*1.5f,w*1.5f,h*1.5f);
            label.richText=false;
            if(key!=null) label.text=FriendLabels.Get(key);
            return label;
        }

        static GameText FriendRank(RectTransform parent,float x,float y,float w,float h,float size,bool center)
        {
            float height=size*.87f;
            float start=x+(center ? (w-height*3.51f)*.5f:0);
            float top=y+(h-height)*.5f;
            Paint(FriendRect(parent,"Rank prefix",start,top,height*2.8f,height),Art("hero_rank",Home),Color.white);
            var rank=FriendText(parent,"Rank",start+height*2.8f,top,82,height,height);
            return BitmapNumeralLabel(rank,Load<TMP_FontAsset>(Common+"Fonts/HeroLevelDigits.asset"));
        }

        static GameButton FriendButton(RectTransform host,string name,float x,float y,float w,float h,bool black=false)
        {
            var rect=FriendRect(host,name,x,y,w,h);
            if(!black) return Button(rect,null,Color.clear);
            var button=Button(rect,ProfileArt("SmallBlack"),Color.white);
            var image=(Image)button.targetGraphic;
            image.pixelsPerUnitMultiplier=2f/3f;
            SourceOverlay.Apply(image);
            PressSprites(button,image.sprite,ProfileArt("SmallBlackPressed"));
            return button;
        }

        static GameButton FriendAction(RectTransform host,string name,string key,float x,float y,float w,float h,string style)
        {
            var rect=FriendRect(host,name,x-4,y-3,w+8,h+8);
            var button=InventoryAction(rect,name+" button",null,31.5f,0,0,1,1,out var label,style);
            label.text=FriendLabels.Get(key);
            label.fontStyle=FontStyles.Bold;
            label.color=new Color32(245,245,245,255);
            LiftCaption(label,key=="search" ? 4 : key=="account" ? 2.5f : 3.25f);
            if(key=="account")
            {
                var margin=label.margin;
                margin.x=54;
                label.margin=margin;
                label.fontStyle=FontStyles.Normal;
                label.fontSize=29;
                label.color=new Color32(144,138,136,255);
                SourceOverlay.Apply((Image)button.targetGraphic);
            }
            RecordInventoryButton(button.gameObject);
            return button;
        }

        static void FriendBubble(RectTransform host,float x,float y,float w,float h,System.Action<string,Object> link)
        {
            var bubble=FriendRect(host,"Greeting",x-4,y-4,w+8,h+8);
            var paper=new Color32(254,252,255,255);
            Paint(bubble,SummonArt("cm_ballonsm"),paper,false,true).pixelsPerUnitMultiplier=1/1.5f;
            bool row=w>300;
            var point=Area(bubble,"Pointer",0,0,0,0);
            point.anchorMin=point.anchorMax=row?new Vector2(0,.5f):new Vector2(.5f,0);
            point.pivot=Vector2.one*.5f;
            point.sizeDelta=new Vector2(36,23);
            point.anchoredPosition=row?new Vector2(-3,0):new Vector2(0,3);
            if(row) point.localRotation=Quaternion.Euler(0,0,-90);
            Paint(point,SummonArt("cm_ballonsm_arrow"),paper);
            var label=Text(bubble,"Greeting text",null,25.5f,0,0,1,1,new Color32(48,28,20,255),TextAlignmentOptions.Center);
            label.richText=false;
            label.fontStyle=FontStyles.Bold;
            label.enableWordWrapping=false;
            label.overflowMode=TextOverflowModes.Ellipsis;
            // Centre the visible glyphs in the list bubble without changing the space for ellipsis.
            label.margin=row ? new Vector4(15,-3.75f,15,3.75f) : new Vector4(22.5f,-1.2f,7.5f,1.2f);
            link("message",label);
        }
    }
}
