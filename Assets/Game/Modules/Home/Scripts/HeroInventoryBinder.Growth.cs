using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed partial class HeroInventoryBinder
    {
        const string GrowthPrefix="home.growth.";
        BindingMap growth, inventoryMap;
        HeroGrowthState growthState;
        string selectedGrowthId, section;
        int growthRead, chosenSkill, chosenNode;
        bool overview, sending, allSkillCosts;
        string promotionItemId;
        HeroGrowthCommand pendingCommand;
        HeroRosterPortrait trainingPortrait,resultPortrait,potionPortrait;
        readonly UiAudioPlayback.OneShots growthSounds=new UiAudioPlayback.OneShots();
        InspectionPanel growthTooltip;
        Func<GameObject,bool,Task<bool>> fadeGrowth;
        Func<float,double?,Task<bool>> enterResultBackdrop,enterGrowthResult;
        CanvasGroup[] gearOnly;
        readonly Dictionary<string,int> ingredients=new Dictionary<string,int>();

        bool GrowthOverlayVisible => growth && (Node("page").activeSelf || Node("imprintModal").activeSelf ||
            Node("potionPrelude").activeSelf || Node("result").activeSelf);
        public string HelpShortcut => !roster ? tab switch
        {
            Tab.Equipment=>"infoinve1_3",Tab.Artifacts=>"infoinve1_4",
            Tab.Materials=>"infoinve1_5",Tab.Tools=>"infoinve1_8",_=>"infoinve1_1"
        } : section switch
        {
            "level"=>"growth_1","promotion"=>"growth_1","awakening"=>"growth_2",
            "imprint"=>"growth_3","memory"=>"growth_3","skill"=>"growth_4",_=>"infounit1_2"
        };
        T G<T>(string key) where T:UnityEngine.Object => growth.Require<T>(key);
        T Inv<T>(string key) where T:UnityEngine.Object => inventoryMap.Require<T>(key);
        GameObject Node(string key)=>G<GameObject>(key);
        string L(string key)=>locale.Resolve(GrowthPrefix+key);
        void Caption(string key,string value)=>G<GameText>(key).text=value;
        void Icon(string key,Sprite sprite)=>SetSprite(G<Image>(key),sprite);

        readonly HeroSkillButton[] overviewSkills=new HeroSkillButton[3];
        readonly HeroSkillButton[] upgradeSkills=new HeroSkillButton[3];
        NotificationBadgeBinder currentRank;

        void BindSkillRanks()
        {
            for(int i=0;i<3;i++)
            {
                overviewSkills[i]=new HeroSkillButton(Inv<GameButton>("heroGrowthSkill"+i).GetComponent<BindingMap>());
                var button=G<GameButton>("skill"+i).GetComponent<BindingMap>();
                upgradeSkills[i]=new HeroSkillButton(button);
                // The selected rim is an extra child in this page, above the shared skill art.
                button.Require<BindingMap>("enhancement").transform.SetAsLastSibling();
            }
            currentRank=new NotificationBadgeBinder(G<BindingMap>("currentRank"));
            var submit=G<GameText>("skillSubmitLabel");
            submit.font=G<GameText>("skillName").font;
            submit.fontSharedMaterial=submit.font.material;
            submit.fontStyle=TMPro.FontStyles.Normal;
            submit.fontWeight=TMPro.FontWeight.Regular;
            submit.enableAutoSizing=false;
            submit.fontSize=31f;
            submit.characterSpacing=0;
            submit.alignment=TMPro.TextAlignmentOptions.Center;
        }

        // scope（BindingScope）管理英雄养成页事件和生命周期。返回 void，绑定各操作及材料选择。
        void BindHeroGrowth(BindingScope scope)
        {
            inventoryMap=view.Root.GetComponent<BindingMap>();
            growth=Inv<BindingMap>("growth");
            BindSkillRanks();
            G<GameText>("awakeningTitle").richText=true;
            var page=Node("page");
            var skillPage=(RectTransform)Node("skillPage").transform;
            if(!page.TryGetComponent<CanvasGroup>(out var pageFade))pageFade=page.AddComponent<CanvasGroup>();
            var constellation=Node("awakeningPage").GetComponent<RectTransform>();
            Vector2 previousSize=Vector2.zero;
            string previousSign=null;
            var overviewSurface=Inv<GameObject>("growthOverview");
            var gear=view.RosterDetail;
            gearOnly=gear.Cast<Transform>().Select(x=>x.GetComponent<CanvasGroup>()).Where(x=>x).ToArray();
            var ringShader=growthCircle?.promotionRingShader;
            trainingPortrait=new HeroRosterPortrait(G<RawImage>("live"),1024,true,32000,.92f,.22f,growthCircle,matchSurfaceAspect:true,promotionRingShader:ringShader);
            // unit_up: n_portrait is six source pixels right of centre, at the stage bottom.
            trainingPortrait.FrameToStage((RectTransform)page.transform,720,new Vector2(.5f,0),new Vector2(6,0));
            resultPortrait=new HeroRosterPortrait(G<RawImage>("resultLive"),1024,true,34500,.995f,.255f,matchSurfaceAspect:true);
            potionPortrait=new HeroRosterPortrait(G<RawImage>("potionLive"),1024,true,36500,.97f,.25f,growthCircle,matchSurfaceAspect:true,promotionRingShader:ringShader);
            trainingPortrait.Attach(characterArt,scope);
            resultPortrait.Attach(characterArt,scope);
            potionPortrait.Attach(characterArt,scope);
            potionPortrait.FrameToStage((RectTransform)Node("potionPrelude").transform,720,
                new Vector2(.5f,0),new Vector2(6,0));
            var result=Node("result");
            var resultGroup=result.GetComponent<CanvasGroup>();
            if(!resultGroup)resultGroup=result.AddComponent<CanvasGroup>();
            var resultFade=new WindowFade(resultGroup,scope.Token);
            var backdrop=Node("resultBackdrop");
            var backdropGroup=backdrop.GetComponent<CanvasGroup>();
            var backdropFade=new WindowFade(backdropGroup,scope.Token);
            var dimCurve=ResultBackdropCurve();
            enterResultBackdrop=(seconds,start)=>
            {
                if(!backdrop || scope.Token.IsCancellationRequested)return Task.FromResult(false);
                if(backdrop.activeSelf)return Task.FromResult(true);
                backdropGroup.alpha=0f;
                backdrop.SetActive(true);
                return start.HasValue?backdropFade.EnterAtAsync(start.Value,seconds,dimCurve):backdropFade.EnterAsync(seconds,dimCurve);
            };
            enterGrowthResult=(seconds,start)=>
            {
                if(!result || scope.Token.IsCancellationRequested)return Task.FromResult(false);
                resultGroup.alpha=0f;
                _=enterResultBackdrop(seconds,null);
                return start.HasValue?resultFade.EnterAtAsync(start.Value,seconds):resultFade.EnterAsync(seconds);
            };
            fadeGrowth=(root,open)=>
            {
                if(root!=result)return panels.SetVisibleAsync(root,open);
                if(!root || scope.Token.IsCancellationRequested)return Task.FromResult(false);
                if(open)return enterGrowthResult(.18f,null);
                return HideResult();
            };
            async Task<bool> HideResult()
            {
                var dimExit=backdropFade.ExitAsync();
                bool closed=await resultFade.ExitAsync();
                await dimExit;
                if(closed && backdrop)backdrop.SetActive(false);
                return closed;
            }
            var prelude=Node("potionPrelude");
            Vector2 previousResultSize=Vector2.zero;
            Vector2 previousImprintSize=Vector2.zero;
            HeroAwakeningSky sky=null;
            G<GameButton>("skillSubmit").FeedbackSound=GameUiFeedback.Sound.Silent;
            G<GameButton>("skillDetails").FeedbackSound=GameUiFeedback.Sound.Confirm;
            G<GameButton>("back").FeedbackSound=GameUiFeedback.Sound.PageBack;
            growthTooltip=new InspectionPanel(Inv<GameObject>("growthTooltip"),(RectTransform)view.Root.transform,scope.Token);
            void Tick()
            {
                if(!page || !result || !prelude)
                {
                    Canvas.willRenderCanvases-=Tick;
                    trainingPortrait.Dispose();resultPortrait.Dispose();potionPortrait.Dispose();sky?.Dispose();sky=null;growthSounds.FadeOut();ReleaseLevelVoice();StopPenguinLights();
                    return;
                }
                growthTooltip.Tick();
                TickPenguinLights();
                if(SwitchingSkillCosts && skillMotionFrame!=Time.frameCount)
                {
                    skillMotionFrame=Time.frameCount;
                    TickSkillCostSwitch(Time.unscaledDeltaTime);
                }
                var imprintModal=Node("imprintModal");
                if(imprintModal.activeInHierarchy)
                {
                    var size=((RectTransform)imprintModal.transform).rect.size;
                    if(size!=previousImprintSize)
                    {
                        previousImprintSize=size;var imprintScroll=G<ScrollRect>("imprintScroll");float position=imprintScroll.verticalNormalizedPosition;
                        view.LayoutGrowthImprint(growth);imprintScroll.verticalNormalizedPosition=position;
                    }
                }
                if(result.activeInHierarchy)
                {
                    var resultSize=((RectTransform)result.transform).rect.size;
                    if(resultSize!=previousResultSize){previousResultSize=resultSize;view.LayoutGrowthResult(growth);}
                    resultPortrait.Tick();
                }
                if(prelude.activeInHierarchy)potionPortrait.Tick();
                bool showSky=page.activeInHierarchy && section=="awakening" && constellation.gameObject.activeInHierarchy;
                if(showSky && sky==null && growthCircle?.zodiacEmitters)
                    sky=new HeroAwakeningSky(G<RawImage>("zodiacSky"),growthCircle.zodiacEmitters,growthCircle.zodiacStar,growthCircle.particleTexture);
                sky?.Tick(showSky);
                if (!page.activeInHierarchy) return;
                view.LayoutGrowthPage(growth);
                if(section=="skill" && skillPage.gameObject.activeSelf)
                {
                    // The right column travels with the page fade. The portrait stays on its stage.
                    var position=skillPage.anchoredPosition;
                    position.x=skillPage.rect.width*.14f*(1f-pageFade.alpha);
                    skillPage.anchoredPosition=position;
                }
                trainingPortrait.Tick();
                if (section=="awakening" && selected!=null && artwork.TryGetValue(selected.templateId,out var hero) &&
                    (previousSize!=constellation.rect.size || previousSign!=hero.zodiac))
                {
                    previousSize=constellation.rect.size;
                    previousSign=hero.zodiac;
                    PlaceConstellation(previousSign,previousSize);
                }
            }
            Canvas.willRenderCanvases+=Tick;
            scope.Add(()=>
            {
                Canvas.willRenderCanvases-=Tick;trainingPortrait.Dispose();resultPortrait.Dispose();potionPortrait.Dispose();sky?.Dispose();sky=null;growthTooltip.Dispose();growthSounds.FadeOut();ReleaseLevelVoice();StopPenguinLights();
                ++growthRead;overview=sending=false;section=selectedGrowthId=null;growthState=null;pendingCommand=null;
                StopSkillCostSwitch();
                view.ReleaseGrowthSoul();
                if(growth)G<MerurinClaimEffect>("resultLight").Stop();
                if(backdrop)backdrop.SetActive(false);
                if (page) {G<MerurinClaimEffect>("skillLight").Stop();page.SetActive(false);}
                if (prelude) prelude.SetActive(false);
                if (overviewSurface) overviewSurface.SetActive(false);
                if (growth) {Node("imprintModal").SetActive(false);Node("result").SetActive(false);}
                foreach(var item in gearOnly) if(item){item.alpha=1;item.blocksRaycasts=item.interactable=true;}
                growth=null;
            });
            Inv<GameButton>("growthHeroTab").BindBack(scope,()=>SwitchOverview(true));
            Inv<GameButton>("growthEquipmentTab").BindBack(scope,()=>SwitchOverview(false));
            BindMemoryPage(scope);
            BindImprintEffects(scope);
            Inv<GameButton>("growthOpenimprint").BindBack(scope,()=>OpenGrowth("memory"));
            foreach(var id in new[]{"level","skill","awakening"})
                Inv<GameButton>("growthOpen"+id).BindBack(scope,()=>OpenGrowth(id));
            Inv<GameButton>("growthInspectImprint").BindBack(scope,()=>OpenGrowth("imprint"));
            for(int i=0;i<3;i++)
            {
                int index=i;
                var btn=Inv<GameButton>("heroGrowthSkill"+i);
                GameLongPress hold=null;
                hold=HoldTooltipBinding.Bind(btn.gameObject,scope,()=>
                {
                    if(selected==null || !artwork.TryGetValue(selected.templateId,out var hero) || index>=hero.skills.Length) return;
                    int awakenings=growthState?.instanceId==selected.instanceId && growthState.heroId==selected.templateId
                        ? growthState.awakenings : selected.awakenings;
                    HeroInformationBinder.ShowSkill(growthTooltip,(RectTransform)btn.transform,hero,index,awakenings,
                        locale,hold,Inv<Image>("heroGrowthSkillArt"+index).sprite,overviewSkills[index].Rank);
                });
                G<GameButton>("skill"+i).FeedbackSound=GameUiFeedback.Sound.Confirm;
                G<GameButton>("skill"+i).BindForWindow(scope,()=>ChooseGrowthSkill(index));
                G<GameButton>("remove"+i).BindBack(scope,()=>{ChangeFood(index,-1);return Task.CompletedTask;});
            }
            for(int i=0;i<4;i++)
            {
                int index=i;
                G<GameButton>("row"+i).BindBack(scope,()=>
                {
                    if (pendingCommand!=null)return Task.CompletedTask;
                    if(section=="level") ChangeFood(index,1);
                    else if (TrainingMaterials().ElementAtOrDefault(index) is HeroGrowthItem material)
                    {
                        // 任意参与抵扣的花都切回同一升星方案。只有灵药可改变升星方式。
                        promotionItemId=material.action=="ascend"?material.itemId:null;
                        PaintGrowth();
                    }
                    return Task.CompletedTask;
                });
            }
            for(int i=0;i<6;i++)
            {
                int index=i;
                G<GameButton>("node"+i).BindBack(scope,()=>{chosenNode=index;PaintGrowth();return Task.CompletedTask;});
            }
            G<GameButton>("back").BindBack(scope,CloseGrowth);
            G<GameButton>("closeImprint").BindBack(scope,CloseGrowth);
            G<GameButton>("closeResult").BindBack(scope,CloseGrowth);
            G<GameButton>("previousTrainingHero").BindBack(scope,()=>ChangeTrainingHero(-1));
            G<GameButton>("nextTrainingHero").BindBack(scope,()=>ChangeTrainingHero(1));
            G<GameButton>("clear").BindBack(scope,()=>{if(pendingCommand==null){StopPenguinLights();ingredients.Clear();PaintGrowth();}return Task.CompletedTask;});
            G<GameButton>("autofill").BindBack(scope,()=>
            {
                if(pendingCommand!=null || sending || section!="level" || growthState==null)return Task.CompletedTask;
                if(OfferPromotion)
                {
                    section="promotion";
                    ReleaseLevelVoice();
                    PaintGrowth();
                    BeginTrainingEntry();
                    return Task.CompletedTask;
                }
                ingredients.Clear();
                foreach(var item in HeroGrowthSelection.AutoFill(growthState,TrainingMaterials())) ingredients[item.itemId]=item.quantity;
                PaintGrowth();
                PulsePenguins();
                return Task.CompletedTask;
            });
            G<GameButton>("skillDetails").BindForWindow(scope,BeginSkillCostSwitch);
            foreach(var key in new[]{"submit","skillSubmit","awakenSubmit"})
            {
                // The same control can disappear and return after an authoritative promotion.
                // Its interactable state belongs to PaintGrowth and its listener to the hero window.
                var button=G<GameButton>(key);
                async void Submit()
                {
                    if(scope.Token.IsCancellationRequested || !button.IsInteractable() || !button.isActiveAndEnabled)return;
                    try{await SubmitGrowth(scope.Token);}
                    catch(OperationCanceledException) when(scope.Token.IsCancellationRequested){}
                    catch(Exception error){Debug.LogException(error,button);}
                }
                button.onClick.AddListener(Submit);
                scope.Add(()=>{if(button)button.onClick.RemoveListener(Submit);});
            }
            section=null;overview=false;ShowRosterTab(false);
        }

        Task SwitchOverview(bool value)
        {
            overview=value;
            ShowRosterTab(value);
            if (!value) growthTooltip.Hide();
            SetDetail();
            portrait?.SetOverview(value);
            return Task.CompletedTask;
        }

        void ShowRosterTab(bool value)
        {
            foreach(var group in gearOnly) {group.alpha=value?0:1;group.blocksRaycasts=group.interactable=!value;}
            Inv<GameObject>("growthEquipmentHighlight").SetActive(!value);
            Inv<GameObject>("growthOverview").SetActive(value);
            // Both tabs use the same source-art level/cap and authoritative XP header.
            view.DetailLevel.gameObject.SetActive(false);
        }

        void RefreshGrowthOverview(HomeHeroArt.Hero art)
        {
            PaintSpecialty();
            if(!growth || art==null) return;
            var same=growthState?.instanceId==selected.instanceId && growthState.heroId==selected.templateId;
            int imprintRank = same ? growthState.imprintRank : selected.imprintRank;
            var mark = Inv<Image>("growthImprintIcon");
            PaintMemoryBadge(mark, imprintRank, false);
            var locked=mark.transform.parent.Find(NodeLabel.Path("Imprint locked"));
            var status=mark.transform.parent.Find(NodeLabel.Path("Imprint state"))?.GetComponent<GameText>();
            if(locked)locked.gameObject.SetActive(imprintRank==0);
            if(status)
            {
                status.enabled = imprintRank == 0;
                status.text = locale.Resolve("home.catalog.imprint.locked");
            }
            var bonus = Inv<GameText>("growthImprintTitle");
            bonus.color = imprintRank > 0 ? mark.color : new Color32(136, 136, 136, 255);
            bonus.alignment = imprintRank > 0 ? TMPro.TextAlignmentOptions.MidlineLeft : TMPro.TextAlignmentOptions.TopLeft;
            bonus.text=imprintRank>0
                ? MemoryBonus(imprintRank)
                : (art.imprint?.stat ?? "")+"\n"+locale.Resolve("home.catalog.imprint.bonus");
            for(int i=0;i<3;i++)
            {
                var skill=art.skills?.ElementAtOrDefault(i);
                overviewSkills[i].SetRank(same?(growthState.skills?.ElementAtOrDefault(i)?.rank??0):0);
                images.Skill(Inv<Image>("heroGrowthSkillArt"+i),art.id,skill?.id);
                Inv<Image>("heroGrowthSkillSoul"+i).enabled=!string.IsNullOrEmpty(skill?.burnCost);
                Inv<GameButton>("heroGrowthSkill"+i).gameObject.SetActive(i<(art.skills?.Length ?? 0));
            }
            var levelStrip=Inv<BindingMap>("overviewLevel");
            string current=selected.level.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string maximum=same?growthState.levelCap.ToString(System.Globalization.CultureInfo.InvariantCulture):"";
            levelStrip.Require<GameText>("value").text=maximum.Length>0
                ?current+"<color=#BFBFBF>/"+maximum+"</color>":current;
            int threshold=same?LevelThreshold(growthState):0;
            Inv<GameText>("heroGrowthXp").text=same?(threshold>0?growthState.xp.ToString("N0")+"/"+threshold.ToString("N0"):"MAX"):"";
            Inv<Image>("heroGrowthXpFill").fillAmount=same?(threshold>0?growthState.xp/(float)threshold:1):0;
            if (!same && selectedGrowthId!=selected.instanceId && growthApi!=null && !switchingForm)
                _=LoadOverview(selected.instanceId);
        }

        static int LevelThreshold(HeroGrowthState state)=>state.level>=state.levelCap?0:state.levels.FirstOrDefault(x=>x.level==state.level)?.xp ?? 0;

        // 更换培养对象，direction 为 int 翻页方向，返回 Task 至最新英雄绘制完成。
        async Task ChangeTrainingHero(int direction)
        {
            var controls=G<CanvasGroup>("trainingControls");
            if(section!="level" || sending || pendingCommand!=null || !controls.interactable || visible.Length<2)return;
            int index=Array.IndexOf(visible,selected);
            if(index<0)return;
            var next=visible[(index+visible.Length+direction)%visible.Length];
            var lifetime=screen;
            int read=++growthRead;
            controls.interactable=false;
            Caption("status","");
            try
            {
                var state=await growthApi.FetchGrowthAsync(next.instanceId,lifetime.Token);
                lifetime.Token.ThrowIfCancellationRequested();
                if(read!=growthRead || screen!=lifetime)return;
                if(state?.instanceId!=next.instanceId || state.heroId!=next.templateId)
                {
                    Caption("status",L("loadError"));
                    return;
                }
                SyncImprint(next,state);
                growthState=state;selectedGrowthId=next.instanceId;
                ingredients.Clear();promotionItemId=null;
                StopPenguinLights();
                Select(next);
                section=state.level>=state.levelCap && state.stars<6?"promotion":"level";
                if(section=="level")PrepareLevelVoice(next.templateId);
                else ReleaseLevelVoice();
                Caption("title",Name(next));Caption("status","");
                SetGrowthTopBar(section,state);PaintGrowth();
            }
            catch(OperationCanceledException) when(lifetime.Token.IsCancellationRequested){}
            catch(Exception error)
            {
                if(read!=growthRead || screen!=lifetime)return;
                Caption("status",L("loadError"));
                Debug.LogWarning("Hero training selection: "+error.GetType().Name);
            }
            finally{if(read==growthRead && controls)controls.interactable=true;}
        }

        // id（string）为当前英雄的实例编号。返回 Task，新养成数据同步到该实例及详情后完成。
        async Task LoadOverview(string id)
        {
            var opening=screen;
            int version=++growthRead;
            selectedGrowthId=id;
            try
            {
                var state=await growthApi.FetchGrowthAsync(id,opening.Token);
                if (version!=growthRead || opening!=screen || selected?.instanceId!=id) return;
                if (state?.instanceId != id) return;
                if (state.heroId != selected.templateId && artwork.ContainsKey(state.heroId))
                {
                    ApplyHeroForm(state);
                    return;
                }
                if (state.heroId != selected.templateId) return;
                growthState=state;
                if (SyncImprint(selected,state))
                {
                    SetDetailStats();
                    ShowCards();
                }
                RefreshGrowthOverview(artwork[selected.templateId]);
            }
            catch(OperationCanceledException) when(opening.Token.IsCancellationRequested) {}
            catch(Exception error)
            {
                if (version==growthRead) selectedGrowthId=null;
                Debug.LogWarning("Hero growth overview: "+error.GetType().Name);
            }
        }

        bool OfferPromotion => section=="level" && growthState.level>=growthState.levelCap && growthState.stars<6;

        void BeginTrainingEntry()
        {
            PlayGrowthSound("growthEnterSound");
            trainingPortrait.BeginZoom(1.25f,.35f);
        }

        // 打开培养，destination 为 string 子页面，返回 Task 至英雄数据就绪。
        async Task OpenGrowth(string destination)
        {
            if (selected==null || (destination!="imprint" && growthApi==null) || sending) return;
            var opening=screen;
            string id=selected.instanceId;
            if(destination=="imprint")
            {
                if(section!="memory")section="imprint";
                growthTooltip.Hide();
                Node("imprintModal").SetActive(true);
                PaintImprint(artwork[selected.templateId]);
                var enter=fadeGrowth(Node("imprintModal"),true);
                if(growthApi!=null && !HasMemoryQuote)
                {
                    await LoadOverview(id);
                    if(opening==screen && selected?.instanceId==id && Node("imprintModal").activeSelf)
                        PaintImprint(artwork[selected.templateId]);
                }
                await enter;
                return;
            }
            if(destination=="memory") _=PrepareMemoryAudioAsync(opening);
            section=destination;chosenSkill=0;chosenNode=0;allSkillCosts=false;
            ingredients.Clear();promotionItemId=null;pendingCommand=null;growthTooltip.Hide();
            string panel="page";
            Node(panel).SetActive(true);
            int version=++growthRead;
            // Reserve input immediately, but leave the roster visible until the quote can be drawn.
            var page=Node(panel);
            var gate=page.GetComponent<CanvasGroup>();
            G<GameButton>("back").interactable=true;
            gate.alpha=0;
            gate.interactable=false;
            G<CanvasGroup>("trainingControls").interactable=true;
            G<GameButton>("submit").interactable=G<GameButton>("awakenSubmit").interactable=G<GameButton>("skillSubmit").interactable=false;
            Node("training").SetActive(false);Node("skillPage").SetActive(false);Node("awakeningPage").SetActive(false);
            G<RectTransform>("artLayer").gameObject.SetActive(false);
            Caption("status","");
            Caption("title",Name(selected));
            void ShowStatus(string key)
            {
                if(version!=growthRead || opening!=screen || selected?.instanceId!=id || !page)return;
                Caption("status",L(key));
                _=fadeGrowth(page,true);
            }
            try
            {
                var state=await growthApi.FetchGrowthAsync(id,opening.Token);
                opening.Token.ThrowIfCancellationRequested();
                if(version!=growthRead || opening!=screen || selected?.instanceId!=id) return;
                if(state?.instanceId!=id || state.heroId!=selected.templateId)
                {
                    ShowStatus("loadError");
                    return;
                }
                selectedGrowthId=id;growthState=state;
                if(SyncImprint(selected,state))
                {
                    SetDetailStats();
                    ShowCards();
                    RefreshGrowthOverview(artwork[selected.templateId]);
                }
                if(section=="level" && state.level>=state.levelCap && state.stars<6) section="promotion";
                chosenNode=Math.Min(state.awakenings,5);
                Caption("status","");SetGrowthTopBar(section,state);PaintGrowth();
                if(section=="level")PrepareLevelVoice(selected.templateId);
                if(section=="level" || section=="promotion")BeginTrainingEntry();
                else PlayGrowthSound("growthEnterSound");
                await fadeGrowth(page,true);
            }
            catch(OperationCanceledException) when(opening.Token.IsCancellationRequested){}
            catch(Exception error)
            {
                if (version!=growthRead || opening!=screen) return;
                ShowStatus("loadError");Debug.LogWarning("Hero growth load: "+error.GetType().Name);
            }
        }

        async Task CloseGrowth()
        {
            if(!growth) return;
            if(!Node("imprintModal").activeSelf && CloseMemoryOverlay())return;
            string panel=Node("result").activeSelf?"result":Node("imprintModal").activeSelf?"imprintModal":"page";
            if (sending && panel!="result") return;
            if (!Node(panel).activeSelf) return;
            if(panel=="result")
            {
                StopLevelVoice();
                G<MerurinClaimEffect>("resultLight").Stop();
            }
            if(panel=="page")
            {
                ++growthRead;
                StopSkillCostSwitch();
                StopPenguinLights();
                ReleaseLevelVoice();
                G<MerurinClaimEffect>("skillLight").Stop();
            }
            var surface=Node(panel);
            if(!await fadeGrowth(surface,false) || !surface) return;
            surface.SetActive(false);
            if(panel=="imprintModal")
            {
                HideImprintEffects();
                if(section=="memory")return;
            }
            if(section=="memory")HideMemoryPage();
            if(panel=="result") {resultPortrait.SetVisible(false);PaintGrowth();return;}
            section=null;pendingCommand=null;ingredients.Clear();trainingPortrait.SetVisible(false);
            SetGrowthTopBar("hero",growthState);SetDetail();
        }

        HeroGrowthItem[] TrainingMaterials()
        {
            if(growthState==null) return Array.Empty<HeroGrowthItem>();
            return growthState.items.Where(i=>section=="promotion"?i.action=="promote"||i.action=="ascend":i.action=="level")
                .OrderBy(i=>i.action=="ascend"?1:0).ThenBy(i=>i.value).ThenBy(i=>i.rarity).ToArray();
        }

        void ChangeFood(int index,int delta)
        {
            if(pendingCommand!=null || section!="level") return;
            var food=TrainingMaterials().ElementAtOrDefault(index);
            if(food==null)return;
            int owned=ingredients.TryGetValue(food.itemId,out int count)?count:0;
            var projection=HeroGrowthSelection.Preview(growthState,FoodXp());
            if(delta>0 && (owned>=food.quantity || projection.level>=growthState.levelCap)) return;
            int next=Math.Max(0,owned+delta);
            StopPenguinLights();
            if(next==0) ingredients.Remove(food.itemId);else ingredients[food.itemId]=next;
            PaintGrowth();
        }

        long FoodXp()=>growthState.items.Sum(i=>ingredients.TryGetValue(i.itemId,out int qty)?(long)i.value*qty:0);
        long FoodGold()=>growthState.items.Sum(i=>ingredients.TryGetValue(i.itemId,out int qty)?(long)i.gold*qty:0);
        void PlayGrowthSound(string key)=>growthSounds.Play(G<AudioSource>("growthAudio"),G<AudioSource>(key).clip);
    }
}
