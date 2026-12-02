// Shared by the game's shaders: value noise (the same as AshenLit's own) and the fog factor.
#ifndef ASHEN_SHARED_INCLUDED
#define ASHEN_SHARED_INCLUDED

float AshenHash(float3 p)
{
    p = frac(p * 0.3183099 + 0.1);
    p *= 17.0;
    return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
}

float AshenNoise(float3 x) // 0..1
{
    float3 i = floor(x), f = frac(x);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(lerp(AshenHash(i), AshenHash(i + float3(1, 0, 0)), f.x), lerp(AshenHash(i + float3(0, 1, 0)), AshenHash(i + float3(1, 1, 0)), f.x), f.y),
                lerp(lerp(AshenHash(i + float3(0, 0, 1)), AshenHash(i + float3(1, 0, 1)), f.x), lerp(AshenHash(i + float3(0, 1, 1)), AshenHash(i + float3(1, 1, 1)), f.x), f.y), f.z);
}

// URP's exponential fog factor, capped so no surface is more than 18 % fog: the courtyard gets its depth from the fog, the
// far silhouettes already carry theirs in their paint (art-style «Окружение»), so fog on top of it would veil them twice.
// For FOG_EXP the fog is 1 - 2^-factor, so the cap is -log2(1 - 0.18). ponytail: assumes exponential fog, the only mode used.
half AshenFogFactor(float zPositionCS)
{
    return min(ComputeFogFactor(zPositionCS), 0.2863);
}

#endif
