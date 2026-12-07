using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The arithmetic of an offscreen picture (issue #908): the HUD, drawn on a clear
    /// texture, laid over the city camera's picture. The HUD's texture holds colour
    /// already multiplied by its cover (a clear target blended "over" keeps it so), so
    /// a pixel is <c>hud + city × (1 − cover)</c>. In a linear project both textures are
    /// sRGB, which stores light unevenly: the sum is taken in linear light and turned back.
    /// </summary>
    public static class OffscreenPicture
    {
        static float[] s_ToLinear;

        /// <summary>The HUD laid over the city, pixel by pixel; both arrays the same size. Opaque.</summary>
        public static Color32[] Over(Color32[] hud, Color32[] city, bool linear)
        {
            if (s_ToLinear == null)
            {
                s_ToLinear = new float[256];
                for (int i = 0; i < 256; i++) s_ToLinear[i] = ToLinear(i / 255f);
            }

            var picture = new Color32[city.Length];
            for (int i = 0; i < city.Length; i++)
            {
                Color32 h = hud[i], c = city[i];
                float rest = 1f - h.a / 255f;
                // Fields, not a literal-looking constructor: the colour rules test reads this file (UiColourRulesTests).
                Color32 p = default;
                p.r = Channel(h.r, c.r, rest, linear);
                p.g = Channel(h.g, c.g, rest, linear);
                p.b = Channel(h.b, c.b, rest, linear);
                p.a = 255;
                picture[i] = p;
            }

            return picture;
        }

        /// <summary>The share of pixels the HUD covers at all, 0 to 1: 0 means it drew nothing.</summary>
        public static float Cover(Color32[] hud)
        {
            if (hud.Length == 0) return 0f;
            int covered = 0;
            foreach (Color32 p in hud)
            {
                if (p.a > 0) covered++;
            }

            return covered / (float)hud.Length;
        }

        static byte Channel(byte hud, byte city, float rest, bool linear)
        {
            if (!linear)
            {
                return (byte)Mathf.Clamp(Mathf.RoundToInt(hud + city * rest), 0, 255);
            }

            float light = s_ToLinear[hud] + s_ToLinear[city] * rest;
            return (byte)Mathf.Clamp(Mathf.RoundToInt(ToSrgb(Mathf.Clamp01(light)) * 255f), 0, 255);
        }

        /// <summary>The sRGB curve (IEC 61966-2-1), both ways.</summary>
        public static float ToLinear(float srgb) =>
            srgb <= 0.04045f ? srgb / 12.92f : Mathf.Pow((srgb + 0.055f) / 1.055f, 2.4f);

        public static float ToSrgb(float linear) =>
            linear <= 0.0031308f ? linear * 12.92f : 1.055f * Mathf.Pow(linear, 1f / 2.4f) - 0.055f;
    }
}
