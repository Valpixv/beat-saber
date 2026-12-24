// The flash of a hit, one camera-facing quad: white-hot core, spikes shooting out, a long flare along the cut.
// Premultiplied, so it can also darken what is behind it: the flash then reads on a bright booth as well as on black.
Shader "BoothSaber/Impact"
{
    Properties
    {
        _Color ("Hand colour", Color) = (1,1,1,1)
        _T ("Progress 0..1", Range(0,1)) = 0
        _Seed ("Seed", Float) = 0
        _Power ("Strength 0..1", Range(0,1)) = 1
        _Light ("Brightness", Float) = 1
        _Dark ("Dark backing", Range(0,1)) = 0.6
    }
    SubShader
    {
        Tags { "Queue"="Transparent+60" "RenderType"="Transparent" "IgnoreProjector"="True" }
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
            float4 _Color; float _T, _Seed, _Power, _Light, _Dark;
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

            // n needles around the circle, each with its own length, width and start; they shoot out, then their tails follow.
            float Needles(float turn, float r, float along, float n, float salt, float reach, float fat)
            {
                float x = turn * n;
                float id = fmod(floor(x), n) + salt + _Seed;
                float h1 = BSHash(id * 12.9898), h2 = BSHash(id * 78.233), h3 = BSHash(id * 37.719);
                float len = reach * lerp(0.35, 1, h1) * lerp(0.7, 1, along * along) * lerp(0.75, 1, _Power);
                float k = saturate((_T - h2 * 0.06) / lerp(0.62, 0.95, h3));
                float o = 1 - k, o2 = o * o;
                float head = len * (1 - o2 * o2 * o2), tail = len * k * k * 1.03;
                float u = saturate((r - tail) / max(head - tail, 1e-3));
                float axis = abs(frac(x) - 0.5 + (h2 - 0.5) * 0.5) * 6.2831853 / n * r; // distance from the needle's middle line
                float w = fat * lerp(0.35, 1, h3 * h3) * (1 - u) * smoothstep(0, 0.10, u);
                return smoothstep(w, w * 0.4 - 1e-5, axis) * step(tail, r) * step(r, head);
            }

            float4 frag (v2f i) : SV_Target
            {
                float2 p = i.p;
                float r = length(p), t = _T, q = 1 - t;
                float turn = atan2(p.y, p.x) / 6.2831853 + 0.5;
                float along = abs(p.x) / max(r, 1e-3); // 1 along the cut, 0 across it

                // Core: a jagged star that collapses within a few frames.
                float x = turn * 17, id = fmod(floor(x), 17) + _Seed;
                float jag = lerp(lerp(0.75, 2.3, BSHash(id * 91.17)) * lerp(0.8, 1.35, along), 0.62, pow(abs(frac(x) - 0.5) * 2, 0.55));
                float coreR = 0.25 * q * q * q * q * jag;
                float core = smoothstep(coreR, coreR * 0.72 - 1e-5, r) * smoothstep(0, 0.12, q);
                float bloom = exp(-r * r / (0.10 * q + 0.004)) * q * q;
                float needles = Needles(turn, r, along, 13, 0, 1, 0.036) + Needles(turn, r, along, 29, 40, 0.62, 0.02);
                // Flare: long and thin along the cut, short across.
                float fx = exp(-abs(p.y) * lerp(22, 190, t)) * saturate(1 - abs(p.x) * lerp(0.95, 1.6, t)) * q;
                float fy = exp(-abs(p.x) * lerp(60, 260, t)) * saturate(1 - abs(p.y) * lerp(1.5, 3.2, t)) * q;
                float white = saturate(core + needles * 0.9 + fx * 1.1 + fy * 0.8);
                float tint = bloom * 0.9 + needles * 0.3 + fx * 0.4;
                float3 c = (_Color.rgb * tint * 1.5 + float3(1,1,1) * white * 1.7) * _Light;
                float dark = smoothstep(1.0, 0.3, r) * saturate(1 - t * 1.6) * _Dark;
                return float4(c, saturate(max(dark, saturate(white + tint) * _Light)));
            }
            ENDCG
        }
    }
}
