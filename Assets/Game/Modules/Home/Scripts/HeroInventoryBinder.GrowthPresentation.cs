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
            if(section=="memory"){PaintMemoryPage(art);return;}
            if(section==null)return;
            var back=G<GameButton>("back");
            back.KeepBrightnessWhenDisabled=true;
            back.interactable=!sending;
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
                    new Vector2(portraitCentre,0),new Vector2(skills?-26:11,0),skills);
                trainingPortrait.ShowWithFallback(art,images,G<Image>("portrait"));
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
            PaintImprintEffects(releaseCount,focusCount);
            var list=G<ScrollRect>("imprintScroll");
            list.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,Math.Max(1,Math.Max(releaseCount,focusCount))*HeroInventory.ImprintRowPitch);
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

        // art（HomeHeroArt.Hero）为当前英雄的展示资源。返回 void，同步升级或升星预览、实际材料消耗和提交按钮。
        void PaintTraining(HomeHeroArt.Hero art)
        {
            bool promote=section=="promotion";
            // Both flows keep TrainingShade under the materials. Blocking input during the
            // request must not dim the selected offering and the available actions a second time.
            void Gate(GameButton button,bool available,bool allowRetry=false)
            {
                bool busy=sending || (!allowRetry && pendingCommand!=null);
                button.KeepBrightnessWhenDisabled=busy && available;
                button.interactable=!busy && available;
            }
            var materials=TrainingMaterials();
            var state=growthState;
            var item=state.items.FirstOrDefault(i=>i.itemId==(promotionItemId??state.promotion?.itemId));
            bool potion=promote && item?.action=="ascend";
            foreach(string key in new[]{"previousTrainingHero","nextTrainingHero"})
            {
                var arrow=G<GameButton>(key);
                arrow.gameObject.SetActive(!promote && visible.Length>1);
                Gate(arrow,true);
            }
            int required=potion?1:state.promotion?.quantity ?? 0;
            Dictionary<string,int> flowers=null;
            int offered=potion?(int)Math.Min(1,item.quantity):promote?HeroGrowthSelection.BloomOffer(state,out flowers):0;
            bool canCombine=promote && !potion && item!=null && item.quantity<required && BloomCost.AllowsSubstitutes(item.itemId);
            Caption("trainingHint",potion?locale.Resolve("bag.growth.ascend"):canCombine
                ?string.Format(CultureInfo.InvariantCulture,L("combineHint"),BloomCost.Ratio)
                :L(promote?"bloomHint":"levelHint"));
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
            var gradeArrow=G<Image>("gradeArrow");
            gradeArrow.enabled=newStars!=state.stars;
            gradeArrow.rectTransform.localScale=Vector3.one*.68f;
            if(newStars!=state.stars)HeroGradeStars.Show(nextGrade,newStars,state.awakenings,star,awakenedStar);
            void PaintLevel(string key,int value,bool visible)
            {
                var label=G<GameText>(key);
                var prefix=label.transform.Find("LevelPrefix").GetComponent<Image>();
                // At 600px high the recorded Lv.36 is 62px wide including the 43:30 tag.
                const float height=44f, width=height*43f/30f;
                label.fontSize=height;
                label.margin=new Vector4(width,0,0,0);
                prefix.rectTransform.sizeDelta=new Vector2(width,height);
                prefix.enabled=visible;
                Caption(key,visible?value.ToString(CultureInfo.InvariantCulture):"");
            }
            PaintLevel("level",state.level,true);
            G<Image>("levelArrow").enabled=preview.level!=state.level;
            PaintLevel("levelAfter",preview.level,preview.level!=state.level);
            int nextCap=promote && state.starLevelCaps!=null && newStars>=1 && newStars<=state.starLevelCaps.Length
                ?state.starLevelCaps[newStars-1]:state.levelCap;
            bool higherCap=promote && nextCap!=state.levelCap;
            G<GameText>("cap").fontSize=G<GameText>("capAfter").fontSize=39;
            Caption("capLabel",L("levelCap"));
            Caption("cap",state.levelCap.ToString());
            G<Image>("capArrow").enabled=higherCap;
            Caption("capAfterLabel",higherCap?L("levelCap"):"");
            Caption("capAfter",higherCap?nextCap.ToString():"");
            PaintStatComparison(art,state.level,state.stars,preview.level,newStars);
            var imprint = G<Image>("trainingImprint");
            PaintMemoryBadge(imprint, state.imprintRank, true);
            var imprintLock=imprint.transform.parent.Find(NodeLabel.Path("Memory imprint lock"));
            if(imprintLock)imprintLock.gameObject.SetActive(state.imprintRank==0);
            Caption("trainingImprintStat",growthState.imprintRank>0 ? MemoryBonus(growthState.imprintRank) : L("imprintUnavailable"));
            Caption("itemHeading",promote?L("bloomHeading"):L("penguinHeading")+"  "+
                materials.Sum(m=>(decimal)m.quantity).ToString("N0",CultureInfo.InvariantCulture));
            for(int i=0;i<4;i++)
            {
                var row=G<GameButton>("row"+i);
                var mat=materials.ElementAtOrDefault(i);
                row.gameObject.SetActive(mat!=null);
                if(mat==null)continue;
                ingredients.TryGetValue(mat.itemId,out int chosen);
                if(promote)
                {
                    chosen=0;
                    if(potion && mat==item) chosen=offered;
                    else if(flowers!=null) flowers.TryGetValue(mat.itemId,out chosen);
                }
                bool eligible=!promote || state.promotion?.itemId==mat.itemId || mat.action=="ascend" || chosen>0;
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
                Gate(row,promote?eligible:mat.quantity>chosen && preview.level<state.levelCap);
                if(i>=3)continue;
                Icon("chosenIcon"+i,GrowthItemIcon(mat));
                var chosenFace=G<BindingMap>("chosenFace"+i);
                foreach(var key in new[]{"frame","portrait"})
                    chosenFace.Require<Image>(key).color=chosen>0?Color.white:new Color32(105,105,105,255);
                Caption("chosenCount"+i,chosen.ToString());
                Gate(G<GameButton>("remove"+i),chosen>0);
            }
            if(promote)
            {
                Icon("promotionIcon",item==null?null:GrowthItemIcon(item));
                // The offering centre is 9 source units right of its 520-unit socket.
                var price=G<GameText>("promotionCost");
                price.margin=new Vector4(27,0,0,12);
                price.fontSize=28;
                price.lineSpacing=16;
                Caption("promotionCost",(item?.name ?? "")+"\n"+Num(offered)+"/"+required);
            }
            int threshold=state.levels.FirstOrDefault(r=>r.level==preview.level)?.xp ?? 0;
            long gained=promote?0:FoodXp();
            var gainText=G<GameText>("gainedExperience");
            var gainBadge=G<GameText>("levelGain");
            var outlined=G<GameText>("statBefore1");
            if(gainText.font==outlined.font)gainText.fontSharedMaterial=outlined.fontSharedMaterial;
            if(gainBadge.font==outlined.font)gainBadge.fontSharedMaterial=outlined.fontSharedMaterial;
            gainText.color=new Color32(217,119,30,255);
            gainBadge.fontSize=29;
            Caption("gainedExperience",gained>0?"EXP +"+Num(gained):"");
            Caption("levelGain",preview.level>state.level?"+"+(preview.level-state.level):"");
            Node("gainBadge").SetActive(preview.level>state.level);
            G<Image>("progressRail").fillAmount=preview.level>=state.levelCap?1f:
                threshold>0?Mathf.Clamp01((float)preview.xp/threshold):0f;
            Caption("progress",preview.level>=state.levelCap?"EXP MAX":"exp "+Num(preview.xp)+"/"+Num(threshold));
            Node("penguins").SetActive(!promote);Node("promote").SetActive(promote);
            bool offer=OfferPromotion;
            var clear=G<GameButton>("clear");clear.gameObject.SetActive(!promote && !offer);Gate(clear,ingredients.Count>0);
            var auto=G<GameButton>("autofill");auto.gameObject.SetActive(!promote);
            Caption("autofillLabel",L(offer?"promotion":"auto"));
            Gate(auto,offer || state.level<state.levelCap && materials.Any(m=>m.quantity>0));
            Caption("submitLabel",L(promote?"promotion":"level"));
            Caption("submitCost",Num(cost));
            var submit=G<GameButton>("submit");
            var buttonBounds=(RectTransform)submit.transform;
            var actionLayout=buttonBounds.parent.GetComponent<GrowthActionLayout>();
            if(!actionLayout)throw new InvalidOperationException("Original training action layout is missing.");
            submit.gameObject.SetActive(!offer);
            actionLayout.SetPromotion(promote,offer);
            Gate(submit,state.gold>=cost && (promote
                ? item!=null && required>0 && offered>=required && (potion || state.level==state.levelCap)
                : ingredients.Count>0 && state.level<state.levelCap),allowRetry:true);
        }

        static readonly string[] GrowthStats={"power","attack","defense","health","speed","critChance","critDamage","effectiveness","resistance"};
        // index 为当前属性行编号，0 表示战斗力。返回对应本地化名称，不依赖升级页是否打开过。
        string GrowthStatTitle(int index) => index == 0 ? L("power")
            : locale.Resolve(TextPrefix + "stat." + (index == GrowthStats.Length ? "dualAttack" : GrowthStats[index]));

        void PaintStatComparison(HomeHeroArt.Hero art,int level,int stars,int targetLevel,int targetStars)
        {
            int[] before=GrowthStatsAt(art,level,stars,growthState.awakenings);
            int[] after=GrowthStatsAt(art,targetLevel,targetStars,growthState.awakenings);
            Caption("powerLabel",GrowthStatTitle(0));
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
                Caption("statName"+i,GrowthStatTitle(i));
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
            var panel=OwnedHeroStats.Equipped(basis,equipment?.Pieces(wearer) ?? Array.Empty<EquipmentPiece>(),attack,health,
                OwnedHeroStats.Focus(art,state.imprintSelf,state.imprintRank));
            return new[]{OwnedHeroStats.CombatPower(panel,Math.Max(0,artifactStars),Math.Max(0,artifactLevel)),panel.Attack,panel.Defense,panel.MaxHealth,
                panel.Speed,panel.CritChanceBp,panel.CritDamageBp,panel.EffectivenessBp,panel.EffectResistanceBp};
        }

        const float SkillCostHalfDuration=.18f;
        readonly List<(RectTransform rect,CanvasGroup group,Vector2 origin,float alpha,bool interactable,bool ignoreParents)> skillMotionParts=new(4);
        bool SwitchingSkillCosts=>skillMotionParts.Count!=0;
        float skillCostElapsed;
        int skillMotionFrame;
        bool skillCostSwitched;

        void ChooseGrowthSkill(int index)
        {
            if(sending || pendingCommand!=null || SwitchingSkillCosts || index==chosenSkill ||
                section!="skill" || selected==null || !artwork.TryGetValue(selected.templateId,out var art) ||
                growthState==null || index>=growthState.skills.Length || index>=art.skills.Length) return;
            chosenSkill=index;
            PaintSkills(art);
            // The actual skill information changes on release. Only the selection rim lights up.
            var rim=G<Image>("skillSelection"+index);
            rim.CrossFadeAlpha(0f,0f,true);
            rim.CrossFadeAlpha(1f,.12f,true);
        }

        void BeginSkillCostSwitch()
        {
            if(SwitchingSkillCosts || section!="skill" || growthState==null || selected==null || sending) return;
            // Stationary skill buttons share the detail column. Exclude them from its
            // fade and compensate its slide without changing the saved hierarchy.
            void Capture(RectTransform rect,bool fixedSlot)
            {
                if(!rect.TryGetComponent<CanvasGroup>(out var group))group=rect.gameObject.AddComponent<CanvasGroup>();
                skillMotionParts.Add((rect,group,rect.anchoredPosition,group.alpha,group.interactable,group.ignoreParentGroups));
                group.interactable=false;
                if(fixedSlot)group.ignoreParentGroups=true;
            }
            Capture((RectTransform)G<Image>("currentIcon").transform.parent,false);
            for(int i=0;i<3;i++)Capture((RectTransform)G<GameButton>("skill"+i).transform,true);
            skillMotionFrame=Time.frameCount;
            skillCostElapsed=0;
            skillCostSwitched=false;
        }

        void TickSkillCostSwitch(float dt)
        {
            if(!SwitchingSkillCosts)return;
            if(section!="skill" || selected==null || !artwork.TryGetValue(selected.templateId,out var art))
            {
                StopSkillCostSwitch();
                return;
            }
            skillCostElapsed+=dt;
            if(!skillCostSwitched && skillCostElapsed>=SkillCostHalfDuration)
            {
                skillCostSwitched=true;
                allSkillCosts=!allSkillCosts;
                PaintSkills(art);
            }
            if(skillCostElapsed>=2*SkillCostHalfDuration){StopSkillCostSwitch();return;}
            float phase=1f-Mathf.Abs(1f-skillCostElapsed/SkillCostHalfDuration);
            var column=skillMotionParts[0];
            // Both directions advance in even steps over about 450 of the 864 reference pixels.
            var offset=Vector2.right*(column.rect.rect.width*.52f*phase);
            column.group.alpha=column.alpha*(1f-phase);
            column.rect.anchoredPosition=column.origin+offset;
            for(int i=1;i<skillMotionParts.Count;i++)
            {
                var slot=skillMotionParts[i];
                slot.rect.anchoredPosition=slot.origin-offset;
            }
        }

        void StopSkillCostSwitch()
        {
            foreach(var part in skillMotionParts)
            {
                if(!part.group)continue;
                part.rect.anchoredPosition=part.origin;
                part.group.alpha=part.alpha;
                part.group.ignoreParentGroups=part.ignoreParents;
                part.group.interactable=part.interactable;
            }
            skillMotionParts.Clear();
        }

        void PaintSkills(HomeHeroArt.Hero art)
        {
            for(int i=0;i<3;i++)
            {
                var entry=art.skills.ElementAtOrDefault(i);

                var button=G<GameButton>("skill"+i);
                button.gameObject.SetActive(entry != null && i<growthState.skills.Length);
                upgradeSkills[i].SetRank(growthState.skills.ElementAtOrDefault(i)?.rank??0);
                images.Skill(G<Image>("skillIcon"+i),art.id,entry?.id);
                G<Image>("skillSelection"+i).enabled=i==chosenSkill;
                G<Image>("skillBurn"+i).enabled=!string.IsNullOrWhiteSpace(entry?.burnTitle);
                button.interactable=pendingCommand==null;
            }
            if(chosenSkill>=growthState.skills.Length || chosenSkill>=art.skills.Length) return;
            var details=G<GameButton>("skillDetails");
            var buttonArt=view.Root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            ((Image)details.targetGraphic).sprite=buttonArt.Require<Image>(allSkillCosts?"manageFilterWhiteArt":"manageFilterBlackArt").sprite;
            details.transform.Find("Switch").GetComponent<Image>().color=allSkillCosts?new Color32(0,0,0,255):new Color32(130,130,134,255);
            details.transition=allSkillCosts?Selectable.Transition.None:Selectable.Transition.SpriteSwap;
            var skill=art.skills[chosenSkill];var track=growthState.skills[chosenSkill];
            currentRank.Set(false,track.rank,0);
            images.Skill(G<Image>("currentIcon"),art.id,skill.id);
            Caption("skillName",skill.name);
            G<GameText>("skillSoul").fontSize=26f;
            G<GameText>("skillCooldown").fontSize=26f;
            Caption("skillSoul",skill.soul??"");
            var stage=skill.DetailsAt(growthState.awakenings);
            Caption("skillCooldown",stage.Cooldown??"");
            G<Image>("skillClock").enabled=!string.IsNullOrWhiteSpace(stage.Cooldown);
            var upgrades=Regex.Replace(skill.upgrades ?? "","<[^>]+>","").Split('\n').Where(s=>s.TrimStart().StartsWith("+")).ToArray();
            var material=growthState.items.FirstOrDefault(i=>i.itemId==track.materialId);
            var molaIcon=material==null?null:GrowthItemIcon(material);
            var ruleTint=new Color32(203,199,193,78);
            G<Image>("skillHeadDivider").color=ruleTint;
            G<RectTransform>("skillFooterRule").GetComponent<Image>().color=ruleTint;
            var description=stage.Description??"";
            int burnStart=string.IsNullOrWhiteSpace(skill.burnTitle)?-1:description.Length;
            // Reserve the rule gap in ems so it follows the fitted type on longer skills.
            if(burnStart>=0)
                description+="<line-height=1.30em>\n\n</line-height><color=#53A8E9>"+skill.burnTitle+
                    "<pos=61%>"+skill.burnCost+"</color><line-height=1.18em>\n</line-height>"+skill.burnDescription;
            var text=G<GameText>("skillText");
            text.color=new Color32(143,143,143,255);
            text.lineSpacing=9f;
            text.fontSizeMax=27.5f;
            text.fontSizeMin=20f;
            text.enableAutoSizing=true;
            text.text=allSkillCosts?"":description;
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
                G<GameText>("costRank"+i).color=new Color32(170,170,172,255);
                G<GameText>("costEffect"+i).color=new Color32(157,157,156,255);
                Caption("costRank"+i,"+"+rank.rank);
                var effect=upgrades.ElementAtOrDefault(i)??"";
                Caption("costEffect"+i,Regex.Replace(effect,@"^\+\d+\s*",""));
                Icon("costMolaIcon"+i,molaIcon);
                Caption("costMola"+i,Num(rank.mola));
                Caption("costGold"+i,Num(rank.gold));
            }
            view.LayoutGrowthSkillCosts(growth,allSkillCosts,costs.Length);
            // The hero-art catalog carries the cost as localized text. Read just its
            // numeric value: 20-soul skills have two header flames but one inline glyph.
            bool doubleSoul=burnStart>=0 && int.TryParse(Regex.Match(skill.burnCost??"", @"[0-9]+").Value,
                NumberStyles.None,CultureInfo.InvariantCulture,out int cost) && cost>=20;
            view.LayoutGrowthSoul(growth,burnStart,allSkillCosts,doubleSoul);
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
            images.Thumb(G<Image>("awakeningFace"),art.id);Icon("awakeningSign",art.zodiacIcon);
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
                    images.Skill(G<Image>("nodeSkill"),art.id,skill<0?null:art.skills.ElementAtOrDefault(skill)?.id);
                }
            }
            var node=growthState.awakeningSteps.ElementAtOrDefault(chosenNode);
            Caption("awakeningText",node==null?"":L("awakening")+" "+node.rank+"\n\n"+AwakeningDescription(node));
            var item=growthState.items.FirstOrDefault(i=>i.action=="awaken");
            bool complete=growthState.awakenings>=6;
            Icon("awakeningPotionIcon",complete||item==null?null:GrowthItemIcon(item));
            G<Image>("awakeningPotionIcon").gameObject.SetActive(!complete && item!=null);
            Caption("awakeningPotionStock",complete?"":Num(item?.quantity??0));
            G<GameText>("awakeningPotionStock").gameObject.SetActive(!complete && item!=null);
            Caption("awakenSubmitLabel",complete?L("awakened"):L("usePotion"));
            G<GameButton>("awakenSubmit").interactable=!sending &&
                CanAwakenWithPotion(item,growthState.level,growthState.stars,growthState.awakenings) &&
                item.quantity>0 && growthState.gold>=item.gold;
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

        // portrait（HeroRosterPortrait）为演出立绘，token（CancellationToken）控制窗口生命周期，
        // started（double?）为已播放的升星光效起点。返回 Task<double>，给出成功结果的显示时刻。
        async Task<double> PlayPromotionLight(HeroRosterPortrait portrait,CancellationToken token,double? started=null)
        {
            PlayGrowthSound("levelSuccessSound");
            double now=Time.realtimeSinceStartupAsDouble;
            double cue=started.HasValue?Math.Max(started.Value,now-1.230):now;
            double backdropStart=cue+1.230;
            double resultStart=cue+1.270;
            if(!started.HasValue)portrait.ReplayPromotionStar();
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
            bool alreadySending=sending;
            sending=true;
            try
            {
                prelude.SetActive(true);
                Icon("potionItem",GrowthItemIcon(potion));
                await potionPortrait.ShowAsync(art);
                lifetime.Token.ThrowIfCancellationRequested();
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
            var gainColor=new Color32(174,90,16,255);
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
            var nextNumber=G<GameText>("resultLevelAfter");
            previousNumber.font=levelResult?nextNumber.font:resultWhiteDigits;
            // The white cap digits carry more transparent padding than the orange Lv. digits.
            previousNumber.fontSize=levelResult?nextNumber.fontSize:nextNumber.fontSize*1.22f;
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
                // The comparison in the result strip uses ungrouped integers, including power.
                Caption("resultBefore"+i,oldStats[i].ToString(CultureInfo.InvariantCulture));
                G<GameText>("resultAfter"+i).color=new Color32(255,126,0,255);
                Caption("resultAfter"+i,"›   "+newStats[i].ToString(CultureInfo.InvariantCulture));
                bool increased=newStats[i]>oldStats[i];
                var arrow=G<Image>("resultDeltaArrow"+i);
                arrow.color=gainColor;
                arrow.enabled=increased;
                G<GameText>("resultBonus"+i).color=gainColor;
                Caption("resultBonus"+i,increased?(newStats[i]-oldStats[i]).ToString(CultureInfo.InvariantCulture):"");
            }
            var result=Node("result");
            result.SetActive(true);
            view.LayoutGrowthResult(growth);
            resultPortrait.ShowWithFallback(art,images,G<Image>("resultFace"));
            var lightOrigin=G<RectTransform>("resultLightOrigin");
            var bounds=((RectTransform)result.transform).rect;
            if(bounds.width>0 && bounds.height>0)
                G<MerurinClaimEffect>("resultLight").Play(lightOrigin,720f*bounds.width/bounds.height/.44f);
            await enterGrowthResult(action=="level"?.18f:.43f,startRealtime);
        }

        // token（CancellationToken）由养成窗口持有。返回 Task，在服务端确认扣款并刷新显示或处理失败后完成。
        async Task SubmitGrowth(CancellationToken token)
        {
            if(sending || SwitchingSkillCosts || growthState==null || selected==null || selected.instanceId!=growthState.instanceId) return;
            string id=growthState.instanceId;
            var old=growthState;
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
                    if(mat.action=="promote")
                    {
                        if(old.promotion==null || old.promotion.quantity<=0 || old.gold<old.promotion.gold ||
                            HeroGrowthSelection.BloomOffer(old,out var costs)!=old.promotion.quantity) return;
                        request.materials=costs.Select(x=>new HeroGrowthMaterial{itemId=x.Key,quantity=x.Value}).ToArray();
                    }
                }
                if(section=="awakening")
                {
                    var potion=old.items.FirstOrDefault(i=>i.action=="awaken");
                    if(!CanAwakenWithPotion(potion,old.level,old.stars,old.awakenings) || potion.quantity<=0 || old.gold<potion.gold)return;
                    request.action="awaken";request.itemId=potion.itemId;
                }
                if(section=="skill")request.skillId=old.skills[chosenSkill].skillId;
                pendingCommand=request;
            }
            StopPenguinLights();
            sending=true;Caption("status","");PaintGrowth();
            try
            {
                double? started=null;
                if(request.action=="promote")
                {
                    started=Time.realtimeSinceStartupAsDouble;
                    trainingPortrait.ReplayPromotionStar();
                }
                var updated=await ApplyWithOfferingLight(id,request,token);
                token.ThrowIfCancellationRequested();
                if(selected?.instanceId!=id || updated.instanceId!=id)return;
                double? resultStart=null;
                if(request.action=="promote")
                    resultStart=await PlayPromotionLight(trainingPortrait,token,started);
                if(selected?.instanceId!=id)return;
                growthState=updated;selected.level=updated.level;selected.stars=updated.stars;selected.awakenings=updated.awakenings;
                SyncImprint(selected,updated);
                if(updated.skills!=null)selected.skillPlus=updated.skills.Sum(s=>s.rank);
                pendingCommand=null;ingredients.Clear();promotionItemId=null;
                if(request.action=="promote")
                {
                    // At the end of the flower sweep the result dissolves over the updated roster.
                    section=null;
                    _=fadeGrowth(Node("page"),false);
                    Refresh(false);
                }
                else if(section=="promotion" && updated.level<updated.levelCap)section="level";
                SetGrowthTopBar(section??"hero",updated);
                if(request.action=="skill")
                {
                    PlayGrowthSound("skillSuccessSound");
                    G<MerurinClaimEffect>("skillLight").Play(G<Image>("skillIcon"+chosenSkill).rectTransform,170f);
                }
                else if(request.action=="ascend"||request.action=="awaken")
                    await PlayPotionGrowthResult(old,updated,request.action,screen);
                else if(request.action=="level"||request.action=="promote")
                {
                    if(request.action=="level")
                    {
                        PlayGrowthSound("levelSuccessSound");
                        if(updated.level>old.level)PlayLevelVoice(selected.templateId);
                    }
                    await DisplayGrowthResult(old,updated,request.action,resultStart);
                    if(request.action=="promote")
                    {
                        token.ThrowIfCancellationRequested();
                        trainingPortrait.SetVisible(false);
                        return;
                    }
                }
                Refresh(false);PaintGrowth();
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){}
            catch(HeroGrowthRejectedException errorResponse)
            {
                if(token.IsCancellationRequested)return;
                Caption("status",L(errorResponse.Code=="growth_materials_changed"?"materialsChanged":"applyError"));
                try
                {
                    var state=await growthApi.FetchGrowthAsync(id,token);
                    if(token.IsCancellationRequested || selected?.instanceId!=id)return;
                    growthState=state;pendingCommand=null;ingredients.Clear();promotionItemId=null;
                    SyncImprint(selected,state);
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

        // id（string）是英雄实例，request（HeroGrowthCommand）为已锁定的报价，token（CancellationToken）随页面取消。
        // 返回 Task<HeroGrowthState>，等待时只点亮本次材料或技能，属性和结果均由提交回执决定。
        async Task<HeroGrowthState> ApplyWithOfferingLight(string id, HeroGrowthCommand request, CancellationToken token)
        {
            PenguinLight pulse=null;
            try
            {
                if(request.action=="level") PulsePenguins();
                else if (growthCircle?.page && request.action is "ascend" or "awaken" or "skill")
                {
                    string key=request.action=="skill"?"skillIcon"+chosenSkill:
                        request.action=="awaken"?"awakeningPotionIcon":"promotionIcon";
                    pulse=new PenguinLight(G<Image>(key).rectTransform,growthCircle.page,G<MerurinClaimEffect>("skillLight").material)
                        {Strength=.55f};
                }
                var receipt=growthApi.ApplyGrowthAsync(id,request,token);
                double start=Time.unscaledTimeAsDouble;
                while(pulse!=null && !receipt.IsCompleted && !token.IsCancellationRequested)
                {
                    float age=(float)(Time.unscaledTimeAsDouble-start);
                    pulse.Show(1f-Mathf.InverseLerp(0,.35f,age),.72f+.24f*Mathf.Cos(age*6));
                    await Task.Yield();
                }
                return await receipt;
            }
            finally
            {
                if(request.action=="level" && !token.IsCancellationRequested) StopPenguinLights();
                pulse?.Destroy();
            }
        }
    }
}
