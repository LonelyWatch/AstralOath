#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading;
using AstralOath.Client.ChannelChat;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;
using AssetDatabase=global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class CommerceCapture
    {
        sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";public event Action TextChanged{add{}remove{}}
            public string Resolve(string key)=>key switch{"common.quantity.minimum"=>"最少","common.quantity.minus"=>"-1","common.quantity.plus"=>"+1","common.quantity.maximum"=>"最多","common.quantity.count"=>"{0}/{1}",_=>key};
            public void SelectText(string value){}public void SelectVoice(string value){}
        }
        [UnityTest] public IEnumerator QuantityAndNoticeRenderAndRelease()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_COMMERCE_CAPTURE");if(string.IsNullOrEmpty(folder))Assert.Ignore("Explicit screenshot output required.");Directory.CreateDirectory(folder);
            var canvasObject=new GameObject("CommerceCanvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));var canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.planeDistance=1;
            var scale=canvasObject.GetComponent<CanvasScaler>();scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scale.referenceResolution=new Vector2(1920,1080);scale.matchWidthOrHeight=1;
            var cameraObject=new GameObject("CommerceCamera",typeof(Camera));var camera=cameraObject.GetComponent<Camera>();camera.enabled=false;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color32(8,15,25,255);camera.cullingMask=1<<30;
            var target=RenderTexture.GetTemporary(2464,1200,24);camera.targetTexture=target;canvas.worldCamera=camera;var life=new BindingScope(default);
            try
            {
                var quantity=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/QuantitySelect.prefab"),canvasObject.transform,false);Assert.That(quantity,Is.Not.Null);
                var quantityView=new QuantitySelect(quantity.GetComponent<BindingMap>());var binder=new QuantitySelectBinder(quantityView,new Labels(),life,_=>{});binder.SetRange(1,88,1);
                Layers(canvasObject.transform);yield return null;Canvas.ForceUpdateCanvases();Capture("QuantityOne");
                quantity.GetComponent<BindingMap>().Require<GameButton>("maximum").onClick.Invoke();Assert.That(binder.Value,Is.EqualTo(88));yield return null;Capture("QuantityMax");quantity.SetActive(false);

                // The reference has a 1200px viewport; pin the offscreen scale independently of the Editor Game view.
                scale.enabled=false;canvas.scaleFactor=target.height/1080f;
                var entry=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/ChannelChat/Res/Prefab/ChatEntry.prefab"),canvasObject.transform,false);Assert.That(entry,Is.Not.Null);
                var entryRect=(RectTransform)entry.transform;entryRect.anchorMin=entryRect.anchorMax=entryRect.pivot=Vector2.one;entryRect.sizeDelta=new Vector2(88.5f,99);entryRect.anchoredPosition=new Vector2(-44,-6);
                var button=entry.GetComponent<BindingMap>().Require<GameButton>("button");
                var root=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/ChannelChat/Res/Prefab/ChatNotice.prefab"),button.transform,false);Assert.That(root,Is.Not.Null);
                // Position the fixture at the same visible icon edge used by the login notice host.
                ((RectTransform)root.transform).anchoredPosition=new Vector2(0,entryRect.rect.height*15f/66f);
                var view=new ChatNotice();typeof(UIBaseView).GetMethod("Attach",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,new object[]{root});var notice=new ChatNoticeBinder(view,life);Layers(canvasObject.transform);
                var show=notice.ShowAsync("堂吉柯德777","吓哭了");yield return null;Capture("NoticeEnter");double until=Time.unscaledTimeAsDouble+.25;while(Time.unscaledTimeAsDouble<until)yield return null;
                Assert.That(view.Group.alpha,Is.EqualTo(1).Within(.001));Assert.That(view.Group.blocksRaycasts,Is.False);Capture("NoticeShown");
                var replacement=notice.ShowAsync("reince","给你了");until=Time.unscaledTimeAsDouble+.25;while(Time.unscaledTimeAsDouble<until)yield return null;Capture("NoticeReplace");
                until=Time.unscaledTimeAsDouble+3.5;while(!replacement.IsCompleted&&Time.unscaledTimeAsDouble<until)yield return null;Assert.That(replacement.IsCompleted,Is.True);Assert.That(view.Group.alpha,Is.Zero);Capture("NoticeHidden");
                _=notice.ShowAsync("木瓜有点甜","[表情]","c5128_yawn_001");yield return null;
                Assert.That(SourceAssetKey.Of(view.Sticker.sprite),Is.EqualTo("c5128_yawn_001"));Capture("NoticeSticker");
                _=notice.ShowAsync("reince","给你了");yield return null;
                Assert.That(view.Sticker.gameObject.activeSelf,Is.False);Capture("NoticeStickerToText");
                string framesFolder=Environment.GetEnvironmentVariable("ASTRAL_CHAT_FRAMES");
                if(!string.IsNullOrEmpty(framesFolder))
                {
                    yield return ChatFrames(framesFolder,notice,view,entryRect,false);
                    yield return ChatFrames(Path.Combine(framesFolder,"Sticker"),notice,view,entryRect,true);
                }
                var pending=notice.ShowAsync("<b>Plain</b>","<color=red>Plain</color>");life.Dispose();yield return null;Assert.That(pending.IsCompleted,Is.True);Assert.That(view.Sender.richText,Is.False);Assert.That(view.Group.alpha,Is.Zero);
                File.WriteAllText(Path.Combine(folder,"Capture.json"),"{\"renderer\":\"Unity camera\",\"width\":2464,\"height\":1200,\"scopeDisposed\":true,\"quantityMaximum\":88,\"noticePassThrough\":true}");
            }
            finally{life.Dispose();camera.targetTexture=null;RenderTexture.ReleaseTemporary(target);Object.DestroyImmediate(canvasObject);Object.DestroyImmediate(cameraObject);}
            void Layers(Transform node){node.gameObject.layer=30;foreach(Transform child in node)Layers(child);}
            IEnumerator ChatFrames(string output,ChatNoticeBinder notice,ChatNotice view,RectTransform entry,bool sticker)
            {
                output=Path.GetFullPath(output);
                Assert.That(output.StartsWith("D:\\",StringComparison.OrdinalIgnoreCase),Is.True,"Chat frame evidence must use a fresh D-drive directory.");
                Assert.That(!Directory.Exists(output)||Directory.GetFileSystemEntries(output).Length==0,Is.True,"Preserve previous chat frame evidence; use a fresh directory.");
                Directory.CreateDirectory(output);
                // Fixed bottom-left pixel ROI of the actual 2464x1200 camera, including the entry and full bubble.
                var roi=new Rect(1728,840,736,360);const double rate=30;
                var samples=new List<Dictionary<string,object>>();var watch=System.Diagnostics.Stopwatch.StartNew();
                var pixels=new Texture2D((int)roi.width,(int)roi.height,TextureFormat.RGB24,false);
                double start=Time.unscaledTimeAsDouble;int nextSlot=0,dropped=0;bool completed=false;
                var sequence=sticker?notice.ShowAsync("木瓜有点甜","[表情]","c5128_yawn_001"):notice.ShowAsync("堂吉柯德777","吓哭了");
                try
                {
                    Canvas.ForceUpdateCanvases();
                    foreach(var rect in new[]{entry,view.Surface,view.Arrow,view.Sender.rectTransform,
                        sticker?view.Sticker.rectTransform:view.Body.rectTransform})
                    {
                        var corners=new Vector3[4];rect.GetWorldCorners(corners);
                        foreach(var corner in corners)
                        {
                            Vector3 point=camera.WorldToViewportPoint(corner);var screen=new Vector2(point.x*target.width,point.y*target.height);
                            Assert.That(screen.x,Is.InRange(roi.xMin,roi.xMax),rect.name+" must fit the fixed chat ROI (x).");
                            Assert.That(screen.y,Is.InRange(roi.yMin,roi.yMax),rect.name+" must fit the fixed chat ROI (y).");
                        }
                    }
                    while(!sequence.IsCompleted)
                    {
                        double elapsed=Time.unscaledTimeAsDouble-start;
                        Assert.That(elapsed,Is.LessThan(4.5),"Real chat animation did not finish before the capture deadline.");
                        Assert.That(watch.Elapsed.TotalSeconds,Is.LessThan(30),"Chat GPU readback exceeded its wall-clock deadline.");
                        if(elapsed>=nextSlot/rate)
                        {
                            int slot=(int)Math.Floor(elapsed*rate);int skipped=Math.Max(0,slot-nextSlot);dropped+=skipped;
                            Frame(slot,skipped,false);nextSlot=slot+1;
                        }
                        yield return null;
                    }
                    sequence.GetAwaiter().GetResult();int missedAtEnd=Math.Max(0,(int)Math.Ceiling((Time.unscaledTimeAsDouble-start)*rate)-nextSlot);dropped+=missedAtEnd;Frame(-1,missedAtEnd,true);
                    Assert.That(view.Group.alpha,Is.Zero);Assert.That(view.Group.blocksRaycasts,Is.False);
                    completed=true;
                }
                finally
                {
                    Object.DestroyImmediate(pixels);watch.Stop();
                    var evidence=new Dictionary<string,object>{["fixture"]="Existing real ChatNoticeBinder; controlled text or original sticker; no network",["mode"]=sticker?"sticker":"text",["renderer"]="Unity camera GPU ROI readback; no interpolation or duplicate scheduled frames",["sourceWidth"]=target.width,["sourceHeight"]=target.height,["roi"]=new[]{(int)roi.x,(int)roi.y,(int)roi.width,(int)roi.height},["roiOrigin"]="bottom-left; PNG stored upright by Texture2D.EncodeToPNG",["targetFramesPerSecond"]=rate,["expectedTimingSeconds"]=new[]{0d,sticker?3:2.5,.17},["completed"]=completed,["unscaledElapsedSeconds"]=Time.unscaledTimeAsDouble-start,["wallElapsedSeconds"]=watch.Elapsed.TotalSeconds,["droppedScheduledFrames"]=dropped,["frames"]=samples};
                    File.WriteAllText(Path.Combine(output,"Frames.json"),Newtonsoft.Json.JsonConvert.SerializeObject(evidence,Newtonsoft.Json.Formatting.Indented));
                }
                void Frame(int slot,int skipped,bool terminal)
                {
                    double elapsed=Time.unscaledTimeAsDouble-start,wall=watch.Elapsed.TotalSeconds;float alpha=view.Group.alpha;
                    Canvas.ForceUpdateCanvases();camera.Render();var previous=RenderTexture.active;
                    string name="Frame"+samples.Count.ToString("D3")+".png";
                    try{RenderTexture.active=target;pixels.ReadPixels(roi,0,0);pixels.Apply();File.WriteAllBytes(Path.Combine(output,name),pixels.EncodeToPNG());}
                    finally{RenderTexture.active=previous;}
                    samples.Add(new Dictionary<string,object>{["file"]=name,["index"]=samples.Count,["scheduledIndex"]=slot,["terminal"]=terminal,["unscaledSeconds"]=elapsed,["wallSeconds"]=wall,["alpha"]=alpha,["skippedScheduledFrames"]=skipped,["readbackAndWriteSeconds"]=watch.Elapsed.TotalSeconds-wall});
                }
            }
            void Capture(string name)
            {
                Canvas.ForceUpdateCanvases();camera.Render();var before=RenderTexture.active;RenderTexture.active=target;var pixels=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);pixels.ReadPixels(new Rect(0,0,target.width,target.height),0,0);pixels.Apply();File.WriteAllBytes(Path.Combine(folder,name+".png"),pixels.EncodeToPNG());Object.DestroyImmediate(pixels);RenderTexture.active=before;
            }
        }
    }
}
#endif
