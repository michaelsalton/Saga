using System;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;

namespace Saga.World
{
    // a terrain's authored height: an imported base layer plus a brush-sculpted offset layer, each a raw .bytes file beside this asset
    [CreateAssetMenu(menuName = "Saga/World/Terrain Data", fileName = "TerrainData")]
    public partial class SagaTerrainData : ScriptableObject
    {
        // 2^n cells need 2^n + 1 corners, so the grid has a sample on both edges; every size here divides into 128-cell chunks
        public static readonly int[] SupportedResolutions = { 513, 1025, 2049, 4097 };
        public const float MinHeight = -50f;
        public const float MaxHeight = 150f;
        // one byte per slot per sample, interleaved, so the terrain uploads the layer straight into a two-channel texture
        public const int PaintSlotCount = 2;

        [Tooltip("Metres per side of the square terrain.")]
        [Min(1f)]
        [SerializeField] float size = 1000f;

        // changed only through the inspector's resolution popup, which resamples both layers to match
        [HideInInspector]
        [SerializeField] int resolution = 2049;

        [Tooltip("Metres. Blurs the composed height over roughly this radius, rounding creases and single-sample spikes. The layers on disk are untouched.")]
        [Min(0f)]
        [SerializeField] float smoothing = 0f;

        [Tooltip("Imported heights: raw 16-bit little-endian, Resolution x Resolution, 0-65535 mapped onto -50..150 m. Empty is flat at 0 m.")]
        [SerializeField] TextAsset baseLayer;

        [Tooltip("Brush offsets in metres: raw 32-bit floats, Resolution x Resolution. Empty is no sculpting.")]
        [SerializeField] TextAsset sculptLayer;

        [Tooltip("Brush-painted coverage for the terrain's paint slots: raw bytes, two per sample (slot 1 then slot 2), Resolution x Resolution, 0 unpainted to 255 fully painted. Empty is unpainted.")]
        [SerializeField] TextAsset paintLayer;

        // final height in metres, base + sculpt, smoothed; rebuilt by Compose, never saved
        [NonSerialized] float[] heights;
        [NonSerialized] float[] smoothingScratch;

        // the paint the brush edits in place and terrains upload; copied out of paintLayer on first read, since an imported TextAsset's bytes are read-only
        [NonSerialized] byte[] paintSamples;
        // which TextAsset paintSamples came from, so assigning a different layer reloads it
        [NonSerialized] TextAsset paintSamplesSource;

        // raised after a layer or setting changes, so terrains using this asset rebuild
        public event Action Changed;

        // raised after the paint samples change; meshes don't depend on paint, so terrains re-upload their paint map without rebuilding chunks
        public event Action PaintChanged;

        // the size the heights were composed at, so meshes, queries and material bounds agree until the next build
        public float Size => heights != null ? composedSettings.size : size;
        public int Resolution => resolution;
        public float Spacing => size / (resolution - 1);

        public TextAsset BaseLayer
        {
            get => baseLayer;
            set => baseLayer = value;
        }

        public TextAsset SculptLayer
        {
            get => sculptLayer;
            set => sculptLayer = value;
        }

        public TextAsset PaintLayer
        {
            get => paintLayer;
            set => paintLayer = value;
        }

        // checked before touching PaintSamples, so asking about an unpainted terrain never allocates its paint array
        public bool HasPaint => paintLayer != null || paintSamples != null || pathPaint != null;

        // two bytes per sample, slot 1 then slot 2, rows along X; the brush edits this array in place and then calls NotifyPaintChanged
        public byte[] PaintSamples
        {
            get
            {
                int byteCount = resolution * resolution * PaintSlotCount;
                if (paintSamples == null || paintSamples.Length != byteCount || paintSamplesSource != paintLayer)
                    LoadPaint(byteCount);
                return paintSamples;
            }
        }

        void LoadPaint(int byteCount)
        {
            paintSamplesSource = paintLayer;
            paintSamples = new byte[byteCount];
            if (paintLayer == null)
                return;
            NativeArray<byte> stored = paintLayer.GetData<byte>();
            if (stored.Length == byteCount)
                NativeArray<byte>.Copy(stored, paintSamples, byteCount);
            else
                Debug.LogError($"{name}: paint layer {paintLayer.name} holds {stored.Length} bytes; expected {resolution}x{resolution}x{PaintSlotCount} = {byteCount}. Starting unpainted.", this);
        }

        public void NotifyPaintChanged()
        {
            if (this == null)
                return;
            // the brush edited the hand layer, so the hand-plus-path copy has to be merged again
            composedPaintStale = true;
            PaintChanged?.Invoke();
        }

        // each slot's painted amount 0-1 at local metres from the minimum corner, x = slot 1, y = slot 2; bilinear between samples, like the shader's texture fetch
        public Vector2 SamplePaint(float localX, float localZ)
        {
            if (!HasPaint)
                return Vector2.zero;
            byte[] samples = ComposedPaint;
            float gridX = Mathf.Clamp(localX / Spacing, 0f, resolution - 1);
            float gridZ = Mathf.Clamp(localZ / Spacing, 0f, resolution - 1);
            int cornerX = Mathf.Min((int)gridX, resolution - 2);
            int cornerZ = Mathf.Min((int)gridZ, resolution - 2);
            float fractionX = gridX - cornerX;
            float fractionZ = gridZ - cornerZ;

            var paint = Vector2.zero;
            for (int slot = 0; slot < PaintSlotCount; slot++)
            {
                float near = Mathf.Lerp(PaintAt(samples, cornerX, cornerZ, slot), PaintAt(samples, cornerX + 1, cornerZ, slot), fractionX);
                float far = Mathf.Lerp(PaintAt(samples, cornerX, cornerZ + 1, slot), PaintAt(samples, cornerX + 1, cornerZ + 1, slot), fractionX);
                paint[slot] = Mathf.Lerp(near, far, fractionZ);
            }
            return paint;
        }

        float PaintAt(byte[] samples, int gridX, int gridZ, int slot)
        {
            return samples[(gridZ * resolution + gridX) * PaintSlotCount + slot] / 255f;
        }

        public void SetResolution(int value)
        {
            if (Array.IndexOf(SupportedResolutions, value) < 0)
                throw new ArgumentException($"{value} isn't a supported terrain resolution.");
            resolution = value;
        }

        public static float DecodeHeight(ushort encoded)
        {
            return Mathf.Lerp(MinHeight, MaxHeight, encoded / 65535f);
        }

        public static ushort EncodeHeight(float height)
        {
            float normalized = Mathf.InverseLerp(MinHeight, MaxHeight, height);
            return (ushort)Mathf.RoundToInt(normalized * 65535f);
        }

        // what the current heights were composed from
        [NonSerialized] (float size, int resolution, float smoothing, TextAsset baseLayer, TextAsset sculptLayer) composedSettings;

        (float, int, float, TextAsset, TextAsset) CurrentSettings()
        {
            return (size, resolution, smoothing, baseLayer, sculptLayer);
        }

        // an inspector edit has moved a setting away from what the heights were composed from
        public bool NeedsBuild => heights == null || composedSettings != CurrentSettings();

        public void NotifyChanged()
        {
            if (this == null)
                return;
            Compose();
            Changed?.Invoke();
        }

        public void Compose()
        {
            // first, because Smooth reads Spacing, which reads the composed size
            composedSettings = CurrentSettings();
            int sampleCount = resolution * resolution;
            if (heights == null || heights.Length != sampleCount)
                heights = new float[sampleCount];

            // GetData views the imported bytes in place; TextAsset.bytes would copy the whole layer per call
            NativeArray<ushort> baseSamples = baseLayer != null ? baseLayer.GetData<ushort>() : default;
            bool hasBase = baseSamples.IsCreated && baseSamples.Length == sampleCount;
            if (baseLayer != null && !hasBase)
                Debug.LogError($"{name}: base layer {baseLayer.name} holds {baseSamples.Length} samples; expected {resolution}x{resolution} = {sampleCount}. Using flat ground.", this);

            NativeArray<float> sculptSamples = sculptLayer != null ? sculptLayer.GetData<float>() : default;
            bool hasSculpt = sculptSamples.IsCreated && sculptSamples.Length == sampleCount;
            if (sculptLayer != null && !hasSculpt)
                Debug.LogError($"{name}: sculpt layer {sculptLayer.name} holds {sculptSamples.Length} samples; expected {sampleCount}. Ignoring it.", this);

            for (int i = 0; i < sampleCount; i++)
            {
                float height = hasBase ? DecodeHeight(baseSamples[i]) : 0f;
                if (hasSculpt)
                    height += sculptSamples[i];
                heights[i] = Mathf.Clamp(height, MinHeight, MaxHeight);
            }

            Smooth();
            // the ground before any path, kept so a path edit can restore just its own area instead of recomposing everything
            StoreNaturalHeights();
            // after the blur, which would round the ruts away; each path's profile already eases into the ground around it
            ApplyPaths(new RectInt(0, 0, resolution, resolution));
        }

        // gaussian blur, done as a horizontal pass then a vertical one: a 2D gaussian factors into two 1D ones, so each sample reads 2 x taps instead of taps squared
        void Smooth()
        {
            float radiusInSamples = smoothing / Spacing;
            if (radiusInSamples < 0.5f)
                return;

            int halfWidth = Mathf.CeilToInt(radiusInSamples);
            // two standard deviations inside the radius, so the kernel has fallen to ~14% by its edge instead of being cut off at full strength
            float sigma = radiusInSamples * 0.5f;
            var kernel = new float[halfWidth * 2 + 1];
            float kernelSum = 0f;
            for (int offset = -halfWidth; offset <= halfWidth; offset++)
            {
                float weight = Mathf.Exp(-(offset * offset) / (2f * sigma * sigma));
                kernel[offset + halfWidth] = weight;
                kernelSum += weight;
            }
            for (int i = 0; i < kernel.Length; i++)
                kernel[i] /= kernelSum;

            if (smoothingScratch == null || smoothingScratch.Length != heights.Length)
                smoothingScratch = new float[heights.Length];

            int last = resolution - 1;
            float[] source = heights;
            float[] scratch = smoothingScratch;

            // rows are independent within a pass, so each pass spreads across cores
            Parallel.For(0, resolution, z =>
            {
                int row = z * resolution;
                for (int x = 0; x < resolution; x++)
                {
                    float sum = 0f;
                    for (int offset = -halfWidth; offset <= halfWidth; offset++)
                    {
                        // clamping repeats the edge sample, so the border isn't pulled down toward an imaginary zero beyond it
                        int sampleX = Mathf.Clamp(x + offset, 0, last);
                        sum += source[row + sampleX] * kernel[offset + halfWidth];
                    }
                    scratch[row + x] = sum;
                }
            });

            Parallel.For(0, resolution, z =>
            {
                for (int x = 0; x < resolution; x++)
                {
                    float sum = 0f;
                    for (int offset = -halfWidth; offset <= halfWidth; offset++)
                    {
                        int sampleZ = Mathf.Clamp(z + offset, 0, last);
                        sum += scratch[sampleZ * resolution + x] * kernel[offset + halfWidth];
                    }
                    source[z * resolution + x] = sum;
                }
            });
        }

        // grid coordinates are clamped so callers can read past the edge when taking differences
        public float Height(int gridX, int gridZ)
        {
            if (heights == null || heights.Length != resolution * resolution)
                Compose();
            gridX = Mathf.Clamp(gridX, 0, resolution - 1);
            gridZ = Mathf.Clamp(gridZ, 0, resolution - 1);
            return heights[gridZ * resolution + gridX];
        }

        // central differences over step samples on each side; a mesh that skips samples passes its stride, so its normals describe the slope it actually draws
        public Vector3 Normal(int gridX, int gridZ, int step = 1)
        {
            float run = 2f * step * Spacing;
            float slopeX = (Height(gridX + step, gridZ) - Height(gridX - step, gridZ)) / run;
            float slopeZ = (Height(gridX, gridZ + step) - Height(gridX, gridZ - step)) / run;
            return new Vector3(-slopeX, 1f, -slopeZ).normalized;
        }

        // local metres from the terrain's minimum corner, bilinear between the four surrounding samples
        public float SampleHeight(float localX, float localZ)
        {
            float gridX = Mathf.Clamp(localX / Spacing, 0f, resolution - 1);
            float gridZ = Mathf.Clamp(localZ / Spacing, 0f, resolution - 1);
            int cornerX = Mathf.Min((int)gridX, resolution - 2);
            int cornerZ = Mathf.Min((int)gridZ, resolution - 2);
            float fractionX = gridX - cornerX;
            float fractionZ = gridZ - cornerZ;

            float near = Mathf.Lerp(Height(cornerX, cornerZ), Height(cornerX + 1, cornerZ), fractionX);
            float far = Mathf.Lerp(Height(cornerX, cornerZ + 1), Height(cornerX + 1, cornerZ + 1), fractionX);
            return Mathf.Lerp(near, far, fractionZ);
        }
    }
}
