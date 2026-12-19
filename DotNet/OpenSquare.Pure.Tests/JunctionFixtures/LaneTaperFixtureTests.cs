using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Tests.JunctionFixtures
{
    /// <summary>
    /// The lane drop and the lane gain of the junction fixtures (#1242) as tapers (#1251): the A9 at Alverca going
    /// from four lanes to three (its right lane merges left) and the A1 at Vila Franca going from three to four. The
    /// wider piece tapers to the other's strips at its kerb side, and cars on the lane that ends change lanes before
    /// the node.
    /// </summary>
    [TestFixture]
    public class LaneTaperFixtureTests
    {
        const string Drop = "lanedrop-a9-alverca", Gain = "lanegain-a1-vila-franca";
        const long DropNode = 26236467, GainNode = 4009623111;

        /// <summary>The built node at OSM's node, and the segments meeting there.</summary>
        static (int node, List<int> segments) At(ImportedJunction j, long osmNode)
        {
            foreach ((long id, System.Numerics.Vector2 at, int _) in j.OsmJoins())
            {
                if (id != osmNode) continue;
                int n = j.NodeNear(at, ImportedJunction.PlacedSnap); // junctions move with lanes laid on the OSM line (#1252)
                var segments = new List<int>();
                for (int s = 0; s < j.Input.Segments.Count; s++)
                {
                    if (j.Input.Segments[s].Start == n || j.Input.Segments[s].End == n) segments.Add(s);
                }

                return (n, segments);
            }

            return (-1, new List<int>());
        }

        /// <summary>The taper the drawing makes at the node: the wider piece's section with the other's turned into its frame.</summary>
        static (LaneTaper plan, CrossSection wide) Plan(ImportedJunction j, long osmNode)
        {
            (int n, List<int> segments) = At(j, osmNode);
            Assert.That(segments, Has.Count.EqualTo(2), "two pieces meet");
            NetworkInput.Segment a = j.Input.Segments[segments[0]], b = j.Input.Segments[segments[1]];
            if (a.Section.Lanes.Count < b.Section.Lanes.Count) (a, b) = (b, a);
            Assert.That(LaneTaper.Applies(a.Section, b.Section), Is.True, "both imported motorway");
            bool aAtStart = a.Start == n, bAtStart = b.Start == n;
            CrossSection narrow = aAtStart == bAtStart ? b.Section.Reversed() : b.Section;
            return (LaneTaper.Plan(a.Section, narrow, TrafficSide.Right), a.Section);
        }

        [TestCase(Drop, DropNode)]
        [TestCase(Gain, GainNode)]
        public void TheWiderPieceTapersAtItsKerbSide(string fixture, long osmNode)
        {
            (LaneTaper plan, CrossSection wide) = Plan(ImportedJunction.Of(fixture), osmNode);
            Assert.That(plan, Is.Not.Null, "a taper is drawn");
            Assert.That(plan.EndsCount, Is.EqualTo(1));
            Assert.That(plan.Length, Is.GreaterThan(JunctionPlate.TaperPerOffset * plan.Shift), "longer than a plain in-line joint's");
            // The lane that ends is the one nearest the kerb of its way: the right of the way it runs, traffic keeping right.
            LaneDirection way = wide.Lanes[plan.EndsFrom].Direction;
            int kerbLane = Enumerable.Range(0, wide.Lanes.Count).Where(i => wide.Lanes[i].Type == LaneType.Driving && wide.Lanes[i].Direction == way)
                .OrderBy(i => way == LaneDirection.Forward ? -i : i).First();
            Assert.That(plan.EndsFrom, Is.EqualTo(kerbLane));
        }

        static int JunctionOf(ImportedJunction j, int node)
        {
            float3 p = j.Input.Nodes[node].Position;
            for (int k = 0; k < j.Lanes.Junctions.Length; k++)
            {
                if (math.distance(j.Lanes.Junctions[k].Position.xz, p.xz) < 0.5f) return k;
            }

            return -1;
        }

        [Test]
        public void TheDroppedLaneMergesBeforeTheNode()
        {
            ImportedJunction j = ImportedJunction.Of(Drop);
            int junction = JunctionOf(j, At(j, DropNode).node);
            Assert.That(junction, Is.GreaterThanOrEqualTo(0));
            List<NetTurn> ends = j.Lanes.Turns.Where(t => t.Junction == junction && t.LaneEnds).ToList();
            Assert.That(ends, Has.Count.EqualTo(1), "one lane ends");

            // A car on the lane that ends, from where it starts, changes lanes on the way rather than merge at the node.
            int dropped = j.TrafficLaneOf[ends[0].From];
            Lane lane = j.Traffic.Lanes[dropped];
            Assert.That(lane.Length, Is.GreaterThan(60f), "room to change lanes on the way");
            var finder = new Pathfinder(j.Traffic);
            int routed = 0;
            foreach (Turn on in j.Traffic.Turns.Where(t => t.Intersection == lane.To && !t.IsWalking && !t.LaneEnds))
            {
                Route route = finder.Find(TravelMode.Car, 30f, dropped, 0f, on.ToLane, j.Traffic.Lanes[on.ToLane].Length);
                Assert.That(route, Is.Not.Null, "a car through");
                bool atNode = route.Steps.Any(s => j.Traffic.IsTurnTraversable(s.Traversable) && j.Traffic.Turns[j.Traffic.TurnOf(s.Traversable)].LaneEnds);
                Assert.That(atNode, Is.False, "merges along the taper, not at the node");
                routed++;
            }

            Assert.That(routed, Is.GreaterThan(0));
        }

        [Test]
        public void AGainedLaneEndsNothing()
        {
            ImportedJunction j = ImportedJunction.Of(Gain);
            int junction = JunctionOf(j, At(j, GainNode).node);
            Assert.That(junction, Is.GreaterThanOrEqualTo(0));
            Assert.That(j.Lanes.Turns.Any(t => t.Junction == junction && t.LaneEnds), Is.False);
        }
    }
}
