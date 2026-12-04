#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorPlayerOwner
    {
        [Test]
        public void PublicViewAndArenaArtKeepFlatBindingsDuringHiddenRebindAndReset()
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(AnchorPlayerRender.Source);var root=Object.Instantiate(source);
            try
            {
                var map=root.GetComponent<BindingMap>();var view=PlayerAvatar.FromInstance(root);
                var portrait=map.Require<Image>("portrait");var frame=map.Require<Image>("frame");var owner=map.Require<Image>("owner");var badge=map.Require<Image>("badge");
                var native=frame.sprite;var sprite=owner.sprite;Assert.That(sprite,Is.Not.Null);
                view.Set(sprite,sprite,true,sprite);Assert.That(portrait.sprite,Is.SameAs(sprite));Assert.That(frame.sprite,Is.SameAs(sprite));
                Assert.That(owner.gameObject.activeSelf,Is.True);Assert.That(badge.gameObject.activeSelf,Is.True);
                root.SetActive(false);((RectTransform)root.transform).sizeDelta=new Vector2(69.81f,70.47f);
                view.Set(null);root.SetActive(true);
                Assert.That(portrait.enabled,Is.False);Assert.That(frame.sprite,Is.SameAs(native));Assert.That(owner.gameObject.activeSelf,Is.False);Assert.That(badge.gameObject.activeSelf,Is.False);
                view.Set(sprite);Assert.That(portrait.enabled,Is.True);Assert.That(portrait.sprite,Is.SameAs(sprite));
                var arena=typeof(AstralOath.Client.Arena.ArenaTowerBinder).Assembly.GetType("AstralOath.Client.Arena.ArenaArt",true);
                var set=arena.GetMethod("SetAvatar",BindingFlags.Static|BindingFlags.NonPublic);Assert.That(set,Is.Not.Null);
                var player=Activator.CreateInstance(set.GetParameters()[1].ParameterType,true);
                set.Invoke(null,new object[]{map,player,true});Assert.That(portrait.enabled,Is.True);Assert.That(owner.gameObject.activeSelf,Is.True);
                set.Invoke(null,new object[]{map,null,false});Assert.That(portrait.enabled,Is.False);Assert.That(owner.gameObject.activeSelf,Is.False);
                set.Invoke(null,new object[]{map,player,false});Assert.That(portrait.enabled,Is.True);Assert.That(owner.gameObject.activeSelf,Is.False);
                Assert.That(map.Require<Image>("portrait"),Is.SameAs(portrait));Assert.That(map.Require<Image>("frame"),Is.SameAs(frame));
                Assert.That(portrait.GetComponentInParent<Mask>(true).showMaskGraphic,Is.False);
                Assert.That(root.GetComponentsInChildren<Image>(true).All(i=>!i.raycastTarget),Is.True);
            }
            finally{Object.DestroyImmediate(root);}
        }

        [UnityTest]
        public IEnumerator ActualCommonArenaAndDraftFactoriesKeepFixedInnerLayoutAtDynamicWidths()
        {
            var editor=typeof(AstralOath.Editor.ArenaUiBuilder);var flags=BindingFlags.Static|BindingFlags.NonPublic;
            var common=editor.Assembly.GetType("AstralOath.Editor.CommonUiPrefabs",true).GetMethod("BuildAvatar",flags);
            var avatar=editor.GetMethod("Avatar",flags);var arena=editor.GetMethod("ArenaAvatar",flags);var draft=editor.GetMethod("DraftHeaderAvatar",flags);
            Assert.That(common,Is.Not.Null);Assert.That(avatar,Is.Not.Null);Assert.That(arena,Is.Not.Null);Assert.That(draft,Is.Not.Null);
            bool fixedInternals=true;
            using(var scope=new AnchorRenderScope(new Vector2Int(1920,1080)))
            {
                foreach(float width in new[]{913f,1271f})
                {
                    var stage=AnchorRenderScope.Box(scope.Root.transform,"FactoryStage",new Vector2(width,181),Vector2.zero);
                    var basic=(GameObject)common.Invoke(null,null);basic.transform.SetParent(stage,false);
                    var normal=(BindingMap)avatar.Invoke(null,new object[]{stage,"DirectoryProbe",.012f,.30f,.075f,.54f});
                    var room=(BindingMap)arena.Invoke(null,new object[]{stage,"RoomProbe",.148f,.251f,.155f,.197f});
                    // The actual Draft helper currently reaches Plate directly below the avatar root.
                    // This call must continue working across the new artwork parent, without saving any page.
                    var profile=(BindingMap)draft.Invoke(null,new object[]{stage,"DraftProbe",1000f});
                    Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
                    var normalRect=(RectTransform)normal.transform;
                    Assert.That(normalRect.rect.width,Is.EqualTo(width*.075f).Within(.002f));Assert.That(normalRect.rect.height,Is.EqualTo(181*.54f).Within(.002f));
                    foreach(var map in new[]{basic.GetComponent<BindingMap>(),normal,room,profile})
                    {
                        fixedInternals&=AnchorPlayerRender.FixedInside(map);
                        Assert.That(map.Require<Image>("portrait").GetComponentInParent<Mask>(true),Is.Not.Null);
                        Assert.That(map.GetComponentsInChildren<Image>(true).All(i=>!i.raycastTarget),Is.True);
                    }
                    stage.sizeDelta=new Vector2(width*.81f,237f);Canvas.ForceUpdateCanvases();yield return null;
                    Assert.That(normalRect.rect.width,Is.EqualTo(width*.81f*.075f).Within(.003f));Assert.That(normalRect.rect.height,Is.EqualTo(237*.54f).Within(.003f));
                    foreach(var map in new[]{basic.GetComponent<BindingMap>(),normal,room,profile})
                        fixedInternals&=AnchorPlayerRender.FixedInside(map);
                    Object.DestroyImmediate(stage.gameObject);
                }
            }
            Assert.That(fixedInternals,Is.True,"Real BuildAvatar/Avatar/ArenaAvatar/DraftHeaderAvatar factories must emit the same fixed inner scheme; consumer row width/height remains real input.");
        }
    }
}
#endif
