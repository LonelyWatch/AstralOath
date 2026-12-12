Shader "AstralOath/DungeonStageSprite"
{
    Properties
    {
        [HideInInspector] _RunUv ("Whole backdrop travel", Vector) = (0,0,0,0)
        [PerRendererData] _MainTex ("Original premultiplied atlas", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("Renderer tint", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [HideInInspector] _PmaSrgb ("PMA authored in sRGB", Float) = 0
        [HideInInspector] _SrgbVertexTint ("Tint authored in sRGB", Float) = 0
        [HideInInspector] _PresentationBrightness ("Phase brightness", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off ZTest LEqual
            Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex SpriteVert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "UnitySprites.cginc"
            float _PmaSrgb;
            float _SrgbVertexTint;
            float _PresentationBrightness;
            float4 _RunUv;
            fixed4 Frag(v2f input) : SV_Target
            {
                // A SpriteRenderer supplies position, atlas UV and a single tint. Its
                // TEXCOORD1 is not the second-color stream emitted by Spine meshes.
                float2 uv = input.texcoord;
                // A pixel pair straddling frac sees a jump of nearly 90% of the image.
                // Filter both samples with the continuous sprite footprint instead.
                float2 uvDx = ddx(uv), uvDy = ddy(uv);
                // Only full single-image stages scroll here. Atlas sprites retain original UVs.
                // Overlap adjacent edges by ten percent to avoid a hard seam or mirrored props.
                if (_RunUv.y > 0.5)
                    uv.x = 0.1 + 0.9 * frac((uv.x + _RunUv.x - 0.1) / 0.9);
                float4 tex = tex2Dgrad(_MainTex, uv, uvDx, uvDy);
                if (_RunUv.y > 0.5 && uv.x > 0.9)
                    tex = lerp(tex, tex2Dgrad(_MainTex, uv - float2(0.9,0), uvDx, uvDy), smoothstep(0.9,1.0,uv.x));
                if (_PmaSrgb > .5)
                    tex.rgb = GammaToLinearSpace(saturate(LinearToGammaSpace(tex.rgb) / max(tex.a, .00001))) * tex.a;
                float3 tint = input.color.rgb;
                // Unity already supplies the SpriteRenderer tint in the rendering
                // color space. Unlike raw Spine mesh colors it must not be decoded
                // from sRGB again (verified against the official Sprite shader).
                // The stage owner supplies rendering-space brightness; its phase
                // calibration is converted once there, never decoded again here.
                return float4(tex.rgb * tint * input.color.a * saturate(_PresentationBrightness), tex.a * input.color.a);
            }
            ENDCG
        }
    }
}
