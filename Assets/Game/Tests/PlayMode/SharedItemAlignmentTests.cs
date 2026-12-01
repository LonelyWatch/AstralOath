#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;
using File = global::AstralOath.Editor.NameFiles;
#else
using File = global::System.IO.File;
#endif
#if UNITY_EDITOR
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SharedItemAlignmentTests
    {
        private static GameObject Clone(string name) => Object.Instantiate(
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/" + name + ".prefab"));

        [Test]
        public void HeroOverviewUsesTheSameActionAndSkillPrefabsInEverySlot()
        {
            var home=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var root=home.GetComponent<BindingMap>();
            foreach(string key in new[]{"skill","level","imprint","awakening"})
            {
                var button = root.Require<GameButton>("growthOpen"+key);
                var source = PrefabUtility.GetCorrespondingObjectFromSource(button.gameObject);
                Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(AssetDatabase.GetAssetPath(source)), Does.EndWith("/RoundActionButton.prefab"));
                Assert.That(button.GetComponent<BindingMap>().Require<Image>("icon").enabled, Is.True);
            }
            for(int i=0;i<3;i++)
            {
                var button = root.Require<GameButton>("heroGrowthSkill"+i);
                var source = PrefabUtility.GetCorrespondingObjectFromSource(button.gameObject);
                Assert.That(global::AstralOath.Editor.AssetNamePaths.Original(AssetDatabase.GetAssetPath(source)), Does.EndWith("/HeroSkillButton.prefab"));
                Assert.That(root.Require<Image>("heroGrowthSkillSoul"+i), Is.Not.Null);
            }
            Assert.That(root.Require<BindingMap>("overviewLevel").Require<GameText>("value").font.HasCharacter('/'),Is.True);
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void TrainingSkillArtworkCompensatesTransparentPaddingLikeTheSource(int index)
        {
            var inventory=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var growth=inventory.GetComponent<BindingMap>().Require<BindingMap>("growth");
            var instance=Object.Instantiate(growth.Require<GameButton>("skill"+index).gameObject);
            try
            {
                var root=(RectTransform)instance.transform;
                root.anchorMin=root.anchorMax=Vector2.zero;
                root.sizeDelta=new Vector2(100,100);
                var icon=instance.GetComponent<BindingMap>().Require<Image>("icon");
                icon.sprite=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/BattleScene/Res/Textures/Hud/Skills/sk_c1005_1.png");
                var rim=root.Find(global::AstralOath.Client.Core.NodeLabel.Path("skillRim"+index)).GetComponent<Image>();
                var selected=root.Find(global::AstralOath.Client.Core.NodeLabel.Path("skillSelection"+index)).GetComponent<Image>();
                root.ForceUpdateRectTransforms();

                // hud_skill.csb uses a 100-unit button. Its icon is deliberately
                // offset from the frame because the PNG's painted area is not
                // centered in its 82x84 transparent canvas.
                var iconRect=DrawnBounds(icon,root);
                var rimRect=DrawnBounds(rim,root);
                var selectedRect=DrawnBounds(selected,root);
                Assert.That(iconRect.width,Is.EqualTo(82f*1.25f).Within(.05f));
                Assert.That(iconRect.height,Is.EqualTo(84f*1.25f).Within(.05f));
                Assert.That(iconRect.center.x-root.rect.xMin,Is.EqualTo(54f).Within(.05f));
                Assert.That(iconRect.center.y-root.rect.yMin,Is.EqualTo(45f).Within(.05f));
                Assert.That(rimRect.center.x-root.rect.xMin,Is.EqualTo(50.5f).Within(.05f));
                Assert.That(rimRect.center.y-root.rect.yMin,Is.EqualTo(47.5f).Within(.05f));
                Assert.That(selectedRect.center.x-root.rect.xMin,Is.EqualTo(51f).Within(.05f));
                Assert.That(selectedRect.center.y-root.rect.yMin,Is.EqualTo(49f).Within(.05f));

                var paintedIcon=DrawnBounds(icon,root,OpaqueBounds(icon.sprite));
                var paintedRim=DrawnBounds(rim,root,OpaqueBounds(rim.sprite));
                var paintedSelection=DrawnBounds(selected,root,OpaqueBounds(selected.sprite));
                Assert.That(Vector2.Distance(paintedIcon.center,paintedRim.center),Is.LessThan(1.25f),
                    "Center the painted skill, not only the transparent Image rectangles.");
                Assert.That(Vector2.Distance(paintedSelection.center,paintedRim.center),Is.LessThan(1.25f));
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [TestCase(2464,1200)]
        [TestCase(1920,1200)]
        [TestCase(2464,900)]
        [TestCase(1920,900)]
        public void OverviewSkillsUseTheSourceSizeAndSpacingAtTheRecordedViewport(int viewportWidth,int viewportHeight)
        {
            var canvas=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Overview skill geometry"),typeof(RectTransform),typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;
            var canvasRect=(RectTransform)canvas.transform;
            canvasRect.sizeDelta=new Vector2(viewportWidth,viewportHeight);
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var instance=Object.Instantiate(prefab,canvas.transform,false);
            try
            {
                var root=(RectTransform)instance.transform;
                root.anchorMin=Vector2.zero;root.anchorMax=Vector2.one;
                root.offsetMin=root.offsetMax=Vector2.zero;
                var map=instance.GetComponent<BindingMap>();
                // Match the real roster + hero-tab entry: both surfaces are
                // saved inactive, and their height-driven fitter only lays out
                // while its ancestors are active in the hierarchy.
                map.Require<GameObject>("roster").SetActive(true);
                map.Require<GameObject>("growthOverview").SetActive(true);
                Assert.That(map.Require<Image>("heroGrowthSkillArt0").gameObject.activeInHierarchy,Is.True);
                var source=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Game/Modules/BattleScene/Res/Textures/Hud/Skills/sk_c1001_2.png");
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(root);
                Canvas.ForceUpdateCanvases();
                float viewportScale=viewportHeight/720f;
                float previous=float.NaN;
                for(int i=0;i<3;i++)
                {
                    var icon=map.Require<Image>("heroGrowthSkillArt"+i);
                    icon.sprite=source;
                    root.ForceUpdateRectTransforms();
                    var painted=DrawnBounds(icon,root,OpaqueBounds(source));
                    // unit_detail.csb: n_skillline1 .95; skill1/2 scale(1.07,1),
                    // skill3 scale(1.07,1.07); attachment x=80,168,256.
                    float scaleX=viewportScale*.95f*1.07f;
                    float scaleY=viewportScale*.95f*(i==2?1.07f:1f);
                    var sourceInk=OpaqueBounds(source);
                    Assert.That(painted.width,Is.EqualTo(sourceInk.width*scaleX).Within(2f),"Skill "+i+" painted width");
                    Assert.That(painted.height,Is.EqualTo(sourceInk.height*scaleY).Within(2f),"Skill "+i+" painted height");
                    float x=painted.center.x-root.rect.xMin;
                    float sourceX=(74f+2f+(80f+i*88f)*.95f)*viewportScale;
                    Assert.That(x,Is.EqualTo(sourceX).Within(2f),"Skill "+i+" horizontal center");
                    if(i>0)Assert.That(x-previous,Is.EqualTo(88f*.95f*viewportScale).Within(1f));
                    previous=x;
                }
            }
            finally { Object.DestroyImmediate(canvas); }
        }

        private static Rect DrawnBounds(Image image,RectTransform space,Rect? spritePixels=null)
        {
            var rect=image.GetPixelAdjustedRect();
            if(image.preserveAspect && image.sprite)
            {
                float ratio=image.sprite.rect.width/image.sprite.rect.height;
                if(rect.width/rect.height>ratio)
                {
                    float width=rect.height*ratio;
                    rect.x+=(rect.width-width)*.5f;rect.width=width;
                }
                else
                {
                    float height=rect.width/ratio;
                    rect.y+=(rect.height-height)*.5f;rect.height=height;
                }
            }
            if(spritePixels.HasValue)
            {
                var pixels=spritePixels.Value;
                var size=image.sprite.rect.size;
                rect=new Rect(rect.x+pixels.x/size.x*rect.width,rect.y+pixels.y/size.y*rect.height,
                    pixels.width/size.x*rect.width,pixels.height/size.y*rect.height);
            }
            var min=space.InverseTransformPoint(image.rectTransform.TransformPoint(rect.min));
            var max=space.InverseTransformPoint(image.rectTransform.TransformPoint(rect.max));
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }

        private static Rect OpaqueBounds(Sprite sprite)
        {
            var texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
            try
            {
                Assert.That(texture.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite))),Is.True);
                var pixels=texture.GetPixels32();
                int left=texture.width,bottom=texture.height,right=-1,top=-1;
                for(int y=0;y<texture.height;y++)for(int x=0;x<texture.width;x++)
                {
                    if(pixels[y*texture.width+x].a<=127)continue;
                    left=Mathf.Min(left,x);right=Mathf.Max(right,x);
                    bottom=Mathf.Min(bottom,y);top=Mathf.Max(top,y);
                }
                Assert.That(right,Is.GreaterThanOrEqualTo(left));
                return Rect.MinMaxRect(left,bottom,right+1,top+1);
            }
            finally { Object.DestroyImmediate(texture); }
        }

        [TestCase(1f)]
        [TestCase(1.115625f)]
        public void VisibleStarsStayCenteredWhenRebindingAnyGrade(float scale)
        {
            var root = Clone("HeroAvatar");
            try
            {
                var map = root.GetComponent<BindingMap>();
                var avatar = (RectTransform)root.transform;
                foreach (int grade in new[] { 3, 6, 4, 1, 5, 2, 0 })
                {
                    HeroAvatarBinder.ShowStars(map, grade, 2, scale);
                    float left = float.PositiveInfinity, right = float.NegativeInfinity;
                    for (int i = 0; i < 6; i++)
                    {
                        var star = map.Require<Image>("star" + i);
                        Assert.That(star.enabled, Is.EqualTo(i < grade));
                        if (i >= grade) continue;
                        Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(star.sprite), Is.EqualTo(i < 2 ? "cm_icon_star_j" : "cm_icon_star"));
                        var rect = star.rectTransform;
                        left = Mathf.Min(left, avatar.InverseTransformPoint(rect.TransformPoint(rect.rect.min)).x);
                        right = Mathf.Max(right, avatar.InverseTransformPoint(rect.TransformPoint(rect.rect.max)).x);
                    }
                    if (grade > 0) Assert.That((left + right) / 2, Is.EqualTo(avatar.rect.center.x).Within(.01f));
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void OnlyCardsAboveFocusAreShadedAndAnExpandedOrReusedCardClearsItsShade()
        {
            var card = Clone("HeroRosterCard");
            try
            {
                var rect = (RectTransform)card.transform;
                var shade = card.GetComponent<BindingMap>().Require<Image>("focusShade");
                foreach (float depth in new[] { 1f, 2f, 0f, -1f })
                {
                    FocusedRosterPresentation.SetDepth(rect, depth);
                    Assert.That(shade.enabled, Is.EqualTo(depth > 0f));
                    Assert.That(shade.color.a, Is.EqualTo(depth == 2 ? .78f : depth == 1 ? .10f : 0f).Within(.01f));
                    Assert.That(shade.raycastTarget, Is.False);
                }
            }
            finally { Object.DestroyImmediate(card); }
        }

        [Test]
        public void QuantitiesCenterWithoutAnEmptyStatIconAndEquipmentRestoresItsIcon()
        {
            var inventory = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab");
            var bag = inventory.GetComponent<BindingMap>().Require<BindingMap>("bagGrowth");
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Quantity geometry"), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var root = Object.Instantiate(bag.Require<BindingMap>("item").gameObject,canvas.transform,false);
            try
            {
                root.SetActive(true);
                var itemRect = (RectTransform)root.transform;
                itemRect.anchorMin=itemRect.anchorMax=Vector2.one*.5f;
                var map = root.GetComponent<BindingMap>();
                var label = map.Require<GameText>("stat");
                var icon = map.Require<Image>("statIcon");
                var footer = (RectTransform)label.transform.parent;
                foreach (int amount in new[] { 2, 12345 })
                {
                    EquipmentItemCardBinder.SetQuantity(map, amount);
                    itemRect.sizeDelta = new Vector2(amount == 2 ? 142f : 188f, 177f);
                    LayoutRebuilder.ForceRebuildLayoutImmediate(footer);
                    Assert.That(icon.gameObject.activeSelf, Is.False);
                    Assert.That(label.text, Is.EqualTo(amount == 2 ? "2" : "12,345"));
                    float center = footer.InverseTransformPoint(label.rectTransform.TransformPoint(label.rectTransform.rect.center)).x;
                    Assert.That(center, Is.EqualTo(footer.rect.center.x).Within(.51f));
                    label.ForceMeshUpdate(true);
                    Assert.That(label.textInfo.characterCount, Is.GreaterThan(0));
                    var mesh = label.textBounds;
                    float inkCenter = itemRect.InverseTransformPoint(label.rectTransform.TransformPoint(mesh.center)).x;
                    Assert.That(inkCenter, Is.EqualTo(itemRect.rect.center.x).Within(2f));
                    Assert.That(footer.GetComponent<HorizontalLayoutGroup>().enabled, Is.False);
                }
                var sprite = map.Require<Image>("highlight").sprite;
                new EquipmentItemCardBinder(map).Set(null, null, null, sprite, null, 0, 0, "42");
                Assert.That(footer.GetComponent<HorizontalLayoutGroup>().enabled, Is.True);
                Assert.That(icon.isActiveAndEnabled, Is.True);
                Assert.That(icon.sprite, Is.EqualTo(sprite));
                Assert.That(label.text, Is.EqualTo("42"));
            }
            finally { Object.DestroyImmediate(canvas); }
        }
    }
}
#endif
