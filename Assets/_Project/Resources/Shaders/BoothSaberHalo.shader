// Soft glow around a blade without post effects (Quest): brightest where the shell faces the eye, gone at its outline.
Shader "BoothSaber/Halo"
{
    Properties
    {
        _Color ("Hand colour", Color) = (1,1,1,1)
        _Emission ("Emission", Float) = 1.2
        _Strength ("Strength", Float) = 0.32
        _Power ("Fall-off", Float) = 2.5
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Back
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float4 _Color; float _Emission, _Strength, _Power;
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
                float f = saturate(dot(normalize(i.n), normalize(i.v)));
                return float4(_Color.rgb, saturate(pow(f, _Power) * _Strength * _Emission));
            }
            ENDCG
        }
    }
}
