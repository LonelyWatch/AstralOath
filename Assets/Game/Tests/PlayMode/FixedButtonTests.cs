#if UNITY_EDITOR
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class FixedButtonTests
    {
        [Test]
        public void FixedSourceButtonRootsUseCenterPointAnchors()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_FIXED_BUTTON_QA");Assert.That(string.IsNullOrWhiteSpace(folder),Is.False);string file=Path.Combine(folder,"Scope.json");Assert.That(Hash(file),Is.EqualTo("c988036a554ab27b7449b86caf2a670727784decf1515a80e3c77ece12c45cb7"));var spec=JObject.Parse(File.ReadAllText(file));Assert.That(Hash((string)spec["before"]["manifest"]),Is.EqualTo("40435772c5bee37e8a9398620950f5a1b31794e6a28d996105a1bb169a3b3bc9"));Assert.That(spec["targets"].Count(),Is.EqualTo(15));
            var roots=spec["targets"].Select(t=>
            {
                var source=AssetDatabase.LoadAssetAtPath<GameObject>((string)t["asset"]);Assert.That(source,Is.Not.Null);Transform node=source.transform;foreach(int index in ((JArray)t["address"]).Values<int>()){Assert.That(index,Is.LessThan(node.childCount));node=node.GetChild(index);}Assert.That(PathOf(node,source.transform),Is.EqualTo((string)t["path"]));var button=node.GetComponent<GameButton>();Assert.That(button,Is.Not.Null);var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(button);if(!original)original=button;Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id),Is.True);Assert.That(guid+":"+id.ToString(CultureInfo.InvariantCulture),Is.EqualTo((string)t["sourceButtonIdentity"]));
                var root=(RectTransform)node;var parent=(RectTransform)root.parent;Assert.That(parent.anchorMin,Is.EqualTo(parent.anchorMax),"Only positively proven native fixed parents are eligible");Assert.That(parent.GetComponent<AspectRatioFitter>(),Is.Null);Assert.That(parent.GetComponent<ContentSizeFitter>(),Is.Null);Assert.That(parent.GetComponent<LayoutGroup>(),Is.Null);var size=t["parentSizes"][0];Assert.That(parent.sizeDelta.x,Is.EqualTo(size[0].Value<float>()));Assert.That(parent.sizeDelta.y,Is.EqualTo(size[1].Value<float>()));Assert.That(parent.rect.width,Is.EqualTo(size[0].Value<float>()));Assert.That(parent.rect.height,Is.EqualTo(size[1].Value<float>()));return root;
            }).ToArray();
            foreach(var root in roots){Assert.That(root.anchorMin,Is.EqualTo(Vector2.one*.5f),"Frozen15 fixed-parent source roots must express center ownership: "+root.name);Assert.That(root.anchorMax,Is.EqualTo(Vector2.one*.5f),root.name);}
        }
        static string PathOf(Transform node,Transform root){var names=new System.Collections.Generic.Stack<string>();for(;node!=root;node=node.parent)names.Push(node.name);names.Push(root.name);return string.Join("/",names);}
        static string Hash(string file){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(file))).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
#endif
