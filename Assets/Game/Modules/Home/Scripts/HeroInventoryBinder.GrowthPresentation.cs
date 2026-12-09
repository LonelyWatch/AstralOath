using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed partial class HeroInventoryBinder
    {
        TMP_FontAsset resultWhiteDigits;
        static string Num(long value)=>value.ToString("N0",CultureInfo.InvariantCulture);
        void PaintGrowth()
        {
            if(growthState==null || selected==null || !growth || !artwork.TryGetValue(selected.templateId,out var art)) return;
            view.LayoutGrowthPage(growth);
            view.Root.GetComponent<HeroOwnLayout>()?.Arrange();
            if(section=="imprint"){PaintImprint(art);return;}
            if(section==null)return;
            G<GameButton>("back").interactable=!sending;
            bool training=section=="level" || section=="promotion";
            bool skills=section=="skill";
            Node("training").SetActive(training);
            Node("skillPage").SetActive(skills);
            Node("awakeningPage").SetActive(section=="awakening");
            var stage=G<RectTransform>("artLayer");
            stage.gameObject.SetActive(training || skills);
            if(stage.gameObject.activeSelf)
            {
                var layout=view.Root.GetComponent<HeroOwnLayout>();
                if(layout)layout.SetPortrait(skills);else HeroOwnLayout.PortraitFrame(stage,skills);
                // The skill page gives the portrait the left composition; keep its
                // authored origin at that region's centre, rather than screen centre.
                float portraitCentre=HeroOwnLayout.PortraitCentre(skills);
                trainingPortrait.FrameToStage((RectTransform)Node("page").transform,720,
                    new Vector2(portraitCentre,0),new Vector2(6,0));
                bool animated=trainingPortrait.Show(art);
                Icon("portrait",animated?null:art.illustration);
            }
            else trainingPortrait.SetVisible(false);
            if(training) PaintTraining(art);
            else if(skills) PaintSkills(art);
            else PaintAwakening(art);
            trainingPortrait.ShowPromotionStar(section=="promotion"?promotionStar:null,G<RawImage>("promotionLight"));
        }

        void PaintImprint(HomeHeroArt.Hero art)
        {
            view.LayoutGrowthImprint(growth);
            var imprint=art.imprint;
            Caption("imprintSummary",L("imprintSummary"));
            Icon("releaseMark",art.imprintFormation);
            int releaseCount=PaintImprintColumn("release",imprint?.stat,imprint?.release);
            int focusCount=PaintImprintColumn("focus",imprint?.selfStat,imprint?.focus);
            var list=G<ScrollRect>("imprintScroll");
            list.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,Math.Max(1,Math.Max(releaseCount,focusCount))*90);
            list.verticalNormalizedPosition=1;
        }

        int PaintImprintColumn(string key,string stat,string text)
        {
            var rows=Regex.Matches(text??"", @"(SSS|SS|S|A|B|C|D)\s+(\+[^\s]+)");
            // The catalog stores the original stat captions (flat and percentage
            // variants use the same glyph). The icons already belong to the gear grid.
            string statKey=stat?.Replace(" %","") switch
            {
                "攻击力"=>"attack", "防御力"=>"defense", "生命值"=>"health", "速度"=>"speed",
                "暴击率"=>"critChanceBp", "效果抗性"=>"resistanceBp", "效果命中"=>"effectivenessBp", _=>null
            };
            Sprite statArt=stat=="夹攻率"?G<Image>("dualAttackArt").sprite:
                statKey==null?null:Inv<BindingMap>("gearBrowser").Require<Image>("stat_"+statKey).sprite;
            for(int i=0;i<7;i++)
            {
                Node(key+"Row"+i).SetActive(i<rows.Count);
                if(i>=rows.Count) continue;
                string grade=rows[i].Groups[1].Value;
                var tint=grade switch
                {
                    "D"=>new Color32(105,113,122,255), "C"=>new Color32(90,113,85,255),
                    "B"=>new Color32(56,83,118,255), "A"=>new Color32(84,65,113,255),
                    _=>new Color32(108,55,71,255)
                };
                var rank=G<Image>(key+"Rank"+i);
                SetSprite(rank,G<Image>("rankArt"+grade).sprite);
                rank.color=new Color32(133,137,143,255);
                var glyph=G<Image>(key+"Stat"+i);
                SetSprite(glyph,statArt);
                glyph.color=tint;
                var value=G<GameText>(key+"Value"+i);
                value.color=tint;
                value.text=stat?.Replace(" %","")+" "+rows[i].Groups[2].Value;
            }
            return rows.Count;
        }

        void PaintTraining(HomeHeroArt.Hero art)
        {
            bool promote=section=="promotion";
            Node("training").transform.Find("TrainingShade").gameObject.SetActive(!promote);
            var materials=TrainingMaterials();
            var state=growthState;
            var item=state.items.FirstOrDefault(i=>i.itemId==(promotionItemId??state.promotion?.itemId));
            bool potion=promote && item?.action=="ascend";
            foreach(string key in new[]{"previousTrainingHero","nextTrainingHero"})
            {
                var arrow=G<GameButton>(key);
                arrow.gameObject.SetActive(!promote && visible.Length>1);
                arrow.interactable=!sending && pendingCommand==null;
            }
            Caption("trainingHint",potion?locale.Resolve("bag.growth.ascend"):L(promote?"bloomHint":"levelHint"));
            int required=potion?1:state.promotion?.quantity ?? 0;
            (int level,int xp) preview=HeroGrowthSelection.Preview(state,promote?0:FoodXp());
            int newStars=promote?(potion?item.value:Math.Min(6,state.stars+1)):state.stars;
            long cost=promote?(potion?item.gold:state.promotion?.gold ?? 0):FoodGold();
            Icon("trainingElement",art.element);
            Icon("trainingRole",art.role);
            Caption("identity",DetailLabel("element",art.elementId));
            Caption("trainingRoleName",DetailLabel("role",art.heroClass));
            Caption("name",art.name);
            HeroGradeStars.Show(G<RectTransform>("currentGrade"),state.stars,state.awakenings,star,awakenedStar);
            var nextGrade=G<RectTransform>("nextGrade");
            nextGrade.gameObject.SetActive(newStars!=state.stars);
            G<Image>("gradeArrow").enabled=newStars!=state.stars;
            if(newStars!=state.stars)HeroGradeStars.Show(nextGrade,newStars,state.awakenings,star,awakenedStar);
            Caption("level",state.level.ToString(CultureInfo.InvariantCulture));
            G<GameText>("level").transform.Find("LevelPrefix").GetComponent<Image>().enabled=true;
            G<Image>("levelArrow").enabled=preview.level!=state.level;
            Caption("levelAfter",preview.level==state.level?"":preview.level.ToString(CultureInfo.InvariantCulture));
            G<GameText>("levelAfter").transform.Find("LevelPrefix").GetComponent<Image>().enabled=preview.level!=state.level;
            int nextCap=promote && state.starLevelCaps!=null && newStars>=1 && newStars<=state.starLevelCaps.Length
                ?state.starLevelCaps[newStars-1]:state.levelCap;
            bool higherCap=promote && nextCap!=state.levelCap;
            Caption("capLabel",L("levelCap"));
            Caption("cap",state.levelCap.ToString());
            G<Image>("capArrow").enabled=higherCap;
            Caption("capAfterLabel",higherCap?L("levelCap"):"");
            Caption("capAfter",higherCap?nextCap.ToString():"");
            PaintStatComparison(art,state.level,state.stars,preview.level,newStars);
            Icon("trainingImprint",art.imprintFormation);
            Caption("trainingImprintStat",L("imprintUnavailable"));
            Caption("itemHeading",promote?L("bloomHeading"):L("penguinHeading")+"  "+
                materials.Sum(m=>(decimal)m.quantity).ToString("N0",CultureInfo.InvariantCulture));
            for(int i=0;i<4;i++)
            {
                var row=G<GameButton>("row"+i);
                var mat=materials.ElementAtOrDefault(i);
                row.gameObject.SetActive(mat!=null);
                if(mat==null)continue;
                ingredients.TryGetValue(mat.itemId,out int chosen);
                if(promote && mat.itemId==item?.itemId)
                    chosen=(int)Math.Min(required,mat.quantity);
                bool eligible=!promote || state.promotion?.itemId==mat.itemId || mat.action=="ascend";
                PaintBagItemIcon(mat,G<Image>("materialIcon"+i),G<Image>("materialFrame"+i),G<BindingMap>("materialFace"+i));
                bool flowerRow=promote && i<3;
                row.image.color=flowerRow?Color.clear:Color.white;
                if(i<3)G<Image>("bloomRowRule"+i).enabled=flowerRow;
                G<CanvasGroup>("stockGroup"+i).alpha=eligible?1f:.35f;
                var materialName=G<GameText>("materialName"+i);
                view.LayoutGrowthMaterialName(materialName,promote);
                materialName.color=promote?Color.white:new Color32(190,157,111,255);
                Caption("materialName"+i,mat.name);
                Caption("materialExp"+i,promote?"":"+"+Num(mat.value));
                Caption("stockCaption"+i,L("owned"));
                Caption("stock"+i,Num(mat.quantity-chosen)+(chosen>0?"(-"+Num(chosen)+")":""));
                G<GameText>("stock"+i).color=chosen>0?new Color32(142,199,65,255):Color.white;
                row.interactable=pendingCommand==null && (promote?eligible:mat.quantity>chosen && preview.level<state.levelCap);
                if(i>=3)continue;
                Icon("chosenIcon"+i,GrowthItemIcon(mat));
                var chosenFace=G<BindingMap>("chosenFace"+i);
                foreach(var key in new[]{"frame","portrait"})
                    chosenFace.Require<Image>(key).color=chosen>0?Color.white:new Color32(105,105,105,255);
                Caption("chosenCount"+i,chosen.ToString());
                G<GameButton>("remove"+i).interactable=chosen>0 && pendingCommand==null;
            }
            if(promote)
            {
                Icon("promotionIcon",item==null?null:GrowthItemIcon(item));
                Caption("promotionCost",(item?.name ?? "")+"\n"+Num(Math.Min(item?.quantity ?? 0,required))+"/"+required);
            }
            int threshold=state.levels.FirstOrDefault(r=>r.level==preview.level)?.xp ?? 0;
            long gained=promote?0:FoodXp();
            Caption("gainedExperience",gained>0?"EXP +"+Num(gained):"");
            Caption("levelGain",preview.level>state.level?"+"+(preview.level-state.level):"");
            Node("gainBadge").SetActive(preview.level>state.level);
            G<Image>("progressRail").fillAmount=preview.level>=state.levelCap?1f:
                threshold>0?Mathf.Clamp01((float)preview.xp/threshold):0f;
            Caption("progress",preview.level>=state.levelCap?"EXP MAX":"exp "+Num(preview.xp)+"/"+Num(threshold));
            Node("penguins").SetActive(!promote);Node("promote").SetActive(promote);
            var clear=G<GameButton>("clear");clear.gameObject.SetActive(!promote);clear.interactable=ingredients.Count>0 && pendingCommand==null;
            var auto=G<GameButton>("autofill");auto.gameObject.SetActive(!promote);auto.interactable=pendingCommand==null && preview.level<state.levelCap;
            Caption("submitLabel",L(promote?"promotion":"level"));
            Caption("submitCost",Num(cost));
            var submit=G<GameButton>("submit");
            var buttonBounds=(RectTransform)submit.transform;
            var actionLayout=buttonBounds.parent.GetComponent<GrowthActionLayout>();
            if(!actionLayout)throw new InvalidOperationException("Original training action layout is missing.");
            actionLayout.SetPromotion(promote);
            submit.interactable=!sending && state.gold>=cost && (promote
                ? item!=null && required>0 && item.quantity>=required && (potion || state.level==state.levelCap)
                : ingredients.Count>0 && state.level<state.levelCap);
        }

        static readonly string[] GrowthStats={"power","attack","defense","health","speed","critChance","critDamage","effectiveness","resistance"};
        void PaintStatComparison(HomeHeroArt.Hero art,int level,int stars,int targetLevel,int targetStars)
        {
            int[] before=GrowthStatsAt(art,level,stars,growthState.awakenings);
            int[] after=GrowthStatsAt(art,targetLevel,targetStars,growthState.awakenings);
            Caption("powerLabel",L("power"));
            Caption("powerValues",Num(before[0]));
            Caption("powerAfter",before[0]!=after[0]?Num(after[0]):"");
            G<Image>("powerArrow").enabled=before[0]!=after[0];
            for(int i=1;i<=GrowthStats.Length;i++)
            {
                bool dual=i==GrowthStats.Length;
                int current=dual?growthState.baseDualAttackChanceBp:before[i];
                int projected=dual?current:after[i];
                string FormatStat(int value)=>i<5?value.ToString(CultureInfo.InvariantCulture):
                    (value/100m).ToString("0.0#",CultureInfo.InvariantCulture)+"%";
                Caption("statName"+i,locale.Resolve(TextPrefix+"stat."+(dual?"dualAttack":GrowthStats[i])));
                Caption("statBefore"+i,FormatStat(current));
                Caption("statAfter"+i,current!=projected?FormatStat(projected):"");
                G<Image>("statArrow"+i).enabled=current!=projected;
            }
        }
        int[] GrowthStatsAt(HomeHeroArt.Hero art,int level,int stars,int awakenings,HeroGrowthState state=null)
        {
            state??=growthState;
            var preset=art.growth;
            var steps=state.awakeningSteps.Select(s=>new HeroAwakeningStep(s.rank,s.attackFlat,s.healthFlat,s.attackPercentBp,
                s.healthPercentBp,s.defensePercentBp,s.speedFlat,s.critChanceBp,s.critDamageBp,s.effectivenessBp,s.effectResistanceBp)).ToArray();
            var basis=HeroStatCalculator.Calculate(new HeroGrowthPreset(preset.id,preset.nativeStars,preset.attackCoefficientMilli,
                preset.healthCoefficientMilli,preset.defenseCoefficientMilli,preset.speedMilli),level,stars,awakenings,steps,
                heroArt.GetSpecialty(art.id));
            var wearer=state.instanceId;
            var (attack,health)=artifacts?.EquippedStats(wearer) ?? (0,0);
            var (artifactStars,artifactLevel)=artifacts?.EquippedProgress(wearer) ?? (0,0);
            var panel=OwnedHeroStats.Equipped(basis,equipment?.Pieces(wearer) ?? Array.Empty<EquipmentPiece>(),attack,health);
            return new[]{OwnedHeroStats.CombatPower(panel,Math.Max(0,artifactStars),Math.Max(0,artifactLevel)),panel.Attack,panel.Defense,panel.MaxHealth,
                panel.Speed,panel.CritChanceBp,panel.CritDamageBp,panel.EffectivenessBp,panel.EffectResistanceBp};
        }

        void PaintSkills(HomeHeroArt.Hero art)
        {
            for(int i=0;i<3;i++)
            {
                var entry=art.skills.ElementAtOrDefault(i);
                var icon=entry?.icon;
                var button=G<GameButton>("skill"+i);
                button.gameObject.SetActive(icon && i<growthState.skills.Length);
                Icon("skillIcon"+i,icon);
                G<Image>("skillSelection"+i).enabled=i==chosenSkill;
                G<Image>("skillBurn"+i).enabled=!string.IsNullOrWhiteSpace(entry?.burnTitle);
                button.interactable=pendingCommand==null;
            }
            if(chosenSkill>=growthState.skills.Length || chosenSkill>=art.skills.Length) return;
            var skill=art.skills[chosenSkill];var track=growthState.skills[chosenSkill];
            Icon("currentIcon",skill.icon);
            Caption("skillName",skill.name+(track.rank>0?" +"+track.rank:""));
            Caption("skillSoul",skill.soul??"");
            Caption("skillCooldown",skill.cooldown??"");
            G<Image>("skillClock").enabled=!string.IsNullOrWhiteSpace(skill.cooldown);
            var upgrades=Regex.Replace(skill.upgrades ?? "","<[^>]+>","").Split('\n').Where(s=>s.TrimStart().StartsWith("+")).ToArray();
            var material=growthState.items.FirstOrDefault(i=>i.itemId==track.materialId);
            var molaIcon=material==null?null:GrowthItemIcon(material);
            var description=skill.description??"";
            if(!string.IsNullOrWhiteSpace(skill.burnTitle))
                description+="\n\n<color=#53A8E9>"+skill.burnTitle+"    "+skill.burnCost+"</color>\n"+skill.burnDescription;
            Caption("skillText",allSkillCosts?"":description);
            bool capped=track.rank>=track.maxRank;
            Node("nextRank").SetActive(!allSkillCosts);
            G<Image>("nextRankBadge").enabled=!capped;
            Caption("nextRankNumber",capped?"":"+"+(track.rank+1));
            Caption("skillRanks",capped?L("maxSkill"):Regex.Replace(upgrades.ElementAtOrDefault(track.rank)??"", @"^\+\d+\s*", ""));
            var costs=track.steps??Array.Empty<HeroGrowthSkillCost>();
            for(int i=0;i<7;i++)
            {
                var row=Node("costRow"+i);
                row.SetActive(allSkillCosts && i<costs.Length);
                if(!row.activeSelf) continue;
                var rank=costs[i];
                Caption("costRank"+i,"+"+rank.rank);
                var effect=upgrades.ElementAtOrDefault(i)??"";
                Caption("costEffect"+i,Regex.Replace(effect,@"^\+\d+\s*",""));
                Icon("costMolaIcon"+i,molaIcon);
                Caption("costMola"+i,Num(rank.mola));
                Caption("costGold"+i,Num(rank.gold));
            }
            view.LayoutGrowthSkillCosts(growth,allSkillCosts,costs.Length);
            Icon("molaIcon",molaIcon);
            Caption("molaCost",Num(track.mola));Caption("skillGold",Num(track.gold));
            Caption("skillSubmitLabel",L(track.rank>=track.maxRank?"maxSkill":"skill"));
            G<GameButton>("skillSubmit").interactable=!sending && track.rank<track.maxRank && growthState.gold>=track.gold && (material?.quantity ?? 0)>=track.mola;
        }

        void PlaceConstellation(string sign,Vector2 size)
        {
            var chart=constellations.signs.First(s=>s.sign==sign);
            float scale=Mathf.Min(size.x/1190f,size.y/527f)*.82f;
            Vector2 origin=new Vector2(.161f*size.x,-.018f*size.y);
            void Place(RectTransform rect,float x,float y,Vector2 dimensions)
            {
                rect.anchorMin=rect.anchorMax=Vector2.zero;
                rect.sizeDelta=dimensions;
                rect.anchoredPosition=origin+new Vector2(x,y)*scale;
            }
            for(int i=0;i<constellations.signs.Max(s=>s.edges.Length);i++)
            {
                var rect=G<RectTransform>("constellationEdge"+i);
                rect.gameObject.SetActive(i<chart.edges.Length);
                if(i>=chart.edges.Length)continue;
                var line=chart.edges[i];
                var direction=new Vector2(line.dx,line.dy);
                Place(rect,line.x,line.y,new Vector2(line.width,direction.magnitude)*scale);
                rect.localEulerAngles=new Vector3(0,0,-Mathf.Atan2(direction.x,direction.y)*Mathf.Rad2Deg);
            }
            int major=0,minor=0;
            foreach(var stone in chart.points)
            {
                var rect=stone.major?(RectTransform)G<GameButton>("node"+major++).transform:G<RectTransform>("constellationMinor"+minor++);
                Place(rect,stone.x,stone.y,Vector2.one*(stone.major?68:28)*scale);
            }
            view.LayoutGrowthConstellation(growth);
        }

        void PaintAwakening(HomeHeroArt.Hero art)
        {
            Caption("awakeningTitle",art.name);
            var grade=G<RectTransform>("awakeningGrade");
            view.LayoutGrowthGrade(growth,G<GameText>("awakeningTitle").preferredWidth+12f);
            HeroGradeStars.Show(grade,growthState.stars,growthState.awakenings,star,awakenedStar);
            Caption("awakeningSignName",DetailLabel("zodiac",art.zodiac));
            Caption("awakeningIdentity",DetailLabel("element",art.elementId)+"   "+DetailLabel("role",art.heroClass));
            Icon("awakeningFace",art.portrait);Icon("awakeningSign",art.zodiacIcon);
            string tint=art.elementId switch{"fire"=>"red","ice"=>"blue","light"=>"yellow","dark"=>"purple",_=>"green"};
            var stone=G<Image>("stone"+tint).sprite;
            for(int i=0;i<6;i++)
            {
                var step=growthState.awakeningSteps.ElementAtOrDefault(i);
                var button=G<GameButton>("node"+i);
                button.gameObject.SetActive(step!=null);
                ((Image)button.targetGraphic).sprite=stone;
                button.targetGraphic.color=i==chosenNode||i<growthState.awakenings?Color.white:new Color32(107,117,127,255);
                G<Image>("nodeLock"+i).gameObject.SetActive(i>growthState.awakenings);
                if(i==2 && step!=null)
                {
                    var skill=Array.FindIndex(growthState.skills,s=>s.skillId==step.skillId);
                    Icon("nodeSkill",skill<0?null:art.skills.ElementAtOrDefault(skill)?.icon);
                }
            }
            var node=growthState.awakeningSteps.ElementAtOrDefault(chosenNode);
            Caption("awakeningText",node==null?"":L("awakening")+" "+node.rank+"\n\n"+AwakeningDescription(node));
            var item=growthState.items.FirstOrDefault(i=>i.action=="awaken");
            Icon("awakeningPotionIcon",item==null?null:GrowthItemIcon(item));
            Caption("awakeningPotionStock",Num(item?.quantity??0));
            Caption("awakenSubmitLabel",growthState.awakenings==6?L("awakened"):L("usePotion"));
            G<GameButton>("awakenSubmit").interactable=!sending && item!=null && item.quantity>0 && growthState.stars>=item.value && growthState.awakenings<item.value && growthState.gold>=item.gold;
        }
        string AwakeningDescription(HeroGrowthAwakening node)
        {
            var lines=new List<string>();
            void Add(string stat,int amount,bool percent=false)
            {
                if(amount!=0) lines.Add(locale.Resolve(TextPrefix+"stat."+stat)+" +"+(percent?StatPercent(amount):Num(amount)));
            }
            Add("attack",node.attackFlat);Add("health",node.healthFlat);Add("attack",node.attackPercentBp,true);
            Add("health",node.healthPercentBp,true);Add("defense",node.defensePercentBp,true);Add("speed",node.speedFlat);
            Add("critChance",node.critChanceBp,true);Add("critDamage",node.critDamageBp,true);
            Add("effectiveness",node.effectivenessBp,true);Add("resistance",node.effectResistanceBp,true);
            if(!string.IsNullOrWhiteSpace(node.description))lines.Add(node.description);
            return string.Join("\n",lines);
        }

        async Task<double> PlayPromotionLight(HeroRosterPortrait portrait,CancellationToken token)
        {
            PlayGrowthSound("levelSuccessSound");
            double cue=Time.realtimeSinceStartupAsDouble;
            double backdropStart=cue+1.230;
            double resultStart=cue+1.270;
            portrait.ReplayPromotionStar();
            await WaitUntilCue(backdropStart,token);
            _=enterResultBackdrop(.494f,backdropStart);
            await WaitUntilCue(resultStart,token);
            return resultStart;
        }

        static async Task WaitUntilCue(double target,CancellationToken token)
        {
            // Absolute deadlines include time spent preparing the Spine and rendering.
            double remaining=target-Time.realtimeSinceStartupAsDouble;
            if(remaining>0)await Task.Delay(TimeSpan.FromSeconds(remaining),token);
            while(Time.realtimeSinceStartupAsDouble<target)
            {
                token.ThrowIfCancellationRequested();
                await Task.Yield();
            }
            token.ThrowIfCancellationRequested();
        }

        static AnimationCurve ResultBackdropCurve()
        {
            // The recording's fixed white top-bar glyphs, relative to 1.229s.
            // Visibility is measured in display RGB; Canvas opacity blends in
            // linear space over the existing near-black backdrop.
            float[] times={0,.041f,.082f,.123f,.205f,.494f};
            float[] visible={1,.89f,.725f,.63f,.415f,.135f};
            var keys=new Keyframe[times.Length];
            bool linear=QualitySettings.activeColorSpace==ColorSpace.Linear;
            float black=linear?Mathf.GammaToLinearSpace(13f/255f):13f/255f;
            for(int i=0;i<keys.Length;i++)
            {
                float light=linear?Mathf.GammaToLinearSpace(visible[i]):visible[i];
                float alpha=(1f-light)/(1f-black);
                keys[i]=new Keyframe(times[i]/.494f,Mathf.Clamp01(alpha));
            }
            for(int i=0;i<keys.Length;i++)
            {
                var key=keys[i];
                key.inTangent=i==0?0:(key.value-keys[i-1].value)/(key.time-keys[i-1].time);
                key.outTangent=i==keys.Length-1?0:(keys[i+1].value-key.value)/(keys[i+1].time-key.time);
                keys[i]=key;
            }
            return new AnimationCurve(keys);
        }

        async Task PlayPotionGrowthResult(HeroGrowthState before,HeroGrowthState after,string action,BindingScope lifetime)
        {
            lifetime.Token.ThrowIfCancellationRequested();
            var prelude=Node("potionPrelude");
            var art=artwork[after.heroId];
            var potion=before.items.First(x=>x.action==action);
            resultPortrait.Show(art);
            resultPortrait.SetVisible(false);
            bool alreadySending=sending;
            sending=true;
            try
            {
                prelude.SetActive(true);
                Icon("potionItem",GrowthItemIcon(potion));
                potionPortrait.Show(art);
                potionPortrait.ShowPromotionStar(promotionStar,G<RawImage>("potionLight"));
                _=fadeGrowth(prelude,true);
                double resultStart=await PlayPromotionLight(potionPortrait,lifetime.Token);
                var hidePrelude=fadeGrowth(prelude,false);
                lifetime.Token.ThrowIfCancellationRequested();
                await DisplayGrowthResult(before,after,action,resultStart);
                await hidePrelude;
                lifetime.Token.ThrowIfCancellationRequested();
                prelude.SetActive(false);
                potionPortrait.SetVisible(false);
            }
            finally
            {
                if(prelude)prelude.SetActive(false);
                if(screen==lifetime)sending=alreadySending;
            }
        }

        async Task DisplayGrowthResult(HeroGrowthState before,HeroGrowthState after,string action,double? startRealtime=null)
        {
            var art=artwork[after.heroId];
            var oldStats=GrowthStatsAt(art,before.level,before.stars,before.awakenings,before);
            var newStats=GrowthStatsAt(art,after.level,after.stars,after.awakenings,after);
            var (title,description,caption,from,to)=action switch
            {
                "level"=>("levelSuccess","levelRaised","rankLevel",before.level,after.level),
                "promote"=>("promotionSuccess","starsRaised","levelCap",before.levelCap,after.levelCap),
                "ascend"=>("promotionSuccess","starsRaised","rankStars",before.stars,after.stars),
                "awaken"=>("awakened","awakeningRaised","awakening",before.awakenings,after.awakenings),
                _=>throw new ArgumentOutOfRangeException(nameof(action))
            };
            Caption("resultTitle",L(title)); Caption("resultDescription",L(description)); Caption("resultRankCaption",L(caption));
            var gainColor=new Color32(197,143,66,255);
            string prefix=action=="level"?"Lv.":"";
            string previousRank=prefix+from;
            if(action!="level") previousRank="<color=#FFFFFF>"+previousRank+"</color>";
            Caption("resultRank",previousRank+"  ›  "+prefix+to);
            bool levelResult=action=="level";
            bool numericResult=levelResult || action=="promote";
            Node("resultLevelArt").SetActive(numericResult);
            G<GameText>("resultRank").gameObject.SetActive(!numericResult);
            var previousNumber=G<GameText>("resultLevelBefore");
            if(!resultWhiteDigits)resultWhiteDigits=previousNumber.font;
            previousNumber.font=levelResult?G<GameText>("resultLevelAfter").font:resultWhiteDigits;
            previousNumber.fontSharedMaterial=previousNumber.font.material;
            foreach(var key in new[]{"resultLevelBefore","resultLevelAfter"})
            {
                var number=G<GameText>(key);
                string tag=key=="resultLevelBefore"?"ResultLevelBeforeTag":"ResultLevelAfterTag";
                number.transform.parent.Find(tag).gameObject.SetActive(levelResult);
                number.color=Color.white;
            }
            Caption("resultLevelBefore",from.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Caption("resultLevelAfter",to.ToString(System.Globalization.CultureInfo.InvariantCulture));
            bool showRankGain=action!="level" && to>from;
            var rankArrow=G<Image>("resultRankArrow");
            rankArrow.color=gainColor;
            rankArrow.enabled=showRankGain;
            Caption("resultRankGain",showRankGain?Num(to-from):"");
            for(int i=0;i<4;i++)
            {
                Caption("resultName"+i,i==0?L("power"):locale.Resolve(TextPrefix+"stat."+GrowthStats[i]));
                Caption("resultBefore"+i,Num(oldStats[i]));
                Caption("resultAfter"+i,"›   "+Num(newStats[i]));
                bool increased=newStats[i]>oldStats[i];
                var arrow=G<Image>("resultDeltaArrow"+i);
                arrow.color=gainColor;
                arrow.enabled=increased;
                Caption("resultBonus"+i,increased?Num(newStats[i]-oldStats[i]):"");
            }
            var result=Node("result");
            result.SetActive(true);
            view.LayoutGrowthResult(growth);
            Icon("resultFace",resultPortrait.Show(art)?null:art.illustration?art.illustration:art.portrait);
            var lightOrigin=G<RectTransform>("resultLightOrigin");
            var bounds=((RectTransform)result.transform).rect;
            if(bounds.width>0 && bounds.height>0)
                G<MerurinClaimEffect>("resultLight").Play(lightOrigin,720f*bounds.width/bounds.height/.44f);
            await enterGrowthResult(action=="level"?.18f:.43f,startRealtime);
        }

        async Task SubmitGrowth(CancellationToken token)
        {
            if(sending || growthState==null || selected==null || selected.instanceId!=growthState.instanceId) return;
            string id=growthState.instanceId;
            var old=growthState;var art=artwork[selected.templateId];
            var request=pendingCommand;
            if(request==null)
            {
                request=new HeroGrowthCommand{requestId=Guid.NewGuid().ToString("N"),action=section,quantity=1};
                if(section=="level")
                    request.materials=ingredients.Select(x=>new HeroGrowthMaterial{itemId=x.Key,quantity=x.Value}).ToArray();
                if(section=="promotion")
                {
                    var mat=old.items.FirstOrDefault(x=>x.itemId==(promotionItemId??old.promotion?.itemId));
                    if(mat==null)return;
                    request.action=mat.action;request.itemId=mat.itemId;
                }
                if(section=="awakening"){request.action="awaken";request.itemId=old.items.First(i=>i.action=="awaken").itemId;}
                if(section=="skill")request.skillId=old.skills[chosenSkill].skillId;
                pendingCommand=request;
            }
            sending=true;Caption("status","");PaintGrowth();
            try
            {
                var updated=await growthApi.ApplyGrowthAsync(id,request,token);
                token.ThrowIfCancellationRequested();
                if(selected?.instanceId!=id || updated.instanceId!=id)return;
                if(request.action!="skill")
                {
                    // Parse and allocate the result portrait before the success cue starts.
                    // Cold allocation must not postpone the source animation's result entrance.
                    resultPortrait.Show(art);
                    resultPortrait.SetVisible(false);
                }
                double? resultStart=null;
                if(request.action=="promote")
                    resultStart=await PlayPromotionLight(trainingPortrait,token);
                if(selected?.instanceId!=id)return;
                growthState=updated;selected.level=updated.level;selected.stars=updated.stars;selected.awakenings=updated.awakenings;
                pendingCommand=null;ingredients.Clear();promotionItemId=null;
                if (section=="level" && updated.level>=updated.levelCap && updated.stars<6)section="promotion";
                if (section=="promotion" && updated.level<updated.levelCap)section="level";
                SetGrowthTopBar(section,updated);
                if(request.action=="skill")
                {
                    PlayGrowthSound("skillSuccessSound");
                    G<MerurinClaimEffect>("skillLight").Play(G<Image>("skillIcon"+chosenSkill).rectTransform,170f);
                }
                else if(request.action=="ascend"||request.action=="awaken")
                    await PlayPotionGrowthResult(old,updated,request.action,screen);
                else if(request.action=="level"||request.action=="promote")
                {
                    if(request.action=="level")PlayGrowthSound("levelSuccessSound");
                    await DisplayGrowthResult(old,updated,request.action,resultStart);
                }
                Refresh(false);PaintGrowth();
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){}
            catch(HeroGrowthRejectedException)
            {
                if(token.IsCancellationRequested)return;
                Caption("status",L("applyError"));
                try
                {
                    var state=await growthApi.FetchGrowthAsync(id,token);
                    if(token.IsCancellationRequested || selected?.instanceId!=id)return;
                    growthState=state;pendingCommand=null;ingredients.Clear();promotionItemId=null;
                    SetGrowthTopBar(section,state);
                }
                catch(Exception error) when(!token.IsCancellationRequested)
                {
                    Debug.LogWarning("Hero growth refresh: "+error.GetType().Name);
                }
            }
            catch(Exception error)
            {
                if(!token.IsCancellationRequested) Caption("status",L("applyError"));
                Debug.LogWarning("Hero growth submit: "+error.GetType().Name);
            }
            finally{sending=false;if(!token.IsCancellationRequested && growth)PaintGrowth();}
        }
    }
}
