using System.Linq;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
namespace AstralOath.Client.Tests
{
    public sealed class DungeonReadyTests
    {
        const string Path="Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab";
        [Test] public void ReadyHasOriginalMissionEnemyGuideAndDisabledAssistanceRegions()
        {
            var map=AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>();
            map.Require<GameText>("mission");map.Require<GameText>("category");map.Require<GameButton>("bossGuide");
            foreach(var key in new[]{"guardian","support","blessing"})Assert.That(map.Require<GameButton>(key).interactable,Is.False);
            var enemy=map.Require<BindingMap>("enemyTemplate");enemy.Require<GameButton>("button");
            Assert.That(enemy.transform.parent.GetComponent<HorizontalLayoutGroup>(),Is.Not.Null,"Enemies are the original horizontal avatar row.");
        }
        [Test] public void PveIsAnExplicitInstanceProfileAndRetainsServerSlotMeaning()
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/TeamFormation.prefab").GetComponent<FormationLayout>();
            var ready=AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>().Require<BindingMap>("formation");
            var arena=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab").GetComponent<BindingMap>().Require<GameObject>("overlay").GetComponent<BindingMap>().Require<BindingMap>("formation");
            Assert.That(new SerializedObject(source).FindProperty("pve").boolValue,Is.False);
            Assert.That(new SerializedObject(arena.GetComponent<FormationLayout>()).FindProperty("pve").boolValue,Is.False);
            Assert.That(new SerializedObject(ready.GetComponent<FormationLayout>()).FindProperty("pve").boolValue,Is.True);
            var points=Enumerable.Range(0,4).Select(i=>((RectTransform)ready.Require<GameButton>("position"+i).transform.parent).anchoredPosition).ToArray();
            Assert.That(points[0].x,Is.GreaterThan(points[3].x));Assert.That(points[1].y,Is.LessThan(points[2].y));
            var begin=(RectTransform)ready.Require<GameButton>("confirm").transform.parent;Assert.That(begin.anchoredPosition.x,Is.GreaterThan(500),"PvE action belongs to the right information column.");
        }
        [Test] public void ReadyLeftRailUsesMeasuredPveWidthWithTheSameFontAndSelectionSourceAsArena()
        {
            var ready=AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>().Require<BindingMap>("formation");
            var arena=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab").GetComponent<BindingMap>().Require<GameObject>("overlay").GetComponent<BindingMap>().Require<BindingMap>("formation");
            var a=(RectTransform)arena.Require<ScrollRect>("squads").transform.parent;var b=(RectTransform)ready.Require<ScrollRect>("squads").transform.parent;
            Assert.That(b.anchorMin,Is.EqualTo(a.anchorMin));Assert.That(b.anchorMax,Is.EqualTo(a.anchorMax));Assert.That(b.sizeDelta.x/a.sizeDelta.x,Is.EqualTo(.121f/.096f).Within(.001f));Assert.That(b.sizeDelta.y,Is.EqualTo(a.sizeDelta.y));Assert.That(b.anchoredPosition.y,Is.EqualTo(a.anchoredPosition.y));
            var source=arena.Require<GameObject>("squadRow").GetComponent<BindingMap>();var actual=ready.Require<GameObject>("squadRow").GetComponent<BindingMap>();Assert.That(actual.Require<GameText>("name").font,Is.SameAs(source.Require<GameText>("name").font));Assert.That(actual.Require<GameText>("name").fontSize,Is.EqualTo(source.Require<GameText>("name").fontSize));Assert.That(actual.Require<Image>("selection").sprite,Is.SameAs(source.Require<Image>("selection").sprite));
            Assert.That(((RectTransform)ready.Require<GameButton>("rename").transform).sizeDelta,Is.EqualTo(((RectTransform)arena.Require<GameButton>("rename").transform).sizeDelta));
            Assert.That(((RectTransform)ready.Require<GameButton>("addSquad").transform).sizeDelta.y,Is.EqualTo(((RectTransform)arena.Require<GameButton>("addSquad").transform).sizeDelta.y));
        }
        [Test] public void PveFloorViewportTagOrderAndHealthRimFollowOriginalPreparation()
        {
            var ready=AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>().Require<BindingMap>("formation");
            var arena=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab").GetComponent<BindingMap>().Require<GameObject>("overlay").GetComponent<BindingMap>().Require<BindingMap>("formation");
            foreach(int i in Enumerable.Range(0,4))
            {
                Assert.That(((RectTransform)ready.Require<GameButton>("position"+i).transform.parent).sizeDelta,Is.EqualTo(new Vector2(341.334f,161.406f)));
                Assert.That(ready.Require<Image>("floor"+i).sprite,Is.SameAs(ready.Require<Image>("floor0").sprite),"PvE source uses four identical floor skins.");
                Assert.That(ready.Require<RawImage>("allyModel"+i).rectTransform.sizeDelta,Is.EqualTo(arena.Require<RawImage>("allyModel"+i).rectTransform.sizeDelta),"A floor resize must not enlarge the actual actor viewport.");
                var health=ready.Require<GameObject>("health"+i).GetComponent<Image>();
                Assert.That(health.sprite,Is.Not.Null);
                Assert.That(AssetDatabase.GetAssetPath(health.sprite),Is.EqualTo("Assets/Game/Modules/BattleScene/Res/Textures/Hud/General/GameHudBarNormN.png"),
                    "The nested PvE instance must use the single HP frame without a personal resource slot.");
                Assert.That(health.rectTransform.sizeDelta.x,Is.EqualTo(62f*1.44f).Within(.0001f));
                Assert.That(health.rectTransform.sizeDelta.y,Is.EqualTo(16f*.9f).Within(.0001f));
                Assert.That(health.GetComponentsInChildren<Image>(true).Length,Is.EqualTo(11),"Frame, fill, nine original-sprite dividers.");
            }
            var order=Enumerable.Range(0,4).OrderBy(i=>ready.Require<GameButton>("position"+i).transform.parent.GetSiblingIndex()).ToArray();
            Assert.That(order,Is.EqualTo(new[]{2,3,0,1}),"Shared extraction must retain the actual Arena factory's authored actor order.");
        }
        [Test] public void PreparedHealthMeetsTheLevelFrameAndKeepsItsSingleTrackInset()
        {
            var page=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Path));
            try
            {
                var map=page.GetComponent<BindingMap>().Require<BindingMap>("formation");
                map.GetComponent<FormationLayout>().Arrange();
                for(int i=0;i<4;i++)
                {
                    var tag=map.Require<GameObject>("allyTag"+i).transform;
                    var badge=map.Require<BindingMap>("allyLevel"+i);
                    var hp=(RectTransform)map.Require<GameObject>("health"+i).transform;
                    Rect InTag(RectTransform rect)
                    {
                        var corners=new Vector3[4];
                        rect.GetWorldCorners(corners);
                        var a=tag.InverseTransformPoint(corners[0]);
                        var b=tag.InverseTransformPoint(corners[2]);
                        return Rect.MinMaxRect(a.x,a.y,b.x,b.y);
                    }
                    // The 1803x1011 reference has a 34 px badge touching the 82 px track.
                    var frame=InTag(badge.Require<Image>("frame").rectTransform);
                    var rim=InTag(hp);
                    var green=InTag((RectTransform)hp.Find("FullHealth"));
                    Assert.That(rim.xMin-frame.xMax,Is.InRange(-8f,-2f),"The single track must tuck under the badge.");
                    Assert.That(hp.GetSiblingIndex(),Is.LessThan(badge.transform.GetSiblingIndex()));
                    Assert.That(frame.width,Is.InRange(42f,45f));
                    Assert.That(frame.center.x-InTag(map.Require<Image>("allyClass"+i).rectTransform).center.x,Is.InRange(55f,60f));
                    Assert.That(rim.yMax-frame.yMax,Is.InRange(-4f,1f));
                    Assert.That(rim.height/rim.width,Is.EqualTo(16f/62).Within(.002f),"Keep the original single-frame aspect.");
                    Assert.That(rim.yMax-green.yMax,Is.EqualTo(3*rim.height/16).Within(.1f));
                    Assert.That(green.height,Is.EqualTo(6*rim.height/16).Within(.1f));
                    for(int j=1;j<=9;j++)
                    {
                        var split=InTag((RectTransform)hp.Find("HealthSplit"+j));
                        Assert.That(split.center.x,Is.EqualTo(green.xMin+green.width*j*.1f).Within(.1f));
                        Assert.That(split.yMin,Is.EqualTo(green.yMin).Within(.1f));
                        Assert.That(split.height/green.height,Is.EqualTo(j==5?1f:2f/3f).Within(.01f));
                    }
                }
            }
            finally { Object.DestroyImmediate(page); }
        }

        [Test] public void ReadyGuideReusesPopupAndFormationAvatarsRatherThanBusinessViews()
        {
            var map=AssetDatabase.LoadAssetAtPath<GameObject>(Path).GetComponent<BindingMap>();
            var guide=map.Require<BindingMap>("bossPanel");guide.Require<GameButton>("close");guide.Require<GameText>("strategy");
            var effects=map.Require<BindingMap>("effectPanel");effects.Require<GameButton>("close");
            for(int i=0;i<4;i++)effects.Require<BindingMap>("hero"+i);
            Assert.That(map.Require<BindingMap>("formation").Require<GameButton>("formationEffects"),Is.Not.Null);
        }
    }
}
