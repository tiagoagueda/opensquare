using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Roundabouts and slip roads below ground (#1679): which stand where, their shape, what they take, and their outlines.</summary>
    public class RoundaboutCavernsTests
    {
        sealed class Ground : IGroundModel
        {
            readonly float m_Soil;
            public Ground(float soil) => m_Soil = soil;
            public DigClass DigClassAt(float x, float z, float depth) => depth < m_Soil ? DigClass.Soil : DigClass.HardRock;
            public float WaterTableDepth(float x, float z) => 5f;
        }

        const float Surface = 100f;

        /// <summary>The single-lane design: 36 m across, its island 10 m in radius, its walkway 2.5 m.</summary>
        static RingBrief Brief(float depth, bool fromSurface = false, float tunnel = 2000f) => new RingBrief
        {
            Centre = new Vector3(0f, Surface - depth, 0f), IslandRadius = 10f, OuterRadius = 20.5f, Height = 8f, CentreAbove = 2.8f,
            RingLength = 2f * (float)Math.PI * 15f, TunnelLength = tunnel, FromSurface = fromSurface, MinCover = 2f,
        };

        static RingCavern Plan(RingBrief b, float soil, float water = float.NaN) =>
            RoundaboutCaverns.Plan(b, new Ground(soil), (x, z) => Surface, (x, z) => water);

        [Test]
        public void InRockItIsACavernRoundAPillar()
        {
            RingCavern ring = Plan(Brief(60f), soil: 8f);
            Assert.That(ring.Problem, Is.Null);
            Assert.That(ring.Chamber.Kind, Is.EqualTo(ChamberKind.Cavern));
            Assert.That(ring.Chamber.Core, Is.EqualTo(ChamberCore.RockPillar));
            Assert.That(ring.Method, Is.EqualTo(DigMethod.DrillAndBlast));
            Assert.That(ring.Chamber.Covers(Vector2.Zero), Is.False, "the pillar stands");
            Assert.That(ring.Chamber.Covers(new Vector2(15f, 0f)), Is.True, "the road runs round it");
            Assert.That(ring.Chamber.Covers(new Vector2(25f, 0f)), Is.False);
            Assert.That(ring.Price.CostCents, Is.GreaterThan(0));
            Assert.That(ring.JetFanPairs, Is.EqualTo(1), "a long tunnel's fans go on round the ring");
            Assert.That(ring.ExitShafts, Is.Zero, "too deep for stairs");
            Assert.That(ring.EscapeGallery, Is.GreaterThan(90f));
            Assert.That(ring.UpkeepPerYearCents, Is.GreaterThan(0));
        }

        [Test]
        public void NearTheSurfaceInSoilItIsABox()
        {
            RingCavern ring = Plan(Brief(12f), soil: 50f);
            Assert.That(ring.Problem, Is.Null);
            Assert.That(ring.Chamber.Kind, Is.EqualTo(ChamberKind.Box));
            Assert.That(ring.Chamber.Core, Is.EqualTo(ChamberCore.Island));
            Assert.That(ring.Method, Is.EqualTo(DigMethod.CutAndCover));
            Assert.That(ring.ExitShafts, Is.EqualTo(1));

            RingBrief small = Brief(12f);
            small.IslandRadius = 6f;
            RingCavern compact = Plan(small, soil: 50f);
            Assert.That(compact.Chamber.Core, Is.EqualTo(ChamberCore.Columns), "a small island is not worth leaving");
            Assert.That(compact.Chamber.Covers(Vector2.Zero), Is.True, "dug out whole");
            Assert.That(RoundaboutCaverns.Columns(compact.Chamber).Count, Is.GreaterThanOrEqualTo(3));
        }

        [Test]
        public void BetweenTunnelsDugFromTheSurfaceItIsABoxEvenInRock()
        {
            Assert.That(Plan(Brief(15f, fromSurface: true), soil: 0f).Chamber.Kind, Is.EqualTo(ChamberKind.Box));
        }

        [Test]
        public void ItSaysWhyItCannotStand()
        {
            string soft = Plan(Brief(60f), soil: 200f).Problem, shallow = Plan(Brief(7f), soil: 200f).Problem;
            string sea = Plan(Brief(25f), soil: 0f, water: Surface + 40f).Problem;
            Assert.That(soft, Does.Contain("soft"));
            Assert.That(shallow, Does.Contain("too little ground"));
            Assert.That(sea, Does.Contain("Under water"));
            Assert.That(Plan(Brief(60f), soil: 5f, water: Surface + 40f).Problem, Is.Null, "deep in rock under the sea, as in the Faroe Islands");
        }

        [Test]
        public void ItsPartsMakeARingInTheUndergroundIndex()
        {
            RingCavern ring = Plan(Brief(60f), soil: 0f);
            var volumes = new List<UndergroundVolume>();
            ring.Chamber.Volumes(UndergroundKind.Tunnel, 7, volumes);
            Assert.That(volumes.Count, Is.EqualTo(RoundaboutCaverns.Pieces));
            Assert.That(volumes.All(v => v.Owner.Id == 7 && TunnelJunctions.IsRing(v.Owner.Detail)), Is.True);
            Assert.That(TunnelJunctions.IsChamber(volumes[0].Owner.Detail, out ChamberKind kind), Is.True);
            Assert.That(kind, Is.EqualTo(ChamberKind.Cavern));

            // Something through the pillar's middle does not touch it; something across the road does.
            var post = UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.Foundation, 1), 0f, 0f, Vector2.UnitY, 4f, 4f, 60f, 20f);
            Assert.That(ClashCheck.Find(volumes, new[] { post }), Is.Empty);
            for (int a = 0; a < 360; a += 5)
            {
                float x = 15f * (float)Math.Cos(a * Math.PI / 180.0), z = 15f * (float)Math.Sin(a * Math.PI / 180.0);
                var pile = UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.Foundation, 1), x, z, Vector2.UnitY, 1f, 1f, 60f, 20f);
                Assert.That(ClashCheck.Find(volumes, new[] { pile }), Is.Not.Empty, $"at {a} degrees");
            }
        }

        [Test]
        public void ItsOutlineHasThePillarAndTheOpenings()
        {
            JunctionChamber ring = Plan(Brief(60f), soil: 0f).Chamber;
            ChamberOutline o = ChamberOutlines.Of(ring);
            Assert.That(o.Outer.Count, Is.EqualTo(ChamberOutlines.RingPoints));
            Assert.That(o.Inner.Count, Is.EqualTo(ChamberOutlines.RingPoints));
            Assert.That(o.Floor, Is.LessThan(o.Springing));
            Assert.That(o.Springing, Is.LessThan(o.Roof));

            var arm = new ChamberArm { Direction = Vector2.UnitX, HalfWidth = 6f, Height = 8f, CentreAbove = 2.8f };
            var node = new Vector2(15.25f, 0f);
            float reach = ChamberOutlines.RingReach(ring, node, arm.Direction);
            Assert.That(node.X + reach, Is.EqualTo(ring.OuterRadius).Within(0.01f), "the tube starts at the outer wall");
            var all = new List<CavernShell.Quad>();
            var pierced = new List<CavernShell.Quad>();
            ChamberOutlines.RingFaces(ring, null, all);
            ChamberOutlines.RingFaces(ring, new[] { ChamberOutlines.RingOpening(ring, node, arm, 40f) }, pierced);
            static float Wall(List<CavernShell.Quad> faces, float outer) => faces
                .Where(q => Math.Abs(new Vector2(q.A.X, q.A.Z).Length() - outer) < 0.01f && Math.Abs(new Vector2(q.C.X, q.C.Z).Length() - outer) < 0.01f)
                .Sum(q => q.C.Y - q.A.Y);
            Assert.That(Wall(pierced, ring.OuterRadius), Is.LessThan(Wall(all, ring.OuterRadius) - 10f), "the wall is open where the tunnel comes in");
        }

        static Vector2[] Bend(float radius, float length)
        {
            // Leaves along +x and bends towards +z.
            var points = new List<Vector2>();
            for (float s = 0f; s <= length; s += 5f) points.Add(new Vector2(radius * (float)Math.Sin(s / radius), radius * (1f - (float)Math.Cos(s / radius))));
            return points.ToArray();
        }

        static List<ChamberArm> SlipRoad(bool fromSurface = false) => new List<ChamberArm>
        {
            new ChamberArm { Direction = -Vector2.UnitX, HalfWidth = 6f, Height = 8f, CentreAbove = 3f, MaxReach = 200f, Path = new[] { Vector2.Zero, new Vector2(-400f, 0f) } },
            new ChamberArm { Direction = Vector2.UnitX, HalfWidth = 6f, Height = 8f, CentreAbove = 3f, MaxReach = 200f, FromSurface = fromSurface, Path = new[] { Vector2.Zero, new Vector2(400f, 0f) } },
            new ChamberArm { Direction = Vector2.UnitX, HalfWidth = 4f, Height = 8f, CentreAbove = 3f, MaxReach = 200f, Path = Bend(400f, 300f) },
        };

        [Test]
        public void ASlipRoadsCavernNarrowsUntilTheTubesPart()
        {
            List<ChamberArm> arms = SlipRoad();
            JunctionChamber c = TunnelJunctions.Plan(new Vector3(0f, -30f, 0f), arms);
            Assert.That(c.Kind, Is.EqualTo(ChamberKind.Cavern));
            Assert.That(c.Slices, Is.Not.Null);
            Assert.That(c.Reach[0], Is.Zero, "the tunnel comes straight in");
            Assert.That(c.Reach[1], Is.EqualTo(c.Reach[2]));

            // The middle lines are x²/2r apart: the walls part after about sqrt(2 * 400 * 11) = 94 m.
            Assert.That(c.Reach[1], Is.EqualTo(94f).Within(4f));
            Assert.That(c.Slices.First().HalfWidth, Is.LessThan(c.Slices.Last().HalfWidth), "it widens as they part");
            Assert.That(c.Covers(new Vector2(5f, 9f)), Is.False, "narrow at the node");
            ChamberPrice price = TunnelJunctions.Price(c, arms, DigClass.SoftRock, 36f);
            Assert.That(price.CostCents, Is.GreaterThan(0));
            Assert.That(TunnelJunctions.Price(c, arms, DigClass.SoftRock, 36f, c).CostCents, Is.Zero, "built already");
            ChamberOutline o = ChamberOutlines.Of(c, -30f, arms);
            Assert.That(o.Outer.Count, Is.EqualTo((c.Slices.Length + 1) * 2));
            Assert.That(o.Openings.Count, Is.EqualTo(3));
            Assert.That(TunnelJunctions.Plan(new Vector3(0f, -30f, 0f), SlipRoad(true)).Kind, Is.EqualTo(ChamberKind.Box));
        }

        [Test]
        public void WithoutTheirLinesOrAtAWideAngleItIsTheRectangleAsBefore()
        {
            List<ChamberArm> arms = SlipRoad();
            ChamberArm side = arms[2];
            side.Direction = Vector2.UnitY;
            side.Path = new[] { Vector2.Zero, new Vector2(0f, 300f) };
            arms[2] = side;
            JunctionChamber c = TunnelJunctions.Plan(Vector3.Zero, arms);
            Assert.That(c.Exists, Is.True);
            Assert.That(c.Slices, Is.Null);
        }
    }
}
