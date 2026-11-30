using UnityEngine;

namespace Saga.World
{
    // the value noise and fBm from Rendering/ShaderLibrary/Noise.hlsl, ported line for line so CPU readings match what shaders draw
    static class WindNoise
    {
        static float Frac(float value) => value - Mathf.Floor(value);

        static float Hash(Vector2 p)
        {
            var p3 = new Vector3(Frac(p.x * 0.1031f), Frac(p.y * 0.1031f), Frac(p.x * 0.1031f));
            float d = Vector3.Dot(p3, new Vector3(p3.y, p3.z, p3.x) + Vector3.one * 33.33f);
            p3 += Vector3.one * d;
            return Frac((p3.x + p3.y) * p3.z);
        }

        // -1..1, like SagaValueNoise
        static float ValueNoise(Vector2 p)
        {
            var i = new Vector2(Mathf.Floor(p.x), Mathf.Floor(p.y));
            Vector2 f = p - i;
            // quintic fade, as in the shader
            var u = new Vector2(Fade(f.x), Fade(f.y));
            float a = Hash(i);
            float b = Hash(i + new Vector2(1f, 0f));
            float c = Hash(i + new Vector2(0f, 1f));
            float d = Hash(i + new Vector2(1f, 1f));
            return Mathf.Lerp(Mathf.Lerp(a, b, u.x), Mathf.Lerp(c, d, u.x), u.y) * 2f - 1f;
        }

        static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        public static float Fbm(Vector2 p, int octaves, float gain)
        {
            float sum = 0f, amplitude = 1f, norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += amplitude * ValueNoise(p);
                norm += amplitude;
                amplitude *= gain;
                // SAGA_FBM_ROT: mul(float2x2(0.8, -0.6, 0.6, 0.8), p), rows times the column
                p = new Vector2(0.8f * p.x - 0.6f * p.y, 0.6f * p.x + 0.8f * p.y) * 2f;
            }
            return sum / Mathf.Max(norm, 1e-4f);
        }
    }
}
