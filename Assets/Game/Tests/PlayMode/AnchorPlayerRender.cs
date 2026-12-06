#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorPlayerRender
    {
        internal const string Source="Assets/Game/Common/Res/Prefab/PlayerAvatar.prefab";
        [Serializable] internal sealed class Consumer {public string key,asset,relativePath,runtimeParentPath,instanceFileID;}
        [Serializable] internal sealed class Check {public string path,mainSha256;}
        [Serializable] internal sealed class Contract {public Consumer[] consumers;public Check[] checks;}
        [Serializable] sealed class OwnerRect
        {
            public int width,height;public string key,asset,path,runtimeParentPath;
            public Vector2 parentSize,avatarSize;public Vector3 avatarScale;public bool sourceInitiallyActive,zeroAxis;
        }
        [Serializable] sealed class Owners {public string phase,method;public List<OwnerRect> rows=new List<OwnerRect>();}
        sealed class Sample {public string Key;public GameObject Root;public BindingMap Map;public PlayerAvatar View;public Vector2 Size;public Sprite Face;public RectTransform Clip;}
        internal static string Folder
        {
            get
            {
                var p=Environment.GetEnvironmentVariable("ASTRAL_PLAYER_AVATAR_QA");
                Assert.That(string.IsNullOrWhiteSpace(p),Is.False,"Use the explicit D-drive evidence folder; never silently capture into the mirror.");
                Assert.That(File.Exists(Path.Combine(p,"Contract.json")),Is.True);return p;
            }
        }

        [UnityTest]
        public IEnumerator AllDirectSourcesKeepRealTwoAxisBoundsMasksAndPixelsBeforeFixedContractFails()
        {
            var contract=JsonUtility.FromJson<Contract>(File.ReadAllText(Path.Combine(Folder,"Contract.json")));
            Assert.That(contract.consumers.Length,Is.EqualTo(21));
            var original=AssetDatabase.LoadAssetAtPath<GameObject>(Source);Assert.That(original,Is.Not.Null);
            bool converted=original.transform.Find("AvatarArtwork");bool allFixed=true;
            if(!converted)
                foreach(var check in contract.checks)
                {
                    using(var hash=SHA256.Create())
                    {
                        var bytes=File.ReadAllBytes(Path.GetFullPath(Path.Combine(Application.dataPath,"..",check.path)));
                        Assert.That(BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-",string.Empty).ToLowerInvariant(),Is.EqualTo(check.mainSha256),
                            "Before closure baseline drift, including inherited consumers: "+check.path);
                    }
                }
            string beforeFile=Path.Combine(Folder,"Before","Rects.json");
            var baseline=File.Exists(beforeFile)?JsonUtility.FromJson<AnchorRenderScope.Proof>(File.ReadAllText(beforeFile)):null;
            if(converted)Assert.That(baseline,Is.Not.Null,"Capture real Before with the unchanged source before accepting the new design group.");
            string phase=converted?"After":baseline==null?"Before":"BeforeRepeat";
            string output=Path.Combine(Folder,phase);
            var proof=new AnchorRenderScope.Proof{phase=phase,prefabGuid=AssetDatabase.AssetPathToGUID(Source),method="Real21 serialized direct avatars, actual source RectTransform ancestor chains and layout/fitter axes. Directory/member/chat rows are attached to their real serialized ScrollRect content. Only resolved avatar sizes are relocated to a diagnostic board; no whole page/retail claim. Non-square and zero-axis source results are retained, not guessed from1920 or parent0."};
            var owners=new Owners{phase=phase,method=proof.method};
            var face=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Arena/Res/Textures/LobbyControls/C1001AvatarRoom.png");
            var badge=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Common/Res/Textures/CmIconEtcleader.png");
            // Resolve the current source asset identity if its project-safe filename differs.
            if(!badge)badge=original.GetComponent<BindingMap>().Require<Image>("owner").sprite;
            Assert.That(face,Is.Not.Null);Assert.That(badge,Is.Not.Null);
            foreach(var resolution in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1024),new Vector2Int(2464,1080)})
            using(var scope=new AnchorRenderScope(resolution))
            {
                var sources=new Dictionary<string,GameObject>();var samples=new List<Sample>();
                var board=AnchorRenderScope.Box(scope.Root.transform,"ContactBoard",new Vector2(1850,990),Vector2.zero);
                float fit=Mathf.Min(1,((RectTransform)scope.Root.transform).rect.width/1850f,((RectTransform)scope.Root.transform).rect.height/990f);
                board.localScale=new Vector3(fit,fit,1); // Presentation-only fit; actual owner sizes are measured separately below.
                var back=board.gameObject.AddComponent<Image>();back.color=Color.clear;back.raycastTarget=true;back.canvasRenderer.cullTransparentMesh=false;
                var raycaster=scope.Root.AddComponent<GraphicRaycaster>();
                var eventRoot=new GameObject("PlayerEvents",typeof(EventSystem));eventRoot.transform.SetParent(scope.Root.transform,false);
                var events=eventRoot.GetComponent<EventSystem>();
                var sourceList=new[]{new Consumer{key="Base",asset=Source,relativePath=string.Empty,runtimeParentPath=string.Empty}}.Concat(contract.consumers).ToArray();
                foreach(var c in sourceList)
                {
                    if(!sources.TryGetValue(c.asset,out var host)){host=AssetDatabase.LoadAssetAtPath<GameObject>(c.asset);Assert.That(host,Is.Not.Null,c.asset);sources.Add(c.asset,host);}
                    var source=string.IsNullOrEmpty(c.relativePath)?host.transform:host.transform.Find(c.relativePath);
                    Assert.That(source,Is.Not.Null,c.asset+"/"+c.relativePath);
                    var cache=new Dictionary<Transform,RectTransform>();
                    string runtimeParentPath=c.runtimeParentPath;
                    RectTransform parent;
                    GridLayoutGroup liveBagGrid=null;
                    if(source==host.transform)parent=scope.Root.transform as RectTransform;
                    else if(c.relativePath.Contains("Bag/GrowthInventory/EquipmentItemCard/"))
                    {
                        // PaintGrowthBag clones the real equipment tile into bagGrowth.grid,
                        // then FitGrowthGrids calculates its8-column cell from the actual viewport.
                        var sourceGrid=host.GetComponent<BindingMap>().Require<BindingMap>("bagGrowth").Require<GridLayoutGroup>("grid");
                        var grid=CloneChain(sourceGrid.transform,scope.Root.transform,cache);liveBagGrid=grid.GetComponent<GridLayoutGroup>();
                        var cardSource=(RectTransform)source.parent.parent;
                        var card=(RectTransform)new GameObject(cardSource.name,typeof(RectTransform)).transform;card.SetParent(grid,false);
                        CopyRect(cardSource,card);CopyDrivers(cardSource.gameObject,card.gameObject);
                        parent=(RectTransform)new GameObject(source.parent.name,typeof(RectTransform)).transform;parent.SetParent(card,false);
                        CopyRect((RectTransform)source.parent,parent);CopyDrivers(source.parent.gameObject,parent.gameObject);
                    }
                    else if(!string.IsNullOrEmpty(c.runtimeParentPath))
                    {
                        // ArenaRoom.Messages owns a nested room-chat content layer; the old
                        // contract path omitted that layer. Resolve the real production binding.
                        var liveParent=c.relativePath.StartsWith("ArenaChat/ChatMessageTemplate/",StringComparison.Ordinal)
                            ?host.GetComponent<BindingMap>().Require<ScrollRect>("messages").content:host.transform.Find(c.runtimeParentPath);
                        Assert.That(liveParent,Is.Not.Null,c.runtimeParentPath);runtimeParentPath=PathWithin(host.transform,liveParent);
                        parent=CloneChain(liveParent,scope.Root.transform,cache);
                        var row=(RectTransform)new GameObject(source.parent.name,typeof(RectTransform)).transform;row.SetParent(parent,false);
                        CopyRect((RectTransform)source.parent,row);CopyDrivers(source.parent.gameObject,row.gameObject);parent=row;
                    }
                    else parent=CloneChain(source.parent,scope.Root.transform,cache);
                    var root=Object.Instantiate(source.gameObject,parent,false);root.SetActive(true);
                    foreach(var rt in cache.Values)rt.gameObject.SetActive(true);
                    Canvas.ForceUpdateCanvases();
                    if(liveBagGrid)
                    {
                        var binder=(HeroInventoryBinder)FormatterServices.GetUninitializedObject(typeof(HeroInventoryBinder));
                        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
                        var liveMap=scope.Root.GetComponent<BindingMap>()??scope.Root.AddComponent<BindingMap>();
                        typeof(HeroInventoryBinder).GetField("growthBag",flags).SetValue(binder,liveMap);
                        typeof(HeroInventoryBinder).GetField("bagGrid",flags).SetValue(binder,liveBagGrid);
                        Assert.That(((RectTransform)liveBagGrid.transform.parent).rect.width,Is.GreaterThan(0),"FitGrowthGrids needs its actual nonzero viewport, never a guessed parent size.");
                        typeof(HeroInventoryBinder).GetMethod("FitGrowthGrids",flags).Invoke(binder,null);
                    }
                    foreach(var top in cache.Where(x=>x.Key.parent==null).Select(x=>x.Value))LayoutRebuilder.ForceRebuildLayoutImmediate(top);
                    if(parent)LayoutRebuilder.ForceRebuildLayoutImmediate(parent);Canvas.ForceUpdateCanvases();
                    yield return null;Canvas.ForceUpdateCanvases();
                    var rect=(RectTransform)root.transform;var size=rect.rect.size;
                    owners.rows.Add(new OwnerRect{width=resolution.x,height=resolution.y,key=c.key,asset=c.asset,path=c.relativePath,runtimeParentPath=runtimeParentPath,
                        parentSize=parent.rect.size,avatarSize=size,avatarScale=rect.localScale,sourceInitiallyActive=source.gameObject.activeSelf,zeroAxis=size.x<=.001f||size.y<=.001f});
                    Assert.That(size.x,Is.GreaterThanOrEqualTo(0),c.key);Assert.That(size.y,Is.GreaterThanOrEqualTo(0),c.key);
                    int index=samples.Count;rect.SetParent(board,false);rect.anchorMin=rect.anchorMax=Vector2.one*.5f;rect.sizeDelta=size;
                    rect.anchoredPosition=new Vector2((index%6-2.5f)*285,(1.5f-index/6)*220);
                    var map=root.GetComponent<BindingMap>();Assert.That(map,Is.Not.Null,c.key);
                    var clip=AnchorRenderScope.Box(board,"ClipSlot"+index,new Vector2(Mathf.Max(8,size.x),Mathf.Max(16,size.y*.60f)),rect.anchoredPosition);
                    clip.gameObject.AddComponent<RectMask2D>();clip.gameObject.SetActive(false);
                    samples.Add(new Sample{Key=c.key,Root=root,Map=map,View=PlayerAvatar.FromInstance(root),Size=size,Face=map.Require<Image>("portrait").sprite??face,Clip=clip});
                }
                scope.Layer();Canvas.ForceUpdateCanvases();yield return null;
                string[] states={"Portrait","OwnerBadge","Clear","HiddenResize","Clipped","Reset"};
                for(int state=0;state<states.Length;state++)
                {
                    foreach(var s in samples)
                    {
                        var root=(RectTransform)s.Root.transform;
                        if(s.Clip.gameObject.activeSelf){root.SetParent(board,false);root.anchoredPosition=s.Clip.anchoredPosition;s.Clip.gameObject.SetActive(false);}
                        if(state==3)s.Root.SetActive(false);
                        root.sizeDelta=state==3?Vector2.Scale(s.Size,new Vector2(.73f,1.21f)):s.Size;
                        if(state==2)s.View.Set(null);
                        else s.View.Set(s.Face,owner:state==1||state==3,badge:state==1?badge:null);
                        s.Root.SetActive(true);
                        if(state==4){s.Clip.gameObject.SetActive(true);root.SetParent(s.Clip,false);root.anchoredPosition=new Vector2(0,20);}
                        allFixed&=FixedInside(s.Map);
                    }
                    Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
                    var frame=new AnchorRenderScope.Frame{width=resolution.x,height=resolution.y,state=states[state]};proof.frames.Add(frame);
                    foreach(var s in samples)
                    {
                        var root=(RectTransform)s.Root.transform;scope.Add(frame,s.Key+"/Root",root);
                        foreach(var image in s.Root.GetComponentsInChildren<Image>(true))scope.Add(frame,s.Key+"/"+image.name,image.rectTransform);
                        Assert.That(s.Root.GetComponentsInChildren<Image>(true).All(i=>!i.raycastTarget),Is.True,s.Key+" cannot intercept the owning card/list button.");
                        if(converted)
                        {
                            var group=(RectTransform)s.Root.transform.Find("AvatarArtwork");Assert.That(group,Is.Not.Null);
                            float height=root.rect.height;
                            Assert.That(group.rect.height,Is.EqualTo(126).Within(.001f));
                            Assert.That(group.localScale.x,Is.EqualTo(group.localScale.y).Within(.00001f),s.Key+" preserveAspect sprites must not inherit a nonuniform scale");
                            Assert.That(group.localScale.y,Is.EqualTo(height/126).Within(.00001f),s.Key+" actual height");
                            if(height>.001f)Assert.That(group.rect.width,Is.EqualTo(root.rect.width/height*126).Within(.001f),s.Key+" actual width is represented by local bounds, preserving Image.preserveAspect");
                        }
                    }
                    // Actual UI images must remain click-through, including owner and badge visibility.
                    var hits=new List<RaycastResult>();raycaster.Raycast(new PointerEventData(events){position=scope.Corners(board).Aggregate(Vector2.zero,(a,b)=>a+b)/4},hits);
                    Assert.That(hits.Any(h=>h.gameObject==board.gameObject),Is.True,"The actual GraphicRaycaster must still reach the owning fixture surface.");
                    var prior=baseline==null?null:AnchorRenderScope.Prior(baseline,resolution,frame.state);
                    frame.crop=prior?.crop??scope.Crop(frame.quads.Select(q=>q.corners));scope.Capture(frame,output,prior);
                    AssertNonempty(frame.image);
                }
                AnchorRenderScope.Save(output,proof);File.WriteAllText(Path.Combine(output,"OwnerRects.json"),JsonUtility.ToJson(owners,true));
            }
            // Deliberately last: the genuine old images and real owner-layout measurements must exist even on RED.
            Assert.That(allFixed,Is.True,"PlayerAvatar internals and four consumer style owners (8 rectangles) need fixed reference units;63 outer slots remain a separate owner queue.");
        }

        static string PathWithin(Transform root,Transform item)
        {
            var names=new List<string>();while(item&&item!=root){names.Add(item.name);item=item.parent;}
            Assert.That(item,Is.SameAs(root),"The real scroll content must belong to this source host.");names.Reverse();return string.Join("/",names);
        }
        static RectTransform CloneChain(Transform source,Transform canvas,Dictionary<Transform,RectTransform> cache)
        {
            if(cache.TryGetValue(source,out var existing))return existing;
            var parent=source.parent?CloneChain(source.parent,canvas,cache):(RectTransform)canvas;
            var clone=(RectTransform)new GameObject(source.name,typeof(RectTransform)).transform;clone.SetParent(parent,false);
            Assert.That(source is RectTransform,Is.True,source.name+" actual UI ancestor");CopyRect((RectTransform)source,clone);CopyDrivers(source.gameObject,clone.gameObject);cache.Add(source,clone);return clone;
        }
        internal static void CopyRect(RectTransform a,RectTransform b)
        {b.anchorMin=a.anchorMin;b.anchorMax=a.anchorMax;b.pivot=a.pivot;b.sizeDelta=a.sizeDelta;b.anchoredPosition=a.anchoredPosition;b.localScale=a.localScale;b.localRotation=a.localRotation;}
        static void CopyDrivers(GameObject source,GameObject target)
        {
            foreach(var component in source.GetComponents<Behaviour>())
            {
                if(!(component is LayoutGroup)&&!(component is ContentSizeFitter)&&!(component is AspectRatioFitter)&&!(component is LayoutElement))continue;
                var clone=(Behaviour)target.AddComponent(component.GetType());EditorUtility.CopySerialized(component,clone);clone.enabled=component.enabled;
            }
        }
        internal static bool FixedInside(BindingMap map)
        {
            var group=map.transform.Find("AvatarArtwork");if(!group)return false;
            return group.GetComponentsInChildren<Image>(true).All(image=>
                image.rectTransform.anchorMin==Vector2.one*.5f&&image.rectTransform.anchorMax==Vector2.one*.5f||
                image.rectTransform.anchorMin==Vector2.zero&&image.rectTransform.anchorMax==Vector2.one&&image.rectTransform.sizeDelta.sqrMagnitude<.0001f);
        }
        static void AssertNonempty(string path)
        {
            var pixels=new Texture2D(2,2,TextureFormat.RGB24,false);
            try{Assert.That(pixels.LoadImage(File.ReadAllBytes(path)),Is.True);Assert.That(pixels.GetPixels32().Count(p=>Math.Abs(p.r-10)+Math.Abs(p.g-18)+Math.Abs(p.b-32)>20),Is.GreaterThan(100),"A real avatar/mask/frame render is required; an empty camera background is not Before evidence.");}
            finally{Object.DestroyImmediate(pixels);}
        }
    }
}
#endif
