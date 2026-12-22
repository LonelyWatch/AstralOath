Shader "AstralOath/UI/SourceOverlay"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _OriginalTint ("Original gamma tint", Vector) = (1,1,1,1)
        _UseOriginalTint ("Use original gamma tint", Float) = 0
        [Toggle(RESULT_BANNER_GAMMA_FILTER)] _GammaPremulFilter ("Original gamma premultiplied filtering", Float) = 0
        [Toggle(REFERENCE_BLACK_LEVEL)] _ReferenceBlackLevel ("Reference backdrop display curve", Float) = 0
        [Toggle(REFERENCE_PANEL)] _ReferencePanel ("Translucent panel display curve", Float) = 0
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
        _ClipRect ("Clip Rect", Vector) = (-32767,-32767,32767,32767)
        _UIMaskSoftnessX ("UI Mask Softness X", Float) = 0
        _UIMaskSoftnessY ("UI Mask Softness Y", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha, One OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            Name "SourceOverlay"
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 2.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #pragma shader_feature_local _ RESULT_BANNER_GAMMA_FILTER REFERENCE_BLACK_LEVEL REFERENCE_PANEL
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"

            struct Input
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varying
            {
                float4 vertex : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                half4 mask : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            sampler2D _MainTex;
            float4 _MainTex_ST, _Color, _TextureSampleAdd, _ClipRect, _OriginalTint;
            float4 _MainTex_TexelSize;
            float _UseOriginalTint;
            float _UIMaskSoftnessX, _UIMaskSoftnessY;

            Varying Vert(Input v)
            {
                Varying o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color * _Color;
                float2 pixelSize = o.vertex.w;
                pixelSize /= abs(mul((float2x2)UNITY_MATRIX_P, _ScreenParams.xy));
                float4 clipRect = clamp(_ClipRect, -2e10, 2e10);
                o.mask = half4(v.vertex.xy * 2 - clipRect.xy - clipRect.zw,
                    .25 / (.25 * half2(_UIMaskSoftnessX, _UIMaskSoftnessY) + abs(pixelSize)));
                return o;
            }

            float3 ToGamma(float3 value)
            {
                return float3(LinearToGammaSpaceExact(value.r), LinearToGammaSpaceExact(value.g), LinearToGammaSpaceExact(value.b));
            }

            float3 OverlayEndpoint(float3 value)
            {
                #if defined(REFERENCE_PANEL)
                    // Apply the display curve after coverage. Applying it to an
                    // unblended white texel would brighten the translucent rim.
                    float3 energy = pow(saturate(value), 2.4);
                    #if defined(UNITY_COLORSPACE_GAMMA)
                        return ToGamma(energy);
                    #else
                        return energy;
                    #endif
                #else
                    return float3(GammaToLinearSpaceExact(value.r), GammaToLinearSpaceExact(value.g), GammaToLinearSpaceExact(value.b));
                #endif
            }

            #if defined(RESULT_BANNER_GAMMA_FILTER)
            float4 OriginalPremulTexel(float2 uv)
            {
                float2 edge = abs(_MainTex_TexelSize.xy) * .5;
                float4 value = tex2D(_MainTex, clamp(uv, edge, 1 - edge)) + _TextureSampleAdd;
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    value.rgb = ToGamma(value.rgb);
                #endif
                value.rgb *= value.a;
                return value;
            }

            float4 OriginalPremulBilinear(float2 uv)
            {
                float2 texel = abs(_MainTex_TexelSize.xy);
                float2 pixel = uv / texel - .5;
                float2 fraction = frac(pixel);
                float2 first = (floor(pixel) + .5) * texel;
                float4 low = lerp(OriginalPremulTexel(first), OriginalPremulTexel(first + float2(texel.x, 0)), fraction.x);
                float4 high = lerp(OriginalPremulTexel(first + float2(0, texel.y)), OriginalPremulTexel(first + texel), fraction.x);
                return lerp(low, high, fraction.y);
            }
            #endif

            float4 Frag(Varying i) : SV_Target
            {
                #if defined(RESULT_BANNER_GAMMA_FILTER)
                    // The dedicated result material filters original gamma
                    // premultiplied texels, rather than sRGB straight RGBA.
                    float4 filtered = OriginalPremulBilinear(i.uv);
                    float4 sampled = float4(filtered.a > .000001 ? filtered.rgb / filtered.a : 0, filtered.a);
                #else
                    float4 sampled = tex2D(_MainTex, i.uv) + _TextureSampleAdd;
                #endif
                float coverage = saturate(sampled.a * i.color.a);
                #ifdef UNITY_UI_CLIP_RECT
                    half2 mask = saturate((_ClipRect.zw - _ClipRect.xy - abs(i.mask.xy)) * i.mask.zw);
                    coverage *= mask.x * mask.y;
                #endif
                float4 result;
                #if defined(REFERENCE_BLACK_LEVEL)
                    // Match the reference display EOTF on the opaque backdrop only.
                    // Preserve UI coverage and fades independently from the sampled color.
                    #if defined(UNITY_COLORSPACE_GAMMA)
                        float3 backdrop = ToGamma(pow(saturate(sampled.rgb), 2.4));
                    #else
                        float3 backdrop = pow(saturate(ToGamma(sampled.rgb)), 2.4);
                    #endif
                    result = float4(backdrop * i.color.rgb * coverage, coverage);
                #elif defined(UNITY_COLORSPACE_GAMMA) && !defined(REFERENCE_PANEL)
                    float3 tint = _UseOriginalTint > .5 ? _OriginalTint.rgb : i.color.rgb;
                    result = float4(sampled.rgb * tint * coverage, coverage);
                #else
                    #if defined(UNITY_COLORSPACE_GAMMA)
                        float3 source = sampled.rgb * i.color.rgb;
                    #else
                        // Canvas already linearizes vertex colors into Color32.
                        // Shared Vector presets preserve dark authored tints.
                        float3 tint = _UseOriginalTint > .5 ? _OriginalTint.rgb : ToGamma(i.color.rgb);
                        #if defined(RESULT_BANNER_GAMMA_FILTER)
                            float3 source = sampled.rgb * tint;
                        #else
                            float3 source = ToGamma(sampled.rgb) * tint;
                        #endif
                    #endif
                    // Preserve the gamma composite over black and the brightest
                    // channel's white endpoint. This affine, background-free
                    // approximation avoids inventing a source-specific backdrop.
                    float3 emitted = OverlayEndpoint(source * coverage);
                    float3 transmission = OverlayEndpoint(source * coverage + (1 - coverage)) - emitted;
                    result.a = saturate(1 - max(transmission.r, max(transmission.g, transmission.b)));
                    // Emit premultiplied energy directly: an UNorm8 blend
                    // factor can quantize tiny straight alpha (.0056 -> 1/255)
                    // and turn a source17 white rule into gamma13.
                    result.rgb = emitted;
                    // Black over white remains exact; other backdrops have a
                    // measured error. No framebuffer read or actor recoloring.
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                    clip(result.a - .001);
                #endif
                return result;
            }
            ENDCG
        }
    }
    Fallback Off
}
