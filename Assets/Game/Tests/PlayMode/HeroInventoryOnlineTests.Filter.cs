#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed partial class HeroInventoryOnlineTests
    {
        [UnityTest]
        public IEnumerator SourceEffectChoicesKeepNativeOrderAndDisabledGaps()
        {
            var data=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Arena/Configs/FilterChoices.json");
            Assert.That(data,Is.Not.Null,"The complete source-ordered 82-row filter data must be present; implemented-only sorting drops native slots.");
            var rows=(Newtonsoft.Json.Linq.JArray)Newtonsoft.Json.Linq.JObject.Parse(data.text)["choices"];
            Assert.That(rows.Count,Is.EqualTo(82));
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var page=prefab.GetComponent<BindingMap>();
            var filter=page.Require<BindingMap>("rosterTools").Require<GameObject>("filters").GetComponent<BindingMap>();
            foreach(var group in new[]{"enhance","weaken","general"})
            {
                var expected=rows.Where(row=>(string)row["group"]==group).ToArray();
                Assert.That(expected.Length,Is.EqualTo(group=="enhance"?28:27),group);
                var actual=filter.Require<BindingMap>(group).Require<RectTransform>("options").Cast<Transform>()
                    .Where(item=>NodeLabel.Original(item.name)!="all").ToArray();
                Assert.That(actual.Length,Is.GreaterThanOrEqualTo(expected.Length),"Unimplemented native entries must retain their slots: "+group);
                for(int i=0;i<expected.Length;i++)
                {
                    Assert.That(NodeLabel.Original(actual[i].name),Is.EqualTo((string)expected[i]["key"]),"Native explicit sort at "+group+"/"+i);
                    var map=actual[i].GetComponent<BindingMap>();
                    Assert.That(map.Require<GameText>("label").text,Is.EqualTo((string)expected[i]["text"]),"All native labels must be real decoded Chinese, including hidden icon captions.");
                    if(group!="general")
                    {
                        var icon=actual[i].Find(NodeLabel.Path("Filter choice icon")).GetComponent<Image>();
                        Assert.That(icon.sprite.name,Is.EqualTo((string)expected[i]["icon"]),"Use original unmodified UI glyph, not world gamma-transferred art.");
                    }
                    if(((string)expected[i]["key"]).StartsWith("native_",StringComparison.Ordinal))
                    {
                        Assert.That(map.Require<GameButton>("button").interactable,Is.False,"Unavailable native mechanism remains visibly disabled.");
                        if(group!="general")
                        {
                            var image=actual[i].Find(NodeLabel.Path("Filter choice icon")).GetComponent<Image>();
                            Assert.That(image.material.HasProperty("_Desaturation")&&image.material.GetFloat("_Desaturation")==1,Is.True,"Unavailable original glyphs retain a real grayscale material.");
                        }
                    }
                }
            }
            yield return null;
        }

        [UnityTest]
        public IEnumerator HomeFilterUsesSourceFrameAndTransparentDisabledSorts()
        {
            priorScene=SceneManager.GetActiveScene();home=SceneManager.CreateScene("HomeFilterReview");SceneManager.SetActiveScene(home);
            var canvas=new GameObject("HomeFilterCanvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
            var scaler=canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
            var events=EventSystem.current?null:new GameObject("HomeFilterEvents",typeof(EventSystem),typeof(StandaloneInputModule));
            try
            {
                using var scope=new BindingScope(CancellationToken.None);var assets=new InventoryPrefab();
                var registry=new UIViewRegistry();registry.Register<HeroInventory>();
                var loading=registry.CreateAsync<HeroInventory>(assets,canvas.transform,scope);
                yield return new WaitUntil(()=>loading.IsCompleted);var view=loading.GetAwaiter().GetResult();
                var labels=AstralOath.Client.Arena.ArenaLabels.LoadAsync(assets,scope,"zh-Hans","ja");
                yield return new WaitUntil(()=>labels.IsCompleted);var locale=labels.GetAwaiter().GetResult();
                Assert.That(locale,Is.TypeOf<LocaleService>(),"Screenshot evidence must use the real configured locale service.");
                var art=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                var account=new HeroInventorySnapshot{capacity=1000,used=3,heroes=new[]{
                    new HeroInventoryItem{instanceId="reviewras",templateId="c1001",level=1,stars=3},
                    new HeroInventoryItem{instanceId="reviewmercedes",templateId="c1005",level=1,stars=4},
                    new HeroInventoryItem{instanceId="reviewangelica",templateId="c1062",level=1,stars=4}}};
                var binder=new HeroInventoryBinder(view, art, global::AstralOath.Editor.TestCharacterArt.Open(view.Root),locale,_=>Task.FromResult(account),()=>Task.CompletedTask);
                var opening=binder.OpenAsync(true,scope,account,null);yield return new WaitUntil(()=>opening.IsCompleted);opening.GetAwaiter().GetResult();
                yield return null;
                var page=view.Root.GetComponent<BindingMap>();page.Require<GameButton>("rosterFilterButton").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.35f);
                var filter=page.Require<BindingMap>("rosterTools").Require<GameObject>("filters").GetComponent<BindingMap>();
                var popupRowChecks=new System.Collections.Generic.List<(bool valid,string reason)>();
                bool PowerFollowsCaption(GameText label,Transform image,out string measurement)
                {
                    measurement="text="+label.text+" rect="+label.rectTransform.rect+" preferred="+label.GetPreferredValues(label.text,float.PositiveInfinity,float.PositiveInfinity).x;
                    if(!image||!label.text.EndsWith(":",StringComparison.Ordinal))return false;
                    label.ForceMeshUpdate();
                    if(label.textInfo.characterCount==0)return false;
                    var last=label.textInfo.characterInfo[label.textInfo.characterCount-1];
                    var glyph=label.rectTransform.TransformPoint(last.topRight);
                    var box=new Vector3[4];((RectTransform)image).GetWorldCorners(box);
                    float gap=label.rectTransform.InverseTransformPoint(box[0]).x-label.rectTransform.InverseTransformPoint(glyph).x;
                    measurement+=" colonVisible="+last.isVisible+" gap="+gap+" xAdvance="+last.xAdvance+" glyphRight="+last.topRight.x+" textBounds="+label.textBounds+" iconRect="+((RectTransform)image).rect;
                    if(!last.isVisible)return false;
                    return gap>=4&&gap<=15;
                }
                void ReadEffectTrigger(string active)
                {
                    var white=filter.Require<Image>("sort_stars_on").sprite;
                    foreach(string key in new[]{"enhance","weaken","general"})
                    {
                        var row=filter.Require<GameButton>("show_"+key);
                        bool selected=row.image.overrideSprite==white;
                        popupRowChecks.Add((selected==(key==active),"Only the open effect group's trigger retains native white selection: "+key));
                        var effectName=filter.Require<GameText>("effectName_"+key);
                        popupRowChecks.Add((((Color32)effectName.color).Equals(key==active?new Color32(0,0,0,255):new Color32(255,255,255,127)),"Native effect trigger uses half-alpha normal ink and opaque selected black: "+key));
                        popupRowChecks.Add((effectName.fontStyle==TMPro.FontStyles.Normal,"Native effect trigger uses regular font: "+key));
                        if(key!=active)continue;
                        var label=row.transform.Find(NodeLabel.Path("Effect name")).GetComponent<GameText>();
                        var badge=row.transform.Find(NodeLabel.Path("Effect count plate")).GetComponent<Image>();
                        popupRowChecks.Add((((Color32)label.color).Equals(new Color32(0,0,0,255)),"Open effect trigger title uses original black ink: "+key));
                        popupRowChecks.Add((((Color32)badge.color).Equals(new Color32(0,0,0,255))&&((Color32)filter.Require<GameText>("count_"+key).color).Equals(new Color32(255,255,255,255)),"Open effect trigger inverts its All/count badge to black with white text: "+key));
                    }
                }
                Assert.That(filter.Require<GameObject>("draft.sets").activeSelf,Is.False,"Actual Home uses the formation-capable shared instance.");
                Assert.That(filter.Require<GameButton>("chooseSet").gameObject.activeSelf,Is.True);
                // Runtime Instantiate strips editor prefab-instance links. Inspect the saved Home dependency closure instead.
                var authored=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
                string authoredPath=UnityEditor.AssetDatabase.GetAssetPath(authored);
                var sourceGuids=UnityEditor.AssetDatabase.GetDependencies(authoredPath,true).Select(UnityEditor.AssetDatabase.AssetPathToGUID).ToArray();
                CollectionAssert.Contains(sourceGuids,"35a816b11720e7641839f3379fefda41","The actual saved Home prefab must depend on the shared filter GUID.");
                Assert.That(filter.Require<GameText>("setCaption").text,Is.EqualTo(locale.Resolve("arena.draft.filter.chooseSet")));
                filter.Require<GameButton>("sort_stars").onClick.Invoke();
                var setCaption=filter.Require<GameText>("setCaption");
                bool setInk=((Color32)setCaption.color).Equals(new Color32(255,255,255,127))&&setCaption.fontStyle==TMPro.FontStyles.Normal;
                yield return MailPresentationTests.Frame(canvas,"home-filter-default",2464,1200,"ASTRAL_HOME_FILTER_CAPTURE_DIR");
                filter.Require<GameButton>("showAbility").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                filter.Require<GameButton>("sort_power").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                bool abilitySelectionClosed=!filter.gameObject.activeInHierarchy;
                var toolbarPower=page.Require<GameButton>("rosterFilterButton").transform.Find(NodeLabel.Path("SortPowerIcon"));
                bool toolbarPowerVisible=toolbarPower&&toolbarPower.GetComponent<Image>().isActiveAndEnabled&&toolbarPower.GetComponent<Image>().sprite==filter.Require<Image>("powerIcon").sprite;
                bool toolbarPowerSpacing=PowerFollowsCaption(page.Require<GameText>("rosterSortCaption"),toolbarPower,out var toolbarMeasure);
                if(filter.gameObject.activeInHierarchy)
                {
                    filter.Require<GameButton>("close").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                }
                page.Require<GameButton>("rosterFilterButton").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                filter.Require<GameButton>("showAbility").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                var abilityWindow=filter.Require<GameObject>("abilityList");
                var compactButton=filter.Require<GameButton>("compact");
                var nativeBackground=filter.Require<RectTransform>("panel").Find(NodeLabel.Path("Native filter gradient and frame"));
                bool abilityHidesMain=!nativeBackground.gameObject.activeInHierarchy;
                bool abilityHidesCompact=!compactButton.gameObject.activeInHierarchy;
                var corners=new Vector3[4];((RectTransform)compactButton.transform).GetWorldCorners(corners);
                var pointer=new PointerEventData(EventSystem.current){position=RectTransformUtility.WorldToScreenPoint(null,(corners[0]+corners[2])*.5f)};
                var hits=new System.Collections.Generic.List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
                bool abilityOwnsHit=hits.Count>0&&hits[0].gameObject.transform.IsChildOf(abilityWindow.transform);
                yield return MailPresentationTests.Frame(canvas,"home-filter-ability",2464,1200,"ASTRAL_HOME_FILTER_CAPTURE_DIR");
                filter.Require<GameButton>("close").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                page.Require<GameButton>("rosterFilterButton").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                filter.Require<GameButton>("chooseSet").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                bool setReopenedAfterAbility=filter.Require<GameObject>("sets").activeInHierarchy;
                var abilityCaption=filter.Require<GameText>("abilityCaption");
                var mainPower=abilityCaption.transform.parent.Find(NodeLabel.Path("AbilityPowerIcon"));
                bool mainPowerVisible=mainPower&&mainPower.GetComponent<Image>().isActiveAndEnabled&&mainPower.GetComponent<Image>().sprite==filter.Require<Image>("powerIcon").sprite;
                bool mainPowerIsGlyph=!abilityCaption.text.Contains(locale.Resolve("arena.draft.filter.combatPower"));
                bool mainPowerSpacing=PowerFollowsCaption(abilityCaption,mainPower,out var mainMeasure);
                bool setTriggerStaysBlack=filter.Require<GameButton>("chooseSet").image.overrideSprite!=filter.Require<Image>("sort_stars_on").sprite;
                yield return MailPresentationTests.Frame(canvas,"home-filter-sets",2464,1200,"ASTRAL_HOME_FILTER_CAPTURE_DIR");
                var setFrame=filter.Require<GameObject>("sets").GetComponent<Image>();
                filter.Require<GameButton>("chooseSet").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                filter.Require<GameButton>("show_general").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                ReadEffectTrigger("general");
                yield return MailPresentationTests.Frame(canvas,"home-filter-effects",2464,1200,"ASTRAL_HOME_FILTER_CAPTURE_DIR");
                foreach(string effectGroup in new[]{"enhance","weaken"})
                {
                    filter.Require<GameButton>("show_"+effectGroup).onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                    ReadEffectTrigger(effectGroup);
                    yield return MailPresentationTests.Frame(canvas,"home-filter-"+effectGroup,2464,1200,"ASTRAL_HOME_FILTER_CAPTURE_DIR");
                }
                filter.Require<GameButton>("show_weaken").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                var compactOff=compactButton.transform.Find(NodeLabel.Path("CompactOff"));
                var compactOn=compactButton.transform.Find(NodeLabel.Path("CompactOn"));
                bool compactOffVisible=compactOff&&compactOff.gameObject.activeInHierarchy&&compactOn&&!compactOn.gameObject.activeSelf;
                var offPlate=compactOff?compactOff.Find(NodeLabel.Path("ToggleBack")):null;
                var offMark=compactOff?compactOff.Find(NodeLabel.Path("ToggleMark")):null;
                bool compactOffArt=offPlate&&offMark&&offPlate.GetComponent<Image>().sprite.name=="FilterToggle"&&offMark.GetComponent<Image>().sprite.name=="FilterToggleOff"&&
                    ((Color32)offPlate.GetComponent<Image>().color).Equals(new Color32(136,136,136,127));
                compactButton.onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                bool compactOnVisible=compactOn&&compactOn.gameObject.activeInHierarchy&&compactOff&&!compactOff.gameObject.activeSelf;
                var onPlate=compactOn?compactOn.Find(NodeLabel.Path("ToggleBack")):null;
                var onMark=compactOn?compactOn.Find(NodeLabel.Path("ToggleMark")):null;
                bool compactOnArt=onPlate&&onMark&&onPlate.GetComponent<Image>().sprite.name=="FilterToggle"&&onMark.GetComponent<Image>().sprite.name=="FilterToggleOn"&&
                    ((Color32)onPlate.GetComponent<Image>().color).Equals(new Color32(107,193,27,255));
                yield return MailPresentationTests.Frame(canvas,"home-filter-compact",2464,1200,"ASTRAL_HOME_FILTER_CAPTURE_DIR");
                filter.Require<GameButton>("close").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                page.Require<GameButton>("rosterFilterButton").onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                bool compactReopened=compactOn&&compactOn.gameObject.activeInHierarchy&&page.Require<GameObject>("rosterExpandedHint").activeSelf;
                compactButton.onClick.Invoke();yield return new WaitForSecondsRealtime(.35f);
                bool compactRestored=compactOff&&compactOff.gameObject.activeInHierarchy&&!page.Require<GameObject>("rosterExpandedHint").activeSelf;
                var failures=new System.Collections.Generic.List<string>();
                void Check(bool valid,string reason){if(!valid)failures.Add(reason);}
                Check(compactOffVisible&&compactOffArt,"Native compact off state uses original gray half-alpha capsule and cross PNG.");
                Check(compactOnVisible&&compactOnArt,"Native compact on state uses original green capsule and selected-circle PNG.");
                Check(compactReopened&&compactRestored,"Compact toggle still changes the actual Home layout, persists through reopen and restores the off state.");
                Check(Vector2.Distance(((RectTransform)compactButton.transform).rect.size,new Vector2(399,93))<.1f,"Native compact root is266x62 source at design scale1.5.");
                var compactShade=compactButton.transform.Find(NodeLabel.Path("CompactShade"));
                Check(compactShade&&compactShade.GetComponent<Image>().type==Image.Type.Sliced&&Math.Abs(compactShade.GetComponent<Image>().pixelsPerUnitMultiplier-2f/3f)<.0001f,
                    "Compact title keeps the original weak decoration's borders instead of stretching the whole bitmap.");
                Check(setInk,"The native main Set trigger uses white alpha127 regular text, not bright opaque ink.");
                Check(toolbarPowerVisible,"Choosing combat power must paint the original CP glyph after the toolbar ability prefix.");
                Check(toolbarPowerSpacing,"Native toolbar CP follows a visible ASCII colon with a small gap; it must not cover the separator. "+toolbarMeasure);
                Check(mainPowerVisible&&mainPowerIsGlyph,"The main ability row uses the original CP glyph, not an empty tail or a combat-power word substitution.");
                Check(mainPowerSpacing,"The main CP icon must follow the actual prefix glyphs, not an inactive or stale TMP bounds center. "+mainMeasure);
                Check(filter.Require<Image>("powerIcon").sprite.name=="FilterCombat","The power glyph is the original 40px cm_icon_etcbattle PNG from sorting_filter_stat_list, not the distinct 28px etcbp glyph.");
                foreach(string key in new[]{"stars","level","name","acquired"})
                    Check(((Color32)filter.Require<GameText>("sort_"+key+"_label").color).Equals(new Color32(255,255,255,127)),"Native normal main sort label retains alpha127: "+key);
                Check(abilitySelectionClosed,"Native 84.75–88.7 ability choice closes the entire filter overlay, not only its list.");
                Check(abilityHidesMain,"Native ability popup hides the full main filter background instead of leaving it visible behind the list.");
                Check(abilityHidesCompact,"The hidden main compact toggle must not draw through the ability popup.");
                Check(abilityOwnsHit,"The ability list must receive raycasts at the former compact toggle position.");
                Check(setReopenedAfterAbility,"After choosing an ability and reopening the main filter, the actual Set button still opens its list.");
                Check(setTriggerStaysBlack,"Native Set popup keeps its main trigger black; do not apply effect-row selection to every popup button.");
                foreach(var item in popupRowChecks)Check(item.valid,item.reason);
                var headings=filter.GetComponentsInChildren<GameText>(true).Where(label=>NodeLabel.Original(label.name)=="Filter group heading").ToArray();
                var headingShades=filter.GetComponentsInChildren<Image>(true).Where(image=>NodeLabel.Original(image.name)=="Heading shade").ToArray();
                Check(headingShades.Length==5,"The five native main-filter headings retain their original decoration.");
                foreach(var shade in headingShades)
                {
                    var shadeRect=(RectTransform)shade.transform;
                    var center=shadeRect.TransformPoint(shadeRect.rect.center);
                    var label=headings.OrderBy(item=>Vector3.Distance(center,item.rectTransform.TransformPoint(item.rectTransform.rect.center))).First();
                    float offset=shadeRect.InverseTransformPoint(label.rectTransform.TransformPoint(label.rectTransform.rect.center)).y-shadeRect.rect.center.y;
                    float expected=label.text==locale.Resolve("arena.draft.filter.effect")?12:9;
                    Check(Math.Abs(shadeRect.rect.height-25.5f)<.1f,"Native heading strip is 17 source pixels at design scale 1.5: "+label.text);
                    Check(Math.Abs(offset-expected)<.1f,"Native title center stays 6/8 source pixels above its strip, not underneath it: "+label.text);
                    Check(((Color32)label.color).Equals(new Color32(180,180,180,255)),"Heading RGB is the original neutral180: "+label.text);
                    Check(shade.material&&shade.material.shader.name=="AstralOath/UI/SourceOverlay","The faint original25/255 heading strip must use gamma-authored overlay composition: "+label.text);
                }
                Check(setFrame.type==Image.Type.Sliced,"Set frame must use sliced drawing.");
                Check(setFrame.sprite.border==new Vector4(44,48,48,44),"Native sorting_filter_equip_set ImageView cap is 44,44,24,24 in the 116px source.");
                Check(Math.Abs(setFrame.pixelsPerUnitMultiplier-2f/3f)<.0001f,"Native 1280x720 design uses the project 1.5 design scale.");
                foreach(var key in new[]{"bond","imprint"})
                {
                    var disabled=filter.Require<GameButton>("sort_"+key);
                    Check(!disabled.interactable,"Unsupported sort must stay disabled: "+key);
                    Check(disabled.GetComponent<Image>().color.a==0,"Disabled sorting must preserve transparent click surface: "+key);
                    Check(!filter.Require<Image>("sort_"+key+"_on").enabled,"Unavailable row cannot show selected plate: "+key);
                }
                var allChoice=filter.Require<GameButton>("set.all").transform;
                var allPlate=allChoice.Find(NodeLabel.Path("Set all selected"));
                Check(allPlate,"Set All must retain the native full-row green selection plate.");
                if(allPlate)
                {
                    var plate=allPlate.GetComponent<Image>();
                    Check(plate.enabled&&plate.color==(Color)new Color32(31,70,26,255),"All state must use the original cursor tint 31,70,26.");
                    filter.Require<GameButton>("set.speed").onClick.Invoke();
                    Check(!plate.enabled,"Selecting a set must clear the All plate.");
                    filter.Require<GameButton>("set.all").onClick.Invoke();
                    Check(plate.enabled,"Resetting to All must restore its full-row plate.");
                }
                foreach(Transform choice in filter.Require<BindingMap>("rarity").Require<RectTransform>("options"))
                {
                    if(NodeLabel.Original(choice.name)=="all")continue;
                    var icon=choice.Find(NodeLabel.Path("Filter choice icon")).GetComponent<Image>();
                    Check(icon.sprite&&icon.sprite.name=="FilterWhiteStar","Grade filter must use the separate original white-star Image: "+choice.name);
                    Check(!choice.GetComponent<BindingMap>().Require<GameText>("label").text.Contains("★"),"Grade star must not be a text character.");
                }
                var abilityPlate=filter.Require<Image>("abilityPlate");
                Check(abilityPlate.sprite.border==new Vector4(44,48,48,44),"Ability popup must use its original 44/48 cap, not global 40.");
                Check(Math.Abs(abilityPlate.pixelsPerUnitMultiplier-2f/3f)<.0001f,"Ability border and shadow retain native design scale.");
                var powerRect=(RectTransform)filter.Require<GameButton>("sort_power").transform;
                Check(powerRect.rect.height>70&&powerRect.rect.height<75,"Native ability choices are 48px source cells at design scale 1.5.");
                Check(filter.Require<GameText>("sort_power_label").fontSize>=32,"Ability labels retain the original 24px text at 0.9 source scale.");
                var effectList=filter.Require<GameObject>("effectList");
                Check(effectList.GetComponentsInChildren<Image>(true).Any(image=>image.sprite&&image.sprite.border==new Vector4(44,48,48,44)&&Math.Abs(image.pixelsPerUnitMultiplier-2f/3f)<.0001f),
                    "Effects popup must reuse the native 44/48 cap and shadow scale.");
                foreach(string group in new[]{"enhance","weaken","general"})
                {
                    var groupMap=filter.Require<BindingMap>(group);var options=groupMap.Require<RectTransform>("options");
                    var grid=options.GetComponent<GridLayoutGroup>();
                    Check(grid&&grid.constraintCount==(group=="general"?2:4),"Native effect grid columns: "+group);
                    if(grid)Check(Vector2.Distance(grid.cellSize,group=="general"?new Vector2(300,82.5f):new Vector2(151.5f,84))<.1f,"Native item dimensions and row stride: "+group);
                    Check(!groupMap.GetComponentsInChildren<GameText>(true).Any(label=>NodeLabel.Original(label.name)=="Filter group heading"&&label.gameObject.activeSelf),"Video effect popup has no repeated heading: "+group);
                    var all=options.Cast<Transform>().Single(item=>NodeLabel.Original(item.name)=="all");
                    Check(!all.gameObject.activeSelf,"Reset stays in the main filter; no extra All cell in video: "+group);
                    var first=options.Cast<Transform>().First(item=>NodeLabel.Original(item.name)!="all");
                    var checkbox=first.Find(NodeLabel.Path("Effect checkbox"));
                    Check(checkbox&&checkbox.GetComponent<Image>().sprite.name=="CmCheckbg","Every effect choice retains the native checkbox: "+group);
                    Check(first.GetComponent<BindingMap>().Require<Image>("on").color==(Color)new Color32(31,70,26,255),"Selected effects use the same green native cursor: "+group);
                    if(checkbox)
                    {
                        var enabled=options.Cast<Transform>().Select(item=>item.GetComponent<BindingMap>()).First(item=>NodeLabel.Original(item.name)!="all"&&item.Require<GameButton>("button").interactable);
                        enabled.Require<GameButton>("button").onClick.Invoke();
                        Check(enabled.Require<Image>("check").enabled&&enabled.Require<Image>("on").enabled,"Effect choice must show both native check and cursor: "+group);
                        enabled.Require<GameButton>("button").onClick.Invoke();
                        Check(!enabled.Require<Image>("check").enabled&&!enabled.Require<Image>("on").enabled,"Effect choice clears both native selection images: "+group);
                    }
                }
                Assert.That(failures,Is.Empty,string.Join("\n",failures));
            }
            finally{if(canvas)Object.Destroy(canvas);if(events)Object.Destroy(events);}
        }

        [UnityTest]
        public IEnumerator HomeSharedFilterUsesOwnedStarsCapsPowerSetsAndEffectMetadata()
        {
            var art = Object.Instantiate(AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset"));
            var firstArt = art.heroes.Single(row => row.id == "c1001");
            var secondArt = art.heroes.Single(row => row.id == "c1062");
            // Unity Mono and Windows ICU use different Chinese collation tables.
            // Keep this UI wiring test independent of those platform tables.
            firstArt.name = "Beta";
            secondArt.name = "Alpha";
            firstArt.filterEffects = new[] { "effect_heal" };
            secondArt.filterEffects = Array.Empty<string>();
            var account = new HeroInventorySnapshot { capacity = 100, used = 4, heroes = new[] {
                new HeroInventoryItem { instanceId = "maxthree", templateId = "c1001", level = 30, stars = 3 },
                new HeroInventoryItem { instanceId = "low", templateId = "c1001", level = 10, stars = 3 },
                new HeroInventoryItem { instanceId = "middle", templateId = "c1062", level = 30, stars = 4 },
                new HeroInventoryItem { instanceId = "maxsix", templateId = "c1001", level = 60, stars = 6 }
            }};
            priorScene = SceneManager.GetActiveScene();
            home = SceneManager.CreateScene("SharedRosterFilter");
            SceneManager.SetActiveScene(home);
            var canvas = new GameObject("RosterFilterCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1;
            var events = EventSystem.current ? null : new GameObject("RosterFilterEvents", typeof(EventSystem), typeof(StandaloneInputModule));
            try
            {
                using var scope = new BindingScope(CancellationToken.None);
                var registry = new UIViewRegistry();
                registry.Register<HeroInventory>();
                var load = registry.CreateAsync<HeroInventory>(new InventoryPrefab(), canvas.transform, scope);
                yield return new WaitUntil(() => load.IsCompleted);
                var view = load.GetAwaiter().GetResult();
                using var gearApi = new EquipmentInventoryApi(new Uri("http://127.0.0.1:7852"),
                    _ => Task.FromException<string>(new AssertionException("This fixture must not perform network I/O.")), scope.Token);
                var gear = new EquipmentInventorySnapshot { version = 1, capacity = 100, used = 2,
                    items = new[] { "weapon", "helmet" }.Select((slot, index) => new EquipmentInventoryItem {
                        instanceId = "filtergear" + index, slot = slot, equippedHeroId = "low", setId = "critical",
                        grade = "good", itemLevel = 15, mainStat = new EquipmentStatValue { kind = "attack", value = 20 },
                        substats = Array.Empty<EquipmentStatValue>() }).ToArray() };
                var binder = new HeroInventoryBinder(view, art, global::AstralOath.Editor.TestCharacterArt.Open(view.Root), new InventoryText(), _ => Task.FromResult(account),
                    () => Task.CompletedTask, equipmentApi: gearApi);
                binder.OpenAsync(true, scope, account, null, gear).GetAwaiter().GetResult();
                yield return null;
                var page = view.Root.GetComponent<BindingMap>();
                page.Require<GameButton>("rosterFilterButton").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.35f);
                var filter = page.Require<BindingMap>("rosterTools").Require<GameObject>("filters").GetComponent<BindingMap>();
                Assert.That(filter, Is.Not.Null, "The Home entry must consume the actual shared filter.");
                // 名册重排会保留选中英雄，焦点移到第四行时首行会被回收。先回到顶部再读取真实卡片。
                var list = page.Require<ScrollRect>("rosterScroll");
                var focus = list.GetComponent<FocusedRosterScroll>();
                string[] Rows()
                {
                    focus.Focus(0);
                    list.onValueChanged.Invoke(list.normalizedPosition);
                    return VisibleRows(page, "rosterScroll").OrderBy(row => -((RectTransform)row.transform).anchoredPosition.y)
                        .Select(row => row.name).ToArray();
                }
                void Click(string key) => filter.Require<GameButton>(key).onClick.Invoke();
                void Choose(string group, string key) => filter.Require<BindingMap>(group).Require<RectTransform>("options")
                    .Cast<Transform>().Single(child => NodeLabel.Original(child.name) == key)
                    .GetComponent<BindingMap>().Require<GameButton>("button").onClick.Invoke();
                Assert.That(Rows(), Has.Length.EqualTo(4));
                CollectionAssert.AreEqual(new[] { "maxsix", "middle", "maxthree", "low" }.Select(id => NodeLabel.Format(id)), Rows(),
                    "Level takes precedence. At level 30 Alpha sorts before Beta, independent of acquisition order.");
                Click("sort_stars");
                Assert.That(Rows()[0], Is.EqualTo(NodeLabel.Format("maxsix")));
                Click("sort_level");
                Click("sort_level");
                Assert.That(focus.Nearest, Is.EqualTo(3), "Reversing levels preserves focus on the selected level-60 hero.");
                CollectionAssert.AreEqual(new[] { "low", "middle", "maxthree", "maxsix" }.Select(id => NodeLabel.Format(id)), Rows());
                Click("sort_acquired");
                Assert.That(Rows()[0], Is.EqualTo(NodeLabel.Format("maxsix")));
                Click("sort_acquired");
                Assert.That(Rows()[0], Is.EqualTo(NodeLabel.Format("maxthree")));
                Click("sort_name");
                Assert.That(Rows()[0], Is.EqualTo(NodeLabel.Format("middle")));
                Click("sort_name");
                Assert.That(Rows().Last(), Is.EqualTo(NodeLabel.Format("middle")));
                Click("showAbility");
                yield return new WaitForSecondsRealtime(.35f);
                Click("sort_power");
                Assert.That(Rows()[0], Is.EqualTo(NodeLabel.Format("maxsix")), "Owned level and equipment power must drive this sort.");
                yield return new WaitForSecondsRealtime(.35f);
                Assert.That(filter.gameObject.activeInHierarchy,Is.False,"A standalone native ability choice closes the filter before another operation.");
                page.Require<GameButton>("rosterFilterButton").onClick.Invoke();
                yield return new WaitForSecondsRealtime(.35f);
                Assert.That(filter.gameObject.activeInHierarchy,Is.True,"The real toolbar reopens all scoped filtering controls.");
                Click("show_general");
                yield return new WaitForSecondsRealtime(.35f);
                Choose("general", "effect_heal");
                Click("show_general");
                Assert.That(Rows(), Has.Length.EqualTo(3));
                Click("hideMax");
                CollectionAssert.AreEqual(new[] { NodeLabel.Format("low") }, Rows(), "Three-star level30 and six-star level60 are both at their own cap.");
                Click("resetEffects");
                Assert.That(Rows(), Has.Length.EqualTo(2));
                Choose("rarity", "4");
                CollectionAssert.AreEqual(new[] { NodeLabel.Format("middle") }, Rows());
                Choose("rarity", "all");
                Click("chooseSet");
                yield return new WaitForSecondsRealtime(.35f);
                Click("set.critical");
                CollectionAssert.AreEqual(new[] { NodeLabel.Format("low") }, Rows(), "Only the actual wearer of two critical pieces has an active set.");
                Click("resetSet");
                Assert.That(Rows(), Has.Length.EqualTo(2));
                Click("compact");
                Assert.That(page.Require<RectTransform>("rosterDetail").gameObject.activeSelf, Is.False);
                Assert.That(page.Require<ScrollRect>("rosterScroll").GetComponent<FocusedRosterScroll>().enabled, Is.False);
            }
            finally
            {
                if (canvas) Object.Destroy(canvas);
                if (events) Object.Destroy(events);
                Object.Destroy(art);
            }
        }
    }
}
#endif
