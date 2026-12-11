#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using AstralOath.Client.BattleScene;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonCoverTests
    {
        const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        [UnityTest]
        public IEnumerator AStaticStageCoversWideAndNarrowViewsWithoutChangingTheOriginalImageRatio()
        {
            var cover=typeof(DungeonStageArt).GetField("coverViewport",Members);
            Assert.That(cover,Is.Not.Null,"Only explicitly selected static stage themes opt in to viewport cover.");
            Assert.That((bool)cover.GetValue(new DungeonStageArt()),Is.False,"The original layered Damed projection is unchanged.");
            foreach(float aspect in new[]{2.4f,4f/3f})
            {
                var cameraRoot=new GameObject("StageCoverCamera",typeof(Camera));var camera=cameraRoot.GetComponent<Camera>();
                camera.orthographic=true;camera.orthographicSize=3.6f;cameraRoot.AddComponent<BattlePreviewViewport>();camera.aspect=aspect;
                float view=(float)typeof(BattlePreviewViewport).GetProperty("BaselineSize",Members).GetValue(cameraRoot.GetComponent<BattlePreviewViewport>());
                var texture=new Texture2D(16,9);var sprite=Sprite.Create(texture,new Rect(0,0,16,9),Vector2.one*.5f,1);
                var prefab=new GameObject("StageCoverSource",typeof(SpriteRenderer));prefab.GetComponent<SpriteRenderer>().sprite=sprite;
                var art=new DungeonStageArt{stagePrefab=prefab,sourcePixel=1,designSize=new Vector2(16,9)};cover.SetValue(art,true);
                var type=typeof(DungeonWaveArt).Assembly.GetType("AstralOath.Client.BattleScene.DungeonStage",true);IDisposable stage=null;
                try
                {
                    stage=(IDisposable)Activator.CreateInstance(type,Members,null,new object[]{art,camera,null},null);
                    var root=(GameObject)type.GetProperty("Background",Members).GetValue(stage);
                    var bounds=root.GetComponent<SpriteRenderer>().bounds;
                    Assert.That(bounds.size.x/bounds.size.y,Is.EqualTo(16f/9f).Within(.0001f),"Cover crops the edges; it never stretches the source image.");
                    Assert.That(bounds.size.x,Is.GreaterThanOrEqualTo(2*view*aspect-.001f));
                    Assert.That(bounds.size.y,Is.GreaterThanOrEqualTo(2*view-.001f));
                    Assert.That(root.transform.localScale.x,Is.EqualTo(root.transform.localScale.y).Within(.0001f));
                }
                finally{stage?.Dispose();Object.Destroy(cameraRoot);Object.Destroy(prefab);Object.Destroy(sprite);Object.Destroy(texture);}
            }
            yield return null;
        }
    }
}
#endif
