using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DreamerMaterialTests
    {
        [Test]
        public void MaskedPremultipliedStarfieldKeepsOriginalRgbAndPresentationFade()
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)Assert.Ignore("A real GPU is required.");
            var shader=Shader.Find("AstralOath/Dreamer");Assert.That(shader,Is.Not.Null);
            var material=new Material(shader);var atlas=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            var mask=new Texture2D(2,2,TextureFormat.RGBA32,false,true);var star=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            var mesh=new Mesh();var root=new GameObject("DreamerAlpha");
            var target=RenderTexture.GetTemporary(16,16,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var readback=new Texture2D(16,16,TextureFormat.RGBA32,false,true);var previous=RenderTexture.active;var commands=new CommandBuffer();
            try
            {
                atlas.SetPixels(new[]{Color.white,Color.white,Color.white,Color.white});atlas.Apply();
                mask.SetPixels(new[]{Color.white,Color.white,Color.white,Color.white});mask.Apply();
                var original=new Color(.2f,.1f,.05f,.5f);star.SetPixels(new[]{original,original,original,original});star.Apply();
                material.mainTexture=atlas;material.SetTexture("_AniMask",mask);material.SetTexture("_AniTexture",star);
                material.SetFloat("_PmaSrgb",0);material.SetFloat("_PremultipliedAlpha",1);material.SetFloat("_SrgbVertexTint",0);
                material.SetInt("_SrcBlend",1);material.SetInt("_DstBlend",10);material.SetInt("_SrcAlphaBlend",1);material.SetInt("_DstAlphaBlend",10);
                mesh.vertices=new[]{new Vector3(-1,-1,0),new Vector3(1,-1,0),new Vector3(1,1,0),new Vector3(-1,1,0)};
                mesh.uv=new[]{Vector2.one*.5f,Vector2.one*.5f,Vector2.one*.5f,Vector2.one*.5f};
                mesh.colors=new[]{Color.white,Color.white,Color.white,Color.white};mesh.uv2=new Vector2[4];mesh.triangles=new[]{0,2,1,0,3,2};
                root.AddComponent<MeshFilter>().sharedMesh=mesh;var renderer=root.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
                Color Draw()
                {
                    commands.Clear();commands.SetRenderTarget(target);commands.ClearRenderTarget(false,true,Color.clear);
                    commands.SetViewProjectionMatrices(Matrix4x4.identity,Matrix4x4.identity);commands.DrawRenderer(renderer,material);Graphics.ExecuteCommandBuffer(commands);
                    RenderTexture.active=target;readback.ReadPixels(new Rect(0,0,16,16),0,0);readback.Apply();return readback.GetPixel(8,8);
                }
                var actual=Draw();
                Assert.That(actual.r,Is.EqualTo(original.r).Within(.015f),"Original dreamer_base returns the sampled PMA RGB directly; alpha must not multiply it a second time.");
                Assert.That(actual.a,Is.EqualTo(original.a).Within(.015f));
                material.SetFloat("_PresentationOpacity",.5f);actual=Draw();
                Assert.That(actual.r,Is.EqualTo(original.r*.5f).Within(.015f));Assert.That(actual.a,Is.EqualTo(original.a*.5f).Within(.015f));
            }
            finally
            {
                RenderTexture.active=previous;commands.Release();RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(root);Object.DestroyImmediate(mesh);Object.DestroyImmediate(material);Object.DestroyImmediate(atlas);Object.DestroyImmediate(mask);Object.DestroyImmediate(star);Object.DestroyImmediate(readback);
            }
        }

        [Test]
        public void OriginalDreamerMaskSamplesTheScreenStarfieldInsteadOfTheWhiteAtlasShape()
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)Assert.Ignore("A real GPU is required.");
            // The explicit legacy branch reproduces the real missing material on a GPU;
            // once the source shader is imported the same pixel assertion exercises it.
            var shader=Shader.Find("AstralOath/Dreamer")??Shader.Find("AstralOath/Skeleton");
            Assert.That(shader,Is.Not.Null);
            var material=new Material(shader);var atlas=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            var mask=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            var stars=new Texture2D(32,2,TextureFormat.RGBA32,false,true){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            var mesh=new Mesh();var root=new GameObject("DreamerProbe");
            var target=RenderTexture.GetTemporary(32,32,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var readback=new Texture2D(32,32,TextureFormat.RGBA32,false,true);var previous=RenderTexture.active;var commands=new CommandBuffer();
            try
            {
                atlas.SetPixels(new[]{Color.white,Color.white,Color.white,Color.white});atlas.Apply();
                mask.SetPixels(new[]{Color.white,Color.white,Color.white,Color.white});mask.Apply();
                var pixels=new Color[64];for(int y=0;y<2;y++)for(int x=0;x<32;x++)pixels[y*32+x]=new Color(.1f+.5f*x/31f,.1f,.2f,1);
                stars.SetPixels(pixels);stars.Apply();material.mainTexture=atlas;
                if(material.HasProperty("_AniMask"))material.SetTexture("_AniMask",mask);
                if(material.HasProperty("_AniTexture"))material.SetTexture("_AniTexture",stars);
                material.SetFloat("_PremultipliedAlpha",1);material.SetFloat("_PmaSrgb",0);material.SetFloat("_SrgbVertexTint",0);
                material.SetInt("_SrcBlend",1);material.SetInt("_DstBlend",10);material.SetInt("_SrcAlphaBlend",1);material.SetInt("_DstAlphaBlend",10);
                mesh.vertices=new[]{new Vector3(-1,-1,0),new Vector3(1,-1,0),new Vector3(1,1,0),new Vector3(-1,1,0)};
                mesh.uv=new[]{Vector2.one*.5f,Vector2.one*.5f,Vector2.one*.5f,Vector2.one*.5f};
                mesh.colors=new[]{Color.white,Color.white,Color.white,Color.white};mesh.uv2=new Vector2[4];
                mesh.triangles=new[]{0,2,1,0,3,2};root.AddComponent<MeshFilter>().sharedMesh=mesh;
                var renderer=root.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
                commands.SetRenderTarget(target);commands.ClearRenderTarget(false,true,Color.black);commands.SetViewProjectionMatrices(Matrix4x4.identity,Matrix4x4.identity);
                commands.DrawRenderer(renderer,material);Graphics.ExecuteCommandBuffer(commands);
                RenderTexture.active=target;readback.ReadPixels(new Rect(0,0,32,32),0,0);readback.Apply();
                var left=readback.GetPixel(8,16);var right=readback.GetPixel(24,16);
                Assert.That(left.g,Is.EqualTo(.1f).Within(.025f),"The original starfield replaces the original white weapon mask.");
                Assert.That(right.r-left.r,Is.GreaterThan(.18f),"Original dreamer_base samples screen coordinates, not the constant body atlas UV.");
                Assert.That(left.a,Is.EqualTo(1).Within(.02f));
            }
            finally
            {
                RenderTexture.active=previous;commands.Release();RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(root);Object.DestroyImmediate(mesh);Object.DestroyImmediate(material);Object.DestroyImmediate(atlas);Object.DestroyImmediate(mask);Object.DestroyImmediate(stars);Object.DestroyImmediate(readback);
            }
        }
    }
}
