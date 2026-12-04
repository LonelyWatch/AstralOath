#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorPlayerTests
    {
        const string Source="Assets/Game/Common/Res/Prefab/PlayerAvatar.prefab";
        const string Guid="71327706d39b11d429430a2fbaec4aba";
        [Serializable] sealed class Consumer { public string key,asset,relativePath,instanceFileID; }
        [Serializable] sealed class Style { public string asset,instance,target,key;public float[] size,position; }
        [Serializable] sealed class Check { public string path,mainSha256,metaSha256; }
        [Serializable] sealed class Contract { public string[] originalIds;public Consumer[] consumers,effectiveRoots;public Style[] styles;public Check[] checks; }
        static string Folder
        {
            get
            {
                var path=Environment.GetEnvironmentVariable("ASTRAL_PLAYER_AVATAR_QA");
                Assert.That(string.IsNullOrWhiteSpace(path),Is.False,"Set the explicit D-drive evidence folder before running this contract.");
                return path;
            }
        }
        static Contract Data=>JsonUtility.FromJson<Contract>(File.ReadAllText(Path.Combine(Folder,"Contract.json")));
        static string Full(string p)=>Path.GetFullPath(Path.Combine(Application.dataPath,"..",p));

        [Test]
        public void SourceArtworkUsesFixedDesignUnitsWithoutAssumingASquareConsumer()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Source);Assert.That(prefab,Is.Not.Null);
            var map=prefab.GetComponent<BindingMap>();var group=prefab.transform.Find("AvatarArtwork") as RectTransform;
            Assert.That(group,Is.Not.Null,"A fixed126 design group must preserve actual width and height independently, including non-square consumers.");
            Center((RectTransform)prefab.transform,Vector2.one*126,Vector2.zero);Center(group,Vector2.one*126,Vector2.zero);
            Assert.That(group.parent,Is.SameAs(prefab.transform));
            var portrait=map.Require<Image>("portrait");var clip=portrait.GetComponentInParent<Mask>(true);
            Center((RectTransform)clip.transform,Vector2.one*110,Vector2.zero);
            Center(group.Find("Plate") as RectTransform,Vector2.one*112,Vector2.zero);
            Center(map.Require<Image>("owner").rectTransform,new Vector2(30.24f,26.46f),new Vector2(-47.88f,49.77f));
            Center(map.Require<Image>("badge").rectTransform,Vector2.one*41.58f,new Vector2(52.29f,-35.91f));
            foreach(var image in prefab.GetComponentsInChildren<Image>(true))Assert.That(image.transform.IsChildOf(group),Is.True,image.name);
        }

        [Test]
        public void OriginalSourceIdsBindingsMaskSpritesAndInputContractRemainIntact()
        {
            var data=Data;Assert.That(AssetDatabase.AssetPathToGUID(Source),Is.EqualTo(Guid));
            var ids=Regex.Matches(File.ReadAllText(Full(Source)),@"(?m)^--- !u!\d+ &(-?\d+)").Cast<Match>().Select(x=>x.Groups[1].Value).ToArray();
            CollectionAssert.IsSubsetOf(data.originalIds,ids,"Preserve all28 concrete source object/component IDs.");
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Source);var map=prefab.GetComponent<BindingMap>();
            var original=File.ReadAllText(Path.Combine(Folder,"Before.prefab"));var current=File.ReadAllText(Full(Source));
            const string bindingId="2762277915711387900";
            Assert.That(Document(original,bindingId),Is.Not.Empty);
            Assert.That(Document(current,bindingId),Is.EqualTo(Document(original,bindingId)),"The original flat binding map may not change.");
            foreach(Match graphic in Regex.Matches(original,@"(?m)^--- !u!(?:114|222) &(-?\d+)"))
                Assert.That(Document(current,graphic.Groups[1].Value),Is.EqualTo(Document(original,graphic.Groups[1].Value)),"Keep every old Image/Mask/CanvasRenderer field and identity; preserveAspect must remain true.");
            var portrait=map.Require<Image>("portrait");Assert.That(portrait.GetComponentInParent<Mask>(true).showMaskGraphic,Is.False);
            Assert.That(SourceAssetKey.Of(map.Require<Image>("frame").sprite),Is.EqualTo("_hero_s_frame_enemy"));
            Assert.That(SourceAssetKey.Of(map.Require<Image>("owner").sprite),Is.EqualTo("cm_icon_etcleader"));
            Assert.That(map.Require<Image>("owner").gameObject.activeSelf,Is.False);Assert.That(map.Require<Image>("badge").gameObject.activeSelf,Is.False);
            Assert.That(prefab.GetComponentsInChildren<Image>(true).All(i=>!i.raycastTarget),Is.True);
        }

        [Test]
        public void AllTwentyOneDirectConsumersKeepOuterOwnersAndUseFixedInnerOverrides()
        {
            var data=Data;Assert.That(data.consumers.Length,Is.EqualTo(21));Assert.That(data.styles.Length,Is.EqualTo(8));
            foreach(var c in data.consumers)
            {
                var host=AssetDatabase.LoadAssetAtPath<GameObject>(c.asset);Assert.That(host,Is.Not.Null,c.asset);
                var avatar=host.transform.Find(c.relativePath);Assert.That(avatar,Is.Not.Null,c.relativePath);
                var map=avatar.GetComponent<BindingMap>();Assert.That(map,Is.Not.Null,c.key);
                var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(avatar.gameObject);
                Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(original)),Is.EqualTo(Guid),c.relativePath);
                var group=avatar.Find("AvatarArtwork") as RectTransform;Assert.That(group,Is.Not.Null,c.relativePath+" must inherit the fixed inner group.");
                Center(group,new Vector2(group.rect.width,126),Vector2.zero);
                foreach(var image in avatar.GetComponentsInChildren<Image>(true))
                {
                    if(!image.transform.IsChildOf(group))continue; // A consumer-owned MemberRank remains outside the source artwork.
                    Assert.That(FixedOrFill(image.rectTransform),Is.True,c.relativePath+"/"+image.name);
                }
                foreach(var style in data.styles.Where(x=>x.asset==c.asset&&x.instance==c.instanceFileID))
                {
                    var rect=style.key=="plate"?(RectTransform)group.Find("Plate"):style.key=="clip"?(RectTransform)map.Require<Image>("portrait").transform.parent:map.Require<Image>(style.key).rectTransform;
                    Center(rect,new Vector2(style.size[0]*group.rect.width/126,style.size[1]),new Vector2(style.position[0]*group.rect.width/126,style.position[1]));
                }
            }
            Assert.That(data.effectiveRoots.Length,Is.EqualTo(70),"Do not confuse21 direct source instances with the inherited equipment/slot closure.");
            foreach(var c in data.effectiveRoots)
            {
                var host=AssetDatabase.LoadAssetAtPath<GameObject>(c.asset);Assert.That(host,Is.Not.Null,c.asset);
                var avatar=string.IsNullOrEmpty(c.relativePath)?host.transform:host.transform.Find(c.relativePath);
                Assert.That(avatar,Is.Not.Null,c.relativePath);Assert.That(avatar.GetComponent<BindingMap>(),Is.Not.Null);
                var group=avatar.Find("AvatarArtwork");Assert.That(group,Is.Not.Null,c.asset+"/"+c.relativePath);
                foreach(var image in group.GetComponentsInChildren<Image>(true))Assert.That(FixedOrFill(image.rectTransform),Is.True,c.asset+"/"+c.relativePath+"/"+image.name);
            }
            AssertConsumerBytes(data);
        }

        [Test]
        public void EveryStyleProducerUsesFixedInnerReferenceParameters()
        {
            Assert.That(Regex.IsMatch(File.ReadAllText(Full("Assets/Game/Editor/ArenaUiBuilder.Layout.cs")),@"Place\(avatarFrame\.rectTransform,\s*-\.1475f"),Is.False,"Home profile frame must configure its fixed reference style.");
            Assert.That(Regex.IsMatch(File.ReadAllText(Full("Assets/Game/Editor/ArenaUiBuilder.GrowthBag.cs")),@"Place\(faceArt,\s*\.048f"),Is.False,"Penguin portrait must configure the fixed clip-local reference inset.");
            var header=File.ReadAllText(Full("Assets/Game/Editor/ArenaUiBuilder.DraftHeader.cs"));
            Assert.That(Regex.IsMatch(header,@"Place\(frame,\s*shift"),Is.False,"The real Draft header frame cannot restore the old fractional anchors.");
            Assert.That(Regex.IsMatch(header,@"avatar\.transform\.Find\(\s*(?:global::AstralOath\.Client\.Core\.NodeLabel\.Path\()?""Plate"""),Is.False,"The real Draft factory must resolve Plate through the new artwork owner.");
        }

        [Test]
        public void NarrowGeneratorsPreserveIdsAndOnlyRefreshFourExactConsumerStyles()
        {
            var assembly=typeof(AstralOath.Editor.ArenaUiBuilder).Assembly;
            var common=assembly.GetType("AstralOath.Editor.CommonUiPrefabs",true);
            var generate=common.GetMethod("GeneratePlayerAvatar",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic);
            var refresh=typeof(AstralOath.Editor.ArenaUiBuilder).GetMethod("RefreshPlayerAvatarOverrides",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic);
            Assert.That(generate,Is.Not.Null,"Require a narrow in-place source generator; GenerateArenaControls also rewrites unrelated buttons/fonts.");
            Assert.That(refresh,Is.Not.Null,"Refresh four existing Frame/Portrait overrides in-place; do not regenerate three whole pages.");
            Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(Source).transform.Find("AvatarArtwork"),Is.Not.Null,"Record genuine Before and get RED before using the new generators.");
            var protectedPaths=new[]{"ConfirmButton","CancelButton","ChoicePopup","InfoPanel","SkillEffectPanel"}.Select(x=>"Assets/Game/Common/Res/Prefab/"+x+".prefab")
                .Concat(new[]{"Assets/Game/Common/Res/Fonts/EpicSeven.asset",Source+".meta"}).SelectMany(x=>x.EndsWith(".meta")?new[]{x}:new[]{x,x+".meta"}).ToArray();
            var hashes=protectedPaths.Select(x=>Hash(Full(x))).ToArray();var data=Data;
            for(int pass=0;pass<2;pass++)
            {
                generate.Invoke(null,null);refresh.Invoke(null,null);AssertConsumerBytes(data);
                for(int i=0;i<hashes.Length;i++)Assert.That(Hash(Full(protectedPaths[i])),Is.EqualTo(hashes[i]),protectedPaths[i]);
                var ids=Regex.Matches(File.ReadAllText(Full(Source)),@"(?m)^--- !u!\d+ &(-?\d+)").Cast<Match>().Select(x=>x.Groups[1].Value).ToArray();
                CollectionAssert.IsSubsetOf(data.originalIds,ids);Assert.That(AssetDatabase.AssetPathToGUID(Source),Is.EqualTo(Guid));
            }
        }

        static void AssertConsumerBytes(Contract data)
        {
            foreach(var check in data.checks)
            {
                Assert.That(Hash(Full(check.path+".meta")),Is.EqualTo(check.metaSha256),check.path+" meta");
                if(check.path==Source)continue;
                var old=File.ReadAllText(Path.Combine(Folder,"SourceBefore",check.path));var current=File.ReadAllText(Full(check.path));
                foreach(var style in data.styles.Where(x=>x.asset==check.path)){old=Normalize(old,style);current=Normalize(current,style);}
                Assert.That(current,Is.EqualTo(old),check.path+" changed beyond the four declared inner rectangle override targets; outer owners must be preserved.");
            }
        }
        static string Normalize(string text,Style s)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            var layout=prefab.GetComponents<MonoBehaviour>().FirstOrDefault(c=>c&&c.GetType().Name=="PlayerAvatarLayout");
            string id=null;if(layout&&AssetDatabase.TryGetGUIDAndLocalFileIdentifier(layout,out string _,out long localId))id=localId.ToString();
            return Regex.Replace(text,@"(?ms)^--- !u!1001 &"+s.instance+@"\r?\n.*?(?=^--- |\z)",match=>
            {
                var body=Regex.Replace(match.Value,@"(?m)^    - target: \{fileID: "+s.target+", guid: "+Guid+@", type: 3\}\r?\n      propertyPath: m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta|Pivot)\.[xy]\r?\n      value:[^\r\n]*\r?\n      objectReference:[^\r\n]*\r?\n",string.Empty);
                string fields=s.key=="frame"?@"frameSize\.[xy]|framePosition\.[xy]":s.key=="plate"?"plateSize":s.key=="clip"?"clipSize":"portraitInset";
                if(id!=null)body=Regex.Replace(body,@"(?m)^    - target: \{fileID: "+id+", guid: "+Guid+@", type: 3\}\r?\n      propertyPath: (?:"+fields+@")\r?\n      value:[^\r\n]*\r?\n      objectReference:[^\r\n]*\r?\n",string.Empty);
                return body;
            });
        }
        static string Document(string text,string id)=>string.Join("\n",Regex.Match(text,@"(?ms)^--- !u!\d+ &"+id+@"\r?\n.*?(?=^--- |\z)").Value.Replace("\r\n","\n").Split('\n').Select(x=>x.TrimEnd()));
        static string Hash(string path){using(var algorithm=SHA256.Create())return BitConverter.ToString(algorithm.ComputeHash(File.ReadAllBytes(path))).Replace("-",string.Empty).ToLowerInvariant();}
        static bool FixedOrFill(RectTransform r)=>r.anchorMin==Vector2.one*.5f&&r.anchorMax==r.anchorMin||r.anchorMin==Vector2.zero&&r.anchorMax==Vector2.one&&r.sizeDelta.sqrMagnitude<.0001f;
        static void Center(RectTransform r,Vector2 size,Vector2 position)
        {
            Assert.That(r,Is.Not.Null);Assert.That(r.anchorMin,Is.EqualTo(Vector2.one*.5f));Assert.That(r.anchorMax,Is.EqualTo(r.anchorMin));
            Assert.That(Vector2.Distance(r.sizeDelta,size),Is.LessThan(.003f));Assert.That(Vector2.Distance(r.anchoredPosition,position),Is.LessThan(.003f));
        }
    }
}
#endif
