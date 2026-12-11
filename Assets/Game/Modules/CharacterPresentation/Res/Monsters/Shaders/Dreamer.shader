Shader "AstralOath/Dreamer"
{
    Properties
    {
        [MainTexture] _MainTex("Atlas", 2D) = "white" {}
        _AniMask("Original dreamer mask", 2D) = "black" {}
        _AniTexture("Original screen starfield", 2D) = "black" {}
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
            Name "DreamerUnlit"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off ZTest LEqual
            Blend [_SrcBlend] [_DstBlend], [_SrcAlphaBlend] [_DstAlphaBlend]
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_AniMask); SAMPLER(sampler_AniMask);
            TEXTURE2D(_AniTexture); SAMPLER(sampler_AniTexture);
            CBUFFER_START(UnityPerMaterial)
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
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; half4 light:COLOR; half3 dark:TEXCOORD1; float4 screen:TEXCOORD2; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS=TransformObjectToHClip(input.positionOS.xyz);
                output.screen=ComputeScreenPos(output.positionCS);
                output.uv=input.uv;output.light=input.light;output.dark=input.dark.rgb;
                return output;
            }
            half4 Frag(Varyings input):SV_Target
            {
                half4 tex;
                // Original dreamer_base.frag selects the starfield using mask.r>0
                // and gl_FragCoord/u_resolution. ComputeScreenPos supplies the same
                // normalized screen sampling with Unity's render-target Y handling.
                if(SAMPLE_TEXTURE2D(_AniMask,sampler_AniMask,input.uv).r>0.0h)
                {
                    tex=SAMPLE_TEXTURE2D(_AniTexture,sampler_AniTexture,input.screen.xy/input.screen.w);
                }
                else
                {
                    tex=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,input.uv);
                    if(_PmaSrgb>0.5)
                        tex.rgb=SRGBToLinear(saturate(LinearToSRGB(tex.rgb)/max(tex.a,0.00001h)))*tex.a;
                    else tex.rgb*=lerp(tex.a,1.0h,(half)_PremultipliedAlpha);
                }
                half3 lightTint=input.light.rgb;
                if(_SrgbVertexTint>0.5)lightTint=SRGBToLinear(lightTint);
                half3 rgb=(tex.rgb*lightTint+(tex.a-tex.rgb)*input.dark)*input.light.a;
                rgb*=_PresentationTint.rgb;
                if(_SoftEmissionFalloff>0.5)rgb*=sqrt(saturate(tex.a));
                half opacity=saturate(_PresentationOpacity)*saturate(_SkillBodyOpacity);
                return half4(rgb*saturate(_PresentationBrightness)*opacity,tex.a*input.light.a*opacity);
            }
            ENDHLSL
        }
    }
}
