// Logo block: brand-tinted body, crisp emissive edges computed from the UVs, and the logo sampled at full resolution.
// UV.x 0..0.5 = front/back faces, 0.5..1 = sides (same layout the slicer keeps on cut halves).
Shader "BoothSaber/Block"
{
    Properties
    {
        _Color ("Hand colour", Color) = (1,1,1,1)
        _MainTex ("Logo", 2D) = "black" {}
        _LogoFit ("Logo size on the face (xy)", Vector) = (0.6,0.6,0,0)
        _LogoTrue ("Logo keeps its own colours", Range(0,1)) = 0
        _LogoRot ("Front logo counter-rotation (radians)", Float) = 0
        _Emission ("Emission", Float) = 0.15
        _EdgeGlow ("Edge glow", Float) = 1.6
        _Rim ("Rim", Float) = 0.5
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

            sampler2D _MainTex;
            float4 _Color, _LogoFit;
            float _LogoTrue, _LogoRot, _Emission, _EdgeGlow, _Rim, _Dissolve;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 n : TEXCOORD1; float3 v : TEXCOORD2; float3 o : TEXCOORD3; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert (appdata i)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(i.vertex);
                o.uv = i.uv;
                o.n = UnityObjectToWorldNormal(i.normal);
                o.v = WorldSpaceViewDir(i.vertex);
                o.o = i.vertex.xyz;
                return o;
            }

            float4 frag (v2f i) : SV_Target
            {
                float side = step(0.5001, i.uv.x);
                float2 f = float2(saturate(i.uv.x * 2 - side), i.uv.y);
                float2 fw = fwidth(i.uv) * float2(2, 1);
                float d = min(min(f.x, 1 - f.x), min(f.y, 1 - f.y));
                float aa = max(max(fw.x, fw.y), 0.002);
                float edge = 1 - smoothstep(0.055, 0.055 + aa * 1.5, d);
                float halo = saturate(1 - d / 0.2); halo *= halo * 0.35;

                float3 n = normalize(i.n);
                float ndl = saturate(dot(n, normalize(float3(0.3, 0.8, -0.5)))) * 0.5 + 0.5;
                float rim = pow(1 - saturate(dot(n, normalize(i.v))), 3) * _Rim;
                float3 body = _Color.rgb * (0.42 + 0.22 * f.y) * ndl;

                // Logo: upright on the front face whatever way the block is turned.
                float rot = _LogoRot * (1 - side);
                float s = sin(rot), c = cos(rot);
                float2 q = f - 0.5;
                q = float2(c * q.x - s * q.y, s * q.x + c * q.y);
                float2 l = q / _LogoFit.xy + 0.5;
                float inside = step(0, l.x) * step(l.x, 1) * step(0, l.y) * step(l.y, 1);
                float4 t = tex2D(_MainTex, l);
                float a = t.a * inside;
                float3 logo = lerp(lerp(_Color.rgb, float3(1,1,1), 0.82), t.rgb, _LogoTrue);

                float3 col = lerp(body, logo, a);
                col += _Color.rgb * (rim + halo + _Emission * (1 - a) * 0.6);
                col = lerp(col, lerp(_Color.rgb, float3(1,1,1), 0.25) * _EdgeGlow, edge);
                #ifdef BS_DISSOLVE
                col = lerp(col, lerp(_Color.rgb, float3(1,1,1), 0.45) * 2.4, BSBurn(i.o, _Dissolve));
                #endif
                return float4(col, 1);
            }
            ENDCG
        }
    }
}
