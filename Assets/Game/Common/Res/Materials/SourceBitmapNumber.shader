Shader "AstralOath/UI/SourceBitmapNumber"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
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

        // TMP synchronizes fallback submesh culling from its parent material.
        // UI/Default's actual pass remains Cull Off; this is TMP metadata.
        _CullMode ("TMP Cull Mode", Float) = 0
        // TMP's non-SDF GetPadding adds one to this value. Original numeral
        // glyph metrics already contain their whole transparent PNG quad.
        _Padding ("TMP Quad Padding", Float) = -1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="True" }
        // Reuse the real UI blend, rasterization, stencil and clipping pass.
        // No duplicate font fragment program and no pixel-snap approximation.
        UsePass "UI/Default/Default"
    }
    Fallback Off
}
