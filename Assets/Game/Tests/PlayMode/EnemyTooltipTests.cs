#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.FoundationDemo;
using AstralOath.Client.Home;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase=global::AstralOath.Editor.NameAssetDb;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class EnemyTooltipTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic;
        sealed class Copy:ILocaleService
        {
            readonly Dictionary<string,string> labels;
            public Copy()
            {
                labels=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach(string path in new[]{"Assets/Game/Modules/Arena/Configs/ArenaZhHans.json","Assets/Game/Modules/Dungeons/Configs/Labels.json"})
                {
                    var catalog=AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                    Assert.That(catalog,Is.Not.Null);
                    foreach(var row in JObject.Parse(catalog.text)["rows"])labels[(string)row["key"]]=(string)row["text"];
                }
                var source=AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/CharacterPresentation/Res/Monsters/MonsterText.json");
                Assert.That(source,Is.Not.Null);
                foreach(var row in JObject.Parse(source.text)["messages"])labels[(string)row["key"]]=(string)row["zhCn"];
            }
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";
            public event Action TextChanged{add{}remove{}}
            public void SelectText(string value){}public void SelectVoice(string value){}
            public string Resolve(string key)=>string.IsNullOrEmpty(key)?"":labels.TryGetValue(key,out var value)?value:throw new KeyNotFoundException(key);
        }
        sealed class Assets:IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope owner) where T:Object
            {
                owner.Token.ThrowIfCancellationRequested();
                if(address!=HeroInformation.Address)throw new InvalidDataException("Unexpected enemy tooltip asset address.");
                var value=AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Home/Res/Prefab/HeroInformation.prefab");
                if(!value)throw new InvalidDataException("Missing actual HeroInformation source.");
                return Task.FromResult(value);
            }
        }
        sealed class Fixture:IDisposable
        {
            internal readonly GameObject Root;
            internal readonly Camera Camera;
            internal BindingMap Map;
            internal readonly Task Open;
            readonly RenderTexture target;
            readonly object panel;
            readonly string output;
            public Fixture(string monsterId="SpiritDBMon1",string element="dark",int level=30)
            {
                Root=new GameObject("EnemyTooltip",typeof(RectTransform),typeof(Canvas));Root.layer=5;
                var canvas=Root.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;
                var rect=(RectTransform)Root.transform;rect.sizeDelta=new Vector2(1920,1080);
                var cameraObject=new GameObject("EnemyTipCamera",typeof(Camera));cameraObject.transform.SetParent(Root.transform,false);
                Camera=cameraObject.GetComponent<Camera>();Camera.orthographic=true;Camera.orthographicSize=540;
                Camera.transform.position=new Vector3(0,0,-10);Camera.clearFlags=CameraClearFlags.SolidColor;
                Camera.backgroundColor=Color.black;Camera.cullingMask=1<<5;Camera.allowHDR=false;canvas.worldCamera=Camera;
                target=new RenderTexture(2348,1320,24);target.Create();Camera.targetTexture=target;
                Type navigation=typeof(FoundationEntry).Assembly.GetType("AstralOath.Client.FoundationDemo.StartupNavigation",true);
                Type social=typeof(FoundationEntry).Assembly.GetType("AstralOath.Client.FoundationDemo.SocialPanel",true);
                panel=Activator.CreateInstance(social,Private,null,new object[]{Root.transform,185,CancellationToken.None,false},null);
                var parent=(Transform)social.GetProperty("Parent",Private).GetValue(panel);
                // World-space capture rig needs the same explicit camera on its nested canvas.
                parent.GetComponent<Canvas>().worldCamera=Camera;
                var registry=new UIViewRegistry();registry.Register<HeroInformation>();var assets=new Assets();
                var monster=AssetDatabase.LoadAssetAtPath<MonsterArt>("Assets/Game/Modules/CharacterPresentation/Res/Monsters/Prepared/"+monsterId+"Art.asset");
                var glyphs=AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                Assert.That(monster,Is.Not.Null);Assert.That(monster.skills,Is.Not.Empty);Assert.That(glyphs,Is.Not.Null);
                Action close=()=>social.GetMethod("Close",Private).Invoke(panel,null);
                Func<BindingScope,Task> show=async scope=>
                {
                    var create=social.GetMethod("CreateViewAsync",Private).MakeGenericMethod(typeof(HeroInformation));
                    var view=await (Task<HeroInformation>)create.Invoke(panel,new object[]{registry,assets,scope});
                    Map=view.Root.GetComponent<BindingMap>();
                    navigation.GetMethod("BindDungeonEnemyDetails",Private).Invoke(null,new object[]{view,monster,level,element,glyphs,new Copy(),scope,close});
                    foreach(var item in Root.GetComponentsInChildren<Transform>(true))item.gameObject.layer=5;
                };
                Open=(Task)social.GetMethod("OpenAsync",Private).Invoke(panel,new object[]{show});
                foreach(var item in Root.GetComponentsInChildren<Transform>(true))item.gameObject.layer=5;
                output=Environment.GetEnvironmentVariable("ASTRAL_ENEMY_TOOLTIP_OUT");
                if(!string.IsNullOrWhiteSpace(output))
                {
                    if(monsterId!="SpiritDBMon1")output=output+"-"+monsterId;
                    output=Path.GetFullPath(output);
                    if(!output.StartsWith("D:",StringComparison.OrdinalIgnoreCase)||Directory.Exists(output))throw new InvalidDataException("Use a fresh D-drive tooltip capture directory.");
                    Directory.CreateDirectory(output);
                }
            }
            internal RectTransform Container=>(RectTransform)Map.transform.Find(NodeLabel.Path("Battle Inspection"));
            internal RectTransform Main=>Container.Cast<Transform>().Where(child=>child.GetComponent<BindingMap>()).Select(child=>(RectTransform)child).Single(child=>child.name.Split('(')[0]=="InfoPanel");
            internal Rect Bounds(RectTransform item)
            {
                var corners=new Vector3[4];item.GetWorldCorners(corners);
                var a=((RectTransform)Root.transform).InverseTransformPoint(corners[0]);var b=((RectTransform)Root.transform).InverseTransformPoint(corners[2]);
                return Rect.MinMaxRect(a.x,a.y,b.x,b.y);
            }
            internal void Capture(int skill)
            {
                if(string.IsNullOrWhiteSpace(output))return;
                foreach(var item in Root.GetComponentsInChildren<Transform>(true))item.gameObject.layer=5;
                Camera.Render();var old=RenderTexture.active;RenderTexture.active=target;
                var image=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                try{image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();File.WriteAllBytes(Path.Combine(output,"Skill"+skill+".png"),image.EncodeToPNG());}
                finally{RenderTexture.active=old;Object.DestroyImmediate(image);}
            }
            internal void Save(object metrics)
            {
                string json=JsonConvert.SerializeObject(metrics,Formatting.Indented);TestContext.Out.WriteLine(json);
                if(!string.IsNullOrWhiteSpace(output))File.WriteAllText(Path.Combine(output,"Metrics.json"),json);
            }
            public void Dispose()
            {
                ((IDisposable)panel).Dispose();Camera.targetTexture=null;target.Release();Object.DestroyImmediate(target);Object.DestroyImmediate(Root);
            }
        }
        static IEnumerator Wait(Task task)
        {
            float until=Time.realtimeSinceStartup+10;while(!task.IsCompleted&&Time.realtimeSinceStartup<until)yield return null;
            Assert.That(task.IsCompleted,Is.True);task.GetAwaiter().GetResult();
        }
        [UnityTest]
        public IEnumerator IronSkeletonPreviewFitsTheWholeHeadWeaponAndFeet()
        {
            using var f=new Fixture("SkeletonIC","ice",60);yield return Wait(f.Open);yield return null;
            float shownBy=Time.realtimeSinceStartup+3;
            while(f.Map.GetComponentsInParent<CanvasGroup>().Any(group=>group.alpha<.999f)&&Time.realtimeSinceStartup<shownBy)
                yield return null;
            Canvas.ForceUpdateCanvases();
            var surface=f.Map.Require<RawImage>("animated");
            var texture=surface.texture as RenderTexture;
            Assert.That(texture,Is.Not.Null);
            Assert.That(texture.width/(float)texture.height,Is.EqualTo(surface.rectTransform.rect.width/surface.rectTransform.rect.height).Within(.002f));
            var previous=RenderTexture.active;
            var readback=new Texture2D(texture.width,texture.height,TextureFormat.RGBA32,false);
            try
            {
                RenderTexture.active=texture;readback.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);readback.Apply();
                var pixels=readback.GetPixels32();int left=texture.width,right=-1,top=-1,bottom=texture.height;
                for(int i=0;i<pixels.Length;i++)
                {
                    if(pixels[i].a<32)continue;
                    int x=i%texture.width,y=i/texture.width;
                    left=Math.Min(left,x);right=Math.Max(right,x);bottom=Math.Min(bottom,y);top=Math.Max(top,y);
                }
                float fill=Mathf.Max((right-left+1f)/texture.width,(top-bottom+1f)/texture.height);
                f.Save(new{texture.width,texture.height,left,right,bottom,top,fill});
                f.Capture(-3);
                Assert.That(fill,Is.InRange(.56f,.94f),"Fit the whole silhouette without shrinking it to a thumbnail.");
                Assert.That(Math.Min(left,texture.width-1-right),Is.GreaterThan(texture.width*.025f),"Weapon must be within the panel.");
                Assert.That(Math.Min(bottom,texture.height-1-top),Is.GreaterThan(texture.height*.025f),"Leave room above the helmet and below the feet.");
            }
            finally{RenderTexture.active=previous;Object.DestroyImmediate(readback);}
        }
        [UnityTest]
        public IEnumerator OriginalEnemySkillCardsCentreOnTheirActualVisibleIcons()
        {
            using var f=new Fixture();yield return Wait(f.Open);yield return null;Canvas.ForceUpdateCanvases();
            var records=new List<object>();var failures=new List<string>();
            float shownBy=Time.realtimeSinceStartup+3;
            while(f.Map.GetComponentsInParent<CanvasGroup>().Any(group=>group.alpha<.999f)&&Time.realtimeSinceStartup<shownBy)
                yield return null;
            f.Capture(-1);
            var monster=AssetDatabase.LoadAssetAtPath<MonsterArt>("Assets/Game/Modules/CharacterPresentation/Res/Monsters/Prepared/SpiritDBMon1Art.asset");
            Assert.That(monster.skills.Length,Is.EqualTo(3));
            Assert.That(f.Map.Require<Image>("skillIcon0").sprite,Is.EqualTo(monster.skills.Single(x=>x.passive).icon));
            Assert.That(f.Bounds(f.Map.Require<Image>("skillIcon0").rectTransform).center.y,Is.EqualTo(-27f).Within(6f));
            var immunity=f.Map.Require<BindingMap>("enemyImmunity");
            var toggle=immunity.Require<GameButton>("toggle");
            var popup=immunity.Require<GameObject>("popup");
            Assert.That(popup.activeSelf,Is.False);
            toggle.onClick.Invoke();yield return null;
            Assert.That(popup.activeInHierarchy,Is.True);
            Assert.That(popup.GetComponentsInChildren<GameLongPress>().Length,Is.EqualTo(monster.immunities.Length));
            foreach(var hit in popup.GetComponentsInChildren<GameLongPress>())
            {
                var status=hit.GetComponent<BindingMap>().Require<Image>("icon");
                Assert.That(status.isActiveAndEnabled && status.sprite,Is.True);
                Assert.That(hit.GetComponent<Image>().raycastTarget,Is.True);
            }
            f.Capture(-2);
            toggle.onClick.Invoke();yield return null;
            Assert.That(popup.activeSelf,Is.False);
            for(int i=0;i<3;i++)
            {
                var icon=f.Map.Require<Image>("skillIcon"+i);Assert.That(icon.isActiveAndEnabled,Is.True);
                var hold=f.Map.Require<GameButton>("skill"+i).GetComponent<GameLongPress>();Assert.That(hold?.Held,Is.Not.Null);
                hold.Held();
                float until=Time.realtimeSinceStartup+3;
                while(Time.realtimeSinceStartup<until&&(!f.Container||!f.Container.gameObject.activeSelf||f.Container.GetComponent<CanvasGroup>().alpha<.99f))yield return null;
                Canvas.ForceUpdateCanvases();yield return null;
                var main=f.Bounds(f.Main);var visible=f.Bounds(icon.rectTransform);var detached=f.Bounds(f.Map.Require<RectTransform>("skillAnchor"+i));
                var viewport=((RectTransform)f.Root.transform).rect;
                float bottom=visible.center.y-main.height*.5f,top=visible.center.y+main.height*.5f;
                Assert.That(bottom,Is.GreaterThanOrEqualTo(viewport.yMin+12f),"This icon-centred primary card must fit without bottom clamping.");
                Assert.That(top,Is.LessThanOrEqualTo(viewport.yMax-12f),"This icon-centred primary card must fit without top clamping.");
                float delta=main.center.y-visible.center.y;
                records.Add(new{skill=i,viewportWidth=2348,viewportHeight=1320,visibleIconCenterY=visible.center.y,detachedAnchorY=detached.center.y,primaryCenterY=main.center.y,delta,mainHeight=main.height});
                if(Mathf.Abs(delta)>.1f)failures.Add("Skill"+i+" primary/icon delta="+delta.ToString("F3",System.Globalization.CultureInfo.InvariantCulture));
                f.Capture(i);
            }
            f.Save(new{fixture="Actual HeroInformation + SocialPanel + production enemy binding; controlled capture camera",native=false,records});
            Assert.That(failures,Is.Empty,"The production tooltip must align with the visible skill icon, not its obsolete detached anchor.");
        }
    }
}
#endif
