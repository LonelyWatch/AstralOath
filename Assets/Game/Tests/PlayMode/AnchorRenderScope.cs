#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    internal sealed class AnchorRenderScope:IDisposable
    {
        [Serializable] internal sealed class Quad
        {
            public string key,fontGuid;public Vector2[] corners;public Vector2 logicalSize;public Vector3 localScale;
        }
        [Serializable] internal sealed class Frame
        {
            public int width,height;public string state,image;public Rect crop;public float meanPixelDifference;
            public List<Quad> quads=new List<Quad>();
        }
        [Serializable] internal sealed class Proof
        {
            public string phase,prefabGuid,method;public List<Frame> frames=new List<Frame>();
        }

        internal readonly GameObject Root;
        internal readonly Canvas Canvas;
        internal readonly Camera Camera;
        internal readonly RenderTexture Target;
        internal readonly Vector2Int Resolution;
        readonly GameObject cameraRoot;

        internal AnchorRenderScope(Vector2Int resolution)
        {
            Resolution=resolution;Target=RenderTexture.GetTemporary(resolution.x,resolution.y,24,RenderTextureFormat.ARGB32);
            cameraRoot=new GameObject("AnchorCamera",typeof(Camera));Camera=cameraRoot.GetComponent<Camera>();
            Camera.targetTexture=Target;Camera.clearFlags=CameraClearFlags.SolidColor;Camera.backgroundColor=new Color32(10,18,32,255);
            Camera.cullingMask=1<<31;Camera.nearClipPlane=.1f;Camera.farClipPlane=10;Camera.allowHDR=false;Camera.allowMSAA=false;
            Root=new GameObject("AnchorCanvas",typeof(RectTransform),typeof(Canvas));Canvas=Root.GetComponent<Canvas>();
            Canvas.renderMode=RenderMode.ScreenSpaceCamera;Canvas.worldCamera=Camera;Canvas.planeDistance=1;
            // The real GameHome scaler matches height. Its Screen input does not use an offscreen RT,
            // so apply that exact scale explicitly without claiming a complete live page capture.
            Canvas.scaleFactor=resolution.y/1080f;
            UnityEngine.Canvas.ForceUpdateCanvases();
        }

        internal void Layer()
        {
            foreach(var child in Root.GetComponentsInChildren<Transform>(true))child.gameObject.layer=31;
        }

        internal static RectTransform Box(Transform parent,string name,Vector2 size,Vector2 position,
            Vector2? anchor=null,Vector2? pivot=null)
        {
            var rect=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;rect.SetParent(parent,false);
            rect.anchorMin=rect.anchorMax=anchor??Vector2.one*.5f;rect.pivot=pivot??Vector2.one*.5f;
            rect.sizeDelta=size;rect.anchoredPosition=position;return rect;
        }

        internal Vector2[] Corners(RectTransform rect)
        {
            var points=new Vector3[4];rect.GetWorldCorners(points);
            return points.Select(point=>RectTransformUtility.WorldToScreenPoint(Camera,point)).ToArray();
        }

        internal void Add(Frame frame,string key,RectTransform rect)
        {
            frame.quads.Add(new Quad{key=key,fontGuid=string.Empty,corners=Corners(rect),logicalSize=rect.rect.size,localScale=rect.localScale});
        }

        internal void Glyphs(Frame frame,string key,GameText label)
        {
            label.ForceMeshUpdate();
            for(int i=0;i<label.textInfo.characterCount;i++)
            {
                var c=label.textInfo.characterInfo[i];if(!c.isVisible)continue;
                var positions=new[]{c.vertex_BL.position,c.vertex_TL.position,c.vertex_TR.position,c.vertex_BR.position};
                frame.quads.Add(new Quad{key=key+"/Glyph"+i,fontGuid=UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(c.fontAsset)),
                    corners=positions.Select(point=>RectTransformUtility.WorldToScreenPoint(Camera,label.transform.TransformPoint(point))).ToArray()});
            }
        }

        internal Rect Crop(IEnumerable<Vector2[]> quads,int padding=6)
        {
            var points=quads.SelectMany(value=>value).ToArray();
            int x=Mathf.Clamp(Mathf.FloorToInt(points.Min(p=>p.x))-padding,0,Resolution.x-1);
            int y=Mathf.Clamp(Mathf.FloorToInt(points.Min(p=>p.y))-padding,0,Resolution.y-1);
            int right=Mathf.Clamp(Mathf.CeilToInt(points.Max(p=>p.x))+padding,x+1,Resolution.x);
            int top=Mathf.Clamp(Mathf.CeilToInt(points.Max(p=>p.y))+padding,y+1,Resolution.y);
            return new Rect(x,y,right-x,top-y);
        }

        internal void Capture(Frame frame,string output,Frame before)
        {
            Directory.CreateDirectory(output);frame.image=Path.Combine(output,Resolution.x+"x"+Resolution.y+frame.state+".png");
            var previous=RenderTexture.active;var pixels=new Texture2D((int)frame.crop.width,(int)frame.crop.height,TextureFormat.RGB24,false);
            try
            {
                Camera.Render();RenderTexture.active=Target;pixels.ReadPixels(frame.crop,0,0);pixels.Apply();
                File.WriteAllBytes(frame.image,pixels.EncodeToPNG());
                if(before==null)return;
                Assert.That(frame.quads.Count,Is.EqualTo(before.quads.Count),frame.state);
                foreach(var quad in frame.quads)
                {
                    var old=before.quads.Find(q=>q.key==quad.key);Assert.That(old,Is.Not.Null,quad.key);
                    Assert.That(quad.fontGuid??string.Empty,Is.EqualTo(old.fontGuid??string.Empty),quad.key+" font identity");
                    for(int i=0;i<4;i++)Assert.That(Vector2.Distance(quad.corners[i],old.corners[i]),Is.LessThanOrEqualTo(.5f),quad.key);
                }
                var oldPixels=new Texture2D(2,2,TextureFormat.RGB24,false);
                try
                {
                    Assert.That(oldPixels.LoadImage(File.ReadAllBytes(before.image)),Is.True);
                    Assert.That(oldPixels.width,Is.EqualTo(pixels.width));Assert.That(oldPixels.height,Is.EqualTo(pixels.height));
                    var a=oldPixels.GetPixels32();var b=pixels.GetPixels32();double delta=0;
                    for(int i=0;i<a.Length;i++)delta+=Math.Abs(a[i].r-b[i].r)+Math.Abs(a[i].g-b[i].g)+Math.Abs(a[i].b-b[i].b);
                    frame.meanPixelDifference=(float)(delta/(a.Length*3));
                    Assert.That(frame.meanPixelDifference,Is.LessThanOrEqualTo(1.5f),frame.state+" actual rendered pixels");
                }
                finally{Object.DestroyImmediate(oldPixels);}
            }
            finally{RenderTexture.active=previous;Object.DestroyImmediate(pixels);}
        }

        internal static string Folder(string environment,string name)
        {
            string path=Environment.GetEnvironmentVariable(environment);
            return string.IsNullOrWhiteSpace(path)?Path.GetFullPath(Path.Combine(Application.dataPath,"../.artifacts/anchor-review/BadgeBack",name)):path;
        }

        internal static Proof Baseline(string folder,bool converted)
        {
            if(!converted)return null;
            string path=Path.Combine(folder,"Before","Rects.json");
            Assert.That(File.Exists(path),Is.True,"Record the genuine original prefab first; never reconstruct a Before after conversion.");
            return JsonUtility.FromJson<Proof>(File.ReadAllText(path));
        }

        internal static Frame Prior(Proof proof,Vector2Int resolution,string state)
        {
            if(proof==null)return null;
            var frame=proof.frames.Find(f=>f.width==resolution.x&&f.height==resolution.y&&f.state==state);
            Assert.That(frame,Is.Not.Null,"Every state/aspect needs a real original capture.");return frame;
        }

        internal static void Save(string output,Proof proof)
        {Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"Rects.json"),JsonUtility.ToJson(proof,true));}

        public void Dispose()
        {
            if(Root)Object.DestroyImmediate(Root);
            if(cameraRoot){Camera.targetTexture=null;Object.DestroyImmediate(cameraRoot);}
            if(Target)RenderTexture.ReleaseTemporary(Target);
        }
    }
}
#endif
