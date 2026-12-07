Shader "AstralOath/RankUpBackdrop"
{
    Properties
    {
        _MainTex ("Original gradient", 2D) = "black" {}
        _ShadeTex ("Original upper shade", 2D) = "black" {}
        _SourceWidth ("Viewport width in source units", Float) = 1280
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex, _ShadeTex;
            float _SourceWidth;

            fixed4 frag(v2f_img input) : SV_Target
            {
                float2 position = float2((input.uv.x - .5) * _SourceWidth, input.uv.y * 720);
                float3 color = tex2D(_MainTex, float2(.5 + position.x / 1600, input.uv.y)).rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = LinearToGammaSpace(color);
                #endif
                color *= 178.0 / 255.0;
                float2 shade = (position - float2(10.002, 720.003)) / float2(1457, 300) + .5;
                if (all(shade >= 0) && all(shade <= 1))
                    color *= 1 - tex2D(_ShadeTex, shade).a * (165.0 / 255.0);
                #ifndef UNITY_COLORSPACE_GAMMA
                    color = GammaToLinearSpace(color);
                #endif
                return float4(color, 1);
            }
            ENDCG
        }
    }
    Fallback Off
}
