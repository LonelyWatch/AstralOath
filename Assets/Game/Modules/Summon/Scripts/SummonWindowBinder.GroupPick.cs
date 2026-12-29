using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Summon
{
    public sealed partial class SummonWindowBinder
    {
        private readonly List<string> groupDraft = new(3);

        // 打开组合召唤。无参数，返回 Task，预读整批头像后一次显示；关闭放弃尚未提交的草稿。
        private async Task ShowGroupPicker()
        {
            var pool = Banner?.group;
            if (pool == null || pool.locked || pool.shopOnly) return;
            var candidates = pool.candidates.Where(p => heroes.ContainsKey(p.heroId) && artifactArt.Find(p.artifactId)!=null).ToArray();
            if (candidates.Length < 3) { notice.Show(L("group.changed"),screen); return; }
            var owner = new BindingScope(screen.Token);
            try
            {
                var faces = await characterArt.AcquireThumbnailsAsync(candidates.Select(p => p.heroId), owner);
                var info = await assets.LoadAsync<GameObject>(HeroInformation.Address, owner);
                if (screen.Token.IsCancellationRequested || pool != Banner?.group || pool.locked) return;
                groupDraft.Clear();
                groupDraft.AddRange(pool.heroIds ?? Array.Empty<string>());
                var stage = OpenGroupPanel("GroupSelect");
                groupScope.Add(owner.Dispose);
                owner = null;
                BindSelection(stage, candidates, faces, info, state.ownedWishIds, L("group.heading"), null, null);
            }
            finally { owner?.Dispose(); }
        }

        // parent 是目标容器，nodeName 为实例名，id 为图鉴编号，isArtifact 指定神器或英雄，
        // face 是英雄头像租约中的图，x、y 为中心坐标，size 为可见直径。返回 RectTransform，交互统一由外层负责。
        private RectTransform GroupAvatar(Transform parent,string nodeName,string id,bool isArtifact,Sprite face,float x,float y,float size)
        {
            var template = isArtifact ? view.WishTemplate.GetComponent<BindingMap>() : view.MoonAvatar("");
            var map = UnityEngine.Object.Instantiate(template,parent,false);
            var rect = (RectTransform)map.transform;
            rect.name = nodeName;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one*.5f;
            rect.localScale = Vector3.one;
            rect.anchoredPosition = new Vector2(x,y);
            // 预制的基准高度包含职业和星级的外扩区域。
            rect.sizeDelta = Vector2.one*(size*(isArtifact?1.19f:1.08f));
            map.gameObject.SetActive(true);
            if (isArtifact)
            {
                map.Require<GameButton>("button").enabled=false;
                map.Require<Image>("selected").enabled=false;
                map.Require<GameObject>("remove").SetActive(false);
                map.Require<Image>("heroFrame").enabled=false;
                map.Require<Image>("element").enabled=false;
                BindGroupArtifact(map,id);
            }
            else
            {
                SetImage(map.Require<Image>("face"),face);
                SetImage(map.Require<Image>("role"),heroes[id].role);
                map.Require<BindingMap>("level").gameObject.SetActive(false);
                HeroAvatarBinder.ShowStars(map,5);
            }
            foreach (var graphic in map.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget=false;
            return rect;
        }

        // map 为通用愿望单图标的绑定表，id 为神器编号。返回 void，预览、候选与召唤主页共用同一职业和徽章。
        private void BindGroupArtifact(BindingMap map,string id)
        {
            var relic=artifactArt.Find(id);
            SetImage(map.Require<Image>("icon"),relic.combatIcon);
            SetImage(map.Require<Image>("role"),heroes.Values.FirstOrDefault(h=>h.heroClass==relic.template.HeroClass)?.role);
        }

        // 绑定共用选择页。stage（RectTransform）为设计画布，entries（GroupCandidate[]）是英雄、神器或配对名单，
        // faces（CharacterThumbLease）为整批头像，owned（string[]）为持有编号，title（string）为本地化标题。
        // cancel（Action）和 choose（Action<string>）用于关闭或确认一项，两者为空时启用三选草稿。
        // potion（PotionChoice）为可选的灵药实例信息。返回 void。
        // info 为已随选人窗口加载的英雄详情预制，借用内嵌技能说明，纯神器列表不加载。
        private void BindSelection(RectTransform stage, GroupCandidate[] entries, CharacterThumbLease faces, GameObject info,
            string[] owned, string title, Action cancel, Action<string> choose, PotionChoice potion = null)
        {
            bool trio = choose == null, relicOnly = faces == null, byArtifact = relicOnly, unowned = false;
            var held = new HashSet<string>(owned ?? Array.Empty<string>());
            // 模板可重复，格子与持有实例一一对应，筛选或滚动后仍以同一对象定位。
            var instances = potion?.Heroes.Select((hero, index) => (hero, entry: entries[index]))
                .ToDictionary(pair => pair.entry, pair => pair.hero);
            BindingScope rankScope = null;
            GroupCandidate previewed = null;
            var selected = trio ? entries.FirstOrDefault(p => p.heroId == groupDraft.FirstOrDefault()) ?? entries[0] : entries[0];
            string element = null, role = null;
            var layer = (RectTransform)stage.parent;
            // 无参数，返回 void。按安全区等比缩放，留出底部关闭区。
            void Fit()
            {
                if (stage && layer) stage.localScale = Vector3.one * Mathf.Min(layer.rect.width / (trio?1280:1300), layer.rect.height / (trio?720:748));
            }
            Fit();
            Canvas.willRenderCanvases += Fit;
            groupScope.Add(() => Canvas.willRenderCanvases -= Fit);
            if (trio)
            {
                // 通用背景有透明度，底层沿用相同九切边界，隔开背后横幅与召唤按钮。
                var underlay=GroupImage(stage,"Underlay",presentation.groupFrame,0,11,1140,650);
                underlay.type=Image.Type.Sliced;
                underlay.gameObject.AddComponent<Mask>().showMaskGraphic=false;
                GroupImage(underlay.transform,"Fill",null,0,0,1140,650).color=new Color32(10,15,22,255);
            }
            var frame = GroupImage(stage,"Frame",presentation.groupFrame,0,trio?11:7,trio?1140:1146,trio?650:689);
            frame.type = Image.Type.Sliced;
            frame.color = trio ? new Color32(246,248,249,255) : new Color32(192,211,233,255);
            frame.raycastTarget = true;
            // 组合池保留通用弹板自身的蓝黑渐变和右下圆角，避免两块纯色背板盖住渐变。
            if (!trio) GroupImage(stage,"Plate",null,0,59,1126,560).color = new Color32(9,15,22,251);
            var portraitShader = relicOnly ? null : Resources.Load<Shader>(SourceAssetKey.LabelFor("AstralOathArenaDraftPortrait"));
            var clip = GroupBox(stage,"ArtClip",trio?-252:-203,trio?41:14,trio?620:712,trio?460:519);
            clip.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(66,25);
            if (trio)
            {
                GroupImage(clip,"Background",presentation.pairBackdrop,-19.5f,-10,581,440).color=new Color32(228,233,244,255);
                GroupImage(clip,"Vignette",presentation.pairVignette,0,-10,620,440).color=new Color32(8,15,21,255);
            }
            else
            {
                var sky=GroupImage(clip,"Background",view.Image("lunarSky").sprite,40,0,1000,515);
                sky.color=new Color32(104,126,169,112);
                GroupImage(clip,"Shade",presentation.groupLight,-276,38,800,870).color=new Color32(0,5,13,235);
            }
            var art = GroupImage(clip,"Artwork",null,146,0,264,410);
            art.preserveAspect = true;
            HeroRosterPortrait actor = null;
            if (!relicOnly)
            {
                // 在预览摄影机覆盖区内柔化边缘，角色的披风和发光层都按同一图集透明度衰减。
                var body = GroupBox(clip,"Portrait",trio?129:122,trio?-142:-101,708,trio?728:716).gameObject.AddComponent<RawImage>();
                body.raycastTarget = false;
                if(portraitShader)
                {
                    var mask=new Material(portraitShader) { hideFlags=HideFlags.HideAndDontSave };
                    mask.SetFloat("_SoftEffectEdges",trio ? .8f : 1);
                    mask.SetFloat("_BlendCardLight",1);
                    mask.SetFloat("_PreserveBanLight",1);
                    float end=.5f+(clip.rect.width*.5f-body.rectTransform.anchoredPosition.x)/body.rectTransform.rect.width;
                    mask.SetVector("_RightFade",new Vector4(end-.18f,end,0,0));
                    body.material=mask;
                    groupScope.Add(()=>UnityEngine.Object.Destroy(mask));
                }
                actor = new HeroRosterPortrait(body,832,positionOffset:16000,framing:trio ? 1.054f : 1.04f,headFocus:trio ? .233f : .19f,matchSurfaceAspect:true);
                actor.Attach(characterArt,groupScope);
                Canvas.willRenderCanvases += actor.Tick;
                groupScope.Add(() => { Canvas.willRenderCanvases -= actor.Tick; actor.Dispose(); });
            }
            GroupImage(clip,"TextShade",presentation.groupLight,-223,25,590,790).color = trio?new Color32(8,17,25,153):new Color32(0,5,12,160);
            if (!trio) GroupImage(clip,"BlueGlow",presentation.groupLight,-146,-137,593,450).color=new Color32(25,71,149,89);
            var left = TextAlignmentOptions.Left;
            // key 为分隔线节点名，x、y 是中心位置，width 为长度。返回 void，保留两端图案的原始比例。
            void Divider(string key,float x,float y,float width)
            {
                var line=GroupImage(stage,key,presentation.groupRule,x,y,width,12);
                line.type=Image.Type.Sliced;
                line.color=new Color32(204,215,232,117);
            }
            // 过渡色覆盖立绘的下缘，不修改角色原始纹理或影响顶部文本。
            var fade=new Texture2D(1,32,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            for(int j=0;j<fade.height;j++)
                fade.SetPixel(0,j,trio ? new Color(.069f,.18f,.318f,Mathf.SmoothStep(.82f,0,j/31f))
                    : new Color(.077f,.18f,.34f,Mathf.SmoothStep(.82f,0,j/31f)));
            fade.Apply(false,true);
            var depth=GroupBox(clip,"LowerShade",0,(trio?85:132)-clip.rect.height*.5f,clip.rect.width,trio?170:250).gameObject.AddComponent<RawImage>();
            depth.raycastTarget=false;
            depth.texture=fade;
            if (trio)
            {
                var upper=GroupBox(clip,"TopShade",0,clip.rect.height*.5f-42,clip.rect.width,85).gameObject.AddComponent<RawImage>();
                upper.raycastTarget=false;
                upper.texture=fade;
                upper.uvRect=new Rect(0,1,1,-1);
                upper.color=new Color(.44f,.32f,.25f,1);
                var side=GroupImage(clip,"SkillShadow",presentation.pairVignette,-231,0,442,466);
                side.color=new Color32(8,15,21,68);
            }
            groupScope.Add(()=>UnityEngine.Object.Destroy(fade));
            Image reviews=null;
            if (!trio&&!relicOnly)
            {
                // 项目未接入评价服务，保留灰态外观，不绑定愿望单推荐行为。
                var source=view.Button("wishRecommend");
                reviews=GroupImage(stage,"Rating",source.image.sprite,38,-183,190,51);
                reviews.type=Image.Type.Sliced;
                reviews.color=new Color32(24,28,32,231);
                var tint=new Color32(180,184,193,210);
                GroupImage(reviews.transform,"Like",source.transform.Find("Like").GetComponent<Image>().sprite,-66,0,28,29).color=tint;
                GroupLabel(reviews.transform,"Caption",L("book.rating"),20,12,0,121,38).color=tint;
            }
            GroupLabel(stage,"Heading",title,trio?25:28,trio?-392:-281,trio?297:304,trio?267:487,46,left).fontStyle = FontStyles.Bold;
            Divider("Divider",trio?-242:0,trio?268:274,trio?587:1080);
            float nameLeft=trio?-526:-510, nameY=trio?194:181, tagY=trio?236:227;
            var name = GroupLabel(stage,"Name","",trio?32:40,nameLeft+121,nameY,242,49,left);
            name.fontStyle = FontStyles.Bold;
            var row = GroupBox(stage,"Grade",0,0,116,33);
            var avatar = view.MoonAvatar("");
            for (int i=0;i<(potion==null?5:6);i++) GroupImage(row,"Star",null,(i-2)*(trio?19:21),0,30,trio?29:30).preserveAspect=true;
            HeroGradeStars.Show(row,5,0,avatar.Require<Image>("gold").sprite,avatar.Require<Image>("awakened").sprite);
            var tags = new (Image icon,GameText text)[3];
            for (int i=0;i<3;i++)
            {
                tags[i] = (GroupImage(stage,"Trait",null,0,tagY,24,24),
                    GroupLabel(stage,"Attribute","",trio?18:20,0,tagY,100,31,left));
                tags[i].icon.preserveAspect = true;
                tags[i].text.color = trio ? new Color32(168,173,179,255) : new Color32(175,187,198,255);
            }
            var intro = GroupLabel(stage,"Intro","",18,-389,112,244,75,TextAlignmentOptions.TopLeft);
            intro.enableWordWrapping = true;
            intro.color = new Color32(159,178,182,255);
            intro.lineSpacing = 4f;
            if (!relicOnly&&!trio)
                Divider("ImprintRule",-374,24,277);
            var imprint = GroupImage(stage,"Imprint",null,trio?-499:-491,trio?134:-16,trio?62:54,trio?51:54);
            var marker = GroupImage(imprint.transform,"Lock",presentation.groupLock,21,-18,22,24);
            marker.preserveAspect=true;
            var bonus = GroupLabel(stage,"Effect","",trio?16:18,trio?-386:-375,trio?131:-16,trio?140:112,70,left);
            var abilities = new (BindingMap map,HeroSkillButton view)[relicOnly?0:3];
            var inspect = GroupImage(stage,"Inspect",presentation.groupBlack,trio?-304:-285,trio?132:-16,trio?51:48,trio?54:48);
            inspect.type = Image.Type.Sliced;
            inspect.color = new Color32(93,109,138,197);
            GroupImage(inspect.transform,"Zoom",presentation.groupZoom,0,0,30,30).color=new Color32(163,169,184,240);
            // 参数 ct（CancellationToken）跟随窗口，返回 Task，显示通用英雄或神器信息。
            Task Inspect(CancellationToken ct) => potion?.Inspect != null ? potion.Inspect(instances[selected], ct) :
                OpenInformation?.Invoke(!relicOnly,
                relicOnly ? selected.artifactId : selected.heroId,ct) ?? Task.CompletedTask;
            GroupTap(inspect,Inspect);
            GroupTap(imprint,Inspect);
            GroupTap(art,Inspect);
            InspectionPanel tooltip = null;
            if (!relicOnly)
            {
                tooltip = new InspectionPanel(info.GetComponent<BindingMap>().Require<GameObject>("skillTemplate"),
                    layer, groupScope.Token);
                Canvas.willRenderCanvases += tooltip.Tick;
                groupScope.Add(() => { Canvas.willRenderCanvases -= tooltip.Tick; tooltip.Dispose(); });
            }
            for (int i=0;i<abilities.Length;i++)
            {
                float size=trio?69:79;
                var slot=GroupBox(stage,"Skill"+i,trio?-496+i*70:-468+i*82,trio?56:-128,size,size);
                var map=UnityEngine.Object.Instantiate(presentation.selectionSkill,slot,false);
                var skill=new HeroSkillButton(map);
                skill.SetRank(0);
                var button = map.Require<GameButton>("button");
                button.onClick.AddListener(()=>RunClick(Inspect,false));
                int index = i;
                var icon = map.Require<Image>("icon");
                GameLongPress hold = null;
                hold = HoldTooltipBinding.Bind(button.gameObject, groupScope, () =>
                {
                    if (busy || previewed == null || !button.IsInteractable()) return;
                    var hero = heroes[previewed.heroId];
                    if (hero.skills?.ElementAtOrDefault(index) == null) return;
                    HeroInformationBinder.ShowSkill(tooltip, icon.rectTransform, hero, index,
                        instances?[previewed].awakenings ?? 0, locale, hold, icon.sprite, skill.Rank);
                });
                abilities[i]=(map,skill);
            }
            var item = GroupImage(stage,"Paired",null,-481,-124,97,103);
            item.color=Color.clear;
            item.gameObject.SetActive(trio);
            BindingMap paired=null;
            Image contentTag=null;
            var secondary = GroupLabel(stage,"Counterpart","",17,-327,-113,194,78,left);
            if (trio)
            {
                paired=GroupAvatar(item.transform,"Emblem",entries[0].artifactId,true,null,0,0,96).GetComponent<BindingMap>();
                secondary.lineSpacing=65;
                contentTag=GroupImage(stage,"ContentTag",presentation.contentTag,7,-75,60,60);
                GroupImage(contentTag.transform,"Icon",presentation.expeditionTag,0,0,42,42).preserveAspect=true;
                GroupTap(item,ct=>OpenInformation?.Invoke(false,selected.artifactId,ct)??Task.CompletedTask);
            }
            float rosterX=trio?301:363, rosterWidth=trio?500:382, viewHeight=trio?378:430;
            if (trio)
                GroupImage(stage,"GridShade",null,310,3,rosterWidth,382).color=new Color32(9,16,24,150);
            var viewPort = GroupImage(stage,"Candidates",null,rosterX,trio?2:-11,rosterWidth,viewHeight);
            viewPort.color = trio ? Color.clear : new Color32(1,9,23,41);
            viewPort.raycastTarget = true;
            viewPort.gameObject.AddComponent<RectMask2D>();
            var scroll = viewPort.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.scrollSensitivity = 42;
            scroll.viewport = viewPort.rectTransform;
            var grid = scroll.content = GroupBox(viewPort.transform,"Roster",0,0,rosterWidth,viewHeight);
            var empty = GroupLabel(stage,"Nothing",L("group.none"),20,rosterX,0,rosterWidth,42).gameObject;
            float footerY=trio?-251:-281;
            var footer = GroupImage(stage,"SelectionBar",null,0,footerY,1131,trio?124:107);
            footer.color = trio ? Color.clear : new Color32(24,61,105,255);
            GroupImage(footer.transform,"Line",null,0,trio?62:53,1123,1).color = new Color32(134,173,209,92);

            var cells = new Dictionary<GroupCandidate,(RectTransform tile,RectTransform face,RectTransform relic,GameObject focus,GameObject picked,(Graphic graphic,Color original)[] art)>();
            var visible = new List<GroupCandidate>(entries.Length);
            float pitch = trio ? 119 : 126;
            int firstAvatar = -1;
            var avatarPool = potion == null ? null : new List<BindingMap>();
            var tabs = new GameButton[2];
            float checkX=trio?96:202, checkY=trio?222:239;
            var box=view.Button("wishUnowned").transform.Find("Checkbox").GetComponent<Image>();
            var check = GroupImage(stage,"Check",box.sprite,checkX,checkY,trio?34:31,trio?35:31);
            check.type = box.type;
            check.color = box.color;
            var tick = GroupImage(stage,"Checked",view.Image("wishUnownedCheck").sprite,checkX,checkY,29,29);
            var filterLabel = potion == null
                ? GroupLabel(stage,"OnlyUnowned",L("group.unowned"),18,checkX+106,checkY,160,42,left)
                : GroupLabel(stage,"Eligible","",18,checkX+82,checkY,193,42,left);
            filterLabel.color=trio?new Color32(166,204,210,255):new Color32(193,212,218,255);
            Divider("FilterLine",rosterX,trio?194:211,trio?470:rosterWidth);
            var hit = GroupImage(stage,"OnlyNew",null,checkX+84,checkY,206,46);
            hit.color = Color.clear;
            var selectors=new List<(Image icon,string id,bool element)>();
            GameButton confirm=null, toggle=null;
            GameText count=null, hint=null, action=null;
            var chosen = new (Image root,BindingMap face,BindingMap relic,GameObject ribbon,GameObject emptySlot)[trio?3:0];
            var thumbnails = new List<Image>();
            faces?.BeforeRelease(() => { foreach(var icon in thumbnails) if(icon) icon.sprite=null; });
            if (potion == null) GroupTap(hit,_ => { unowned=!unowned; Filter(); return Task.CompletedTask; });
            else
            {
                hit.gameObject.SetActive(false);
                check.gameObject.SetActive(false);
                tick.gameObject.SetActive(false);
            }
            if (trio)
            {
                for(int i=0;i<2;i++)
                {
                    bool second = i==1;
                    tabs[i]=GroupButton(stage,second?"GroupArtifacts":"GroupHeroes",L(second?"group.byArtifact":"group.byHero"),
                        false,190+226*i,277,228,54,_=>{ byArtifact=second; Filter(true); return Task.CompletedTask; });
                }
                GroupImage(stage,"ActionBase",presentation.groupBlack,-54,-146,194,62).type=Image.Type.Sliced;
                toggle = GroupButton(stage,"GroupToggle","",false,-54,-146,196,64,_=>Toggle(selected));
                // 满员时使用专门的灰蓝底色，避免通用按钮再次压暗提示文字。
                toggle.KeepBrightnessWhenDisabled=true;
                action = GroupLabel(toggle.transform,"Action","",22,0,1,169,52);
                action.fontStyle = FontStyles.Bold;
                GroupLabel(footer.transform,"SelectionTitle",L("group.select"),17,-507,21,70,28).color=new Color32(203,217,222,255);
                count = GroupLabel(footer.transform,"Selected","",33,-478,-12,96,41);
                for(int i=0;i<chosen.Length;i++)
                {
                    int index=i;
                    var slot=GroupBox(footer.transform,"Slot",-358+i*152,0,137,88);
                    var placeholder=GroupImage(slot,"Empty",presentation.pairSlot,0,0,137,88);
                    // 原图是单片白色轮廓，在线性空间中以底栏蓝色调和，交界处只混合一次。
                    placeholder.color=new Color32(110,149,183,45);
                    // 始终只维护三对预制，移除后复用空出的槽位，避免为整个候选池再建一套图标。
                    var strip=GroupImage(slot,"Remove",null,0,0,145,101);
                    strip.color=Color.clear;
                    GroupTap(strip,_=>Toggle(entries.First(p=>p.heroId==groupDraft[index])));
                    var small=GroupAvatar(strip.transform,"Artifact",entries[0].artifactId,true,null,36,-7,65);
                    var big=GroupAvatar(strip.transform,"Face",entries[0].heroId,false,null,-25,-8,81);
                    chosen[i]=(strip,big.GetComponent<BindingMap>(),small.GetComponent<BindingMap>(),GroupRibbon(strip.transform),placeholder.gameObject);
                    thumbnails.Add(chosen[i].face.Require<Image>("face"));
                }
                hint = GroupLabel(footer.transform,"Hint",L("group.hint"),17,319,.5f,447,94,left);
                hint.enableWordWrapping = true;
                hint.lineSpacing=9;
                count.fontStyle=FontStyles.Bold;
                GroupImage(hint.transform,"Info",view.Button("wishInfo").transform.GetChild(0).GetComponent<Image>().sprite,-248,0,29,29);
                confirm=GroupPrimary(footer.transform,"GroupConfirm",L("group.complete"),new Vector2(394,0),278,25,SaveGroupAsync);
                confirm.gameObject.AddComponent<CanvasGroup>();
            }
            else
            {
                GroupButton(stage,"Cancel",L("button.cancel"),false,-147,footerY,242,63,_=>{
                    cancel(); return Task.CompletedTask;
                }).image.sprite = presentation.groupBrown;
                confirm=GroupButton(stage,"Choose",potion == null ? L("book.choose") : locale.Resolve("bag.growth.use"),true,128,footerY,300,63,_=>{
                    choose(instances?[selected].instanceId ?? (relicOnly ? selected.artifactId : selected.heroId)); return Task.CompletedTask;
                });
            }
            GroupButton(stage,"GroupClose","×  "+L("button.close"),false,0,trio?-334:-354,220,39,ct=>{
                if(trio) return ClosePanel(ct);
                cancel(); return Task.CompletedTask;
            }).image.color = Color.clear;
            foreach (var pair in entries)
            {
                var id = relicOnly ? pair.artifactId : pair.heroId;
                var instance = instances?[pair];
                string tileName = instance != null ? "Pair" + instance.instanceId : trio ? "Pair" + id : id;
                var tile = GroupImage(grid,tileName,null,0,0,trio?154:124,trio?117:123);
                tile.color = Color.clear;
                GroupTap(tile,_=>{ selected=pair; Preview(); return Task.CompletedTask; });
                var focus = GroupImage(tile.transform,"Selection",presentation.selectionFrame,0,trio?-5:0,trio?157:125,trio?107:125);
                focus.type = Image.Type.Sliced;
                focus.fillCenter = false;
                focus.color = new Color32(237,247,235,191);
                var face = instance == null ? GroupAvatar(tile.transform,"Face",id,relicOnly,faces?.Get(id),0,0,100) : null;
                if (face && !relicOnly) thumbnails.Add(face.GetComponent<BindingMap>().Require<Image>("face"));
                RectTransform partner=null;
                GameObject picked=null;
                (Graphic graphic,Color original)[] pairArt=null;
                if (trio)
                {
                    partner = GroupAvatar(tile.transform,"Artifact",pair.artifactId,true,null,0,0,100);
                    if (pair.limited) GroupRibbon(tile.transform);
                    // 只记录组合画面，保留通用头像、星级及限定缎带各自的原色。预览框与勾选提示独立显示。
                    pairArt=tile.GetComponentsInChildren<Graphic>(true)
                        .Where(g=>g!=tile && g!=focus).Select(g=>(g,g.color)).ToArray();
                    var mark=GroupBox(tile.transform,"Picked",0,-5,86,34);
                    GroupImage(mark,"Tick",tick.sprite,-18,0,29,29);
                    GroupLabel(mark,"Chosen",L("group.select"),18,17,0,47,30).color=new Color32(124,203,35,255);
                    picked=mark.gameObject;
                    picked.SetActive(false);
                }
                cells.Add(pair,(tile.rectTransform,face,partner,focus.gameObject,picked,pairArt));
            }

            if (potion != null)
            {
                scroll.onValueChanged.AddListener(RefreshAvatars);
                groupScope.Add(() => scroll.onValueChanged.RemoveListener(RefreshAvatars));
            }

            // 参数 position 为滚动事件的归一化坐标。返回 void，实际位置由内容区换算，槽位复用时只重绑进入视口的行。
            void RefreshAvatars(Vector2 position)
            {
                const int columns = 3;
                int rows = Mathf.CeilToInt(viewHeight / pitch) + 3;
                float offset = grid.anchoredPosition.y + (grid.rect.height - viewHeight) * .5f;
                int capacity = rows * columns;
                int first = Mathf.Clamp((Mathf.FloorToInt(offset / pitch) - 1) * columns, 0, Mathf.Max(0, visible.Count - capacity));
                if (first == firstAvatar) return;
                firstAvatar = first;
                int end = Mathf.Min(visible.Count, first + capacity);
                for (int i = first; i < end; i++)
                {
                    var pair = visible[i];
                    var parent = cells[pair].tile;
                    int slot = i % capacity;
                    if (slot == avatarPool.Count)
                    {
                        var face = GroupAvatar(parent,"Face",pair.heroId,false,faces.Get(pair.heroId),0,0,100);
                        var created = face.GetComponent<BindingMap>();
                        thumbnails.Add(created.Require<Image>("face"));
                        avatarPool.Add(created);
                    }
                    else if (avatarPool[slot].transform.parent == parent && avatarPool[slot].gameObject.activeSelf) continue;
                    var map = avatarPool[slot];
                    var hero = instances[pair];
                    var art = heroes[hero.templateId];
                    map.transform.SetParent(parent, false);
                    map.gameObject.SetActive(true);
                    SetImage(map.Require<Image>("face"), faces.Get(hero.templateId));
                    SetImage(map.Require<Image>("role"), art.role);
                    HeroAvatarBinder.ShowStars(map, hero.stars, hero.awakenings);
                    var badge = map.Require<BindingMap>("level");
                    badge.gameObject.SetActive(true);
                    SetImage(badge.Require<Image>("element"), potion.LevelBackground(art.elementId));
                    HeroLevelBadgeBinder.Show(badge, hero.level);
                }
                for (int i = end - first; i < avatarPool.Count; i++)
                {
                    avatarPool[i].gameObject.SetActive(false);
                    avatarPool[i].transform.SetParent(viewPort.transform, false);
                }
            }

            var filters=GroupImage(stage,"Filters",presentation.groupPopup,338,78,400,236);
            filters.type=Image.Type.Sliced;
            filters.raycastTarget=true;
            filters.gameObject.SetActive(false);
            var rules=GroupImage(stage,"Rules",presentation.groupPopup,trio?-248:269,153,517,trio?216:128);
            rules.type=Image.Type.Sliced;
            rules.raycastTarget=true;
            var notes=GroupLabel(rules.transform,"Text",trio?string.Join("\n",Enumerable.Range(1,4).Select(i=>L("group.rule"+i))):
                potion == null ? L("book.rule") : locale.Resolve("bag.growth." + potion.Item.action),18,0,0,466,trio?178:95,left);
            notes.enableWordWrapping=true;
            rules.gameObject.SetActive(false);
            // 参数 target（GameObject）为帮助或筛选浮层。返回 Task，切换它并优先处理该层的返回事件。
            Task Popup(GameObject target)
            {
                bool show=!target.activeSelf;
                groupBack?.Invoke();
                target.SetActive(show);
                groupBack=show?()=>target.SetActive(false):null;
                return Task.CompletedTask;
            }
            var filter=GroupButton(stage,"Filter",L("group.filter"),false,trio?458:471,checkY,trio?144:140,trio?48:43,_=>Popup(filters.gameObject));
            filter.image.sprite=trio?presentation.groupBlack:presentation.groupWhite;
            var caption=filter.GetComponentInChildren<GameText>();
            caption.rectTransform.anchoredPosition=new Vector2(9,1);
            if(trio)
            {
                caption.fontSize=caption.fontSizeMax=17;
                caption.rectTransform.anchoredPosition=new Vector2(-12,1);
                caption.color=new Color32(211,215,217,255);
            }
            else
            {
                caption.fontSharedMaterial=caption.font.material;
                caption.color=new Color32(29,30,33,255);
            }
            var glyph=view.Button("wishFilter").transform.Find("FilterGlyph").GetComponent<Image>().sprite;
            GroupImage(filter.transform,"Glyph",glyph,trio?-47:-37,0,22,22).color=caption.color;
            var help=GroupButton(stage,"Help","",false,trio?-258:516,trio?297:303,45,43,_=>Popup(rules.gameObject));
            help.image.sprite=view.Button("wishInfo").image.sprite;
            help.image.color=new Color32(115,127,134,157);
            GroupImage(help.transform,"Glyph",view.Button("wishInfo").transform.GetChild(0).GetComponent<Image>().sprite,0,0,25,25)
                .color=new Color32(169,177,187,219);
            var classes = new HashSet<string>();
            foreach(var p in entries)
            {
                if(!relicOnly)classes.Add(heroes[p.heroId].heroClass);
                if(p.artifactId!=null)classes.Add(artifactArt.Find(p.artifactId).template.HeroClass);
            }
            for (int k=relicOnly?1:0;k<2;k++)
            {
                bool attr=k==0;
                var values=(attr ? entries.Select(p=>heroes[p.heroId]) : heroes.Values.Where(h=>classes.Contains(h.heroClass)))
                    .GroupBy(h=>attr?h.elementId:h.heroClass).ToArray();
                float step=Mathf.Min(57,356f/Mathf.Max(1,values.Length));
                for(int n=0;n<values.Length;n++)
                {
                    var option=values[n];
                    var rep=option.First();
                    var icon=GroupImage(filters.transform,"Choice",attr?rep.element:rep.role,(n-(values.Length-1)*.5f)*step,
                        relicOnly?32:68-k*62,43,43);
                    icon.preserveAspect=true;
                    selectors.Add((icon,option.Key,attr));
                    GroupTap(icon,_=>{
                        if(attr) element=element==option.Key?null:option.Key;
                        else role=role==option.Key?null:option.Key;
                        Filter();return Task.CompletedTask;
                    });
                }
            }
            GroupButton(filters.transform,"Clear",L("group.reset"),false,-90,-67,151,52,_=>{
                element=role=null; Filter(); return Task.CompletedTask;
            });
            GroupButton(filters.transform,"Apply",L("group.confirm"),true,90,-67,151,52,_=>Popup(filters.gameObject));
            filters.transform.SetAsLastSibling();
            rules.transform.SetAsLastSibling();
            Filter();

            // 参数 pair（GroupCandidate）为待添加或取消的组合。返回 Task，仅更新当前窗口内的草稿。
            Task Toggle(GroupCandidate pair)
            {
                if (!groupDraft.Remove(pair.heroId))
                {
                    if(groupDraft.Count>=3) { notice.Show(L("group.full"),screen); return Task.CompletedTask; }
                    groupDraft.Add(pair.heroId);
                }
                // 从已选栏移除其他组合时，继续查看刚才的候选。
                Preview();
                return Task.CompletedTask;
            }

            // bool switching 表示切换主视角。返回 void，名单一致时保持滚动位置，筛选改变名单时重新定位。
            void Filter(bool switching=false)
            {
                tick.enabled=unowned;
                foreach(var selector in selectors)
                {
                    var key=selector.element?element:role;
                    selector.icon.color=key==null||key==selector.id?Color.white:Color.gray;
                }
                if (trio)
                {
                    for(int i=0;i<tabs.Length;i++)
                    {
                        bool active=(i==1)==byArtifact;
                        tabs[i].image.sprite=active?presentation.groupWhite:presentation.groupBlack;
                        var label=tabs[i].GetComponentInChildren<GameText>();
                        label.fontStyle=FontStyles.Normal;
                        label.fontSize=label.fontSizeMax=18;
                        label.fontSharedMaterial=active?label.font.material:groupInk;
                        label.color=active?Color.black:new Color32(208,209,212,255);
                    }
                }
                bool preserveScroll=switching;
                visible.Clear();
                foreach(var p in entries)
                {
                    var hero = relicOnly ? null : heroes[p.heroId];
                    bool show=(!unowned || !held.Contains(byArtifact ? p.artifactId:p.heroId)) &&
                        (element==null || element==hero?.elementId) &&
                        (role==null || role==(byArtifact?artifactArt.Find(p.artifactId).template.HeroClass:hero.heroClass));
                    var cell = cells[p];
                    if (cell.tile.gameObject.activeSelf!=show) preserveScroll=false;
                    cell.tile.gameObject.SetActive(show);
                    if(!show)continue;
                    visible.Add(p);
                    if(!trio)continue;
                    var big = byArtifact ? cell.relic : cell.face;
                    var small = byArtifact ? cell.face : cell.relic;
                    big.localScale=Vector3.one*(byArtifact ? .86f : .88f);
                    small.localScale=Vector3.one*(byArtifact ? .68f : .65f);
                    big.anchoredPosition=new Vector2(byArtifact?-26:-24,-7);
                    small.anchoredPosition=byArtifact?new Vector2(36,-5):new Vector2(39,-8);
                    small.transform.SetSiblingIndex(1);
                    big.transform.SetSiblingIndex(2);
                }
                float height=Mathf.Max(viewHeight,pitch*((visible.Count+2)/3));
                grid.sizeDelta=new Vector2(rosterWidth,height);
                scroll.StopMovement();
                if (!preserveScroll) grid.anchoredPosition=new Vector2(0,(viewHeight-height)*.5f);
                for(int i=0;i<visible.Count;i++)
                    cells[visible[i]].tile.anchoredPosition=new Vector2((i%3-1)*(trio?158:126),height*.5f-(i/3+.5f)*pitch);
                if(visible.Count!=0)
                {
                    int active=visible.IndexOf(selected);
                    if(active<0)selected=visible[0];
                    else if(!preserveScroll && active>=9) grid.anchoredPosition += Vector2.up * Mathf.Min(height-viewHeight,(active/3-1)*pitch);
                }
                if (potion != null)
                {
                    filterLabel.text = GameText.Format(locale, "bag.growth.eligible", visible.Count);
                    firstAvatar = -1;
                    RefreshAvatars(Vector2.zero);
                }
                empty.SetActive(visible.Count==0);
                Preview();
            }

            // target 为正在预览的持有实例，ct 在换人、筛空或关闭时取消。返回 Task，仅更新当前实例的技能加点。
            async Task ReadRanksAsync(HeroInventoryItem target, CancellationToken ct)
            {
                try
                {
                    var state = await potion.Read(target.instanceId, ct);
                    if (ct.IsCancellationRequested || state?.instanceId != target.instanceId || state.heroId != target.templateId) return;
                    for (int i = 0; i < abilities.Length; i++)
                        abilities[i].view.SetRank(state.skills?.ElementAtOrDefault(i)?.rank ?? 0);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
                catch (Exception error)
                {
                    if (!ct.IsCancellationRequested) Debug.LogWarning("Potion preview failed: " + error.GetType().Name);
                }
            }

            // 无参数，返回 void。预览只切换当前立绘、技能及标识，三选页仍以英雄为主，切换神器视角不替换配对。
            void Preview()
            {
                foreach(var p in entries)
                {
                    var cell=cells[p];
                    cell.focus.SetActive(p==selected);
                    if(!trio) continue;
                    bool chosenPair=groupDraft.Contains(p.heroId);
                    if(cell.picked.activeSelf==chosenPair) continue;
                    // 直接调整图形顶点色，不在组合外沿叠加黑色方板。撤选恢复原色，反复切换不会累积变暗。
                    var shade=new Color32(79,79,79,255);
                    foreach(var (graphic,original) in cell.art)
                        graphic.color=chosenPair ? original*(Color)shade : original;
                    cell.picked.SetActive(chosenPair);
                }
                if(trio)
                {
                    for(int i=0;i<chosen.Length;i++)
                    {
                        var slot=chosen[i];
                        bool filled=i<groupDraft.Count;
                        slot.root.gameObject.SetActive(filled);
                        slot.emptySlot.SetActive(!filled);
                        if(!filled)continue;
                        string id=groupDraft[i];
                        if(slot.root.name=="Remove"+id)continue;
                        slot.root.name="Remove"+id;
                        var pair=entries.First(p=>p.heroId==id);
                        SetImage(slot.face.Require<Image>("face"),faces.Get(id));
                        SetImage(slot.face.Require<Image>("role"),heroes[id].role);
                        BindGroupArtifact(slot.relic,pair.artifactId);
                        slot.ribbon.SetActive(pair.limited);
                    }
                    count.text=F("group.count",groupDraft.Count);
                    bool ready=groupDraft.Count==3;
                    var visibility=confirm.GetComponent<CanvasGroup>();
                    visibility.alpha=ready?1:0;
                    visibility.blocksRaycasts=confirm.interactable=ready;
                    hint.gameObject.SetActive(!ready);
                    bool added=groupDraft.Contains(selected.heroId);
                    action.text=L(added?"group.remove":"group.select");
                    bool available=!empty.activeSelf && (added || !ready);
                    toggle.image.sprite=available ? presentation.groupBrown : presentation.groupWhite;
                    toggle.image.color=!available ? new Color32(93,115,148,165) :
                        added ? new Color32(207,68,70,255) : Color.white;
                    action.color=available ? Color.white : new Color32(225,230,233,255);
                    toggle.interactable=available;
                }
                else confirm.interactable=!empty.activeSelf;
                // 空名单保留查看区域的背景，但不能继续选择或查看被过滤掉的对象。
                bool hasPreview = !empty.activeSelf;
                if ((!hasPreview || previewed != selected) && tooltip?.IsOpen == true) tooltip.Hide();
                if (!hasPreview || previewed == null)
                {
                    clip.gameObject.SetActive(hasPreview);
                    name.gameObject.SetActive(hasPreview);
                    if (reviews) reviews.gameObject.SetActive(hasPreview);
                    row.gameObject.SetActive(hasPreview);
                    secondary.gameObject.SetActive(hasPreview);
                    inspect.gameObject.SetActive(hasPreview);
                    item.gameObject.SetActive(trio && hasPreview);
                    if (contentTag) contentTag.gameObject.SetActive(false);
                    if (!hasPreview)
                    {
                        intro.gameObject.SetActive(false);
                        imprint.gameObject.SetActive(false);
                        bonus.gameObject.SetActive(false);
                        foreach(var tag in tags)
                        {
                            tag.icon.gameObject.SetActive(false);
                            tag.text.gameObject.SetActive(false);
                        }
                        foreach(var icon in abilities)icon.map.gameObject.SetActive(false);
                        rankScope?.Dispose();
                        previewed=null;
                        return;
                    }
                }
                if(previewed==selected)return;
                previewed=selected;
                if (potion != null)
                {
                    var target = instances[selected];
                    HeroGradeStars.Show(row, target.stars, target.awakenings,
                        avatar.Require<Image>("gold").sprite, avatar.Require<Image>("awakened").sprite);
                    rankScope?.Dispose();
                    rankScope = new BindingScope(groupScope.Token);
                    rankScope.Add(groupScope.Add(rankScope.Dispose));
                    foreach (var ability in abilities) ability.view.SetRank(0);
                    _ = ReadRanksAsync(target, rankScope.Token);
                }
                var hero=relicOnly?null:heroes[selected.heroId];
                var relic=selected.artifactId==null?null:artifactArt.Find(selected.artifactId);
                name.text=relicOnly?relic.template.Name:hero.name;
                // 神器长名称需要独占一行，星级跟随品质标签，避免伸进右侧亮色卡画。
                name.ForceMeshUpdate();
                row.anchoredPosition = relicOnly ? new Vector2(-338,222)
                    : new Vector2(nameLeft+Mathf.Min(242,name.GetRenderedValues(false).x)+(trio?65:73),nameY-3);
                intro.gameObject.SetActive(!trio);
                imprint.gameObject.SetActive(!relicOnly);
                bonus.gameObject.SetActive(!relicOnly);
                float x=nameLeft;
                for (int n=0;n<tags.Length;n++)
                {
                    var tag=tags[n];
                    tag.icon.gameObject.SetActive(!relicOnly);
                    tag.text.gameObject.SetActive(!relicOnly||n==0);
                    if (relicOnly)
                    {
                        if(n==0)
                        {
                            tag.text.text=locale.Resolve("home.artifacts.rarity"+relic.template.Stars);
                            tag.text.rectTransform.anchoredPosition=new Vector2(-444,222);
                            tag.text.rectTransform.sizeDelta=new Vector2(138,33);
                            tag.text.color=new Color32(255,143,67,255);
                        }
                        continue;
                    }
                    tag.icon.sprite=n==0?(trio?hero.cardElement??hero.element:hero.element):n==1?hero.role:hero.zodiacIcon;
                    tag.icon.rectTransform.anchoredPosition=new Vector2(x+11,tagY);
                    tag.text.text=L("reveal."+(n==0?"element."+hero.elementId:n==1?"role."+hero.heroClass:"zodiac."+hero.zodiac));
                    tag.text.rectTransform.anchoredPosition=new Vector2(x+76,tagY);
                    x+=Mathf.Min(100,tag.text.preferredWidth)+37;
                }
                if(relicOnly)
                {
                    art.sprite=relic.card;
                    name.rectTransform.sizeDelta=new Vector2(246,47);
                    name.rectTransform.anchoredPosition=new Vector2(-390,177);
                    intro.text=relic.template.DescriptionAt(1);
                    intro.rectTransform.sizeDelta=new Vector2(246,213);
                    intro.rectTransform.anchoredPosition=new Vector2(-390,35);
                    inspect.rectTransform.anchoredPosition=new Vector2(-481,-130);
                }
                else
                {
                    actor.ShowWithFallback(hero,groupIcons,art);
                    imprint.sprite=hero.imprintFormation;
                    string release=hero.imprint?.release;
                    int max=trio && release!=null?release.LastIndexOf("SSS",StringComparison.Ordinal):-1;
                    marker.sprite=max>=0?presentation.selectionSss:presentation.groupLock;
                    marker.rectTransform.sizeDelta=max>=0?new Vector2(43,24):new Vector2(22,24);
                    imprint.color=max>=0?new Color32(250,47,37,255):new Color32(145,153,165,235);
                    bonus.color=max>=0?new Color32(251,70,47,255):new Color32(156,170,188,255);
                    bonus.text=max>=0?hero.imprint.stat.TrimEnd(' ','%')+" "+release.Substring(max+3).Trim()
                        :locale.Resolve("home.catalog.imprint.locked")+"\n"+hero.imprint?.stat+"\n"+locale.Resolve("home.catalog.imprint.bonus");
                    if(!trio)
                    {
                        try { intro.text=L("reveal."+hero.id+".intro"); }
                        catch (KeyNotFoundException) when (potion != null) { intro.text=""; }
                    }
                }
                for(int i=0;i<abilities.Length;i++)
                {
                    var skill=hero.skills?.ElementAtOrDefault(i);
                    var ability=abilities[i];
                    ability.map.gameObject.SetActive(skill?.id!=null);
                    ability.view.SetSoulCost(skill?.burnCost);
                    if(skill?.id!=null)groupIcons.Skill(ability.map.Require<Image>("icon"),hero.id,skill.id);
                }
                if(trio)
                {
                    BindGroupArtifact(paired,selected.artifactId);
                    contentTag.gameObject.SetActive(presentation.expeditionHeroes?.Contains(selected.heroId)==true);
                    secondary.text="<color=#FF945A>"+locale.Resolve("home.artifacts.rarity"+relic.template.Stars)+"</color>\n"+relic.template.Name;
                }
                else
                {
                    secondary.rectTransform.anchoredPosition=new Vector2(-249,-201);
                    secondary.rectTransform.sizeDelta=new Vector2(515,36);
                    secondary.color=new Color32(255,214,126,255);
                    secondary.text = potion != null ? locale.Resolve("bag.growth." + potion.Item.action) :
                        held.Contains(relicOnly?selected.artifactId:selected.heroId)?L("book.warning"):"";
                }
            }
        }
    }
}
