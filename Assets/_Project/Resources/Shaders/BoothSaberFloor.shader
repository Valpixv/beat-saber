// Arena floor: sharp grid at any distance, left/right saber colours, beat waves running at the player, fades out all around.
Shader "BoothSaber/Floor"
{
    Properties
    {
        _Color ("Left colour", Color) = (1,0.2,0.2,1)
        _ColorB ("Right colour", Color) = (0.2,0.4,1,1)
        _Base ("Floor colour", Color) = (0.01,0.01,0.03,1)
        _Grid ("Grid strength", Float) = 0.5
        _Cell ("Cell size (m)", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent-100" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float4 _Color, _ColorB, _Base, _BSHitL, _BSHitR; float _Grid, _Cell, _BSPhase, _BSBeat, _BSEnergy, _BSSurge;
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 w : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.w = mul(unity_ObjectToWorld, i.vertex).xyz;
                return o;
            }
            // A ring of light runs over the floor from under the block that was cut.
            float Ripple(float4 h, float2 xz)
            {
                float d = length(xz - h.zw) - h.x * 13;
                return h.y * exp(-d * d * (d > 0 ? 9 : 0.8)) * saturate(1.1 - h.x * 1.8);
            }
            float4 frag (v2f i) : SV_Target
            {
                float2 g = i.w.xz / _Cell;
                float2 fw = max(fwidth(g), 1e-4);
                float2 dist = abs(frac(g - 0.5) - 0.5);
                float2 l = saturate(1.5 - dist / fw) * saturate(0.6 / (fw * 12)); // lines thinner than a pixel fade instead of shimmering
                float grid = max(l.x, l.y);
                float w = 1 - frac(_BSPhase + i.w.z * 0.05);
                w *= w; w *= w;
                float beat = lerp(0.3, w, _BSBeat);
                float3 tint = lerp(_Color.rgb, _ColorB.rgb, smoothstep(-2.5, 2.5, i.w.x));
                float lane = exp(-i.w.x * i.w.x * 0.25);
                float3 c = _Base.rgb + tint * (grid * _Grid * (0.45 + beat * 1.3 + _BSEnergy * 0.5) + lane * (0.05 + 0.1 * beat)) * (1 + _BSSurge);
                float rl = Ripple(_BSHitL, i.w.xz), rr = Ripple(_BSHitR, i.w.xz);
                c += (lerp(_Color.rgb, float3(1,1,1), 0.25) * rl + lerp(_ColorB.rgb, float3(1,1,1), 0.25) * rr) * (grid * 1.5 * _Grid + 0.16);
                float2 e = float2(i.w.x / 16, (i.w.z - 9) / 22);
                float a = saturate(1.25 - 1.25 * dot(e, e));
                return float4(c, a * _Base.a);
            }
            ENDCG
        }
    }
}
