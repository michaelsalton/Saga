#ifndef SAGA_STANDARD_HEX_TILING_INCLUDED
#define SAGA_STANDARD_HEX_TILING_INCLUDED

#include "Packages/com.saltbox.saga/Rendering/Standard/Shaders/StandardInput.hlsl"

// Hex-tiling after Mikkelsen 2022, "Practical Real-Time Hex-Tiling" (JCGT), offset-only: no rotation, so normals need no correction

struct SagaHexCells
{
    float2 offsetA;
    float2 offsetB;
    float2 offsetC;
    float3 weights;
};

// arithmetic hash (Hoskins, "Hash without Sine"); sin-based hashes lose precision at large uv and the pattern starts repeating
float2 SagaHexHash(float2 vertex)
{
    float3 mixed = frac(vertex.xyx * float3(0.1031, 0.1030, 0.0973));
    mixed += dot(mixed, mixed.yzx + 33.33);
    return frac((mixed.xx + mixed.yz) * mixed.zy);
}

SagaHexCells SagaHexCellsAt(float2 uv)
{
    // 2*sqrt(3): about one hex cell per texture repeat
    float2 scaled = uv * 3.4641016;
    // shears the triangle lattice onto a square one, where floor() finds the cell
    float2 skewed = float2(scaled.x - 0.57735027 * scaled.y, 1.15470054 * scaled.y);
    float2 cell = floor(skewed);
    float3 local = float3(frac(skewed), 0.0);
    local.z = 1.0 - local.x - local.y;
    // each skewed square holds two triangles; 1 when the pixel is in the far one
    float upper = step(0.0, -local.z);
    float flip = 2.0 * upper - 1.0;

    SagaHexCells hex;
    hex.weights = float3(-local.z * flip, upper - local.y * flip, upper - local.x * flip);
    hex.offsetA = SagaHexHash(cell + float2(upper, upper));
    hex.offsetB = SagaHexHash(cell + float2(upper, 1.0 - upper));
    hex.offsetC = SagaHexHash(cell + float2(1.0 - upper, upper));
    return hex;
}

// feature is 0-1 per patch (luminance, or height under POM); the patch with the stronger feature wins the blend instead of all three averaging to grey
float3 SagaHexWeights(float3 barycentric, float3 feature)
{
    float3 bias = lerp(1.0, feature, _HexFeatureBias);
    // max: float error leaves tiny negatives near edges, and pow of a negative is NaN
    float3 weights = bias * pow(max(barycentric, 0.0), _HexBlendSharpness);
    return weights * rcp(max(dot(weights, 1.0), 1e-5));
}

float3 SagaHexLuminance(half3 colorA, half3 colorB, half3 colorC)
{
    float3 luminanceWeights = float3(0.2126, 0.7152, 0.0722);
    return float3(dot(colorA, luminanceWeights), dot(colorB, luminanceWeights), dot(colorC, luminanceWeights));
}

// gradients from the unshifted uv: the offset jumps where the vertex set changes, and ddx across that jump would pick the smallest mip along every cell edge
half4 SagaHexSample(TEXTURE2D_PARAM(tex, samp), SagaHexCells hex, float2 uv, float2 uvDdx, float2 uvDdy)
{
    return SAMPLE_TEXTURE2D_GRAD(tex, samp, uv + hex.offsetA, uvDdx, uvDdy) * half(hex.weights.x)
         + SAMPLE_TEXTURE2D_GRAD(tex, samp, uv + hex.offsetB, uvDdx, uvDdy) * half(hex.weights.y)
         + SAMPLE_TEXTURE2D_GRAD(tex, samp, uv + hex.offsetC, uvDdx, uvDdy) * half(hex.weights.z);
}

#endif
