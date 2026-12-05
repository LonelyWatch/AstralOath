Shader "AstralOath/UI/SkeletonSurface"
{
    Properties
    {
        [PerRendererData] _MainTex ("Premultiplied native render target", 2D) = "black" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" }
        Stencil { Ref [_Stencil] Comp [_StencilComp] Pass [_StencilOp] ReadMask [_StencilReadMask] WriteMask [_StencilWriteMask] }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 2.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct Input { float4 position:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct Varying { float4 position:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; float2 local:TEXCOORD1; };
            sampler2D _MainTex;
            float4 _Color, _ClipRect;
            Varying Vert(Input v)
            {
                Varying o; o.position=UnityObjectToClipPos(v.position); o.uv=v.uv; o.color=v.color*_Color; o.local=v.position.xy; return o;
            }
            float4 Frag(Varying i):SV_Target
            {
                // Core produces premultiplied linear color. Do not multiply its RGB by texture alpha again.
                float4 value=tex2D(_MainTex,i.uv);
                float coverage=i.color.a;
                #ifdef UNITY_UI_CLIP_RECT
                coverage*=UnityGet2DClipping(i.local,_ClipRect);
                #endif
                value.rgb*=i.color.rgb*coverage;
                value.a*=coverage;
                // Additive regions may have RGB with zero coverage; preserve that light when alpha clipping.
                #ifdef UNITY_UI_ALPHACLIP
                clip(max(value.a,max(value.r,max(value.g,value.b)))-.001);
                #endif
                return value;
            }
            ENDCG
        }
    }
    Fallback Off
}
