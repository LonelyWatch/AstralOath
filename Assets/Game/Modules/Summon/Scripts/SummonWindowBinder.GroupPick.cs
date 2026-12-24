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
        private readonly List<string> groupDraft = new(3);

        // 打开组合召唤选择页。无参数，返回 void，草稿在确认前只存在于本页，关闭后从服务器快照恢复。
        private void ShowGroupPicker()
        {
            var pool=Banner?.group;
            if(pool==null || pool.locked || pool.shopOnly) return;
            groupDraft.Clear();
            groupDraft.AddRange(pool.heroIds ?? Array.Empty<string>());
            var candidates=pool.candidates.Where(p=>heroes.ContainsKey(p.heroId) && artifactArt.Find(p.artifactId)!=null).ToArray();
            if(candidates.Length<3) { notice.Show(L("group.changed"),screen); return; }
            var stage=OpenGroupPanel("GroupSelect");
            GroupImage(stage,"WindowShade",null,0,11,1123,628).color=new Color32(0,3,10,220);
            var bg=GroupImage(stage,"Frame",presentation.groupFrame,0,11,1140,650);
            bg.type=Image.Type.Sliced;
            bg.color=new Color32(194,211,231,255);
            bg.raycastTarget=true;
            var clip=GroupBox(stage,"ArtClip",-254,50,598,519);
            clip.gameObject.AddComponent<RectMask2D>();
            var body=GroupBox(clip,"Portrait",85,-106,545,684).gameObject.AddComponent<RawImage>();
            body.raycastTarget=false;
            var actor=new HeroRosterPortrait(body,832,positionOffset:16000,framing:1.04f,headFocus:.21f,matchSurfaceAspect:true);
            actor.Attach(characterArt,groupScope);
            Canvas.willRenderCanvases+=actor.Tick;
            groupScope.Add(()=>{Canvas.willRenderCanvases-=actor.Tick; actor.Dispose();});
            var print=GroupImage(clip,"Artwork",null,115,4,338,505);
            print.preserveAspect=true;
            var title=GroupLabel(stage,"SelectionTitle",L("group.choose"),26,-307,292,461,43,TextAlignmentOptions.Left);
            title.fontStyle=FontStyles.Bold;
            GroupImage(stage,"Divider",presentation.groupRule,-264,262,550,12).type=Image.Type.Sliced;
            var name=GroupLabel(stage,"Name","",33,-367,180,333,50,TextAlignmentOptions.Left);
            name.fontStyle=FontStyles.Bold;
            var details=GroupLabel(stage,"Details","",17,-367,225,335,30,TextAlignmentOptions.Left);
            details.color=new Color32(202,215,231,255);
            var abilities=new Image[3];
            for (int i=0;i<3;i++) abilities[i]=GroupImage(stage,"Skill"+i,null,-497+i*72,62,65,65);
            var starRow=GroupBox(stage,"Grade",-454,138,148,36);
            for (int i=0;i<5;i++) GroupImage(starRow,"Star",presentation.groupStar,-57+i*28,0,33,33);
            var item=GroupImage(stage,"Paired",null,-492,-161,86,86);
            item.preserveAspect=true;
            var secondary=GroupLabel(stage,"Counterpart","",21,-327,-163,226,75,TextAlignmentOptions.Left);
            secondary.enableWordWrapping=true;
            bool artifacts=false,unowned=false;
            string element=null,role=null;
            var selected=candidates.FirstOrDefault(c=>c.heroId==groupDraft.FirstOrDefault())??candidates[0];
            var inspect=GroupImage(stage,"Inspect",presentation.groupZoom,-326,135,42,42);
            GroupTap(inspect,ct=>OpenInformation?.Invoke(!artifacts,artifacts?selected.artifactId:selected.heroId,ct)??Task.CompletedTask);
            GroupTap(item,ct=>OpenInformation?.Invoke(artifacts,artifacts?selected.heroId:selected.artifactId,ct)??Task.CompletedTask);
            foreach (var icon in abilities)
                GroupTap(icon,ct=>OpenInformation?.Invoke(true,selected.heroId,ct)??Task.CompletedTask);

            var viewport=GroupImage(stage,"Candidates",null,314,-6,484,403);
            viewport.color=new Color32(0,6,22,79);
            viewport.raycastTarget=true;
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll=viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal=false;
            scroll.viewport=viewport.rectTransform;
            var content=GroupBox(viewport.transform,"Pairs",0,0,484,403);
            scroll.content=content;
            var toggles=new Dictionary<GroupCandidate,Image>();
            var pairs=new Dictionary<GroupCandidate,RectTransform>();
            var chosen=new Dictionary<GroupCandidate,RectTransform>();
            GroupLabel(stage,"Nothing",L("group.none"),21,313,10,454,50).gameObject.SetActive(false);
            var empty=stage.Find("Nothing").gameObject;

            var footer=GroupImage(stage,"SelectionBar",null,0,-260,1124,98);
            footer.color=new Color32(3,16,38,176);
            var count=GroupLabel(footer.transform,"Selected","",21,-476,0,153,39);
            var confirm=GroupButton(footer.transform,"GroupConfirm",L("group.confirm"),true,403,0,278,74,SaveGroupAsync);
            for(int i=0;i<3;i++)
            {
                var slot=GroupImage(footer.transform,"Slot",presentation.groupBlack,-315+153*i,0,143,85);
                slot.type=Image.Type.Sliced;
                slot.color=new Color32(185,201,239,168);
                GroupLabel(slot.transform,"Plus","+",33,0,0,64,60).color=new Color32(145,176,202,192);
            }
            GameButton toggle=null;
            GameText action=null;
            Image check=null;
            var selectors=new List<(Image Icon,string Id,bool Element)>();
            toggle=GroupButton(stage,"GroupToggle","",true,-76,-164,195,64,_=>Toggle(selected));
            action=GroupLabel(toggle.transform,"Action","",23,0,1,165,54);
            var tabs=new GameButton[2];
            for (int i=0;i<2;i++)
            {
                int tab=i;
                tabs[i]=GroupButton(stage,i==0?"GroupHeroes":"GroupArtifacts",L(i==0?"entry.hero":"entry.artifact"),
                    false,194+240*i,287,239,48,_=>{artifacts=tab==1;RefreshList();return Task.CompletedTask;});
            }
            var owned=GroupImage(stage,"Unowned",presentation.groupBlack,94,229,37,37);
            owned.type=Image.Type.Sliced;
            check=GroupImage(stage,"Checked",view.WishTemplate.GetComponent<BindingMap>().Require<Image>("selected").sprite,94,229,32,32);
            GroupLabel(stage,"OnlyUnowned",L("group.unowned"),19,221,230,196,42,TextAlignmentOptions.Left);
            var hit=GroupImage(stage,"OnlyNew",null,184,230,222,47);
            hit.color=Color.clear;
            GroupTap(hit,_=>{unowned=!unowned;RefreshList();return Task.CompletedTask;});
            var popup=GroupImage(stage,"Filters",presentation.groupFrame,353,68,398,268);
            popup.type=Image.Type.Sliced;
            popup.raycastTarget=true;
            popup.gameObject.SetActive(false);
            var filter=GroupButton(stage,"Filter",L("group.filter"),false,484,229,142,44,_=>{
                popup.gameObject.SetActive(!popup.gameObject.activeSelf);
                groupBack=popup.gameObject.activeSelf?()=>popup.gameObject.SetActive(false):null;
                return Task.CompletedTask;
            });
            filter.image.sprite=presentation.groupBlack;
            var rules=GroupImage(stage,"GroupRules",presentation.groupFrame,-246,169,540,220);
            rules.type=Image.Type.Sliced;
            rules.raycastTarget=true;
            rules.gameObject.SetActive(false);
            var notes=GroupLabel(rules.transform,"Text",string.Join("\n",Enumerable.Range(1,4).Select(i=>L("group.rule"+i))),
                18,0,0,488,185,TextAlignmentOptions.Left);
            notes.enableWordWrapping=true;
            var help=GroupButton(stage,"Help","?",false,9,296,50,47,_=>{
                rules.gameObject.SetActive(!rules.gameObject.activeSelf);
                groupBack=rules.gameObject.activeSelf?()=>rules.gameObject.SetActive(false):null;
                return Task.CompletedTask;
            });
            help.image.sprite=presentation.groupBlack;
            GroupButton(stage,"GroupClose",L("button.close"),false,0,-337,221,43,ClosePanel).image.color=Color.clear;


            for(int row=0;row<2;row++)
            {
                bool isElement=row==0;
                var values=candidates.Select(c=>heroes[c.heroId]).GroupBy(h=>isElement?h.elementId:h.heroClass);
                int index=0;
                foreach(var options in values)
                {
                    var rep=options.First();
                    var icon=GroupImage(popup.transform,"Choice",isElement?rep.element:rep.role,-147+60*index++,78-78*row,48,48);
                    selectors.Add((icon,options.Key,isElement));
                    GroupTap(icon,_=>{
                        if(isElement) element=element==options.Key?null:options.Key;
                        else role=role==options.Key?null:options.Key;
                        RefreshList(); return Task.CompletedTask;
                    });
                }
            }
            GroupButton(popup.transform,"Clear",L("group.reset"),false,-90,-79,150,49,_=>{
                element=role=null; RefreshList();return Task.CompletedTask;});
            GroupButton(popup.transform,"Apply",L("group.confirm"),true,90,-79,150,49,_=>{
                groupBack=null; popup.gameObject.SetActive(false);return Task.CompletedTask;});

            foreach(var pair in candidates)
            {
                var tile=GroupImage(content,"Pair"+pair.heroId,presentation.groupBlack,0,0,152,110);
                tile.type=Image.Type.Sliced;
                var strip=GroupImage(footer.transform,"Remove"+pair.heroId,null,0,0,145,89);
                strip.color=Color.clear;
                chosen.Add(pair,strip.rectTransform);
                pairs.Add(pair,tile.rectTransform);
                GroupTap(strip,_=>Toggle(pair));
                GroupTap(tile,_=>{ selected=pair; RefreshChoice(); return Task.CompletedTask; });
                foreach(var holder in new[]{tile,strip})
                {
                    bool small=holder==strip;
                    var face=GroupImage(holder.transform,"Face",null,-26,small?0:-7,small?72:80,small?72:80);
                    groupIcons.Thumb(face,pair.heroId);
                    var art=GroupImage(holder.transform,"Artifact",artifactArt.Find(pair.artifactId)?.combatIcon,38,small?0:-14,57,57);
                    art.preserveAspect=true;
                    var hero=heroes[pair.heroId];
                    GroupImage(holder.transform,"Role",hero.role,-55,small?25:19,22,22).preserveAspect=true;
                    GroupImage(holder.transform,"Element",hero.element,2,small?25:19,22,22).preserveAspect=true;
                    for(int n=0;n<5;n++)
                    {
                        GroupImage(holder.transform,"Star",presentation.groupStar,-50+n*12,small?-29:-40,14,14);
                        GroupImage(holder.transform,"Star",presentation.groupStar,18+n*10,small?-23:-39,12,12);
                    }
                }
                if(pair.limited)
                {
                    var ribbon=GroupImage(tile.transform,"LimitedFlag",presentation.groupWhite,0,43,140,22);
                    ribbon.type=Image.Type.Sliced;
                    ribbon.color=new Color32(135,59,190,255);
                    GroupLabel(ribbon.transform,"Tag",L("group.limited"),14,0,1,136,22);
                }
                toggles[pair]=GroupImage(tile.transform,"Picked",check.sprite,0,0,50,50);
            }
            popup.transform.SetAsLastSibling();
            rules.transform.SetAsLastSibling();
            RefreshList();

            // 切换一个英雄和其神器。GroupCandidate pair 为候选组合。返回 Task，达到三人上限时仅提示。
            Task Toggle(GroupCandidate pair)
            {
                selected=pair;
                if(!groupDraft.Remove(pair.heroId))
                {
                    if(groupDraft.Count>=3) { notice.Show(L("group.full"),screen);return Task.CompletedTask; }
                    groupDraft.Add(pair.heroId);
                }
                RefreshChoice();
                return Task.CompletedTask;
            }

            // 按查看的英雄或神器过滤持有状况及英雄职业。无参数，返回 void，仅重排现有格子，不重复申请图片。
            void RefreshList()
            {
                check.enabled=unowned;
                for(int i=0;i<2;i++)
                {
                    bool active=i==(artifacts?1:0);
                    tabs[i].image.sprite=active?presentation.groupWhite:presentation.groupBlack;
                    var text=tabs[i].GetComponentInChildren<GameText>();
                    text.fontSharedMaterial=active?text.font.material:groupInk;
                    text.color=active?Color.black:Color.white;
                }
                foreach(var s in selectors)
                {
                    var value=s.Element?element:role;
                    s.Icon.color=value==null || value==s.Id?Color.white:Color.gray;
                }
                int index=0;
                GroupCandidate first=null;
                foreach(var p in candidates)
                {
                    var hero=heroes[p.heroId];
                    bool visible=(!unowned || state.ownedWishIds?.Contains(artifacts?p.artifactId:p.heroId)!=true) &&
                        (element==null||element==hero.elementId) && (role==null||role==hero.heroClass);
                    pairs[p].gameObject.SetActive(visible);
                    if(!visible)continue;
                    first??=p;
                    index++;
                }
                empty.SetActive(index==0);
                float height=Mathf.Max(403,120*((index+2)/3));
                content.sizeDelta=new Vector2(484,height);
                scroll.StopMovement();
                content.anchoredPosition=new Vector2(0,(403-height)/2);
                index=0;
                foreach(var p in candidates.Where(p=>pairs[p].gameObject.activeSelf))
                {
                    pairs[p].anchoredPosition=new Vector2(-160+(index%3)*160,height/2-63-index/3*120);
                    index++;
                }
                if(first!=null&&!pairs[selected].gameObject.activeSelf)selected=first;
                RefreshChoice();
            }

            // 同步当前立绘、技能、配对神器和底部三格。无参数，返回 void，不修改已确认名单。
            void RefreshChoice()
            {
                var hero=heroes[selected.heroId];
                var relic=artifactArt.Find(selected.artifactId);
                bool added=groupDraft.Contains(hero.id);
                name.text=artifacts?relic.template.Name:hero.name;
                details.text=string.Join("   ",L("reveal.element."+hero.elementId),L("reveal.role."+hero.heroClass),L("reveal.zodiac."+hero.zodiac));
                print.gameObject.SetActive(artifacts);
                print.sprite=relic.card;
                if(artifacts) actor.SetVisible(false);
                else actor.Show(hero);
                for(int i=0;i<abilities.Length;i++)
                {
                    string skill=hero.skills?.ElementAtOrDefault(i)?.id;
                    abilities[i].gameObject.SetActive(!artifacts&&skill!=null);
                    if(!artifacts)groupIcons.Skill(abilities[i],hero.id,skill);
                }
                if(artifacts) groupIcons.Thumb(item,hero.id);
                else { groupIcons.Clear(item); SetImage(item,relic.combatIcon); }
                secondary.text=artifacts?hero.name:relic.template.Name;
                count.text=F("group.count",groupDraft.Count);
                confirm.interactable=groupDraft.Count==3;
                action.text=L(added?"group.remove":"group.select");
                toggle.image.sprite=added?presentation.groupBrown:presentation.groupGreen;
                foreach(var p in candidates)
                {
                    int index=groupDraft.IndexOf(p.heroId);
                    toggles[p].enabled=index>=0;
                    chosen[p].gameObject.SetActive(index>=0);
                    chosen[p].anchoredPosition=new Vector2(-315+153*index,0);
                    var color=selected==p?new Color32(65,139,190,212):new Color32(17,39,68,140);
                    pairs[p].GetComponent<Image>().sprite=selected==p?presentation.groupWhite:presentation.groupBlack;
                    pairs[p].GetComponent<Image>().color=color;
                }
            }
        }
    }
}
