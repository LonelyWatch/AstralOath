#if UNITY_EDITOR
using System.Collections;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class MenuShadeTests
    {
        const string Menu="Assets/Game/Modules/Dungeons/Res/Prefab/DungeonMenu.prefab";
        const string Grow="Assets/Game/Common/Res/Textures/Hud/Grow.png";

        static Image OriginalShade()
        {
            var prefab=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>(Menu);
            Assert.That(prefab,Is.Not.Null);
            var stages=prefab.GetComponent<BindingMap>().Require<GameObject>("stagePanel");
            return stages.transform.Find("Overview/TextShade").GetComponent<Image>();
        }

        [Test]
        public void LeftTitleUsesItsActualOriginalFeatherAndOpacity()
        {
            var shade=OriginalShade();
            Assert.That(AssetDatabase.GetAssetPath(shade.sprite),Is.EqualTo(Grow),"dungeon.csb LEFT/n_title/grow uses _grow.png; the rotated opaque ramp belongs to a different source node.");
            Assert.That((Color32)shade.color,Is.EqualTo(new Color32(255,255,255,178)));
            var rect=shade.rectTransform;
            Assert.That(rect.anchorMin,Is.EqualTo(Vector2.one*.5f));
            Assert.That(rect.anchorMax,Is.EqualTo(Vector2.one*.5f));
            Assert.That(rect.anchoredPosition.x,Is.EqualTo(-335.5f).Within(.001f));
            Assert.That(rect.anchoredPosition.y,Is.EqualTo(264).Within(.001f));
            Assert.That(rect.sizeDelta.x,Is.EqualTo(164*3.11f*1.5f).Within(.001f));
            Assert.That(rect.sizeDelta.y,Is.EqualTo(167*2.59f*1.5f).Within(.001f));
        }

        [UnityTest]
        public IEnumerator ActualTitleShadeCannotPunchOpaqueBlackHolesOverWhite()
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)Assert.Ignore("Actual GPU readback required.");
            const int width=164,height=167;
            var root=new GameObject("MenuShadeProbe",typeof(RectTransform),typeof(Canvas));
            var cameraObject=new GameObject("ShadeProbeCamera",typeof(Camera));
            var target=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=1};
            Texture2D pixels=null;var prior=RenderTexture.active;
            try
            {
                root.layer=31;((RectTransform)root.transform).sizeDelta=new Vector2(width,height);
                var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;
                var image=Object.Instantiate(OriginalShade(),root.transform,false);image.gameObject.SetActive(true);image.gameObject.layer=31;
                var rect=image.rectTransform;rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.one*.5f;
                rect.anchoredPosition=Vector2.zero;rect.sizeDelta=new Vector2(width,height);rect.localScale=Vector3.one;
                var camera=cameraObject.GetComponent<Camera>();camera.enabled=false;camera.orthographic=true;
                camera.orthographicSize=height*.5f;camera.aspect=width/(float)height;camera.transform.position=new Vector3(0,0,-10);
                camera.nearClipPlane=.1f;camera.farClipPlane=20;camera.clearFlags=CameraClearFlags.SolidColor;
                camera.backgroundColor=Color.white;camera.cullingMask=1<<31;camera.targetTexture=target;
                yield return null;Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;
                pixels=new Texture2D(width,height,TextureFormat.RGBA32,false);pixels.ReadPixels(new Rect(0,0,width,height),0,0);pixels.Apply();
                int minimum=255;foreach(var pixel in pixels.GetPixels32())minimum=Mathf.Min(minimum,pixel.r,pixel.g,pixel.b);
                // Original black _grow with opacity178 over white yields gamma77.
                // This compares actual authored Image+material pixels, not a shader-property mirror.
                Assert.That(minimum,Is.InRange(75,79),"The original title feather retains77/255 of white even at its fully covered center; black0 is an opaque input, not a soft feather.");
            }
            finally
            {
                RenderTexture.active=prior;
                foreach(var value in new Object[]{root,cameraObject,pixels,target})if(value)Object.DestroyImmediate(value);
            }
        }
    }
}
#endif
