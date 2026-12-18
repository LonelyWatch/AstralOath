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
            Paint(header, null, new Color(0, 0, 0, .54f));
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
            FriendBubble(left, 23, 80, 246, 37, Link);
            Link("avatar", ProfileAvatar(left, "Portrait", 93*1.5f, 119*1.5f, 104*1.5f));
            Link("name", FriendText(left, "Player", 12, 222, 266, 33, 22, center:true));
            var xp = FriendRect(left, "Experience", 20, 267, 250, 12);
            Paint(xp,Load<Sprite>(Home+"Res/Textures/Inventory/Growth/ProgressBg.png"),Color.white);
            var track=Area(xp,"Fill",0,0,1,1);
            track.offsetMin=new Vector2(2,3);
            track.offsetMax=new Vector2(-2,-3);
            var fill=Paint(track,Load<Sprite>(Home+"Res/Textures/Inventory/Growth/ProgressBar.png"),new Color32(170,135,82,255));
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            Link("progress", fill);
            Link("exp", FriendText(left,"Experience label",20,259,250,27,15,center:true));
            Link("rank", FriendRank(left,34,281,222,37,28,true));
            var account=FriendAction(left, "Settings", "account", 19, 322, 252, 54, "Black");
            Link("account",account);
            Paint(FriendRect((RectTransform)account.transform.parent,"Gear",11,12,30,30),
                Load<Sprite>(Arena+"Res/Textures/LobbyControls/IconQuickSetting.png"),new Color32(151,141,137,255)).preserveAspect=true;
            FriendRule(left, 20, 398, 250);
            Link("code", FriendText(left, "Uid", 9, 417, 272, 42, 20, center:true));
            var hint = FriendText(left, "Hint", 22, 461, 246, 86, 17, "accountHint", true);
            hint.enableWordWrapping = true;
            hint.color = new Color32(174,156,148,255);
            Link("selfProfile", FriendAction(left,"Personal card","profile",19,572,252,55,"Gold"));
            Paint(FriendRect(left,"Border",289,12,1,630),null,new Color32(90,57,36,255));

            var drawer = FriendRect(design, "Tabs", 1002, 66, 278, 654);
            var blue=FriendRect(drawer,"Background",0,0,278,654);
            Link("tabBackground",blue);
            Paint(blue,Load<Sprite>(Common+"Textures/Formation/Controls/BoxBlue2.png"),Color.white,false,true);
            var icons = new[] { Home+"Res/Textures/Inventory/More/RenewIconQuickFriend.png",
                Arena+"Res/Textures/LobbyIcons/IconMenuInvite.png",
                MailRes+"Textures/Controls/CmIconMailLog.png", MailRes+"Textures/Controls/CmIconMail.png" };
            for (int i=0;i<4;i++)
            {
                var tab = FriendButton(drawer,"Section "+i,0,98*i,278,98);
                Link("tab"+i,tab);
                var slot = (RectTransform)tab.transform;
                var selected = Area(slot,"Active",0,0,1,1);
                Paint(selected,null,new Color32(0,10,30,255));
                Paint(FriendRect(selected,"Light",-24,-9,60,116),
                    Load<Sprite>(Arena+"Res/Textures/LobbyPanels/Select2.png"),Color.white);
                Link("selected"+i,selected.gameObject);
                Paint(FriendRect(slot,"Lower edge",0,97,278,1),ProfileArt("RecordWhite"),new Color32(37,50,70,255));
                var symbol = Paint(FriendRect(slot,"Icon",i<2?20:27,i<2?27:33,i<2?44:30,i<2?44:30), Load<Sprite>(icons[i]), Color.white);
                symbol.preserveAspect=true;
                FriendText(slot,"Name",70,0,205,98,21,"tab"+i);
                if(i<2) continue;
                var badge=BuildMailEntryBadge(slot);
                badge.Counter.anchoredPosition=new Vector2(23,68)*1.5f;
                badge.Counter.sizeDelta=new Vector2(46,45);
                badge.Count.fontSize=23;
                Link("count"+i,badge.Count);
                Link("badge"+i,badge.Counter);
            }

            var center = FriendRect(design, "Directory", 290, 66, 712, 654);
            Link("title", FriendText(center,"Heading",20,3,274,71,27));
            var total = FriendText(center,"Count",267,8,265,62,19);
            total.alignment = TextAlignmentOptions.MidlineRight;
            total.color = new Color32(170,158,155,255);
            Link("total",total);
            FriendRule(center,18,71,676);
            var sorting = FriendButton(center,"Sort",546,19,146,42,true);
            Link("sort",sorting);
            Link("sortText", FriendText((RectTransform)sorting.transform,"Order",0,0,146,42,20,center:true));
            var filter = FriendRect(center,"Search",0,0,712,154);
            Link("filter",filter.gameObject);
            var refresh = FriendButton(filter,"Refresh",542,19,150,42,true);
            Link("refresh",refresh);
            Paint(FriendRect((RectTransform)refresh.transform,"Cycle",14,9,24,24),
                Load<Sprite>(Arena+"Res/Textures/LobbyIcons/CmIconEtcrepeat.png"),Color.white).preserveAspect=true;
            FriendText((RectTransform)refresh.transform,"Text",43,0,100,42,19,"refresh",true);
            var mode = FriendButton(filter,"Search by",20,86,197,53,true);
            Link("mode",mode);
            Link("modeText",FriendText((RectTransform)mode.transform,"Mode",14,0,138,53,20));
            FriendText((RectTransform)mode.transform,"Arrow",153,0,37,53,19,"choose",true);
            var field=ProfileInput(FriendRect(filter,"Field",224,85,314,54),"Query",32,0,0,1,1);
            Link("query",field);
            Link("search",FriendAction(filter,"Search now","search",545,86,148,53,"Green"));
            FriendRule(filter,18,151,676);

            var scroll = Scroll(center,"Rows",0,0,1,1);
            scroll.content.GetComponent<VerticalLayoutGroup>().spacing=0;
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
                Paint(pop,Load<Sprite>(MailRes+"Textures/Controls/Sorting.png"),Color.white,true,true);
                var ink=Area(pop,"Ink",0,0,1,1);
                ink.offsetMin=Vector2.one*3;
                ink.offsetMax=Vector2.one*-3;
                Paint(ink,ProfileArt("RecordWhite"),Color.black);
                Link(menu+"Menu",pop.gameObject);
                for(int j=0;j<(sort?3:2);j++)
                {
                    string key=menu+j;
                    var option=FriendButton(pop,key,6,6+j*50,sort?295:186,49);
                    Link(key,option);
                    Link(key+"Text",FriendText((RectTransform)option.transform,"Option",12,0,sort?266:165,49,20,key));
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

        static BindingMap FriendTemplate(RectTransform center)
        {
            var row=FriendRect(center,"Player row",0,0,712,130);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight=195;
            var keys=new List<(string Key,Object Target)>();
            void Link(string key,Object item)=>keys.Add((key,item));
            var image=ProfileAvatar(row,"Portrait",27,53,150);
            Link("avatar",image);
            Link("avatarButton",FriendButton(row,"Inspect",18,35,100,100));
            Link("name",FriendText(row,"Name",132,34,183,29,21));
            Link("rank",FriendRank(row,132,59,172,28,20,false));
            var active=FriendText(row,"Last online",321,30,136,61,17);
            active.color=new Color32(158,138,122,255);
            active.enableWordWrapping=true;
            Link("activity",active);
            Paint(FriendRect(row,"Rule",307,33,1,51),null,new Color32(83,61,46,255));
            FriendBubble(row,132,93,526,38,Link);
            Link("profile",FriendAction(row,"View player","profile",465,33,110,54,"Gold"));
            Link("request",FriendAction(row,"Send","invite",582,33,110,54,"Green"));
            Link("accept",FriendAction(row,"Accept","accept",525,33,101,54,"Green"));
            var cancel=FriendButton(row,"Withdraw",632,33,60,54,true);
            Paint(FriendRect((RectTransform)cancel.transform,"Cross",18,15,24,24),
                Load<Sprite>(Common+"Textures/Formation/Controls/CmIconEtcclose.png"),new Color32(165,154,148,255));
            Link("cancel",cancel);
            var sent=FriendRect(row,"Applied",582,33,110,54);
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
            return Button(rect,black?ProfileArt("SmallBlack"):null,black?Color.white:Color.clear);
        }

        static GameButton FriendAction(RectTransform host,string name,string key,float x,float y,float w,float h,string style)
        {
            var rect=FriendRect(host,name,x,y,w,h);
            var button=InventoryAction(rect,name+" button",null,30,0,0,1,1,out var label,style);
            label.text=FriendLabels.Get(key);
            RecordInventoryButton(button.gameObject);
            return button;
        }

        static void FriendBubble(RectTransform host,float x,float y,float w,float h,System.Action<string,Object> link)
        {
            var bubble=FriendRect(host,"Greeting",x-4,y-4,w+8,h+8);
            Paint(bubble,SummonArt("cm_ballonsm"),Color.white,false,true).pixelsPerUnitMultiplier=1/1.5f;
            var point=FriendRect(bubble,"Pointer",0,0,16,10);
            if(w>300)
            {
                ProfilePlace(point,-14,40,25,17);
                point.localRotation=Quaternion.Euler(0,0,-90);
            }
            else ProfilePlace(point,(w-8)*.75f,(h+1)*1.5f,24,15);
            Paint(point,SummonArt("cm_ballonsm_arrow"),Color.white);
            var label=Text(bubble,"Greeting text",null,25.5f,0,0,1,1,new Color32(48,28,20,255),TextAlignmentOptions.Center);
            label.richText=false;
            label.margin=new Vector4(15,0,15,0);
            link("message",label);
        }
    }
}
