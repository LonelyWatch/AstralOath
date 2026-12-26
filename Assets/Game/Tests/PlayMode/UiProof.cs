#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    internal static class UiProof
    {
        // 可选实拍。canvas 为 Canvas 根画布，directory 为 string 目录，name 为 string 文件名，
        // width、height 为 int 像素尺寸。返回 void，渲染后恢复相机、分辨率和布局。
        internal static void Save(Canvas canvas, string directory, string name, int width=2464, int height=1200)
        {
            if(string.IsNullOrWhiteSpace(directory))return;
            Directory.CreateDirectory(directory);
            var camera = new GameObject("ProofCamera",typeof(Camera)).GetComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.04f,.07f,.1f,1f);
            var target = RenderTexture.GetTemporary(width,height,24);
            var oldTarget = RenderTexture.active;
            var previousCamera = canvas.worldCamera;
            var mode = canvas.renderMode;
            var scaler = canvas.GetComponent<CanvasScaler>();
            var oldScale = canvas.scaleFactor;
            var previousScaler = scaler && scaler.enabled;
            var distance = canvas.planeDistance;
            Texture2D pixels = null;
            try
            {
                camera.targetTexture = target;
                camera.aspect = (float)width/height;
                if(scaler)scaler.enabled = false;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.planeDistance = 10f;
                canvas.worldCamera = camera;
                canvas.scaleFactor = scaler ? Mathf.Pow(width/scaler.referenceResolution.x,1f-scaler.matchWidthOrHeight)
                    * Mathf.Pow(height/scaler.referenceResolution.y, scaler.matchWidthOrHeight) : oldScale;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                pixels = new Texture2D(width,height,TextureFormat.RGB24,false);
                pixels.ReadPixels(new Rect(0,0,width,height),0,0);
                pixels.Apply(false,false);
                File.WriteAllBytes(Path.Combine(directory,name+".png"),pixels.EncodeToPNG());
            }
            finally
            {
                canvas.worldCamera = previousCamera;
                canvas.renderMode = mode;
                canvas.planeDistance = distance;
                if(scaler)scaler.enabled = previousScaler;
                canvas.scaleFactor = oldScale;
                camera.targetTexture = null;
                RenderTexture.active = oldTarget;
                RenderTexture.ReleaseTemporary(target);
                if(pixels)Object.DestroyImmediate(pixels);
                Object.DestroyImmediate(camera.gameObject);
                Canvas.ForceUpdateCanvases();
            }
        }
    }
}
#endif
