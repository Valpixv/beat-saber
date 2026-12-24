// Shards thrown off by a cut (mesh particles): lit like the blocks, colour and glow from the particle.
Shader "BoothSaber/Chip"
{
    Properties { _Glow ("Glow", Float) = 0.55 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float _Glow;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float4 color : COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.n = UnityObjectToWorldNormal(i.normal);
                o.color = i.color;
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float l = saturate(dot(normalize(i.n), normalize(float3(0.3, 0.8, -0.5)))) * 0.75 + 0.3;
                return float4(i.color.rgb * (l + _Glow + i.color.a), 1);
            }
            ENDCG
        }
    }
}
