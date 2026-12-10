#if UNITY_EDITOR
using AssetDatabase=global::AstralOath.Editor.NameAssetDb;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorAvatarOwner
    {
        [Test]
        public void ActualTowerBadgeFindsItsOwnerAcrossArtworkAndHiddenRebinding()
        {
            var original=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/HeroAvatar.prefab");
            var instance=Object.Instantiate(original);
            try
            {
                var root=(RectTransform)instance.transform;root.anchorMin=root.anchorMax=Vector2.one*.5f;root.sizeDelta=Vector2.one*126;
                var map=instance.GetComponent<BindingMap>();
                if(!instance.GetComponent<AuthoredHeightLayout>())
                {
                    // Test-owned future parent only: do not alter/re-save the original prefab.
                    var children=root.Cast<Transform>().ToArray();
                    var artwork=AnchorRenderScope.Box(root,"OwnerProbe",Vector2.one*126,Vector2.zero);
                    foreach(var child in children)child.SetParent(artwork,false);
                }
                using var owner=new AstralOath.Client.Core.BindingScope(default);
                var sprite=global::AstralOath.Editor.TestCharacterArt.Thumb("c1001");
                Assert.That(sprite,Is.Not.Null);
                var binder=new ArenaTowerBinder(view:null,locale:null,windows:null,list:null,clearTeam:null,inventory:null,
                    startBattle:null,characterArt:global::AstralOath.Editor.TestCharacterArt.Open(owner),home:null,simulation:null,shop:null,notice:_=>{});
                var method=typeof(ArenaTowerBinder).GetMethod("SetBadge",BindingFlags.Instance|BindingFlags.NonPublic);
                Assert.That(method,Is.Not.Null);var face=map.Require<Image>("face");
                Invoke("c1001",9,3,2);
                Assert.That(face.sprite,Is.SameAs(sprite));Assert.That(map.gameObject.activeSelf,Is.True);
                Assert.That(map.Require<BindingMap>("level").Require<GameText>("value").text,Is.EqualTo("09"));
                Assert.That(map.Require<Image>("star2").enabled,Is.True);Assert.That(map.Require<Image>("star3").enabled,Is.False);
                Invoke(null,0,0,0);Assert.That(map.gameObject.activeSelf,Is.False);
                Invoke("c1001",60,6,0);Assert.That(map.gameObject.activeSelf,Is.True,"Nearest avatar lookup must include inactive ancestors when a pooled row is rebound.");
                Assert.That(map.Require<BindingMap>("level").Require<GameText>("value").text,Is.EqualTo("60"));
                Assert.That(map.Require<Image>("star5").enabled,Is.True);
                void Invoke(string id,int level,int grade,int awakened)=>Assert.DoesNotThrow(
                    ()=>method.Invoke(binder,new object[]{owner,face,id,level,grade,awakened}),
                    "The actual SetBadge must own the same BindingMap across the added artwork parent and hide/rebind cycle.");
            }
            finally{Object.DestroyImmediate(instance);}
        }

        [Serializable] sealed class Labels{public Label[] rows;}
        [Serializable] sealed class Label{public string key,text;}

        [UnityTest]
        public IEnumerator ActualTowerFactoryKeepsEachAvatarHelperInsideItsFittedSquare()
        {
            // Invoke the real unsaved 2D factory, not the broad GenerateTowerShop entry.
            // A dedicated scene owns every temporary object even if the factory throws midway.
            var editor=typeof(AstralOath.Editor.ArenaUiBuilder);
            var factory=editor.GetMethod("BuildArenaTower",BindingFlags.Static|BindingFlags.NonPublic);
            var fontField=editor.GetField("font",BindingFlags.Static|BindingFlags.NonPublic);
            var labelsField=editor.GetField("labels",BindingFlags.Static|BindingFlags.NonPublic);
            Assert.That(factory,Is.Not.Null);Assert.That(fontField,Is.Not.Null);Assert.That(labelsField,Is.Not.Null);
            var previousFont=fontField.GetValue(null);var previousLabels=labelsField.GetValue(null);
            var previousScene=SceneManager.GetActiveScene();var ownedScene=SceneManager.CreateScene("AvatarFactory");
            Exception failure=null;
            try
            {
                SceneManager.SetActiveScene(ownedScene);
                fontField.SetValue(null,AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/EpicSeven.asset"));
                string config=Path.Combine(Application.dataPath,"Game/Modules/Arena/Configs/ArenaZhHans.json");
                labelsField.SetValue(null,JsonUtility.FromJson<Labels>(File.ReadAllText(config)).rows.ToDictionary(r=>r.key,r=>r.text));
                var built=(GameObject)factory.Invoke(null,null);
                var row=built.GetComponent<BindingMap>().Require<GameObject>("row").GetComponent<BindingMap>();
                for(int i=0;i<4;i++)
                {
                    var face=row.Require<Image>("portrait"+i);var avatar=face.GetComponentInParent<BindingMap>(true);
                    Assert.That(avatar,Is.Not.Null);
                    var slot=(RectTransform)avatar.transform.parent;
                    Assert.That(slot.parent.GetComponent<AspectRatioFitter>(),Is.Not.Null,"The slot belongs directly to the fitted square.");
                    Assert.That(slot.anchorMin,Is.EqualTo(Vector2.zero));Assert.That(slot.anchorMax,Is.EqualTo(Vector2.one));
                    Assert.That(slot.sizeDelta,Is.EqualTo(Vector2.zero),"New face.parent.parent depth may not leave the old126 helper floating inside a resized square.");
                    Assert.That(avatar.Require<GameObject>("stars").activeSelf,Is.False,"The Tower row retains its source hidden-star state.");
                }
            }
            catch(Exception error){failure=error;}
            finally
            {
                fontField.SetValue(null,previousFont);labelsField.SetValue(null,previousLabels);
                if(previousScene.IsValid())SceneManager.SetActiveScene(previousScene);
            }
            yield return SceneManager.UnloadSceneAsync(ownedScene);
            Assert.That(failure,Is.Null,"The real Tower factory must retain its parent/BindingMap ownership after the shared avatar adds an artwork layer.");
        }
    }
}
#endif
