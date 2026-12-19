#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Shop;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    // Two real cash dialogs, actual GPU ink. The second mode is an explicitly restored local observation,
    // not production output or a payment. The original JPEG and this PNG are not pixel-identical sources.
    public sealed class CashFooterTests
    {
        sealed class Labels : ILocaleService
        {
            readonly Dictionary<string,string> rows = JObject.Parse(File.ReadAllText("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json"))["rows"]
                .ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { }
            public void SelectVoice(string value) { }
            public string Resolve(string key) => rows.TryGetValue(key,out var value) ? value : key;
        }
        sealed class Source : IAssetService
        {
            public Task<T> LoadAsync<T>(string address,BindingScope scope) where T : Object
            {
                Assert.That(address,Is.EqualTo(ShopWindow.Address));
                return Task.FromResult(Assets.LoadAssetAtPath<T>("Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab"));
            }
        }

        [UnityTest]
        public IEnumerator CashQuantityInkMatchesBothOriginalTierReferences()
        {
            Assert.That(SystemInfo.graphicsDeviceType,Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null),"This contract requires actual rendered ink.");
            string output=Environment.GetEnvironmentVariable("ASTRAL_CASH_FOOT_QA");
            Assert.That(output,Is.Not.Null.And.Not.Empty);Assert.That(Path.IsPathRooted(output),Is.True);
            string folder=Path.Combine(output,"Footer"+DateTime.UtcNow.ToString("yyyyMMddHHmmss")+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);
            var errors=new List<string>();var records=new JArray();int submits=0;
            var canvasObject=new GameObject("FooterCanvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            var canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.planeDistance=1;
            var scaler=canvasObject.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
            var cameraObject=new GameObject("FooterCamera",typeof(Camera));var camera=cameraObject.GetComponent<Camera>();
            camera.enabled=false;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color32(8,15,25,255);camera.cullingMask=1<<30;
            var target=RenderTexture.GetTemporary(2464,1200,24);camera.targetTexture=target;canvas.worldCamera=camera;
            var events=EventSystem.current?null:new GameObject("FooterEvents",typeof(EventSystem));
            var lifetime=new BindingScope(default);var windows=new WindowCoordinator(lifetime.Token);
            GameText[] counts=null;float[] sizes=null;RectTransform[] cards=null;Vector2[] positions=null;
            try
            {
                // Preserve the exact two glyph samples measured in Frame20/30. The
                // historical 30-stone tier no longer exists in the live catalog.
                var offers=new[]{30,155}.Select(quantity=>new ShopOfferDto
                {
                    id="skystones."+quantity,name="Fixture"+quantity,quantity=quantity,bonusQuantity=quantity,
                    material="skystones",payment="cash",currency="CNY",period="none"
                }).ToArray();
                var quote=new ShopPageDto{category="skystones",revision="CashFooterLocalQuote",offers=offers,currencies=new[]{new ShopCurrencyDto{id="skystones",balance=100}}};
                var registry=new UIViewRegistry();registry.Register<ShopWindow>();var creating=registry.CreateAsync<ShopWindow>(new Source(),canvas.transform,lifetime);
                yield return Wait(creating);var view=creating.GetAwaiter().GetResult();var map=view.Root.GetComponent<BindingMap>();
                foreach(var button in map.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
                var binder=new ShopWindowBinder(view,new Labels(),windows,new ShopExchangeRequests(),_=>throw new InvalidOperationException("No legacy read."),
                    (_,__,___)=>throw new InvalidOperationException("No legacy write."),()=>Task.CompletedTask);
                binder.ConfigureCommerce(new ShopIntents(),(category,token)=>{Assert.That(category,Is.EqualTo("skystones"));return Task.FromResult(quote);},
                    (_,__)=>{submits++;throw new InvalidOperationException("No payment or grant is permitted.");},"skystones");
                yield return Wait(windows.ShowPageAsync(binder.OpenAsync));
                var purchase=map.Require<BindingMap>("purchase");
                foreach(var offer in offers)
                {
                    Canvas.ForceUpdateCanvases();yield return null;
                    var item=map.Require<ScrollRect>("list").content.Cast<Transform>().Where(node=>node.gameObject.activeSelf)
                        .Select(node=>node.GetComponent<BindingMap>()).Single(row=>row.Require<GameText>("name").text==offer.name);
                    item.Require<GameButton>("action").onClick.Invoke();yield return Until(()=>windows.IsOverlayOpen("shop/purchase"));
                    yield return Until(()=>purchase.gameObject.activeInHierarchy&&purchase.Require<GameObject>("cash").activeInHierarchy
                        &&purchase.GetComponentsInParent<CanvasGroup>(true).All(group=>group.alpha>=.999f));
                    Assert.That(purchase.Require<GameObject>("cash").activeInHierarchy,Is.True);
                    counts=new[]{purchase.Require<GameText>("cashCount0"),purchase.Require<GameText>("cashCount1")};
                    sizes=counts.Select(text=>text.fontSize).ToArray();
                    cards=counts.Select(text=>(RectTransform)text.GetComponentInParent<EquipmentCardLayout>(true).transform).ToArray();
                    Assert.That(cards.Distinct().Count(),Is.EqualTo(2),"Two separate real Common card instances are required.");
                    positions=cards.Select(rect=>rect.anchoredPosition).ToArray();
                    for(int mode=0;mode<2;mode++)
                    {
                        string label=mode==0?"Current":"Trial16Down45";
                        for(int row=0;row<2;row++)
                        {
                            Assert.That(counts[row].text,Is.EqualTo(offer.quantity.ToString("N0")));
                            counts[row].fontSize=mode==0?sizes[row]:16;
                            cards[row].anchoredPosition=mode==0?positions[row]:new Vector2(positions[row].x,2+71.5f*.71f-52-4.5f);
                            counts[row].ForceMeshUpdate(true,true);
                        }
                        Layer(canvas.transform);Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();camera.Render();
                        var previous=RenderTexture.active;var image=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
                        try
                        {
                            RenderTexture.active=target;image.ReadPixels(new Rect(0,0,target.width,target.height),0,0);image.Apply();
                            var rendered=image.GetPixels32();
                            for(int row=0;row<2;row++)
                            {
                                // Project the actual visible TMP quads. Preserve horizontal overflow of155, but intersect
                                // vertically with this card's footer so moving the whole card cannot count the white crystal above.
                                var mesh=GlyphBounds(camera,counts[row]);var footer=ScreenRect(camera,(RectTransform)counts[row].transform.parent);
                                int left=Mathf.FloorToInt(mesh.xMin),top=Mathf.FloorToInt(Mathf.Max(mesh.yMin,footer.yMin));
                                var roi=new RectInt(left,top,Mathf.CeilToInt(mesh.xMax)-left,Mathf.CeilToInt(Mathf.Min(mesh.yMax,footer.yMax))-top);
                                Assert.That(roi.width,Is.GreaterThan(0));Assert.That(roi.height,Is.GreaterThan(0));
                                Assert.That(roi.xMin>=0&&roi.yMin>=0&&roi.xMax<=image.width&&roi.yMax<=image.height,Is.True);
                                var ink=Ink(rendered,image.width,image.height,roi,out int pixels);
                                Assert.That(pixels,Is.GreaterThan(50),"The real quantity must render; empty/black output is not a visual RED.");
                                Assert.That(ink.xMin>roi.xMin&&ink.yMin>roi.yMin&&ink.xMax<roi.xMax&&ink.yMax<roi.yMax,Is.True,"The ROI must contain all white ink without clipping an edge.");
                                SaveCrop(image,new RectInt(1086,190+175*row,145,175),Path.Combine(folder,label+offer.quantity+"Row"+row+".png"));
                                var record=new JObject{["tier"]=offer.quantity,["row"]=row,["mode"]=label,["whiteThreshold"]="minRGB>=200",["roi"]=Box(roi),
                                    ["meshScreen"]=Box(mesh),["footerScreen"]=Box(footer),["ink"]=Box(ink),["whitePixels"]=pixels,["fontSize"]=counts[row].fontSize,["cardAP"]=new JArray(cards[row].anchoredPosition.x,cards[row].anchoredPosition.y),
                                    ["cardScreen"]=ScreenBox(camera,cards[row]),["textScreen"]=ScreenBox(camera,counts[row].rectTransform),["glyphs"]=Glyphs(counts[row])};
                                records.Add(record);
                                if(mode!=0)continue; // The controlled trial never satisfies the production contract.
                                int expectedWidth=offer.quantity==30?27:42;
                                Check(Math.Abs(ink.width-expectedWidth)<=3,errors,offer.quantity+"/"+row+" original ink width="+expectedWidth+", actual="+ink.width);
                                Check(Math.Abs(ink.height-20)<=2,errors,offer.quantity+"/"+row+" original ink height=20, actual="+ink.height);
                                Check(Math.Abs(ink.center.x-(offer.quantity==30?1160.5f:1161f))<=2,errors,offer.quantity+"/"+row+" original quantity centerX changed: "+ink.center.x);
                                Check(Math.Abs(ink.center.y-(332+175*row))<=3,errors,offer.quantity+"/"+row+" original quantity centerY changed: "+ink.center.y);
                            }
                        }
                        finally{RenderTexture.active=previous;Object.DestroyImmediate(image);}
                    }
                    Restore();purchase.Require<GameButton>("cancel").onClick.Invoke();yield return Until(()=>!windows.IsOverlayOpen("shop/purchase"));
                }
                File.WriteAllText(Path.Combine(folder,"Actual.json"),new JObject{["fixture"]="2464x1200 real ShopWindow action and ShopPurchaseBinder, two cash tiers/two rows. No network/payment. Current is asserted; Trial16Down45 is a finally-restored local observation only.",
                    ["reference"]="Frame20/30, 2608x1200 original: remove only144px left black margin; minRGB>=200. Original TextBMFont identity differs from this SDF; similar ink dimensions/position, not pixel identity.",
                    ["samples"]=records,["failures"]=new JArray(errors)}.ToString());
                Assert.That(records.Count,Is.EqualTo(8));Assert.That(submits,Is.Zero);Assert.That(errors,Is.Empty,"All8 GPU observations and crops saved before the production assertion. "+string.Join("\n",errors));
            }
            finally
            {
                Restore();windows.Dispose();lifetime.Dispose();camera.targetTexture=null;RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(canvasObject);Object.DestroyImmediate(cameraObject);if(events)Object.DestroyImmediate(events);
            }
            void Restore(){if(counts==null)return;for(int index=0;index<counts.Length;index++){if(sizes!=null&&counts[index])counts[index].fontSize=sizes[index];if(cards!=null&&positions!=null&&cards[index])cards[index].anchoredPosition=positions[index];}counts=null;}
        }

        static RectInt Ink(Color32[] colors,int width,int height,RectInt roi,out int count)
        {
            int left=width,top=height,right=-1,bottom=-1;count=0;
            for(int y=roi.yMin;y<roi.yMax;y++)for(int x=roi.xMin;x<roi.xMax;x++)
            {
                var pixel=colors[(height-1-y)*width+x];if(Math.Min(pixel.r,Math.Min(pixel.g,pixel.b))<200)continue;
                count++;left=Math.Min(left,x);top=Math.Min(top,y);right=Math.Max(right,x);bottom=Math.Max(bottom,y);
            }
            return count==0?new RectInt():new RectInt(left,top,right-left+1,bottom-top+1);
        }
        static void SaveCrop(Texture2D image,RectInt topLeft,string path)
        {
            var crop=new Texture2D(topLeft.width,topLeft.height,TextureFormat.RGB24,false);
            try{crop.SetPixels(image.GetPixels(topLeft.x,image.height-topLeft.yMax,topLeft.width,topLeft.height));crop.Apply();File.WriteAllBytes(path,crop.EncodeToPNG());}
            finally{Object.DestroyImmediate(crop);}
        }
        static JArray Glyphs(GameText text)
        {
            Assert.That(text.textInfo?.characterInfo,Is.Not.Null);var result=new JArray();
            foreach(var glyph in text.textInfo.characterInfo.Take(text.textInfo.characterCount).Where(value=>value.isVisible))
            {
                var material=text.textInfo.meshInfo[glyph.materialReferenceIndex].material;string font=AssetDatabase.GetAssetPath(glyph.fontAsset);
                result.Add(new JObject{["code"]=(int)glyph.character,["font"]=font,["fontGuid"]=AssetDatabase.AssetPathToGUID(font),["material"]=AssetDatabase.GetAssetPath(material),
                    ["face"]=material.GetFloat(ShaderUtilities.ID_FaceDilate),["outline"]=material.GetFloat(ShaderUtilities.ID_OutlineWidth)});
            }
            Assert.That(result.Count,Is.GreaterThan(0));return result;
        }
        static Rect GlyphBounds(Camera camera,GameText text)
        {
            var points=new List<Vector2>();
            foreach(var character in text.textInfo.characterInfo.Take(text.textInfo.characterCount).Where(value=>value.isVisible))
            {
                var vertices=text.textInfo.meshInfo[character.materialReferenceIndex].vertices;
                for(int corner=0;corner<4;corner++)
                {
                    var point=RectTransformUtility.WorldToScreenPoint(camera,text.rectTransform.TransformPoint(vertices[character.vertexIndex+corner]));
                    Assert.That(float.IsNaN(point.x)||float.IsInfinity(point.x)||float.IsNaN(point.y)||float.IsInfinity(point.y),Is.False);
                    points.Add(new Vector2(point.x,1200-point.y));
                }
            }
            Assert.That(points.Count,Is.GreaterThan(0));
            return Rect.MinMaxRect(points.Min(point=>point.x),points.Min(point=>point.y),points.Max(point=>point.x),points.Max(point=>point.y));
        }
        static Rect ScreenRect(Camera camera,RectTransform rect){var corners=new Vector3[4];rect.GetWorldCorners(corners);var points=corners.Select(point=>RectTransformUtility.WorldToScreenPoint(camera,point)).ToArray();return Rect.MinMaxRect(points.Min(point=>point.x),1200-points.Max(point=>point.y),points.Max(point=>point.x),1200-points.Min(point=>point.y));}
        static JArray ScreenBox(Camera camera,RectTransform rect)=>Box(ScreenRect(camera,rect));
        static JArray Box(RectInt rect)=>new JArray(rect.x,rect.y,rect.width,rect.height);
        static JArray Box(Rect rect)=>new JArray(rect.x,rect.y,rect.width,rect.height);
        static void Layer(Transform root){root.gameObject.layer=30;foreach(Transform child in root)Layer(child);}
        static IEnumerator Wait(Task task){yield return Until(()=>task.IsCompleted);task.GetAwaiter().GetResult();}
        static IEnumerator Until(Func<bool> done){float end=Time.realtimeSinceStartup+5;while(!done()){Assert.That(Time.realtimeSinceStartup,Is.LessThan(end));yield return null;}}
        static void Check(bool value,List<string> errors,string message){if(!value)errors.Add(message);}
    }
}
#endif
