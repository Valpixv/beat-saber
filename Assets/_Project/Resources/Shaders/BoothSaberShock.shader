// Shock ring lying in the plane of the cut: knife-sharp front, soft wake, torn by streaks as it runs out.
Shader "BoothSaber/Shock"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _T ("Progress 0..1", Range(0,1)) = 0
        _Seed ("Seed", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+50" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "BoothSaberFx.cginc"
            float4 _Color; float _T, _Seed;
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
                float r = length(i.p), q = 1 - _T;
                float turn = atan2(i.p.y, i.p.x) / 6.2831853 + 0.5;
                float R = 0.97 * (1 - q * q * q) + 0.03;
                float wake = 0.22 * q + 0.02;
                float tear = BSNoise2(float2(turn * 90, r * 3 + _Seed)) * 0.6 + BSNoise2(float2(turn * 21, r * 5 - _Seed)) * 0.4;
                float front = smoothstep(R + 0.012, R - 0.004, r);
                float body = front * smoothstep(R - wake, R, r);
                float edge = front * smoothstep(R - 0.03 * q - 0.008, R, r);
                float a = (body * body * tear * tear * tear * 1.6 + edge * (0.55 + 0.45 * tear)) * q * smoothstep(1, 0.94, r);
                return float4(lerp(_Color.rgb, float3(1,1,1), edge * 0.8) * 1.4, a * _Color.a);
            }
            ENDCG
        }
    }
}
