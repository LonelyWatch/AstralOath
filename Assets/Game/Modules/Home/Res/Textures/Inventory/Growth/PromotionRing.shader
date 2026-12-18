Shader "AstralOath/Home/PromotionRing"
{
    Properties
    {
        [MainTexture] _MainTex ("Premultiplied circle atlas", 2D) = "white" {}
        _Exposure ("Emission exposure", Float) = 1
        _WhitePeak ("White-hot sweep", Float) = 0
        _SweepCenterX ("Circle world center X", Float) = 0
        _SweepCenterY ("Circle world center", Float) = 0
        _SweepInvRadius ("Circle inverse camera radius", Float) = 0
        _PlateRadius ("Engraved plate radius", Float) = 0
        [HideInInspector] _CircleAtlas ("Native circle atlas", Float) = 0
        [HideInInspector] _NormalLayer ("Premultiplied ink", Float) = 0
        [HideInInspector] _DstBlend ("Destination", Float) = 1
        [HideInInspector] _SrcAlphaBlend ("Source alpha", Float) = 0
        [HideInInspector] _DstAlphaBlend ("Destination alpha", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off ZTest LEqual
            Blend One [_DstBlend], [_SrcAlphaBlend] [_DstAlphaBlend]
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float _Exposure;
                float _WhitePeak;
                float _SweepCenterX;
                float _SweepCenterY;
                float _SweepInvRadius;
                float _PlateRadius;
                float _CircleAtlas;
                float _NormalLayer;
            CBUFFER_END
            struct Attributes { float4 pos:POSITION; float2 uv:TEXCOORD0; half4 light:COLOR; half3 dark:TEXCOORD1; };
            struct Varyings { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half4 light:COLOR; half3 dark:TEXCOORD1; float2 circle:TEXCOORD2; };
            Varyings vert(Attributes v)
            {
                Varyings output; output.pos=TransformObjectToHClip(v.pos.xyz); output.uv=v.uv;
                output.circle=(TransformObjectToWorld(v.pos.xyz).xy-float2(_SweepCenterX,_SweepCenterY))*_SweepInvRadius;
                output.light=v.light; output.dark=v.dark; return output;
            }
            half4 frag(Varyings v):SV_Target
            {
                half4 tex=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,v.uv);
                half3 tint=v.light.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    tint=SRGBToLinear(tint);
                #endif
                half3 light=(tex.rgb*tint+(tex.a-tex.rgb)*v.dark)*v.light.a;
                if(_CircleAtlas<.5h)return half4(light*_Exposure,0);

                // Native atlas: the engraved plate and its two color layers
                // occupy the bottom-left row. The dotted orbit is top-center.
                // Leave the authored soft halo, scan and stars at native gain.
                bool engraving=v.uv.y<.387 && v.uv.x<.827;
                bool orbit=v.uv.x>.438 && v.uv.x<.781 && v.uv.y>.521;
                half alpha=tex.a*v.light.a*_NormalLayer;
                half upper=smoothstep(-.36h,.46h,v.circle.y);
                half radius=length(v.circle);
                half inPlate=1-smoothstep(_PlateRadius-.018h,_PlateRadius+.003h,radius);
                // The lower engraved surface is in shadow. Light behind it
                // remains visible beyond the moving plate's silhouette.
                if(!engraving && !orbit)
                    return half4(light*(1-.84h*inPlate*(1-upper)*_WhitePeak),alpha);
                half side=smoothstep(-.34h,.28h,v.circle.x);
                half strength=lerp(1.45h,2.30h,side);
                half gain=lerp(1,lerp(.12h,strength,upper),_WhitePeak);
                half white=lerp(.27h,.73h,side)*upper*_WhitePeak;
                half peak=max(light.r,max(light.g,light.b));
                light=lerp(light,peak.xxx,white)*gain;
                // The source outer contour reaches white after its fade-in. Calibrate
                // that additive contour separately from the already-white inner plate.
                if(orbit) light*=lerp(1.0h,1.15h,smoothstep(.85h,1.0h,_WhitePeak));
                if(_NormalLayer>.5h && engraving)
                {
                    // The plate's upper-right gold-white reflection also
                    // lights the spaces between the engraved lines.
                    half face=inPlate*_WhitePeak*smoothstep(-.06h,.37h,v.circle.y);
                    light+=face*lerp(half3(.26h,.41h,.24h),half3(.92h,.83h,.49h),side);
                    // At the sides the engraved rim picks up warm reflected light
                    // before falling into shadow. Keep the blue scan and orbit separate.
                    half rim=smoothstep(_PlateRadius-.12h,_PlateRadius-.014h,radius);
                    half edge=smoothstep(-.48h,-.15h,v.circle.y)*(1-smoothstep(.18h,.49h,v.circle.y));
                    half reflection=rim*inPlate*edge*_WhitePeak;
                    half shoulder=side*smoothstep(-.07h,.10h,v.circle.y);
                    half glare=(1-.92h*shoulder)*lerp(1-.5h*side,1.0h,smoothstep(-.23h,-.11h,v.circle.y));
                    light*=1-.24h*shoulder*edge*inPlate*_WhitePeak;
                    light+=half3(.42h,.38h,.09h)*reflection*glare;
                    light.b*=1-.24h*reflection;
                    alpha+=inPlate*(1-upper)*_WhitePeak*(1-alpha)*.42h;
                }
                return half4(light,alpha);
            }
            ENDHLSL
        }
    }
}
