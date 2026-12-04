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

namespace AstralOath.Client.Tests
{
    public sealed class ResponsiveButtons
    {
        [Test]
        public void OriginalResponsiveButtonRootsExpressStandardLayoutOwnership()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_RESPONSE_BUTTON_QA");Assert.That(string.IsNullOrWhiteSpace(folder),Is.False);string file=Path.Combine(folder,"Scope.json");Assert.That(Hash(file),Is.EqualTo("445b3fa0bba2724f869ef1ee87107b3993aedc2123e0755512377aab80dad3d2"));var scope=JObject.Parse(File.ReadAllText(file));Assert.That(Hash((string)scope["originalBefore"]["manifest"]),Is.EqualTo((string)scope["originalBefore"]["sha256"]));Assert.That(Hash((string)scope["callbackBefore"]["manifest"]),Is.EqualTo((string)scope["callbackBefore"]["sha256"]));Assert.That(scope["targets"].Count(),Is.EqualTo(39));
            var targets=scope["targets"].Select(t=>
            {
                var source=AssetDatabase.LoadAssetAtPath<GameObject>((string)t["asset"]);Assert.That(source,Is.Not.Null);Transform node=source.transform;
                foreach(int index in ((JArray)t["address"]).Values<int>()){Assert.That(index,Is.LessThan(node.childCount));node=node.GetChild(index);}
                Assert.That(PathOf(node,source.transform),Is.EqualTo((string)t["nodePath"]));var button=node.GetComponent<GameButton>();Assert.That(button,Is.Not.Null);var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(button);if(!original)original=button;Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id),Is.True);Assert.That(guid+":"+id.ToString(CultureInfo.InvariantCulture),Is.EqualTo((string)t["sourceButtonIdentity"]));var local=PrefabUtility.GetCorrespondingObjectFromSourceAtPath((RectTransform)node,(string)t["asset"]);if(!local&&AssetDatabase.GetAssetPath(node)==(string)t["asset"])local=(RectTransform)node;Assert.That(local,Is.Not.Null);Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(local,out string ownGuid,out long ownId),Is.True);Assert.That(ownGuid,Is.EqualTo((string)t["assetGuid"]));Assert.That(ownId.ToString(CultureInfo.InvariantCulture),Is.EqualTo((string)t["persistentRectAlias"]),"Each distinct original source-specific instance must resolve independently");return (RectTransform)node;
            }).ToArray();
            foreach(var rect in targets)for(int axis=0;axis<2;axis++)Assert.That(Standard(rect.anchorMin[axis])&&Standard(rect.anchorMax[axis]),Is.True,"Original responsive button requires semantic standard anchors: "+PathOf(rect,rect.root));
        }
        static bool Standard(float value)=>value==0||value==.5f||value==1;
        static string PathOf(Transform node,Transform root){var names=new System.Collections.Generic.Stack<string>();for(;node!=root;node=node.parent)names.Push(node.name);names.Push(root.name);return string.Join("/",names);}
        static string Hash(string file){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(file))).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
#endif
