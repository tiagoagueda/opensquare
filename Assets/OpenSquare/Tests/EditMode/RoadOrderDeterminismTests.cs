using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Simulation.Roads;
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
