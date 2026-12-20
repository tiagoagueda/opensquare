using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The beds graded where imported motorways are drawn, at a bridge over a stream (#1238, <see cref="RoadNetworkEditor.GradeDrawnBed"/>):
    /// its two ends stand on the banks, and the beds before them used to slope on into the water until it was dammed.
    /// Only the ground, no roads: the whole import is in OsmImportLimitsTests.
    /// </summary>
    public class DrawnBedWaterTests
    {
        const float Bank = 12f, Up = 3f;

        /// <summary>Ground at 1 m, a stream 10 m each side of x = 0, its bed at -8 m.</summary>
        sealed class Stream : IHeightSource
        {
            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    heights[(j << HeightTile.Shift) + i] = math.abs(map.Min.x + gi * map.CellSize) < 10f ? -8f : 1f;
                }
            }

            public void Dispose()
            {
            }
        }

        [Test]
        public void TheBedsAtABridgeOverAStreamFillNoWater()
        {
            var map = new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Stream());
            var trunk = new OsmStreetSections().For(OsmStreetTags.Read(new Dictionary<string, string> { { "highway", "trunk" }, { "oneway", "yes" }, { "lanes", "2" } }));
            var ribbons = new MotorwayRibbons();
            foreach (float x in new[] { -300f, -Bank, Bank, 300f }) ribbons.Nodes.Add(new MotorwayRibbons.Node { Position = new float3(x, Up, 0f) });
            for (int i = 0; i < 3; i++)
            {
                Bezier3 curve = Bezier3.Line(ribbons.Nodes[i].Position, ribbons.Nodes[i + 1].Position);
                ribbons.Pieces.Add(new MotorwayRibbons.Piece { Start = i, End = i + 1, Curve = curve, Length = curve.Length(), Section = trunk, OffGround = i == 1, Deck = i == 1 });
            }

            ribbons.Solve();
            List<KeptBeds.Strip> beds = ribbons.DrawnBeds().Select(b => b.Strip((x, z) => Up, false)).ToList();
            Assert.That(beds.Count, Is.EqualTo(2), "one before each end of the bridge, none over the water");
            Assert.That(map.IsWater(default), Is.True);
            float[] places = Enumerable.Range(-5, 11).Select(k => k * 2f).Where(x => map.IsWater(new float2(x, 0f))).ToArray();
            float[] before = places.Select(x => map.HeightAt(new float2(x, 0f))).ToArray();
            foreach (KeptBeds.Strip bed in beds) RoadNetworkEditor.GradeDrawnBed(map, bed, new KeptBeds(bed, Terraformer.MaxEmbankmentWidth));
            Assert.That(map.IsWater(default), Is.True, "no dam");
            for (int k = 0; k < places.Length; k++)
            {
                if (math.abs(places[k]) > 4f) continue;   // the bank's own cells reach this far
                Assert.That(map.HeightAt(new float2(places[k], 0f)), Is.EqualTo(before[k]).Within(0.05f), $"the stream's bed at {places[k]} m");
            }

            Assert.That(map.HeightAt(new float2(Bank + 6f, 0f)), Is.EqualTo(Up).Within(0.05f), "the bed on the bank is graded");
            Assert.That(map.HeightAt(new float2(-Bank - 6f, trunk.HalfWidth)), Is.EqualTo(Up).Within(0.05f), "out to its kerb");
        }
    }
}
