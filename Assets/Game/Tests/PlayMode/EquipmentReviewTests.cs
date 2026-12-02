#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class EquipmentReviewTests
    {
        private const string Path = "Assets/Game/Modules/Home/Res/Prefab/EquipmentReview.prefab";

        [Test]
        public void ReviewUsesTheSourceSizedFrameAndSharedCardAndStatPrefabs()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            Assert.That(prefab,Is.Not.Null,"The visible 201.6s cleanup window needs a real bound prefab.");
            var map=prefab.GetComponent<BindingMap>();
            Assert.That(map.Require<Image>("surface").sprite,Is.Not.Null);
            Assert.That(map.Require<Image>("surface").sprite.border,Is.EqualTo(new Vector4(54,54,54,54)));
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(map.Require<Image>("surface").sprite.texture)),
                Is.EqualTo("ec6573bd4a7157d8913c2ac2e103e517"));
            for(int i=0;i<3;i++)
            {
                var column=map.Require<BindingMap>("column"+i);
                AssertGuid(column.Require<BindingMap>("card").gameObject,"75cf87a677ef6274ab9860c81ea0645a");
                AssertGuid(column.Require<BindingMap>("main").gameObject,"547ecd903ec91a2449df984a4a9a2df0");
                for(int s=0;s<4;s++)AssertGuid(column.Require<BindingMap>("sub"+s).gameObject,"547ecd903ec91a2449df984a4a9a2df0");
            }
            var body=map.Require<RectTransform>("body");
            Assert.That(body.anchorMin,Is.EqualTo(new Vector2(.5f,.5f)));
            Assert.That(body.anchorMax,Is.EqualTo(body.anchorMin));
            Assert.That(body.sizeDelta,Is.EqualTo(new Vector2(1040,670)*1.5f),
                "The source window scales with 720p height; a percentage width stretches it on a wide viewport.");
        }

        [UnityTest]
        public IEnumerator EmptyInventoryShowsNoInventedEquipment()
        {
            using(var f=new Fixture())
            {
                f.Set(Array.Empty<EquipmentInventoryItem>());yield return new WaitForSecondsRealtime(.25f);
                Assert.That(f.Map.Require<GameText>("empty").gameObject.activeSelf,Is.True);
                for(int i=0;i<3;i++)Assert.That(f.Map.Require<BindingMap>("column"+i).gameObject.activeSelf,Is.False);
                f.Capture("EmptyFixture");
            }
        }

        [UnityTest]
        public IEnumerator PreviewKeepsActualInputOrderAndStopsAfterThree()
        {
            using(var f=new Fixture())
            {
                var items=new[]{Item("Third",3),Item("First",1),Item("Fourth",4),Item("Second",2)};
                string original=JsonUtility.ToJson(new EquipmentInventorySnapshot{items=items});
                f.Set(items);yield return new WaitForSecondsRealtime(.25f);
                for(int i=0;i<3;i++)
                {
                    var column=f.Map.Require<BindingMap>("column"+i);
                    Assert.That(column.gameObject.activeSelf,Is.True);
                    Assert.That(column.Require<GameText>("name").text,Is.EqualTo(items[i].instanceId));
                    Assert.That(column.Require<BindingMap>("main").Require<GameText>("value").text,Is.EqualTo(items[i].mainStat.value.ToString(CultureInfo.InvariantCulture)));
                }
                Assert.That(JsonUtility.ToJson(new EquipmentInventorySnapshot{items=items}),Is.EqualTo(original));
                f.Capture("MemoryThree");
            }
        }

        [UnityTest]
        public IEnumerator UnsupportedActionsRemainDisabledAndCannotChangeItems()
        {
            using(var f=new Fixture())
            {
                var items=new[]{Item("One",1)};string before=JsonUtility.ToJson(items[0]);
                f.Set(items);yield return new WaitForSecondsRealtime(.25f);
                var column=f.Map.Require<BindingMap>("column0");
                foreach(string key in new[]{"lock","remove","delete","extract","keep"})
                {
                    var button=column.Require<GameButton>(key);Assert.That(button.interactable,Is.False,key);f.Click(button);
                }
                foreach(string key in new[]{"refresh","skip"})
                {
                    var button=f.Map.Require<GameButton>(key);Assert.That(button.interactable,Is.False,key);f.Click(button);
                }
                Assert.That(JsonUtility.ToJson(items[0]),Is.EqualTo(before));Assert.That(f.Closed,Is.EqualTo(0));
            }
        }

        [UnityTest]
        public IEnumerator InteriorBlocksOutsideDismissAndCloseIsScoped()
        {
            using(var f=new Fixture())
            {
                f.Set(Array.Empty<EquipmentInventoryItem>());yield return new WaitForSecondsRealtime(.25f);
                var raycaster=f.Canvas.GetComponent<GraphicRaycaster>();
                var data=new PointerEventData(f.Events){position=f.Camera.WorldToScreenPoint(f.Map.Require<RectTransform>("body").TransformPoint(Vector3.zero)),button=PointerEventData.InputButton.Left};
                var hits=new List<RaycastResult>();raycaster.Raycast(data,hits);
                Assert.That(hits.Count,Is.GreaterThan(0));
                Assert.That(hits[0].gameObject.transform.IsChildOf(f.Map.Require<RectTransform>("body")),Is.True,"Panel interior must not hit the outside dismiss control.");
                ExecuteEvents.ExecuteHierarchy(hits[0].gameObject,data,ExecuteEvents.pointerClickHandler);
                Assert.That(f.Closed,Is.EqualTo(0));
                f.Click(f.Map.Require<GameButton>("close"));yield return null;
                Assert.That(f.Closed,Is.EqualTo(1));
                f.Scope.Dispose();f.Map.Require<GameButton>("close").onClick.Invoke();
                Assert.That(f.Closed,Is.EqualTo(1));
            }
        }

        [UnityTest]
        public IEnumerator RefreshingTheReadOnlyPreviewDoesNotAddNodesOrBindings()
        {
            using(var f=new Fixture())
            {
                f.Set(new[]{Item("One",1)});yield return new WaitForSecondsRealtime(.25f);
                int nodes=f.Root.GetComponentsInChildren<Transform>(true).Length;
                for(int i=0;i<4;i++)f.Set(new[]{Item("Two",2),Item("One",1)});
                Assert.That(f.Root.GetComponentsInChildren<Transform>(true).Length,Is.EqualTo(nodes));
                f.Click(f.Map.Require<GameButton>("close"));yield return null;
                Assert.That(f.Closed,Is.EqualTo(1));
            }
        }

        private static void AssertGuid(GameObject node,string guid)
        {
            var source=PrefabUtility.GetCorrespondingObjectFromSource(node);
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)),Is.EqualTo(guid));
        }
        private static EquipmentInventoryItem Item(string id,int value)=>new EquipmentInventoryItem
        {instanceId=id,templateId="training_speed_weapon",slot="weapon",setId="speed",grade="epic",itemLevel=85,enhanceLevel=value,
            mainStat=new EquipmentStatValue{kind="attack",value=300+value},substats=new[]{
                new EquipmentStatValue{kind="speed",value=value},new EquipmentStatValue{kind="critChanceBp",value=400},
                new EquipmentStatValue{kind="defensePct",value=500},new EquipmentStatValue{kind="critDamageBp",value=700}}};

        private sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";
            public string VoiceLocale=>"ja";
            public event Action TextChanged{add{} remove{}}
            public void SelectText(string locale){}
            public void SelectVoice(string locale){}
            public string Resolve(string key)=>key switch
            {
                "home.gear.review.title"=>"推荐整理装备","home.gear.review.notice"=>"当前实际排序预览；推荐算法尚未实现。",
                "home.gear.review.empty"=>"无可显示的装备。","home.gear.review.close"=>"关闭",
                "home.gear.review.refresh"=>"刷新","home.gear.review.keep"=>"保留",
                "home.gear.review.remove"=>"解除配戴","home.gear.review.skip"=>"出售/萃取/保留装备时省略确认弹窗",
                "home.hero_inventory.sort_equipment_score"=>"装备分数",_=>key
            };
        }
        private sealed class Fixture:IDisposable
        {
            internal GameObject Root,Canvas;internal Camera Camera;internal EventSystem Events;
            internal readonly BindingScope Scope=new BindingScope(default);
            internal BindingMap Map;internal int Closed;
            private object binder;private RenderTexture target;private GameObject cameraRoot,eventRoot;
            internal Fixture()
            {
                var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Path);Assert.That(prefab,Is.Not.Null,"Missing real EquipmentReview prefab.");
                Canvas=new GameObject("ReviewFixture",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
                var canvas=Canvas.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.planeDistance=1;
                var scaler=Canvas.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution=new Vector2(1920,1080);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;scaler.matchWidthOrHeight=1;
                cameraRoot=new GameObject("ReviewCamera",typeof(Camera));Camera=cameraRoot.GetComponent<Camera>();
                Camera.enabled=false;Camera.orthographic=true;Camera.orthographicSize=600;Camera.transform.position=new Vector3(0,0,-20);
                Camera.clearFlags=CameraClearFlags.SolidColor;Camera.backgroundColor=new Color32(12,19,31,255);Camera.cullingMask=1<<30;
                target=new RenderTexture(2464,1200,24);target.Create();Camera.targetTexture=target;canvas.worldCamera=Camera;
                Root=Object.Instantiate(prefab,Canvas.transform,false);Root.SetActive(true);Map=Root.GetComponent<BindingMap>();
                foreach(var node in Canvas.GetComponentsInChildren<Transform>(true))node.gameObject.layer=30;
                Events=EventSystem.current;
                if(!Events){eventRoot=new GameObject("ReviewEvents",typeof(EventSystem));Events=eventRoot.GetComponent<EventSystem>();}
                var assembly=typeof(EquipmentInventoryItem).Assembly;
                var viewType=assembly.GetType("AstralOath.Client.Home.EquipmentReview");Assert.That(viewType,Is.Not.Null);
                var view=(UIPanelBase)Activator.CreateInstance(viewType,new object[]{Map});
                var type=assembly.GetType("AstralOath.Client.Home.EquipmentReviewBinder");Assert.That(type,Is.Not.Null);
                var equipment=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab").GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
                var weapon=equipment.Require<Image>("icon_weapon").sprite;
                var frame=equipment.Require<Image>("grade_epic").sprite;
                var setArt=equipment.Require<Image>("set_speed").sprite;
                Action<EquipmentItemCardBinder,EquipmentInventoryItem> bind=(card,item)=>card.Set(weapon,frame,setArt,null,null,item.itemLevel,item.enhanceLevel,null);
                Func<EquipmentInventoryItem,string> name=x=>x.instanceId,grade=x=>"传说武器",set=x=>"速度套装 (0/4)";
                Func<EquipmentStatValue,string> stat=x=>x.kind switch{"attack"=>"攻击力","speed"=>"速度","critChanceBp"=>"暴击率","defensePct"=>"防御力","critDamageBp"=>"暴击伤害",_=>x.kind};
                Func<EquipmentStatValue,string> value=x=>x.kind.EndsWith("Pct",StringComparison.Ordinal)||x.kind.EndsWith("Bp",StringComparison.Ordinal)?
                    (x.value/100m).ToString("0.##",CultureInfo.InvariantCulture)+"%":x.value.ToString(CultureInfo.InvariantCulture);
                Func<EquipmentInventoryItem,Sprite> icon=x=>setArt;
                binder=Activator.CreateInstance(type,new object[]{view,Scope,new Labels(),(Action)(()=>Closed++),bind,name,grade,stat,value,set,icon});
                view.OpenScoped(new UIPanelBase.Panels(Scope.Token),Scope);
            }
            internal void Set(EquipmentInventoryItem[] items)=>binder.GetType().GetMethod("SetItems").Invoke(binder,new object[]{items});
            internal void Click(GameButton button)=>ExecuteEvents.Execute(button.gameObject,new PointerEventData(Events){button=PointerEventData.InputButton.Left},ExecuteEvents.pointerClickHandler);
            internal void Capture(string name)
            {
                string root=System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath,"../.artifacts/entry-filter-review/EquipmentReview"));
                Directory.CreateDirectory(root);Camera.Render();var old=RenderTexture.active;RenderTexture.active=target;
                var texture=new Texture2D(2464,1200,TextureFormat.RGB24,false);
                try{texture.ReadPixels(new Rect(0,0,2464,1200),0,0);texture.Apply();File.WriteAllBytes(System.IO.Path.Combine(root,name+".png"),texture.EncodeToPNG());}
                finally{RenderTexture.active=old;Object.DestroyImmediate(texture);}
            }
            public void Dispose()
            {
                Scope.Dispose();if(Camera)Camera.targetTexture=null;
                if(Canvas)Object.DestroyImmediate(Canvas);if(cameraRoot)Object.DestroyImmediate(cameraRoot);if(eventRoot)Object.DestroyImmediate(eventRoot);
                if(target){target.Release();Object.DestroyImmediate(target);}
            }
        }
    }
}
#endif
