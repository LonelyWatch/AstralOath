using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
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
        private Vector2 originalBatch;
        private GameText groupClock, groupBalance;
        private RectTransform groupShopButton;
        private Texture2D groupFade;
        private string trio;
        private bool groupIsClosing;
        private readonly List<GameObject> drawLocks = new();

        // 刷新组合池入口。SummonBanner pool 是当前行报价，Image image 为已有裁切框内的海报，bool selected 为选中态。
        // 返回 bool，组合池已处理时跳过单角色横幅流程。
        private bool PaintGroupTab(SummonBanner pool, Image image, bool selected)
        {
            var title = image.transform.Find("GroupTab");
            if (title) title.gameObject.SetActive(pool.group != null);
            if (pool.group == null) return false;
            images.Clear(image);
            image.sprite = presentation.groupBeach;
            image.enabled = true;
            image.preserveAspect = false;
            image.color = selected ? Color.white : new Color32(179, 183, 203, 255);
            if (!title)
            {
                var caption = GroupLabel(image.transform,"GroupTab",L("group.tab"),32,0,0,265,76);
                caption.fontStyle = FontStyles.Bold;
                caption.enableVertexGradient = true;
                caption.colorGradient = new VertexGradient(Color.white,Color.white,new Color32(255,171,226,255),new Color32(125,235,255,255));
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
                    var tag = GroupImage(logo,"Ribbon",presentation.groupWhite,0,79,205,41);
                    tag.type = Image.Type.Sliced;
                    tag.color = new Color32(114,48,168,248);
                    var limited = GroupLabel(logo,"Limited",L("group.limited"),25,0,80,182,40);
                    limited.fontStyle = FontStyles.Italic | FontStyles.Bold;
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
                GroupImage(shop.transform,"Coin",presentation.groupCoin,-76,7,58,58);
                groupBalance=GroupLabel(shop.transform,"Balance","",21,-76,-20,85,31);
                groupBalance.fontStyle=FontStyles.Bold;
                GroupImage(shop.transform,"Rule",null,-38,0,1,52).color = new Color(0,0,0,.2f);
                var label=GroupLabel(shop.transform,"Currency",L("group.coin"),16,34,13,145,24);
                label.fontSharedMaterial = label.font.material;
                label.color = new Color32(104,64,26,255);
                shop.color = new Color32(255,250,237,255);
                var visit=GroupLabel(shop.transform,"Visit",L("group.shoplink"),20,23,-13,106,29);
                visit.fontSharedMaterial = visit.font.material;
                visit.color = new Color32(64,120,20,255);
                GroupImage(shop.transform,"Arrow",presentation.groupArrow,88,-13,21,23).color=new Color32(59,122,13,255);

                groupPicker = (RectTransform)GroupButton(groupStage,"GroupChoose",L("group.choose"),true,92,-171,296,74,
                    _ => { ShowGroupPicker(); return Task.CompletedTask; }).transform;
                GroupImage(groupStage,"ClockShade",presentation.groupLight,92,-236,570,73).color=new Color32(0,0,0,183);
                groupClock = GroupLabel(groupStage,"Clock","",19,92,-236,522,39);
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
            groupShopButton.anchoredPosition = new Vector2(Mathf.Max(640,extent)-(trioMode ? 109:143),trioMode ? 250:236);
            groupShopButton.localScale = Vector3.one * (trioMode ? .81f:1f);
            groupBalance.text = group.coins.ToString();
            groupPicker.gameObject.SetActive(!group.locked);
            foreach (var padlock in drawLocks) padlock.SetActive(!GroupReady(Banner));
            UpdateGroupClock();
            if (mainVisible && groupPortraits.Count == 3)
                InitialPortrait = Task.WhenAll(groupPortraits.Select((actor,i)=>ShowPortrait(actor,heroes[choices[i]])));
        }

        // 同步服务器的个人活动倒计时。无参数，返回 void，兑换期明确标记不再开放抽取。
        private void UpdateGroupClock()
        {
            if (!groupClock || Banner?.group == null) return;
            view.Panel("eventTimerRow").SetActive(false);
            groupClock.text = F(Banner.group.shopOnly ? "group.untilShop" : "group.until",view.Text("eventCountdown").text);
        }

        // 创建已选三人的独立裁切区、头像、星级与配对神器。SummonGroup group 是已确认组合，返回 void。
        private void PaintTrio(SummonGroup group)
        {
            groupFade = new Texture2D(1,128,TextureFormat.RGBA32,false) { wrapMode=TextureWrapMode.Clamp };
            for (int i=0;i<128;i++) groupFade.SetPixel(0,i,new Color(.012f,.02f,.055f,.97f*Mathf.SmoothStep(1,0,Mathf.Clamp01((i-14)/108f))));
            groupFade.Apply(false,true);
            float height = groupStage.sizeDelta.y;
            float[] edges={-1050,-79,263,1050};
            float[] anchors={-230,92,422};
            for (int i=0;i<3;i++)
            {
                string id=group.heroIds[i];
                var hero=heroes[id];
                var frame = GroupBox(groupStage,"Slice"+i,(edges[i]+edges[i+1])*.5f,0,edges[i+1]-edges[i],height);
                frame.gameObject.AddComponent<RectMask2D>();
                float x=anchors[i]-frame.anchoredPosition.x;
                var bg=GroupImage(frame,"Element",presentation.groupBeach,x,0,height*1600/720,height);
                bg.color = i==0?new Color32(183,206,245,255):i==1?new Color32(251,215,235,255):new Color32(202,225,255,255);
                var surface = GroupBox(frame,"Portrait", x+(i==2?6:0),i==1?-15:i==0?-74:-128,756,825).gameObject.AddComponent<RawImage>();
                surface.raycastTarget=false;
                var actor=new HeroRosterPortrait(surface,896,positionOffset:12000+i*1000,framing:.87f,headFocus:.23f,matchSurfaceAspect:true);
                actor.Attach(characterArt,screen);
                Canvas.willRenderCanvases += actor.Tick;
                groupPortraits.Add(actor);
            }
            var shade=GroupBox(groupStage,"Shade",0,79-height*.25f,2200,160+height*.5f).gameObject.AddComponent<RawImage>();
            shade.texture=groupFade;
            shade.raycastTarget=false;
            for (int i=0;i<3;i++)
            {
                var hero=heroes[group.heroIds[i]];
                var pair=group.candidates.First(c=>c.heroId==hero.id);
                if (i>0)
                {
                    var divider=GroupImage(groupStage,"Divider",presentation.groupDivider,edges[i],43,503,14);
                    divider.rectTransform.localRotation=Quaternion.Euler(0,0,90);
                    divider.color=new Color32(204,174,126,255);
                }
                var labels=GroupBox(groupStage,"PairInfo"+i,anchors[i],i==1?-2:-84,300,168);
                var target=GroupImage(labels,"Hero",null,0,34,283,107);
                target.color=Color.clear;
                GroupTap(target,ct=>OpenInformation?.Invoke(true,hero.id,ct)??Task.CompletedTask);
                if (!(state.acquiredWishIds??state.ownedWishIds??Array.Empty<string>()).Contains(hero.id))
                {
                    var badge=GroupImage(labels,"New",presentation.groupBlack,0,78,90,27);
                    badge.type=Image.Type.Sliced;
                    GroupLabel(badge.transform,"Unowned",L("wish.unowned_badge"),17,0,0,88,28);
                }
                GroupLabel(labels,"HeroName",hero.name,31,0,43,300,47).fontStyle=FontStyles.Bold;
                GroupImage(labels,"Element",hero.element,-79,7,29,29).preserveAspect=true;
                GroupImage(labels,"Role",hero.role,-47,7,29,29).preserveAspect=true;
                for(int n=0;n<5;n++) GroupImage(labels,"Star",presentation.groupStar,-12+22*n,7,26,26);
                var artifact=artifactArt.Find(pair.artifactId);
                var icon=GroupImage(labels,"Artifact",artifact?.combatIcon,-77,-49,65,65);
                GroupTap(icon,ct=>OpenInformation?.Invoke(false,pair.artifactId,ct)??Task.CompletedTask);
                for(int n=0;n<5;n++) GroupImage(labels,"Star",presentation.groupStar,-101+12*n,-78,15,15);
                GroupLabel(labels,"ArtifactName",Name("artifact",pair.artifactId),20,48,-47,176,51,TextAlignmentOptions.Left);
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
            groupClock=null;
        }
    }
}
