#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
#endif
#if UNITY_EDITOR
using System.Collections;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.TestTools;
using AstralOath.Client.Common;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Core;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class HeroSkillEnhancementStyleTests
    {
        [UnityTest]
        public IEnumerator HeroHoldReadsInstanceAwakening()
        {
            yield return CheckSkill("c1009",3,2);
            yield return CheckSkill("c1009",3,3);
            yield return CheckSkill("c1073",2,0);
            yield return CheckSkill("c1073",2,6);
            yield return CheckSkill("c1011",2,2);
        }

        // id、slot 对应目录中的英雄和技能，stage 为实例觉醒次数。等待长按信息面板完成淡入后再验证可见正文。
        static IEnumerator CheckSkill(string id, int slot, int stage)
        {
            using var render = new AnchorRenderScope(new Vector2Int(1920,1080));
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"),render.Root.transform,false);
            var root = instance.GetComponent<BindingMap>();
            var hero = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset")
                .heroes.Single(row=>row.id==id);
            var data = JsonUtility.FromJson<BattleCatalogData>(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/BattleScene/Configs/battle-catalog.json").text);
            var labels = Newtonsoft.Json.JsonConvert.DeserializeObject<System.Collections.Generic.Dictionary<string,string>>(
                AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Res/Configs/BattleEffectWords.zh-Hans.json").text);
            var inspection = new BattleInspectionContent(data,labels);
            var sourceSkill = data.skills.Single(row=>row.id==hero.skills[slot-1].id);
            var expected = inspection.SkillDescriptionAtAwakening(sourceSkill,stage);
            var anchor = root.Require<Image>("heroGrowthSkillArt"+(slot-1));
            instance.SetActive(false);
            var source=AnchorRenderScope.Box(render.Root.transform,"Hold",new Vector2(90,90),new Vector2(-520,0));
            using var tooltip = new InspectionPanel(root.Require<GameObject>("growthTooltip"),(RectTransform)render.Root.transform);
            var scope=global::AstralOath.Editor.TestCharacterArt.Scope(instance);
            var images=new HeroArtImages(global::AstralOath.Editor.TestCharacterArt.Open(scope),scope);
            images.Skill(anchor,hero.id,sourceSkill.id);
            HeroInformationBinder.ShowSkill(tooltip,source,hero,slot-1,stage,SummonClarityTests.Chinese(),null,anchor.sprite);
            yield return new WaitForSecondsRealtime(.3f);
            tooltip.Tick();
            render.Layer();
            Canvas.ForceUpdateCanvases();
            var folder=System.Environment.GetEnvironmentVariable("ASTRAL_VIOLET_CAPTURE");
            if(!string.IsNullOrEmpty(folder))render.Capture(new AnchorRenderScope.Frame{
                state=id+"S"+slot+"Awake"+stage,crop=new Rect(0,0,1920,1080)},folder,null);
            var shown=render.Root.GetComponentsInChildren<GameText>().Select(label=>label.text??"").ToArray();
            Assert.That(shown.Any(text=>text.Contains(expected)),Is.True,sourceSkill.id+" @"+stage+" "+expected);
            var after = inspection.SkillDescription(sourceSkill);
            if(stage<3 && expected!=after)
                Assert.That(shown.Any(text=>text.Contains(after)),Is.False,sourceSkill.id+" displays the awakened description too soon");
        }

        [Test]
        public void EverySkillStepHasTextAndVioletListsEachEvasionIncrease()
        {
            var data=JsonUtility.FromJson<BattleCatalogData>(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/BattleScene/Configs/battle-catalog.json").text);
            var hudText=Newtonsoft.Json.JsonConvert.DeserializeObject<System.Collections.Generic.Dictionary<string,string>>(
                AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Res/Configs/BattleEffectWords.zh-Hans.json").text);
            var content=new BattleInspectionContent(data,hudText);
            var home=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var skills=home.heroes.SelectMany(h=>h.skills).ToDictionary(row=>row.id);
            foreach(var source in data.skills.Where(row=>!row.hidden))
            {
                var art=skills[source.id];
                foreach(int stage in new[]{2,3})
                {
                    var details=art.DetailsAt(stage);
                    Assert.That(details.Description,Is.EqualTo(content.SkillDescriptionAtAwakening(source,stage)),source.id);
                    CollectionAssert.AreEqual(content.SkillAuxiliaryEffectsAtAwakening(source,stage).Select(e=>e.Title),
                        details.Effects.Select(e=>e.name),source.id);
                }
            }
            foreach(string id in new[]{"c1011.s2","c1073.s2","c1093.s2","c1095.s2","c2054.s3"})
            {
                string extra=data.messages.Single(row=>row.key=="battle.inspect.extra_turn.name").zhCn;
                Assert.That(skills[id].DetailsAt(2).Effects.Any(e=>e.name==extra),Is.False,id);
                Assert.That(skills[id].DetailsAt(3).Effects.Any(e=>e.name==extra),Is.True,id);
            }
            var format=data.messages.Single(row=>row.key=="battle.inspect.cooldown").zhCn;
            Assert.That(skills["c1036.s2"].DetailsAt(2).Cooldown,Is.EqualTo(string.Format(format,2)));
            Assert.That(skills["c1036.s2"].DetailsAt(3).Cooldown,Is.EqualTo(string.Format(format,1)));
            Assert.That(skills["c2032.s2"].DetailsAt(3).Cooldown,Is.Null.Or.Empty);
            Assert.That(skills["c3053.s3"].DetailsAt(3).Cooldown,Is.EqualTo(string.Format(format,4)));
            var defeat=data.skills.Single(s=>s.id=="c5004.s3");
            Assert.That(content.SkillDescriptionAtAwakening(defeat,0), Does.Contain("消耗 5 点专注力"));
            Assert.That(home.heroes.Single(h=>h.id=="c5004").skills.Single(s=>s.id==defeat.id).description,
                Does.Contain("消耗 5 点专注力"));
            foreach(var skill in data.skills.Where(s=>!s.hidden && (s.resourceGain>0 || s.resourceCost>0)))
            {
                var hero=data.heroes.Single(h=>h.id==skill.heroId);
                var copy=home.heroes.Single(h=>h.id==hero.id).skills.Single(s=>s.id==skill.id).description;
                string unit=hero.resourceKind=="focus"?"专注力":"斗志";
                Assert.That(copy,Is.EqualTo(content.SkillDescription(skill)),skill.id);
                if(skill.resourceGain>0) Assert.That(copy,Does.Contain($"获得 {skill.resourceGain} 点{unit}。"),skill.id);
                if(skill.resourceCost>0) Assert.That(copy,Does.Contain($"消耗 {skill.resourceCost} 点{unit}。"),skill.id);
            }
            var text=home.heroes.Single(h=>h.id=="c2074").skills.Single(s=>s.id=="c2074.s2").upgrades;
            var increments=new[]{2,3,3,3,4};
            for(int i=0;i<increments.Length;i++)
                Assert.That(text, Does.Contain("+"+(i+1)+"  回避率提高 "+increments[i]+" 个百分点"));
            foreach(var levels in data.enhancements.GroupBy(row=>row.skillId))
            {
                var skill=data.skills.Single(s=>s.id==levels.Key);
                var lines=content.SkillEnhancements(skill).Split('\n');
                Assert.That(lines.Length, Is.EqualTo(levels.Count()), levels.Key);
                foreach(var step in levels)
                    Assert.That(lines[step.step-1],Does.StartWith("+"+step.step+"  "),levels.Key);
            }
        }

        [Test]
        public void LongHeroNameClearsHelpAndActionsFollowTheCurrentPage()
        {
            using var render=new AnchorRenderScope(new Vector2Int(2348,1320));
            var page=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"),render.Root.transform,false);
            page.SetActive(false);
            var header=page.GetComponentsInChildren<BindingMap>(true).Single(x=>
                x.name==NodeLabel.Format(AccountHeader.InstancePrefix+AccountHeaderPage.Growth));
            var title=page.GetComponent<BindingMap>().Require<BindingMap>("growth").Require<GameText>("title");
            title.transform.SetParent(render.Root.transform,false);
            header.transform.SetParent(render.Root.transform,false);
            header.gameObject.SetActive(true);
            title.gameObject.SetActive(true);
            var mail=header.Require<CanvasGroup>("mailGroup").GetComponentInChildren<BindingMap>(true);
            var counter=mail.Require<GameObject>("counter");
            counter.SetActive(true);
            ((RectTransform)counter.transform).sizeDelta=new Vector2(46.5f,45f);
            mail.Require<GameText>("count").text="1";
            render.Layer();
            var output=System.Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
            foreach(var mode in new[]{AccountHeaderPage.Skill,AccountHeaderPage.Hero})
            {
                AccountHeader.ShowPage(header,mode);
                title.text="残影的菲奥雷托";
                AccountHeader.FitHelp(header,title);
                Canvas.ForceUpdateCanvases();
                title.ForceMeshUpdate();
                var help=(RectTransform)header.Require<GameButton>("help").transform;
                var last=title.textInfo.characterInfo[title.text.Length-1].topRight;
                Assert.That(help.InverseTransformPoint(title.transform.TransformPoint(last)).x,Is.LessThan(help.rect.xMin));
                foreach(var key in AccountHeader.ActionKeys)
                {
                    var group=header.Require<CanvasGroup>(key+"Group");
                    Assert.That(group.interactable && group.blocksRaycasts,Is.EqualTo(mode==AccountHeaderPage.Hero||key=="chat"||key=="more"),key);
                }
                if(!string.IsNullOrEmpty(output))
                    render.Capture(new AnchorRenderScope.Frame {state=mode+"Header",crop=new Rect(0,1180,2348,140)},output,null);
            }
        }

        sealed class GrowthPreview : HttpMessageHandler
        {
            public HeroGrowthState Quote;
            public HeroInventoryItem Saved;
            public readonly System.Collections.Generic.List<string> Changes=new();
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                string path=request.RequestUri.AbsolutePath;
                HttpResponseMessage Json(string body)=>new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(body)};
                if(Saved!=null && request.Method==HttpMethod.Post)
                {
                    Assert.That(path,Is.EqualTo("/api/inventory/heroes/actions"));
                    var command=Newtonsoft.Json.Linq.JObject.Parse(await request.Content.ReadAsStringAsync());
                    Assert.That((string)command["instanceIds"].Single(),Is.EqualTo(Saved.instanceId));
                    var kind=(string)command["kind"];
                    bool enabled=(bool)command["enabled"];
                    switch(kind)
                    {
                        case "representative": Saved.representative=enabled;break;
                        case "favorite": Saved.favorite=enabled;break;
                        case "lock": Saved.locked=enabled;break;
                        default: Assert.Fail("Unexpected mutation "+kind);break;
                    }
                    Changes.Add(kind+(enabled?"+":"-"));
                    return Json(Newtonsoft.Json.JsonConvert.SerializeObject(new
                        {requestId=(string)command["requestId"],rewards=System.Array.Empty<HeroGrowthItem>()}));
                }
                Assert.That(request.Method,Is.EqualTo(HttpMethod.Get));
                if(Saved!=null && path=="/api/inventory/heroes")
                    return Json(JsonUtility.ToJson(new HeroInventorySnapshot{heroes=new[]{Saved},used=1,capacity=100}));
                Assert.That(path,Is.EqualTo("/api/inventory/heroes/preview/growth"));
                return Json(JsonUtility.ToJson(Quote));
            }
        }

        // 无参数。返回 IEnumerator，逐帧验证标记成功、重新打开和取消标记时的英雄页及列表。
        [UnityTest,Timeout(30000)]
        public IEnumerator HeroMarksAndSkillTotalSurviveReopeningTheBoundRoster()
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var art=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var hero=art.heroes.Single(x=>x.id=="c1062");
            var wire=new GrowthPreview
            {
                Saved=new HeroInventoryItem{instanceId="preview",templateId=hero.id,level=7,stars=4,skillPlus=2},
                Quote=new HeroGrowthState
                {
                    instanceId="preview",heroId=hero.id,level=7,stars=4,levelCap=40,
                    levels=new[]{new HeroGrowthLevel{level=7,xp=5500}},
                    skills=hero.skills.Select((s,i)=>new HeroGrowthSkill{skillId=s.id,rank=i==2?2:0,maxRank=5}).ToArray()
                }
            };
            using var api=new HeroInventoryApi(new System.Uri("http://127.0.0.1:1"),_=>Task.FromResult("test"),default);
            var http=typeof(HeroInventoryApi).GetField("http",flags);
            ((HttpClient)http.GetValue(api)).Dispose();
            http.SetValue(api,new HttpClient(wire));
            int profileRefreshes=0;
            for(int pass=0;pass<2;pass++)
            {
                using var render=new AnchorRenderScope(new Vector2Int(2348,1320));
                using var scope=new BindingScope(default);
                var instance=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"),render.Root.transform,false);
                var view=new HeroInventory();
                typeof(UIBaseView).GetMethod("Attach",flags).Invoke(view,new object[]{instance});
                var binder=new HeroInventoryBinder(view,art,global::AstralOath.Editor.TestCharacterArt.Open(scope),
                    SummonClarityTests.Chinese(),api.FetchAsync,()=>Task.CompletedTask,growthApi:api);
                binder.RepresentativeChanged=_=>{profileRefreshes++;return Task.CompletedTask;};
                var root=instance.GetComponent<BindingMap>();
                var open=binder.OpenAsync(true,scope);
                while(!open.IsCompleted)yield return null;
                open.GetAwaiter().GetResult();
                yield return new WaitForSecondsRealtime(.4f);
                root.Require<GameButton>("growthHeroTab").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.25f);
                var row=root.Require<ScrollRect>("rosterScroll").content.GetComponentsInChildren<BindingMap>()
                    .Single(m=>m.name==NodeLabel.Format("preview"));
                // 参数 crown、star、locked 均为 bool，分别表示预期代表、收藏与锁定状态。返回 void，校验各标记。
                void AssertMarks(bool crown,bool star,bool locked)
                {
                    Assert.That(root.Require<Image>("heroOn0").enabled,Is.EqualTo(crown));
                    Assert.That(root.Require<Image>("heroOn1").enabled,Is.EqualTo(star));
                    Assert.That(root.Require<Image>("heroOn2").isActiveAndEnabled,Is.EqualTo(locked));
                    Assert.That(root.Require<Image>("heroPlate2").isActiveAndEnabled,Is.EqualTo(locked));
                    Assert.That(root.Require<Image>("heroIcon2").isActiveAndEnabled,Is.EqualTo(!locked));
                    if(locked)
                    {
                        Assert.That(root.Require<Image>("heroPlate2").sprite,Is.SameAs(root.Require<Image>("heroPlate1").sprite));
                        Assert.That(root.Require<Image>("heroOn2").color,Is.EqualTo(Color.black));
                        Assert.That(SourceAssetKey.Of(root.Require<Image>("heroOn2").sprite),Is.EqualTo("cm_icon_etclocked"));
                        var symbol=root.Require<Image>("heroOn2").rectTransform;
                        var plate=root.Require<Image>("heroPlate2").rectTransform;
                        Assert.That(symbol.rect.height*symbol.localScale.y,Is.LessThanOrEqualTo(plate.rect.height*.75f));
                    }
                    Assert.That(row.Require<Image>("representative").enabled,Is.EqualTo(crown));
                    Assert.That(row.Require<Image>("favorite").enabled,Is.EqualTo(star));
                    var padlock=row.transform.Find("RosterLock")?.GetComponent<Image>();
                    Assert.That(padlock && padlock.isActiveAndEnabled,Is.EqualTo(locked),"The visible card follows the lock receipt.");
                    var crownRect=row.Require<Image>("representative").rectTransform;
                    if(locked)
                    {
                        Assert.That(SourceAssetKey.Of(padlock.sprite),Is.EqualTo("cm_icon_etclock"));
                        Assert.That(padlock.raycastTarget,Is.False);
                        var rect=padlock.rectTransform;
                        Assert.That(rect.sizeDelta,Is.EqualTo(new Vector2(23,26)));
                        Assert.That(rect.anchoredPosition,Is.EqualTo(new Vector2(121.5f,18)));
                        Assert.That(rect.GetSiblingIndex(),Is.LessThan(row.Require<Image>("dim").transform.GetSiblingIndex()));
                        Assert.That(crownRect.anchoredPosition.x+crownRect.rect.xMax,Is.LessThan(rect.anchoredPosition.x+rect.rect.xMin));
                    }
                    else
                    {
                        if(padlock) Assert.That(padlock.sprite,Is.Null);
                        Assert.That(crownRect.anchoredPosition.x,Is.EqualTo(116.5f).Within(.01f));
                    }
                    Assert.That(row.Require<BindingMap>("skillPlus").Require<GameText>("label").text,Is.EqualTo("+2"));
                }
                // 参数 state（string）为截图状态名。返回 void，仅在配置验收目录时记录当前界面。
                void Record(string state)
                {
                    var folder=System.Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
                    if(!string.IsNullOrEmpty(folder))
                    {
                        render.Layer();
                        render.Capture(new AnchorRenderScope.Frame{state=state,crop=new Rect(0,0,2348,1320)},folder,null);
                    }
                }
                Record(pass==1?"MarkedReopen":"BeforeMarks");
                AssertMarks(pass==1,pass==1,pass==1);
                for(int i=0;i<3;i++)
                {
                    var button=root.Require<GameButton>("heroMark"+i);
                    Assert.That(button.IsInteractable()&&button.isActiveAndEnabled,Is.True,"Mark "+i);
                    button.onClick.Invoke();
                    yield return null;
                    var deadline=Time.realtimeSinceStartup+3;
                    while(!button.interactable)
                    {
                        Assert.That(Time.realtimeSinceStartup,Is.LessThan(deadline),"Hero mark receipt");
                        yield return null;
                    }
                }
                Record(pass==0?"AfterLock":"AfterUnlock");
                AssertMarks(true,pass==0,pass==0);
                Assert.That(profileRefreshes,Is.EqualTo(1),"A repeated crown click must not write again.");
            }
            CollectionAssert.AreEqual(new[]{"representative+","favorite+","lock+","favorite-","lock-"},wire.Changes);
        }

        // 无参数。返回 IEnumerator，逐帧验证英雄页长按各技能时的强化等级、复用状态及育成界面排版。
        [UnityTest,Timeout(30000)]
        public IEnumerator TrainingAndSkillPagesKeepTheStarfieldBehindThePanels()
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
            var size=new Vector2Int(2348,1320);
            using var render=new AnchorRenderScope(size);
            using var scope=new BindingScope(default);
            using var api=new HeroInventoryApi(new System.Uri("http://127.0.0.1:1"),_=>Task.FromResult("test"),scope.Token);
            var instance=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"),render.Root.transform,false);
            var view=new HeroInventory();
            typeof(UIBaseView).GetMethod("Attach",flags).Invoke(view,new object[]{instance});
            var root=instance.GetComponent<BindingMap>();
            var growth=root.Require<BindingMap>("growth");
            var art=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var hero=art.heroes.Single(x=>x.id=="c1062");
            var quote=new HeroGrowthState
            {
                instanceId="preview",heroId=hero.id,level=7,stars=4,levelCap=40,gold=50654528,
                starLevelCaps=new[]{15,20,30,40,50,60},
                levels=new[]{new HeroGrowthLevel{level=7,xp=5500}},
                promotion=new HeroGrowthPromotion{itemId="ma_elemental_2",quantity=20,gold=200000},
                awakeningSteps=System.Array.Empty<HeroGrowthAwakening>(),
                items=new[]{
                    new HeroGrowthItem{itemId="ma_m8011",icon="icon_ma_m8011",action="level",name="初始企鹅",rarity=2,value=5500,quantity=23},
                    new HeroGrowthItem{itemId="ma_m8021",icon="icon_ma_m8021",action="level",name="老练企鹅",rarity=3,value=16500,quantity=26},
                    new HeroGrowthItem{itemId="ma_m8031",icon="icon_ma_m8031",action="level",name="传说企鹅",rarity=4,value=49500,quantity=31},
                    new HeroGrowthItem{itemId="ma_moragora1",icon="ma_moragora1",quantity=2}},
                skills=hero.skills.Select((s,i)=>new HeroGrowthSkill
                {
                    skillId=s.id,materialId="ma_moragora1",rank=i==2?2:0,maxRank=5,gold=9000,mola=1,
                    steps=Enumerable.Range(1,5).Select(rank=>new HeroGrowthSkillCost{rank=rank,gold=9000,mola=1}).ToArray()
                }).ToArray()
            };
            var http=typeof(HeroInventoryApi).GetField("http",flags);
            ((HttpClient)http.GetValue(api)).Dispose();
            http.SetValue(api,new HttpClient(new GrowthPreview{Quote=quote}));
            var owned=new HeroInventoryItem{instanceId=quote.instanceId,templateId=hero.id,level=quote.level,stars=quote.stars,skillPlus=2};
            var initial=new HeroInventorySnapshot{heroes=new[]{owned},used=1,capacity=100};
            var binder=new HeroInventoryBinder(view,art,global::AstralOath.Editor.TestCharacterArt.Open(scope),
                SummonClarityTests.Chinese(),_=>Task.FromResult(initial),()=>Task.CompletedTask,growthApi:api);
            var opening=binder.OpenAsync(true,scope,initial,null);
            while(!opening.IsCompleted)yield return null;
            opening.GetAwaiter().GetResult();
            var page=growth.Require<GameObject>("page");
            var output=System.Environment.GetEnvironmentVariable("ASTRAL_RECORD_CAPTURE_DIR");
            void Click(BindingMap container,string key)
            {
                var button=container.Require<GameButton>(key);
                Assert.That(button.isActiveAndEnabled&&button.IsInteractable(),Is.True,key);
                button.onClick.Invoke();
            }
            void Record(string label)
            {
                render.Layer();
                Canvas.ForceUpdateCanvases();
                if(!string.IsNullOrEmpty(output))
                    render.Capture(new AnchorRenderScope.Frame{state=label,crop=new Rect(0,0,size.x,size.y)},output,null);
                // A detached skill panel against the camera clear color must not pass.
                render.Camera.Render();
                var previous=RenderTexture.active;
                var sample=new Texture2D(136,134,TextureFormat.RGB24,false);
                try
                {
                    RenderTexture.active=render.Target;
                    int MedianBlue(int x,int top,int width,int height)
                    {
                        sample.ReadPixels(new Rect(x,size.y-top-height,width,height),0,0);
                        sample.Apply();
                        var values=sample.GetPixels32();
                        var region=Enumerable.Range(0,width*height)
                            .Select(i=>(int)values[i/width*sample.width+i%width].b).OrderBy(v=>v);
                        return region.ElementAt(width*height/2);
                    }
                    Assert.That(MedianBlue(610,194,128,96),Is.GreaterThan(60),label);
                    // The left edge is background, even on the training page. Its recorded
                    // blue channel is about 65. An extra darkening pass yielded only 31.
                    Assert.That(MedianBlue(12,349,48,134),Is.InRange(48,86),label+" left vignette");
                    if(label=="TrainingStarfield")
                        Assert.That(MedianBlue(1930,166,136,32),Is.InRange(15,44),"Training material list backing");
                    else
                    {
                        // The two skill tabs at 03:01 and 03:14 both retain the dark
                        // blue rim. Test an empty part of the title and the lower edge.
                        Assert.That(MedianBlue(2065,157,125,71),Is.InRange(39,56),label+" upper panel");
                        Assert.That(MedianBlue(2150,1110,95,57),Is.InRange(16,29),label+" lower panel");
                        // At 03:14 the gold cap on the c1062 portrait centres on x=794.
                        // The skill panel's centre and the character's origin differ.
                        var warm=new System.Collections.Generic.List<int>();
                        for(int x=650;x<995;x+=115)
                        {
                            sample.ReadPixels(new Rect(x,size.y-233,115,64),0,0);
                            sample.Apply();
                            var pixels=sample.GetPixels32();
                            for(int pixel=0;pixel<115*64;pixel++)
                            {
                                int u=pixel%115;
                                var color=pixels[pixel/115*sample.width+u];
                                if(color.r>175 && color.g>130 && color.r>color.b)warm.Add(x+u);
                            }
                        }
                        Assert.That(warm.Count,Is.GreaterThan(500),label+" missing portrait");
                        Assert.That(warm.Average(),Is.EqualTo(795).Within(18),label+" c1062 framing");
                    }
                }
                finally
                {
                    RenderTexture.active=previous;
                    Object.DestroyImmediate(sample);
                }
            }
            yield return new WaitForSecondsRealtime(.4f);
            Click(root,"growthHeroTab");
            float deadline=Time.realtimeSinceStartup+6;
            while(root.Require<GameText>("heroGrowthXp").text.Length==0)
            {
                Assert.That(Time.realtimeSinceStartup,Is.LessThan(deadline),"Overview");
                yield return null;
            }
            if(!string.IsNullOrEmpty(output))
            {
                yield return new WaitForSecondsRealtime(.35f);
                render.Layer();
                render.Capture(new AnchorRenderScope.Frame{state="HeroOverview",crop=new Rect(0,0,size.x,size.y)},output,null);
            }
            // 同一实例先看有两级强化的三技能，再切到零强化的一技能。保存完整画面以便核对复用后的颜色。
            var displayed=new System.Collections.Generic.List<(int step,bool active,Color32 rank,Color32 effect)>();
            foreach(int slot in new[]{2,0})
            {
                var hold=root.Require<GameButton>("heroGrowthSkill"+slot).GetComponent<GameLongPress>();
                var pointer=new UnityEngine.EventSystems.PointerEventData(UnityEngine.EventSystems.EventSystem.current){pointerId=11};
                hold.OnPointerDown(pointer);
                yield return new WaitForSecondsRealtime(.5f);
                render.Layer();
                Canvas.ForceUpdateCanvases();
                if(!string.IsNullOrEmpty(output))
                    render.Capture(new AnchorRenderScope.Frame{state="SkillRank"+quote.skills[slot].rank,crop=new Rect(0,0,size.x,size.y)},output,null);
                var labels=render.Root.GetComponentsInChildren<GameText>(false);
                for(int step=1;step<=5;step++)
                {
                    var rank=labels.Single(t=>t.name==NodeLabel.Format("Upgrade rank "+step));
                    var effect=labels.Single(t=>t.name==NodeLabel.Format("Upgrade effect "+step));
                    Assert.That(rank.text,Is.EqualTo("+"+step));
                    displayed.Add((step,step<=quote.skills[slot].rank,rank.color,effect.color));
                }
                hold.OnPointerUp(pointer);
                yield return new WaitForSecondsRealtime(.24f);
            }
            foreach(var row in displayed)
            {
                Assert.That(row.rank,Is.EqualTo(row.active?new Color32(255,126,0,255):new Color32(136,136,136,255)),"+"+row.step);
                Assert.That(row.effect,Is.EqualTo(row.active?new Color32(237,235,227,255):new Color32(136,136,136,255)),"+"+row.step);
            }
            foreach(var section in new[]{"level","skill"})
            {
                Click(root,"growthOpen"+section);
                deadline=Time.realtimeSinceStartup+6;
                while(!page.activeInHierarchy||page.GetComponent<CanvasGroup>().alpha<.999f)
                {
                    Assert.That(Time.realtimeSinceStartup,Is.LessThan(deadline),section);
                    yield return null;
                }
                yield return new WaitForSecondsRealtime(.5f);
                Assert.That(growth.Require<GameObject>(section=="level"?"training":"skillPage").activeInHierarchy,Is.True);
                Assert.That(growth.Require<RectTransform>("artLayer").gameObject.activeInHierarchy,Is.True);
                if(section=="skill")
                {
                    Click(growth,"skill2");
                    yield return new WaitForSecondsRealtime(.28f);
                    Assert.That(growth.Require<GameText>("skillName").text,Is.EqualTo(hero.skills[2].name));
                    var rank=growth.Require<BindingMap>("currentRank").Require<GameText>("label");
                    Assert.That(rank.isActiveAndEnabled,Is.True);
                    Assert.That(rank.text,Is.EqualTo("+2"));
                    var current=growth.Require<Image>("currentIcon").transform;
                    Assert.That(current.Find("SkillBurnHeader").GetComponent<Image>().isActiveAndEnabled,Is.True);
                    Assert.That(current.Find("SkillBurnHeaderSecond").GetComponent<Image>().isActiveAndEnabled,Is.True);
                    Record("SkillStarfield");
                    // 02-15-36, 03:14. The first white keyword stays intact on the
                    // second line. Check the actual glyphs, not the source size.
                    var body=growth.Require<GameText>("skillText");
                    body.ForceMeshUpdate();
                    var glyphs=body.textInfo.characterInfo.Take(body.textInfo.characterCount).Where(g=>g.isVisible).ToArray();
                    var immune=glyphs.First(g=>g.character=='免');
                    var keywordEnd=glyphs.First(g=>g.character=='疫');
                    var rule=body.transform.Find("SkillBurnRule").GetComponent<Image>();
                    float ScreenY(float y) => render.Camera.WorldToScreenPoint(body.transform.TransformPoint(new Vector3(0,y,0))).y;
                    float pitch=ScreenY(glyphs[0].baseLine)-ScreenY(glyphs.First(g=>g.lineNumber==1).baseLine);
                    Debug.Log($"Skill detail pitch={pitch} keyword={immune.lineNumber}/{keywordEnd.lineNumber} rule={rule.rectTransform.rect.height}");
                    Assert.That(immune.lineNumber,Is.EqualTo(1),"The immunity keyword must start on the second line.");
                    Assert.That(keywordEnd.lineNumber,Is.EqualTo(immune.lineNumber));
                    Assert.That(pitch,Is.InRange(35f,40f));
                    Assert.That(rule.rectTransform.rect.height,Is.GreaterThanOrEqualTo(8f));
                    Assert.That(body.isTextTruncated,Is.False);

                    // Reuse the loaded portrait and exercise long passive, multi-paragraph
                    // and soul-burn descriptions without editing the shared hero catalog.
                    var paint=typeof(HeroInventoryBinder).GetMethod("PaintSkills",flags);
                    var preview=new HomeHeroArt.Hero{id=hero.id,skills=hero.skills.ToArray()};
                    foreach(var skillId in new[]{"c1004.s2","c2039.s1","c2048.s1","c5071.s3","c1009.s1","c1019.s3"})
                    {
                        var sample=art.heroes.Where(h=>h.skills!=null).SelectMany(h=>h.skills).Single(s=>s.id==skillId);
                        preview.skills[2]=new HomeHeroArt.Skill
                        {
                            id=hero.skills[2].id,name=hero.skills[2].name,description=sample.description,
                            burnTitle=sample.burnTitle,burnCost=sample.burnCost,burnDescription=sample.burnDescription
                        };
                        paint.Invoke(binder,new object[]{preview});
                        body.ForceMeshUpdate();
                        Assert.That(body.isTextTruncated||body.isTextOverflowing,Is.False,skillId);
                        if(skillId=="c5071.s3") Assert.That(body.GetParsedText(), Does.Contain("施放时获得 3 点专注力。"));
                        if(skillId=="c1009.s1") Assert.That(body.GetParsedText(), Does.Contain("基础获得 25 点斗志。"));
                        if(skillId=="c1019.s3") Assert.That(body.GetParsedText(), Does.Contain("基础消耗 100 点斗志。"));
                    }
                    paint.Invoke(binder,new object[]{hero});
                    Click(growth,"skillDetails");
                    yield return new WaitForSecondsRealtime(.5f);
                    Assert.That(growth.Require<GameObject>("costRow0").activeInHierarchy,Is.True);
                    Record("SkillCostsStarfield");
                    Click(growth,"skill0");
                    yield return new WaitForSecondsRealtime(.25f);
                    Assert.That(rank.isActiveAndEnabled,Is.False);
                    Assert.That(current.Find("SkillBurnHeaderSecond").GetComponent<Image>().enabled,Is.False);
                }
                else Record("TrainingStarfield");
                Click(growth,"back");
                deadline=Time.realtimeSinceStartup+6;
                while(page.activeSelf)
                {
                    Assert.That(Time.realtimeSinceStartup,Is.LessThan(deadline),"Return to overview");
                    yield return null;
                }
            }
        }

        [TestCase(1920,1080)]
        [TestCase(2464,1200)]
        [TestCase(1536,960)]
        public void MaxedVioletPassiveShowsAllFiveCostsAndEffects(int width, int height)
        {
            using var render = new AnchorRenderScope(new Vector2Int(width, height));
            var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"), render.Root.transform, false);
            var view = new HeroInventory();
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public;
            typeof(UIBaseView).GetMethod("Attach", flags).Invoke(view, new object[]{instance});
            var growth = instance.GetComponent<BindingMap>().Require<BindingMap>("growth");
            // Render the actual skill subpage without the unbound inventory layers.
            instance.SetActive(false);
            var skills = growth.Require<GameObject>("skillPage");
            for (var current = skills.transform; current != instance.transform; current = current.parent)
            {
                foreach (Transform child in current.parent)
                    child.gameObject.SetActive(child == current);
            }
            instance.SetActive(true);
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var hero = art.heroes.Single(row=>row.id=="c2074");
            var scope = global::AstralOath.Editor.TestCharacterArt.Scope(instance);
            var images = global::AstralOath.Editor.TestCharacterArt.Open(scope);
            var locale = new LocaleService(new System.Collections.Generic.Dictionary<string,System.Collections.Generic.IReadOnlyDictionary<string,string>>
                {{"zh-Hans",new System.Collections.Generic.Dictionary<string,string>{{"home.growth.maxSkill","已达最高强化"}}}}, "zh-Hans","ja","ja");
            var binder = new HeroInventoryBinder(view, art, images, locale, null, null);
            void Set(string name, object value) => typeof(HeroInventoryBinder).GetField(name, flags).SetValue(binder, value);
            Set("images", new HeroArtImages(images, scope));
            var root=instance.GetComponent<BindingMap>();
            Set("inventoryMap",root);
            Set("growthBag",root.Require<BindingMap>("bagGrowth"));
            Set("growth", growth);
            typeof(HeroInventoryBinder).GetMethod("BindSkillRanks",flags).Invoke(binder,null);
            Set("selected",new HeroInventoryItem{templateId=hero.id});
            Set("section","skill");
            Set("chosenSkill", 1);
            Set("allSkillCosts", true);
            Set("growthState", new HeroGrowthState { items = new[]{new HeroGrowthItem{itemId="ma_moragora1",icon="ma_moragora1",quantity=0}},
                skills = hero.skills.Select(s=>new HeroGrowthSkill {skillId=s.id, materialId="ma_moragora1", rank=5, maxRank=5, steps=Enumerable.Range(1,5)
                    .Select(i=>new HeroGrowthSkillCost {rank=i, gold=new[]{4000,4000,29000,47000,80000}[i-1], mola=new[]{1,1,2,3,5}[i-1]}).ToArray()}).ToArray() });
            typeof(HeroInventoryBinder).GetMethod("PaintSkills", flags).Invoke(binder, new object[]{hero});
            render.Layer();
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)skills.transform);
            Canvas.ForceUpdateCanvases();
            var folder = System.Environment.GetEnvironmentVariable("ASTRAL_VIOLET_CAPTURE");
            var effects = Enumerable.Range(0,5).Select(i=>growth.Require<GameText>("costEffect"+i)).ToArray();
            if (!string.IsNullOrEmpty(folder))
                render.Capture(new AnchorRenderScope.Frame { state="VioletS2", crop=new Rect(0,0,width,height) }, folder, null);
            Assert.That(growth.Require<BindingMap>("currentRank").Require<GameText>("label").text, Is.EqualTo("+5"));
            var slot=growth.Require<GameButton>("skill1").GetComponent<BindingMap>();
            Assert.That(slot.Require<BindingMap>("enhancement").transform.GetSiblingIndex(),
                Is.GreaterThan(growth.Require<Image>("skillSelection1").transform.GetSiblingIndex()));
            Assert.That(growth.Require<GameText>("skillSubmitLabel").fontStyle,Is.EqualTo(TMPro.FontStyles.Normal));
            Assert.That(growth.Require<Image>("molaIcon").sprite, Is.Not.Null);
            for(int step=0;step<5;step++)
                Assert.That(growth.Require<Image>("costMolaIcon"+step).sprite,Is.Not.Null);
            var details = growth.Require<GameButton>("skillDetails");
            Assert.That(SourceAssetKey.Of(((Image)details.targetGraphic).sprite), Is.EqualTo("_btn_small_white"),
                "Expanded costs keep the detail button visibly selected.");
            for (int i=0;i<effects.Length;i++)
            {
                Assert.That(effects[i].gameObject.activeInHierarchy, Is.True);
                Assert.That(effects[i].text, Is.EqualTo("回避率提高 "+new[]{2,3,3,3,4}[i]+" 个百分点"));
                effects[i].ForceMeshUpdate();
                Assert.That(effects[i].isTextTruncated, Is.False);
            }
            var fixedIcon = growth.Require<GameButton>("skill0").transform;
            var header = growth.Require<Image>("currentIcon").transform;
            float left = fixedIcon.position.x, right = header.position.x;
            void Run(string key,params object[] args) =>
                typeof(HeroInventoryBinder).GetMethod(key,flags).Invoke(binder,args);
            Run("BeginSkillCostSwitch");
            Run("TickSkillCostSwitch",.09f);
            Assert.That(header.position.x,Is.GreaterThan(right));
            Assert.That(fixedIcon.position.x,Is.EqualTo(left).Within(.01f));
            Assert.That(details.IsInteractable(),Is.False);
            Run("TickSkillCostSwitch",.32f);
            Assert.That(header.position.x,Is.EqualTo(right).Within(.01f));
            Assert.That(fixedIcon.position.x,Is.EqualTo(left).Within(.01f));
            Assert.That(SourceAssetKey.Of(((Image)details.targetGraphic).sprite),Is.EqualTo("_btn_small_black"));
            Assert.That(details.IsInteractable(),Is.True);
            Run("BeginSkillCostSwitch");
            Run("TickSkillCostSwitch",.09f);
            Run("StopSkillCostSwitch");
            Assert.That(header.position.x,Is.EqualTo(right).Within(.01f));
            Assert.That(details.IsInteractable(),Is.True);

            Set("allSkillCosts",false);
            Set("chosenSkill",2);
            var state=(HeroGrowthState)typeof(HeroInventoryBinder).GetField("growthState",flags).GetValue(binder);
            foreach(int stage in new[]{2,3})
            {
                state.awakenings=stage;
                Run("PaintSkills",hero);
                var body=growth.Require<GameText>("skillText").text;
                Assert.That(body,Does.StartWith(hero.skills[2].DetailsAt(stage).Description));
                Assert.That(body.Contains("攻击力提升"),Is.EqualTo(stage>=3));
            }
        }

        [Test]
        public void TrainingProjectsValuesInSeparateColumnsWithMatchingArrowArtwork()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var map = prefab.GetComponent<BindingMap>().Require<BindingMap>("growth");
            Assert.That(map.Require<GameText>("powerValues").font.name, Is.EqualTo("DinmedNumbers"));
            Assert.That(map.Require<GameText>("powerAfter").font, Is.SameAs(map.Require<GameText>("powerValues").font));
            for (int i = 1; i <= 9; i++)
            {
                var current = map.Require<GameText>("statBefore" + i).rectTransform;
                var next = map.Require<GameText>("statAfter" + i).rectTransform;
                // Both fields use centred anchors. Check the actual edges in their common parent.
                Assert.That(current.parent, Is.SameAs(next.parent));
                Assert.That(current.localPosition.x + current.rect.xMax, Is.LessThanOrEqualTo(next.localPosition.x + next.rect.xMin));
                var arrow = map.Require<Image>("statArrow" + i);
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(arrow.sprite), Is.EqualTo("cm_icon_etcarrow"));
                Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(arrow.sprite)),
                    Is.EqualTo("ebddc26b8fcd5b49a2f7d26b546fd567"),"Use the original arrow at full opacity.");
                Assert.That(arrow.rectTransform.localEulerAngles.z, Is.EqualTo(90f).Within(.01f));
                Assert.That((Color32)arrow.color, Is.EqualTo(new Color32(255,120,0,255)));
            }
            var ingredient = map.Require<GameButton>("row0");
            Assert.That(map.Require<GameText>("materialExp0").transform.IsChildOf(ingredient.transform));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.Require<Image>("bloomRowRule0").sprite), Is.EqualTo("_bar_2"));
        }

        [Test]
        public void EnhancementUsesSharedSkillSlotsAndTheOriginalSelectionAndRankArtwork()
        {
            var page = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var map = page.GetComponent<BindingMap>().Require<BindingMap>("growth");
            for (int i = 0; i < 3; i++)
            {
                var slot = map.Require<GameButton>("skill" + i);
                Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(slot.gameObject)),
                    Does.EndWith("/HeroSkillButton.prefab"));
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.Require<Image>("skillRim" + i).sprite), Is.EqualTo("_cm_skill_frm"));
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.Require<Image>("skillSelection" + i).sprite), Is.EqualTo("cm_select_skill"));
            }
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.Require<Image>("nextRankBadge").sprite), Is.EqualTo("_skillup_bg_un"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.Require<Image>("skillClock").sprite), Is.EqualTo("cm_icon_etctime_b"));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(map.Require<Image>("skillHeadDivider").sprite), Is.EqualTo("_bar_2"));
            Assert.That(map.Require<GameText>("skillSoul").color.b, Is.GreaterThan(map.Require<GameText>("skillSoul").color.r));
        }
    }
}
#endif
