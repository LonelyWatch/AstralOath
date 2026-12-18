using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using AstralOath.Client.Home;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        [Serializable] sealed class MonsterMessages{public MonsterMessage[] messages;}
        [Serializable] sealed class MonsterMessage{public string key,zhCn;}
        static ILocaleService MonsterCopy(MonsterArtIndex index,ILocaleService fallback)=>new MonsterLocale(index.texts,fallback);
        sealed class MonsterLocale:ILocaleService
        {
            readonly Dictionary<string,string> labels;readonly ILocaleService fallback;
            public MonsterLocale(TextAsset source,ILocaleService fallback){this.fallback=fallback;labels=JsonUtility.FromJson<MonsterMessages>(source.text).messages.ToDictionary(m=>m.key,m=>m.zhCn,StringComparer.Ordinal);}
            public string TextLocale=>fallback.TextLocale;public string VoiceLocale=>fallback.VoiceLocale;
            public event Action TextChanged{add=>fallback.TextChanged+=value;remove=>fallback.TextChanged-=value;}
            public void SelectText(string value)=>fallback.SelectText(value);public void SelectVoice(string value)=>fallback.SelectVoice(value);
            public string Resolve(string key)=>string.IsNullOrEmpty(key)?"":labels.TryGetValue(key,out var text)?text:fallback.Resolve(key);
        }
        async Task<DungeonEnemyDto[]> ReadOriginalDungeonEnemies(DungeonStageDto stage,BindingScope scope,ILocaleService fallback)
        {
            var inspected=await ReadFeature<DungeonInspection>("/api/dungeons/stages/"+Uri.EscapeDataString(stage.id),null,scope.Token);
            var index=await assets.LoadAsync<MonsterArtIndex>(DungeonUiArt.EnemyAddress,scope);var glyphs=await pages.Heroes.Get();scope.Token.ThrowIfCancellationRequested();var copy=MonsterCopy(index,fallback);
            return inspected.enemies.GroupBy(row=>new{row.definitionId,row.formId,row.presentationId,row.rank,row.level,skills=string.Join("|",row.skillIds??Array.Empty<string>())}).Select(group=>
            {
                var row=group.First();var art=index.Find(row.definitionId);
                string element=row.element.ToLowerInvariant();var skillText=string.Join("\n\n",art.skills.OrderBy(s=>s.slot).Select(s=>copy.Resolve(s.nameKey)+"\n"+copy.Resolve(s.descriptionKey)));
                if(art.immunities.Length>0)skillText+="\n\n"+copy.Resolve("dungeon.immunity")+"："+string.Join("、",art.immunities.Select(s=>copy.Resolve(s.nameKey)));
                return new DungeonEnemyDto{id=row.definitionId,formId=row.formId,presentationId=row.presentationId,rank=row.rank,skillIds=(string[])(row.skillIds??Array.Empty<string>()).Clone(),name=copy.Resolve(art.nameKey),level=row.level,element=row.element,isBoss=row.rank=="Boss",role=MonsterRole(art.role),zodiac=MonsterZodiac(art.zodiac),intro=copy.Resolve(art.introKey),strategy=skillText,face=art.face,
                    roleIcon=glyphs.heroes.FirstOrDefault(h=>h.heroClass==MonsterRole(art.role))?.role,elementIcon=glyphs.heroes.FirstOrDefault(h=>h.elementId==element)?.element};
            }).ToArray();
        }
        async Task InspectDungeonEnemy(DungeonEnemyDto enemy,BindingScope owner,ILocaleService fallback)
        {
            owner.Token.ThrowIfCancellationRequested();if(informationPanel?.IsOpen==true)return;
            var panel=new SocialPanel(parent,185,owner.Token);informationPanel=panel;
            await panel.OpenAsync(async scope=>
            {
                var index=await assets.LoadAsync<MonsterArtIndex>(MonsterArtIndex.Address,scope);var monster=index.Find(enemy.id);
                var view=await panel.CreateViewAsync<HeroInformation>(views,assets,scope);var glyphs=await pages.Heroes.Get();scope.Token.ThrowIfCancellationRequested();
                BindDungeonEnemyDetails(view,monster,enemy.level,enemy.element,glyphs,MonsterCopy(index,fallback),scope,panel.Close);
            });
        }
        static string MonsterRole(string source)=>source=="assassin"?"thief":source=="manauser"?"soul_weaver":source;
        static string MonsterZodiac(string source)=>source switch
        {"ram"=>"aries","bull"=>"taurus","twins"=>"gemini","crab"=>"cancer","lion"=>"leo","maiden"=>"virgo","scales"=>"libra","scorpion"=>"scorpio","archer"=>"sagittarius","goat"=>"capricorn","waterbearer"=>"aquarius","fish"=>"pisces",_=>source};
        static void PlaceEnemyTag(RectTransform rect,float left,float width)
        {var min=rect.anchorMin;var max=rect.anchorMax;min.x=max.x=0;rect.anchorMin=min;rect.anchorMax=max;var size=rect.sizeDelta;size.x=width;rect.sizeDelta=size;var at=rect.anchoredPosition;at.x=left+width*rect.pivot.x;rect.anchoredPosition=at;}
        static void BindDungeonEnemyDetails(HeroInformation view,MonsterArt monster,int level,string element,HomeHeroArt glyphs,ILocaleService copy,BindingScope scope,Action close)
        {
            var map=view.Root.GetComponent<BindingMap>();map.Require<GameButton>("close").BindBack(scope,()=>{close();return Task.CompletedTask;});
            map.Require<GameText>("name").text=copy.Resolve(monster.nameKey);map.Require<RectTransform>("stars").gameObject.SetActive(false);map.Require<GameText>("currentLevel").text=level.ToString(System.Globalization.CultureInfo.InvariantCulture);map.Require<GameText>("intro").text=copy.Resolve(monster.introKey);
            foreach(string key in new[]{"imprintFormation","imprintLock","imprintLabel","imprintButton"})map.Require<Component>(key).gameObject.SetActive(false);
            var card=(RectTransform)map.Require<GameText>("name").transform.parent;var locked=card.Find("LockedImprint");if(locked)locked.gameObject.SetActive(false);
            float x=36;
            void Tag(string type,Sprite sprite,string id)
            {
                var image=map.Require<Image>(type);image.sprite=sprite;image.enabled=sprite;var text=map.Require<GameText>(type+"Name");text.text=copy.Resolve(type=="element"?"dungeon.element."+id:"summon.reveal."+type+"."+id);PlaceEnemyTag(image.rectTransform,x,44);x+=44;float width=text.preferredWidth+4;PlaceEnemyTag(text.rectTransform,x,width);x+=width+7;
            }
            string affinity=element.ToLowerInvariant();Tag("element",glyphs.heroes.FirstOrDefault(h=>h.elementId==affinity)?.element,affinity);Tag("role",glyphs.heroes.FirstOrDefault(h=>h.heroClass==MonsterRole(monster.role))?.role,MonsterRole(monster.role));Tag("zodiac",glyphs.heroes.FirstOrDefault(h=>h.zodiac==MonsterZodiac(monster.zodiac))?.zodiacIcon,MonsterZodiac(monster.zodiac));
            var output=map.Require<RawImage>("animated");map.Require<Image>("illustration").gameObject.SetActive(false);var source=monster.portrait?monster.portrait:monster.model;
            var portrait=new HeroRosterPortrait(output,1024,false,220000,monster.portrait ? .86f : 1.19f,.105f,matchSurfaceAspect:true);
            scope.Add(portrait.Dispose);if(!source||!portrait.ShowSource(source.CreateSource(),monster.skin))throw new InvalidOperationException("Missing original enemy portrait.");
            var inspect=new InspectionPanel(map.Require<GameObject>("skillTemplate"),(RectTransform)view.Root.transform,scope.Token);Canvas.willRenderCanvases+=inspect.Tick;scope.Add(()=>{Canvas.willRenderCanvases-=inspect.Tick;inspect.Dispose();});
            var skills=monster.skills.OrderByDescending(s=>s.passive).ThenBy(s=>s.slot).ToArray();
            for(int i=0;i<3;i++)
            {
                var button=map.Require<GameButton>("skill"+i);var skill=i<skills.Length?skills[i]:null;button.gameObject.SetActive(skill!=null);if(skill==null)continue;
                // Enemy information has no imprint line. The first skill row sits directly under the introduction.
                var slot=(RectTransform)button.transform;
                slot.anchoredPosition+=Vector2.up*121.5f;
                var icon=map.Require<Image>("skillIcon"+i);icon.sprite=skill.icon;icon.enabled=icon.sprite;map.Require<Image>("skillSoul"+i).enabled=false;var anchor=icon.rectTransform;GameLongPress hold=null;
                hold=HoldTooltipBinding.Bind(button.gameObject,scope,()=>inspect.ShowSkill(anchor,new InfoPanelBinder.Card(skill.icon,copy.Resolve(skill.nameKey),copy.Resolve(skill.descriptionKey),cooldown:skill.cooldownTurns>0?string.Format(copy.Resolve("dungeon.skillCooldown"),skill.cooldownTurns):null),monster.relatedStatuses.Where(status=>skill.relatedStatusIds.Contains(status.sourceId)).Select(status=>InfoPanelBinder.Card.Related(status.icon,copy.Resolve(status.nameKey),copy.Resolve(status.descriptionKey),true,status.debuff)).ToArray(),preferRight:true,hold:hold));
            }
            if(monster.immunities.Length>0)
                BindImmunities(map.Require<BindingMap>("enemyImmunity"),monster.immunities,copy,scope,inspect);
            view.Show();
        }

        static void BindImmunities(BindingMap ui,MonsterImmunityArt[] entries,ILocaleService copy,BindingScope scope,InspectionPanel inspect)
        {
            ui.gameObject.SetActive(true);
            ui.Require<GameText>("title").text=copy.Resolve("dungeon.immunityDetails");
            ui.Require<GameText>("heading").text=copy.Resolve("dungeon.immuneTo");
            var panel=ui.Require<GameObject>("popup");
            var arrow=ui.Require<Image>("arrow").rectTransform;
            var template=ui.Require<BindingMap>("row");
            ((RectTransform)panel.transform).SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,82+46*entries.Length);
            for(int i=0;i<entries.Length;i++)
            {
                var status=entries[i];
                var row=Object.Instantiate(template,panel.transform,false);
                row.name="ImmuneRow"+i;
                var anchor=(RectTransform)row.transform;
                anchor.anchoredPosition=new Vector2(0,-62-46*i);
                var icon=row.Require<Image>("icon");
                icon.sprite=status.icon;
                icon.enabled=icon.sprite;
                row.Require<GameText>("name").text=copy.Resolve(status.nameKey);
                row.gameObject.SetActive(true);
                GameLongPress hold=null;
                hold=HoldTooltipBinding.Bind(row.gameObject,scope,()=>inspect.Show(anchor,
                    InfoPanelBinder.Card.Related(status.icon,copy.Resolve(status.nameKey),copy.Resolve(status.descriptionKey),true,true),preferRight:false,hold:hold));
            }
            void Expand(bool show)
            {
                arrow.localRotation=Quaternion.Euler(0,0,show?0:180);
                panel.SetActive(show);
            }
            Expand(false);
            ui.Require<GameButton>("toggle").BindForWindow(scope,()=>Expand(!panel.activeSelf));
        }
    }
}
