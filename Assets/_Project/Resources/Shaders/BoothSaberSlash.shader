// The cut itself: a tapered blade shape that sweeps through in two frames. White-hot along its outer edge, hand colour inside,
// a dark lip around it for contrast, a hairline that makes it longer, and a tail that breaks into streaks.
Shader "BoothSaber/Slash"
{
    Properties
    {
        _Color ("Hand colour", Color) = (1,1,1,1)
        _Head ("Front of the sweep -1..1", Float) = 1
        _Tail ("End of the sweep -1..1", Float) = -2
        _Thin ("Thinning 0..1", Range(0,1)) = 0
        _Curve ("Curve", Float) = 0.35
        _Seed ("Seed", Float) = 0
        _Light ("Brightness", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+55" "RenderType"="Transparent" "IgnoreProjector"="True" }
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
            float4 _Color; float _Head, _Tail, _Thin, _Curve, _Seed, _Light;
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
                float x = i.p.x;
                float y = i.p.y - _Curve * (0.42 - x * x);
                float taper = pow(saturate(1 - x * x), 0.8) * lerp(0.45, 1, smoothstep(-1, 0.5, x));
                float w = max(taper * 0.5 * (1 - 0.8 * _Thin), 1e-4);
                float v = y / w; // -1 inner edge .. 1 outer edge
                float streak = BSNoise2(float2(x * 1.7 + _Seed, i.p.y * 22 + _Seed * 7)) * 0.65 + BSNoise2(float2(x * 4.1 - _Seed, i.p.y * 47)) * 0.35;
                float show = smoothstep(_Head + 0.01, _Head - 0.05, x) * smoothstep(_Tail - 0.06, _Tail + 0.10, x - streak * 0.9 + 0.35);

                float inside = smoothstep(1.0, 0.92, v) * smoothstep(-1, 0.1, v + (streak - 0.5) * 2.2);
                float hot = smoothstep(1.0, 0.88, v) * smoothstep(0.05, 0.62, v + (streak - 0.5) * 0.5);
                float lip = smoothstep(1.5, 1.04, v) * smoothstep(-1.5, -0.7, v);
                float hair = exp(-abs(y - w * 0.8) * 95) * saturate(1.05 - abs(x)) * (1 - _Thin);

                float3 c = (_Color.rgb * inside * 1.45 + float3(1,1,1) * (hot * 1.55 + hair * 0.9)) * show * _Light;
                float a = saturate(max(lip * 0.62, saturate(inside + hot + hair))) * show * lerp(1, _Light, 0.7);
                return float4(c, a);
            }
            ENDCG
        }
    }
}
