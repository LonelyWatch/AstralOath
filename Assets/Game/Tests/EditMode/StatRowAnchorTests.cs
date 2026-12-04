using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using NUnit.Framework;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class StatRowAnchorTests
    {
        const string RowPath="Assets/Game/Common/Res/Prefab/EquipmentStatRow.prefab";
        const string HomePath="Assets/Game/Modules/Home/Res/Prefab/";
        static readonly string[] Entries={"HeroInventory","SingleSlotEquipment","EquipmentReview"};
        // Hero also contains the other two nested owning pages: 28+18+18.
        // 64 unique authored rows therefore appear 100 times over all entries.
        static readonly int[] Counts={64,18,18};

        [Test]
        public void SharedColumnsUseAnExplicitBuiltInLayout()
        {
            var row=AssetDatabase.LoadAssetAtPath<GameObject>(RowPath);
            Assert.That(row.GetComponent<HorizontalLayoutGroup>(),Is.Not.Null,
                "The dynamic text columns need a layout owner, not arbitrary fractional text anchors or a fixed 465-wide migration.");
        }

        [TestCase("HeroInventory",64)]
        [TestCase("SingleSlotEquipment",18)]
        [TestCase("EquipmentReview",18)]
        public void EveryActualEntryUsesOrdinaryTextAnchors(string entry,int count)
        {
            using var fixture=new Page(entry,1920);
            Assert.That(fixture.Rows.Length,Is.EqualTo(count));
            foreach(var row in fixture.Rows)foreach(string key in new[]{"label","value"})
            {
                var rect=row.Require<GameText>(key).rectTransform;
                foreach(float coordinate in new[]{rect.anchorMin.x,rect.anchorMin.y,rect.anchorMax.x,rect.anchorMax.y})
                    Assert.That(new[]{0f,.5f,1f}.Any(value=>Mathf.Abs(coordinate-value)<.000001f),Is.True,
                        entry+"/"+PathOf(row.transform)+"/"+key+" has a nonstandard anchor "+coordinate);
            }
        }

        [TestCase(1920f)]
        [TestCase(2464f)]
        [TestCase(1280f)]
        public void ActualParentDimensionsKeepAllFourAuthoredColumnPolicies(float width)
        {
            var rows=new JArray();var policies=new Dictionary<string,int>();
            for(int asset=0;asset<Entries.Length;asset++)
            {
                using var fixture=new Page(Entries[asset],width);
                Assert.That(fixture.Rows.Length,Is.EqualTo(Counts[asset]));
                foreach(var row in fixture.Rows)
                {
                    string owner=OwnerKey(fixture.Root,row);
                    string policy=Policy(owner);
                    policies[policy]=policies.TryGetValue(policy,out int count)?count+1:1;
                    var expected=Ranges(policy);
                    var rect=(RectTransform)row.transform;
                    var label=row.Require<GameText>("label");var value=row.Require<GameText>("value");
                    Check(rect,label.rectTransform,expected[0],expected[1]);
                    Check(rect,value.rectTransform,expected[2],expected[3]);
                    if(policy=="Preview")Assert.That(label.gameObject.activeSelf,Is.False);
                    rows.Add(new JObject{["entry"]=Entries[asset],["path"]=PathOf(row.transform),["ownerKey"]=owner,["policy"]=policy,
                        ["width"]=rect.rect.width,["height"]=rect.rect.height,["lossyScale"]=new JArray(rect.lossyScale.x,rect.lossyScale.y),
                        ["label"]=TextInfo(rect,label),["value"]=TextInfo(rect,value)});
                }
            }
            string output=Environment.GetEnvironmentVariable("ASTRAL_STAT_ROW_QA");
            if(!string.IsNullOrWhiteSpace(output))
            {
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output,"Rows"+(int)width+".json"),new JObject{["viewportWidth"]=width,["viewportHeight"]=1080,
                    ["scope"]="Actual three prefab hierarchies after layout; styles/hidden preview retained; no game Binder/network/art loaded.",
                    ["policies"]=JObject.FromObject(policies),["rows"]=rows}.ToString());
            }
            Assert.That(policies["Default"],Is.EqualTo(83));Assert.That(policies["Current"],Is.EqualTo(8));
            Assert.That(policies["Preview"],Is.EqualTo(8));Assert.That(policies["MainIcon"],Is.EqualTo(1));
        }

        [TestCase(320f,36f)]
        [TestCase(465f,42f)]
        [TestCase(702f,63f)]
        public void SharedColumnsFollowAvailableWidthInsteadOfFreezing465(float width,float height)
        {
            var row=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(RowPath));
            try
            {
                var rect=(RectTransform)row.transform;rect.sizeDelta=new Vector2(width,height);
                LayoutRebuilder.ForceRebuildLayoutImmediate(rect);var map=row.GetComponent<BindingMap>();
                Check(rect,map.Require<GameText>("label").rectTransform,0,.69f);
                Check(rect,map.Require<GameText>("value").rectTransform,.7f,1);
            }
            finally{Object.DestroyImmediate(row);}
        }

        [Test]
        public void ConcreteSourceTextAndBindingsKeepTheirPersistentIdentity()
        {
            var map=AssetDatabase.LoadAssetAtPath<GameObject>(RowPath).GetComponent<BindingMap>();
            string guid;long id;
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(map.Require<GameText>("label"),out guid,out id),Is.True);
            Assert.That(guid,Is.EqualTo("547ecd903ec91a2449df984a4a9a2df0"));Assert.That(id,Is.EqualTo(1213032122846457783L));
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(map.Require<GameText>("value"),out guid,out id),Is.True);
            Assert.That(guid,Is.EqualTo("547ecd903ec91a2449df984a4a9a2df0"));Assert.That(id,Is.EqualTo(5115662644269868362L));
            Assert.That(new SerializedObject(map).FindProperty("entries").arraySize,Is.EqualTo(2));
        }

        [Test]
        public void SharedRowKeepsLegacyPreferredHeightWhenParentHasSpareSpace()
        {
            var parent=new GameObject("StatHeightProbe",typeof(RectTransform),typeof(VerticalLayoutGroup));
            try
            {
                var surface=(RectTransform)parent.transform;surface.sizeDelta=new Vector2(500,300);
                var vertical=parent.GetComponent<VerticalLayoutGroup>();
                vertical.childControlWidth=vertical.childControlHeight=true;
                vertical.childForceExpandWidth=true;vertical.childForceExpandHeight=false;
                var row=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(RowPath),surface);
                // Existing equipment lists supply their own preferred height and leave
                // flexibleHeight unset. The row's inner column owner must not fill the list.
                var legacy=row.AddComponent<LayoutElement>();
                legacy.preferredHeight=36;legacy.flexibleHeight=-1;legacy.layoutPriority=1;
                LayoutRebuilder.ForceRebuildLayoutImmediate(surface);Canvas.ForceUpdateCanvases();
                Assert.That(((RectTransform)row.transform).rect.height,Is.EqualTo(36).Within(.003f),
                    "A column HLayout may fill the row internally without advertising extra vertical flexibility to its parent list.");
            }
            finally{Object.DestroyImmediate(parent);}
        }

        [Test]
        public void SourceTextStyleHashesKeepTheirOriginalSerializedValues()
        {
            var map=AssetDatabase.LoadAssetAtPath<GameObject>(RowPath).GetComponent<BindingMap>();
            string yaml=File.ReadAllText(Path.GetFullPath(Path.Combine(Application.dataPath,"..",RowPath)));
            foreach(var item in new[]{("label",1213032122846457783L),("value",5115662644269868362L)})
            {
                Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(map.Require<GameText>(item.Item1),out string guid,out long id),Is.True);
                Assert.That(guid,Is.EqualTo("547ecd903ec91a2449df984a4a9a2df0"));Assert.That(id,Is.EqualTo(item.Item2));
                var document=Regex.Match(yaml,@"(?ms)^--- !u!114 &"+id+@"\r?\n.*?(?=^--- |\z)");
                var hash=Regex.Match(document.Value,@"(?m)^  m_TextStyleHashCode: (-?\d+)\r?$");
                Assert.That(hash.Success,Is.True,item.Item1+" must retain its original concrete serialized field.");
                Assert.That(int.Parse(hash.Groups[1].Value),Is.EqualTo(0),
                    item.Item1+" layout generation must restore the original serialized style hash after TMP layout queries.");
            }
        }

        sealed class Page:IDisposable
        {
            internal readonly GameObject Root;internal readonly BindingMap[] Rows;readonly GameObject surface;
            internal Page(string entry,float width)
            {
                surface=new GameObject("StatRowSurface",typeof(RectTransform));((RectTransform)surface.transform).sizeDelta=new Vector2(width,1080);
                Root=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HomePath+entry+".prefab"),surface.transform);
                var source=AssetDatabase.LoadAssetAtPath<GameObject>(RowPath);
                // Scene -> owning page prefab -> original nested Common row.
                // One-level source lookup stops at the page's nested object.
                Rows=Root.GetComponentsInChildren<BindingMap>(true).Where(map=>PrefabUtility.GetCorrespondingObjectFromOriginalSource(map.gameObject)==source).ToArray();
                foreach(var row in Rows)for(var parent=row.transform.parent;parent&&parent!=surface.transform;parent=parent.parent)parent.gameObject.SetActive(true);
                LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)Root.transform);Canvas.ForceUpdateCanvases();
            }
            public void Dispose(){if(surface)Object.DestroyImmediate(surface);}
        }
        static string OwnerKey(GameObject root,BindingMap row)
        {
            foreach(var map in root.GetComponentsInChildren<BindingMap>(true))
            {
                var entries=new SerializedObject(map).FindProperty("entries");
                for(int i=0;i<entries.arraySize;i++)
                {
                    var entry=entries.GetArrayElementAtIndex(i);
                    if(entry.FindPropertyRelative("component").objectReferenceValue==row)return entry.FindPropertyRelative("key").stringValue;
                }
            }
            throw new InvalidOperationException("No authored owner binding for "+PathOf(row.transform));
        }
        static string Policy(string key)=>key.StartsWith("manageCurrent_",StringComparison.Ordinal)?"Current":
            key.StartsWith("managePreview_",StringComparison.Ordinal)?"Preview":key=="manageItemStat0"?"MainIcon":"Default";
        static float[] Ranges(string profile)=>profile=="Current"?new[]{.14f,.65f,.64f,1f}:
            profile=="Preview"?new[]{.14f,.65f,.125f,.485f}:profile=="MainIcon"?new[]{.1f,.7f,.7f,1f}:new[]{0f,.69f,.7f,1f};
        static float[] LocalBounds(RectTransform row,RectTransform child)
        {
            var corners=new Vector3[4];child.GetWorldCorners(corners);var local=corners.Select(p=>(Vector2)row.InverseTransformPoint(p)).ToArray();
            return new[]{local.Min(p=>p.x)-row.rect.xMin,local.Max(p=>p.x)-row.rect.xMin,local.Min(p=>p.y)-row.rect.yMin,local.Max(p=>p.y)-row.rect.yMin};
        }
        static void Check(RectTransform row,RectTransform child,float left,float right)
        {
            var box=LocalBounds(row,child);
            Assert.That(box[0],Is.EqualTo(row.rect.width*left).Within(.003f),PathOf(child));
            Assert.That(box[1],Is.EqualTo(row.rect.width*right).Within(.003f),PathOf(child));
            Assert.That(box[2],Is.EqualTo(0).Within(.003f),PathOf(child));
            Assert.That(box[3],Is.EqualTo(row.rect.height).Within(.003f),PathOf(child));
        }
        static JObject TextInfo(RectTransform row,GameText text)=>new JObject{
            ["bounds"]=new JArray(LocalBounds(row,text.rectTransform)),["activeSelf"]=text.gameObject.activeSelf,
            ["fontSize"]=text.fontSize,["fontStyle"]=text.fontStyle.ToString(),["autoSize"]=text.enableAutoSizing,
            ["fontMin"]=text.fontSizeMin,["fontMax"]=text.fontSizeMax,["alignment"]=text.alignment.ToString(),
            ["font"]=AssetDatabase.GetAssetPath(text.font),["material"]=AssetDatabase.GetAssetPath(text.fontSharedMaterial),
            ["color"]=new JArray(text.color.r,text.color.g,text.color.b,text.color.a)};
        static string PathOf(Transform item)=>item.parent?PathOf(item.parent)+"/"+item.name:item.name;
    }
}
