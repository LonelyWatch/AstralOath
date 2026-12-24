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
                if (stage && layer) stage.localScale = Vector3.one * Mathf.Min(layer.rect.width / (trio?1210:1300), layer.rect.height / 720);
            }
            Fit();
            Canvas.willRenderCanvases += Fit;
            groupScope.Add(() => Canvas.willRenderCanvases -= Fit);
            var frame = GroupImage(stage,"Frame",presentation.groupFrame,0,14,1146,658);
            frame.type = Image.Type.Sliced;
            frame.color = new Color32(192,211,233,255);
            frame.raycastTarget = true;
            GroupImage(stage,"Plate",null,0,59,1126,538).color = new Color32(2,8,16,195);
            var clip = GroupBox(stage,"ArtClip",-245,30,631,460);
            clip.gameObject.AddComponent<RectMask2D>().softness = new Vector2Int(48,46);
            var sky = GroupImage(clip,"Background",view.Image("lunarSky").sprite,40,0,950,473);
            sky.color = new Color32(106,120,173,150);
            GroupImage(clip,"Shade",presentation.groupLight,-276,38,800,870).color = new Color32(0,5,13,235);
            var art = GroupImage(clip,"Artwork",null,146,0,264,410);
            art.preserveAspect = true;
            HeroRosterPortrait actor = null;
            if (!relicOnly)
            {
                var body = GroupBox(clip,"Portrait",122,-108,540,625).gameObject.AddComponent<RawImage>();
                body.raycastTarget = false;
                actor = new HeroRosterPortrait(body,832,positionOffset:16000,framing:1.04f,headFocus:.19f,matchSurfaceAspect:true);
                actor.Attach(characterArt,groupScope);
                Canvas.willRenderCanvases += actor.Tick;
                groupScope.Add(() => { Canvas.willRenderCanvases -= actor.Tick; actor.Dispose(); });
            }
            // 让亮色立绘在姓名及技能文字下渐暗，右侧不遮蔽头像。
            GroupImage(clip,"TextShade",presentation.groupLight,-223,25,590,790).color = new Color32(0,5,12,191);
            var left = TextAlignmentOptions.Left;
            GroupLabel(stage,"Heading",title,29,-277,294,487,46,left).fontStyle = FontStyles.Bold;
            GroupImage(stage,"Divider",presentation.groupRule,trio?-246:0,261,trio?606:1068,12).type=Image.Type.Sliced;
            var name = GroupLabel(stage,"Name","",33,-403,177,218,47,left);
            name.fontStyle = FontStyles.Bold;
            var row = GroupBox(stage,"Grade",-258,176,120,33);
            for (int i=0;i<5;i++) GroupImage(row,"Star",presentation.groupStar,-40+i*20,0,24,24);
            var tags = new (Image icon,GameText text)[3];
            for (int i=0;i<3;i++)
            {
                tags[i] = (GroupImage(stage,"Trait",null,0,220,23,23),
                    GroupLabel(stage,"Attribute","",17,0,220,100,31,left));
                tags[i].icon.preserveAspect = true;
                tags[i].text.color = new Color32(203,210,218,255);
            }
            var intro = GroupLabel(stage,"Intro","",18,-391,112,244,75,TextAlignmentOptions.TopLeft);
            intro.enableWordWrapping = true;
            var imprint = GroupImage(stage,"Imprint",null,-485,trio?118:-8,65,65);
            imprint.color = new Color32(145,153,165,245);
            var bonus = GroupLabel(stage,"Effect","",17,-392,trio?118:-8,110,77,left);
            var abilities = new Image[3];
            var inspect = GroupImage(stage,"Inspect",presentation.groupBlack,-292,trio?118:-8,48,48);
            inspect.type = Image.Type.Sliced;
            GroupImage(inspect.transform,"Zoom",presentation.groupZoom,0,0,30,30);
            // 参数 ct（CancellationToken）跟随窗口，返回 Task，显示通用英雄或神器信息。
            Task Inspect(CancellationToken ct) => OpenInformation?.Invoke(!relicOnly,
                relicOnly ? selected.artifactId : selected.heroId,ct) ?? Task.CompletedTask;
            GroupTap(inspect,Inspect);
            GroupTap(imprint,Inspect);
            GroupTap(art,Inspect);
            for (int i=0;i<3;i++)
            {
                abilities[i]=GroupImage(stage,"Skill"+i,null,-477+i*78,trio?43:-112,70,70);
                GroupTap(abilities[i],Inspect);
            }
            var item = GroupImage(stage,"Paired",null,-474,-133,89,89);
            item.preserveAspect = true;
            item.gameObject.SetActive(trio);
            var secondary = GroupLabel(stage,"Counterpart","",20,-331,-133,195,69,left);
            if (trio)
            {
                GroupTap(item,ct=>OpenInformation?.Invoke(false,selected.artifactId,ct)??Task.CompletedTask);
                for(int i=0;i<5;i++) GroupImage(item.transform,"Star",presentation.groupStar,-28+i*14,-39,17,17);
            }
            var viewPort = GroupImage(stage,"Candidates",null,311,0,471,396);
            viewPort.color = new Color32(1,9,23,41);
            viewPort.raycastTarget = true;
            viewPort.gameObject.AddComponent<RectMask2D>();
            var scroll = viewPort.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.scrollSensitivity = 42;
            scroll.viewport = viewPort.rectTransform;
            var grid = scroll.content = GroupBox(viewPort.transform,"Roster",0,0,471,396);
            var empty = GroupLabel(stage,"Nothing",L("group.none"),20,308,0,455,42).gameObject;
            var footer = GroupImage(stage,"SelectionBar",null,0,-251,1123,99);
            footer.color = new Color32(24,66,117,191);
            GroupImage(footer.transform,"Line",null,0,49,1123,1).color = new Color32(134,173,209,92);

            var cells = new Dictionary<GroupCandidate,(RectTransform tile,Image face,Image relic,GameObject focus,Image picked)>();
            var chosen = new Dictionary<GroupCandidate,RectTransform>();
            var tabs = new GameButton[2];
            var check = GroupImage(stage,"Check",presentation.groupBlack,105,227,35,35);
            check.type = Image.Type.Sliced;
            var tick = GroupImage(stage,"Checked",view.WishTemplate.GetComponent<BindingMap>().Require<Image>("selected").sprite,105,227,32,32);
            GroupLabel(stage,"OnlyUnowned",L("group.unowned"),18,230,227,190,42,left);
            var hit = GroupImage(stage,"OnlyNew",null,197,227,226,49);
            hit.color = Color.clear;
            var selectors=new List<(Image icon,string id,bool element)>();
            GameButton confirm=null, toggle=null;
            GameText count=null, hint=null, action=null;
            GroupTap(hit,_ => { unowned=!unowned; Filter(); return Task.CompletedTask; });
            if (trio)
            {
                for(int i=0;i<2;i++)
                {
                    bool second = i==1;
                    tabs[i]=GroupButton(stage,second?"GroupArtifacts":"GroupHeroes",L(second?"group.byArtifact":"group.byHero"),
                        false,195+233*i,294,232,48,_=>{ byArtifact=second; Filter(); return Task.CompletedTask; });
                }
                toggle = GroupButton(stage,"GroupToggle","",false,-74,-151,196,63,_=>Toggle(selected));
                action = GroupLabel(toggle.transform,"Action","",22,0,1,169,52);
                count = GroupLabel(footer.transform,"Selected","",20,-488,0,144,38);
                for(int i=0;i<3;i++)
                {
                    var slot=GroupImage(footer.transform,"Slot",presentation.groupBlack,-333+i*155,0,147,86);
                    slot.type=Image.Type.Sliced;
                    slot.color=new Color32(88,116,150,106);
                }
                hint = GroupLabel(footer.transform,"Hint",L("group.rule1"),18,306,0,410,74,left);
                hint.enableWordWrapping = true;
                confirm=GroupButton(footer.transform,"GroupConfirm",L("group.complete"),true,392,0,277,68,SaveGroupAsync);
                confirm.gameObject.AddComponent<CanvasGroup>();
            }
            else
            {
                GroupButton(stage,"Cancel",L("button.cancel"),false,-147,-251,232,60,_=>{
                    cancel(); return Task.CompletedTask;
                }).image.sprite = presentation.groupBrown;
                confirm=GroupButton(stage,"Choose",L("book.choose"),true,128,-251,272,60,_=>{
                    choose(relicOnly ? selected.artifactId : selected.heroId); return Task.CompletedTask;
                });
            }
            GroupButton(stage,"GroupClose","×  "+L("button.close"),false,0,-330,220,43,ct=>{
                if(trio) return ClosePanel(ct);
                cancel(); return Task.CompletedTask;
            }).image.color = Color.clear;
            // 同一组英雄只取一次头像图，列表和底部槽位共同持有，退出时先解绑再释放。
            var thumbnails = new List<Image>();
            faces?.BeforeRelease(() => { foreach(var icon in thumbnails) if(icon) icon.sprite=null; });
            foreach (var pair in entries)
            {
                var id = relicOnly ? pair.artifactId : pair.heroId;
                float tileWidth = trio ? 153 : 119;
                var tile = GroupImage(grid,trio?"Pair"+id:id,null,0,0,tileWidth,117);
                tile.color = Color.clear;
                GroupTap(tile,_=>{ selected=pair; Preview(); return Task.CompletedTask; });
                var focus = GroupImage(tile.transform,"Selection",presentation.groupBlack,0,0,tileWidth,125);
                focus.type = Image.Type.Sliced;
                focus.fillCenter = false;
                focus.color = new Color32(255,231,124,255);
                var glow=focus.gameObject.AddComponent<Shadow>();
                glow.effectColor = new Color32(255,224,99,180);
                glow.effectDistance = new Vector2(1.3f,-1.3f);
                var hero = relicOnly ? null : heroes[id];
                var face = GroupImage(tile.transform,"Face",relicOnly?artifactArt.Find(id).combatIcon:faces.Get(id),0,0,102,102);
                face.preserveAspect = true;
                if (!relicOnly) thumbnails.Add(face);
                if (hero!=null) GroupImage(face.transform,"Role",hero.role,-41,37,26,26).preserveAspect=true;
                Image partner=null, picked=null;
                if (trio)
                {
                    partner = GroupImage(tile.transform,"Artifact",artifactArt.Find(pair.artifactId).combatIcon,0,0,98,98);
                    partner.preserveAspect=true;
                    if (pair.limited)
                    {
                        var flag=GroupImage(tile.transform,"LimitedFlag",presentation.groupWhite,0,47,139,23);
                        flag.type=Image.Type.Sliced;
                        flag.color=new Color32(132,56,184,252);
                        GroupLabel(flag.transform,"Limited",L("group.limited"),16,0,1,132,22);
                    }
                    picked = GroupImage(tile.transform,"Picked",tick.sprite,59,-37,30,30);
                    var strip=GroupImage(footer.transform,"Remove"+id,null,0,0,145,85);
                    strip.color=Color.clear;
                    GroupTap(strip,_=>Toggle(pair));
                    chosen[pair]=strip.rectTransform;
                    var tiny = GroupImage(strip.transform,"Face",face.sprite,-28,1,74,74);
                    var small = GroupImage(strip.transform,"Artifact",partner.sprite,34,0,65,65);
                    thumbnails.Add(tiny);
                    small.preserveAspect=true;
                    Stars(tiny); Stars(small);
                    Stars(partner);
                }
                Stars(face);
                cells.Add(pair,(tile.rectTransform,face,partner,focus.gameObject,picked));
            }
            // 参数 icon（Image）为英雄头像或神器图标。返回 void，在父图内部下缘居中放置五星。
            void Stars(Image icon)
            {
                float step=icon.rectTransform.sizeDelta.x*.15f;
                for(int i=0;i<5;i++) GroupImage(icon.transform,"Grade",presentation.groupStar,(i-2)*step,
                    -step*2.65f,step*1.22f,step*1.22f);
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
            var filter=GroupButton(stage,"Filter",L("group.filter"),false,464,227,140,43,_=>Popup(filters.gameObject));
            filter.image.sprite=presentation.groupWhite;
            var caption=filter.GetComponentInChildren<GameText>();
            caption.fontSharedMaterial=caption.font.material;
            caption.color=new Color32(29,30,33,255);
            GroupButton(stage,"Help","i",false,trio?19:504,295,45,43,_=>Popup(rules.gameObject)).image.sprite=presentation.groupBlack;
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
                    big.rectTransform.localScale=Vector3.one*.88f;
                    small.rectTransform.localScale=Vector3.one*.68f;
                    big.rectTransform.anchoredPosition=new Vector2(-25,-7);
                    small.rectTransform.anchoredPosition=new Vector2(36,-15);
                    small.transform.SetSiblingIndex(1);
                    big.transform.SetSiblingIndex(2);
                }
                float pitch=trio?124:131;
                float height=Mathf.Max(396,pitch*((visible.Count+2)/3));
                grid.sizeDelta=new Vector2(471,height);
                scroll.StopMovement();
                grid.anchoredPosition=new Vector2(0,(396-height)*.5f);
                for(int i=0;i<visible.Count;i++)
                    cells[visible[i]].tile.anchoredPosition=new Vector2((i%3-1)*(trio?156:132),height*.5f-(i/3+.5f)*pitch);
                if(visible.Count!=0)
                {
                    int active=visible.IndexOf(selected);
                    if(active<0)selected=visible[0];
                    else if(active>=9) grid.anchoredPosition += Vector2.up * Mathf.Min(height-396,(active/3-1)*pitch);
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
                    int index=groupDraft.IndexOf(p.heroId);
                    cell.picked.enabled=index>=0;
                    chosen[p].gameObject.SetActive(index>=0);
                    chosen[p].anchoredPosition=new Vector2(-333+index*155,0);
                }
                if(trio)
                {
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
                    toggle.interactable=!empty.activeSelf;
                }
                else confirm.interactable=!empty.activeSelf;
                // 空名单保留查看区域的背景，但不能继续选择或查看被过滤掉的对象。
                bool hasPreview = !empty.activeSelf;
                if (!hasPreview || previewed == null)
                {
                    clip.gameObject.SetActive(hasPreview);
                    name.gameObject.SetActive(hasPreview);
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
                        foreach(var icon in abilities)icon.gameObject.SetActive(false);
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
                row.anchoredPosition = relicOnly ? new Vector2(-338,222)
                    : new Vector2(-451+Mathf.Min(218,name.preferredWidth),176);
                intro.gameObject.SetActive(!trio);
                imprint.gameObject.SetActive(!relicOnly);
                bonus.gameObject.SetActive(!relicOnly);
                float x=-513;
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
                    tag.icon.rectTransform.anchoredPosition=new Vector2(x+11,222);
                    tag.text.text=L("reveal."+(n==0?"element."+hero.elementId:n==1?"role."+hero.heroClass:"zodiac."+hero.zodiac));
                    tag.text.rectTransform.anchoredPosition=new Vector2(x+76,222);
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
                    bonus.text=locale.Resolve("home.catalog.imprint.locked")+"\n"+hero.imprint?.stat+"\n"+locale.Resolve("home.catalog.imprint.bonus");
                    if(!trio)intro.text=L("reveal."+hero.id+".intro");
                }
                for(int i=0;i<abilities.Length;i++)
                {
                    string skill=hero?.skills?.ElementAtOrDefault(i)?.id;
                    abilities[i].gameObject.SetActive(skill!=null);
                    if(skill!=null)groupIcons.Skill(abilities[i],hero.id,skill);
                }
                if(trio)
                {
                    item.sprite=relic.combatIcon;
                    secondary.text="<color=#FF945A>"+locale.Resolve("home.artifacts.rarity"+relic.template.Stars)+"</color>\n"+relic.template.Name;
                }
                else
                {
                    secondary.rectTransform.anchoredPosition=new Vector2(-249,-173);
                    secondary.rectTransform.sizeDelta=new Vector2(515,36);
                    secondary.color=new Color32(255,214,126,255);
                    secondary.text=held.Contains(relicOnly?selected.artifactId:selected.heroId)?L("book.warning"):"";
                }
            }
        }
    }
}
