using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The ground under a raised road is graded right up to its bridge's abutments (#1238,
    /// <see cref="RoadGrading.CurveProfile(in Bezier3, IReadOnlyList{float2}, out bool[])"/>): no stretch of road in the air
    /// between the end of the embankment and the start of the span.
    /// </summary>
    public class SpanEndGradingTests
    {
        const float Deck = 5f, Half = 6f;

        static readonly Bezier3 Road = Bezier3.Line(new float3(-100f, Deck, 0f), new float3(100f, Deck, 0f));

        /// <summary>The span, as curve parameters: from x = -17.6 to 17.6 m, between the profile's points every 4 m (at -20, -16, 16, 20).</summary>
        static readonly List<float2> Spans = new List<float2> { new float2(0.412f, 0.588f) };

        static float GroundBeforeTheSpan(float3[] profile, bool[] onStructure)
        {
            using var map = new TerrainMap(MapDefinition.Create(1024f, 1024f, 8f), new FlatHeightSource());
            RoadGrading.GradeProfile(map, profile, onStructure, Half, TerraformContext.ScenarioEditor, apply: true);
            // On the road's line, at the ground's points (every 2 m) 0.4 m short of each abutment.
            float3 a = Road.Position(Spans[0].x - 0.4f / 200f), b = Road.Position(Spans[0].y + 0.4f / 200f);
            return math.min(map.HeightAt(a.xz), map.HeightAt(b.xz));
        }

        [Test]
        public void TheEmbankmentReachesTheAbutments()
        {
            float3[] profile = RoadGrading.CurveProfile(Road, Spans, out bool[] onStructure);
            Assert.That(GroundBeforeTheSpan(profile, onStructure), Is.EqualTo(Deck).Within(0.3f));
        }

        [Test]
        public void TheSpanEndsAreProfilePoints()
        {
            float3[] profile = RoadGrading.CurveProfile(Road, Spans, out bool[] onStructure);
            float start = Road.Position(Spans[0].x).x, end = Road.Position(Spans[0].y).x;
            int carried = 0;
            for (int k = 0; k < profile.Length; k++)
            {
                if (k > 0) Assert.That(profile[k].x, Is.GreaterThan(profile[k - 1].x), "in order along the road");
                bool within = profile[k].x >= start - 1e-3f && profile[k].x <= end + 1e-3f;
                Assert.That(onStructure[k], Is.EqualTo(within), "carried at " + profile[k].x);
                if (onStructure[k]) carried++;
                if (k > 0 && onStructure[k] != onStructure[k - 1])
                {
                    Assert.That(profile[k].x - profile[k - 1].x, Is.LessThanOrEqualTo(RoadGrading.SpanEndGap + 0.01f), "the piece at an abutment is short");
                }
            }

            Assert.That(carried, Is.GreaterThan(2));
        }

        [Test]
        public void EveryFourMetresAloneLeftTheRoadInTheAir()
        {
            // As it was: the profile's own points only, those within the span carried; the piece up to the abutment counted as carried.
            float3[] profile = RoadGrading.CurveProfile(Road);
            var onStructure = new bool[profile.Length];
            for (int k = 0; k < profile.Length; k++)
            {
                float t = k / (profile.Length - 1f);
                onStructure[k] = t >= Spans[0].x && t <= Spans[0].y;
            }

            Assert.That(GroundBeforeTheSpan(profile, onStructure), Is.LessThan(Deck - 1.5f));
        }
    }
}
