// Frozen time breaking: cracks race through the air from the cut while the world stands still (_T 0..1), then the pieces
// fly apart and shrink away (_Break 0..1). The pattern is one picture of struck glass (Resources/Fx/cracks.bytes, drawn by
// QA/v3/make_cracks.py), turned a different way for every hit: R = distance to a crack, G B = two random numbers per piece.
Shader "BoothSaber/Shatter"
{
    Properties
    {
        _Cracks ("Struck glass", 2D) = "black" {}
        _Color ("Hand colour", Color) = (1,1,1,1)
        _ColorB ("Colour of the other side (both hands at once)", Color) = (1,1,1,1)
        _T ("Cracks grown 0..1", Range(0,1)) = 0
        _Break ("Broken 0..1", Range(0,1)) = 0
        _Seed ("Seed", Float) = 0
        _Light ("Brightness", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+48" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "BoothSaberFx.cginc"
            sampler2D _Cracks; float4 _Color, _ColorB; float _T, _Break, _Seed, _Light;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 p : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.p = i.uv * 2 - 1;
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float fly = 1 - (1 - _Break) * (1 - _Break);
                float2 p = i.p / (1 + 0.4 * fly); // everything moves outwards
                float r = length(p);
                clip(1 - r);
                float turn = _Seed * 2.4, sn = sin(turn), cs = cos(turn);
                float2 m = float2(p.x * cs - p.y * sn, p.x * sn + p.y * cs);
                m.x *= frac(_Seed * 0.37) > 0.5 ? 1 : -1;
                float4 t = tex2D(_Cracks, m * 0.5 + 0.5);
                float e = t.r * t.r * 0.15; // 0 on a crack

                // Cracks race outwards, each direction at its own pace.
                float reach = lerp(0.55, 1.05, BSNoise2(p / max(r, 1e-3) * 2.6 + 9 + _Seed)) * (1 - pow(1 - _T, 4));
                float fade = smoothstep(1, 0.3, r) * smoothstep(reach + 0.02, reach - 0.12, r);
                float inner = fade * smoothstep(0.95, 0.15, r / max(reach, 0.01)); // the light in the pieces stays near the cut
                float3 col = lerp(_Color.rgb, _ColorB.rgb, smoothstep(-0.16, 0.16, i.p.x + (t.g - 0.5) * 0.12));

                float gap = saturate(_Break * 1.4 - t.g * 0.35);
                float edge = e - gap * gap * 0.1;
                float left = step(0, edge);
                float thin = (0.0034 + 0.0042 * r) * lerp(1.35, 0.8, saturate(r * 2));
                float line_ = smoothstep(thin, thin * 0.3, edge) * left;
                float glow = exp(-edge * 42) * left;
                // Some pieces catch the light; while they tumble it runs over them.
                float a = t.g * 6.2831853;
                float shine = 0.5 + 0.5 * sin(dot(p, float2(cos(a), sin(a))) * 11 + t.b * 40 + _Break * 16);
                float sheen = (pow(t.b, 7) * 0.8 + pow(shine, 6) * saturate(_Break * 6) * 0.9) * left;

                float light = (1 - _Break * _Break) * _Light;
                float3 c = (float3(1,1,1) * line_ * 1.35 + col * glow * 0.42) * fade + (col * 0.05 * left + lerp(col, float3(1,1,1), 0.25) * sheen * 0.6) * inner;
                return float4(c * light, saturate((line_ * 0.7 + glow * 0.15) * fade + sheen * 0.3 * inner) * saturate(light));
            }
            ENDCG
        }
    }
}
