#ifndef SAGA_FOG_INCLUDED
#define SAGA_FOG_INCLUDED

#include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Sky.hlsl"

// the sky that would be drawn behind this point, so fully fogged geometry is indistinguishable from empty sky
half3 SagaFogColor(float3 positionWS)
{
    float3 viewDirection = normalize(positionWS - _WorldSpaceCameraPos);
    return half3(SagaSkyRadiance(viewDirection));
}

// URP's fog amount (mode, density, fog off) with the sky's color in place of the flat unity_FogColor
half3 SagaMixFog(half3 color, float3 positionWS, half fogFactor)
{
    return MixFogColor(color, SagaFogColor(positionWS), fogFactor);
}

#endif
