using System;

namespace OpenSquare.UI
{
    /// <summary>
    /// The colours of the minimap (issue #482), as 0xRRGGBB: ground by height with a little shading, water by
    /// depth, roads, and a lens laid over them. Unity-free, tested in .NET (<c>MinimapColoursTests</c>).
    /// </summary>
    public static class MinimapColours
    {
        public const uint Road = 0xF2EDE0;

        /// <summary>Ground at <paramref name="height"/> metres above the sea; <paramref name="shade"/> is -1 (dark, facing away from the light) to 1 (bright).</summary>
        public static uint Ground(float height, float shade)
        {
            // Sand, grass, hill and rock, then snow.
            uint colour = height < 3f ? Mix(0xC8BC8A, 0x7FA35A, height / 3f)
                : height < 300f ? Mix(0x7FA35A, 0x8E9A5E, (height - 3f) / 297f)
                : height < 1200f ? Mix(0x8E9A5E, 0x8A8378, (height - 300f) / 900f)
                : Mix(0x8A8378, 0xF2F4F8, Math.Min(1f, (height - 1200f) / 800f));
            return Shade(colour, shade * 0.35f);
        }

        /// <summary>Water <paramref name="depth"/> metres deep: paler where shallow.</summary>
        public static uint Water(float depth) => Mix(0x7FB8D8, 0x1F4E7C, Math.Min(1f, Math.Max(0f, depth) / 40f));

        /// <summary>Lays <paramref name="over"/> on <paramref name="under"/> at <paramref name="strength"/> (0 to 1).</summary>
        public static uint Blend(uint under, uint over, float strength) => Mix(under, over, strength);

        static uint Shade(uint rgb, float amount)
        {
            float k = 1f + Math.Max(-0.5f, Math.Min(0.5f, amount));
            return Pack(Channel(rgb, 16) * k, Channel(rgb, 8) * k, Channel(rgb, 0) * k);
        }

        static uint Mix(uint a, uint b, float t)
        {
            t = Math.Max(0f, Math.Min(1f, t));
            return Pack(Channel(a, 16) + (Channel(b, 16) - Channel(a, 16)) * t,
                Channel(a, 8) + (Channel(b, 8) - Channel(a, 8)) * t,
                Channel(a, 0) + (Channel(b, 0) - Channel(a, 0)) * t);
        }

        static float Channel(uint rgb, int shift) => (rgb >> shift) & 0xFF;

        static uint Pack(float r, float g, float b) =>
            ((uint)Math.Max(0, Math.Min(255, (int)Math.Round(r))) << 16) |
            ((uint)Math.Max(0, Math.Min(255, (int)Math.Round(g))) << 8) |
            (uint)Math.Max(0, Math.Min(255, (int)Math.Round(b)));
    }
}
