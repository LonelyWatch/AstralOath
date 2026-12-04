#if UNITY_EDITOR
using System;
using System.Collections.Generic;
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

namespace AstralOath.Client.Tests
{
    public sealed class CaptionAnchorTests
    {
        [Test]
        public void AllSeventeenOriginalCaptionAndPriceInstancesUseStandardAnchors()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_CAPTION_QA");Assert.That(string.IsNullOrWhiteSpace(folder),Is.False);string file=Path.Combine(folder,"Scope.json");Assert.That(Hash(file),Is.EqualTo("58534183d80087936cfeaba631edabf4ed9e25e7841ab9878b172752afbeb9f5"));var spec=JObject.Parse(File.ReadAllText(file));Assert.That(Hash((string)spec["originalBefore"]["manifest"]),Is.EqualTo((string)spec["originalBefore"]["sha256"]));Assert.That(spec["coveredTargets"].Count(),Is.EqualTo(17));Assert.That(spec["physicalTargets"].Count(),Is.EqualTo(11));
            var assets=new Dictionary<string,GameObject>();var identities=new HashSet<string>();var targets=new List<RectTransform>();
            foreach(var t in spec["coveredTargets"])
            {
                string asset=(string)t["asset"];if(!assets.TryGetValue(asset,out var source)){source=AssetDatabase.LoadAssetAtPath<GameObject>(asset);assets.Add(asset,source);}Assert.That(source,Is.Not.Null);Transform node=source.transform;foreach(int index in ((JArray)t["address"]).Values<int>()){Assert.That(index,Is.LessThan(node.childCount));node=node.GetChild(index);}Assert.That(PathOf(node,source.transform),Is.EqualTo((string)t["nodePath"]));var rect=(RectTransform)node;
                var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);if(!original)original=rect;Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string originalGuid,out long originalId),Is.True);Assert.That(originalGuid+":"+originalId.ToString(CultureInfo.InvariantCulture),Is.EqualTo((string)t["originalRectIdentity"]));
                var local=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(rect,asset);if(!local&&AssetDatabase.GetAssetPath(rect)==asset)local=rect;Assert.That(local,Is.Not.Null);Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(local,out string guid,out long id),Is.True);Assert.That(guid,Is.EqualTo((string)t["assetGuid"]));Assert.That(id.ToString(CultureInfo.InvariantCulture),Is.EqualTo((string)t["derivedLocalRectId"]));Assert.That(identities.Add(guid+":"+id),Is.True,"Each distinct original effective instance must be resolved independently");
                if(t["hlg"].Any()){var native=rect.parent.GetComponent<HorizontalLayoutGroup>();Assert.That(native,Is.Not.Null);Assert.That(native.enabled,Is.False,"Saved disabled HLG is owned layout, not a canonical exemption");}
                var button=rect.GetComponentInParent<GameButton>(true);Assert.That(button,Is.Not.Null);var controller=button.GetComponent<ButtonDefaultLayout>();
                if((string)t["group"]!="Local"){Assert.That(controller,Is.Not.Null);Assert.That(controller.OwnsDefault,Is.True);}else if(controller)Assert.That(controller.OwnsDefault,Is.False,"Explicit local ownership must retain its opt-out");
                targets.Add(rect);
            }
            Assert.That(identities.Count,Is.EqualTo(17));
            foreach(var rect in targets)foreach(float value in new[]{rect.anchorMin.x,rect.anchorMin.y,rect.anchorMax.x,rect.anchorMax.y})Assert.That(value==0||value==.5f||value==1,Is.True,"Original caption/price layout must express standard ownership: "+rect.name);
        }
        static string PathOf(Transform node,Transform root){var names=new Stack<string>();for(;node!=root;node=node.parent)names.Push(node.name);names.Push(root.name);return string.Join("/",names);}
        static string Hash(string file){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(file))).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
#endif
