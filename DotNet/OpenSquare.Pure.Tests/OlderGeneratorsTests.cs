using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Terrain;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The wearing and drainage of generators 1 to 3 keep every byte (issue #1822): saves, exported maps and codes hold
    /// only a map's settings, so a changed print is a player's city on other ground. The prints are of the code
    /// before generator 4; a new generator adds its own, nobody changes one that stands. Here and not among the tests
    /// that Unity runs too: its Mono works floats out wider, so its bytes are others (docs/TESTING.md, "What can be
    /// compared exactly").
    /// </summary>
    public class OlderGeneratorsTests
    {
        const int N = 160;
        const float Cell = 31.25f;

        static Landform Form(LandformForm form, float share, float size, float height) => new Landform { Id = form.ToString(), Form = form, Share = share, Size = size, Height = height };

        static LandformSet Forms(string kind)
        {
            switch (kind)
            {
                case "ice":
                    Landform ice = Form(LandformForm.Glacial, 0.5f, 700f, 130f);
                    ice.Cooling = 12f;
                    return new LandformSet
                    {
                        Forms = new[] { ice, Form(LandformForm.Karst, 0.45f, 420f, 16f), Form(LandformForm.Cones, 0.6f, 1200f, 320f), Form(LandformForm.LavaPlains, 0.5f, 2600f, 5f) },
                        Annual = 6f, Warmest = 15f, Rain = 900f, WindX = 1f,
                    };
                case "dry":
                    return new LandformSet
                    {
                        Forms = new[]
                        {
                            Form(LandformForm.Dunes, 0.4f, 220f, 14f), Form(LandformForm.Mesas, 0.3f, 1500f, 90f), Form(LandformForm.SaltFlats, 0.45f, 900f, 9f), Form(LandformForm.Wadis, 0.5f, 100f, 3f),
                        },
                        Annual = 24f, Warmest = 34f, Rain = 90f, WindX = 1f,
                    };
                default: return null;
            }
        }

        // Rolling ground with hollows, falling to a sea in the west; with a river coming in at the east edge, closed there.
        internal static ulong Print(uint seed, int shape, float water, string forms, bool river, float relief)
        {
            var raw = new float[N * N];
            for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                double x = i * Cell, z = j * Cell;
                raw[j * N + i] = (float)(-8.0 + 0.012 * x + relief * (0.75 * GeoNoise.Fractal(seed, x / 1400.0, z / 1400.0) + 0.25 * GeoNoise.Value(seed + 7u, x / 300.0, z / 300.0)));
            }

            DrainageOptions options = DrainageOptions.For(water, shape);
            DrainageInputs inputs = null;
            if (river)
            {
                inputs = new DrainageInputs { Closed = new bool[N * N], Inflow = new float[N * N] };
                for (int j = 0; j < N; j++) inputs.Closed[j * N + N - 1] = true;
                inputs.Inflow[N / 2 * N + N - 1] = 16f * options.RiverArea;
            }

            LandformField field = null;
            LandformSet set = Forms(forms);
            if (set != null)
            {
                float side = (N - 1) * Cell;
                field = new LandformField(set, seed, 0f, 0f, 0f, side, side, N, N, Cell, raw,
                    (x, z) => forms == "dry" ? GeologyUnit.Sandstone : x + z < side ? GeologyUnit.Limestone : GeologyUnit.Volcanic);
                for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++) raw[j * N + i] = field.Before(i * Cell, j * Cell, raw[j * N + i]);
                inputs ??= new DrainageInputs();
                inputs.Shaper = field;
            }

            TerrainDrainage d = TerrainDrainage.Build(N, N, Cell, 0f, raw, options, inputs);
            field?.Finish(d);

            ulong print = 14695981039346656037UL;
            void Add(int bits)
            {
                for (int k = 0; k < 4; k++) print = (print ^ (byte)(bits >> (8 * k))) * 1099511628211UL;
            }

            void AddAll(IReadOnlyList<float> values)
            {
                Add(values.Count);
                foreach (float v in values) Add(BitConverter.SingleToInt32Bits(v));
            }

            AddAll(d.Ground);
            AddAll(d.Accumulation);
            AddAll(d.LakeLevels);
            AddAll(d.SinkLevels);
            foreach (int c in d.Receiver) Add(c);
            foreach (int c in d.LakeOf) Add(c);
            foreach (DrainageRiver r in d.Rivers)
            {
                Add((int)r.End);
                Add(r.Into);
                Add(r.FromLake);
                foreach (int c in r.Cells) Add(c);
            }

            if (field != null)
            {
                for (int c = 0; c < N * N; c += 3) Add(BitConverter.SingleToInt32Bits(field.After(c % N * Cell, c / N * Cell, d.Ground[c])));
            }

            return print;
        }

        [TestCase(20u, 1, 0.25f, "", false, 60f, 6558393936671325894UL)]
        [TestCase(7u, 1, 0.8f, "", true, 30f, 1525732837258315705UL)]
        [TestCase(20u, 2, 0.25f, "", false, 60f, 10122898228851457069UL)]
        [TestCase(7u, 2, 0.8f, "", false, 25f, 16787659488618608533UL)]
        [TestCase(20u, 3, 0.25f, "", false, 60f, 10122898228851457069UL)]
        [TestCase(7u, 3, 0.8f, "", true, 30f, 9378988350466791348UL)]
        [TestCase(106u, 3, 0.5f, "", true, 18f, 4167288902182874433UL)]
        [TestCase(31u, 3, 0.4f, "ice", false, 420f, 15212221129477467965UL)]
        [TestCase(32u, 3, 0.5f, "ice", true, 40f, 7437824812444485548UL)]
        [TestCase(33u, 3, 0.25f, "dry", false, 50f, 15340164435041443688UL)]
        [TestCase(34u, 3, 0.6f, "dry", true, 40f, 4066633960116895518UL)]
        public void AnOlderGeneratorKeepsEveryByte(uint seed, int shape, float water, string forms, bool river, float relief, ulong print)
        {
            Assert.That(Print(seed, shape, water, forms, river, relief), Is.EqualTo(print));
        }
    }
}
