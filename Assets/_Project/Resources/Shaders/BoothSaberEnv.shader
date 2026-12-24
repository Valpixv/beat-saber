// Arena lights: additive, pulsing with the music. The pulse travels towards the player (_Travel = pulses per metre).
// _BSPhase = beat position (0..1), _BSBeat = how strong the pulse is now, _BSEnergy = combo heat; set by ArenaEnvironment.
// _BSSurge: every hit sends a surge of light through the arena.
// _BSHitL/_BSHitR = last hit of each hand (seconds ago, power, x, z), set by ImpactFx: light races away from the player on that side.
Shader "BoothSaber/Env"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Texture", 2D) = "white" {}
        _Pulse ("Share of the light that follows the beat", Range(0,1)) = 0.6
        _Travel ("Pulses per metre", Float) = 0.04
        _Fade ("Fade along V", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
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
            sampler2D _MainTex; float4 _MainTex_ST; float4 _Color;
            float _Pulse, _Travel, _Fade, _BSPhase, _BSBeat, _BSEnergy, _BSSurge; float4 _BSHitL, _BSHitR;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 xz : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.uv = TRANSFORM_TEX(i.uv, _MainTex);
                o.xz = mul(unity_ObjectToWorld, i.vertex).xz;
                return o;
            }
            float HitWave(float4 h, float z)
            {
                float d = z - h.x * 52;
                return h.y * exp(-d * d * (d > 0 ? 0.35 : 0.018)) * saturate(1.15 - h.x * 1.7); // sharp front, long wake
            }
            float4 frag (v2f i) : SV_Target
            {
                float hit = lerp(HitWave(_BSHitL, i.xz.y), HitWave(_BSHitR, i.xz.y), smoothstep(-0.4, 0.4, i.xz.x));
                float w = 1 - frac(_BSPhase + i.xz.y * _Travel);
                w *= w; w *= w;
                float light = 1 - _Pulse + _Pulse * lerp(0.35, w * 1.8, _BSBeat);
                float a = tex2D(_MainTex, i.uv).a * _Color.a * (light * (0.75 + 0.6 * _BSEnergy) * (1 + _BSSurge) + hit * 1.8);
                a *= pow(max(1 - i.uv.y, 0.001), _Fade);
                return float4(lerp(_Color.rgb, float3(1,1,1), saturate(hit * 0.55)), a);
            }
            ENDCG
        }
    }
}
