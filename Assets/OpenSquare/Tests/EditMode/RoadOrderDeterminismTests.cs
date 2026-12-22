using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Road edits give the same saved state whatever the entity indices (#1017):
    /// a host who bulldozed things and a player who joined from a snapshot number
    /// the same entities differently, so new persistent ids, streets and their
    /// names, and the segment a click means must never follow entity indices.
    /// Each world here makes spare entities first and destroys them after its
    /// first road, so the later roads' entities get lower indices than the first's.
    /// </summary>
    public class RoadOrderDeterminismTests
    {
        static readonly SaveSection[] Sections = { new RoadSaveSection(), new JunctionSaveSection(), new StreetNameSaveSection() };

        readonly List<World> m_Worlds = new List<World>();

        [TearDown]
        public void TearDown()
        {
            foreach (World w in m_Worlds)
            {
                if (w.IsCreated) w.Dispose();
            }

            m_Worlds.Clear();
        }

        /// <summary>
        /// A world with <paramref name="holes"/> spare entities made first (0: none).
        /// <see cref="Play"/> destroys them, in an order shuffled by <paramref name="seed"/>,
        /// after the first road: the roads made after that take their low indices.
        /// </summary>
        World NewWorld(int holes, uint seed, List<Entity> spare)
        {
            var world = new World("road order " + m_Worlds.Count);
            m_Worlds.Add(world);
            if (holes == 0) return world;

            EntityManager em = world.EntityManager;
            for (int i = 0; i < holes; i++) spare.Add(em.CreateEntity());
            var random = new Random(seed);
            for (int i = spare.Count - 1; i > 0; i--)
            {
                int j = random.NextInt(i + 1);
                (spare[i], spare[j]) = (spare[j], spare[i]);
            }

            return world;
        }

        static Bezier3 Line(float x0, float z0, float x1, float z1) => Bezier3.Line(new float3(x0, 0f, z0), new float3(x1, 0f, z1));

        /// <summary>
        /// Two parallel roads, then one across both in one go (two crossings, each
        /// taking new ids); an L-shaped road; streets for all of them; then a
        /// bulldoze just outside the L's corner, as near to both of its arms.
        /// Returns whether the two crossed roads' entity indices were in the
        /// other order from their persistent ids.
        /// </summary>
        static bool Play(EntityManager em, List<Entity> spare)
        {
            RoadNetworkEditor.BuildRoad(em, Line(0f, 0f, 300f, 0f));
            foreach (Entity e in spare) em.DestroyEntity(e);   // later entities reuse these lower indices
            RoadNetworkEditor.BuildRoad(em, Line(0f, 100f, 300f, 100f));
            Entity first = RoadNetworkEditor.FindSegment(em, new float3(150f, 0f, 0f), 2f, out _);
            Entity second = RoadNetworkEditor.FindSegment(em, new float3(150f, 0f, 100f), 2f, out _);
            Assert.That(first, Is.Not.EqualTo(Entity.Null));
            Assert.That(second, Is.Not.EqualTo(Entity.Null));
            bool swapped = (first.Index < second.Index) != (PersistentIds.Of(em, first) < PersistentIds.Of(em, second));

            RoadNetworkEditor.BuildRoad(em, Line(150f, -100f, 150f, 200f));
            RoadNetworkEditor.BuildRoad(em, Line(500f, 0f, 600f, 0f));
            RoadNetworkEditor.BuildRoad(em, Line(600f, 0f, 600f, 100f));
            StreetEditor.Assign(em);

            // Outside the corner: as far from the end of one arm as from the end of the other.
            Assert.That(RoadNetworkEditor.Bulldoze(em, new float3(605f, 0f, -5f), 10f), Is.True);
            StreetEditor.Assign(em);
            return swapped;
        }

        static List<SaveChunk> Save(EntityManager em)
        {
            var warnings = new List<string>();
            List<SaveChunk> chunks = WorldSaver.Capture(em, Sections, warnings);
            Assert.That(warnings, Is.Empty);
            return chunks;
        }

        [Test]
        public void TheSameEditsSaveTheSameBytesWhateverTheEntityIndices()
        {
            World plain = NewWorld(0, 0, new List<Entity>());
            Play(plain.EntityManager, new List<Entity>());
            List<SaveChunk> expected = Save(plain.EntityManager);

            bool anySwapped = false;
            for (uint seed = 1; seed <= 8; seed++)
            {
                var spare = new List<Entity>();
                World shuffled = NewWorld(8 * (int)seed, seed, spare);
                anySwapped |= Play(shuffled.EntityManager, spare);
                List<SaveChunk> actual = Save(shuffled.EntityManager);
                Assert.That(actual.Count, Is.EqualTo(expected.Count));
                for (int i = 0; i < expected.Count; i++)
                {
                    Assert.That(actual[i].Id, Is.EqualTo(expected[i].Id));
                    Assert.That(actual[i].Data, Is.EqualTo(expected[i].Data), expected[i].Id + ", shuffle " + seed);
                }
            }

            // The test means something only if some world had the crossed roads' indices the other way round.
            Assume.That(anySwapped, Is.True, "no shuffle put the crossed roads' entity indices out of their persistent-id order");
        }

        static Entity Gallery(EntityManager em, float3 a, float3 b)
        {
            var build = new BuildUtilityGalleryCommand("gallery.standard", a, b, editor: true);
            build.Apply(em, 0);
            Assert.That(build.Built, Is.Not.EqualTo(Entity.Null), build.Reason);
            return build.Built;
        }

        static void BuryLine(EntityManager em, string type, float3 a, float3 b)
        {
            Entity line = UtilityEditor.BuildLine(em, UtilityCatalog.Line(type), a, b, true, out string reason, out _);
            Assert.That(line, Is.Not.EqualTo(Entity.Null), reason);
        }

        /// <summary>
        /// Two galleries, the second made after the spare entities are destroyed (so it takes a
        /// lower index than the first in a shuffled world), then buried lines beside them.
        /// Returns whether the galleries' entity indices were in the other order from their ids.
        /// </summary>
        static bool PlayUnderground(EntityManager em, List<Entity> spare)
        {
            Entity first = Gallery(em, new float3(-300f, 0f, 0f), new float3(-100f, 0f, 0f));
            foreach (Entity e in spare) em.DestroyEntity(e);   // later entities reuse these lower indices
            Entity second = Gallery(em, new float3(100f, 0f, 0f), new float3(300f, 0f, 0f));
            bool swapped = (first.Index < second.Index) != (PersistentIds.Of(em, first) < PersistentIds.Of(em, second));

            BuryLine(em, "water.pipe_100", new float3(-300f, 0f, 200f), new float3(300f, 0f, 200f));
            BuryLine(em, "power.lv_cable", new float3(-300f, 0f, -200f), new float3(300f, 0f, -200f));
            return swapped;
        }

        /// <summary>
        /// Everything the underground index lists, in its order, as bytes: each volume's kind,
        /// owner and envelope, and which owner a line along both galleries is stopped by.
        /// </summary>
        static byte[] Underground(EntityManager em)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream))
            {
                List<UndergroundVolume> volumes = UndergroundIndex.Collect(em);
                w.Write(volumes.Count);
                foreach (UndergroundVolume v in volumes)
                {
                    w.Write((byte)v.Kind);
                    w.Write(v.Owner.Id);
                    w.Write(v.Owner.Detail);
                    foreach (System.Numerics.Vector3 p in new[] { v.A, v.B })
                    {
                        w.Write(p.X);
                        w.Write(p.Y);
                        w.Write(p.Z);
                    }

                    w.Write(v.HalfWidth);
                    w.Write(v.HalfHeight);
                }

                var candidate = new List<UndergroundVolume>
                {
                    new UndergroundVolume(new UndergroundOwner(UndergroundKind.Tunnel, -1), new System.Numerics.Vector3(-400f, 7f, 0f),
                        new System.Numerics.Vector3(400f, 7f, 0f), 6f, 6f),
                };
                ClashVerdict verdict = UndergroundIndex.Judge(em, candidate, UndergroundKind.Tunnel);
                w.Write(verdict.Blocked);
                w.Write((byte)verdict.BlockedBy.Kind);
                w.Write(verdict.BlockedBy.Id);
            }

            return stream.ToArray();
        }

        /// <summary>
        /// The underground index names its owners by persistent id and lists them in that
        /// order (#1077): the same galleries and lines give the same volumes, owners and first
        /// clash whatever entity indices they got.
        /// </summary>
        [Test]
        public void TheUndergroundIsListedTheSameWhateverTheEntityIndices()
        {
            MapSession.Open(new TerrainMap(MapDefinition.Create(2048f, 2048f, 8f), new FlatHeightSource(10f)), "Flat");
            try
            {
                World plain = NewWorld(0, 0, new List<Entity>());
                PlayUnderground(plain.EntityManager, new List<Entity>());
                byte[] expected = Underground(plain.EntityManager);
                Assert.That(UndergroundIndex.Collect(plain.EntityManager).Exists(v => v.Kind == UndergroundKind.Gallery), Is.True);

                bool anySwapped = false;
                for (uint seed = 1; seed <= 4; seed++)
                {
                    var spare = new List<Entity>();
                    World shuffled = NewWorld(8 * (int)seed, seed, spare);
                    anySwapped |= PlayUnderground(shuffled.EntityManager, spare);
                    Assert.That(Underground(shuffled.EntityManager), Is.EqualTo(expected), "shuffle " + seed);
                }

                Assume.That(anySwapped, Is.True, "no shuffle put the galleries' entity indices out of their persistent-id order");
            }
            finally
            {
                MapSession.Close();
                GroundModel.Current = null;
            }
        }

        [Test]
        public void AnOwnerIsNamedByItsPersistentIdNotItsEntityIndex()
        {
            World world = NewWorld(0, 0, new List<Entity>());
            EntityManager em = world.EntityManager;
            for (int i = 0; i < 5; i++) em.CreateEntity();
            Entity e = em.CreateEntity();
            PersistentIds.Assign(em, e);
            Assert.That(UndergroundIndex.OwnerId(em, e), Is.EqualTo((long)PersistentIds.Of(em, e)));
            Assert.That(UndergroundIndex.OwnerId(em, e), Is.Not.EqualTo((long)e.Index));
            Assert.That(UndergroundIndex.OwnerId(em, em.CreateEntity()), Is.LessThan(-1L), "without an id: never a real id, nor a placement's -1");
        }

        [Test]
        public void OfTwoSegmentsAsNearTheLowerKeyIsMeant()
        {
            Assert.That(RoadSpatialGrid.Nearer(1f, 5UL, 1f, 7UL, true), Is.True, "as near: the lower persistent id");
            Assert.That(RoadSpatialGrid.Nearer(1f, 7UL, 1f, 5UL, true), Is.False);
            Assert.That(RoadSpatialGrid.Nearer(0.5f, 7UL, 1f, 5UL, true), Is.True, "nearer wins whatever its id");
            Assert.That(RoadSpatialGrid.Nearer(2f, 7UL, 1f, 5UL, false), Is.True, "the first candidate");
        }
    }
}
