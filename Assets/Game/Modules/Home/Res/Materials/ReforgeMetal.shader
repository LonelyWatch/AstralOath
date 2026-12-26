Shader "AstralOath/Home/ReforgeMetal"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha One, Zero One
        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct Vertex { float4 pos:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Pixel { float4 pos:SV_POSITION; float2 xy:TEXCOORD0; half4 color:COLOR; };
            Pixel Vert(Vertex v)
            {
                Pixel o;
                o.pos = UnityObjectToClipPos(v.pos);
                o.xy = v.uv * 2.0 - 1.0;
                o.color = v.color;
                return o;
            }
            float2 turn(float2 p, float a)
            {
                float s,c;
                sincos(a,s,c);
                return float2(p.x*c - p.y*s,p.x*s + p.y*c);
            }
            float box(float2 p,float2 b)
            {
                float2 d = abs(p)-b;
                return max(d.x,d.y);
            }
            float strokeBand(float d,float k)
            {
                return saturate(1.0 - abs(d) * k);
            }
            // 按角度划分火星轨迹，各簇有各自的起点、漂移和亮度。
            float sparks(float r, float a, float t)
            {
                float k = (a * .15915494 + .5) * 48.0;
                float seed = frac(floor(k) * .618034);
                float travel = frac(seed * 41.73 + t * (.25 + .39 * seed));
                float ray = strokeBand(frac(k) - .48 - .28 * travel, 15 + 40 * seed);
                float star = strokeBand(r - .3 - .64 * travel, 36 + 75 * seed);
                return ray * star * (1 - travel) * 3;
            }
            half3 dial(float2 p,float r,float a,float t)
            {
                float s = .8 + .2*sin(t*3.2);
                float2 wheel = turn(p,t*.32);
                float outer = strokeBand(box(wheel,.575),153) + strokeBand(box(turn(wheel, .7854),.575),140);
                float inner = strokeBand(r-.48,220) + strokeBand(r-.40,158) + .58*strokeBand(r-.382,216);
                float arc = frac((a + t*.22)*5.092958)-.5;
                float rune = strokeBand(abs(arc) + (r-.42)*4-.28,13) * strokeBand(r-.44,25);
                float2 socket = turn(p,-t*.19);
                socket = abs(socket);
                socket = float2(max(socket.x,socket.y),min(socket.x,socket.y));
                socket = abs(turn(socket,-.392699));
                float gem = abs(socket.x-.595)*8.6 + socket.y*19.2;
                float facet = step(gem,1) * (.24 + .64*step(.595,socket.x) + .49*strokeBand(gem-.72,3));
                float2 q = abs(wheel) - float2(.54,.54);
                float corner = strokeBand(box(q,.065),120);
                float g = (1-smoothstep(.03,.77,r))*s + .31*strokeBand(r-.44,6);
                float hot = strokeBand(r-.34,14) * (.49 + .27*sin(4*a - t*4) + .23*cos(7*a + t*2));
                float light = .54 + .46*cos(a-t*1.65);
                float flare = pow(saturate(1-abs(r-.49)*3.5),4.0);
                float ribbon = strokeBand(r-.45-.015*sin(a*9+t*4),49)*(.28+light*.72);
                return half3(.9,.089,.003)*(outer*.44+inner*.64+g*.22+hot+rune+ribbon+light*flare*.6)
                    + half3(1,.43,.063)*(facet*(.42+light*1.63)+corner*.63+sparks(r,a,t)) + half3(.05,.016,.002)*strokeBand(r-.53,3);
            }
            // 沿砧面展开两次冲击。t 来自界面时钟，动画不参与交易结算。
            half3 anvil(float2 p,float r,float t)
            {
                float x=abs(p.x);
                float face = box(p+float2(0,.045),float2(.39,.041));
                float shoulder = max(x-.38-p.y*.59,abs(p.y+.14)-.075);
                float stem = max(x-.138-1.9*(p.y+.30)*(p.y+.30),abs(p.y+.29)-.118);
                float foot = max(x-.33+(p.y+.46)*.52,abs(p.y+.46)-.063);
                float baseD = min(min(face,shoulder),min(stem,foot));
                float first = abs(t-.32), second = abs(t-.78);
                float lift = min(1.0, min(first,second)*5.2);
                float2 h = p-float2(0,.153+.25*lift);
                h = turn(h,.36*lift);
                float head = max(abs(h.x)-.087-.17*abs(h.y),abs(h.y)-.15);
                float edge = box(abs(h)-float2(0,.133),float2(.133,.022));
                float handle = box(h+float2(.19,0),float2(.27,.028));
                float hammer = min(min(head,edge),handle);
                float d=min(baseD,hammer);
                float impact = saturate(1 - min(first,second)*6);
                float bounce = saturate(1 - t*.32);
                float halo = saturate(1-r*1.12);
                float blast = saturate(1-min(first,second)*3.8);
                float2 fl = float2(x,p.y-.025);
                float jet = (strokeBand(fl.y-x*.29,21)+strokeBand(fl.y-x*.76,28)+strokeBand(fl.y-x*.51,13))*saturate(.96-r)*impact;
                float metal = (.43 + .38*strokeBand(d,75) + .15*cos(p.y*31+3*p.x) + .79*impact)*(1-smoothstep(-.003,.004,d));
                float ring = strokeBand(r-.84*(1-blast)-.08,26)*.42*blast;
                float seam = strokeBand(h.y,64)*step(head,.002)+strokeBand(p.y+.08,71)*step(face,.002);
                float eye = strokeBand(length(h)-.047,87);
                float shine = strokeBand(d,16)*.27 + 3*jet + strokeBand(d,85) + halo*halo*(.65+impact) + ring;
                metal = max(0,metal-.32*seam)+eye;
                half3 color = half3(1,.12,.49)*shine + half3(1,.75,.85)*metal;
                return color * bounce + half3(1,.88,.8)*impact*1.65*saturate(1-r*1.65);
            }
            half4 Frag(Pixel i):SV_Target
            {
                float2 p=i.xy;
                float r=length(p), a=atan2(p.y,p.x+1e-6);
                float t=_Time.y;
                half3 light;
                if (i.color.b > .5)
                    light=anvil(p,r,i.color.r) + half3(1,.48,.14)*sparks(r,a,i.color.r*3);
                else if (i.color.g > .5)
                {
                    float v = sin(a*19 + t*.67)*.5+.5;
                    float ray = v*v*v*v*(.7 + .3*cos(a*7-t));
                    float halo = saturate(1-r);
                    light=half3(1,.63,.128)*((.35+ray*1.64)*halo*halo*halo+sparks(r,a,t)*.9);
                }
                else light=dial(p,r,a,t);
                return half4(light,i.color.a * (1-smoothstep(.74,1,r)));
            }
            ENDCG
        }
    }
}
