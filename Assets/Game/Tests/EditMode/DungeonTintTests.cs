using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using AssetDatabase=global::AstralOath.Editor.NameAssetDb;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonTintTests
    {
        [Test]
        public void OriginalStageAmbientUsesUnitySpriteTintOnce()
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)Assert.Ignore("A real GPU is required.");
            var template=AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Modules/BattleScene/Res/DungeonStages/Damed/DamedStageMat.mat");
            var builtin=Shader.Find("Sprites/Default");Assert.That(template,Is.Not.Null);Assert.That(builtin,Is.Not.Null);
            var stage=new Material(template);var reference=new Material(builtin);var texture=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            var sprite=Sprite.Create(texture,new Rect(0,0,2,2),Vector2.one*.5f,1,0,SpriteMeshType.FullRect);var root=new GameObject("StageTintProbe");
            var target=RenderTexture.GetTemporary(16,16,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var readback=new Texture2D(16,16,TextureFormat.RGBA32,false,true);var previous=RenderTexture.active;var commands=new CommandBuffer();
            try
            {
                texture.SetPixels(new[]{new Color(.25f,.25f,.25f,1),new Color(.25f,.25f,.25f,1),new Color(.25f,.25f,.25f,1),new Color(.25f,.25f,.25f,1)});texture.Apply();
                var renderer=root.AddComponent<SpriteRenderer>();renderer.sprite=sprite;renderer.color=new Color(.5f,.65f,.8f,1);
                stage.SetFloat("_PmaSrgb",0); // Opaque linear fixture isolates vertex/renderer tint, not atlas decoding.
                Color Draw(Material material)
                {
                    renderer.sharedMaterial=material;commands.Clear();commands.SetRenderTarget(target);commands.ClearRenderTarget(false,true,Color.clear);
                    commands.SetViewProjectionMatrices(Matrix4x4.identity,Matrix4x4.identity);commands.DrawRenderer(renderer,material);Graphics.ExecuteCommandBuffer(commands);
                    RenderTexture.active=target;readback.ReadPixels(new Rect(0,0,16,16),0,0);readback.Apply();return readback.GetPixel(8,8);
                }
                var expected=Draw(reference);var actual=Draw(stage);
                Assert.That(expected.r,Is.GreaterThan(.005f),"The official SpriteRenderer reference must actually render.");
                Assert.That(actual.r,Is.EqualTo(expected.r).Within(.012f),"The same original SpriteRenderer tint must not undergo an extra color-space conversion.");
                Assert.That(actual.g,Is.EqualTo(expected.g).Within(.012f));Assert.That(actual.b,Is.EqualTo(expected.b).Within(.012f));
            }
            finally
            {
                RenderTexture.active=previous;commands.Release();RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(root);Object.DestroyImmediate(sprite);Object.DestroyImmediate(stage);Object.DestroyImmediate(reference);Object.DestroyImmediate(texture);Object.DestroyImmediate(readback);
            }
        }
    }
}
