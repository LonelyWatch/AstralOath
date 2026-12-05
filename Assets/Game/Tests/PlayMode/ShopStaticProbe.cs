#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ShopStaticProbe
    {
        [UnityTest]
        public IEnumerator ActualCashStaticLayerKeepsTheNativeQuadsAcrossWindowRatios()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Shop/Res/Prefab/ShopWindow.prefab");
            Assert.That(source, Is.Not.Null);
            var host = (RectTransform)new GameObject("CashStaticProbe", typeof(RectTransform), typeof(Canvas)).transform;
            host.gameObject.SetActive(false); host.sizeDelta = new Vector2(1920, 1080);
            host.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            host.GetComponent<Canvas>().enabled = false;
            GameObject instance = null;
            try
            {
                instance = Object.Instantiate(source, host, false);
                var image = instance.GetComponentsInChildren<Image>(true).SingleOrDefault(i => i.name == "SkyStoneDeco");
                Assert.That(image, Is.Not.Null, "The actual ShopWindow has no static source Sky stone Image; a player object alone is insufficient.");
                var map = instance.GetComponent<BindingMap>();
                Assert.That(map.Require<Image>("commerceMotionBase"), Is.SameAs(image));
                var motion = map.Require<GameObject>("commerceMotionRoot"); motion.SetActive(true);
                var native = image.transform.parent as RectTransform;
                Assert.That(native, Is.Not.Null);
                var layout = motion.GetComponent<AuthoredHeightLayout>();
                Assert.That(layout, Is.Not.Null); Assert.That(layout.AuthoredHeight, Is.EqualTo(720));
                foreach (var audio in instance.GetComponentsInChildren<AudioSource>(true)) audio.enabled = false;
                host.gameObject.SetActive(true); instance.SetActive(true);
                var rows = new JArray();
                foreach (var size in new[] { new Vector2(1920,1080),new Vector2(2464,1200),new Vector2(3440,1440),new Vector2(1280,1024),new Vector2(1920,1080) })
                {
                    host.sizeDelta = size; yield return null;
                    Canvas.ForceUpdateCanvases();
                    LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);
                    Assert.That(image.gameObject.activeInHierarchy, Is.True);
                    Assert.That(native.rect.width, Is.GreaterThan(0)); Assert.That(native.rect.height, Is.GreaterThan(0));
                    Assert.That(image.rectTransform.anchorMin, Is.EqualTo(Vector2.one*.5f));
                    Assert.That(image.rectTransform.anchorMax, Is.EqualTo(Vector2.one*.5f));
                    Assert.That(image.rectTransform.pivot, Is.EqualTo(Vector2.one*.5f));
                    var corners = new Vector3[4]; image.rectTransform.GetWorldCorners(corners);
                    Vector2 center = new Vector2(118.8f,241.5f), half = new Vector2(584.1f,105.3f)*.5f;
                    var expected = new[] { center-half,new Vector2(center.x-half.x,center.y+half.y),center+half,new Vector2(center.x+half.x,center.y-half.y) };
                    for (int i=0;i<4;i++)
                        Assert.That(Vector3.Distance(corners[i],native.TransformPoint(expected[i])),Is.LessThanOrEqualTo(.003f),"Static deco native quad/"+size+"/"+i);
                    rows.Add(new JObject { ["width"]=size.x,["height"]=size.y,
                        ["nativeSize"]=new JArray(native.rect.width,native.rect.height),
                        ["nativeScale"]=new JArray(native.localScale.x,native.localScale.y,native.localScale.z),
                        ["worldCorners"]=new JArray(corners.Select(v=>new JArray(v.x,v.y,v.z))) });
                }
                Assert.That(instance.GetComponentsInChildren<AudioSource>(true).Any(a=>a.isPlaying),Is.False);
                Assert.That(instance.GetComponentsInChildren<MeshRenderer>(true),Is.Empty,"No native actor/player is started by this geometry fixture.");
                string output=Environment.GetEnvironmentVariable("ASTRAL_SHOP_STATIC_QA");
                if(!string.IsNullOrEmpty(output))
                {
                    Directory.CreateDirectory(output);
                    File.WriteAllText(Path.Combine(output,"Geometry.json"),new JObject { ["method"]="Actual ShopWindow + existing AuthoredHeightLayout; no binder requests, CFX player, purchases, sound or models.",
                        ["rows"]=rows,["notAcceptance"]="Static source/quad contract only; Root's actual scene and9s capture must separately verify visible pixels and animated highlights." }.ToString());
                }
            }
            finally { if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(host.gameObject); }
        }
    }
}
#endif
