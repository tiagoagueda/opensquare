using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>Where a tunnel's mouth stands and how its line comes to it (#1763): a cutting, or straight into the hillside.</summary>
    public class TunnelMouthPlacingTests
    {
        static readonly TunnelMouthRules Rules = new TunnelMouthRules();

        /// <summary>About how deep each kind of line runs where its bore has its cover, metres: a path, a street, a railway, a fast one, a maglev.</summary>
        static readonly float[] Bores = { 4f, 6.9f, 8.6f, 12.6f, 20.4f };

        sealed class Ground : IGroundModel
        {
            readonly DigClass m_Class;
            public Ground(DigClass c) => m_Class = c;
            public DigClass DigClassAt(float x, float z, float depth) => m_Class;
            public float WaterTableDepth(float x, float z) => 100f;
        }

        /// <summary>A line along x from -100 to 300 m at a height, into ground that rises east; the tunnel is found from the profile's points, 4 m apart, as the simulation finds it.</summary>
        static MouthedRun Line(Func<float, float, float> surface, float from, MouthApproach asked = MouthApproach.Auto, DigMethod? method = null, Func<float, float> height = null,
            Func<float, float, float> water = null, float start = -100f, bool open = true, float skew = 0f)
        {
            height ??= _ => 0f;
            var route = new List<Vector3>();
            for (float s = start; s <= 300f; s += 4f) route.Add(new Vector3(s, height(s), s * skew));
            float[] along = LineTunnelPlanner.Along(route);
            float Deep(int i) => surface(route[i].X, route[i].Z) - route[i].Y;
            int first = Enumerable.Range(0, route.Count).First(i => Deep(i) >= from);
            float mouth = first == 0 ? 0f : along[first - 1] + (along[first] - along[first - 1]) * (from - Deep(first - 1)) / (Deep(first) - Deep(first - 1));
            var runs = new List<(float from, float to)> { (mouth, along[along.Length - 1]) };
            return TunnelMouthPlacing.PlaceAll(route, along, runs, from, asked, MouthApproach.Auto, method, surface, water, Rules, open)[0];
        }

        static Func<float, float, float> Slope(float rise, float top = 60f) => (x, z) => Math.Max(0f, Math.Min(top, x * rise));
        static Func<float, float, float> Cliff(float height) => (x, z) => x > 0f ? height : 0f;

        // ---- the game's pick --------------------------------------------------

        [Test]
        public void ASteepHillsideIsEnteredStraight([ValueSource(nameof(Bores))] float from)
        {
            foreach (float rise in new[] { 0.5f, 1f, 2f })
            {
                MouthedRun run = Line(Slope(rise), from);
                Assert.That(run.Start.Approach, Is.EqualTo(MouthApproach.Straight), $"{from} m deep, slope {rise}");
                Assert.That(run.Start.Problem, Is.Null);
                Assert.That(run.From, Is.EqualTo(100f + 1f / rise).Within(1.1f), "at the hill's foot, a metre under the ground");
                Assert.That(run.Start.BuiltOut, Is.EqualTo((from - 1f) / rise).Within(1.5f), "the cutting there would have been");
                Assert.That(run.Start.FaceSlope, Is.EqualTo(rise).Within(0.1f * rise));
            }
        }

        [Test]
        public void ALowCliffIsACliff([Values(12f, 30f)] float height)
        {
            foreach (float from in Bores.Where(b => b < height))
            {
                MouthedRun run = Line(Cliff(height), from);
                Assert.That(run.Start.Approach, Is.EqualTo(MouthApproach.Straight), $"{from} m deep");
                Assert.That(run.From, Is.EqualTo(100f).Within(1.1f), "at the face");
                Assert.That(run.Start.BuiltOut, Is.LessThan(4f));
                Assert.That(run.Start.FaceSlope, Is.GreaterThan(2f), "the face is judged, not the flat ground beyond it");
            }
        }

        [Test]
        public void OpenGroundGetsACutting([ValueSource(nameof(Bores))] float from)
        {
            // Down a ramp of 6 % into flat ground, and on the level into a gentle rise.
            MouthedRun ramp = Line((x, z) => 0f, from * 0.6f, height: x => -0.06f * Math.Max(0f, x));
            MouthedRun rise = Line(Slope(0.1f), from * 0.6f);
            foreach (MouthedRun run in new[] { ramp, rise })
            {
                Assert.That(run.Start.Approach, Is.EqualTo(MouthApproach.Cutting));
                Assert.That(run.Start.Depth, Is.EqualTo(from * 0.6f).Within(0.05f), "where the bore has its cover");
                Assert.That(run.Start.BuiltOut, Is.EqualTo(0f));
                Assert.That(run.Start.Refusal, Is.EqualTo(TunnelMouthPlacing.TooFlat));
            }
        }

        [Test]
        public void TheRuleDoesNotAskWhatTheGroundIs()
        {
            // The dig method only says how far the box may stand out: 40 m before a bore, 60 m before a box all the way.
            const float Rise = 0.3f, From = 16f;
            Assert.That(Line(Slope(Rise), From, MouthApproach.Straight, DigMethod.TunnelBoring).Start.Problem, Is.EqualTo(TunnelMouthPlacing.TooLong));
            Assert.That(Line(Slope(Rise), From, MouthApproach.Straight, DigMethod.DrillAndBlast).Start.Problem, Is.EqualTo(TunnelMouthPlacing.TooLong));
            Assert.That(Line(Slope(Rise), From, MouthApproach.Straight, DigMethod.CutAndCover).Start.Approach, Is.EqualTo(MouthApproach.Straight));
        }

        // ---- the player's switch ----------------------------------------------

        [Test]
        public void ThePlayerMayTurnItEitherWay()
        {
            MouthedRun cut = Line(Slope(1f), 8.6f, MouthApproach.Cutting);
            Assert.That(cut.Start.Approach, Is.EqualTo(MouthApproach.Cutting));
            Assert.That(cut.Start.Problem, Is.Null);
            Assert.That(cut.From, Is.EqualTo(108.6f).Within(0.1f));

            // One in three is too gentle for the game, not for the player.
            Assert.That(Line(Slope(0.33f), 8.6f).Start.Approach, Is.EqualTo(MouthApproach.Cutting));
            MouthedRun straight = Line(Slope(0.33f), 8.6f, MouthApproach.Straight);
            Assert.That(straight.Start.Approach, Is.EqualTo(MouthApproach.Straight));
            Assert.That(straight.Start.BuiltOut, Is.EqualTo(23f).Within(1.5f));
        }

        [Test]
        public void WhatTheGroundCannotGiveIsRefusedWithTheReason()
        {
            void Refused(MouthedRun run, string why)
            {
                Assert.That(run.Start.Problem, Is.EqualTo(why));
                Assert.That(run.Start.Approach, Is.EqualTo(MouthApproach.Cutting), "it stays in its cutting");
            }

            Refused(Line(Slope(0.1f), 6f, MouthApproach.Straight), TunnelMouthPlacing.TooFlat);
            Refused(Line((x, z) => Math.Max(0f, x * 0.3f + z), 6f, MouthApproach.Straight), TunnelMouthPlacing.TooSkew);
            Refused(Line(Slope(0.26f), 20.4f, MouthApproach.Straight), TunnelMouthPlacing.TooLong);
            Refused(Line(Slope(1f), 8.6f, MouthApproach.Straight, start: 4f, open: false), TunnelMouthPlacing.NoRoom);
            Refused(Line(Slope(1f), 8.6f, MouthApproach.Straight, height: _ => -4f, water: (x, z) => x < 2f ? 0.5f : float.NaN), TunnelMouthPlacing.InWater);
        }

        [Test]
        public void ALineAlongTheHillsideKeepsItsCutting()
        {
            // The ground rises 1:1 eastwards and as much, or twice as much, to the north: across the line.
            Assert.That(Line((x, z) => Math.Max(0f, x + z * 0.9f), 8.6f).Start.Approach, Is.EqualTo(MouthApproach.Straight), "met at 45 degrees");
            Assert.That(Line((x, z) => Math.Max(0f, x + z * 1.6f), 8.6f).Start.Approach, Is.EqualTo(MouthApproach.Cutting), "too skew for the game");
            Assert.That(Line((x, z) => Math.Max(0f, x + z * 1.6f), 8.6f, MouthApproach.Straight).Start.Approach, Is.EqualTo(MouthApproach.Straight), "not for the player");
        }

        [Test]
        public void TwoTunnelsLeaveARoadBetweenThem()
        {
            // A narrow valley with steep sides, 14 m wide at its floor: both mouths would stand at its feet.
            float Valley(float x, float z) => Math.Max(0f, Math.Abs(x) - 3f) * 2f;
            var route = new List<Vector3>();
            for (float s = -100f; s <= 100f; s += 4f) route.Add(new Vector3(s, 0f, 0f));
            float[] along = LineTunnelPlanner.Along(route);
            var runs = new List<(float from, float to)> { (0f, 92.7f), (107.3f, 200f) };
            List<MouthedRun> placed = TunnelMouthPlacing.PlaceAll(route, along, runs, 8.6f, MouthApproach.Auto, MouthApproach.Auto, null, Valley, null, Rules);
            Assert.That(placed[1].From - placed[0].To, Is.GreaterThanOrEqualTo(TunnelMouthPlacing.LeastGap - 0.01f));
            Assert.That(placed[0].Start.Approach, Is.EqualTo(MouthApproach.Auto), "it goes on underground there");
            Assert.That(placed[0].To, Is.GreaterThanOrEqualTo(92.7f));
            Assert.That(placed[1].From, Is.LessThanOrEqualTo(107.3f));
        }

        // ---- the numbers, the wish ----------------------------------------------

        [Test]
        public void EveryNumberHasItsKey()
        {
            var rules = new TunnelMouthRules();
            foreach (string key in TunnelMouthRules.Keys)
            {
                Assert.That(rules.Set(key, 3.0), Is.True, key);
                Assert.That(rules.Get(key), Is.EqualTo(3.0), key);
                Assert.That(rules.Set(key, -1.0), Is.False, key);
            }

            Assert.That(rules.Set("straight", 1.0), Is.False);
            Assert.That(rules.Set("cover", double.NaN), Is.False);
            TunnelMouthRules copy = rules.Clone();
            copy.Set("cover", 2.0);
            Assert.That(rules.Cover, Is.EqualTo(3f));
            Assert.That(new TunnelRules().Clone().Mouths.StraightFrom, Is.EqualTo(0.5f));

            // The game never goes in where the player may not.
            rules.Set("straight_least", 9.0);
            Assert.That(rules.StraightLeast, Is.EqualTo(rules.StraightFrom));
        }

        [Test]
        public void TheWishIsKeptAndOlderOnesLeaveItToTheGame()
        {
            var wish = new TunnelWish { ApproachStart = MouthApproach.Straight, ApproachEnd = MouthApproach.Cutting };
            Assert.That(wish.Same(default), Is.False);
            using var stream = new MemoryStream();
            using (var o = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) wish.Write(o);
            byte[] bytes = stream.ToArray();
            TunnelWish back = TunnelWish.Read(new BinaryReader(new MemoryStream(bytes)));
            Assert.That(back.Same(wish), Is.True);

            byte[] old = bytes.Take(bytes.Length - 3).ToArray();   // without what layout 4 adds: the ways to the two mouths and the ramps
            old[0] = 3;
            TunnelWish read = TunnelWish.Read(new BinaryReader(new MemoryStream(old)));
            Assert.That((read.ApproachStart, read.ApproachEnd), Is.EqualTo((MouthApproach.Auto, MouthApproach.Auto)));
            bytes[bytes.Length - 2] = 77;
            Assert.That(TunnelWish.Read(new BinaryReader(new MemoryStream(bytes))).ApproachEnd, Is.EqualTo(MouthApproach.Auto), "one this game does not know");
        }

        // ---- the entrance and the digging ----------------------------------------

        static TunnelDesign Design(DigClass ground, MouthPlace mouth, TunnelUse use = TunnelUse.MainLine, TunnelWish wish = default)
        {
            Func<float, float, float> surface = Slope(1f);
            var route = new List<Vector3>();
            for (float s = mouth.Approach == MouthApproach.Straight ? 1f : 8.6f; s <= 600f; s += 5f) route.Add(new Vector3(s, 0f, 0f));
            return TunnelDesigner.Design(route, (shape, c) => TunnelProfiles.Rail(RailKind.Heavy, 2, Electrification.Overhead, RailRules.StandardGaugeMm, shape, TunnelLayout.SingleBore, 600f, c, RailRules.Default(), new TunnelRules()),
                null, true, false, false, new Ground(ground), surface, null, new DigRates(), new TunnelRules(), use, 100f, wish, joinedEnd: true, mouthStart: mouth);
        }

        [Test]
        public void TheStraightMouthIsDugAndFittedAsOne()
        {
            var straight = new MouthPlace { Approach = MouthApproach.Straight, BuiltOut = 7.6f, FaceSlope = 1f };
            foreach (DigClass ground in new[] { DigClass.Soil, DigClass.HardRock })
            {
                TunnelDesign d = Design(ground, straight);
                Assert.That(d.Problem, Is.Null, ground.ToString());
                Assert.That(d.Method, Is.Not.EqualTo(DigMethod.CutAndCover), "the metres outside the hill are no reason to dig it all up");
                Assert.That(d.Equipment.PortalStart, Is.EqualTo(ground == DigClass.Soil ? TunnelPortalKind.Headwall : TunnelPortalKind.CliffFace));
                Assert.That(d.CostCents, Is.GreaterThan(0));
            }

            Assert.That(Design(DigClass.Soil, straight, wish: new TunnelWish { PortalStart = TunnelPortalKind.CliffFace }).Equipment.PortalStart, Is.EqualTo(TunnelPortalKind.CliffFace), "in soil by the player's choice");
        }

        [Test]
        public void ALowRockFaceIsACliffForTheEntrance([Values(12f, 30f)] float height)
        {
            var route = new List<Vector3>();
            for (float s = 1f; s <= 600f; s += 5f) route.Add(new Vector3(s, 0f, 0f));
            TunnelDesign d = TunnelDesigner.Design(route, (shape, c) => TunnelProfiles.Rail(RailKind.LightRail, 2, Electrification.Overhead, RailRules.StandardGaugeMm, shape, TunnelLayout.SingleBore, 600f, c, RailRules.Default(), new TunnelRules()),
                DigMethod.DrillAndBlast, true, false, false, new Ground(DigClass.HardRock), Cliff(height), null, new DigRates(), new TunnelRules(), TunnelUse.LightRail, 50f, default, joinedEnd: true);
            Assert.That(d.Equipment.PortalStart, Is.EqualTo(TunnelPortalKind.CliffFace));
        }

        [Test]
        public void StreetsAndVacuumTubesHaveTheirEntrances()
        {
            foreach (TunnelUse use in new[] { TunnelUse.Road, TunnelUse.BusRoad, TunnelUse.Tram, TunnelUse.LightRail }) Assert.That(TunnelPortals.Allows(use, TunnelPortalKind.StreetRamp), Is.True, use.ToString());
            Assert.That(TunnelPortals.Allows(TunnelUse.HighSpeed, TunnelPortalKind.StreetRamp), Is.False);
            foreach (TunnelPortalKind kind in new[] { TunnelPortalKind.TubeCollar, TunnelPortalKind.CliffFace, TunnelPortalKind.Sloped, TunnelPortalKind.OpenBox })
            {
                Assert.That(TunnelPortals.Allows(TunnelUse.VacuumTube, kind), Is.True, kind.ToString());
            }

            Assert.That(TunnelPortals.Allows(TunnelUse.VacuumTube, TunnelPortalKind.Hood), Is.False);
            Assert.That(TunnelPortals.Allows(TunnelUse.VacuumTube, TunnelPortalKind.Arch), Is.False);
            Assert.That(TunnelPortals.Suggested(new PortalSite { Use = TunnelUse.VacuumTube, Ground = DigClass.HardRock, GroundSlope = 3f }), Is.EqualTo(TunnelPortalKind.TubeCollar));
            Assert.That(TunnelPortals.Suggested(new PortalSite { Use = TunnelUse.VacuumTube, Ground = DigClass.HardRock, GroundSlope = 3f, Straight = true }), Is.EqualTo(TunnelPortalKind.CliffFace));

            // A ramp in the street comes with its cutting, unless the player says otherwise.
            Assert.That(TunnelPortals.ApproachFor(MouthApproach.Auto, TunnelPortalKind.StreetRamp, false), Is.EqualTo(MouthApproach.Cutting));
            Assert.That(TunnelPortals.ApproachFor(MouthApproach.Auto, TunnelPortalKind.Auto, true), Is.EqualTo(MouthApproach.Cutting));
            Assert.That(TunnelPortals.ApproachFor(MouthApproach.Straight, TunnelPortalKind.OpenBox, false), Is.EqualTo(MouthApproach.Straight));
            Assert.That(TunnelPortals.ApproachFor(MouthApproach.Auto, TunnelPortalKind.Headwall, false), Is.EqualTo(MouthApproach.Auto));
        }

        [Test]
        public void EveryEntranceIsDrawnStandingInAHillside([Values] bool seal)
        {
            foreach (TunnelPortalKind kind in Enum.GetValues(typeof(TunnelPortalKind)))
            {
                if (kind == TunnelPortalKind.Auto) continue;
                TunnelMesh Mesh()
                {
                    var site = new EntranceSite { Kind = kind, Hood = 30f, ClearHalf = 4f, Straight = true, Sealed = seal, Ground = (x, z) => Math.Max(0f, z + 1f) };
                    site.Openings.Add(new EntranceOpening { Outline = BoreOutline.Box(10f, 6f, -0.3f), Lining = 0.4f, Floor = -0.15f });
                    var mesh = new TunnelMesh();
                    TunnelEntrances.Build(site, mesh);
                    return mesh;
                }

                TunnelMesh drawn = Mesh();
                Assert.That(drawn.Vertices.Count, Is.GreaterThan(0), kind.ToString());
                foreach (Vector3 v in drawn.Vertices) Assert.That(float.IsFinite(v.X + v.Y + v.Z), Is.True, kind.ToString());
                if (seal) Assert.That(drawn.Triangles[(int)TunnelPart.Steel].Count, Is.GreaterThan(0), $"{kind}: the ring a vacuum tube passes");
            }
        }

        // ---- works on a built mouth ------------------------------------------------

        [Test]
        public void ChangingAMouthCostsWhatIsBuiltAndTakesDaysByItsLength()
        {
            var rules = new TunnelRules();
            var rates = new DigRates();
            long eight = TunnelMouthWorks.CostCents(rules, rates, TunnelUse.MainLine, true, 8f, 12f, 9f, 1_000_000, 50_000_000);
            long thirty = TunnelMouthWorks.CostCents(rules, rates, TunnelUse.MainLine, true, 30f, 12f, 9f, 1_000_000, 50_000_000);
            long down = TunnelMouthWorks.CostCents(rules, rates, TunnelUse.MainLine, false, 30f, 12f, 9f, 1_000_000, 50_000_000);
            Assert.That(thirty, Is.GreaterThan(eight));
            Assert.That(down, Is.LessThan(thirty), "taking the box down is cheaper than building it");
            Assert.That(TunnelMouthWorks.CostCents(rules, rates, TunnelUse.Road, true, 0f, 12f, 9f, 0, 1_000), Is.EqualTo(1_250), "the entrance, and a quarter more beside the traffic");
            Assert.That(TunnelMouthWorks.Days(rules, 0f), Is.EqualTo(60));
            Assert.That(TunnelMouthWorks.Days(rules, 30f), Is.EqualTo(120));
        }
    }
}
