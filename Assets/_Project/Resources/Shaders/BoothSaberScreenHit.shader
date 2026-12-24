// The TV picture's answer to a hit: one white flash that is brightest at the cut, speed lines running towards it and a colour
// rim. Never used in a headset.
Shader "BoothSaber/ScreenHit"
{
    Properties
    {
        _Color ("Hand colour", Color) = (1,1,1,1)
        _Center ("Hit on screen 0..1", Vector) = (0.5,0.5,0,0)
        _Flash ("White", Float) = 0
        _Lines ("Speed lines", Float) = 0
        _Edge ("Colour rim", Float) = 0
        _Hole ("Size of the hit on screen", Float) = 0.2
        _Seed ("Seed", Float) = 0
        _Aspect ("Aspect", Float) = 1.78
    }
    SubShader
    {
        Tags { "Queue"="Transparent+900" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend One OneMinusSrcAlpha
        ZWrite Off
        ZTest Always
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            #include "BoothSaberFx.cginc"
            float4 _Color, _Center; float _Flash, _Lines, _Edge, _Hole, _Seed, _Aspect;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_base i)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(i.vertex);
                o.uv = i.texcoord.xy;
                return o;
            }
            // n streaks around the hit; each starts at its own distance and widens towards the edge of the picture.
            float Streaks(float turn, float r, float n, float salt, float share, float from, float fat)
            {
                float x = turn * n, id = fmod(floor(x), n) + salt + _Seed;
                float start = _Hole + lerp(from, 0.95, BSHash(id * 17.31));
                float away = saturate((r - start) * 1.5);
                float axis = abs(frac(x) - 0.5 + (BSHash(id * 53.7) - 0.5) * 0.5) * 2;
                return step(1 - share, BSHash(id * 91.17)) * smoothstep(fat * away, fat * away * 0.5 - 1e-4, axis) * saturate(away * 3);
            }
            float4 frag (v2f i) : SV_Target
            {
                float2 d = (i.uv - _Center.xy) * float2(_Aspect, 1);
                float r = length(d);
                float turn = atan2(d.y, d.x) / 6.2831853 + 0.5;
                float lines_ = saturate(Streaks(turn, r, 150, 0, 0.5, 0.2, 0.5) * 0.65 + Streaks(turn, r, 57, 90, 0.35, 0.3, 0.5)) * _Lines;
                float rim = smoothstep(0.45, 1.25, r) * _Edge;
                float flash = saturate(_Flash * (0.5 + 0.7 * exp(-r * r * 3)));
                float3 c = lerp(_Color.rgb, float3(1,1,1), saturate(flash * 2.2 - 0.25)) * flash + float3(1,1,1) * lines_ + _Color.rgb * (rim * 0.7 + lines_ * 0.4);
                return float4(c, saturate(flash + lines_));
            }
            ENDCG
        }
    }
}
