using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What the grading of a road beside a raised or sunk one keeps (#1238, <see cref="RoadNetworkEditor.KeptBeside"/>): its
    /// embankments and cuttings as beds, its spans as decks, nothing over its tunnel. An elevated road was kept as a deck all
    /// along and a tunnelled one not at all, so the roads beside them cut their embankments away or filled their cuttings in.
    /// </summary>
    public class KeptStretchesTests
    {
        sealed class Bump : IHeightSource
        {
            readonly float m_Base, m_Bump;

            public Bump(float baseHeight, float bump)
            {
                m_Base = baseHeight;
                m_Bump = bump;
            }

            public void FillTile(in MapDefinition map, TileKey key, float[] heights)
            {
                int step = 1 << key.Level;
                for (int j = 0; j < HeightTile.Size; j++)
                for (int i = 0; i < HeightTile.Size; i++)
                {
                    int gi = math.min(((key.X << HeightTile.Shift) + i) * step, map.SamplesX - 1);
                    int gj = math.min(((key.Z << HeightTile.Shift) + j) * step, map.SamplesZ - 1);
                    float2 p = map.Min + new float2(gi, gj) * map.CellSize;
                    heights[(j << HeightTile.Shift) + i] = m_Base + m_Bump * math.exp(-math.lengthsq(p) / (120f * 120f));
                }
            }

            public void Dispose()
            {
            }
        }

        World m_World;
        EntityManager Em => m_World.EntityManager;

        [SetUp]
        public void SetUp() => m_World = new World("Kept Stretches Test World");

        [TearDown]
        public void TearDown()
        {
            MapSession.Close();
            RoadEngineering.Reset();
            m_World.Dispose();
        }

        static readonly Bezier3 AcrossTheMiddle = Bezier3.Line(new float3(-400, 0, 0), new float3(400, 0, 0));

        /// <summary>The road beside, 25 m off the other's line, the whole way along.</summary>
        static KeptBeds.Strip Beside(float height)
        {
            const int n = 41;
            var strip = new KeptBeds.Strip { X = new float[n], Y = new float[n], Z = new float[n], HalfWidth = 6f };
            for (int k = 0; k < n; k++)
            {
                strip.X[k] = -400f + 800f * k / (n - 1);
                strip.Y[k] = height;
                strip.Z[k] = 25f;
            }

            return strip;
        }

        /// <summary>Whether a kept strip, a deck or not, covers the other road's line at <paramref name="x"/>.</summary>
        static bool Covers(KeptBeds kept, float x, bool deck)
        {
            foreach (KeptBeds.Strip strip in kept.Strips)
            {
                if (strip.Deck != deck || strip.Z[0] > 10f) continue;
                float from = math.min(strip.X[0], strip.X[strip.X.Length - 1]), to = math.max(strip.X[0], strip.X[strip.X.Length - 1]);
                if (x >= from && x <= to) return true;
            }

            return false;
        }

        [Test]
        public void AnElevatedRoadsEmbankmentsAreKeptAsBedsAndItsSpansAsDecks()
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Bump(60f, -40f)), "Valley");
            Assert.That(RoadNetworkEditor.BuildRoad(Em, AcrossTheMiddle, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, out _, out _),
                Is.GreaterThan(0));
            KeptBeds kept = RoadNetworkEditor.KeptBeside(Em, Beside(60f), null, all: true);
            Assert.That(kept, Is.Not.Null);
            Assert.That(Covers(kept, -350f, deck: false) && Covers(kept, 350f, deck: false), Is.True, "its embankments at the valley's edges");
            Assert.That(Covers(kept, 0f, deck: true), Is.True, "its bridge over the middle");
            Assert.That(Covers(kept, 0f, deck: false), Is.False);
        }

        [Test]
        public void ATunnelledRoadsCuttingsAreKeptAndTheHillOverItIsNot()
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Bump(20f, 40f)), "Hill");
            Assert.That(RoadNetworkEditor.BuildRoad(Em, AcrossTheMiddle, null, RoadVerticalMode.ConstantSlopeTunnel, TerraformContext.ScenarioEditor, out _, out _),
                Is.GreaterThan(0));
            KeptBeds kept = RoadNetworkEditor.KeptBeside(Em, Beside(20f), null, all: true);
            Assert.That(kept, Is.Not.Null);
            Assert.That(Covers(kept, -350f, deck: false) && Covers(kept, 350f, deck: false), Is.True, "its approaches");
            Assert.That(Covers(kept, 0f, deck: false) || Covers(kept, 0f, deck: true), Is.False, "nothing over the tunnel");
        }

        [Test]
        public void ALandmarksDeckIsKeptAsADeckAllAlong()
        {
            // The Vasco da Gama bridge's deck (Sacavém, #1238): no spans of its own. Kept as a bed, it held the ground under it
            // at its height, and the trunk roads passing under it were refused for want of clearance.
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new Bump(60f, -40f)), "Valley");
            Assert.That(RoadNetworkEditor.BuildRoad(Em, AcrossTheMiddle, null, RoadVerticalMode.ConstantSlopeElevated, TerraformContext.ScenarioEditor, out _, out _),
                Is.GreaterThan(0));
            using (EntityQuery q = Em.CreateEntityQuery(typeof(RoadSegment)))
            using (Unity.Collections.NativeArray<Entity> all = q.ToEntityArray(Unity.Collections.Allocator.Temp))
            {
                foreach (Entity e in all) Em.AddComponent<LandmarkDeck>(e);
            }

            KeptBeds kept = RoadNetworkEditor.KeptBeside(Em, Beside(60f), null, all: true);
            Assert.That(kept, Is.Not.Null);
            Assert.That(Covers(kept, -350f, deck: false) || Covers(kept, 0f, deck: false) || Covers(kept, 350f, deck: false), Is.False, "no bed of it");
            Assert.That(Covers(kept, 0f, deck: true), Is.True);
        }
    }
}
