// Saber blade: white-hot core that turns into the hand colour towards its outline. Goes over 1 so the PC bloom picks it up.
Shader "BoothSaber/Blade"
{
    Properties
    {
        _Color ("Hand colour", Color) = (1,1,1,1)
        _Emission ("Emission", Float) = 1.2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Cull Back
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float4 _Color; float _Emission;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 v : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.n = UnityObjectToWorldNormal(i.normal);
                o.v = WorldSpaceViewDir(i.vertex);
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float f = saturate(abs(dot(normalize(i.n), normalize(i.v))));
                float3 c = lerp(_Color.rgb, float3(1,1,1), 0.25 + 0.7 * f * f);
                return float4(c * (0.7 + 0.5 * _Emission), 1);
            }
            ENDCG
        }
    }
}
