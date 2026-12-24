// The inside of a sliced block: white-hot at first, cooling through the hand colour to dark crust with glowing cracks.
// _Emission is the heat (about 3 fresh, 0 cold).
Shader "BoothSaber/CutFace"
{
    Properties
    {
        _Color ("Hand colour", Color) = (1,1,1,1)
        _Emission ("Heat", Float) = 1.4
        _Dissolve ("Burnt away 0..1", Range(0,1)) = 0
        _Middle ("Middle of the block", Vector) = (0,0,0,0)
        _Half ("Half size of the block", Vector) = (0.5,0.5,0.5,0)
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
            float4 _Color, _Middle, _Half; float _Emission, _Dissolve;
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 o : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.o = i.vertex.xyz;
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float n = BSNoise3(i.o * 19) * 0.6 + BSNoise3(i.o * 47) * 0.4;
                float crack = 1 - smoothstep(0.0, 0.10, abs(n - 0.5));
                float heat = max(_Emission, 0);
                float melt = saturate(heat * 0.85 - n * 0.9 + 0.1);
                float3 crust = _Color.rgb * (0.16 + 0.3 * n) + _Color.rgb * crack * (0.6 + heat);
                float3 hot = lerp(_Color.rgb * 1.5, float3(1.9, 1.9, 1.9), saturate(heat * 0.55 - n * 0.45));
                float3 c = lerp(crust, hot, melt);
                float3 out_ = abs(i.o - _Middle.xyz) / max(_Half.xyz, 1e-3); // 1 = the skin of the block
                float rim = smoothstep(0.72, 0.98, max(out_.x, max(out_.y, out_.z)));
                c += lerp(_Color.rgb, float3(1,1,1), saturate(heat * 0.5)) * rim * (0.5 + min(heat, 1.2));
                #ifdef BS_DISSOLVE
                c = lerp(c, lerp(_Color.rgb, float3(1,1,1), 0.45) * 2.4, BSBurn(i.o, _Dissolve));
                #endif
                return float4(c, 1);
            }
            ENDCG
        }
    }
}
