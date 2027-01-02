Shader "AstralOath/Skeleton"
{
    Properties
    {
        [MainTexture] _MainTex("Atlas", 2D) = "white" {}
        _PremultipliedAlpha("Premultiplied atlas", Float) = 0
        [HideInInspector] _PmaSrgb("PMA authored in sRGB", Float) = 0
        [HideInInspector] _PresentationBrightness("Presentation brightness", Float) = 1
        [HideInInspector] _PresentationOpacity("Presentation opacity", Float) = 1
        [HideInInspector] _PresentationTint("Presentation RGB tint", Color) = (1,1,1,1)
        [HideInInspector] _SkillBodyOpacity("Skill body opacity", Float) = 1
        [HideInInspector] _SrcBlend("Source", Float) = 1
        [HideInInspector] _DstBlend("Destination", Float) = 10
        [HideInInspector] _SrcAlphaBlend("Source alpha", Float) = 1
        [HideInInspector] _DstAlphaBlend("Destination alpha", Float) = 10
        [HideInInspector] _SrgbVertexTint("Vertex tint authored in sRGB", Float) = 0
        [HideInInspector] _SoftEmissionFalloff("Reduce low-alpha emission", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Name "SkeletonUnlit"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off ZTest LEqual
            Blend [_SrcBlend] [_DstBlend], [_SrcAlphaBlend] [_DstAlphaBlend]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_TexelSize;
                float _PremultipliedAlpha;
                float _PmaSrgb;
                float _PresentationBrightness;
                float _PresentationOpacity;
                float4 _PresentationTint;
                float _SkillBodyOpacity;
                float _SrgbVertexTint;
                float _SoftEmissionFalloff;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; half4 light:COLOR; half4 dark:TEXCOORD1; };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; half4 light:COLOR; half3 dark:TEXCOORD1; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv; output.light = input.light; output.dark = input.dark.rgb;
                return output;
            }
            // pixel 为 int2 图集像素坐标。返回 half4，先撤销单个像素的 sRGB 预乘，再在线性空间预乘。
            half4 LinearPmaTexel(int2 pixel)
            {
                half4 c = LOAD_TEXTURE2D(_MainTex, clamp(pixel, int2(0,0), int2(_MainTex_TexelSize.zw) - 1));
                half3 straight = saturate(LinearToSRGB(c.rgb) / max(c.a, 0.0001h));
                return half4(SRGBToLinear(straight) * c.a, c.a);
            }

            // input 为插值后的骨骼顶点属性。返回 half4 预乘颜色，避免五官边缘因先过滤再反预乘而发白。
            half4 Frag(Varyings input):SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                if (_PmaSrgb > 0.5)
                {
                    // 不透明区域和透明空白保留单次采样。只在半透明交界先还原各像素，再做双线性插值。
                    UNITY_BRANCH
                    if (tex.a > 0.0h && tex.a < 1.0h)
                    {
                        float2 p = input.uv * _MainTex_TexelSize.zw - 0.5;
                        int2 basePixel = int2(floor(p));
                        half2 f = frac(p);
                        half4 top = lerp(LinearPmaTexel(basePixel), LinearPmaTexel(basePixel + int2(1,0)), f.x);
                        half4 bottom = lerp(LinearPmaTexel(basePixel + int2(0,1)), LinearPmaTexel(basePixel + int2(1,1)), f.x);
                        tex = lerp(top, bottom, f.y);
                    }
                    else if (tex.a == 0.0h) tex.rgb = 0;
                }
                else
                    tex.rgb *= lerp(tex.a, 1.0h, (half)_PremultipliedAlpha);
                // Two-color tint in premultiplied space works for either atlas encoding.
                half3 lightTint = input.light.rgb;
                if (_SrgbVertexTint > 0.5)
                    lightTint = SRGBToLinear(lightTint);
                half3 rgb = (tex.rgb * lightTint + (tex.a - tex.rgb) * input.dark) * input.light.a;
                rgb *= _PresentationTint.rgb;
                if (_SoftEmissionFalloff > 0.5)
                    rgb *= sqrt(saturate(tex.a));
                half opacity = saturate(_PresentationOpacity) * saturate(_SkillBodyOpacity);
                return half4(rgb * saturate(_PresentationBrightness) * opacity, tex.a * input.light.a * opacity);
            }
            ENDHLSL
        }
    }
}
