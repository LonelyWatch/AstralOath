#if UNITY_EDITOR
using System;
using System.Reflection;
using System.Collections.Generic;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonSpeedTests
    {
        [Test]
        public void TheRealHudButtonTogglesTheClockAndOriginalSpritesThenReleasesItsListener()
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
            var type=typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonPlaybackSpeed",true);
            var root=new GameObject("SpeedBindingFixture",typeof(RectTransform),typeof(Image),typeof(GameButton));
            var image=root.GetComponent<Image>();var button=root.GetComponent<GameButton>();button.targetGraphic=image;
            var sprites=new Dictionary<string,Sprite>();
            foreach(string suffix in new[]{"","P","2","2P"})
            {
                var sprite=AstralOath.Editor.NameAssetDb.LoadAssetAtPath<Sprite>("Assets/Game/Modules/BattleScene/Res/Textures/Hud/General/CmHudTopBtnSpeed"+suffix+".png");
                Assert.That(sprite,Is.Not.Null);sprites.Add(SourceAssetKey.Of(sprite),sprite);
            }
            image.sprite=sprites["cm_hud_top_btn_speed"];button.interactable=false;
            image.raycastTarget=false;
            var speed=(IDisposable)Activator.CreateInstance(type,true);
            try
            {
                type.GetMethod("Bind",flags).Invoke(speed,new object[]{button,sprites});
                type.GetMethod("SetInteractable",flags).Invoke(speed,new object[]{true});
                Assert.That(image.raycastTarget,Is.True,"仅绑定 onClick 无法让关闭射线的预制接收点击。");
                Assert.That(button.interactable,Is.True);button.onClick.Invoke();
                Assert.That((int)type.GetProperty("Rate",flags).GetValue(speed),Is.EqualTo(2));
                Assert.That(SourceAssetKey.Of(image.sprite),Is.EqualTo("cm_hud_top_btn_speed2"));
                Assert.That(SourceAssetKey.Of(button.spriteState.pressedSprite),Is.EqualTo("cm_hud_top_btn_speed2_p"));
                speed.Dispose();Assert.That(button.interactable,Is.False);
                Assert.That(image.raycastTarget,Is.False);
                Assert.That(SourceAssetKey.Of(image.sprite),Is.EqualTo("cm_hud_top_btn_speed"));
                button.onClick.Invoke();Assert.That((int)type.GetProperty("Rate",flags).GetValue(speed),Is.EqualTo(2),"Disposed controls cannot retain a live toggle listener.");
            }
            finally{speed.Dispose();UnityEngine.Object.DestroyImmediate(root);}
        }

        [Test]
        public void SpeedDoublesOnlyActionPresentationDeltaAndReturnsToNormalWithoutGlobalTimeScale()
        {
            const BindingFlags flags=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
            var type=typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonPlaybackSpeed",true);
            using var speed=(IDisposable)Activator.CreateInstance(type,true);
            float global=Time.timeScale;
            var delta=type.GetMethod("ActionDelta",flags);var toggle=type.GetMethod("Toggle",flags);
            Assert.That((float)delta.Invoke(speed,new object[]{.125f}),Is.EqualTo(.125f));
            toggle.Invoke(speed,null);
            Assert.That((float)delta.Invoke(speed,new object[]{.125f}),Is.EqualTo(.25f),"The actual presentation clock must advance twice as far; changing an icon alone does not implement speed.");
            Assert.That(Time.timeScale,Is.EqualTo(global));
            toggle.Invoke(speed,null);
            Assert.That((float)delta.Invoke(speed,new object[]{.125f}),Is.EqualTo(.125f));
            Assert.That((float)delta.Invoke(speed,new object[]{-.125f}),Is.Zero);
        }
    }
}
#endif
