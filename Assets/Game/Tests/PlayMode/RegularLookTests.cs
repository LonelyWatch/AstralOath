#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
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
    // Real normal-shop action/purchase Binder; one fixed safe quote, no economic write or payment.
    public sealed class RegularLookTests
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

        [Test]
        public void NormalProductBindingMigratesOnceWithoutReplacingCurrencyArt()
        {
            var instance=Object.Instantiate(Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab"));
            try
            {
                var map=instance.GetComponent<BindingMap>();var currency=map.Require<Image>("art.currency.energy");var product=map.Require<Image>("art.energy");
                var originalSprite=currency.sprite;
                string[] untouched={"art.currency.energy","art.token_stamina","art.energy.leaf","art.energy.skystones"};
                var references=untouched.Select(map.Require<Image>).ToArray();
                SetNormal(currency); // Explicit prior generated shape; only this cloned map is changed.
                for(int count=0;count<2;count++)
                {
                    Assert.That(global::AstralOath.Editor.RegularPurchaseArt.NormalEnergy(map,currency),Is.SameAs(product));
                    Assert.That(map.Require<Image>("art.normal.energy"),Is.SameAs(product));
                    for(int index=0;index<untouched.Length;index++)Assert.That(map.Require<Image>(untouched[index]),Is.SameAs(references[index]));
                    Assert.That(currency.sprite,Is.SameAs(originalSprite));
                }
                Assert.That(Hash(currency.sprite),Is.EqualTo("916dc5191ebbd66540a0c1d9b8304b1fa0a57cbb4aa59beb91325827e7242eb4"));
                SetNormal(map.Require<Image>("art.gold"));
                Assert.Throws<InvalidOperationException>(()=>global::AstralOath.Editor.RegularPurchaseArt.NormalEnergy(map,currency),"Unknown prior ownership must not be silently accepted.");

                void SetNormal(Image value)
                {
                    var data=new SerializedObject(map);var entries=data.FindProperty("entries");bool found=false;
                    for(int index=0;index<entries.arraySize;index++)
                    {
                        var entry=entries.GetArrayElementAtIndex(index);if(entry.FindPropertyRelative("key").stringValue!="art.normal.energy")continue;
                        entry.FindPropertyRelative("component").objectReferenceValue=value;found=true;break;
                    }
                    Assert.That(found,Is.True);data.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            finally{Object.DestroyImmediate(instance);}
        }

        [UnityTest]
        public IEnumerator NormalEnergyKeepsItsOriginalProductArtTextAndSeparator()
        {
            Assert.That(SystemInfo.graphicsDeviceType,Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null),"Use actual graphics for the two explicitly labelled local material observations.");
            string output=Environment.GetEnvironmentVariable("ASTRAL_REGULAR_LOOK_QA");
            Assert.That(output,Is.Not.Null.And.Not.Empty);Assert.That(Path.IsPathRooted(output),Is.True);
            string folder=Path.Combine(output,"Regular"+DateTime.UtcNow.ToString("yyyyMMddHHmmss")+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);
            var errors=new List<string>();var observations=new JArray();
            var canvasObject=new GameObject("RegularCanvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            var canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.planeDistance=1;
            var scaler=canvasObject.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
            var cameraObject=new GameObject("RegularCamera",typeof(Camera));var camera=cameraObject.GetComponent<Camera>();
            camera.enabled=false;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color32(8,15,25,255);camera.cullingMask=1<<30;
            var target=RenderTexture.GetTemporary(2464,1200,24);camera.targetTexture=target;canvas.worldCamera=camera;
            var events=EventSystem.current?null:new GameObject("RegularEvents",typeof(EventSystem));
            var lifetime=new BindingScope(default);var windows=new WindowCoordinator(lifetime.Token);
            GameText[] texts=null;Material[] materials=null;int submits=0;
            try
            {
                var registry=new UIViewRegistry();registry.Register<ShopWindow>();
                var creating=registry.CreateAsync<ShopWindow>(new Source(),canvas.transform,lifetime);
                Assert.That(creating.IsCompleted,Is.True,"Only the synchronous local prefab source is allowed.");
                var view=creating.GetAwaiter().GetResult();var map=view.Root.GetComponent<BindingMap>();
                foreach(var button in map.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
                var offer=new ShopOfferDto{id="normal.energy",name="40点行动力",material="energy",quantity=40,price=100,currency="friendship",period="day",limit=1,remaining=1,maxQuantity=1,payment="exchange",icon="token_stamina"};
                var quote=new ShopPageDto{category="normal",revision="RegularVisualFixture",balance=100,offers=new[]{offer},currencies=new[]{
                    new ShopCurrencyDto{id="friendship",balance=500},new ShopCurrencyDto{id="gold",balance=100000},new ShopCurrencyDto{id="skystones",balance=100},
                    new ShopCurrencyDto{id="energy",balance=150,naturalCap=150},new ShopCurrencyDto{id="leaf",balance=88}}};
                var binder=new ShopWindowBinder(view,new Labels(),windows,new ShopExchangeRequests(),_=>throw new InvalidOperationException("No legacy catalog."),(_,__,___)=>throw new InvalidOperationException("No legacy purchase."),()=>Task.CompletedTask);
                binder.ConfigureCommerce(new ShopIntents(),(category,token)=>{Assert.That(category,Is.EqualTo("normal"));return Task.FromResult(quote);},
                    (_,__)=>{submits++;throw new InvalidOperationException("No submit is allowed in the visual fixture.");},"normal");
                yield return Wait(windows.ShowPageAsync(binder.OpenAsync));Canvas.ForceUpdateCanvases();yield return null;
                var item=map.Require<ScrollRect>("list").content.Cast<Transform>().Where(node=>node.gameObject.activeSelf).Select(node=>node.GetComponent<BindingMap>()).Single(row=>row.Require<GameText>("name").text==offer.name);
                item.Require<GameButton>("action").onClick.Invoke();yield return Until(()=>windows.IsOverlayOpen("shop/purchase"));
                var purchase=map.Require<BindingMap>("purchase");Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
                Assert.That(purchase.Require<GameObject>("regular").activeInHierarchy,Is.True);Assert.That(purchase.Require<GameObject>("cash").activeInHierarchy,Is.False);
                Assert.That(purchase.GetComponentsInParent<CanvasGroup>(true).All(group=>group.alpha>=.999f),Is.True,"Capture a settled real popup.");
                var native=(RectTransform)purchase.Require<GameObject>("regular").transform.Find("RegularContent");
                var icon=purchase.Require<Image>("icon");var lineSprite=Assets.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Shop/Res/Textures/Commerce/CashDivider.png");
                var separators=purchase.Require<GameObject>("regular").GetComponentsInChildren<Image>(true).Where(image=>image.sprite==lineSprite).ToArray();
                var data=new JObject{["fixture"]=true,["source"]="shop_popup_buy.csb; Frame82. No original runtime Chinese font override inferred.",
                    ["iconSprite"]=AssetDatabase.GetAssetPath(icon.sprite),["iconSHA"]=Hash(icon.sprite),["iconRect"]=Box(Bounds(native,icon.rectTransform)),["separators"]=new JArray(separators.Select(image=>new JObject{["rect"]=Box(Bounds(native,image.rectTransform)),["color"]=image.color.ToString("R"),["sprite"]=AssetDatabase.GetAssetPath(image.sprite)}))};
                Check(Hash(icon.sprite)=="ca17530527c3dd6666f37b823770e2563b865b86c6f332b60c65900b8eb902b4",errors,"Product must use original167x158 shop_product_stamina_b, not the84px currency token.");
                var iconBox=Bounds(native,icon.rectTransform);Check(Math.Abs(iconBox.width-167*.9f)<=.003f&&Math.Abs(iconBox.height-158*.9f)<=.003f,errors,"Original product rectangle167x158*.9 is missing: "+iconBox.size);
                Check(separators.Length==1,errors,"The image/name separator must reuse the existing original z_tile_bar sprite exactly once in Regular.");
                foreach(var line in separators)
                {
                    var box=Bounds(native,line.rectTransform);
                    Check(Math.Abs(box.width-4)<=.003f&&Math.Abs(box.height-98)<=.003f,errors,"Original separator is98x4 rotated vertically: "+box.size);
                    Check(Math.Abs(line.color.a-102/255f)<.0001f,errors,"Original separator opacity is102/255.");
                    Check(box.center.x>iconBox.center.x&&box.center.x<purchase.Require<GameText>("name").rectTransform.anchoredPosition.x,errors,"Separator must remain between product and name.");
                }
                string[] roles={"instruction","kind","name","remaining"};
                texts=roles.Select(purchase.Require<GameText>).ToArray();materials=texts.Select(text=>text.fontSharedMaterial).ToArray();
                var colors=new[]{new Color32(180,180,180,255),new Color32(166,204,210,255),new Color32(255,255,255,255),new Color32(180,180,180,255)};
                float[] sizes={24*.83f,24*.74f,24*.83f,24*.74f};
                for(int index=0;index<texts.Length;index++)
                {
                    Check(((Color32)texts[index].color).Equals(colors[index]),errors,roles[index]+" sourceRGB mismatch: "+(Color32)texts[index].color);
                    Check(Math.Abs(texts[index].fontSize-sizes[index])<=.003f,errors,roles[index]+" source24*scale fontSize mismatch: "+texts[index].fontSize);
                }
                var privatePreset=Assets.LoadAssetAtPath<Material>("Assets/Game/Common/Res/Materials/PopupCount.mat");Assert.That(privatePreset,Is.Not.Null);
                for(int mode=0;mode<2;mode++)
                {
                    for(int index=0;index<texts.Length;index++)
                    {
                        texts[index].fontSharedMaterial=mode==0?materials[index]:privatePreset;texts[index].ForceMeshUpdate(true,true);
                    }
                    Layer(canvas.transform);Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();camera.Render();
                    string name=mode==0?"Current":"PrivateFace09";SaveCrop(target,new RectInt(970,500,640,350),Path.Combine(folder,name+".png"));
                    observations.Add(new JObject{["mode"]=name,["roles"]=new JArray(texts.Select((text,index)=>TextData(roles[index],text)))});
                }
                data["materialObservations"]=observations;data["errors"]=new JArray(errors);File.WriteAllText(Path.Combine(folder,"Actual.json"),data.ToString());
                Assert.That(submits,Is.Zero);Assert.That(errors,Is.Empty,"Actual resources/rectangles/text and both controlled local material observations saved. "+string.Join("\n",errors));
            }
            finally
            {
                if(texts!=null&&materials!=null)for(int index=0;index<texts.Length;index++)if(texts[index])texts[index].fontSharedMaterial=materials[index];
                windows.Dispose();lifetime.Dispose();camera.targetTexture=null;RenderTexture.ReleaseTemporary(target);Object.DestroyImmediate(canvasObject);Object.DestroyImmediate(cameraObject);if(events)Object.DestroyImmediate(events);
            }
        }

        [UnityTest]
        public IEnumerator AllEnergyOffersKeepProductArtAndCurrencyOwnership()
        {
            string output=Environment.GetEnvironmentVariable("ASTRAL_ENERGY_ART_QA");
            Assert.That(output,Is.Not.Null.And.Not.Empty);Assert.That(Path.IsPathRooted(output),Is.True);
            string folder=Path.Combine(output,"Energy"+DateTime.UtcNow.ToString("yyyyMMddHHmmss")+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(folder);
            var errors=new List<string>();var samples=new JArray();int submits=0;
            var host=new GameObject("EnergyArtCanvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
            var canvas=host.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.planeDistance=1;
            var scaler=host.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=1;
            var cameraObject=new GameObject("EnergyArtCamera",typeof(Camera));var camera=cameraObject.GetComponent<Camera>();
            camera.enabled=false;var target=RenderTexture.GetTemporary(2464,1200,24);camera.targetTexture=target;canvas.worldCamera=camera;
            var events=EventSystem.current?null:new GameObject("EnergyArtEvents",typeof(EventSystem));
            var lifetime=new BindingScope(default);var windows=new WindowCoordinator(lifetime.Token);
            try
            {
                var normal=JsonConvert.DeserializeObject<ShopOfferDto[]>(File.ReadAllText("Config/Shop/Normal.json")).Single(item=>item.id=="normal.energy");
                var walletOffers=JsonConvert.DeserializeObject<ShopOfferDto[]>(File.ReadAllText("Config/Shop/Wallet.json"))
                    .Where(item=>item.id=="energy.leaf"||item.id=="energy.skystones").ToArray();
                Assert.That(walletOffers.Length,Is.EqualTo(2));var offers=new[]{normal}.Concat(walletOffers).ToArray();
                var money=new[]{new ShopCurrencyDto{id="friendship",balance=500},new ShopCurrencyDto{id="leaf",balance=88},
                    new ShopCurrencyDto{id="skystones",balance=100},new ShopCurrencyDto{id="gold",balance=100000},new ShopCurrencyDto{id="energy",balance=150,naturalCap=150}};
                foreach(var offer in offers)
                {
                    Assert.That(offer.material,Is.EqualTo("energy"));Assert.That(offer.payment,Is.EqualTo("exchange"));
                    offer.remaining=offer.limit;offer.owned=150;
                    offer.maxQuantity=(int)Math.Min(88,money.Single(row=>row.id==offer.currency).balance/offer.price);
                    if(offer.limit>0)offer.maxQuantity=Math.Min(offer.maxQuantity,offer.limit);
                }
                Assert.That(offers.Select(offer=>offer.quantity),Is.EqualTo(new[]{40,80,60}),"Use current source offers; do not change the currency/quantity contract for a visual test.");
                var quote=new ShopPageDto{category="normal",revision="EnergyArtLocalFixture",offers=offers,currencies=money};
                var registry=new UIViewRegistry();registry.Register<ShopWindow>();var creating=registry.CreateAsync<ShopWindow>(new Source(),canvas.transform,lifetime);
                yield return Wait(creating);var view=creating.GetAwaiter().GetResult();var map=view.Root.GetComponent<BindingMap>();
                foreach(var button in map.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
                var product=Assets.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Shop/Res/Textures/Arena/ShopProductStaminaB.png");
                var small=Assets.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Shop/Res/Textures/Commerce/Energy.png");
                Assert.That(product,Is.Not.Null);Assert.That(small,Is.Not.Null);
                Assert.That(product.rect.size,Is.EqualTo(new Vector2(167,158)));Assert.That(small.rect.size,Is.EqualTo(new Vector2(84,84)));
                string[] smallRoles={"art.currency.energy","art.token_stamina"};var originalSmall=smallRoles.Select(map.Require<Image>).ToArray();
                var binder=new ShopWindowBinder(view,new Labels(),windows,new ShopExchangeRequests(),_=>throw new InvalidOperationException("No legacy catalog."),
                    (_,__,___)=>throw new InvalidOperationException("No legacy write."),()=>Task.CompletedTask);
                binder.ConfigureCommerce(new ShopIntents(),(category,token)=>{Assert.That(category,Is.EqualTo("normal"));return Task.FromResult(quote);},
                    (_,__)=>{submits++;throw new InvalidOperationException("No purchase or grant is permitted.");},"normal");
                yield return Wait(windows.ShowPageAsync(binder.OpenAsync));Canvas.ForceUpdateCanvases();yield return null;
                var purchase=map.Require<BindingMap>("purchase");
                foreach(var offer in offers)
                {
                    var item=map.Require<ScrollRect>("list").content.Cast<Transform>().Where(node=>node.gameObject.activeSelf)
                        .Select(node=>node.GetComponent<BindingMap>()).Single(row=>row.Require<GameText>("name").text==offer.name);
                    Record(offer.id,"catalog",item.Require<Image>("icon"));
                    var cost=map.Require<Image>("art."+offer.currency).sprite;
                    Check(item.Require<Image>("currency").sprite==cost,errors,offer.id+" catalog currency changed with product art.");
                    item.Require<GameButton>("action").onClick.Invoke();yield return Until(()=>windows.IsOverlayOpen("shop/purchase"));
                    yield return Until(()=>purchase.gameObject.activeInHierarchy&&purchase.Require<GameObject>("regular").activeInHierarchy
                        &&purchase.GetComponentsInParent<CanvasGroup>(true).All(group=>group.alpha>=.999f));
                    Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
                    Check(!purchase.Require<GameObject>("cash").activeInHierarchy,errors,offer.id+" must use Regular presentation.");
                    var selector=purchase.Require<BindingMap>("quantity");
                    Assert.That(selector.gameObject.activeInHierarchy,Is.EqualTo(offer.maxQuantity>1));
                    RecordPurchase(offer,"quantity1",1,cost);
                    if(offer.maxQuantity>1)
                    {
                        Assert.That(selector.Require<GameText>("count").text,Is.EqualTo("1/"+offer.maxQuantity));
                        selector.Require<GameButton>("maximum").onClick.Invoke();Canvas.ForceUpdateCanvases();yield return null;
                        Assert.That(selector.Require<GameText>("count").text,Is.EqualTo(offer.maxQuantity+"/"+offer.maxQuantity));
                        RecordPurchase(offer,"quantityMax",offer.maxQuantity,cost);
                    }
                    purchase.Require<GameButton>("cancel").onClick.Invoke();yield return Until(()=>!windows.IsOverlayOpen("shop/purchase"));
                }
                // Real Wallet Binder owns its own square tile art. It must keep the small84px source and96/84 design sizes.
                using(var walletScope=new BindingScope(lifetime.Token))
                {
                    var root=Object.Instantiate(Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/WalletBuy.prefab"),host.transform);
                    walletScope.Add(()=>{if(root)Object.DestroyImmediate(root);});root.SetActive(false);var wallet=root.GetComponent<BindingMap>();
                    foreach(var button in wallet.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
                    var walletBinder=new WalletBuyBinder(new WalletBuy(wallet),new Labels(),new ShopIntents(),
                        (resource,token)=>{Assert.That(resource,Is.EqualTo("energy"));return Task.FromResult(new ShopPageDto{category="wallet",revision="EnergyArtLocalFixture",offers=walletOffers,currencies=money});},
                        (_,__)=>{submits++;throw new InvalidOperationException("No wallet exchange is permitted.");});
                    yield return Wait(walletBinder.OpenAsync(walletScope,"energy",()=>Task.CompletedTask));Canvas.ForceUpdateCanvases();yield return null;
                    for(int index=0;index<2;index++)
                    {
                        var icon=wallet.Require<Image>("grantIcon"+index);var frame=wallet.Require<Image>("grantFrame"+index);
                        Check(icon.sprite==small&&icon.sprite.rect.size==new Vector2(84,84),errors,"Wallet grant"+index+" must retain its small currency/tile source.");
                        Check(Vector2.Distance(icon.rectTransform.rect.size,new Vector2(84,84))<=.003f&&Vector2.Distance(frame.rectTransform.rect.size,new Vector2(96,96))<=.003f,errors,"Wallet96/84 tile geometry must not change with product art.");
                        samples.Add(new JObject{["stage"]="walletGrant",["offerId"]=walletOffers[index].id,["sprite"]=AssetDatabase.GetAssetPath(icon.sprite),["sourceSize"]=new JArray(icon.sprite.rect.width,icon.sprite.rect.height),
                            ["iconSize"]=new JArray(icon.rectTransform.rect.width,icon.rectTransform.rect.height),["frameSize"]=new JArray(frame.rectTransform.rect.width,frame.rectTransform.rect.height)});
                    }
                }
                for(int index=0;index<smallRoles.Length;index++)
                    Check(map.Require<Image>(smallRoles[index])==originalSmall[index]&&originalSmall[index].sprite==small,errors,smallRoles[index]+" must retain its small Image ownership.");
                Check(map.Require<BindingMap>("currency.energy").Require<Image>("icon").sprite==small,errors,"Visible owned-energy header token must remain small source.");
                File.WriteAllText(Path.Combine(folder,"Actual.json"),new JObject{["fixture"]="Real ShopWindow action -> Regular purchase and max clicks. Three source offers40/80/60 exposed in one explicit local quote; this is not a claim that the live normal catalog currently lists the third60 offer. Actual Wallet Binder tile positive control. No HTTP/economic writes.",
                    ["reference"]="Frame94 original80/40 catalog; Frame82 Regular product; source shop_product_stamina_b167x158 distinct from token_stamina84. No global currency or Wallet layout change.",["samples"]=samples,["failures"]=new JArray(errors)}.ToString());
                Assert.That(samples.Count,Is.EqualTo(10));Assert.That(submits,Is.Zero);Assert.That(errors,Is.Empty,"All3 catalog and5 purchase/max states plus2 Wallet positive controls saved. "+string.Join("\n",errors));

                void Record(string id,string stage,Image image)
                {
                    samples.Add(new JObject{["offerId"]=id,["stage"]=stage,["sprite"]=AssetDatabase.GetAssetPath(image.sprite),["sha256"]=Hash(image.sprite),["sourceSize"]=new JArray(image.sprite.rect.width,image.sprite.rect.height)});
                    Check(image.sprite==product&&image.sprite.rect.size==new Vector2(167,158),errors,id+"/"+stage+" must use original167x158 product art, not84px currency token; actual="+AssetDatabase.GetAssetPath(image.sprite));
                }
                void RecordPurchase(ShopOfferDto offer,string stage,int quantity,Sprite cost)
                {
                    var icon=purchase.Require<Image>("icon");Record(offer.id,stage,icon);
                    Check(Vector2.Distance(icon.rectTransform.rect.size,new Vector2(167,158)*.9f)<=.003f&&icon.preserveAspect,errors,offer.id+"/"+stage+" product rectangle167x158*.9 must remain.");
                    Check(purchase.Require<Image>("currencyIcon").sprite==cost,errors,offer.id+"/"+stage+" cost icon was replaced by product.");
                    Assert.That(purchase.Require<GameText>("price").text,Is.EqualTo(((long)offer.price*quantity).ToString("N0")),"Keep the existing source quote/quantity price contract.");
                }
            }
            finally{windows.Dispose();lifetime.Dispose();camera.targetTexture=null;RenderTexture.ReleaseTemporary(target);Object.DestroyImmediate(host);Object.DestroyImmediate(cameraObject);if(events)Object.DestroyImmediate(events);}
        }

        static JObject TextData(string role,GameText text)
        {
            var material=text.fontSharedMaterial;var glyphs=new JArray();
            if(text.textInfo?.characterInfo!=null)foreach(var glyph in text.textInfo.characterInfo.Take(text.textInfo.characterCount).Where(value=>value.isVisible))
            {
                var actual=glyph.materialReferenceIndex>=0&&glyph.materialReferenceIndex<text.textInfo.meshInfo.Length?text.textInfo.meshInfo[glyph.materialReferenceIndex].material:null;
                glyphs.Add(new JObject{["code"]=(int)glyph.character,["font"]=AssetDatabase.GetAssetPath(glyph.fontAsset),["guid"]=AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(glyph.fontAsset)),
                    ["materialIndex"]=glyph.materialReferenceIndex,["material"]=actual?AssetDatabase.GetAssetPath(actual):"",["shader"]=actual?actual.shader.name:"",
                    ["face"]=actual&&actual.HasProperty(ShaderUtilities.ID_FaceDilate)?(JToken)actual.GetFloat(ShaderUtilities.ID_FaceDilate):JValue.CreateNull(),
                    ["outline"]=actual&&actual.HasProperty(ShaderUtilities.ID_OutlineWidth)?(JToken)actual.GetFloat(ShaderUtilities.ID_OutlineWidth):JValue.CreateNull()});
            }
            return new JObject{["role"]=role,["text"]=text.text,["color"]=text.color.ToString("R"),["size"]=text.fontSize,["style"]=text.fontStyle.ToString(),["weight"]=text.fontWeight.ToString(),
                ["font"]=AssetDatabase.GetAssetPath(text.font),["material"]=AssetDatabase.GetAssetPath(material),["shader"]=material.shader.name,
                ["face"]=material.GetFloat(ShaderUtilities.ID_FaceDilate),["outline"]=material.GetFloat(ShaderUtilities.ID_OutlineWidth),["glyphs"]=glyphs,
                ["glyphUnavailableReason"]=glyphs.Count==0?"No natural visible character data; font identity/weight unverified.":""};
        }
        static void SaveCrop(RenderTexture target,RectInt region,string path)
        {
            var before=RenderTexture.active;var image=new Texture2D(region.width,region.height,TextureFormat.RGB24,false);
            try{RenderTexture.active=target;image.ReadPixels(new Rect(region.x,region.y,region.width,region.height),0,0);image.Apply();
                Assert.That(image.GetPixels32().Count(pixel=>pixel.r>35||pixel.g>35||pixel.b>35),Is.GreaterThan(1000),"Real popup crop must render; black/empty images are not valid font observations.");File.WriteAllBytes(path,image.EncodeToPNG());}
            finally{RenderTexture.active=before;Object.DestroyImmediate(image);}
        }
        static IEnumerator Wait(Task task){yield return Until(()=>task.IsCompleted);task.GetAwaiter().GetResult();}
        static IEnumerator Until(Func<bool> done){float end=Time.realtimeSinceStartup+5;while(!done()){Assert.That(Time.realtimeSinceStartup,Is.LessThan(end));yield return null;}}
        static void Check(bool value,List<string> errors,string message){if(!value)errors.Add(message);}
        static string Hash(Sprite sprite){Assert.That(sprite,Is.Not.Null);using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite)))).Replace("-","").ToLowerInvariant();}
        static void Layer(Transform root){root.gameObject.layer=30;foreach(Transform child in root)Layer(child);}
        static Rect Bounds(RectTransform parent,RectTransform rect){var points=new Vector3[4];rect.GetWorldCorners(points);var local=points.Select(parent.InverseTransformPoint).ToArray();return Rect.MinMaxRect(local.Min(p=>p.x),local.Min(p=>p.y),local.Max(p=>p.x),local.Max(p=>p.y));}
        static JArray Box(Rect rect)=>new JArray(rect.xMin,rect.yMin,rect.width,rect.height);
    }
}
#endif
