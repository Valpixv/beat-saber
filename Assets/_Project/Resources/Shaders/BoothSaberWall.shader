// Glass wall: nearly clear middle, colour gathering at the borders, slow scan lines. The mesh is a unit cube scaled to the wall.
Shader "BoothSaber/Wall"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,0.07)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-40" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Back
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float4 _Color;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 o : TEXCOORD0; float3 half_ : TEXCOORD1; float3 n : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                float3 scale = float3(length(unity_ObjectToWorld._m00_m10_m20), length(unity_ObjectToWorld._m01_m11_m21), length(unity_ObjectToWorld._m02_m12_m22));
                o.o = i.vertex.xyz * scale;
                o.half_ = scale * 0.5;
                o.n = abs(i.normal);
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float3 d3 = i.half_ - abs(i.o) + step(0.5, i.n) * 100; // metres to the border, ignoring the face's own axis
                float d = min(d3.x, min(d3.y, d3.z));
                float border = exp(-d * 9);
                float scan = frac((i.o.y + i.o.z * 0.5) * 1.6 - _Time.y * 0.35);
                scan = smoothstep(0.86, 0.98, scan) * 0.5;
                return float4(lerp(_Color.rgb, float3(1,1,1), border * 0.25), saturate(_Color.a * (1 + border * 4 + scan)));
            }
            ENDCG
        }
    }
}
