#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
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
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorRosterGrid
    {
        const string CardPath="Assets/Game/Common/Res/Prefab/HeroRosterCard.prefab";
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        [Serializable] sealed class CardRect
        {
            public Vector2 anchorMin,anchorMax,size;public Vector3 scale;public Vector2[] corners;
        }
        [Serializable] sealed class Frame
        {
            public int width,height;public float canvasScale,compositionScale,columnPitch,rowPitch,visiblePlateWidth,visiblePlateHeight;
            public Vector2 contentSize;public string image;public List<CardRect> cards=new List<CardRect>();
        }
        [Serializable] sealed class Receipt
        {
            public string phase;
            public string method="Actual HeroInventoryBinder.ShowCards with a minimal view map and the real shared card. Match-height Canvas plus the current HeroInventory composition fit; no HomeHeroArt/Battle dependency catalog is loaded. This fixture is not a full live HeroInventory page screenshot.";
            public List<Frame> frames=new List<Frame>();
        }
        sealed class Texts:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";
            public event Action TextChanged { add{} remove{} }
            public void SelectText(string locale){} public void SelectVoice(string locale){}
            public string Resolve(string key)=>key;
        }

        [UnityTest]
        public IEnumerator ExpandedCardsUseUniformDesignGeometryAndTheMeasuredGridPitchAtFourRatios()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(CardPath);
            Assert.That(prefab,Is.Not.Null);
            string folder=Environment.GetEnvironmentVariable("ASTRAL_ROSTER_GRID_QA");
            if(string.IsNullOrWhiteSpace(folder))folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/anchor-review/GridRender"));
            var source=prefab.GetComponent<BindingMap>().Require<Image>("role").rectTransform;
            bool converted=source.anchorMin==Vector2.one*.5f&&source.anchorMax==Vector2.one*.5f;
            string output=Path.Combine(folder,converted?"After":"Before");Directory.CreateDirectory(output);
            var receipt=new Receipt{phase=converted?"AfterUniformDesign":"BeforeStretchedRoot"};
            bool fixedRoots=true,uniform=true,standardAnchors=true,tailContained=true,previousRowRetained=true;Frame reference=null;
            try
            {
                foreach(var resolution in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1024)})
                {
                    GameObject canvasObject=null,cameraObject=null;HomeHeroArt art=null;RenderTexture target=null;
                    try
                    {
                        target=RenderTexture.GetTemporary(resolution.x,resolution.y,24,RenderTextureFormat.ARGB32);
                        cameraObject=new GameObject("GridCamera",typeof(Camera));var camera=cameraObject.GetComponent<Camera>();
                        camera.targetTexture=target;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color32(10,18,32,255);
                        camera.cullingMask=1<<31;camera.nearClipPlane=.1f;camera.farClipPlane=10;
                        canvasObject=new GameObject("GridCanvas",typeof(RectTransform),typeof(Canvas),typeof(BindingMap));
                        var canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
                        canvas.scaleFactor=resolution.y/1080f;Canvas.ForceUpdateCanvases();
                        var logical=new Vector2(resolution.x/canvas.scaleFactor,1080);
                        float fit=Mathf.Min(1,logical.x/1728f);
                        var composition=Rect(canvasObject.transform,"Composition",new Vector2(Mathf.Min(logical.x/fit,2430),1080));
                        composition.localScale=new Vector3(fit,fit,1);
                        var sidebar=Rect(composition,"Sidebar",Vector2.zero);sidebar.anchorMin=new Vector2(.012f,0);sidebar.anchorMax=new Vector2(.820f,.810f);
                        var scroll=sidebar.gameObject.AddComponent<ScrollRect>();scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;
                        var viewport=Rect(sidebar,"Viewport",Vector2.zero);Fill(viewport);viewport.gameObject.AddComponent<RectMask2D>();scroll.viewport=viewport;
                        var content=Rect(viewport,"Content",new Vector2(0,1000));content.anchorMin=new Vector2(0,1);content.anchorMax=Vector2.one;content.pivot=new Vector2(.5f,1);scroll.content=content;
                        var template=Object.Instantiate(prefab,canvasObject.transform,false);template.SetActive(false);
                        var map=canvasObject.GetComponent<BindingMap>();Map(map,("rosterRow",template),("rosterScroll",scroll));
                        // The view's complete Validate requires unrelated equipment/growth panels. Set only
                        // its two accessors used by ShowCards; production card creation/placement/display run below.
                        var view=new HeroInventory();typeof(UIBaseView).GetProperty("Root",Members).SetValue(view,canvasObject);
                        typeof(UIBaseView).GetProperty("Bindings",Members).SetValue(view,map);
                        art=ScriptableObject.CreateInstance<HomeHeroArt>();
                        art.heroes=new[]{new HomeHeroArt.Hero{id="c1001",name="拉斯",
                            role=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Draft/Filters/IconMenuWarrior.png"),
                            cardElement=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Arena/Res/Textures/Tower/GameHudBarFire.png")}};
                        art.star=prefab.GetComponent<BindingMap>().Require<Image>("baseStar").sprite;
                        art.awakenedStar=prefab.GetComponent<BindingMap>().Require<Image>("awakenedStar").sprite;
                        var imageScope=global::AstralOath.Editor.TestCharacterArt.Scope(view.Root);
                        var imageArt=global::AstralOath.Editor.TestCharacterArt.Open(imageScope);
                        var binder=new HeroInventoryBinder(view, art, imageArt,new Texts(),_=>Task.FromResult(new HeroInventorySnapshot()),()=>Task.CompletedTask);
                        typeof(HeroInventoryBinder).GetField("images",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(binder,new HeroArtImages(imageArt,imageScope));
                        Set(binder,"roster",true);Set(binder,"expanded",true);typeof(HeroInventoryBinder).GetProperty("Scroll",Members).SetValue(binder,scroll);
                        Set(binder,"visible",Enumerable.Range(0,12).Select(index=>new HeroInventoryItem{instanceId="GridHero"+index,templateId="c1001",level=60,stars=6,awakenings=6}).ToArray());
                        Canvas.ForceUpdateCanvases();Invoke(binder,"ShowCards");
                        foreach(var child in canvasObject.GetComponentsInChildren<Transform>(true))child.gameObject.layer=31;
                        scroll.enabled=false;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
                        var roots=content.Cast<Transform>().Where(child=>child.gameObject.activeSelf).Select(child=>(RectTransform)child).ToArray();
                        Assert.That(roots.Length,Is.GreaterThanOrEqualTo(8));
                        var row=new Frame{width=resolution.x,height=resolution.y,canvasScale=canvas.scaleFactor,compositionScale=fit,contentSize=content.rect.size,
                            image=Path.Combine(output,resolution.x+"x"+resolution.y+"Grid.png")};receipt.frames.Add(row);
                        foreach(var root in roots)
                        {
                            fixedRoots&=Vector2.Distance(root.rect.size,FocusedRosterScroll.CardSize)<.01f;
                            uniform&=Mathf.Abs(root.localScale.x-root.localScale.y)<.00001f;
                            standardAnchors&=root.anchorMin==new Vector2(.5f,1)&&root.anchorMax==root.anchorMin;
                            var shadow=root.GetComponent<GameButton>().targetGraphic.GetComponent<Shadow>();
                            float outset=shadow&&shadow.enabled?Mathf.Max(0,-shadow.effectDistance.y):0;
                            tailContained&=-root.anchoredPosition.y+(root.rect.height+outset)*root.localScale.y<=content.rect.height+.01f;
                            row.cards.Add(new CardRect{anchorMin=root.anchorMin,anchorMax=root.anchorMax,size=root.rect.size,scale=root.localScale,corners=Corners(root,camera)});
                        }
                        row.columnPitch=Vector2.Distance(row.cards[0].corners[1],row.cards[1].corners[1]);
                        row.rowPitch=Vector2.Distance(row.cards[0].corners[1],row.cards[4].corners[1]);
                        row.visiblePlateWidth=Vector2.Distance(row.cards[0].corners[1],row.cards[0].corners[2])*(325f/361);
                        row.visiblePlateHeight=Vector2.Distance(row.cards[0].corners[0],row.cards[0].corners[1])*(89f/112);
                        Capture(camera,target,row.image);if(resolution.x==2464)reference=row;
                        // Repaint at a nonzero virtual scroll position to exercise pooled rows as well.
                        float rowHeight=(float)typeof(HeroInventoryBinder).GetProperty("GridRowHeight",Members).GetValue(binder);
                        content.anchoredPosition=new Vector2(0,rowHeight+1);Invoke(binder,"ShowCards");
                        previousRowRetained&=roots.Any(root=>root.gameObject.activeSelf&&root.name==NodeLabel.Format("GridHero0"));
                        foreach(var root in roots.Where(value=>value.gameObject.activeSelf))
                        {fixedRoots&=Vector2.Distance(root.rect.size,FocusedRosterScroll.CardSize)<.01f;uniform&=Mathf.Abs(root.localScale.x-root.localScale.y)<.00001f;}
                    }
                    finally
                    {
                        if(canvasObject)Object.DestroyImmediate(canvasObject);if(art)Object.DestroyImmediate(art);
                        if(cameraObject){cameraObject.GetComponent<Camera>().targetTexture=null;Object.DestroyImmediate(cameraObject);}
                        if(target)RenderTexture.ReleaseTemporary(target);
                    }
                }
            }
            finally{File.WriteAllText(Path.Combine(output,"Rects.json"),JsonUtility.ToJson(receipt,true));}
            Assert.That(fixedRoots,Is.True,"Actual expanded ShowCards must retain the shared 361x112 design rectangle.");
            Assert.That(uniform,Is.True,"The card and its text, portrait and stars must share one uniform outer scale.");
            Assert.That(standardAnchors,Is.True,"Four columns are positions in a declared design group, not four fractional anchor rectangles.");
            Assert.That(tailContained,Is.True,"Content extent includes the last card's transparent edge and shadow tail, beyond row pitch when needed.");
            Assert.That(previousRowRetained,Is.True,"The preceding row must remain pooled while its transparent edge and shadow can still cross the viewport boundary.");
            Assert.That(reference.visiblePlateWidth,Is.EqualTo(483).Within(3));Assert.That(reference.visiblePlateHeight,Is.EqualTo(133.5f).Within(2));
            Assert.That(reference.columnPitch,Is.EqualTo(500.5f).Within(3));Assert.That(reference.rowPitch,Is.EqualTo(158.5f).Within(2));
        }

        static void Set(object target,string name,object value)=>target.GetType().GetField(name,Members).SetValue(target,value);
        static void Invoke(object target,string name)=>target.GetType().GetMethod(name,Members).Invoke(target,null);
        static void Map(BindingMap map,params (string, Object)[] rows)
        {
            var serialized=new SerializedObject(map);var entries=serialized.FindProperty("entries");entries.arraySize=rows.Length;
            for(int i=0;i<rows.Length;i++){var entry=entries.GetArrayElementAtIndex(i);entry.FindPropertyRelative("key").stringValue=rows[i].Item1;entry.FindPropertyRelative("component").objectReferenceValue=rows[i].Item2;}
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
        static RectTransform Rect(Transform parent,string name,Vector2 size)
        {var rect=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;rect.SetParent(parent,false);rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;rect.sizeDelta=size;return rect;}
        static void Fill(RectTransform rect){rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;}
        static Vector2[] Corners(RectTransform rect,Camera camera)
        {var points=new Vector3[4];rect.GetWorldCorners(points);return points.Select(point=>RectTransformUtility.WorldToScreenPoint(camera,point)).ToArray();}
        static void Capture(Camera camera,RenderTexture target,string path)
        {
            var previous=RenderTexture.active;var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            try{camera.Render();RenderTexture.active=target;pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0);pixels.Apply();File.WriteAllBytes(path,pixels.EncodeToPNG());}
            finally{RenderTexture.active=previous;Object.DestroyImmediate(pixels);}
        }
    }
}
#endif
