using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Dungeons;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SidebarSourceTests
    {
        const string Menu="Assets/Game/Modules/Dungeons/Res/Prefab/DungeonMenu.prefab";
        [TestCase(1920,1080)] [TestCase(2560,1080)] [TestCase(1920,1440)]
        public void AdjacentColumnsAndOriginalDividerCoverTheirBoundaryAtEveryViewport(int width,int height)
        {
            var prefab=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>(Menu);
            var root=Object.Instantiate(prefab);
            try
            {
                var outer=(RectTransform)root.transform;outer.sizeDelta=new Vector2(width,height);
                var map=root.GetComponent<BindingMap>();
                var stages=map.Require<GameObject>("stagePanel").transform;
                var middle=Bounds(outer,(RectTransform)stages.Find("Difficulties"));
                var right=Bounds(outer,(RectTransform)stages.Find("Types"));
                // Source fields touch within1px; the original4px bar6 covers it.
                Assert.That(right.xMin-middle.xMax,Is.InRange(-.01f,1.51f),"Separate rounded windows leave a visible gap instead of one joined sidebar.");
                Assert.That(right.xMax,Is.EqualTo(width*.5f).Within(.01f),"The right sidebar follows the viewport edge.");
                Assert.That(right.yMin,Is.EqualTo(-height*.5f).Within(.01f));
                Assert.That(right.yMax,Is.EqualTo(height*.5f-99).Within(.01f));
                var scroll=Bounds(outer,map.Require<ScrollRect>("typeScroll").GetComponent<RectTransform>());
                Assert.That(scroll.height,Is.EqualTo(height-99-100.5f).Within(.01f),"Original587px scroll window fills the available body below its heading.");
                Assert.That(scroll.yMin,Is.EqualTo(right.yMin).Within(.01f));
            }
            finally{Object.DestroyImmediate(root);}
        }

        [Test]
        public void TypeListUsesTheOriginalHorizontalPortraitCardsWithoutAnInnerCrop()
        {
            var prefab=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>(Menu);
            var map=prefab.GetComponent<BindingMap>();var card=map.Require<BindingMap>("typeTemplate");
            Assert.That(((RectTransform)card.transform).sizeDelta,Is.EqualTo(new Vector2(360,306)),"dungeon_period_bar.csb uses240x204, not a152-high strip.");
            Assert.That(card.GetComponentsInChildren<RectMask2D>(true),Is.Empty,"Original weekly PNGs already contain the rounded portrait silhouette; do not crop a vertical illustration.");
            var art=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset");
            foreach(string id in DungeonSelection.Categories.SelectMany(DungeonSelection.Types))
            {
                var sprite=art.TypeCard(id);Assert.That(sprite,Is.Not.Null,id);
                Assert.That(sprite.rect.size,Is.EqualTo(new Vector2(233,200)),id+" must use the original weekly horizontal image rather than the290x522 elemental portrait.");
            }
            var image=card.Require<Image>("art");
            Assert.That(image.rectTransform.sizeDelta,Is.EqualTo(new Vector2(349.5f,300)));
            Assert.That(image.rectTransform.anchoredPosition,Is.EqualTo(new Vector2(2.25f,-13.5f)));
            var types=map.Require<GameObject>("stagePanel").transform.Find("Types");
            var left=(RectTransform)types.Find("HeadingRuleLeft");var right=(RectTransform)types.Find("HeadingRuleRight");
            Assert.That(left.pivot,Is.EqualTo(new Vector2(1,.5f)));
            Assert.That(right.pivot,Is.EqualTo(left.pivot));
            Assert.That(left.anchoredPosition,Is.EqualTo(new Vector2(-.75f,-99)));
            Assert.That(right.anchoredPosition,Is.EqualTo(new Vector2(-2.25f,-97.5f)));
            Assert.That(Quaternion.Angle(right.localRotation,Quaternion.Euler(0,0,180)),Is.LessThan(.01f));
            Assert.That(right.localScale,Is.EqualTo(Vector3.one),"Original second ornament rotates180 degrees rather than mirroring onlyX.");
        }

        static Rect Bounds(RectTransform root,RectTransform value)
        {
            Assert.That(value,Is.Not.Null);var corners=new Vector3[4];value.GetWorldCorners(corners);
            var low=(Vector2)root.InverseTransformPoint(corners[0]);var high=(Vector2)root.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(low.x,low.y,high.x,high.y);
        }
    }
}
