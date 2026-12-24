// Shared by the hit effects: small noises, and the burn-away of cut pieces.
#ifndef BOOTHSABER_FX_INCLUDED
#define BOOTHSABER_FX_INCLUDED

float BSHash(float n) { return frac(sin(n) * 43758.5453); }
float BSHash2(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
float BSHash3(float3 p) { p = frac(p * 0.3183099 + 0.1) * 17; return frac(p.x * p.y * p.z * (p.x + p.y + p.z)); }

float BSNoise2(float2 x)
{
    float2 i = floor(x), f = frac(x);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(BSHash2(i), BSHash2(i + float2(1, 0)), f.x), lerp(BSHash2(i + float2(0, 1)), BSHash2(i + float2(1, 1)), f.x), f.y);
}

float BSNoise3(float3 x)
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3 - 2 * f);
    return lerp(lerp(lerp(BSHash3(i), BSHash3(i + float3(1, 0, 0)), f.x), lerp(BSHash3(i + float3(0, 1, 0)), BSHash3(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(BSHash3(i + float3(0, 0, 1)), BSHash3(i + float3(1, 0, 1)), f.x), lerp(BSHash3(i + float3(0, 1, 1)), BSHash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

// Cuts holes that eat the piece as _Dissolve goes 0 -> 1, and returns how hot the burning rim is here (0..1).
float BSBurn(float3 objectPos, float amount)
{
    float n = BSNoise3(objectPos * 15) * 0.65 + BSNoise3(objectPos * 41) * 0.35;
    float d = n - (amount * 1.12 - 0.06);
    clip(d);
    return saturate(1 - d / 0.14) * saturate(amount * 20);
}
#endif
