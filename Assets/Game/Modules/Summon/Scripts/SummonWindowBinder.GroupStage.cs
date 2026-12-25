using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Summon
{
    public sealed partial class SummonWindowBinder
    {
        private readonly List<HeroRosterPortrait> groupPortraits = new();
        private RectTransform groupStage, groupPicker;
        private RectTransform centerPortrait, centerInfo;
        private readonly GameObject[] groupUnowned = new GameObject[3];
        private const float PortraitY = -151, InfoY = -135, ChoiceLift = 88;
        private Vector2 originalBatch;
        private GameText groupClock, groupBalance;
        private Image groupClockIcon;
        private RectTransform groupShopButton;
        private Texture2D groupFade;
        private string trio;
        private bool groupIsClosing;
        private readonly List<GameObject> drawLocks = new();

        // parent 是头像、卡池标题或已选栏，y、scale 是局部纵坐标与缩放倍数。返回 GameObject，用于复用时切换限定标记。
        private GameObject GroupRibbon(Transform parent,float y=39,float scale=1)
        {
            var flag=GroupImage(parent,"LimitedFlag",presentation.selectionRibbon,0,y,124,39);
            flag.rectTransform.localScale=new Vector3(scale,-scale,1);
            var label=GroupLabel(flag.transform,"Limited",L("group.limited"),16,0,-3,112,22);
            label.rectTransform.localScale=new Vector3(1,-1,1);
            return flag.gameObject;
        }

        // 刷新组合池入口。SummonBanner pool 是当前行报价，Image image 为已有裁切框内的海报，bool selected 为选中态。
        // 返回 bool，组合池已处理时跳过单角色横幅流程。
        private bool PaintGroupTab(SummonBanner pool, Image image, bool selected)
        {
            var title = image.transform.Find("GroupTab");
            var glow = image.transform.Find("GroupTabGlow");
            if (glow) glow.gameObject.SetActive(pool.group != null);
            if (title) title.gameObject.SetActive(pool.group != null);
            if (pool.group == null) return false;
            images.Clear(image);
            image.sprite = presentation.groupBeach;
            image.enabled = true;
            image.preserveAspect = false;
            image.color = selected ? Color.white : new Color32(179, 183, 203, 255);
            if (!title)
            {
                GroupImage(image.transform,"GroupTabGlow",presentation.groupLight,0,0,245,118).color = new Color32(255,186,233,115);
                var caption = GroupLabel(image.transform,"GroupTab",L("group.tab"),31,0,-8,265,111);
                GroupRibbon(caption.transform,44,.84f);
                caption.lineSpacing = -6;
                caption.fontStyle = FontStyles.Bold;
                caption.enableVertexGradient = true;
                caption.colorGradient = new VertexGradient(Color.white,Color.white,new Color32(255,121,197,255),new Color32(255,169,228,255));
            }
            return true;
        }

        // 更新组合池舞台。SummonGroup group 为空时恢复原卡池，bool mainVisible 指示主舞台是否可见。
        // 返回 void，只有已选名单或兑换期发生变化时重建三人海报，价格仍由公共购买控件管理。
        private void LayoutGroup(SummonGroup group, bool mainVisible)
        {
            var batch = (RectTransform)view.Button("ten").transform;
            if (group == null)
            {
                ClearGroupStage();
                return;
            }
            var choices = group.heroIds ?? Array.Empty<string>();
            string key = string.Join("/", choices);
            if (groupStage && (trio != key || groupIsClosing != group.shopOnly)) ClearGroupStage();
            if (!groupStage)
            {
                originalBatch = batch.anchoredPosition;
                trio = key;
                groupIsClosing = group.shopOnly;
                var parent = view.Panel("mainPage").transform;
                groupStage = GroupBox(parent, "GroupStage", 0, 0, 1280, 720);
                float stageScale = Mathf.Min(1.5f, ((RectTransform)parent).rect.width/1280f);
                groupStage.localScale = Vector3.one * stageScale;
                groupStage.sizeDelta = new Vector2(1280, 1080/Mathf.Max(.1f,stageScale));
                groupStage.SetSiblingIndex(view.Panel("upBackdrop").transform.GetSiblingIndex()+1);
                var beach = GroupImage(groupStage, "Shore", presentation.groupBeach, 0, 0, 1600,720);
                var fit = beach.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = 1600f/720;
                float width = Mathf.Max(1280, ((RectTransform)parent).rect.width/1.5f);
                if (width > 1600) { beach.rectTransform.sizeDelta = new Vector2(width,width*.45f); fit.enabled = false; }
                if (choices.Length == 3) PaintTrio(group);
                else
                {
                    var logo = GroupBox(groupStage,"CustomTitle",92,131,648,183);
                    logo.localRotation = Quaternion.Euler(0,0,3);
                    GroupRibbon(logo,79,1.65f);
                    var logoText = GroupLabel(logo,"Title",L("group.title"),85,0,2,630,116);
                    logoText.fontStyle = FontStyles.Bold | FontStyles.Italic;
                    logoText.enableVertexGradient = true;
                    logoText.colorGradient = new VertexGradient(Color.white,new Color32(255,244,250,255),
                        new Color32(78,225,255,255),new Color32(255,114,207,255));
                    for (int i=0;i<6;i++)
                    {
                        float side = i<3?-1:1;
                        float size = i%3==0?48:18;
                        var sparkle = GroupBox(logo,"Glint"+i,side*(280+(i%3)*25),i%3==1?21:-16,size,size)
                            .gameObject.AddComponent<RawImage>();
                        sparkle.raycastTarget=false;
                        sparkle.texture=presentation.resultStar;
                        sparkle.material=presentation.resultAdditive;
                    }
                    var call = GroupLabel(groupStage,"Invitation",L("group.invite"),33,92,-47,660,115);
                    call.fontStyle = FontStyles.Italic | FontStyles.Bold;
                }

                var shop = GroupImage(groupStage,"GroupShopButton",presentation.groupBalloon,497,236,233,75);
                shop.type = Image.Type.Sliced;
                groupShopButton=shop.rectTransform;
                GroupTap(shop, _ => { ShowGroupShop(); return Task.CompletedTask; });
                GroupImage(shop.transform,"Coin",presentation.groupCoin,-76,9,45,45);
                groupBalance=GroupLabel(shop.transform,"Balance","",21,-76,-20,85,31);
                groupBalance.fontStyle=FontStyles.Bold;
                groupBalance.fontSharedMaterial=groupBalance.font.material;
                groupBalance.color=new Color32(33,33,33,255);
                GroupImage(shop.transform,"Rule",null,-38,0,1,52).color = new Color(0,0,0,.2f);
                var label=GroupLabel(shop.transform,"Currency",L("group.coin"),16,34,13,145,24);
                label.fontSharedMaterial = label.font.material;
                label.color = new Color32(104,64,26,255);
                shop.color = new Color32(255,246,222,255);
                var visit=GroupLabel(shop.transform,"Visit",L("group.shoplink"),18,36,-13,106,29);
                visit.fontSharedMaterial = visit.font.material;
                visit.color = new Color32(64,120,20,255);
                GroupImage(shop.transform,"Arrow",presentation.groupArrow,-17,-13,16,19).color=new Color32(59,122,13,255);

                groupPicker = (RectTransform)GroupButton(groupStage,"GroupChoose",L("group.choose"),true,94,-169,295,71,
                    _ => ShowGroupPicker()).transform;
                GroupImage(groupStage,"ClockShade",presentation.groupLight,94,-249,565,51).color=new Color32(0,0,0,183);
                groupClock = GroupLabel(groupStage,"Clock","",19,105,-249,502,39);
                var timer=view.Panel("eventTimerRow").GetComponentInChildren<Image>(true);
                groupClockIcon=GroupImage(groupStage,"ClockIcon",timer.sprite,0,-249,22,22);
                groupClockIcon.preserveAspect=true;
                foreach (string buttonKey in new[]{"single","ten"})
                {
                    var anchor=view.Button(buttonKey).transform;
                    var padlock=GroupImage(anchor,"Locked",presentation.groupLock,0,0,66,66);
                    padlock.preserveAspect=true;
                    drawLocks.Add(padlock.gameObject);
                }
            }
            view.Button("settings").gameObject.SetActive(false);
            batch.anchorMin = batch.anchorMax = new Vector2(.5f,0);
            batch.anchoredPosition = new Vector2(93*1.5f,originalBatch.y);
            var single=(RectTransform)view.Button("single").transform;
            single.anchorMin = single.anchorMax = batch.anchorMax;
            bool trioMode = choices.Length == 3;
            float extent = ((RectTransform)groupStage.parent).rect.width / 3f;
            groupStage.localScale=Vector3.one * Mathf.Min(1.5f, extent*3/1280);
            groupShopButton.anchoredPosition = new Vector2(Mathf.Max(640,extent)-(trioMode ? 168:143),236);
            groupShopButton.localScale = Vector3.one * (trioMode ? 1.08f:1f);
            groupBalance.text = group.coins.ToString();
            bool canChoose = !group.locked && !group.shopOnly;
            groupPicker.gameObject.SetActive(canChoose);
            // 首抽回执会保留三人的编号，只更新锁定状态。直接重排中间一栏，保留已载入的角色。
            if (trioMode)
            {
                var acquired=state.acquiredWishIds ?? state.ownedWishIds ?? Array.Empty<string>();
                for(int i=0;i<groupUnowned.Length;i++)groupUnowned[i].SetActive(!acquired.Contains(choices[i]));
                float lift = canChoose ? ChoiceLift : 0;
                centerPortrait.anchoredPosition = new Vector2(centerPortrait.anchoredPosition.x, PortraitY+lift);
                centerInfo.anchoredPosition = new Vector2(centerInfo.anchoredPosition.x, InfoY+lift);
            }
            foreach (var padlock in drawLocks) padlock.SetActive(!GroupReady(Banner));
            UpdateGroupClock();
            if (mainVisible && groupPortraits.Count == 3)
                InitialPortrait = Task.WhenAll(groupPortraits.Select((actor,i)=>ShowPortrait(actor,heroes[choices[i]])));
        }

        // 无参数，返回 void。首抽前显示本地活动起止时间，锁定后使用服务器个人截止时间，兑换期单独标明。
        private void UpdateGroupClock()
        {
            if (!groupClock || Banner?.group == null) return;
            view.Panel("eventTimerRow").SetActive(false);
            var banner=Banner;
            var countdown=view.Text("eventCountdown");
            bool personal=banner.group.locked || banner.group.shopOnly;
            if (!personal && ParseServerDate(banner.startUtc,out var start) && ParseServerDate(banner.endUtc,out var end))
            {
                groupClock.text = start.ToLocalTime().ToString("yyyy/MM/dd HH:mm",CultureInfo.InvariantCulture)
                    + " - " + end.ToLocalTime().ToString("MM/dd HH:mm",CultureInfo.InvariantCulture);
            }
            else
            {
                double remaining=bannerDeadlines.TryGetValue(banner.id,out var deadline)
                    ? deadline-Time.realtimeSinceStartupAsDouble : 0;
                groupClock.text = banner.group.locked && !banner.group.shopOnly && remaining>=86400
                    ? F("group.days",TimeSpan.FromSeconds(remaining).Days)
                    : F(banner.group.shopOnly ? "group.untilShop" : "group.until",countdown.text);
            }
            groupClockIcon.color=groupClock.color=personal?new Color32(129,200,62,255):Color.white;
            groupClockIcon.rectTransform.anchoredPosition=new Vector2(
                groupClock.rectTransform.anchoredPosition.x-Mathf.Min(groupClock.preferredWidth,groupClock.rectTransform.rect.width)*.5f-15,-249);
        }

        // 创建已选三人的独立裁切区、头像、星级与配对神器。SummonGroup group 是已确认组合，返回 void。
        private void PaintTrio(SummonGroup group)
        {
            groupFade = new Texture2D(1,128,TextureFormat.RGBA32,false) { wrapMode=TextureWrapMode.Clamp };
            for (int i=0;i<128;i++) groupFade.SetPixel(0,i,new Color(.008f,.025f,.07f,.978f*Mathf.SmoothStep(1,0,Mathf.Clamp01((i-27)/98f))));
            groupFade.Apply(false,true);
            float height = groupStage.sizeDelta.y;
            float[] edges={-1050,-77,263,1050};
            float[] anchors={-230,93,428};
            float[] captions={-251,92,431};
            for (int i=0;i<3;i++)
            {
                var frame = GroupBox(groupStage,"Slice"+i,(edges[i]+edges[i+1])*.5f,0,edges[i+1]-edges[i],height);
                frame.gameObject.AddComponent<RectMask2D>();
                float x=anchors[i]-frame.anchoredPosition.x;
                // 透明立绘共用整幅海滩天空。角色骨骼自带的景物随骨骼绘制，仅裁切到本栏。
                var surface = GroupBox(frame,"Portrait",x,PortraitY,756,825).gameObject.AddComponent<RawImage>();
                if (i==1) centerPortrait=surface.rectTransform;
                surface.raycastTarget=false;
                var actor=new HeroRosterPortrait(surface,896,positionOffset:12000+i*1000,framing:.87f,headFocus:.23f,matchSurfaceAspect:true);
                actor.Attach(characterArt,screen);
                Canvas.willRenderCanvases += actor.Tick;
                groupPortraits.Add(actor);
            }
            var shade = GroupBox(groupStage,"Shade",0,73-height*.25f,2200,146+height*.5f).gameObject.AddComponent<RawImage>();
            shade.texture=groupFade;
            shade.raycastTarget=false;
            for (int i=0;i<3;i++)
            {
                var hero=heroes[group.heroIds[i]];
                var pair=group.candidates.First(c=>c.heroId==hero.id);
                if (i>0)
                {
                    var divider=GroupImage(groupStage,"Divider",presentation.groupDivider,edges[i],98,489,14);
                    divider.rectTransform.localRotation=Quaternion.Euler(0,0,90);
                    divider.color=new Color32(255,225,161,255);
                }
                var labels=GroupBox(groupStage,"PairInfo"+i,captions[i],InfoY,300,168);
                if (i==1) centerInfo=labels;
                GroupImage(labels,"CaptionShade",presentation.groupLight,0,3,453,272).color=new Color32(1,2,8,166);
                var target=GroupImage(labels,"Hero",null,0,34,283,107);
                target.color=Color.clear;
                GroupTap(target,ct=>OpenInformation?.Invoke(true,hero.id,ct)??Task.CompletedTask);
                var badge=GroupImage(labels,"New",presentation.groupBlack,0,78,90,27);
                badge.type=Image.Type.Sliced;
                GroupLabel(badge.transform,"Unowned",L("wish.unowned_badge"),17,0,0,88,28);
                groupUnowned[i]=badge.gameObject;
                GroupLabel(labels,"HeroName",hero.name,22,25,43,274,43,TextAlignmentOptions.Left).fontStyle=FontStyles.Bold;
                GroupImage(labels,"Role",hero.role,-100,9,26,26).preserveAspect=true;
                GroupImage(labels,"Element",hero.cardElement ?? hero.element,-71,9,26,26).preserveAspect=true;
                var stars=GroupBox(labels,"Grade",-4,9,99,28);
                var avatar=view.MoonAvatar("");
                for(int n=0;n<5;n++) GroupImage(stars,"Star",null,(n-2)*17,0,26,26).preserveAspect=true;
                HeroGradeStars.Show(stars,5,0,avatar.Require<Image>("gold").sprite,avatar.Require<Image>("awakened").sprite);
                var icon=GroupImage(labels,"Artifact",null,15,-48,254,62);
                icon.color=Color.clear;
                GroupTap(icon,ct=>OpenInformation?.Invoke(false,pair.artifactId,ct)??Task.CompletedTask);
                GroupAvatar(icon.transform,"Emblem",pair.artifactId,true,null,-99,0,56);
                GroupLabel(labels,"ArtifactName",Name("artifact",pair.artifactId),17,50,-48,198,50,TextAlignmentOptions.Left);
            }
        }

        // 退出活动或替换组合时释放渲染资源，并恢复公共单抽、十连的原锚点。无参数，返回 void。
        private void ClearGroupStage()
        {
            if (!groupStage) return;
            groupStage.gameObject.SetActive(false);
            foreach (var actor in groupPortraits)
            {
                Canvas.willRenderCanvases -= actor.Tick;
                actor.Dispose();
            }
            groupPortraits.Clear();
            foreach (var padlock in drawLocks) if(padlock) { padlock.SetActive(false); Object.Destroy(padlock); }
            drawLocks.Clear();
            var batch = (RectTransform)view.Button("ten").transform;
            var single = (RectTransform)view.Button("single").transform;
            batch.anchorMin = batch.anchorMax = single.anchorMin = single.anchorMax = new Vector2(1,0);
            batch.anchoredPosition=originalBatch;
            view.Button("settings").gameObject.SetActive(true);
            if (groupFade) Object.Destroy(groupFade);
            Object.Destroy(groupStage.gameObject);
            groupStage=null;
            centerPortrait=centerInfo=null;
            Array.Clear(groupUnowned,0,groupUnowned.Length);
            groupClock=null;
            groupClockIcon=null;
        }
    }
}
