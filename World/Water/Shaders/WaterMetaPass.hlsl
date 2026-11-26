#ifndef SAGA_WATER_META_PASS_INCLUDED
#define SAGA_WATER_META_PASS_INCLUDED

#pragma shader_feature EDITOR_VISUALIZATION

#include "Packages/com.saltbox.saga/World/Water/Shaders/WaterInput.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UniversalMetaPass.hlsl"

// GI rays stop at the water plane, so what bounces off it is the deep-water glow; shallow shore water can't be told apart here since this pass has no depth to read
half4 SagaWaterFragmentMeta(Varyings IN) : SV_TARGET
{
    MetaInput metaInput = (MetaInput)0;
    metaInput.Albedo = _ScatterColor.rgb;
    return UniversalFragmentMeta(IN, metaInput);
}

#endif
