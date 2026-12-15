using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonLevelBadgeTests
    {
        GameObject canvas;

        [SetUp] public void SetUp()
        {
            canvas = new GameObject("Level test", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(1920, 1080);
        }

        [TearDown] public void TearDown() => Object.DestroyImmediate(canvas);

        [UnityTest]
        public IEnumerator ReadyAndGuideUseAllThreeDigitsOnTheActualEnemyCards()
        {
            var ready = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab"), canvas.transform, false).GetComponent<BindingMap>();
            using var scope = new BindingScope(CancellationToken.None);
            var stage = new DungeonStageDto { id="gold_70", displayName="Gold", typeId="gold", energyCost=8,
                difficulty=7, battleAvailable=true, unlocked=true, unlockRank=70 };
            var services = new DungeonUiServices
            {
                ReadPage = _ => Task.FromResult(new DungeonPageDto { revision=1, rank=70, energy=100, stages=new[]{stage} }),
                ReadHeroes = _ => Task.FromResult(new[]{new DungeonHeroDto { instanceId="a", templateId="c1001",
                    name="A", level=60, stars=6 }}),
                ReadSquads = _ => Task.FromResult(new DungeonSquadsDto { selectedSquad=1, squads=new[]{
                    new DungeonSquadDto{number=1,name="First",heroInstanceIds=new[]{"a","","",""}}} }),
                ReadEnemies = (_, __) => Task.FromResult(new[]{new DungeonEnemyDto {name="Mob", level=110},
                    new DungeonEnemyDto {name="Boss", level=120, isBoss=true}}),
                CreateFormationRendering = (_, __, ___) => Task.FromResult(new FormationRendering { ShowTeam=_=>{} })
            };
            var open = new DungeonReadyBinder(new DungeonReady(ready),new Copy(),services,()=>Task.CompletedTask)
                .OpenAsync(scope,stage);
            while (!open.IsCompleted) yield return null;
            open.GetAwaiter().GetResult();
            ready.Require<GameButton>("bossGuide").onClick.Invoke();
            Canvas.ForceUpdateCanvases();
            var guide = ready.Require<BindingMap>("bossPanel");
            var level = guide.Require<GameText>("level");
            Check(level, level.rectTransform, 120);
            CheckBadge(ready,"Enemy0",120);
            CheckBadge(ready,"Enemy1",110);
            CheckBadge(guide,"OtherEnemy0",110);
        }

        static void CheckBadge(BindingMap page,string name,int level)
        {
            var parent = page.Require<BindingMap>("enemyTemplate").transform.parent;
            var badge = parent.Find(name).GetComponent<BindingMap>().Require<BindingMap>("badge");
            Check(badge.Require<GameText>("value"),badge.Require<Image>("element").rectTransform,level);
        }

        [TestCase(105)]
        [TestCase(110)]
        [TestCase(120)]
        public void SharedBadgeFitsInTheElementAndRestoresTwoDigitSizeOnReuse(int level)
        {
            var badge = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Game/Common/Res/Prefab/HeroLevelBadge.prefab"), canvas.transform, false).GetComponent<BindingMap>();
            badge.gameObject.SetActive(true);
            var value = badge.Require<GameText>("value");
            var plate = badge.Require<Image>("element").rectTransform;
            HeroLevelBadgeBinder.Show(badge,60);
            var original = Check(value,plate,60);
            HeroLevelBadgeBinder.Show(badge,level);
            Check(value,plate,level);
            HeroLevelBadgeBinder.Show(badge,60);
            Assert.That(Check(value,plate,60),Is.EqualTo(original).Within(.01f));
        }

        [Test]
        public void BossHealthHeaderHasSpaceForAThreeDigitLevelBesideThePrefix()
        {
            const string root = "Assets/Game/Modules/BattleScene/";
            var hud = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                root+"Res/Prefab/BattleHud.prefab"),canvas.transform,false).GetComponent<BindingMap>();
            var art = AssetDatabase.LoadAssetAtPath<DungeonWaveArt>(root+"Configs/DungeonWaveArt.asset");
            var type = typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonBossHud",true);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            var presenter = Activator.CreateInstance(type,flags,null,new object[]
                {hud,art,null,new Dictionary<string,Sprite>(),null,null,null,null},null);
            var label = (GameText)type.GetField("level",flags).GetValue(presenter);
            var rect = label.rectTransform;
            var prefix = (RectTransform)rect.parent.Find("BossLevelTag");
            label.text = "120";
            Check(label,rect,120);
            float left = prefix.InverseTransformPoint(rect.TransformPoint(label.textInfo.characterInfo[0].bottomLeft)).x;
            Assert.That(left,Is.GreaterThanOrEqualTo(prefix.rect.xMax-.05f));
        }

        [Test]
        public void BattleMarkerDoesNotPaintThreeDigitsAcrossTheHealthBar()
        {
            var actor = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/BattleActor.prefab");
            Image CopyImage(string name) => Object.Instantiate(actor.GetComponentsInChildren<Image>(true)
                .Single(i=>NodeLabel.Original(i.name)==name),canvas.transform,false);
            var preview = CopyImage("Level");
            var plate = CopyImage("Element").rectTransform;
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Game/Common/Res/Fonts/WhiteDigits.asset");
            var type = Type.GetType("AstralOath.Client.BattleScene.BattleUnitLevelBadge, AstralOath.Client.BattleScene",true);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            using var badge = (IDisposable)Activator.CreateInstance(type,flags,null,new object[]{preview,font},null);
            var value = preview.GetComponentInChildren<GameText>(true);
            float Show(int level)
            {
                type.GetMethod("Show",flags).Invoke(badge,new object[]{level});
                return Check(value,plate,level);
            }
            float original = Show(60);
            Show(105);
            Show(110);
            Show(120);
            Assert.That(Show(60),Is.EqualTo(original).Within(.01f));
        }

        static float Check(GameText label,RectTransform plate,int level)
        {
            string text = level.ToString(CultureInfo.InvariantCulture);
            Assert.That(label.text,Is.EqualTo(text));
            label.ForceMeshUpdate(true,true);
            Assert.That(label.textInfo.lineCount,Is.EqualTo(1));
            Assert.That(label.textInfo.characterCount,Is.EqualTo(text.Length));
            float first = float.MaxValue, last = float.MinValue;
            for(int i=0;i<text.Length;i++)
            {
                var glyph = label.textInfo.characterInfo[i];
                Assert.That(glyph.isVisible && glyph.character == text[i],Is.True,text);
                first=Mathf.Min(first,plate.InverseTransformPoint(label.rectTransform.TransformPoint(glyph.bottomLeft)).x);
                last=Mathf.Max(last,plate.InverseTransformPoint(label.rectTransform.TransformPoint(glyph.topRight)).x);
            }
            Assert.That(first,Is.GreaterThanOrEqualTo(plate.rect.xMin-.05f),text);
            Assert.That(last,Is.LessThanOrEqualTo(plate.rect.xMax+.05f),text);
            return last-first;
        }

        sealed class Copy : ILocaleService
        {
            public string TextLocale => "zh-CN";
            public string VoiceLocale => "ja-JP";
            public event Action TextChanged {add{} remove{}}
            public void SelectText(string value){}
            public void SelectVoice(string value){}
            public string Resolve(string key)=>key;
        }
    }
}
