using System;
using OpenSquare.Core.Geology;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// What the bare ground of a place looks like through its grass (issue #961): inland sand and stony desert where
    /// it is dry, salt on the pans, red earth where rock has weathered in heat and rain, dark lava, and how high the
    /// snow of the winter lasts all summer. From the climate and the rock alone, so invented and real maps of every
    /// region look like their own. Drawn by Terrain.shader (<c>_OsGroundTex</c>, <c>_OsPerennialSnow</c>), over the
    /// season's grass and under the land cover's tint. A picture only: nothing in the simulation reads it. Unity-free;
    /// tested in .NET (<c>GroundLookTests</c>).
    /// </summary>
    public static class GroundLook
    {
        /// <summary>A colour of the ground, and in <see cref="A"/> how much of the grass it hides, 0 to 255.</summary>
        public readonly struct Tone
        {
            public readonly byte R, G, B, A;

            public Tone(byte r, byte g, byte b, byte a)
            {
                R = r;
                G = g;
                B = b;
                A = a;
            }

            internal Tone Shown(float share)
            {
                share = share < 0f ? 0f : share > 1f ? 1f : share;
                return new Tone(R, G, B, (byte)(share * 255f + 0.5f));
            }
        }

        public static readonly Tone
            Sand = new Tone(206, 172, 116, 255),
            Salt = new Tone(228, 224, 216, 255),
            Lava = new Tone(66, 61, 62, 255),
            RedEarth = new Tone(172, 92, 56, 255);

        /// <summary>De Martonne's index of dryness: under this the ground is bare, over <see cref="GrassAt"/> grass covers it (5 the edge of the desert, 10 to 20 steppe).</summary>
        public const float BareUnder = 5f, GrassAt = 16f;

        /// <summary>The mean of the year, °C, below which snow lasts the summer: about where glaciers gather today (2,900 m in the Alps, 5,000 m by the equator).</summary>
        public const float PerennialSnowMean = -4f;

        const float Lapse = 0.0065f;

        /// <summary>How bare the climate leaves the ground at a height, 0 to 1: yearly rain (mm) over the mean temperature (°C) and 10 (de Martonne, 1926).</summary>
        public static float Bareness(in CoverClimate climate, float height)
        {
            float mean = climate.MeanTemperature - Lapse * (height - climate.StationHeight);
            float index = climate.Precipitation / Math.Max(mean + 10f, 5f);
            return 1f - Smooth(BareUnder, GrassAt, index);
        }

        /// <summary>The height, metres above the sea, over which snow lies all year: never under 1 m, so 0 can mean "not known" to the shader.</summary>
        public static float PerennialSnow(in CoverClimate climate) =>
            Math.Max(1f, climate.StationHeight + (climate.MeanTemperature - PerennialSnowMean) / Lapse);

        /// <summary>The colour of a rock's own stony ground where nothing grows on it.</summary>
        public static Tone Stone(GeologyUnit unit) => unit switch
        {
            GeologyUnit.Sandstone => new Tone(184, 120, 80, 255),
            GeologyUnit.Limestone => new Tone(192, 176, 146, 255),
            GeologyUnit.Chalk => new Tone(206, 198, 176, 255),
            GeologyUnit.Granite => new Tone(164, 138, 118, 255),
            GeologyUnit.Schist => new Tone(138, 122, 106, 255),
            GeologyUnit.Volcanic => new Tone(92, 80, 76, 255),
            GeologyUnit.CoalMeasures => new Tone(140, 122, 104, 255),
            GeologyUnit.SaltBasin => new Tone(196, 178, 150, 255),
            GeologyUnit.Alluvium => new Tone(178, 152, 112, 255),
            _ => new Tone(180, 152, 114, 255),
        };

        /// <summary>
        /// The ground's tone at a point. <paramref name="height"/> is above the sea, metres; <paramref name="lava"/> how
        /// far it lies on young lava, 0 to 1 (<see cref="LandformField.LavaAt"/>; 0 on maps with no landforms).
        /// <paramref name="seed"/> breaks its edges up. <paramref name="dry"/> is false for a bed below the sea, which has no tone;
        /// dry land below the sea (a polder, a desert basin, issue #1820) has its own like any other.
        /// </summary>
        public static Tone At(float x, float z, uint seed, in CoverClimate climate, GeologyUnit unit, float height, float lava, bool dry = true)
        {
            if (!dry) return default;
            float patch = LandCover.Value(x / 260f, z / 260f, seed ^ 0x6A0D1u) * 0.6f + LandCover.Value(x / 60f, z / 60f, seed ^ 0x6A0D2u) * 0.4f;
            float bare = Bareness(climate, height);
            if (unit == GeologyUnit.SaltFlat) return Salt.Shown(0.9f + 0.1f * patch);
            if (unit == GeologyUnit.DuneSand) return Sand.Shown(Math.Max(0.35f + 0.3f * patch, bare * 1.05f)); // grown over but in the dry
            // Young lava stays black in the dry and greens over within a few hundred years in the wet.
            float wet = climate.Precipitation / 2500f;
            float black = lava * (1f - 0.6f * Math.Min(1f, wet)) * (0.75f + 0.5f * patch);
            if (black > 0.25f) return Lava.Shown(Math.Min(black, 0.95f));
            if (unit == GeologyUnit.Laterite) return RedEarth.Shown(Math.Max(0.15f + 0.5f * patch, bare * 0.9f));
            if (bare <= 0f) return default;
            // The river silts of dry land bear the only green there is.
            float share = bare * (unit == GeologyUnit.Alluvium ? 0.45f + 0.4f * patch : 0.7f + 0.35f * patch);
            return Stone(unit).Shown(Math.Min(share, 0.95f));
        }

        static float Smooth(float from, float to, float v)
        {
            float t = (v - from) / (to - from);
            t = t < 0f ? 0f : t > 1f ? 1f : t;
            return t * t * (3f - 2f * t);
        }
    }
}
