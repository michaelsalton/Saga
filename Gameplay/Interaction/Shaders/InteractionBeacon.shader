Shader "Saga/Interaction Beacon"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (1, 1, 1, 1)
        // diameter of the beam's box; the core fills the middle of it
        _Width ("Width", Range(0.05, 2)) = 0.4
        _Height ("Height", Range(0.5, 5)) = 1.8
        // fraction of the beam's height where it starts dissolving upward
        _TopFadeStart ("Top Fade Start", Range(0, 1)) = 0.4

        [Header(Life)]
        // slow breathing of the whole beam
        _PulseAmount ("Pulse Amount", Range(0, 1)) = 0.25
        _PulseSpeed ("Pulse Speed", Range(0, 10)) = 1.6
        // extra light where the beam leaves the ground
        _BaseGlow ("Base Glow", Range(0, 4)) = 1.2
        // per metre; higher keeps the glow tight to the ground
        _BaseGlowFalloff ("Base Glow Falloff", Range(0.5, 20)) = 6

        [Header(Motes)]
        [IntRange] _MoteCount ("Mote Count", Range(0, 16)) = 8
        // metres; at a low internal resolution anything much smaller shimmers at a distance
        _MoteSize ("Mote Size", Range(0.005, 0.1)) = 0.03
        // metres per second
        _MoteSpeed ("Mote Speed", Range(0.05, 2)) = 0.45
        // fraction of the beam's height a mote climbs before it fades out
        _MoteRise ("Mote Rise", Range(0.1, 1)) = 0.85
        // radians per second around the axis; each mote picks a direction
        _MoteOrbit ("Mote Orbit", Range(0, 4)) = 0.8

        // written per beam by InteractionBeacons through a property block
        [HideInInspector] _Visibility ("Visibility", Range(0, 1)) = 1
        // per beam too, so neighbours don't pulse and release motes in sync
        [HideInInspector] _Seed ("Seed", Range(0, 1)) = 0

        // URP's meta vertex runs uv0 through TRANSFORM_TEX(uv, _BaseMap); undeclared, its tiling would be zero
        [HideInInspector] _BaseMap ("Base Map", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        // one layout for every pass, or the SRP Batcher drops the material
        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Width;
            float _Height;
            half _TopFadeStart;
            half _PulseAmount;
            float _PulseSpeed;
            half _BaseGlow;
            float _BaseGlowFalloff;
            float _MoteCount;
            float _MoteSize;
            float _MoteSpeed;
            float _MoteRise;
            float _MoteOrbit;
            half _Visibility;
            float _Seed;
            float4 _BaseMap_ST;
        CBUFFER_END
        ENDHLSL

        // no ShadowCaster or depth passes: light shouldn't cast shadows, and depth-reading effects should see through it
        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }

            // additive: the beam is light, so it only ever brightens what's behind it
            Blend One One
            ZWrite Off
            // the box's inside faces, so walking into the beam still draws it and each pixel is shaded once;
            // the depth test is done in the shader, by stopping the ray at the scene, so ground in front of the far face can't clip it
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"
            #include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Depth.hlsl"
            #include "Packages/com.saltbox.saga/Rendering/ShaderLibrary/Noise.hlsl"

            #define MAX_MOTES 16
            // motes are tiny, so they need to be far brighter than the core to read at all
            #define MOTE_BRIGHTNESS 8.0h
            // falloff of the core across the beam; this high, the bright line is thin and most of the width is faint glow
            #define CORE_SHARPNESS 30.0

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            // the mesh is a unit box (x and z in -1..1, y in 0..1) sized here, so material edits show live
            Varyings Vert(Attributes input)
            {
                Varyings output;
                // the pivot is the point on the ground the beam stands on; beams are never rotated or scaled
                float3 baseWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float radius = _Width * 0.5;
                float3 positionWS = baseWS + float3(input.positionOS.x * radius, input.positionOS.y * _Height, input.positionOS.z * radius);

                output.positionHCS = TransformWorldToHClip(positionWS);
                output.positionWS = positionWS;
                return output;
            }

            // specks that rise while circling the axis, so they pass in front of and behind the core
            // origin is relative to the beam's base; tMax is where the ray meets the scene or leaves the box
            half Motes(float3 origin, float3 dir, float tMax, float t)
            {
                half sum = 0.0h;
                // inside the core's glow, and far enough from the box that no mote is cut by its faces
                float maxRadius = max(_Width * 0.35 - _MoteSize, 0.0);
                float riseHeight = _Height * _MoteRise;
                int count = min((int)_MoteCount, MAX_MOTES);

                [loop]
                for (int i = 0; i < count; i++)
                {
                    float id = i + _Seed * 97.0;
                    float phase = SagaHash21(float2(id, 1.7));
                    float speed = _MoteSpeed * lerp(0.6, 1.4, SagaHash21(float2(id, 9.2)));
                    float laps = t * speed / riseHeight + phase;
                    float life = frac(laps);
                    float lap = floor(laps);

                    // a fresh orbit every lap, so the pattern never visibly repeats
                    float startAngle = SagaHash21(float2(id, lap + 4.4)) * 6.2832;
                    // square root spreads them evenly over the disc instead of bunching at the axis
                    float orbitRadius = sqrt(SagaHash21(float2(id, lap + 8.1))) * maxRadius;
                    float spin = (phase > 0.5 ? 1.0 : -1.0) * _MoteOrbit * lerp(0.6, 1.4, SagaHash21(float2(id, 2.9)));
                    float angle = startAngle + t * spin;
                    float3 mote = float3(cos(angle) * orbitRadius, life * riseHeight, sin(angle) * orbitRadius);

                    // nearest the ray comes to the mote
                    float tMote = dot(mote - origin, dir);
                    if (tMote <= 0.0) continue;
                    float d = length(origin + dir * tMote - mote) / _MoteSize;
                    half disc = saturate(1.0h - (half)d);
                    disc *= disc;
                    // each mote hides behind geometry on its own, fading over the last metre, rather than the whole beam being cut
                    half occlusion = saturate(tMax - tMote);
                    // in and out over its climb, so none pops into existence at the ground or vanishes at the top
                    half fade = (half)sin(life * PI);
                    sum += disc * occlusion * fade;
                }
                return sum;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float t = _Time.y;
                float radius = _Width * 0.5;
                float3 baseWS = TransformObjectToWorld(float3(0.0, 0.0, 0.0));

                // the view ray through this pixel; perspective only, an orthographic camera would need its origin on the camera plane
                float3 toPixel = input.positionWS - _WorldSpaceCameraPos;
                float3 dir = normalize(toPixel);
                // eye depth gained per metre along the ray; converts between ray distance and the depth buffer
                float depthPerT = dot(dir, -UNITY_MATRIX_V[2].xyz);
                // the box's far side, since its inside faces are what gets drawn
                float tBack = length(toPixel);
                float3 origin = _WorldSpaceCameraPos - baseWS;

                // normalized against the render target, so it holds at the pixel camera's internal resolution
                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionHCS);
                float sceneDepth = SagaEyeDepth(SagaSampleRawDepth(screenUV));
                // the ray stops at whatever it hits, so the ground and anything in front hide the beam with no hard cut
                float tMax = min(tBack, sceneDepth / depthPerT);

                // nearest the ray comes to the beam's axis, measured across the ground plane
                float flatLength = dot(dir.xz, dir.xz);
                // straight down the axis the horizontal distance never changes, so look as deep as the ray goes
                float tAxis = flatLength > 1e-6 ? -dot(origin.xz, dir.xz) / flatLength : tMax;
                float axisHeight = origin.y + dir.y * tAxis;
                // past the bright part of the beam, take the ray's nearest point to the end of it instead,
                // or a camera looking down the axis from above would only ever meet the faded top
                float brightHeight = clamp(axisHeight, 0.0, _Height * _TopFadeStart);
                if (brightHeight != axisHeight) tAxis = dot(float3(0.0, brightHeight, 0.0) - origin, dir);
                float tBeam = clamp(tAxis, 0.0, tMax);
                float3 beamPoint = origin + dir * tBeam;
                float height = beamPoint.y;

                // in radii from the axis: 0 on it, 1 at the box's sides
                float2 across = beamPoint.xz / radius;
                float acrossSq = dot(across, across);

                // gaussian: bright core that never reaches a visible edge at the box's faces
                half core = exp(-acrossSq * CORE_SHARPNESS);
                half topFade = 1.0h - smoothstep(_TopFadeStart, 1.0, height / _Height);
                half pulse = 1.0h + _PulseAmount * (half)sin(t * _PulseSpeed + _Seed * 6.2832);
                // wider than the core, so it reads as a pool of light rather than a thicker beam, and lights the ground around the base
                half baseGlow = _BaseGlow * (half)exp(-max(height, 0.0) * _BaseGlowFalloff) * (half)exp(-acrossSq * 3.0);
                half beam = (core + baseGlow) * topFade * pulse;

                float beamEyeDepth = tBeam * depthPerT;
                half motes = Motes(origin, dir, tMax, t) * MOTE_BRIGHTNESS;

                // fogged-out light adds nothing; mixing toward the fog color would paint a sky-colored slab
                half fogVisibility = 1.0h;
                // same gate URP's own fog blend uses; with fog off the beam must stay fully visible
                if (DistanceFogAvailable() && IsFogEnabled()) fogVisibility = DistanceFogOcclusionFactor(beamEyeDepth - _ProjectionParams.y);

                half intensity = max(beam + motes, 0.0h) * fogVisibility * _Visibility;
                return half4(_Color.rgb * intensity, 0.0h);
            }
            ENDHLSL
        }

        // Surface Cache GI draws every renderer's Meta pass and asserts on any material without one; black so the beam bounces nothing
        Pass
        {
            Name "Meta"
            Tags { "LightMode" = "Meta" }

            Cull Off

            HLSLPROGRAM
            #pragma vertex UniversalVertexMeta
            #pragma fragment BeaconFragmentMeta
            #pragma shader_feature EDITOR_VISUALIZATION
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/UniversalMetaPass.hlsl"

            half4 BeaconFragmentMeta(Varyings IN) : SV_Target
            {
                MetaInput metaInput = (MetaInput)0;
                return UniversalFragmentMeta(IN, metaInput);
            }
            ENDHLSL
        }
    }
}
