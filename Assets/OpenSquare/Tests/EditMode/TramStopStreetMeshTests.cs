using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Roads;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Tests
{
    /// <summary>
    /// A street drawn round its tram stops (#1286, RoadMeshBuilder.Stops.cs): its surface is whole, kerb to kerb,
    /// whatever the strips do, and the rails lie where the trams run. No map is open, so the ground is flat.
    /// </summary>
    public class TramStopStreetMeshTests
    {
        const float Length = 200f, Stop = 100f;

        static RoadMeshBuilder Draw(CrossSection section, float? across)
        {
            Bezier3 line = Bezier3.Line(float3.zero, new float3(Length, 0f, 0f));
            var builder = new RoadMeshBuilder();
            if (across.HasValue)
            {
                builder.StopShape = TramStopShape.Of(section, line, 0f, 1f, new List<StopOnStreet> { new StopOnStreet { Id = 1, T = Stop / Length, Across = across.Value } }, TrafficSide.Right, TrafficSide.Right);
                Assert.That(builder.StopShape, Is.Not.Null);
            }

            builder.AddSegment(line, Length, section);
            return builder;
        }

        /// <summary>Square metres of the surfaces seen from above, without paint and rails.</summary>
        static float PavedArea(RoadMeshBuilder builder)
        {
            float area = 0f;
            for (int sub = 0; sub < 13; sub++)
            {
                if (sub == RoadMeshBuilder.MarkingSubMesh || sub == RoadMeshBuilder.YellowMarkingSubMesh || sub == RoadMeshBuilder.RailSubMesh) continue;
                IReadOnlyList<int> t = builder.TrianglesOf(sub);
                for (int i = 0; i < t.Count; i += 3)
                {
                    Vector3 a = builder.Vertices[t[i]], b = builder.Vertices[t[i + 1]], c = builder.Vertices[t[i + 2]];
                    area += math.abs((b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x)) * 0.5f;
                }
            }

            return area;
        }

        [Test]
        public void TheSurfaceIsWholeFromKerbToKerb([Values(8f, 4.5f, 0.5f, -8f, -4.5f)] float across)
        {
            CrossSection avenue = RoadPresets.Get(RoadPresets.TramAvenue);
            Assert.That(PavedArea(Draw(avenue, null)), Is.EqualTo(avenue.HalfWidth * 2f * Length).Within(1f));
            Assert.That(PavedArea(Draw(avenue, across)), Is.EqualTo(avenue.HalfWidth * 2f * Length).Within(2f), "no hole, nothing twice");
        }

        [Test]
        public void TheRailsSpreadRoundACentralPlatformAndAreInPlaceAtTheEnds()
        {
            CrossSection avenue = RoadPresets.Get(RoadPresets.TramAvenue);
            RoadMeshBuilder builder = Draw(avenue, 0.5f);
            float nearest = float.MaxValue, atEnds = float.MaxValue;
            foreach (int v in builder.TrianglesOf(RoadMeshBuilder.RailSubMesh))
            {
                Vector3 p = builder.Vertices[v];
                if (math.abs(p.x - Stop) < 14f) nearest = math.min(nearest, math.abs(p.z));
                if (p.x < 5f || p.x > Length - 5f) atEnds = math.min(atEnds, math.abs(p.z));
            }

            Assert.That(nearest, Is.GreaterThan(TramStops.CentralPlatformMetres * 0.5f + 0.3f), "clear of the platform");
            Assert.That(atEnds, Is.LessThan(1.1f), "as ever at the junctions");
        }
    }
}
