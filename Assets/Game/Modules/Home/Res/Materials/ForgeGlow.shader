Shader "AstralOath/Home/ForgeGlow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Silhouette ("Use sprite alpha only", Range(0,1)) = 0
        _Energy ("Light intensity", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        // These sprites store straight colour. Retain the destination alpha for page fades.
        Blend SrcAlpha One, Zero One
        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"
            struct Vertex { float4 position : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct Varyings { float4 position : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            sampler2D _MainTex;
            half _Silhouette, _Energy;
            Varyings Vert(Vertex v)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(v.position);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half4 sprite = tex2D(_MainTex, i.uv);
                sprite.rgb = lerp(sprite.rgb, half3(1,1,1), _Silhouette) * _Energy;
                // UNorm targets clamp RGB before additive blending. Expand the hot core
                // through the source alpha as well. Existing gear materials use unit energy.
                sprite.a = saturate(sprite.a * sqrt(max(1.0h, _Energy)));
                return sprite * i.color;
            }
            ENDCG
        }
    }
}
