using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Underground;

namespace OpenSquare.Tests
{
    /// <summary>
    /// What a bridge keeps below ground (issue #1686): where one built with the road and rail tools stands, how large
    /// and deep its foundations are (<see cref="BridgeFoundations"/>), and that new works are refused in a foundation,
    /// a built bridge's or a placed one's (<see cref="AssetUnderground"/>), and pass between two or below them.
    /// </summary>
    public class BridgeFoundationTests
    {
        static readonly BridgeStand Dry = new BridgeStand(8f, false), Wet = new BridgeStand(12f, true);

        static BridgeFoundationSize Size(BridgeSupport support, float width, float span, BridgeStand stand, bool rail = false) =>
            BridgeFoundations.Size(support, width, span, stand, rail, BridgeFoundations.IsSpread(width, span, stand, rail));

        static List<BridgeFooting> Footings(params BridgeSpan[] spans)
        {
            var list = new List<BridgeFooting>();
            BridgeFoundations.Footings(spans, list);
            return list;
        }

        // ------------------------------------------------------------------ sizes, against docs/design/UNDERGROUND.md

        // What the rules give for the commonest bridges, and for the real ones they were checked against.
        [TestCase(BridgeSupport.Pier, 10f, 30f, false, false, 8f, 5f, 2.5f, TestName = "Two-lane road viaduct")]
        [TestCase(BridgeSupport.Pier, 25f, 30f, false, false, 17f, 5f, 21f, TestName = "Wide road viaduct")]
        [TestCase(BridgeSupport.Pier, 12f, 30f, false, true, 9f, 5f, 21f, TestName = "Double-track railway")]
        [TestCase(BridgeSupport.Pier, 8f, 30f, false, true, 8f, 5f, 21f, TestName = "Tram viaduct")]
        [TestCase(BridgeSupport.Pier, 13f, 100f, true, false, 18f, 12f, 33f, TestName = "Girder over a river")]
        [TestCase(BridgeSupport.Tower, 15f, 300f, false, false, 25f, 19f, 26f, TestName = "Cable-stayed tower")]
        [TestCase(BridgeSupport.Tower, 15f, 600f, false, false, 34f, 28f, 32f, TestName = "Suspension tower")]
        [TestCase(BridgeSupport.Anchorage, 15f, 600f, false, false, 36f, 45f, 27f, TestName = "Suspension anchorage")]
        [TestCase(BridgeSupport.Springing, 14f, 150f, false, false, 26f, 12f, 9f, TestName = "Arch springing")]
        [TestCase(BridgeSupport.Pier, 14.3f, 36.6f, false, false, 11f, 6f, 22f, TestName = "FHWA steel example")]
        [TestCase(BridgeSupport.Pier, 16.9f, 33.5f, false, false, 12f, 5f, 21f, TestName = "FHWA concrete example")]
        [TestCase(BridgeSupport.Pier, 12.8f, 75f, false, false, 14f, 10f, 26f, TestName = "Altwies viaduct")]
        [TestCase(BridgeSupport.Movable, 45f, 110f, true, false, 49f, 17f, 34f, TestName = "Chaban-Delmas lift bridge")]
        [TestCase(BridgeSupport.Pivot, 10.4f, 76f, true, false, 10.4f, 10.4f, 31f, TestName = "Tacoma swing bridge's pivot pier")]
        [TestCase(BridgeSupport.Springing, 14f, 384f, false, true, 37f, 23f, 16f, TestName = "Almonte arch")]
        [TestCase(BridgeSupport.Abutment, 14.3f, 36.6f, false, false, 14.3f, 4f, 13f, TestName = "FHWA steel example's abutment")]
        [TestCase(BridgeSupport.Monorail, 6f, 30f, false, true, 4.5f, 4.5f, 15f, TestName = "Monorail pier")]
        [TestCase(BridgeSupport.Monorail, 6f, 30f, true, true, 4.5f, 4.5f, 20f, TestName = "Monorail pier in water")]
        public void ASupportsFoundationFollowsTheRules(BridgeSupport support, float width, float span, bool water, bool rail, float across, float along, float deep)
        {
            BridgeFoundationSize s = Size(support, width, span, water ? Wet : Dry, rail);
            Assert.That(s.Across, Is.EqualTo(across).Within(0.65f), "across");
            Assert.That(s.Along, Is.EqualTo(along).Within(0.75f), "along");
            Assert.That(s.Depth, Is.EqualTo(deep).Within(0.65f), "deep");
        }

        // Main span, then depth of a tower and of an anchorage.
        [TestCase(490f, 30f, 25f)]
        [TestCase(853f, 37f, 32f)]
        [TestCase(1410f, 48f, 43f)]
        [TestCase(2023f, 60f, 55f)]
        public void TowersAndAnchoragesGoDeeperTheLongerTheMainSpan(float span, float tower, float anchorage)
        {
            Assert.That(Size(BridgeSupport.Tower, 25f, span, Wet).Depth, Is.EqualTo(tower).Within(0.7f));
            Assert.That(Size(BridgeSupport.Anchorage, 25f, span, Dry).Depth, Is.EqualTo(anchorage).Within(0.7f));
        }

        [Test]
        public void OnlyASmallDryRoadPierStandsOnASpreadFooting()
        {
            Assert.That(BridgeFoundations.IsSpread(12f, 30f, Dry, false), Is.True, "360 m2");
            Assert.That(BridgeFoundations.IsSpread(12.1f, 30f, Dry, false), Is.False);
            Assert.That(BridgeFoundations.IsSpread(10f, 30f, Wet, false), Is.False, "in water");
            Assert.That(BridgeFoundations.IsSpread(10f, 30f, Dry, true), Is.False, "with rails");
            Assert.That(BridgeFoundations.IsSpread(10f, 30f, new BridgeStand(15.1f, false), false), Is.False, "tall");
        }

        // ------------------------------------------------------------------ where a bridge stands

        [Test]
        public void AViaductStandsOnAnAbutmentAtEachEndAndAPierBetweenSpans()
        {
            List<BridgeFooting> f = Footings(new BridgeSpan(20f, 50f, BridgeType.Viaduct), new BridgeSpan(50f, 90f, BridgeType.Viaduct), new BridgeSpan(90f, 120f, BridgeType.Viaduct));
            Assert.That(f.Select(x => x.Support), Is.EqualTo(new[] { BridgeSupport.Abutment, BridgeSupport.Pier, BridgeSupport.Pier, BridgeSupport.Abutment }));
            Assert.That(f.Select(x => x.Along), Is.EqualTo(new[] { 20f, 50f, 90f, 120f }));
            Assert.That(f.Select(x => x.Span), Is.EqualTo(new[] { 30f, 40f, 40f, 30f }), "the longer of the two it carries");
            Assert.That(f[0].Starts && !f[3].Starts, Is.True);
            Assert.That(f[3].InTheAir().Support, Is.EqualTo(BridgeSupport.Pier), "where the deck goes on in another segment");
        }

        [Test]
        public void TwoBridgesOnOneRoadAreTwoRuns()
        {
            List<BridgeFooting> f = Footings(new BridgeSpan(0f, 30f, BridgeType.Viaduct), new BridgeSpan(100f, 130f, BridgeType.Viaduct));
            Assert.That(f.Select(x => x.Support), Is.All.EqualTo(BridgeSupport.Abutment));
            Assert.That(f.Select(x => x.Along), Is.EqualTo(new[] { 0f, 30f, 100f, 130f }));
        }

        [Test]
        public void ASuspensionBridgesAnchoragesAreItsEndsWhereItsCablesComeDownThere()
        {
            // Side spans of 200 m: within 0.35 of the 600 m main span, so the cables reach the ends.
            List<BridgeFooting> near = Footings(new BridgeSpan(0f, 200f, BridgeType.Girder), new BridgeSpan(200f, 800f, BridgeType.Suspension), new BridgeSpan(800f, 1000f, BridgeType.Girder));
            Assert.That(near.Select(x => x.Support), Is.EqualTo(new[] { BridgeSupport.Anchorage, BridgeSupport.Tower, BridgeSupport.Tower, BridgeSupport.Anchorage }));
            Assert.That(near.Select(x => x.Span), Is.All.EqualTo(600f));
            Assert.That(near[0].InTheAir().Span, Is.EqualTo(200f), "a pier there carries the side span only");

            // 300 m on: they come down at the deck, in the air, and nothing is under them.
            List<BridgeFooting> far = Footings(new BridgeSpan(0f, 300f, BridgeType.Girder), new BridgeSpan(300f, 900f, BridgeType.Suspension));
            Assert.That(far.Select(x => x.Support), Is.EqualTo(new[] { BridgeSupport.Abutment, BridgeSupport.Tower, BridgeSupport.Tower }));
        }

        [Test]
        public void ArchesStandOnSpringingsTiedArchesOnPiersAndMovableSpansOnTheirOwn()
        {
            var side = new BridgeSpan(0f, 40f, BridgeType.Viaduct);
            Assert.That(Footings(side, new BridgeSpan(40f, 190f, BridgeType.Arch))[1].Support, Is.EqualTo(BridgeSupport.Springing));
            Assert.That(Footings(side, new BridgeSpan(40f, 190f, BridgeType.Arch, above: true))[1].Support, Is.EqualTo(BridgeSupport.Pier));
            foreach (BridgeType type in new[] { BridgeType.Bascule, BridgeType.VerticalLift })
            {
                List<BridgeFooting> f = Footings(side, new BridgeSpan(40f, 100f, type));
                Assert.That(f.Select(x => x.Support), Is.EqualTo(new[] { BridgeSupport.Abutment, BridgeSupport.Movable, BridgeSupport.Movable }), type.ToString());
            }

            // A swing span turns on a pier under its middle (#1716), where it is the first span too.
            List<BridgeFooting> swing = Footings(side, new BridgeSpan(40f, 100f, BridgeType.Swing));
            Assert.That(swing.Select(x => x.Support), Is.EqualTo(new[] { BridgeSupport.Abutment, BridgeSupport.Movable, BridgeSupport.Pivot, BridgeSupport.Movable }));
            Assert.That(swing[2].Along, Is.EqualTo(70f));
            Assert.That(Footings(new BridgeSpan(0f, 60f, BridgeType.Swing), new BridgeSpan(60f, 90f, BridgeType.Viaduct))[1].Support, Is.EqualTo(BridgeSupport.Pivot));

            List<BridgeFooting> cable = Footings(new BridgeSpan(0f, 200f, BridgeType.Arch), new BridgeSpan(200f, 350f, BridgeType.CableStayed));
            Assert.That(cable[1].Support, Is.EqualTo(BridgeSupport.Tower));
            Assert.That(cable[1].Span, Is.EqualTo(150f), "a tower goes by its own span");
        }

        [Test]
        public void AnAbutmentTakesAfterThePierNextToIt()
        {
            List<BridgeFooting> f = Footings(new BridgeSpan(0f, 30f, BridgeType.Viaduct), new BridgeSpan(30f, 60f, BridgeType.Viaduct));
            var low = new BridgeStand(4f, false);
            BridgeStand[] dry = { low, Dry, low }, river = { low, Wet, low };
            Assert.That(BridgeFoundations.Size(f, dry, 0, 10f, false).Depth, Is.EqualTo(2.5f));
            Assert.That(BridgeFoundations.Size(f, dry, 2, 10f, false).Depth, Is.EqualTo(2.5f));
            Assert.That(BridgeFoundations.Size(f, river, 0, 10f, false).Depth, Is.EqualTo(0.6f * 21f).Within(1e-3f), "its pier stands on piles in the water");
            Assert.That(BridgeFoundations.Size(f, river, 1, 10f, false).Depth, Is.EqualTo(26f).Within(1e-3f));
        }

        // ------------------------------------------------------------------ in the way or not

        static readonly UndergroundOwner Works = new UndergroundOwner(UndergroundKind.Tunnel, -1);

        /// <summary>A tunnel 10 m wide and 7 m high along the map's x at <paramref name="z"/>, its middle at height <paramref name="y"/>.</summary>
        static UndergroundVolume[] Along(float z, float y) => new[] { new UndergroundVolume(Works, new Vector3(-300f, y, z), new Vector3(300f, y, z), 5f, 3.5f) };

        static ClashVerdict Judge(UndergroundVolume[] works, List<UndergroundVolume> existing) => ClashCheck.Judge(works, existing, UndergroundKind.Tunnel);

        [Test]
        public void ATunnelRunsBetweenABuiltBridgesPiersOrBelowThemButNotThroughOne()
        {
            // A girder bridge along z, its piers 80 m apart on ground at 0 m.
            BridgeFoundationSize size = Size(BridgeSupport.Pier, 20f, 80f, Dry);
            var piers = new List<UndergroundVolume>();
            foreach (float z in new[] { 0f, 80f }) piers.Add(BridgeUnderground.Volume(9, 0f, z, new Vector2(0f, 1f), size, null));

            ClashVerdict through = Judge(Along(80f, -12f), piers);
            Assert.That(through.Blocked, Is.True);
            Assert.That(AssetUnderground.IsBridge(through.BlockedBy) && AssetUnderground.IsNamed(through.BlockedBy), Is.True);
            Assert.That(AssetUnderground.IsPlaced(through.BlockedBy), Is.False);
            Assert.That(Judge(Along(40f, -12f), piers).Blocked, Is.False, "between them");
            Assert.That(Judge(Along(80f, -size.Depth - 4f), piers).Blocked, Is.False, "below them");
        }

        [Test]
        public void ABuiltFoundationStartsAtTheHighestGroundUnderItAndGoesDownFromTheLowest()
        {
            UndergroundVolume v = BridgeUnderground.Volume(9, 0f, 0f, new Vector2(1f, 0f), new BridgeFoundationSize(20f, 10f, 15f), (x, z) => z * 0.1);
            Assert.That(v.Top, Is.EqualTo(1f).Within(1e-3f), "20 m across a bridge along x");
            Assert.That(v.Bottom, Is.EqualTo(-16f).Within(1e-3f));
            Assert.That(v.Length, Is.EqualTo(10f).Within(1e-3f));
            Assert.That(v.HalfWidth, Is.EqualTo(10f).Within(1e-3f));
        }

        [Test]
        public void OnlyWhatEndsAtAFoundationMeetsTheBridgeThere()
        {
            UndergroundVolume v = BridgeUnderground.Volume(9, 0f, 0f, new Vector2(0f, 1f), new BridgeFoundationSize(12f, 4f, 10f), null);
            Assert.That(BridgeUnderground.MeetsAt(v, 0f, 0f), Is.True);
            Assert.That(BridgeUnderground.MeetsAt(v, 0f, 2f + BridgeUnderground.EndMargin - 0.1f), Is.True);
            Assert.That(BridgeUnderground.MeetsAt(v, 0f, 2f + BridgeUnderground.EndMargin + 0.1f), Is.False);
            Assert.That(BridgeUnderground.MeetsAt(v, 6f + BridgeUnderground.EndMargin + 0.1f, 0f), Is.False);
            var basement = UndergroundVolume.Box(new UndergroundOwner(UndergroundKind.Foundation, 9), 0f, 0f, new Vector2(0f, 1f), 4f, 12f, 0f, -10f);
            Assert.That(BridgeUnderground.MeetsAt(basement, 0f, 0f), Is.False, "a building's basement stays in the way");
        }

        // ------------------------------------------------------------------ a placed bridge's own list

        /// <summary>A landmark bridge 300 m long along z on two piers 100 m either side of its middle, 20 m to the file's +x, with <paramref name="foundations"/> as its list (null: no key).</summary>
        static AssetDefinition Bridge(string foundations) => AssetDefinition.Parse(@"id = ""old-bridge""
name = ""Old Bridge""
type = ""landmark""
model = ""model.glb""
width_m = 60.0
depth_m = 300.0
height_m = 20.0

[underground]
basement_levels = 0
depth_m = 10.0
" + (foundations == null ? "" : "foundations = " + foundations) + @"

[deck-road]
network = ""road""
preset = ""core.trunk-road""
line = [[0.0, 8.0, -150.0], [0.0, 8.0, 150.0]]
");

        const string TwoPiers = "[[20.0, -100.0, 10.0, 5.0, 15.0], [20.0, 100.0, 10.0, 5.0, 15.0]]";

        static List<UndergroundVolume> Placed(AssetDefinition d, double yaw = 0, double size = 1)
        {
            var list = new List<UndergroundVolume>();
            AssetUnderground.Volumes(d, 7, 0, 0, yaw, PlacementFrame.Identity, size, null, list);
            return list;
        }

        [Test]
        public void ATunnelRunsBetweenAPlacedBridgesFoundationsOrBelowThemButNotThroughOne()
        {
            List<UndergroundVolume> two = Placed(Bridge(TwoPiers));
            Assert.That(two.Count, Is.EqualTo(2));
            Assert.That(two.TrueForAll(v => v.Owner.Id == 7 && AssetUnderground.IsPlaced(v.Owner) && AssetUnderground.IsBridge(v.Owner) && !AssetUnderground.IsLandmark(v.Owner)), Is.True);

            Assert.That(Judge(Along(100f, -10f), two).Blocked, Is.True, "through the second pier");
            Assert.That(Judge(Along(-100f, -10f), two).Blocked, Is.True, "through the first");
            Assert.That(Judge(Along(0f, -10f), two).Blocked, Is.False, "between them, under the deck");
            Assert.That(Judge(Along(100f, -19f), two).Blocked, Is.False, "below one");
        }

        [Test]
        public void ABridgeWithoutAListOrWithAnEmptyOneKeepsNothing()
        {
            Assert.That(Placed(Bridge(null)), Is.Empty, "not said");
            Assert.That(Placed(Bridge("[]")), Is.Empty, "a floating bridge");
        }

        [Test]
        public void AFoundationIsWhereTheModelShowsItsPierMirroredTurnedAndScaled()
        {
            // The file's x is the game's -x.
            UndergroundVolume v = Placed(Bridge(TwoPiers))[1];
            Assert.That((v.A.X + v.B.X) * 0.5f, Is.EqualTo(-20f).Within(1e-3f));
            Assert.That((v.A.Z + v.B.Z) * 0.5f, Is.EqualTo(100f).Within(1e-3f));
            Assert.That(v.HalfWidth, Is.EqualTo(10f).Within(1e-3f));
            Assert.That(v.Length, Is.EqualTo(10f).Within(1e-3f));

            // Turned to face east the bridge's end is at the map's +x, and its left is north.
            v = Placed(Bridge(TwoPiers), yaw: 90)[1];
            Assert.That((v.A.X + v.B.X) * 0.5f, Is.EqualTo(100f).Within(1e-3f));
            Assert.That((v.A.Z + v.B.Z) * 0.5f, Is.EqualTo(20f).Within(1e-3f));

            v = Placed(Bridge(TwoPiers), size: 2)[1];
            Assert.That(v.HalfWidth, Is.EqualTo(20f).Within(1e-3f));
            Assert.That(v.Bottom, Is.EqualTo(-30f).Within(1e-3f));
        }

        [Test]
        public void ATurnedFoundationTurnsWithTheModelsMirroring()
        {
            // In the file its own z axis goes 30 degrees from +z towards +x: (sin 30, cos 30). In the game x is mirrored.
            UndergroundVolume v = Placed(Bridge("[[0.0, 0.0, 4.0, 20.0, 15.0, 30.0]]"))[0];
            Vector3 along = Vector3.Normalize(v.B - v.A);
            Assert.That(along.X, Is.EqualTo(-0.5f).Within(1e-3f));
            Assert.That(along.Z, Is.EqualTo((float)Math.Cos(Math.PI / 6)).Within(1e-3f));
            Assert.That(v.Length, Is.EqualTo(40f).Within(1e-3f));

            // Two columns of one pier on that line lie in it, as they are drawn.
            foreach (float s in new[] { -15f, 15f })
            {
                Vector3 at = new Vector3(-0.5f * s, -5f, (float)Math.Cos(Math.PI / 6) * s);
                var column = new[] { UndergroundVolume.Box(Works, at.X, at.Z, new Vector2(0f, 1f), 1f, 1f, -4f, -6f) };
                Assert.That(Judge(column, new List<UndergroundVolume> { v }).Blocked, Is.True);
                var mirrored = new[] { UndergroundVolume.Box(Works, -at.X, at.Z, new Vector2(0f, 1f), 1f, 1f, -4f, -6f) };
                Assert.That(Judge(mirrored, new List<UndergroundVolume> { v }).Blocked, Is.False);
            }
        }

        [Test]
        public void ALandmarkThatIsNoBridgeMayListItsFoundationsToo()
        {
            AssetDefinition d = AssetDefinition.Parse(@"id = ""arch""
name = ""Arch""
type = ""landmark""
model = ""model.glb""
width_m = 60.0
depth_m = 20.0
height_m = 50.0

[underground]
basement_levels = 0
depth_m = 10.0
foundations = [[-25.0, 0.0, 5.0, 10.0, 12.0], [25.0, 0.0, 5.0, 10.0, 12.0]]
");
            List<UndergroundVolume> v = Placed(d);
            Assert.That(v.Count, Is.EqualTo(2));
            Assert.That(AssetUnderground.IsLandmark(v[0].Owner), Is.True);
            Assert.That(AssetUnderground.Volume(d, 7, 0, 0, 0, PlacementFrame.Identity, 1.0, null, out _), Is.False, "its list, not an outline");
        }

        [Test]
        public void FoundationsOfOneBridgeAndOfItsNeighbourNeverClash()
        {
            // Pieces of a long bridge share the pier where they join; an anchorage may lie past the piece's own end.
            List<UndergroundVolume> piece = Placed(Bridge("[[0.0, 100.0, 10.0, 8.0, 15.0], [0.0, 110.0, 10.0, 8.0, 15.0], [0.0, 185.0, 20.0, 30.0, 20.0]]"));
            Assert.That(piece.Count, Is.EqualTo(3), "none is dropped for lying outside the asset");
            List<UndergroundVolume> next = piece.Select(v => new UndergroundVolume(new UndergroundOwner(UndergroundKind.Foundation, 8, AssetUnderground.BridgeDetail), v.A, v.B, v.HalfWidth, v.HalfHeight)).ToList();
            ClashVerdict verdict = ClashCheck.Judge(piece, next, UndergroundKind.Foundation);
            Assert.That(verdict.Blocked, Is.False);
            Assert.That(verdict.Clear, Is.True);
        }

        [Test]
        public void ManyBridgesAreSizedQuickly()
        {
            var spans = new BridgeSpan[4000];
            for (int i = 0; i < spans.Length; i++) spans[i] = new BridgeSpan(i * 30f, i * 30f + 30f, BridgeType.Viaduct);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            List<BridgeFooting> f = Footings(spans);
            List<BridgeStand> stands = f.ConvertAll(_ => Dry);
            var volumes = new List<UndergroundVolume>();
            for (int i = 0; i < f.Count; i++)
            {
                volumes.Add(BridgeUnderground.Volume(i, 0f, f[i].Along, new Vector2(0f, 1f), BridgeFoundations.Size(f, stands, i, 20f, false), (x, z) => 0.0));
            }

            Assert.That(Judge(Along(15f, -5f), volumes).Blocked, Is.False);
            TestContext.WriteLine($"{f.Count} foundations listed and checked against in {clock.Elapsed.TotalMilliseconds:0.0} ms");
            Assert.That(clock.ElapsedMilliseconds, Is.LessThan(1000), "a few milliseconds; the bound is for a busy build machine");
        }
    }
}
