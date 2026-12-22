using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using NVector2 = System.Numerics.Vector2;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The city import's batched path (issue #1100): batches that hold back the work that follows road edits
    /// (<see cref="RoadImport"/>) and keep the road editor's spatial index between them build the same roads,
    /// junctions and lanes as streets built one at a time with everything worked out after each.
    /// </summary>
    public class CityImportBatchTests
    {
        readonly List<World> m_Worlds = new List<World>();

        [TearDown]
        public void TearDown()
        {
            foreach (World world in m_Worlds) world.Dispose();
            m_Worlds.Clear();
            RoadNetworkEditor.ForgetSpatialIndex();
        }

        EntityManager NewWorld(string name)
        {
            var world = new World(name);
            m_Worlds.Add(world);
            return world.EntityManager;
        }

        static OsmStreetProfile Street(params string[] tags)
        {
            var dictionary = new Dictionary<string, string>();
            for (int i = 0; i < tags.Length; i += 2) dictionary[tags[i]] = tags[i + 1];
            return OsmStreetTags.Read(dictionary) ?? OsmStreetNetwork.RailProfile(dictionary);
        }

        /// <summary>
        /// A grid of streets <paramref name="side"/> corners a side, 120 m apart; two avenues across it that meet no
        /// corner (the crossing search joins them); a railway across; a bridge over a row; and, with
        /// <paramref name="controls"/>, signals and crossings at some corners.
        /// </summary>
        static OsmStreetNetwork Town(int side, bool controls)
        {
            const float spacing = 120f;
            float half = side * spacing * 0.5f;
            var positions = new Dictionary<long, NVector2>();
            var ways = new List<(long, OsmStreetProfile, long[])>();
            long Node(int x, int z) => 1 + x * side + z;
            for (int x = 0; x < side; x++)
                for (int z = 0; z < side; z++)
                    positions[Node(x, z)] = new NVector2(x * spacing - half, z * spacing - half);

            OsmStreetProfile residential = Street("highway", "residential");
            OsmStreetProfile tertiary = Street("highway", "tertiary", "lanes", "2");
            for (int r = 0; r < side; r++)
            {
                var row = new long[side];
                var column = new long[side];
                for (int c = 0; c < side; c++)
                {
                    row[c] = Node(c, r);
                    column[c] = Node(r, c);
                }

                ways.Add((100_000 + r, r % 3 == 0 ? tertiary : residential, row));
                ways.Add((200_000 + r, residential, column));
            }

            long next = 1_000_000;
            for (int k = 0; k < 2; k++)
            {
                var line = new long[10];
                for (int s = 0; s < line.Length; s++)
                {
                    positions[next] = new NVector2(-half + 40f + s * (side - 1) * spacing / 10f, (k * 3 + 1.5f) * spacing - half + s * 7f);
                    line[s] = next++;
                }

                ways.Add((300_000 + k, Street("highway", "primary", "lanes", "4"), line));
            }

            // A railway across the town: level crossings where it meets the streets.
            positions[next] = new NVector2(-half - 100f, -half + 60f);
            positions[next + 1] = new NVector2(half + 100f, half - 300f);
            ways.Add((400_000, Street("railway", "rail"), new[] { next, next + 1 }));
            next += 2;

            // A bridge over the second row, lifted over the street it crosses.
            positions[next] = new NVector2(-half + 180f, -half + 30f);
            positions[next + 1] = new NVector2(-half + 180f, -half + 210f);
            ways.Add((500_000, Street("highway", "secondary", "bridge", "yes", "layer", "1"), new[] { next, next + 1 }));
            next += 2;

            Dictionary<long, OsmStreetControl> controlAt = null;
            if (controls)
            {
                controlAt = new Dictionary<long, OsmStreetControl>();
                for (int x = 1; x < side - 1; x += 2)
                    for (int z = 1; z < side - 1; z += 3)
                        controlAt[Node(x, z)] = OsmStreetControl.Signals;
                controlAt[Node(2, 2)] = OsmStreetControl.MarkedCrossing;
                controlAt[Node(4, 1)] = OsmStreetControl.UnmarkedCrossing;
            }

            return OsmStreetNetwork.FromWays(ways, positions, new NVector2(-half - 600f), new NVector2(half + 600f), controlAt);
        }

        /// <summary>
        /// Builds <paramref name="pieces"/> in batches of about <paramref name="batch"/> pieces, as the city import does:
        /// <paramref name="held"/> the new way (every batch but the last holding, the lanes built once at the end),
        /// otherwise as before #1100 (no batch holding, the lanes built again after each one).
        /// </summary>
        static void Build(EntityManager em, IReadOnlyList<OsmStreetPiece> pieces, int batch, bool held)
        {
            ulong tick = 1;
            for (int start = 0, count; (count = OsmStreetNetwork.NextBatch(pieces, start, batch)) > 0; start += count)
            {
                var list = new List<OsmStreetPiece>(count);
                for (int i = 0; i < count; i++) list.Add(pieces[start + i]);
                bool more = start + count < pieces.Count;
                new ImportStreetsCommand(list, moreToCome: held && more).Apply(em, tick++);
                if (held)
                {
                    Assert.That(RoadImport.Holding(em), Is.EqualTo(more), "held while more batches follow, released by the last");
                }
                else
                {
                    LaneNetworkSystem.Rebuild(em);
                }
            }

            if (held) LaneNetworkSystem.Rebuild(em);
        }

        /// <summary>Every node and segment (positions to the centimetre, arms, ids), the junction settings and the lanes, in a fixed order.</summary>
        static string Describe(EntityManager em)
        {
            var lines = new List<string>();
            using (EntityQuery query = em.CreateEntityQuery(typeof(RoadSegment)))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    RoadSegment s = em.GetComponentData<RoadSegment>(e);
                    Bezier3 c = s.Curve;
                    CrossSection section = SegmentCrossSection.Read(em, e);
                    lines.Add(string.Format(CultureInfo.InvariantCulture,
                        "S {0} {1:0.00} {2:0.00} {3:0.00} {4:0.00} {5:0.00} {6:0.00} {7:0.00} {8:0.00} {9:0.00} {10:0.00} {11} {12} {13} {14} {15:0.00} {16:0.00}",
                        RoadNetworkEditor.OrderKey(em, e), c.A.x, c.A.y, c.A.z, c.B.x, c.B.z, c.C.x, c.C.z, c.D.x, c.D.y, c.D.z,
                        RoadNetworkEditor.OrderKey(em, s.Start), RoadNetworkEditor.OrderKey(em, s.End), s.Vertical, section.Lanes.Count, s.StartTrim, s.EndTrim));
                }
            }

            using (EntityQuery query = em.CreateEntityQuery(typeof(RoadNode)))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity n in entities)
                {
                    float3 p = em.GetComponentData<RoadNode>(n).Position;
                    JunctionSettings settings = JunctionEditor.Get(em, n);
                    lines.Add(string.Format(CultureInfo.InvariantCulture, "N {0} {1:0.00} {2:0.00} {3:0.00} {4} {5} {6}",
                        RoadNetworkEditor.OrderKey(em, n), p.x, p.y, p.z, em.GetBuffer<NodeSegment>(n).Length, settings.IsAuto, settings.Control));
                }
            }

            LaneNetwork lanes = LaneNetworkSystem.Get(em).Network;
            foreach (NetLane lane in lanes.Lanes) lines.Add($"L {lane.Key} {lane.Type} {lane.Direction}");
            foreach (NetJunction j in lanes.Junctions)
            {
                lines.Add(string.Format(CultureInfo.InvariantCulture, "J {0:0.00} {1:0.00} {2} {3} {4} {5} {6}",
                    j.Position.x, j.Position.z, j.Control, j.ArmCount, j.TurnCount, j.MovementCount, j.StageCount));
            }

            lines.Add($"T {lanes.Turns.Length} C {lanes.Conflicts.Length}");
            lines.Sort(System.StringComparer.Ordinal);
            return string.Join("\n", lines);
        }

        [Test]
        public void HeldBatchesBuildWhatStreetsBuiltOneAtATimeBuild()
        {
            OsmStreetNetwork town = Town(7, controls: false);
            EntityManager oneByOne = NewWorld("streets one at a time");
            EntityManager batched = NewWorld("held batches");
            Build(oneByOne, town.Pieces, 1, held: false);
            Build(batched, town.Pieces, 23, held: true);

            string expected = Describe(oneByOne);
            Assert.That(expected.Split('\n').Length, Is.GreaterThan(250), "the town is built");
            Assert.That(Describe(batched), Is.EqualTo(expected));
        }

        [Test]
        public void HeldBatchesBuildWhatTheSameBatchesBuiltBefore()
        {
            // OSM's signals and crossings are set at the end of each batch (#566), so batches of another size
            // may set them otherwise; the same batches, held or not, set the same.
            OsmStreetNetwork town = Town(9, controls: true);
            EntityManager before = NewWorld("batches as before");
            EntityManager held = NewWorld("held batches");
            Build(before, town.Pieces, 17, held: false);
            Build(held, town.Pieces, 17, held: true);
            string expected = Describe(before);
            StringAssert.Contains("Signal", expected, "signals were set");
            Assert.That(Describe(held), Is.EqualTo(expected));
        }

        [Test]
        public void TheIndexKeptBetweenBatchesIsDroppedWhenTheRoadsChangeInBetween()
        {
            OsmStreetNetwork town = Town(6, controls: false);
            EntityManager em = NewWorld("kept index");
            EntityManager plain = NewWorld("plain");
            int half = OsmStreetNetwork.NextBatch(town.Pieces, 0, town.Pieces.Count / 2);
            var first = new List<OsmStreetPiece>();
            var second = new List<OsmStreetPiece>();
            for (int i = 0; i < town.Pieces.Count; i++) (i < half ? first : second).Add(town.Pieces[i]);

            // A road built between two batches, outside the index: the next batch must see it.
            Bezier3 extra = Bezier3.Line(new float3(-700f, 0f, -700f), new float3(700f, 0f, 700f));
            foreach (EntityManager world in new[] { em, plain })
            {
                bool keep = world == em;
                new ImportStreetsCommand(first, moreToCome: keep).Apply(world, 1);
                RoadNetworkEditor.BuildRoad(world, extra);
                new ImportStreetsCommand(second, moreToCome: keep).Apply(world, 2);
                new ImportStreetsCommand(new List<OsmStreetPiece>()).Apply(world, 3); // the last batch, empty: releases the hold
                LaneNetworkSystem.Rebuild(world);
            }

            Assert.That(RoadImport.Holding(em), Is.False);
            Assert.That(Describe(em), Is.EqualTo(Describe(plain)));
        }
    }
}
