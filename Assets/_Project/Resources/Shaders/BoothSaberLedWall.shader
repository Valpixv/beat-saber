// Stage LED wall in one draw: equaliser columns that jump with the beat, kept dark behind the lanes so blocks stay readable.
Shader "BoothSaber/LedWall"
{
    Properties
    {
        _Color ("Left colour", Color) = (1,0.2,0.2,1)
        _ColorB ("Right colour", Color) = (0.2,0.4,1,1)
        _Bars ("Columns", Float) = 48
        _Rows ("Rows", Float) = 22
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry+10" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float4 _Color, _ColorB, _BSHitL, _BSHitR; float _Bars, _Rows, _BSPhase, _BSBeat, _BSEnergy, _BSSurge;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.uv = i.uv;
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float2 g = i.uv * float2(_Bars, _Rows);
                float2 id = floor(g), f = frac(g);
                float h = frac(sin(id.x * 12.9898) * 43758.5453);
                float slow = 0.5 + 0.5 * sin(_Time.y * (0.8 + h * 1.6) + h * 40);
                float kick = pow(1 - _BSPhase, 2) * _BSBeat;
                float level = 0.10 + slow * 0.25 + kick * (0.2 + 0.4 * h) + _BSEnergy * 0.12;
                // A hit throws the columns on its side up; they fall back in a third of a second.
                float hit = lerp(_BSHitL.y * exp(-_BSHitL.x * 7), _BSHitR.y * exp(-_BSHitR.x * 7), smoothstep(0.4, 0.6, i.uv.x));
                level += hit * (0.25 + 0.35 * h);
                float side = abs(i.uv.x - 0.5) * 2;
                level *= 0.45 + 0.75 * side;
                float on = step((id.y + 0.5) / _Rows, level);
                float2 fw = fwidth(g);
                float2 cell = smoothstep(0.08, 0.08 + fw + 0.02, f) * smoothstep(0.08, 0.08 + fw + 0.02, 1 - f);
                float px = lerp(cell.x * cell.y, 0.7, saturate(max(fw.x, fw.y) * 1.5));
                float3 tint = lerp(_Color.rgb, _ColorB.rgb, i.uv.x);
                float readable = lerp(0.25, 1, smoothstep(0.1, 0.5, side));
                float3 c = tint * px * (0.035 + on * readable * (0.35 + 0.35 * kick + 0.2 * _BSEnergy + 0.5 * hit)) * (1 + 0.7 * _BSSurge);
                return float4(c, 1);
            }
            ENDCG
        }
    }
}
