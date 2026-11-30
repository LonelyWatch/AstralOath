Shader "AstralOath/Home/PromotionRing"
{
    Properties
    {
        [MainTexture] _MainTex ("Premultiplied circle atlas", 2D) = "white" {}
        _Exposure ("Emission exposure", Float) = 1
        _WhitePeak ("White-hot sweep", Float) = 0
        _SweepCenterY ("Circle world center", Float) = 0
        _SweepInvRadius ("Circle inverse camera radius", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off ZTest LEqual
            Blend One One, Zero One
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float _Exposure;
                float _WhitePeak;
                float _SweepCenterY;
                float _SweepInvRadius;
            CBUFFER_END
            struct Attributes { float4 pos:POSITION; float2 uv:TEXCOORD0; half4 light:COLOR; half3 dark:TEXCOORD1; };
            struct Varyings { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half4 light:COLOR; half3 dark:TEXCOORD1; float height:TEXCOORD2; };
            Varyings vert(Attributes v)
            {
                Varyings output; output.pos=TransformObjectToHClip(v.pos.xyz); output.uv=v.uv;
                output.height=(TransformObjectToWorld(v.pos.xyz).y-_SweepCenterY)*_SweepInvRadius;
                output.light=v.light; output.dark=v.dark; return output;
            }
            half4 frag(Varyings v):SV_Target
            {
                half4 tex=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,v.uv);
                half3 tint=v.light.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    tint=SRGBToLinear(tint);
                #endif
                half upper=smoothstep(-.35h,.54h,v.height);
                half sweep=saturate(_WhitePeak*1.43h);
                half gain=lerp(_Exposure,lerp(.015h,_Exposure,upper),sweep);
                half3 light=(tex.rgb*tint+(tex.a-tex.rgb)*v.dark)*v.light.a*gain;
                half peak=max(light.r,max(light.g,light.b));
                return half4(lerp(light,peak.xxx,_WhitePeak*upper*smoothstep(.16h,.70h,peak)),0);
            }
            ENDHLSL
        }
    }
}
