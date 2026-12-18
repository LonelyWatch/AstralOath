#if UNITY_EDITOR
using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class AnchorRosterTests
    {
        const string Path="Assets/Game/Common/Res/Prefab/HeroRosterCard.prefab";

        [TestCase("HeroRosterCard")]
        [TestCase("TeamFormation")]
        public void RepresentativeAndFavoriteRemainLegibleOnBrightPortraits(string page)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/"+page+".prefab");
            var map=prefab.GetComponent<BindingMap>();
            if(page=="TeamFormation")map=map.Require<GameObject>("row").GetComponent<BindingMap>();
            var crown=map.Require<Image>("representative");
            var outline=crown.GetComponent<Outline>();
            Assert.That(outline,Is.Not.Null);
            Assert.That(outline.effectColor.grayscale,Is.LessThan(.2f));
            Assert.That(outline.useGraphicAlpha,Is.True);
            var plate=map.Require<Image>("favoritePlate");
            Assert.That(plate.material.name,Is.EqualTo("FavoriteTint"));
            Assert.That(plate.raycastTarget || crown.raycastTarget,Is.False);
        }

        [Test]
        public void SharedWideCardControlsUseTheDeclared361By112DesignSpace()
        {
            Assert.That(AssetDatabase.AssetPathToGUID(Path),Is.EqualTo("15f320ebca263b143bdebd45eac7f78a"));
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Path);var map=prefab.GetComponent<BindingMap>();
            Assert.That(((RectTransform)prefab.transform).sizeDelta,Is.EqualTo(FocusedRosterScroll.CardSize));
            foreach(string key in new[]{"portrait","role","element","pickedIcon","bannedIcon"})
                Center(map.Require<Image>(key).rectTransform,key);
            foreach(string key in new[]{"name","state","rosterLevel","power","speed"})
                Center(map.Require<GameText>(key).rectTransform,key);
            foreach(var rect in prefab.GetComponentsInChildren<RectTransform>(true))
                foreach(float value in new[]{rect.anchorMin.x,rect.anchorMin.y,rect.anchorMax.x,rect.anchorMax.y})
                    Assert.That(new[]{0f,.5f,1f}.Any(point=>Mathf.Abs(point-value)<.00001f),Is.True,rect.name+" must express fixed design geometry or a standard fill.");
        }

        [Test]
        public void RuntimePortraitPowerAndSelectionKeepCanonicalAnchorsAndTheOriginalBounds()
        {
            var instance=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Path));
            try
            {
                var root=(RectTransform)instance.transform;root.anchorMin=root.anchorMax=Vector2.one*.5f;root.sizeDelta=FocusedRosterScroll.CardSize;
                var map=instance.GetComponent<BindingMap>();var card=new HeroRosterCard(map);
                foreach(string hero in new[]{"C1001L","C1004L","C1001L"})
                {
                    var portrait=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/CharacterPresentation/Res/Characters/"+hero.Substring(0,5)+"/Ui/Card/"+hero+".png");
                    Assert.That(portrait,Is.Not.Null);
                    foreach(int power in new[]{0,10,1234567})
                    {
                        card.DisplayPower("名字长度不同的英雄",portrait,null,null,6,power);card.Mark(true,true);
                        foreach(string key in new[]{"portrait","element","star0","star5","pickedIcon"})Center(map.Require<Image>(key).rectTransform,key);
                        var face=Bounds(map.Require<Image>("portrait").rectTransform,root);
                        Assert.That(face.width,Is.EqualTo(portrait.rect.width).Within(.01f));
                        Assert.That(face.xMax,Is.EqualTo(347).Within(.01f),"Changing source portrait widths retains the authored right edge.");
                        float elementX=power==0?45:power==10?56:111;
                        Assert.That(Bounds(map.Require<Image>("element").rectTransform,root).x,Is.EqualTo(elementX).Within(.01f));
                        Assert.That(Bounds(map.Require<Image>("star0").rectTransform,root).x,Is.EqualTo(elementX+33).Within(.01f));
                    }
                }
                var picked=Bounds(map.Require<Image>("pickedIcon").rectTransform,root);
                Assert.That(picked.x,Is.EqualTo(315.875f).Within(.01f));
                Assert.That(picked.y,Is.EqualTo(21.28f).Within(.01f));
                Assert.That(picked.width,Is.EqualTo(28.88f).Within(.01f));
                Assert.That(picked.height,Is.EqualTo(25.76f).Within(.01f));
            }
            finally{Object.DestroyImmediate(instance);}
        }

        static void Center(RectTransform rect,string key)
        {
            Assert.That(rect.anchorMin,Is.EqualTo(Vector2.one*.5f),key);
            Assert.That(rect.anchorMax,Is.EqualTo(Vector2.one*.5f),key);
        }

        static Rect Bounds(RectTransform rect,RectTransform parent)
        {
            var corners=new Vector3[4];rect.GetWorldCorners(corners);var local=corners.Select(point=>parent.InverseTransformPoint(point)).ToArray();
            return new Rect(local.Min(point=>point.x)-parent.rect.xMin,parent.rect.yMax-local.Max(point=>point.y),
                local.Max(point=>point.x)-local.Min(point=>point.x),local.Max(point=>point.y)-local.Min(point=>point.y));
        }
    }
}
#endif
