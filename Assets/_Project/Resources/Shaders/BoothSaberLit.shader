// Unlit-with-fake-light shader that works in URP and Built-in, single-pass-instanced stereo safe.
Shader "BoothSaber/Lit"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Texture", 2D) = "white" {}
        _Emission ("Emission", Float) = 0
        _Rim ("Rim", Float) = 0.35
        _Dissolve ("Burnt away 0..1 (cut halves)", Range(0,1)) = 0
    }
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
            #pragma multi_compile_local _ BS_DISSOLVE
            #include "UnityCG.cginc"
            #include "BoothSaberFx.cginc"

            sampler2D _MainTex; float4 _MainTex_ST;
            float4 _Color; float _Emission, _Rim, _Dissolve;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; float3 v : TEXCOORD2; float3 o : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert (appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.uv = TRANSFORM_TEX(i.uv, _MainTex);
                o.n = UnityObjectToWorldNormal(i.normal);
                o.v = WorldSpaceViewDir(i.vertex);
                o.o = i.vertex.xyz;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 n = normalize(i.n);
                float3 L = normalize(float3(0.3, 0.8, -0.5));
                float ndl = saturate(dot(n, L)) * 0.55 + 0.45;
                float rim = pow(1 - saturate(dot(n, normalize(i.v))), 2) * _Rim;
                float3 t = tex2D(_MainTex, i.uv).rgb;
                float3 c = _Color.rgb * t * ndl + _Color.rgb * rim + _Color.rgb * t * _Emission;
                #ifdef BS_DISSOLVE
                c = lerp(c, lerp(_Color.rgb, float3(1,1,1), 0.45) * 2.4, BSBurn(i.o, _Dissolve));
                #endif
                return float4(c, 1);
            }
            ENDCG
        }
    }
}
