using Directory = global::AstralOath.Editor.NameDirs;
using File = global::AstralOath.Editor.NameFiles;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using AstralOath.Client.Mail;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
namespace AstralOath.Editor
{
    public static partial class ArenaUiBuilder
    {
        public const string MailWindowPath = "Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab";
        public const string MailEntryPath = "Assets/Game/Modules/Mail/Res/Prefab/MailEntry.prefab";
        private const string MailRes = "Assets/Game/Modules/Mail/Res/";
        private static Sprite MailArt(string name) => Load<Sprite>(name switch
        {
            "_bar_2" => Common + "Textures/Popup/TooltipDivider.png",
            "_itembg_stuff_1" => Common + "Textures/ItemCard/ItembgStuff1.png",
            "to_stamina" => Common + "Textures/ItemIcon/ToStamina.png",
            _ => MailRes + "Textures/" + name + ".png"
        });
        [MenuItem("Tools/游戏主页/生成邮件")]
        public static void GenerateMail()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            font = Load<TMP_FontAsset>(Common + "Fonts/EpicSeven.asset");
            BuildSourceMessageBoxControls();
            Directory.CreateDirectory(Path.GetDirectoryName(MailWindowPath));
            var effectShader=Load<Shader>(Common+"Materials/SourceAdditive.shader");var effectMaterial=new Material(effectShader);if(File.Exists(Common+"Materials/SourceAdditive.mat")){EditorUtility.CopySerialized(effectMaterial,Load<Material>(Common+"Materials/SourceAdditive.mat"));Object.DestroyImmediate(effectMaterial);}else AssetDatabase.CreateAsset(effectMaterial,Common+"Materials/SourceAdditive.mat");
            BuildSingleItemRewardAssets();
            Save(BuildMailEntry().gameObject, MailEntryPath);
            Save(BuildMailWindow().gameObject, MailWindowPath);
            UIViewRegistry.ValidatePrefab<MailWindow>(Load<GameObject>(MailWindowPath));
            UIViewRegistry.ValidatePrefab<MailEntry>(Load<GameObject>(MailEntryPath));
            AssetDatabase.SaveAssets();
        }

        public static void MigrateMailParticles()
        {
            // Edit only the existing pool's anchor values; do not resave the whole Mail window.
            var bytes=global::System.IO.File.ReadAllBytes(MailWindowPath);
            string text=Encoding.UTF8.GetString(bytes);
            var bindings=Regex.Matches(text,@"(?m)^  - key: effectParticles\r?\n    component: \{fileID: (-?\d+)\}");
            if(bindings.Count!=1)throw new InvalidOperationException("Expected one Mail effectParticles binding.");
            string parentId=bindings[0].Groups[1].Value;
            const string fieldPattern=@"(?m)^  m_Anchor(?<field>Min|Max): \{x: (?<x>[-+\d.eE]+), y: (?<y>[-+\d.eE]+)\}";
            int count=0;
            string migrated=Regex.Replace(text,@"(?ms)^--- !u!224 &(-?\d+)\r?\n.*?(?=^--- |\z)",doc=>
            {
                if(!Regex.IsMatch(doc.Value,@"(?m)^  m_Father: \{fileID: "+parentId+@"\}\r?$"))return doc.Value;
                count++;
                var fields=Regex.Matches(doc.Value,fieldPattern).Cast<Match>().ToArray();
                if(fields.Length!=2||fields.Select(field=>field.Groups["field"].Value).Distinct().Count()!=2)
                    throw new InvalidOperationException("Mail particle anchor fields differ from the expected pool.");
                return Regex.Replace(doc.Value,fieldPattern,field=>
                {
                    float x=float.Parse(field.Groups["x"].Value,CultureInfo.InvariantCulture);
                    float y=float.Parse(field.Groups["y"].Value,CultureInfo.InvariantCulture);
                    if(x!=.5f||(y!=.767f&&y!=.5f))
                        throw new InvalidOperationException("Mail particle origin differs from the declared source point.");
                    int start=field.Groups["y"].Index-field.Index;
                    return field.Value.Substring(0,start)+"0.5"+field.Value.Substring(start+field.Groups["y"].Length);
                });
            });
            if(count!=210)throw new InvalidOperationException("Expected exactly210 original Mail particles.");
            var output=Encoding.UTF8.GetBytes(migrated);
            if(bytes.SequenceEqual(output))return;
            global::System.IO.File.WriteAllBytes(MailWindowPath,output);
            AssetDatabase.ImportAsset(MailWindowPath,ImportAssetOptions.ForceSynchronousImport);
        }
        private static RectTransform BuildMailEntry()
        {
            var root = Root("MailEntry"); root.anchorMin=root.anchorMax=Vector2.one*.5f; root.sizeDelta = new Vector2(59,66)*1.5f;
            var button = Button(root, MailArt("cm_hud_top_btn_mail"), Color.white);
            PressSprites(button, MailArt("cm_hud_top_btn_mail"), MailArt("cm_hud_top_btn_mail_p"));
            var (counter,count)=BuildMailEntryBadge(root);
            button.FeedbackSound=GameUiFeedback.Sound.Silent;var audio=root.gameObject.AddComponent<AudioSource>();audio.playOnAwake=false;audio.clip=Load<AudioClip>(MailRes+"Sounds/MailOpen.wav");Bind(root,("button",button),("count",count),("counter",counter.gameObject),("audio",audio));return root;
        }
        [Serializable] private sealed class MailParticleFile { public MailParticleEmitter[] emitters; }
        [Serializable] private sealed class MailParticleEmitter { public float emissionRate,duration; public string textureFileName; }
        private static (int Count,string Texture)[] MailEffectParticleDataForEditor() => JsonUtility.FromJson<MailParticleFile>(File.ReadAllText(MailRes+"reward-particles.json")).emitters.Select(e=>((int)Math.Ceiling(e.emissionRate*e.duration),"fx_"+Path.GetFileNameWithoutExtension(e.textureFileName))).ToArray();
        private static IEnumerable<(string Id,Sprite Image)> MailArtwork()
        {
            var source=Newtonsoft.Json.Linq.JObject.Parse(Load<TextAsset>(MailRes+"mail-source.json").text);
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var row in source["assets"] ?? throw new InvalidDataException("Mail source artwork manifest is missing."))
            {
                string id=(string)row["id"],path=(string)row["path"];
                if(string.IsNullOrEmpty(path)||!path.EndsWith(".png",StringComparison.OrdinalIgnoreCase)||id=="RewardTitleFrames"||id=="SingleRewardFrames")continue;
                if(string.IsNullOrEmpty(id)||!ids.Add(id))throw new InvalidDataException("Mail artwork identity is missing or duplicated: "+id);
                yield return (id,id == "bottle" ? KnowledgeBottleArt.Item : Load<Sprite>(path));
            }
        }
        private static void SetLetterDim(Image shade)
        {
            // Only the letter uses the edge-weighted backdrop. Reward and tooltip
            // layers use separate source artwork and have their own coverage.
            shade.sprite = MailArt("Panels/Dim");
            shade.type = Image.Type.Simple;
            shade.color = Color.white;
            SourceOverlay.Apply(shade);
        }

        public static void InstallLetterDim()
        {
            var root = PrefabUtility.LoadPrefabContents(MailWindowPath);
            try
            {
                var detail = root.GetComponent<BindingMap>().Require<GameObject>("detail");
                SetLetterDim(detail.GetComponent<Image>());
                if (!PrefabUtility.SaveAsPrefabAsset(root, MailWindowPath)) throw new IOException(MailWindowPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }

        private static RectTransform BuildMailWindow()
        {
            var root = Root("MailWindow"); var keys = new List<(string Key,Object Target)>();
            void Link(string k,Object o)=>keys.Add((k,o));
            GameText Label(string key,RectTransform parent,float x,float y,float w,float h,float size=28,TextAlignmentOptions align=TextAlignmentOptions.MidlineLeft)
            { var t=Text(parent,key,null,size,x,y,w,h,Color.white,align,true);t.richText=false; Link(key,t);return t; }
            GameButton Control(string key,RectTransform parent,float x,float y,float w,float h,string art="_btn_green_r",string caption=null)
            { var r=Area(parent,key,x,y,w,h);var b=Button(r,MailArt(art),Color.white);
              string press=art=="_btn_blue_r_3"?"_btn_blue_r_p_3":art=="_btn_gold_r_2"?"_btn_gold_r_p_2":art+"_p";
              if(File.Exists(MailRes+"Textures/"+press+".png"))PressSprites(b,MailArt(art),MailArt(press));
              if(art=="_btn_green_r"){var states=b.spriteState;states.disabledSprite=MailArt("_btn_white_r_p");b.spriteState=states;}((Image)b.targetGraphic).pixelsPerUnitMultiplier=1f/1.5f;Link(key,b);
              if(caption!=null)Label(key+"Label",r,0,0,1,1,29,TextAlignmentOptions.Center).text=MailLabels.Text(caption);
              return b; }
            void Image(string key,RectTransform p,string art,float x,float y,float w,float h,bool aspect=true)
            { Link(key,Picture(p,key,MailArt(art),x,y,w,h,aspect)); }
            GameObject Layer(string key)
            { var r=Area(root,key,0,0,1,1);Paint(r,null,new Color(0,0,0,.68f),true);Link(key,r.gameObject);r.gameObject.AddComponent<CanvasGroup>();return r.gameObject; }
            SourceOverlay.ApplyBackdrop(Paint(root,MailArt("base_menu"),Color.white,true));
            root.gameObject.AddComponent<CanvasGroup>();
            var header=Area(root,"Header",0,0,1,.092f);
            Link("back",SharedHeaderBack(header));Label("title",header,.067f,0,.24f,1,36).text=MailLabels.Text("title");
            DrawNativeTopBarIcons(root);
            var balances=Area(header,"Authoritative balances",0,0,0,0);balances.anchorMin=balances.anchorMax=new Vector2(1,.5f);balances.pivot=new Vector2(1,.5f);balances.anchoredPosition=new Vector2(-457.5f,0);balances.sizeDelta=new Vector2(0,99);Link("balancesFrame",balances);
            var walletLayout=balances.gameObject.AddComponent<HorizontalLayoutGroup>();walletLayout.childAlignment=TextAnchor.MiddleRight;walletLayout.childControlWidth=walletLayout.childControlHeight=true;walletLayout.childForceExpandWidth=walletLayout.childForceExpandHeight=false;walletLayout.spacing=4f*HomeDesignScale;
            balances.gameObject.AddComponent<ContentSizeFitter>().horizontalFit=ContentSizeFitter.FitMode.PreferredSize;
            foreach(var (key,sprite) in new[]{("flags",TowerArt("token_pvpkey")),("energy",MailArt("to_stamina")),("gold",MailArt("to_gold")),("crystals",MailArt("to_crystal"))})
            {
                var token=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(HeaderTokenPrefab),balances);token.name=global::AstralOath.Client.Core.NodeLabel.Format(key);
                var bindings=token.GetComponent<BindingMap>();bindings.Require<Image>("icon").sprite=sprite;bindings.Require<GameObject>("plus").SetActive(true);
                var value=bindings.Require<GameText>("value");value.fontSize=30;value.margin=new Vector4(0,6.5f,0,0);value.richText=key=="flags"||key=="energy";
                Link(key+"Icon",bindings.Require<Image>("icon"));Link(key,value);RecordInventoryButton(token);
            }
            Paint(Area(root,"Header rule",0,.092f,1,.002f),null,new Color(1,1,1,.17f));
            var tab=Area(root,"Tabs",0,.104f,.074f,.87f);
            Image("inboxSelected",tab,"_tap_select_blue",0,0,1,.11f,false);
            Image("historySelected",tab,"_tap_select_blue",0,.12f,1,.11f,false);
            var inbox=Control("inbox",tab,0,0,1,.11f,"_box_r_list");((Image)inbox.targetGraphic).color=Color.clear;
            var history=Control("history",tab,0,.12f,1,.11f,"_box_r_list");((Image)history.targetGraphic).color=Color.clear;
            Image("inboxIcon",tab,"cm_icon_mail",.33f,.02f,.36f,.07f);
            Image("historyIcon",tab,"cm_icon_mail_log",.33f,.14f,.36f,.07f);
            Paint(Area(root,"Tab rule",.074f,.094f,.0007f,.906f),null,new Color(1,1,1,.24f));
            var scroll=Scroll(root,"Letters",.09f,.142f,.895f,.717f);Link("scroll",scroll);
            scroll.content.GetComponent<VerticalLayoutGroup>().spacing=19.5f;
            var row=Area(scroll.content,"Mail row",0,0,1,0);row.sizeDelta=new Vector2(0,168);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight=168;
            var fields=new List<(string Key,Object Target)>();
            void R(string k,Object o)=>fields.Add((k,o));
            var bg=Paint(row,MailArt("_box_r_list"),new Color32(70,84,103,255),true,true); bg.pixelsPerUnitMultiplier=1f/1.5f;
            var face=Area(row,"Face",.012f,.09f,.07f,.82f);
            var rowAvatar = NestFlatAvatar(face, false);
            R("avatar", PlaceFlatAvatarArt(rowAvatar, "portrait", MailArt("npc1010_s"), .033f, .033f, .934f, .934f));
            PlaceFlatAvatarArt(rowAvatar, "frame", CommonArt("_hero_s_frame_ally"), 0, 0, 1, 1);
            R("gm",Picture(face,"GM",MailArt("cm_icon_gm"),.56f,-.04f,.50f,.34f,true).gameObject);
            var sender=Text(row,"Sender",null,27,.087f,.13f,.49f,.29f,Mist);sender.richText=false;R("sender",sender);
            var title=Text(row,"Title",null,25,.087f,.41f,.49f,.43f,Color.white,TextAlignmentOptions.TopLeft,true);title.richText=false;R("title",title);
            Paint(Area(row,"Time divider",.62f,.12f,.001f,.72f),null,new Color(1,1,1,.15f));
            R("timeLabel",Text(row,"Time label",null,22,.631f,.20f,.125f,.24f,Mist));
            R("time",Text(row,"Time",null,25,.65f,.46f,.107f,.30f));
            Picture(row,"Timer",MailArt("cm_icon_etctime_b"),.631f,.46f,.017f,.29f,true);
            var item=Area(row,"Attachment",.756f,.105f,.068f,.79f);
            var tileMap=NestRewardItem(item,true);
            R("rewardItem",tileMap);R("icon",tileMap.Require<Image>("icon"));R("quantity",tileMap.Require<GameText>("quantity"));
            var itemButton=Button(Area(item,"Inspect",0,0,1,1),null,Color.clear);R("attachment",itemButton);
            var actionRect=Area(row,"Action",.842f,.27f,.145f,.48f);var action=Button(actionRect,MailArt("_btn_green_r"),Color.white);PressSprites(action,MailArt("_btn_green_r"),MailArt("_btn_green_r_p"));((Image)action.targetGraphic).pixelsPerUnitMultiplier=1f/1.5f;
            R("action",action);R("actionLabel",Text(actionRect,"Label",null,30,0,0,1,1,Color.white,TextAlignmentOptions.Center));
            Bind(row,fields.ToArray());Link("row",row.gameObject);row.gameObject.SetActive(false);
            Label("empty",root,.10f,.53f,.87f,.07f,26,TextAlignmentOptions.Center).color=Mist; Image("emptyIcon",root,"cm_icon_etcinfor",.52f,.475f,.03f,.04f);
            Paint(Area(root,"Footer rule",.085f,.862f,.9f,.002f),null,new Color(1,1,1,.20f));
            var sort=Control("sort",root,.09f,.902f,.139f,.055f,"_box_r_list","sort");Image("sortIcon",(RectTransform)sort.transform,"_sorting",.05f,.25f,.15f,.5f);foreach(var pair in keys)if(pair.Key=="sortLabel")Place(((GameText)pair.Target).rectTransform,.22f,0,.75f,1);
            Label("capacity",root,.43f,.89f,.40f,.075f,26,TextAlignmentOptions.MidlineRight);
            Label("historyHint",root,.09f,.89f,.70f,.09f,22);
            var allControl=Control("claimAll",root,.835f,.89f,.145f,.075f,"_btn_green_r","claimAll");Image("allArrow",(RectTransform)allControl.transform,"cm_icon_etcdown",.73f,.24f,.18f,.52f);foreach(var pair in keys)if(pair.Key=="claimAllLabel")Place(((GameText)pair.Target).rectTransform,.02f,0,.71f,1);
            var notice=CreateDirectoryToast(root);Link("messageChrome",notice);
            Link("message",notice.GetComponent<BindingMap>().Require<GameText>("message"));
            var detail=(RectTransform)Layer("detail").transform;
            SetLetterDim(detail.GetComponent<Image>());
            var close=Button(Area(detail,"Dismiss letter",0,0,1,1),null,Color.clear);Link("detailClose",close);
            var panel=Area(detail,"Letter",0,0,0,0);panel.anchorMin=panel.anchorMax=panel.pivot=Vector2.one*.5f;panel.sizeDelta=new Vector2(1440,765);panel.anchoredPosition=new Vector2(0,-15);Link("detailPanel",panel);
            var panelImg=Paint(panel,MailArt("_box_popup"),Color.white,true,true);panelImg.pixelsPerUnitMultiplier=1f/1.5f;
            var detailAvatar = NestFlatAvatar(panel, false);
            Link("detailAvatar", PlaceFlatAvatarArt(detailAvatar, "portrait", MailArt("npc1010_s"), .036f, .076f, .088f, .164f));
            PlaceFlatAvatarArt(detailAvatar, "frame", CommonArt("_hero_s_frame_ally"), .033f, .07f, .094f, .175f);
            Image("detailGm",panel,"cm_icon_gm",.086f,.067f,.045f,.055f);
            Label("detailSender",panel,.142f,.075f,.68f,.085f,34).color=Mist;
            Label("detailTime",panel,.142f,.18f,.65f,.065f,27);
            var detailItem=Control("detailAttachment",panel,.866f,.083f,.09f,.17f,"_itembg_stuff_1");Image("detailIcon",(RectTransform)detailItem.transform,"to_stamina",0,0,1,1);
            var leftBar=Picture(panel,"Ornament left",MailArt("_bar_24"),.018f,.287f,.482f,.04f);leftBar.type=UnityEngine.UI.Image.Type.Sliced;leftBar.pixelsPerUnitMultiplier=1f/1.5f;leftBar.color=new Color32(42,70,116,255);
            var mirror=Picture(panel,"Ornament right",MailArt("_bar_24"),.5f,.287f,.482f,.04f);mirror.type=UnityEngine.UI.Image.Type.Sliced;mirror.pixelsPerUnitMultiplier=1f/1.5f;mirror.color=new Color32(42,70,116,255);mirror.rectTransform.localScale=new Vector3(-1,1,1);
            var bodyScroll=Scroll(panel,"Letter body",.035f,.36f,.93f,.39f);var body=Label("detailBody",bodyScroll.content,0,0,1,1,27,TextAlignmentOptions.TopLeft);body.color=new Color32(163,163,163,255);body.overflowMode=TextOverflowModes.Overflow;
            Control("detailClaim",panel,.35f,.81f,.30f,.105f,"_btn_green_r","receive");
            MailLetterAuthor.ConfigureNew(panel);
            var confirm=(RectTransform)Layer("confirmation").transform;
            var confirmation=SourceConfirmation(confirm,"Confirm",0,.285f,1,.43f);
            foreach(var key in new[]{"Title","Body"}){var text=confirmation.Require<GameText>(key=="Title"?"title":"body");text.text=MailLabels.Text("confirm"+key);Link("confirm"+key,text);}
            Link("confirmCancel",confirmation.Require<GameButton>("cancel"));Link("confirmOk",confirmation.Require<GameButton>("confirm"));
            var cancelLabel=confirmation.Require<GameText>("cancelLabel");cancelLabel.text=MailLabels.Text("cancel");Link("confirmCancelLabel",cancelLabel);
            var confirmLabel=confirmation.Require<GameText>("confirmLabel");confirmLabel.text=MailLabels.Text("confirm");Link("confirmOkLabel",confirmLabel);
            RecordInventoryButton(confirmation.gameObject);
            var reward=(RectTransform)Layer("reward").transform;
            var rewardDim=reward.GetComponent<Image>();rewardDim.color=new Color32(0,0,0,127);SourceOverlay.Apply(rewardDim);
            var rewardButton=Button(Area(reward,"Dismiss rewards",0,0,1,1),null,Color.clear);Link("rewardClose",rewardButton);
            var rewardPanel=Area(reward,"Reward",0,119f/720f,1,474f/720f);
            var rewardSurface=Paint(rewardPanel,null,Color.white,false,true);ResultBannerArt.Apply(rewardSurface);
            var titleInk=FontOutlinePreset(Common+"Materials/RewardTitle.mat",font,Color.white,.18f);
            var rewardTitle=Label("rewardTitle",rewardPanel,.12f,.035f,.76f,.12f,50*.63f*1.5f,TextAlignmentOptions.Center);
            rewardTitle.fontSharedMaterial=titleInk;rewardTitle.text=MailLabels.Text("rewardTitle");
            void RewardRule(Image image,float height,byte opacity)
            {
                var rect=image.rectTransform;float middle=(rect.anchorMin.y+rect.anchorMax.y)*.5f;
                rect.anchorMin=new Vector2(rect.anchorMin.x,middle);rect.anchorMax=new Vector2(rect.anchorMax.x,middle);rect.sizeDelta=new Vector2(0,height);
                ResultBannerArt.Rule(image,opacity);
            }
            var titleRule=Picture(rewardPanel,"Title rule",MailArt("_bar_23"),.285f,.165f,.43f,.015f);RewardRule(titleRule,12*1.5f,127);
            var bodyInk=Load<Material>(Common+"Materials/RoundCaption.mat");
            var countInk=RewardTextInk("RewardCount");
            var rewardBody=Label("rewardBody",rewardPanel,.15f,.24f,.70f,.08f,24*.76f*1.5f,TextAlignmentOptions.Center);
            rewardBody.color=new Color32(180,180,180,255);rewardBody.fontSharedMaterial=bodyInk;
            var rewards=Area(rewardPanel,"Items",.22f,.43f,.56f,.25f);Link("rewardItems",rewards);
            for(int i=0;i<20;i++)
            {var tile=Area(rewards,"Reward "+i,0,0,.105f,1);Link("rewardTile"+i,tile.gameObject);Paint(tile,MailArt("_itembg_stuff_1"),Color.white);Link("rewardIcon"+i,Picture(tile,"Icon",null,0,0,1,1,true));var rewardCount=Label("rewardQuantity"+i,tile,0,.70f,1,.36f,29,TextAlignmentOptions.Bottom);rewardCount.fontSharedMaterial=countInk;rewardCount.enableAutoSizing=true;rewardCount.fontSizeMin=16;rewardCount.fontSizeMax=29;rewardCount.enableWordWrapping=false;}
            var coverCard=Area(rewardPanel,"Illustration card",0,0,0,0);coverCard.anchorMin=coverCard.anchorMax=coverCard.pivot=new Vector2(.5f,.471f);coverCard.sizeDelta=new Vector2(337.5f,222);Link("rewardCoverCard",coverCard.gameObject);
            var coverMask=Area(coverCard,"Original illustration viewport",4f/225,12.5f/148,217f/225,123f/148);coverMask.gameObject.AddComponent<RectMask2D>();
            var coverImage=Picture(coverMask,"Cover",MailArt("cover_gm_gift"),0,0,1,1);Link("rewardCover",coverImage);var coverFit=coverImage.gameObject.AddComponent<AspectRatioFitter>();coverFit.aspectMode=AspectRatioFitter.AspectMode.EnvelopeParent;coverFit.aspectRatio=2400f/1080f;coverImage.rectTransform.localScale=Vector3.one*1.1f;
            Picture(coverCard,"Original card frame",MailArt("_frame_s"),0,0,1,1);
            var closeRule=Picture(rewardPanel,"Close rule",MailArt("_bar_2"),.2835f,.792f,.433f,.012f);RewardRule(closeRule,10*1.5f,51);
            var closeInk=RewardTextInk("MailClose");
            var closeLabel=Label("rewardCloseLabel",rewardPanel,.25f,.8275f,.5f,.08f,24*.83f*1.5f,TextAlignmentOptions.Center);
            closeLabel.text=MailLabels.Text("clickClose");closeLabel.color=new Color32(255,255,255,102);closeLabel.fontSharedMaterial=closeInk;
            var closeArrow=Picture(rewardPanel,"Close arrow",Load<Sprite>(Common+"Textures/FeatureNotice/cm_icon_etcarrow.png"),.5f,.925f,0,0,true);
            closeArrow.rectTransform.sizeDelta=new Vector2(22.5f,15)*1.5f;closeArrow.color=new Color32(255,255,255,102);
            var fxTitle=Area(reward,"Original title flash",0,.068f,1,.333f).gameObject.AddComponent<RawImage>();fxTitle.texture=Load<Texture2D>(MailRes+"Textures/RewardTitleFrames.png");fxTitle.material=Load<Material>(Common+"Materials/UiTouchPulse.mat");fxTitle.raycastTarget=false;fxTitle.enabled=false;Link("effectTitle",fxTitle);
            var fxParticles=Area(reward,"Original reward particles",0,0,1,1);Link("effectParticles",fxParticles);
            int particleIndex=0;
            foreach(var emitter in MailEffectParticleDataForEditor())
            {for(int i=0;i<emitter.Count;i++){var spark=Area(fxParticles,"Particle "+particleIndex++,0,0,0,0);spark.anchorMin=spark.anchorMax=Vector2.one*.5f;spark.pivot=new Vector2(.5f,.767f);var image=Paint(spark,MailArt(emitter.Texture),Color.white);image.material=Load<Material>(Common+"Materials/SourceAdditive.mat");image.raycastTarget=false;image.enabled=false;}}
            var single=(GameObject)PrefabUtility.InstantiatePrefab(Load<GameObject>(SingleItemRewardPath),root);var singleMap=single.GetComponent<BindingMap>();
            Link("singleReward",single);Link("singleEffect",singleMap.Require<Image>("effect"));Link("singleIcon",singleMap.Require<Image>("icon"));
            Link("singleQuantity",singleMap.Require<GameText>("quantity"));Link("singleKind",singleMap.Require<GameText>("kind"));Link("singleText",singleMap.Require<GameText>("text"));
            var tooltip=(RectTransform)Layer("tooltip").transform;
            var tooltipDim = tooltip.GetComponent<Image>();
            if (tooltipDim) { tooltipDim.color = Color.clear; tooltipDim.raycastTarget = false; }
            var sharedTooltip = NestItemTooltip(tooltip);
            foreach (var key in new[] {"tooltipClose","tooltipPanel","tooltipItemBackground","tooltipIcon","tooltipKind",
                "tooltipName","tooltipBody","tooltipOwnedFrame","tooltipOwned"})
                Link(key,sharedTooltip.Require<Object>(key));
            var artRoot=Area(root,"Artwork",0,0,0,0);
            foreach(var art in MailArtwork())
                Link("art_"+art.Id,Picture(artRoot,art.Id,art.Image,0,0,1,1));
            artRoot.gameObject.SetActive(false);
            var audio=root.gameObject.AddComponent<AudioSource>();audio.playOnAwake=false;Link("audio",audio);
            foreach(string name in new[]{"MailOpen","SingleReward","BundleReward","RewardTitle"}) { var cue=Area(root,"Audio "+name,0,0,0,0).gameObject.AddComponent<AudioSource>();cue.playOnAwake=false;cue.clip=Load<AudioClip>(MailRes+"Sounds/"+name+".wav");Link("sound_"+name,cue); }
            foreach(string name in new[]{"UiConfirm","UiBlocked"}) { var cue=Area(root,"Audio "+name,0,0,0,0).gameObject.AddComponent<AudioSource>();cue.playOnAwake=false;cue.clip=Load<AudioClip>(Common+"Sounds/"+name+".wav");Link("sound_"+name,cue); }
            foreach(string key in new[]{"detail","confirmation","reward","tooltip","singleReward"})
            {foreach(var pair in keys)if(pair.Key==key)((GameObject)pair.Target).SetActive(false);}
            Bind(root,keys.ToArray());MailAnchorAuthor.Configure(root.GetComponent<BindingMap>());return root;
        }
    }
}
