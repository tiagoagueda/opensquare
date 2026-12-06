using System;

namespace OpenSquare.Core.Pictures
{
    /// <summary>
    /// A small picture of a map mode (issue #468) with no model to render:
    /// a rounded square of map-like patches coloured with the lens's own ramp
    /// (low to high), the way the lens paints the ground. The pixels are made
    /// here, from the ramp alone, so the same lens always gives the same
    /// picture. Unity-free.
    /// </summary>
    public static class LensRaster
    {
        /// <summary>RGBA, row 0 at the bottom (as Unity textures), 8 bits a channel, <paramref name="size"/> squared.</summary>
        public static byte[] Pixels(uint[] ramp, int size)
        {
            if (ramp == null || ramp.Length == 0) throw new ArgumentException("A lens needs at least one colour.", nameof(ramp));
            if (size < 8) throw new ArgumentOutOfRangeException(nameof(size));
            var pixels = new byte[size * size * 4];
            float radius = size * 0.18f, inset = size * 0.06f, half = size / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Rounded square mask, one pixel of anti-aliasing.
                    float dx = Math.Max(Math.Abs(x + 0.5f - half) - (half - inset - radius), 0f);
                    float dy = Math.Max(Math.Abs(y + 0.5f - half) - (half - inset - radius), 0f);
                    float cover = Clamp01(radius + 0.5f - (float)Math.Sqrt(dx * dx + dy * dy));
                    if (cover <= 0f) continue;

                    // Overlapping waves make a few soft blobs; the ramp's ends are reached near the blobs' hearts.
                    float u = x / (float)size, v = y / (float)size;
                    float t = 0.5f + 0.28f * (float)Math.Sin(u * 5.1f + 0.7f) * (float)Math.Cos(v * 4.3f + 0.2f)
                              + 0.22f * (float)Math.Sin((u + v) * 6.4f + 1.9f);
                    uint rgb = Sample(ramp, Clamp01(t));
                    int i = (y * size + x) * 4;
                    pixels[i] = (byte)(rgb >> 16);
                    pixels[i + 1] = (byte)(rgb >> 8);
                    pixels[i + 2] = (byte)rgb;
                    pixels[i + 3] = (byte)Math.Round(255f * cover);
                }
            }

            return pixels;
        }

        /// <summary>The colour at <paramref name="t"/> (0 to 1) along the ramp, blended between its colours.</summary>
        public static uint Sample(uint[] ramp, float t)
        {
            if (ramp.Length == 1) return ramp[0];
            float scaled = Clamp01(t) * (ramp.Length - 1);
            int i = Math.Min((int)scaled, ramp.Length - 2);
            float f = scaled - i;
            return Mix(ramp[i], ramp[i + 1], f);
        }

        static uint Mix(uint a, uint b, float f)
        {
            uint Channel(int shift) => (uint)Math.Round(((a >> shift) & 0xFF) * (1f - f) + ((b >> shift) & 0xFF) * f);
            return (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
        }

        static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }
}
