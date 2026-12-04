#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorAvatarTests
    {
        const string Path="Assets/Game/Common/Res/Prefab/HeroAvatar.prefab";
        const string Guid="4555729892a9d08438d32554f911def3";
        const string RootId="6547624197573702295";
        const string OriginalIds="471305090025730418,4686816662843156407,1851435717986969116,8205186439775118411,537888444699854276,5704234793174282560,4782834711852504633,8093100560357973743,1062296769510496524,5081300088354544811,6161527767303977182,1623030141326492399,1575340346873126268,3383490631591673971,8940625432652633333,3277996146563413028,1742944602997506618,1922979774404467310,215584395354907306,7830450080831037389,4459924794578950034,3908737800315395971,8079629325369261249,867401795619023763,4745523883728664098,7619057042303206400,3155936150541252104,5315494531680987361,5327674396075318083,6547624197573702295,7486999025639862030,5351548920475284028,8801494428673247623,2281043856300931223,1158974555851479171,5359157455284238913,4361796123836308116,5328749916194449117,2769432675343588091,6065752736342910325,1940289201868783122,428723909450663641,4129261978797192817,6165794570078324837,5437748277963053107,6760555487763236216,6850353518481089681,4179228649852637650,5809460811062162045,7854051885173910130,6744437318592713267,7882860765609144189,8503882438998164028,8147929148263280401,1319579960721054429,4803515468029553074";

        [Test]
        public void InnerArtworkAndNestedLevelUseTheDeclaredFixedDesignGroup()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Path);var map=prefab.GetComponent<BindingMap>();
            Assert.That(AssetDatabase.AssetPathToGUID(Path),Is.EqualTo(Guid));
            var layout=prefab.GetComponent<AuthoredHeightLayout>();Assert.That(layout,Is.Not.Null,"The shared avatar needs one uniformly scaled126 design group.");
            Center((RectTransform)prefab.transform,new Vector2(126,126),Vector2.zero);
            var group=(RectTransform)new SerializedObject(layout).FindProperty("content").objectReferenceValue;
            Assert.That(layout.AuthoredHeight,Is.EqualTo(126));Center(group,new Vector2(126,126),Vector2.zero);
            Assert.That(group.parent,Is.SameAs(prefab.transform));
            foreach(string key in new[]{"face","role"})Assert.That(map.Require<Image>(key).transform.parent,Is.SameAs(group));
            Center(map.Require<Image>("face").rectTransform,new Vector2(112.14f,112.14f),Vector2.zero);
            Center(map.Require<Image>("role").rectTransform,new Vector2(39.69f,39.69f),new Vector2(-46.431f,40.005f));
            var level=map.Require<BindingMap>("level");
            Assert.That(level.transform.parent,Is.SameAs(group));
            Center((RectTransform)level.transform,new Vector2(44.982f,38.052f),new Vector2(44.415f,39.06f));
            var rail=(RectTransform)map.Require<GameObject>("stars").transform;
            Center(rail,new Vector2(126,30.87f),new Vector2(0,-48.195f));
            for(int i=0;i<6;i++)Center(map.Require<Image>("star"+i).rectTransform,new Vector2(24.685714f,30.87f),new Vector2(-50.657143f+i*14.628571f,0));
        }

        [Test]
        public void OriginalBitmapStarsAndTheNestedBadgeRetainTheirIdentity()
        {
            var map=AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>();
            Assert.That(SourceAssetKey.Of(map.Require<Image>("gold").sprite),Is.EqualTo("cm_icon_star"));
            Assert.That(SourceAssetKey.Of(map.Require<Image>("awakened").sprite),Is.EqualTo("cm_icon_star_j"));
            var badge=map.Require<BindingMap>("level");
            var source=PrefabUtility.GetCorrespondingObjectFromOriginalSource(badge.gameObject);
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(source)),Is.EqualTo("29298427f3e0a6c40a9c9171473ed2a4"));
            var value=badge.Require<GameText>("value");
            Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(value.font)),Is.EqualTo("0651fa256f580e9459deea743c0cadc0"));
            Assert.That(value.fontStyle,Is.EqualTo(FontStyles.Normal));Assert.That(value.fontSize,Is.EqualTo(18.7f).Within(.001f));
            Assert.That(value.characterSpacing,Is.EqualTo((7.7f-16*.55f)/(18.7f*.01f)).Within(.001f));
            Assert.That(value.fontSharedMaterial,Is.SameAs(value.font.material));
        }

        [Test]
        public void AllSixteenReferencesKeepTheirOuterOwnersAndInheritTheFixedLevel()
        {
            // Read saved text only: never load full Home/Tower/Reward dependency graphs for a count.
            string[] hosts={"Assets/Game/Common/Res/Prefab/RewardNotice.prefab","Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab","Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"};
            int[] counts={1,13,1};int total=1;
            var innerIds=new[]{"4686816662843156407","1922979774404467310","6850353518481089681","5437748277963053107","5081300088354544811","3383490631591673971","3908737800315395971","4361796123836308116","1940289201868783122","8801494428673247623"};
            for(int i=0;i<hosts.Length;i++)
            {
                string text=File.ReadAllText(Full(hosts[i]));
                int count=Regex.Matches(text,@"m_SourcePrefab: \{fileID: 100100000, guid: "+Guid+@", type: 3\}").Count;
                Assert.That(count,Is.EqualTo(counts[i]),hosts[i]);total+=count;
                foreach(string block in Regex.Split(text,@"(?m)^--- !u!1001 &").Skip(1))
                {
                    if(!block.Split(new[]{"\n--- !u!"},StringSplitOptions.None)[0].Contains("m_SourcePrefab: {fileID: 100100000, guid: "+Guid))continue;
                    var properties=Regex.Matches(block.Split(new[]{"\n--- !u!"},StringSplitOptions.None)[0],@"target: \{fileID: "+RootId+@", guid: "+Guid+@", type: 3\}\s+propertyPath: (m_(?:AnchorMin|AnchorMax|Pivot|SizeDelta|AnchoredPosition)\.[xy])").Cast<Match>().Select(m=>m.Groups[1].Value).Distinct();
                    Assert.That(properties.Count(),Is.EqualTo(10),"Every outer root override is explicit, including equal-to-source fields.");
                }
                foreach(string id in innerIds)Assert.That(Regex.IsMatch(text,@"target: \{fileID: "+id+@", guid: "+Guid+@", type: 3\}\s+propertyPath: m_(?:AnchorMin|AnchorMax|SizeDelta)\.[xy]"),Is.False,"Unexpected consumer inner geometry requires its own closure: "+hosts[i]);
            }
            Assert.That(total,Is.EqualTo(16),"15 consumers plus the base; their15 inherited levels plus the base level are16 actual level roots.");
            var level=AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>().Require<BindingMap>("level");
            Assert.That(((RectTransform)level.transform).anchorMin,Is.EqualTo(Vector2.one*.5f),"All15 inherited levels must receive the same fixed base level root.");
        }

        [Test]
        public void NarrowGenerationPreservesOriginalFileIdsAndLeavesConsumersAndFontsUntouched()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            Assert.That(prefab.GetComponent<AuthoredHeightLayout>(),Is.Not.Null,"Record genuine old Before images and get RED before invoking the changed generator.");
            string[] untouched={"Assets/Game/Common/Res/Prefab/HeroLevelBadge.prefab","Assets/Game/Common/Res/Prefab/RewardNotice.prefab","Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab","Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab","Assets/Game/Common/Res/Fonts/WhiteDigits.asset"};
            var paths=untouched.SelectMany(p=>new[]{Full(p),Full(p)+".meta"}).Concat(new[]{Full(Path)+".meta"}).ToArray();
            var bytes=paths.Select(File.ReadAllBytes).ToArray();
            for(int pass=0;pass<2;pass++)
            {
                AstralOath.Editor.ArenaUiBuilder.GenerateHeroAvatar();
                var ids=Regex.Matches(File.ReadAllText(Full(Path)),@"(?m)^--- !u!\d+ &(-?\d+)").Cast<Match>().Select(m=>m.Groups[1].Value).ToArray();
                CollectionAssert.IsSubsetOf(OriginalIds.Split(','),ids,"Reparenting may not invalidate saved component IDs or nested source overrides.");
                for(int i=0;i<paths.Length;i++)CollectionAssert.AreEqual(bytes[i],File.ReadAllBytes(paths[i]),paths[i]);
                Assert.That(AssetDatabase.AssetPathToGUID(Path),Is.EqualTo(Guid));
            }
        }

        static string Full(string path)=>System.IO.Path.Combine(Application.dataPath,"..",path);
        static void Center(RectTransform rect,Vector2 size,Vector2 position)
        {
            Assert.That(rect.anchorMin,Is.EqualTo(Vector2.one*.5f));Assert.That(rect.anchorMax,Is.EqualTo(rect.anchorMin));
            Assert.That(rect.pivot,Is.EqualTo(Vector2.one*.5f));
            Assert.That(rect.sizeDelta.x,Is.EqualTo(size.x).Within(.002f));Assert.That(rect.sizeDelta.y,Is.EqualTo(size.y).Within(.002f));
            Assert.That(rect.anchoredPosition.x,Is.EqualTo(position.x).Within(.002f));Assert.That(rect.anchoredPosition.y,Is.EqualTo(position.y).Within(.002f));
        }
    }
}
#endif
