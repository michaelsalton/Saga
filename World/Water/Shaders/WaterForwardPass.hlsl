#ifndef SAGA_WATER_FORWARD_PASS_INCLUDED
#define SAGA_WATER_FORWARD_PASS_INCLUDED

#pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
#pragma multi_compile_fragment _ _SHADOWS_SOFT
// Forward+ keeps reflection probes in the cluster structure, so the probe lookup needs this to find them
#pragma multi_compile _ _CLUSTER_LIGHT_LOOP
#pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
#pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
#pragma multi_compile_fog
// vertex and fragment: the vertex places and displaces the grid, the fragment rebuilds the wave normal per pixel
#pragma shader_feature_local _GERSTNER_ON
#pragma shader_feature_local_fragment _RIPPLES_OFF
#pragma shader_feature_local_fragment _WIND_PATCHES_ON
#pragma shader_feature_local_fragment _REFRACTION_OFF
#pragma shader_feature_local_fragment _SSR_OFF
#pragma shader_feature_local_fragment _FOAM_OFF
#pragma shader_feature_local_fragment _SWASH_ON
#pragma shader_feature_local_fragment _SCATTER_PHASE_OFF
#pragma shader_feature_local_fragment _CAUSTICS_ON
#pragma shader_feature_local_fragment _CAUSTICS_DISPERSION_ON
#pragma shader_feature_local_fragment _STILL_WATER_ON

// URP's other headers use Core's structs without including it, so it has to come first
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
#include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/PBR.hlsl"
#include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Fog.hlsl"
#include "Packages/com.saltbox.saga/World/Water/Shaders/WaterInput.hlsl"
#include "Packages/com.saltbox.saga/World/Water/Shaders/WaterCommon.hlsl"
#include "Packages/com.saltbox.saga/World/Water/Shaders/WaterRipples.hlsl"
#include "Packages/com.saltbox.saga/World/Water/Shaders/WaterGerstner.hlsl"
#include "Packages/com.saltbox.saga/World/Water/Shaders/WaterSSR.hlsl"

// ((1.33 - 1) / (1.33 + 1))^2, head-on reflectance of an air-water boundary
#define SAGA_WATER_F0 0.02h
// share of the bed's diffuse light inside Snell's window (1/n², less Fresnel); the rest reflects off the underside of the surface back onto the bed
#define SAGA_WATER_BED_ESCAPE_FRACTION 0.55h
// how far below the horizon (in reflected-ray y) the reflection takes to become fully water-coloured
#define SAGA_WATER_BELOW_HORIZON_FADE 8.0h
// fraction of each swash cycle spent running up; the rest is the slower drain back
#define SAGA_WATER_SWASH_RISE 0.2
// caustic cell size as a multiple of Ripple Size; real caustic cells come out about the size of the ripples that focus them
#define SAGA_WATER_CAUSTICS_CELLS_PER_RIPPLE 1.5
// how thin the caustic lines are at the focal depth; higher is thinner
#define SAGA_WATER_CAUSTICS_SHARPNESS 7.0
// line exponent far from focus, where rays are still converging or have spread past each other
#define SAGA_WATER_CAUSTICS_SHARPNESS_SOFT 1.5
// focal depth in ripple sizes at full strength; the true value hangs on the noise's typical curvature, so tune by eye
#define SAGA_WATER_CAUSTICS_FOCUS_PER_RIPPLE 1.0
// water's refractive index at red, green and blue (~650, 530, 450 nm); shorter wavelengths bend more
#define SAGA_WATER_IOR_RGB float3(1.331, 1.335, 1.343)
// real dispersion shifts the colours by under a centimetre per metre of depth; this widens it so the fringes read at game distances
#define SAGA_WATER_DISPERSION_EXAGGERATION 3.0
// the sun's angular radius in radians (0.27 degrees); raise it for a stylised, wider glitter path
#define SAGA_SUN_ANGULAR_RADIUS 0.00465
// foam noise octaves; the finest is 1/8 of Foam Noise Size
#define SAGA_WATER_FOAM_OCTAVES 4

// light leaving a wet bed mostly can't escape the water above it, and the bed absorbs part of what reflects back down
half3 SagaWaterSubmergedDarkening(half3 albedo)
{
    return SAGA_WATER_BED_ESCAPE_FRACTION / (1.0h - saturate(albedo) * (1.0h - SAGA_WATER_BED_ESCAPE_FRACTION));
}

float2 SagaWaterHash22(float2 cell)
{
    return float2(SagaHash21(cell), SagaHash21(cell + 19.19));
}

// animated Voronoi web: 1 on the wall between two cells, falling to 0 inside them
float SagaWaterCausticLayer(float2 position, float time, float sharpness)
{
    float2 cell = floor(position);
    float2 local = position - cell;
    float nearest = 8.0;
    float secondNearest = 8.0;
    [unroll]
    for (int j = -1; j <= 1; j++)
    {
        [unroll]
        for (int i = -1; i <= 1; i++)
        {
            float2 neighbour = float2(i, j);
            float2 seed = SagaWaterHash22(cell + neighbour);
            // each feature point orbits its own spot, so the cells keep reshaping instead of only sliding
            float2 feature = neighbour + 0.5 + 0.4 * sin(time + TWO_PI * seed);
            float distanceToFeature = length(feature - local);
            secondNearest = min(secondNearest, max(nearest, distanceToFeature));
            nearest = min(nearest, distanceToFeature);
        }
    }
    // F2 - F1 is zero exactly on the wall between two cells; the power narrows the bright line around it
    return pow(saturate(1.0 - (secondNearest - nearest)), sharpness);
}

// caustic brightness at a bed point, from the web where light of this refractive index entered the surface
float SagaWaterCaustic(float3 bedWS, float bedDepth, float3 sunToward, float ior, float2 drift, float cellSize, float time, float sharpness)
{
    float3 sunDown = refract(-sunToward, float3(0.0, 1.0, 0.0), 1.0 / ior);
    // follow the sunlight back up to where it entered; the pattern belongs to that spot's ripples, so it slides correctly as the sun moves
    float2 entryXZ = bedWS.xz - sunDown.xz * (bedDepth / max(-sunDown.y, 0.1));
    float2 position = (entryXZ - drift) / cellSize;
    // two webs at unrelated scales and rates; light focuses hardest where both agree
    return min(SagaWaterCausticLayer(position, time, sharpness), SagaWaterCausticLayer(position * 1.37 + 7.3, time * 1.23, sharpness));
}

// where the camera ray through this screen position crosses the horizontal plane at surfaceHeight
float2 SagaWaterSurfacePointXZ(float2 screenUV, float surfaceHeight)
{
    // any two depths give two points on the same ray, for perspective and the ortho pixel camera alike
    float3 rayPointA = ComputeWorldSpacePosition(screenUV, 0.2, UNITY_MATRIX_I_VP);
    float3 rayPointB = ComputeWorldSpacePosition(screenUV, 0.8, UNITY_MATRIX_I_VP);
    float rise = rayPointB.y - rayPointA.y;
    // a ray parallel to the water never crosses it; nudge so the horizon row doesn't divide by zero
    rise = abs(rise) < 1e-6 ? 1e-6 : rise;
    return lerp(rayPointA.xz, rayPointB.xz, (surfaceHeight - rayPointA.y) / rise);
}

struct Attributes
{
    float4 positionOS : POSITION;
    // SagaWaterGrid only: x = ring spacing, y = ring half-extent
    float2 ringData : TEXCOORD0;
    // SagaWaterGrid only: x = innermost ring spacing
    float2 gridData : TEXCOORD1;
};

struct Varyings
{
    float4 positionCS : SV_POSITION;
    float3 positionWS : TEXCOORD0;
    half fogFactor : TEXCOORD1;
    // the undisplaced point the waves moved here; normals and ripples are evaluated there so they ride with the water
    float2 gridXZ : TEXCOORD2;
};

Varyings WaterVert(Attributes IN)
{
    Varyings OUT;
#if defined(_GERSTNER_ON)
    float sampleSpacing;
    OUT.gridXZ = SagaWaterGridPosition(IN.positionOS.xz, IN.ringData, IN.gridData.x, sampleSpacing);
    float3 displacement;
    float3 unusedNormal;
    SagaGerstnerWaves(OUT.gridXZ, sampleSpacing, displacement, unusedNormal);
    // the object's transform only sets the water height; the grid itself follows the camera
    float waterHeight = TransformObjectToWorld(float3(0.0, 0.0, 0.0)).y;
    OUT.positionWS = float3(OUT.gridXZ.x, waterHeight, OUT.gridXZ.y) + displacement;
#else
    OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
    OUT.gridXZ = OUT.positionWS.xz;
#endif
    OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
    // fog wants clip-space z, which SV_POSITION no longer holds by the time the fragment runs
    OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
    return OUT;
}

half4 WaterFrag(Varyings IN) : SV_Target
{
    float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionCS);
    half3 V = GetWorldSpaceNormalizeViewDir(IN.positionWS);
#if defined(_GERSTNER_ON)
    float pixelFootprint = sqrt(length(ddx(IN.gridXZ)) * length(ddy(IN.gridXZ)));
    float3 unusedDisplacement;
    float3 waveNormal;
    // per pixel the waves keep their shape down to 2 pixels per wavelength, finer than the grid's triangles can bend
    SagaGerstnerWaves(IN.gridXZ, pixelFootprint * 0.5, unusedDisplacement, waveNormal);
#else
    float3 waveNormal = float3(0.0, 1.0, 0.0);
#endif
#if defined(_RIPPLES_OFF)
    half3 N = half3(waveNormal);
    float lostSlopeVariance = 0.0;
#else
    float lostSlopeVariance;
    half3 N = SagaWaterRippleNormal(IN.gridXZ, waveNormal, lostSlopeVariance);
#endif
    // float, not half: calm water's alpha squared (~1e-6) is below half precision and would flush to zero
    float baseAlpha = float(_Roughness) * float(_Roughness);
    // GGX alpha squared grows by twice the per-axis slope variance of the ripples too small to draw (Toksvig / LEAN)
    float alpha = min(sqrt(baseAlpha * baseAlpha + 2.0 * lostSlopeVariance), 1.0);
    // the probe lookup picks its blur mip from perceptual roughness, the square root of alpha
    half filteredRoughness = half(sqrt(alpha));

    // inverse view-projection rebuilds the bed for both perspective and the ortho pixel camera; unrefracted, so the shore edge stays put
    float3 bedBehindWS = ComputeWorldSpacePosition(screenUV, SampleSceneDepth(screenUV), UNITY_MATRIX_I_VP);
    // metres of water straight down to the solid this pixel sees
    float verticalDepth = IN.positionWS.y - bedBehindWS.y;

#if defined(_REFRACTION_OFF)
    float2 refractedUV = screenUV;
#else
    // real refraction shifts the bed in proportion to the water above it, so the shift vanishes at the waterline instead of wobbling the sand
    half refractionFade = saturate(half(verticalDepth / _RefractionFadeDepth));
    float2 refractedUV = screenUV + N.xz * (_RefractionStrength * refractionFade);
#endif
    float3 refractedBedWS = ComputeWorldSpacePosition(refractedUV, SampleSceneDepth(refractedUV), UNITY_MATRIX_I_VP);
    // the offset landed on something above the surface (a pier post), so it can't be what's under this pixel
    if (refractedBedWS.y > IN.positionWS.y)
    {
        refractedUV = screenUV;
        // fall back to the bed too, so absorption and foam measure against what this pixel actually shows
        refractedBedWS = bedBehindWS;
    }

    // distance light travels through water along the view ray, longer than vertical depth at grazing angles
    float pathLength = distance(IN.positionWS, refractedBedWS);
    // Beer-Lambert: every metre keeps the same fraction per channel, red loses the most
    half3 transmittance = exp(-SAGA_WATER_ABSORPTION * _AbsorptionDensity * pathLength);

    Light mainLight = GetMainLight(TransformWorldToShadowCoord(IN.positionWS));
    half3 ambient = SampleSH(half3(0.0h, 1.0h, 0.0h));

    // Snell's law: sunlight bends toward vertical entering the water, so even a sun on the horizon travels down at ~49 degrees from vertical
    half sunSineSquared = saturate(1.0h - mainLight.direction.y * mainLight.direction.y);
    half underwaterSunCosine = sqrt(1.0h - sunSineSquared / (SAGA_WATER_IOR * SAGA_WATER_IOR));
    // sunlight crossed this much water on the way down to light the bed, before the view path carries it back up
    float sunPathLength = max(IN.positionWS.y - refractedBedWS.y, 0.0) / underwaterSunCosine;
    half3 bedTransmittance = exp(-SAGA_WATER_ABSORPTION * _AbsorptionDensity * (pathLength + sunPathLength));

#if defined(_SCATTER_PHASE_OFF)
    half sunPhase = 1.0h;
#else
    // both rays bend at the surface; flat normal, since the ripple tilt averages out over the volume the light crosses
    float3 sunInWater = refract(-float3(mainLight.direction), float3(0.0, 1.0, 0.0), 1.0 / SAGA_WATER_IOR);
    float3 viewInWater = refract(-float3(V), float3(0.0, 1.0, 0.0), 1.0 / SAGA_WATER_IOR);
    // angle between sunlight heading down and light heading back up to the eye; Snell's window keeps it above ~82 degrees, so the forward peak itself is never reached
    float cosScatter = dot(sunInWater, -viewInWater);
    // relative to side-on scattering, so Scatter Color keeps meaning what it did: brighter looking toward the sun, darker with it behind you
    half sunPhase = half(SagaHenyeyGreenstein(cosScatter, SAGA_WATER_SCATTER_ANISOTROPY) / SagaHenyeyGreenstein(0.0, SAGA_WATER_SCATTER_ANISOTROPY));
#endif
    // skylight arrives from every direction, so only the sun's share takes the phase function
    half3 scatterLight = mainLight.color * (mainLight.shadowAttenuation * sunPhase) + ambient;

    // single-scatter approximation: the water's own glow fills in exactly as the bed fades out
    half3 inscatter = _ScatterColor.rgb * scatterLight * (1.0h - transmittance);
    half3 causticLight = 1.0h;
#if defined(_CAUSTICS_ON)
    float bedDepth = max(IN.positionWS.y - refractedBedWS.y, 0.0);
    float causticCellSize = _RippleWavelength * SAGA_WATER_CAUSTICS_CELLS_PER_RIPPLE;
#if defined(_STILL_WATER_ON)
    // the feature points still orbit their own spots, so the web keeps reshaping without travelling
    float2 causticDrift = 0.0;
#else
    float2 causticDrift = SagaWaterWindDirection() * (_Time.y * _RippleSpeed);
#endif
    // cells reshape about once per ripple period, so faster ripples give livelier caustics
    float causticTime = _Time.y * _RippleSpeed / _RippleWavelength;
    float3 sunToward = float3(mainLight.direction);
    // ripple curvature goes as strength / size, and a lens focuses at 4 / curvature for water's index; the clamp sends flat water's focus far away instead of dividing by zero
    float causticFocusDepth = SAGA_WATER_CAUSTICS_FOCUS_PER_RIPPLE * _RippleWavelength / max(_RippleStrength, 0.01);
    float focusRatio = bedDepth / causticFocusDepth;
    // 1 at the focal depth; rises like depth while rays converge, falls like 1/depth once they've crossed
    float causticFocus = 2.0 * focusRatio / (1.0 + focusRatio * focusRatio);
    float causticSharpness = lerp(SAGA_WATER_CAUSTICS_SHARPNESS_SOFT, SAGA_WATER_CAUSTICS_SHARPNESS, causticFocus);
#if defined(_CAUSTICS_DISPERSION_ON)
    float3 channelIor = SAGA_WATER_IOR + (SAGA_WATER_IOR_RGB - SAGA_WATER_IOR) * SAGA_WATER_DISPERSION_EXAGGERATION;
    // each colour enters at its own angle, so its web lands slightly apart from the others and the lines fringe red and blue
    float3 caustic = float3(
        SagaWaterCaustic(refractedBedWS, bedDepth, sunToward, channelIor.r, causticDrift, causticCellSize, causticTime, causticSharpness),
        SagaWaterCaustic(refractedBedWS, bedDepth, sunToward, channelIor.g, causticDrift, causticCellSize, causticTime, causticSharpness),
        SagaWaterCaustic(refractedBedWS, bedDepth, sunToward, channelIor.b, causticDrift, causticCellSize, causticTime, causticSharpness));
#else
    float3 caustic = SagaWaterCaustic(refractedBedWS, bedDepth, sunToward, SAGA_WATER_IOR, causticDrift, causticCellSize, causticTime, causticSharpness).xxx;
#endif
    // fade while a cell still spans 8 to 4 pixels; the thin lines sparkle long before the cells themselves vanish
    float2 causticCells = refractedBedWS.xz / causticCellSize;
    float causticFootprint = sqrt(length(ddx(causticCells)) * length(ddy(causticCells)));
    caustic *= saturate(2.0 - 8.0 * causticFootprint);
    // shallow beds get unfocused light and deep beds get light that has spread back out; both read as an evenly lit bed
    caustic *= causticFocus;
    // shadow at the bed, not the surface: a pier shades the bed even where the water above it is lit
    half bedShadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(refractedBedWS));
    // brightens the lit bed rather than adding sun colour, since the opaque copy has no separate albedo to light
    causticLight += half3(caustic * _CausticsStrength) * bedShadow;
#endif

    // the bed's air fog is stripped: between surface and bed the water's absorption stands in for it, and MixFog at the end fogs camera-to-surface once
    half3 bedColor = SagaWaterRemoveFog(SampleSceneColor(refractedUV), refractedBedWS);
    // the opaque copy has lighting baked in, so its colour stands in for albedo: about right in sun, too dark a guess in shadow
    half3 submergedDarkening = SagaWaterSubmergedDarkening(bedColor);
    half3 underwater = bedColor * submergedDarkening * causticLight * bedTransmittance + inscatter;

    half NdotV = max(dot(N, V), 1e-4h);
    half fresnel = SagaFresnelSchlick((half3)SAGA_WATER_F0, NdotV).x;
    half3 reflectDir = reflect(-V, N);
    // a ripple tilted far enough at a grazing angle reflects the ray downward into the lakebed or the probe's black lower half; real water would catch it on the next wave
    half3 skyDirection = normalize(half3(reflectDir.x, max(reflectDir.y, 0.01h), reflectDir.z));
    half3 reflection = GlossyEnvironmentReflection(skyDirection, IN.positionWS, filteredRoughness, 1.0h, screenUV);
#if !defined(_SSR_OFF)
    half4 screenReflection = SagaWaterScreenSpaceReflection(IN.positionWS, skyDirection, IN.positionCS.xy, _SSRMaxDistance, _SSRThickness);
    reflection = lerp(reflection, screenReflection.rgb, screenReflection.a);
#endif
    // a ray reflected below the horizon would hit the back of the next wave, so it sees deep water rather than sky
    half3 deepWaterColor = _ScatterColor.rgb * scatterLight;
    half belowHorizon = saturate(-reflectDir.y * SAGA_WATER_BELOW_HORIZON_FADE);
    reflection = lerp(reflection, deepWaterColor, belowHorizon);

    // no SAGA_MIN_ROUGHNESS clamp on alpha: calm water's sun glint needs a narrower lobe than Standard allows
    half3 L = mainLight.direction;
    half NdotL = saturate(dot(N, L));

    // float throughout: the disk spans cosines within 1e-5 of 1, finer than half can tell apart
    float3 sunCenter = float3(L);
    float3 mirrorDirection = reflect(-float3(V), float3(N));
    float cosMirrorToSun = dot(mirrorDirection, sunCenter);
    float3 towardMirror = mirrorDirection - cosMirrorToSun * sunCenter;
    float3 sunRim = cos(SAGA_SUN_ANGULAR_RADIUS) * sunCenter + sin(SAGA_SUN_ANGULAR_RADIUS) * SafeNormalize(towardMirror);
    // Karis representative point: aim the lobe at the spot on the sun's disk nearest the mirror direction, the mirror itself when it lands inside
    float3 sunPoint = cosMirrorToSun >= cos(SAGA_SUN_ANGULAR_RADIUS) ? mirrorDirection : sunRim;
    float3 H = SafeNormalize(sunPoint + float3(V));

    // the disk spreads the same energy over a wider lobe; Karis's sphere normalization pays for it by lowering the peak
    float diskAlpha = saturate(alpha + 0.5 * SAGA_SUN_ANGULAR_RADIUS);
    float diskNormalization = (alpha / diskAlpha) * (alpha / diskAlpha);
    float specularLobe = SagaDistributionGGX(saturate(dot(float3(N), H)), alpha) * diskNormalization * SagaVisibilitySmithGGX(NdotL, NdotV, alpha);
    half3 sunFresnel = SagaFresnelSchlick((half3)SAGA_WATER_F0, half(saturate(dot(sunPoint, H))));
    half3 sunRadiance = mainLight.color * (mainLight.distanceAttenuation * mainLight.shadowAttenuation * NdotL);
    // PI matches Unity's light colours, which already carry Lambert's 1/PI (same convention as SagaDirectBRDF)
    half3 sunSpecular = half(specularLobe * PI) * sunFresnel * sunRadiance;

#if defined(_SWASH_ON)
    // waves along the shore arrive at different times, so the edge breaks into lobes instead of one straight line
    float swashOffset = SagaValueNoise(IN.positionWS.xz / _SwashNoiseSize) * _SwashVariation;
    float swashCycle = frac(_Time.y / _SwashPeriod + swashOffset);
    float swashRise = smoothstep(0.0, SAGA_WATER_SWASH_RISE, swashCycle);
    float swashDrain = 1.0 - smoothstep(SAGA_WATER_SWASH_RISE, 1.0, swashCycle);
    float swashLevel = _SwashHeight * (swashCycle < SAGA_WATER_SWASH_RISE ? swashRise : swashDrain);
    // the mesh sits Swash Height above rest level, so anything shallower than this is dry at the moment
    float swashThreshold = _SwashHeight - swashLevel;
#else
    float swashThreshold = 0.0;
#endif

    // wobble finer than the terrain's cells, so the edge stops tracing the terrain's triangle edges
    // inward only: the mesh ends at the terrain contour, so an outward push has no pixels to draw on and leaves the contour as a hard line
    float edgeRetreat = (SagaValueNoise(IN.positionWS.xz / _ShoreEdgeNoiseSize) * 0.5 + 0.5) * _ShoreEdgeNoiseDepth;
    // metres of water above the visible edge; the foam measures from here so it rides the edge wherever it is
    float waterDepth = verticalDepth - swashThreshold - edgeRetreat;
    // fade over centimetres of depth so polygon corners blur into a gradient; never sharper than one pixel
    half wetCoverage = saturate(waterDepth / max(_ShoreEdgeSoftness, fwidth(waterDepth)));

#if !defined(_FOAM_OFF)
    // measured through the refraction, so the band bends exactly where the sand under it bends
    float refractedDepth = IN.positionWS.y - refractedBedWS.y;
    float foamDepth = refractedDepth - swashThreshold - edgeRetreat;
    // a tent peaking mid-band: zero at the contact as well as the far side, so the noise frays both edges and nothing cuts off at depth 0
    half foamFalloff = saturate(1.0h - abs(half(foamDepth / _FoamWidth) * 2.0h - 1.0h));

    // the refracted screen position taken to the water plane, not the bed: same wobble as the sand, but the pattern stays on the surface instead of projecting onto walls
    float2 foamPosition = SagaWaterSurfacePointXZ(refractedUV, IN.positionWS.y);
    // metres per pixel at the foam lookup; octaves finer than this would only shimmer
    float foamFootprint = sqrt(length(ddx(foamPosition)) * length(ddy(foamPosition)));
    float foamNoise = 0.0;
    float foamAmplitude = 0.5;
    // patches sized like the ripples and drifting the same way as their largest octave, so foam reads as part of the same surface
    float foamFrequency = 1.0 / _RippleWavelength;
#if defined(_STILL_WATER_ON)
    float2 foamDrift = 0.0;
#else
    float2 foamDrift = -SagaWaterWindDirection() * (_Time.y * _RippleSpeed);
#endif
    [unroll]
    for (int i = 0; i < SAGA_WATER_FOAM_OCTAVES; i++)
    {
        // same 4-to-2 pixel fade as the ripples; a faded octave settles to its average, as a mipmapped texture would
        float visibility = saturate(2.0 - 4.0 * foamFootprint * foamFrequency);
        foamNoise += foamAmplitude * visibility * SagaValueNoise((foamPosition + foamDrift) * foamFrequency);
        foamFrequency *= 2.0;
        foamAmplitude *= 0.5;
    }
    // amplitudes sum below 1, so the -1..1 sum maps into the 0..1 the threshold compares against
    foamNoise = foamNoise * 0.5 + 0.5;
    float foamEdge = foamFalloff - foamNoise;
    // one pixel of softness at any distance: no stair-steps up close, no shimmer far away
    half foamMask = saturate(foamEdge / max(fwidth(foamEdge), 1e-4) + 0.5);
    // the AA blur above leaks onto zero-falloff pixels once the noise is finer than a pixel; no contact in range means no foam
    foamMask *= saturate(foamFalloff / max(fwidth(foamFalloff), 1e-4));

    // bubbles scatter diffusely, but they sit on the rippled surface, so each patch faces the sun at its ripple's tilt
    half3 foamLight = mainLight.color * (mainLight.shadowAttenuation * NdotL) + ambient;
    half3 foamColor = _FoamAlbedo.rgb * foamLight;

    // wet foam floats just under the air-water interface, so it hides the bed while the surface's reflection and glints still sit on top of it
    underwater = lerp(underwater, foamColor, foamMask * _FoamOpacity);
#endif

    // light reflected off the surface never enters the water, hence the lerp instead of an add
    half3 color = lerp(underwater, reflection, fresnel) + sunSpecular;
    color = SagaMixFog(color, IN.positionWS, IN.fogFactor);

    // after fog: the ground in the opaque copy was already fogged by its own shader
    half3 exposedGround = SampleSceneColor(screenUV);
    // where this pixel sits in the strip the water has drawn back from: 1 at the current waterline, 0 where the mesh ends
    half sandWetness = half(saturate(verticalDepth / max(swashThreshold + edgeRetreat, 1e-4)));
    // drained pores hold less water, so the darkening eases off toward dry ground with no line at either end
    exposedGround *= lerp(1.0h, SagaWaterSubmergedDarkening(exposedGround), smoothstep(0.0h, 1.0h, sandWetness));
    color = lerp(exposedGround, color, wetCoverage);

    return half4(color, 1.0h);
}

#endif
