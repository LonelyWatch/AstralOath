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
                if (screen.Token.IsCancellationRequested || pool != Banner?.group || pool.locked) return;
                groupDraft.Clear();
                groupDraft.AddRange(pool.heroIds ?? Array.Empty<string>());
                var stage = OpenGroupPanel("GroupSelect");
                groupScope.Add(owner.Dispose);
                owner = null;
                BindSelection(stage, candidates, faces, state.ownedWishIds, L("group.heading"), null, null);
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
        // cancel（Action）和 choose（Action<string>）用于关闭或确认一项，两者为空时启用三选草稿。返回 void。
        private void BindSelection(RectTransform stage, GroupCandidate[] entries, CharacterThumbLease faces,
            string[] owned, string title, Action cancel, Action<string> choose)
        {
            bool trio = choose == null, relicOnly = faces == null, byArtifact = relicOnly, unowned = false;
            var held = new HashSet<string>(owned ?? Array.Empty<string>());
            GroupCandidate previewed = null;
            var selected = trio ? entries.FirstOrDefault(p => p.heroId == groupDraft.FirstOrDefault()) ?? entries[0] : entries[0];
            string element = null, role = null;
            var layer = (RectTransform)stage.parent;
            // 无参数，返回 void。按安全区等比缩放，留出底部关闭区。
            void Fit()
            {
                if (stage && layer) stage.localScale = Vector3.one * Mathf.Min(layer.rect.width / (trio?1210:1300), layer.rect.height / (trio?720:748));
            }
            Fit();
            Canvas.willRenderCanvases += Fit;
            groupScope.Add(() => Canvas.willRenderCanvases -= Fit);
            var frame = GroupImage(stage,"Frame",presentation.groupFrame,0,trio?14:7,1146,trio?658:689);
            frame.type = Image.Type.Sliced;
            frame.color = new Color32(192,211,233,255);
            frame.raycastTarget = true;
            GroupImage(stage,"Plate",null,0,trio?71:59,1126,trio?530:560).color = new Color32(9,15,22,251);
            var portraitShader = relicOnly ? null : Resources.Load<Shader>(SourceAssetKey.LabelFor("AstralOathArenaDraftPortrait"));
            var clip = GroupBox(stage,"ArtClip",trio?-246:-203,trio?39:14,trio?631:712,trio?472:519);
            clip.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(66,25);
            var sky = GroupImage(clip,"Background",view.Image("lunarSky").sprite,40,0,1000,515);
            sky.color = new Color32(104,126,169,112);
            GroupImage(clip,"Shade",presentation.groupLight,-276,38,800,870).color = new Color32(0,5,13,235);
            var art = GroupImage(clip,"Artwork",null,146,0,264,410);
            art.preserveAspect = true;
            HeroRosterPortrait actor = null;
            if (!relicOnly)
            {
                // 在预览摄影机覆盖区内柔化边缘，角色的披风和发光层都按同一图集透明度衰减。
                var body = GroupBox(clip,"Portrait",trio?130:122,trio?-138:-101,708,trio?665:716).gameObject.AddComponent<RawImage>();
                body.raycastTarget = false;
                if(portraitShader)
                {
                    var mask=new Material(portraitShader) { hideFlags=HideFlags.HideAndDontSave };
                    mask.SetFloat("_SoftEffectEdges",1);
                    mask.SetFloat("_BlendCardLight",1);
                    mask.SetFloat("_PreserveBanLight",1);
                    float end=.5f+(clip.rect.width*.5f-body.rectTransform.anchoredPosition.x)/body.rectTransform.rect.width;
                    mask.SetVector("_RightFade",new Vector4(end-.18f,end,0,0));
                    body.material=mask;
                    groupScope.Add(()=>UnityEngine.Object.Destroy(mask));
                }
                actor = new HeroRosterPortrait(body,832,positionOffset:16000,framing:1.04f,headFocus:.19f,matchSurfaceAspect:true);
                actor.Attach(characterArt,groupScope);
                Canvas.willRenderCanvases += actor.Tick;
                groupScope.Add(() => { Canvas.willRenderCanvases -= actor.Tick; actor.Dispose(); });
            }
            GroupImage(clip,"TextShade",presentation.groupLight,-223,25,590,790).color = new Color32(0,5,12,160);
            GroupImage(clip, "BlueGlow",presentation.groupLight,-146,-137,593,450).color=new Color32(25,71,149,89);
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
                fade.SetPixel(0,j,new Color(.077f,.18f,.34f,Mathf.SmoothStep(.82f,0,j/31f)));
            fade.Apply(false,true);
            var depth=GroupBox(clip,"LowerShade",0,132-clip.rect.height*.5f,clip.rect.width,250).gameObject.AddComponent<RawImage>();
            depth.raycastTarget=false;
            depth.texture=fade;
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
            GroupLabel(stage,"Heading",title,trio?25:28,trio?-394:-281,trio?303:304,trio?267:487,46,left).fontStyle = FontStyles.Bold;
            Divider("Divider",trio?-246:0,274,trio?606:1080);
            float nameLeft=trio?-530:-510, nameY=trio?200:181, tagY=trio?241:227;
            var name = GroupLabel(stage,"Name","",trio?32:40,nameLeft+121,nameY,242,49,left);
            name.fontStyle = FontStyles.Bold;
            var row = GroupBox(stage,"Grade",0,0,116,33);
            var avatar = view.MoonAvatar("");
            for (int i=0;i<5;i++) GroupImage(row,"Star",null,(i-2)*(trio?19:21),0,trio?26:30,trio?26:30).preserveAspect=true;
            HeroGradeStars.Show(row,5,0,avatar.Require<Image>("gold").sprite,avatar.Require<Image>("awakened").sprite);
            var tags = new (Image icon,GameText text)[3];
            for (int i=0;i<3;i++)
            {
                tags[i] = (GroupImage(stage,"Trait",null,0,tagY,24,24),
                    GroupLabel(stage,"Attribute","",trio?18:20,0,tagY,100,31,left));
                tags[i].icon.preserveAspect = true;
                tags[i].text.color = new Color32(175,187,198,255);
            }
            var intro = GroupLabel(stage,"Intro","",18,-389,112,244,75,TextAlignmentOptions.TopLeft);
            intro.enableWordWrapping = true;
            intro.color = new Color32(159,178,182,255);
            intro.lineSpacing = 4f;
            if (!relicOnly&&!trio)
                Divider("ImprintRule",-374,24,277);
            var imprint = GroupImage(stage,"Imprint",null,trio?-508:-491,trio?139:-16,54,54);
            var marker = GroupImage(imprint.transform,"Lock",presentation.groupLock,21,-18,22,24);
            marker.preserveAspect=true;
            var bonus = GroupLabel(stage,"Effect","",trio?16:18,trio?-389:-375,trio?139:-16,trio?140:112,70,left);
            var abilities = new (BindingMap map,HeroSkillButton view)[relicOnly?0:3];
            var inspect = GroupImage(stage,"Inspect",presentation.groupBlack,trio?-306:-285,trio?139:-16,48,48);
            inspect.type = Image.Type.Sliced;
            inspect.color = new Color32(93,109,138,197);
            GroupImage(inspect.transform,"Zoom",presentation.groupZoom,0,0,30,30).color=new Color32(163,169,184,240);
            // 参数 ct（CancellationToken）跟随窗口，返回 Task，显示通用英雄或神器信息。
            Task Inspect(CancellationToken ct) => OpenInformation?.Invoke(!relicOnly,
                relicOnly ? selected.artifactId : selected.heroId,ct) ?? Task.CompletedTask;
            GroupTap(inspect,Inspect);
            GroupTap(imprint,Inspect);
            GroupTap(art,Inspect);
            for (int i=0;i<abilities.Length;i++)
            {
                float size=trio?68:79;
                var slot=GroupBox(stage,"Skill"+i,trio?-500+i*72:-468+i*82,trio?62:-128,size,size);
                var map=UnityEngine.Object.Instantiate(presentation.selectionSkill,slot,false);
                var skill=new HeroSkillButton(map);
                skill.SetRank(0);
                map.Require<GameButton>("button").onClick.AddListener(()=>RunClick(Inspect,false));
                abilities[i]=(map,skill);
            }
            var item = GroupImage(stage,"Paired",null,-486,-119,95,95);
            item.color=Color.clear;
            item.gameObject.SetActive(trio);
            BindingMap paired=null;
            var secondary = GroupLabel(stage,"Counterpart","",18,-330,-119,191,75,left);
            if (trio)
            {
                paired=GroupAvatar(item.transform,"Emblem",entries[0].artifactId,true,null,0,0,91).GetComponent<BindingMap>();
                secondary.lineSpacing=14;
                GroupTap(item,ct=>OpenInformation?.Invoke(false,selected.artifactId,ct)??Task.CompletedTask);
            }
            float rosterX=trio?303:363, rosterWidth=trio?471:382, viewHeight=trio?381:430;
            var viewPort = GroupImage(stage,"Candidates",null,rosterX,trio?5:-11,rosterWidth,viewHeight);
            viewPort.color = new Color32(1,9,23,41);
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
            footer.color = new Color32(24,61,105,255);
            GroupImage(footer.transform,"Line",null,0,trio?62:53,1123,1).color = new Color32(134,173,209,92);

            var cells = new Dictionary<GroupCandidate,(RectTransform tile,RectTransform face,RectTransform relic,GameObject focus,Image picked)>();
            var tabs = new GameButton[2];
            float checkX=trio?95:202, checkY=trio?231:239;
            var box=view.Button("wishUnowned").transform.Find("Checkbox").GetComponent<Image>();
            var check = GroupImage(stage,"Check",box.sprite,checkX,checkY,31,31);
            check.type = box.type;
            check.color = box.color;
            var tick = GroupImage(stage,"Checked",view.Image("wishUnownedCheck").sprite,checkX,checkY,29,29);
            GroupLabel(stage,"OnlyUnowned",L("group.unowned"),18,checkX+106,checkY,160,42,left).color=new Color32(193,212,218,255);
            Divider("FilterLine",rosterX,trio?199:211,rosterWidth);
            var hit = GroupImage(stage,"OnlyNew",null,checkX+84,checkY,206,46);
            hit.color = Color.clear;
            var selectors=new List<(Image icon,string id,bool element)>();
            GameButton confirm=null, toggle=null;
            GameText count=null, hint=null, action=null;
            var chosen = new (Image root,BindingMap face,BindingMap relic,GameObject ribbon)[trio?3:0];
            var thumbnails = new List<Image>();
            faces?.BeforeRelease(() => { foreach(var icon in thumbnails) if(icon) icon.sprite=null; });
            GroupTap(hit,_ => { unowned=!unowned; Filter(); return Task.CompletedTask; });
            if (trio)
            {
                for(int i=0;i<2;i++)
                {
                    bool second = i==1;
                    tabs[i]=GroupButton(stage,second?"GroupArtifacts":"GroupHeroes",L(second?"group.byArtifact":"group.byHero"),
                        false,190+226*i,287,223,48,_=>{ byArtifact=second; Filter(); return Task.CompletedTask; });
                }
                GroupImage(stage,"ActionBase",presentation.groupBlack,-55,-137,188,56).type=Image.Type.Sliced;
                toggle = GroupButton(stage,"GroupToggle","",false,-55,-137,190,58,_=>Toggle(selected));
                action = GroupLabel(toggle.transform,"Action","",22,0,1,169,52);
                action.fontStyle = FontStyles.Bold;
                GroupLabel(footer.transform,"SelectionTitle",L("group.select"),17,-508,18,70,28).color=new Color32(203,217,222,255);
                count = GroupLabel(footer.transform,"Selected","",31,-487,-14,96,41);
                Material silhouette=null;
                if(portraitShader)
                {
                    silhouette=new Material(portraitShader){ hideFlags=HideFlags.HideAndDontSave };
                    silhouette.SetFloat("_WhiteFlash",1);
                    groupScope.Add(()=>UnityEngine.Object.Destroy(silhouette));
                }
                for(int i=0;i<chosen.Length;i++)
                {
                    int index=i;
                    var slot=GroupBox(footer.transform,"Slot",-362+i*153,0,145,101);
                    var circle=GroupImage(slot,"Hero",presentation.selectionHeroSlot,-26,0,88,88);
                    var hex=GroupImage(slot,"Artifact",presentation.selectionArtifactSlot,46,0,66,70);
                    circle.material=hex.material=silhouette;
                    circle.preserveAspect=hex.preserveAspect=true;
                    circle.color=hex.color=new Color(1,1,1,.085f);
                    // 始终只维护三对预制，移除后复用空出的槽位，避免为整个候选池再建一套图标。
                    var strip=GroupImage(slot,"Remove",null,0,0,145,101);
                    strip.color=Color.clear;
                    GroupTap(strip,_=>Toggle(entries.First(p=>p.heroId==groupDraft[index])));
                    var small=GroupAvatar(strip.transform,"Artifact",entries[0].artifactId,true,null,36,-7,65);
                    var big=GroupAvatar(strip.transform,"Face",entries[0].heroId,false,null,-25,-8,81);
                    chosen[i]=(strip,big.GetComponent<BindingMap>(),small.GetComponent<BindingMap>(),GroupRibbon(strip.transform));
                    thumbnails.Add(chosen[i].face.Require<Image>("face"));
                }
                hint = GroupLabel(footer.transform,"Hint",L("group.hint"),16,313,0,435,94,left);
                hint.enableWordWrapping = true;
                count.fontStyle=FontStyles.Bold;
                GroupImage(hint.transform,"Info",view.Button("wishInfo").transform.GetChild(0).GetComponent<Image>().sprite,-242,0,29,29);
                confirm=GroupButton(footer.transform,"GroupConfirm",L("group.complete"),true,392,0,277,68,SaveGroupAsync);
                confirm.gameObject.AddComponent<CanvasGroup>();
            }
            else
            {
                GroupButton(stage,"Cancel",L("button.cancel"),false,-147,footerY,242,63,_=>{
                    cancel(); return Task.CompletedTask;
                }).image.sprite = presentation.groupBrown;
                confirm=GroupButton(stage,"Choose",L("book.choose"),true,128,footerY,300,63,_=>{
                    choose(relicOnly ? selected.artifactId : selected.heroId); return Task.CompletedTask;
                });
            }
            GroupButton(stage,"GroupClose","×  "+L("button.close"),false,0,trio?-334:-354,220,39,ct=>{
                if(trio) return ClosePanel(ct);
                cancel(); return Task.CompletedTask;
            }).image.color = Color.clear;
            foreach (var pair in entries)
            {
                var id = relicOnly ? pair.artifactId : pair.heroId;
                var tile = GroupImage(grid,trio?"Pair"+id:id,null,0,0,trio?154:124,trio?117:123);
                tile.color = Color.clear;
                GroupTap(tile,_=>{ selected=pair; Preview(); return Task.CompletedTask; });
                var focus = GroupImage(tile.transform,"Selection",presentation.selectionFrame,0,0,trio?157:125,trio?121:125);
                focus.type = Image.Type.Sliced;
                focus.fillCenter = false;
                focus.color = new Color32(237,247,235,191);
                var face = GroupAvatar(tile.transform,"Face",id,relicOnly,faces?.Get(id),0,0,100);
                if (!relicOnly) thumbnails.Add(face.GetComponent<BindingMap>().Require<Image>("face"));
                RectTransform partner=null;
                Image picked=null;
                if (trio)
                {
                    partner = GroupAvatar(tile.transform,"Artifact",pair.artifactId,true,null,0,0,100);
                    if (pair.limited) GroupRibbon(tile.transform);
                    picked = GroupImage(tile.transform,"Picked",presentation.groupBlack,0,0,143,102);
                    picked.type=Image.Type.Sliced;
                    picked.color=new Color32(0,0,0,166);
                    GroupImage(picked.transform,"Tick",tick.sprite,0,9,40,40);
                    GroupLabel(picked.transform,"Chosen",L("group.select"),18,0,-22,100,27).color=new Color32(126,239,51,255);
                }
                cells.Add(pair,(tile.rectTransform,face,partner,focus.gameObject,picked));
            }

            var filters=GroupImage(stage,"Filters",presentation.groupPopup,338,78,400,236);
            filters.type=Image.Type.Sliced;
            filters.raycastTarget=true;
            filters.gameObject.SetActive(false);
            var rules=GroupImage(stage,"Rules",presentation.groupPopup,trio?-248:269,153,517,trio?216:128);
            rules.type=Image.Type.Sliced;
            rules.raycastTarget=true;
            var notes=GroupLabel(rules.transform,"Text",trio?string.Join("\n",Enumerable.Range(1,4).Select(i=>L("group.rule"+i))):
                L("book.rule"),18,0,0,466,trio?178:95,left);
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
            var filter=GroupButton(stage,"Filter",L("group.filter"),false,trio?463:471,checkY,trio?134:140,trio?40:43,_=>Popup(filters.gameObject));
            filter.image.sprite=trio?presentation.groupBlack:presentation.groupWhite;
            var caption=filter.GetComponentInChildren<GameText>();
            caption.rectTransform.anchoredPosition=new Vector2(9,1);
            if(!trio)
            {
                caption.fontSharedMaterial=caption.font.material;
                caption.color=new Color32(29,30,33,255);
            }
            var glyph=view.Button("wishFilter").transform.Find("FilterGlyph").GetComponent<Image>().sprite;
            GroupImage(filter.transform,"Glyph",glyph,-37,0,22,22).color=caption.color;
            var help=GroupButton(stage,"Help","",false,trio?-249:516,303,45,43,_=>Popup(rules.gameObject));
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
                if(cells[pair].tile.gameObject.activeSelf) selected=pair;
                Preview();
                return Task.CompletedTask;
            }

            // 无参数，返回 void。按主视角、职业、属性和持有状态过滤，只重排已有头像，空结果禁止选择。
            void Filter()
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
                        label.fontSharedMaterial=active?label.font.material:groupInk;
                        label.color=active?Color.black:Color.white;
                    }
                }
                var visible = new List<GroupCandidate>(entries.Length);
                foreach(var p in entries)
                {
                    var hero = relicOnly ? null : heroes[p.heroId];
                    bool show=(!unowned || !held.Contains(byArtifact ? p.artifactId:p.heroId)) &&
                        (element==null || element==hero?.elementId) &&
                        (role==null || role==(byArtifact?artifactArt.Find(p.artifactId).template.HeroClass:hero.heroClass));
                    var cell = cells[p];
                    cell.tile.gameObject.SetActive(show);
                    if(!show)continue;
                    visible.Add(p);
                    if(!trio)continue;
                    var big = byArtifact ? cell.relic : cell.face;
                    var small = byArtifact ? cell.face : cell.relic;
                    big.localScale=Vector3.one*.81f;
                    small.localScale=Vector3.one*.65f;
                    big.anchoredPosition=new Vector2(-25,-7);
                    small.anchoredPosition=new Vector2(36,-7);
                    small.transform.SetSiblingIndex(1);
                    big.transform.SetSiblingIndex(2);
                }
                float pitch=trio?120:126;
                float height=Mathf.Max(viewHeight,pitch*((visible.Count+2)/3));
                grid.sizeDelta=new Vector2(rosterWidth,height);
                scroll.StopMovement();
                grid.anchoredPosition=new Vector2(0,(viewHeight-height)*.5f);
                for(int i=0;i<visible.Count;i++)
                    cells[visible[i]].tile.anchoredPosition=new Vector2((i%3-1)*(trio?158:126),height*.5f-(i/3+.5f)*pitch);
                if(visible.Count!=0)
                {
                    int active=visible.IndexOf(selected);
                    if(active<0)selected=visible[0];
                    else if(active>=9) grid.anchoredPosition += Vector2.up * Mathf.Min(height-viewHeight,(active/3-1)*pitch);
                }
                empty.SetActive(visible.Count==0);
                Preview();
            }

            // 无参数，返回 void。预览只切换当前立绘、技能及标识，三选页仍以英雄为主，切换神器视角不替换配对。
            void Preview()
            {
                foreach(var p in entries)
                {
                    var cell=cells[p];
                    cell.focus.SetActive(p==selected);
                    if(!trio) continue;
                    cell.picked.gameObject.SetActive(groupDraft.Contains(p.heroId));
                }
                if(trio)
                {
                    for(int i=0;i<chosen.Length;i++)
                    {
                        var slot=chosen[i];
                        bool filled=i<groupDraft.Count;
                        slot.root.gameObject.SetActive(filled);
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
                    toggle.image.sprite=presentation.groupBrown;
                    toggle.image.color=added?new Color32(255,76,61,255):Color.white;
                    action.color=!added && ready?Color.gray:Color.white;
                    toggle.interactable=!empty.activeSelf && (added || !ready);
                }
                else confirm.interactable=!empty.activeSelf;
                // 空名单保留查看区域的背景，但不能继续选择或查看被过滤掉的对象。
                bool hasPreview = !empty.activeSelf;
                if (!hasPreview || previewed == null)
                {
                    clip.gameObject.SetActive(hasPreview);
                    name.gameObject.SetActive(hasPreview);
                    if (reviews) reviews.gameObject.SetActive(hasPreview);
                    row.gameObject.SetActive(hasPreview);
                    secondary.gameObject.SetActive(hasPreview);
                    inspect.gameObject.SetActive(hasPreview);
                    item.gameObject.SetActive(trio && hasPreview);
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
                        previewed=null;
                        return;
                    }
                }
                if(previewed==selected)return;
                previewed=selected;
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
                    tag.icon.sprite=n==0?hero.element:n==1?hero.role:hero.zodiacIcon;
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
                    if(!trio)intro.text=L("reveal."+hero.id+".intro");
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
                    secondary.text="<color=#FF945A>"+locale.Resolve("home.artifacts.rarity"+relic.template.Stars)+"</color>\n"+relic.template.Name;
                }
                else
                {
                    secondary.rectTransform.anchoredPosition=new Vector2(-249,-201);
                    secondary.rectTransform.sizeDelta=new Vector2(515,36);
                    secondary.color=new Color32(255,214,126,255);
                    secondary.text=held.Contains(relicOnly?selected.artifactId:selected.heroId)?L("book.warning"):"";
                }
            }
        }
    }
}
