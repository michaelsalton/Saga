using System;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Saga.Gameplay
{
    public static class SaveThumbnail
    {
        // 16:9, small enough that a slot list of them costs nothing to load
        public const int Width = 384;
        public const int Height = 216;

        // true just before the capture frame, false after; Gameplay can't see the UI, so whatever draws overlays listens and hides them
        public static event Action<bool> Capturing;

        // with domain reload off, last session's listeners would still be subscribed
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Capturing = null;

        // the caller owns the returned texture and destroys it
        public static async Awaitable<Texture2D> CaptureAsync()
        {
            // raised before the wait, so overlays are gone from this frame's draw, not the next one's
            Capturing?.Invoke(true);
            try
            {
                // before end of frame the backbuffer holds a half-drawn frame
                await Awaitable.EndOfFrameAsync(Application.exitCancellationToken);
                var screen = ScreenCapture.CaptureScreenshotAsTexture();
                try
                {
                    return Downscale(screen);
                }
                finally
                {
                    Object.Destroy(screen);
                }
            }
            finally
            {
                Capturing?.Invoke(false);
            }
        }

        static Texture2D Downscale(Texture2D source)
        {
            // crop to 16:9 so every thumbnail has the same shape whatever the window's
            float sourceAspect = (float)source.width / source.height;
            float targetAspect = (float)Width / Height;
            Vector2 cropScale = sourceAspect > targetAspect ? new Vector2(targetAspect / sourceAspect, 1f) : new Vector2(1f, sourceAspect / targetAspect);
            Vector2 cropOffset = (Vector2.one - cropScale) * 0.5f;
            int width = Mathf.RoundToInt(source.width * cropScale.x);
            int height = Mathf.RoundToInt(source.height * cropScale.y);

            var current = Temporary(width, height);
            Graphics.Blit(source, current, cropScale, cropOffset);
            // one bilinear blit straight to 384 wide would read 4 of every ~25 screen pixels and shimmer; halving reads all four of each 2x2 block
            while (width / 2 >= Width && height / 2 >= Height)
            {
                width /= 2;
                height /= 2;
                var half = Temporary(width, height);
                Graphics.Blit(current, half);
                RenderTexture.ReleaseTemporary(current);
                current = half;
            }
            var final = Temporary(Width, Height);
            Graphics.Blit(current, final);
            RenderTexture.ReleaseTemporary(current);

            var previous = RenderTexture.active;
            RenderTexture.active = final;
            var thumbnail = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            thumbnail.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            thumbnail.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(final);
            return thumbnail;
        }

        // sRGB, so the bilinear averages happen on linear light and the stored bytes stay display-encoded like the PNG expects
        static RenderTexture Temporary(int width, int height)
        {
            var texture = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            texture.filterMode = FilterMode.Bilinear;
            return texture;
        }

        public static void Write(string slot, Texture2D thumbnail)
        {
            try
            {
                AtomicFile.Write(SaveSlots.ThumbnailPath(slot), thumbnail.EncodeToPNG());
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"[SaveThumbnail] Couldn't write the {slot} thumbnail: {exception.Message}");
            }
        }

        // null when the slot has no picture; the caller owns the texture and destroys it
        public static Texture2D Load(string slot)
        {
            string path = SaveSlots.ThumbnailPath(slot);
            if (!File.Exists(path)) return null;
            var texture = new Texture2D(2, 2);
            // LoadImage resizes the texture to the PNG's own size
            if (texture.LoadImage(File.ReadAllBytes(path))) return texture;
            Object.Destroy(texture);
            return null;
        }
    }
}
