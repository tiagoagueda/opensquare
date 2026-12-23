using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Assets;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The ends of a landmark's decks (issue #925): where they stand and which way
    /// they head, the cursor snapping to them within a radius (on the screen when
    /// high), an approach carried on at their heading, a moved or removed landmark
    /// keeping or cutting the joint, and a real map's approach road fitted to them.
    /// </summary>
    public class DeckEndsTests
    {
        const string Head = @"id = ""bridge""
name = ""A bridge""
type = ""landmark""
model = ""model.glb""
width_m = 30.0
depth_m = 600.0
height_m = 40.0
";

        // A road deck 30 m up from z = -300 to z = 300 over a 3 m crest, a railway 8 m under it to z = 270, and a footbridge that joins nothing.
        const string Decks = @"
[deck-road]
network = ""road""
preset = ""core.motorway""
lanes = [3, 3]
line = [[0.0, 30.0, -300.0], [0.0, 33.0, 0.0], [0.0, 30.0, 300.0]]

[deck-track]
network = ""rail""
rail = ""heavy""
tracks = 2
line = [[0.0, 22.0, -300.0], [0.0, 22.0, 270.0]]

[deck-walk]
network = ""path""
preset = ""core.footway""
line = [[5.0, 10.0, -50.0], [5.0, 10.0, 50.0]]
join = ""none""
";

        static AssetDefinition Bridge() => AssetDefinition.Parse(Head + Decks);

        static DeckEnd Find(List<DeckEnd> ends, DeckNetwork network, bool atStart)
        {
            foreach (DeckEnd end in ends)
            {
                if (end.Network == network && end.AtStart == atStart) return end;
            }

            Assert.Fail($"no {network} end at the {(atStart ? "start" : "end")}");
            return default;
        }

        [Test]
        public void ADecksEndsStandAtItsHeightHeadingOutOfIt()
        {
            List<DeckEnd> ends = DeckEnds.Of(Bridge(), 100, 0, 0, 0);
            Assert.That(ends.Count, Is.EqualTo(4), "the road's two and the railway's two; the footbridge joins nothing");
            DeckEnd north = Find(ends, DeckNetwork.Road, atStart: true);
            Assert.That((north.X, north.Y, north.Z), Is.EqualTo((100.0, 30.0, -300.0)));
            Assert.That(north.HeadingX, Is.EqualTo(0).Within(1e-9));
            Assert.That(north.HeadingZ, Is.EqualTo(-1).Within(1e-9), "out of the deck, away from the bridge");
            Assert.That(north.Grade, Is.EqualTo(-0.02).Within(1e-6), "the crest's vertical curve falls out of it");
            DeckEnd south = Find(ends, DeckNetwork.Road, atStart: false);
            Assert.That(south.HeadingZ, Is.EqualTo(1).Within(1e-9));
            DeckEnd track = Find(ends, DeckNetwork.Rail, atStart: false);
            Assert.That((track.Y, track.Z), Is.EqualTo((22.0, 270.0)));

            // Turned to face east, the deck runs west to east.
            DeckEnd turned = Find(DeckEnds.Of(Bridge(), 100, 0, 90, 5), DeckNetwork.Road, atStart: true);
            Assert.That(turned.X, Is.EqualTo(-200).Within(1e-9));
            Assert.That(turned.Z, Is.EqualTo(0).Within(1e-9));
            Assert.That(turned.Y, Is.EqualTo(35).Within(1e-9), "on the asset's base");
            Assert.That(turned.HeadingX, Is.EqualTo(-1).Within(1e-9));
        }

        [Test]
        public void AnEndUnderTheGroundIsWhereTheDeckComesOutOfIt()
        {
            // The ground rises to 40 m north of z = -200: the road deck's north end is cut back to where it comes out.
            List<DeckEnd> ends = DeckEnds.Of(Bridge(), 0, 0, 0, 0, (x, z) => z < -200 ? 40.0 : 0.0);
            DeckEnd north = Find(ends, DeckNetwork.Road, atStart: true);
            Assert.That(north.Z, Is.GreaterThan(-300).And.LessThan(-150));
        }

        [Test]
        public void TheCursorSnapsToADeckEndWithinTheRadiusAndNotBeyond()
        {
            var ends = new List<DeckEnd>
            {
                new DeckEnd(0, true, DeckNetwork.Road, 0, 30, -300, 0, -1, 0),
                new DeckEnd(1, true, DeckNetwork.Rail, 40, 22, -300, 0, -1, 0),
            };

            Assert.That(DeckEnds.Pick(ends, 6, -310, DeckEnds.SnapRadius), Is.EqualTo(0), "within the radius");
            Assert.That(DeckEnds.Pick(ends, 30, -300, DeckEnds.SnapRadius), Is.EqualTo(1), "the nearer of two");
            Assert.That(DeckEnds.Pick(ends, 0, -300 - DeckEnds.SnapRadius - 1, DeckEnds.SnapRadius), Is.EqualTo(-1), "beyond it");

            // A deck end high over the ground lies on the screen far from the ground point under it: the screen decides.
            Assert.That(DeckEnds.Pick(ends, 0, -400, DeckEnds.SnapRadius, new[] { 12.0, 90.0 }), Is.EqualTo(0), "near on the screen");
            Assert.That(DeckEnds.Pick(ends, 0, -400, DeckEnds.SnapRadius, new[] { 60.0, double.NaN }), Is.EqualTo(-1), "far on the screen and the ground");
            Assert.That(DeckEnds.Pick(ends, 1, -301, DeckEnds.SnapRadius, new[] { 60.0, 50.0 }), Is.EqualTo(0), "near across the ground still snaps");
        }

        [Test]
        public void ANodeJoinsADeckEndOnlyAtItsHeight()
        {
            var end = new DeckEnd(0, true, DeckNetwork.Road, 0, 30, -300, 0, -1, 0);
            Assert.That(DeckEnds.Joins(end, 3, 31.5, -305), Is.True, "within the radius and a little above");
            Assert.That(DeckEnds.Joins(end, 3, 27, -305), Is.False, "3 m below: a road under it");
            Assert.That(DeckEnds.Joins(end, 0, 30, -300 - DeckEnds.JoinRadius - 0.5), Is.False, "too far across");
        }

        [Test]
        public void AnApproachCarriesTheDecksHeadingOn()
        {
            // From the north end (heading north, -z) to a point north-east: the road leaves due north, then bends.
            var handles = DeckEnds.Handles((0, -300), (0, -1), (150, -500), null);
            Assert.That(handles.B.X, Is.EqualTo(0).Within(1e-9), "leaves along the deck");
            Assert.That(handles.B.Z, Is.LessThan(-300));
            Assert.That(handles.C.X, Is.EqualTo(100).Within(1e-9), "a third back along the chord at the far end");

            // Drawn to the end: arrives running into the deck (against the heading out of it).
            handles = DeckEnds.Handles((150, -500), null, (0, -300), (0, -1));
            Assert.That(handles.C.X, Is.EqualTo(0).Within(1e-9));
            Assert.That(handles.C.Z, Is.LessThan(-300), "the last handle lies out beyond the deck's end");

            // No heading: a straight line.
            handles = DeckEnds.Handles((0, 0), null, (30, 0), null);
            Assert.That((handles.B.X, handles.C.X), Is.EqualTo((10.0, 20.0)));
        }

        [Test]
        public void MovingTheLandmarkKeepsTheJointNearbyAndCutsItFarAway()
        {
            // An approach's end node stands on the bridge's north road end.
            (double X, double Y, double Z) joint = (100, 30, -300);
            bool Joined(List<DeckEnd> ends)
            {
                foreach (DeckEnd end in ends)
                {
                    if (end.Network == DeckNetwork.Road && DeckEnds.Joins(end, joint.X, joint.Y, joint.Z)) return true;
                }

                return false;
            }

            Assert.That(Joined(DeckEnds.Of(Bridge(), 100, 0, 0, 0)), Is.True, "where it was placed");
            Assert.That(Joined(DeckEnds.Of(Bridge(), 103, 2, 0, 0)), Is.True, "moved a few metres: kept");
            Assert.That(Joined(DeckEnds.Of(Bridge(), 100, 0, 180, 0)), Is.True, "turned round in place: its other end takes the joint");
            Assert.That(Joined(DeckEnds.Of(Bridge(), 150, 0, 0, 0)), Is.False, "moved away: cut");
            Assert.That(Joined(DeckEnds.Of(Bridge(), 100, 0, 0, 5)), Is.False, "raised 5 m: cut");
            Assert.That(Joined(DeckEnds.Of(Bridge(), 100, 0, 1, 0)), Is.True, "turned a degree: its end moves 5 m, kept");
            Assert.That(Joined(DeckEnds.Of(null, 100, 0, 0, 0)), Is.False, "removed: cut");
        }

        static List<DeckEnds.Line> RoadDeck() => new List<DeckEnds.Line>
        {
            new DeckEnds.Line
            {
                Network = DeckNetwork.Road,
                Reach = 12 + DeckEnds.ImportReach,
                Points = { (0, 30, -300), (0, 33, 0), (0, 30, 300) },
            },
        };

        [Test]
        public void ARoadDrawnToADeckEndUnderTheGroundTunnelsWhereDeep()
        {
            Assert.That(DeckEnds.Buried(-20.0, 0.0), Is.True);
            Assert.That(DeckEnds.Buried(-1.5, 0.0), Is.False, "within the joining height: on the ground");
            Assert.That(DeckEnds.Buried(30.0, 0.0), Is.False, "in the air");
            Assert.That(DeckEnds.Buried(95.0, 100.0), Is.True, "under a hill");

            Assert.That(DeckEnds.MustTunnel(tunnels: false, startBuried: false, endBuried: true), Is.True, "drawn to it");
            Assert.That(DeckEnds.MustTunnel(tunnels: false, startBuried: true, endBuried: false), Is.True, "drawn from it");
            Assert.That(DeckEnds.MustTunnel(tunnels: true, startBuried: false, endBuried: true), Is.False, "it tunnels already");
            Assert.That(DeckEnds.MustTunnel(tunnels: false, startBuried: false, endBuried: false), Is.False);
        }

        static List<DeckEnd> RoadEnds() => new List<DeckEnd>
        {
            new DeckEnd(0, true, DeckNetwork.Road, 0, 30, -300, 0, -1, 0),
            new DeckEnd(0, false, DeckNetwork.Road, 0, 30, 300, 0, 1, 0),
        };

        [Test]
        public void AMapsStreetTheDeckCarriesIsLeftOut()
        {
            var bridge = new List<(double X, double Z)> { (1, -310), (1, 0), (-1, 310) };
            DeckEnds.Fit fit = DeckEnds.FitApproach(bridge, DeckNetwork.Road, elevated: true, RoadDeck(), RoadEnds());
            Assert.That(fit.Changed, Is.True);
            Assert.That(fit.Points, Is.Null, "the deck is the street");

            // A railway mapped there is not the road deck's.
            fit = DeckEnds.FitApproach(bridge, DeckNetwork.Rail, elevated: true, RoadDeck(), RoadEnds());
            Assert.That(fit.Changed, Is.False);

            // A street on the ground crossing under the high deck is not carried, nor turned onto it.
            var under = new List<(double X, double Z)> { (-200, 0), (0, 0), (200, 0) };
            fit = DeckEnds.FitApproach(under, DeckNetwork.Road, elevated: false, RoadDeck(), RoadEnds());
            Assert.That(fit.Changed, Is.False);
            Assert.That(fit.Points, Is.EqualTo(under));
        }

        [Test]
        public void AMapsApproachRoadIsJoinedToTheDecksEnd()
        {
            // On the ground, ending 12 m short of the deck's north end: its end is moved onto it.
            var approach = new List<(double X, double Z)> { (2, -312), (0, -450), (0, -900) };
            DeckEnds.Fit fit = DeckEnds.FitApproach(approach, DeckNetwork.Road, elevated: false, RoadDeck(), RoadEnds());
            Assert.That(fit.Changed, Is.True);
            Assert.That(fit.StartEnd, Is.EqualTo(0));
            Assert.That(fit.EndEnd, Is.EqualTo(-1));
            Assert.That(fit.Points, Is.EqualTo(new List<(double X, double Z)> { (0, -300), (0, -450), (0, -900) }));

            // A bridge mapped onto the deck and beyond it: the part the deck carries is cut off, the deck's end takes its place.
            var beyond = new List<(double X, double Z)> { (0, -100), (0, -290), (0, -400), (0, -600) };
            fit = DeckEnds.FitApproach(beyond, DeckNetwork.Road, elevated: true, RoadDeck(), RoadEnds());
            Assert.That(fit.StartEnd, Is.EqualTo(0));
            Assert.That(fit.Points, Is.EqualTo(new List<(double X, double Z)> { (0, -300), (0, -400), (0, -600) }));

            // Mapped the other way, towards the deck: its end joins.
            var towards = new List<(double X, double Z)> { (0, 900), (0, 320) };
            fit = DeckEnds.FitApproach(towards, DeckNetwork.Road, elevated: false, RoadDeck(), RoadEnds());
            Assert.That((fit.StartEnd, fit.EndEnd), Is.EqualTo((-1, 1)));
            Assert.That(fit.Points[1], Is.EqualTo((0.0, 300.0)));

            // Too far from any end: as mapped.
            var away = new List<(double X, double Z)> { (0, -340), (0, -900) };
            fit = DeckEnds.FitApproach(away, DeckNetwork.Road, elevated: false, RoadDeck(), RoadEnds());
            Assert.That(fit.Changed, Is.False);
        }

        [Test]
        public void AnEndOsmDoesNotJoinToTheBridgeIsLeftWhereItIs()
        {
            var approach = new List<(double X, double Z)> { (2, -312), (0, -450), (0, -900) };
            DeckEnds.Fit fit = DeckEnds.FitApproach(approach, DeckNetwork.Road, elevated: false, RoadDeck(), RoadEnds(), joinStart: false);
            Assert.That(fit.Changed, Is.False);
            Assert.That(fit.StartEnd, Is.EqualTo(-1));
            Assert.That(DeckEnds.FitApproach(approach, DeckNetwork.Road, elevated: false, RoadDeck(), RoadEnds(), joinEnd: false).StartEnd, Is.Zero, "the other end says nothing of this one");
        }

        [Test]
        public void ASlipRoadThatLeavesTheDeckFarFromItsEndsIsJoinedAtItsSide()
        {
            // On the deck 150 m from its north end, then off to the side: its first point off the deck lies 65 m from that
            // end, within the reach the 91 m cut off gives it, and 60 m behind it (#1238, way 22935178 at Sacavem).
            var slip = new List<(double X, double Z)> { (10, -150), (25, -240), (80, -250) };
            DeckEnds.Fit tied = DeckEnds.FitApproach(slip, DeckNetwork.Road, elevated: true, RoadDeck(), RoadEnds());
            Assert.That(tied.StartEnd, Is.EqualTo(0), "by distance alone it starts at the deck's end, and doubles back from it");
            Assert.That(tied.Points[0], Is.EqualTo((0.0, -300.0)));

            DeckEnds.Fit fit = DeckEnds.FitApproach(slip, DeckNetwork.Road, elevated: true, RoadDeck(), RoadEnds(), sideJoins: true);
            Assert.That((fit.StartEnd, fit.EndEnd), Is.EqualTo((-1, -1)));
            Assert.That(fit.StartOn.HasValue, Is.True);
            Assert.That(fit.StartOnDeck, Is.EqualTo(0));
            Assert.That(fit.StartOn.Value.X, Is.EqualTo(0).Within(1e-9), "on the deck's line");
            Assert.That(fit.StartOn.Value.Z, Is.EqualTo(-150).Within(1e-9), "where it leaves it");
            Assert.That(fit.StartOn.Value.Y, Is.EqualTo(31.5).Within(1e-9), "at the deck's height there");
            Assert.That(fit.Points, Is.EqualTo(new List<(double X, double Z)> { (0, -150), (25, -240), (80, -250) }));
            Assert.That(fit.Change, Is.EqualTo(DeckEnds.ImportChange.Cut));

            // One that no deck end is in reach of was left to start in the air beside the deck.
            var far = new List<(double X, double Z)> { (10, 0), (10, -40), (30, -130), (60, -200) };
            DeckEnds.Fit loose = DeckEnds.FitApproach(far, DeckNetwork.Road, elevated: true, RoadDeck(), RoadEnds());
            Assert.That(loose.StartEnd, Is.EqualTo(-1));
            Assert.That(loose.Points[0], Is.EqualTo((30.0, -130.0)));
            fit = DeckEnds.FitApproach(far, DeckNetwork.Road, elevated: true, RoadDeck(), RoadEnds(), sideJoins: true);
            Assert.That(fit.Points, Is.EqualTo(new List<(double X, double Z)> { (0, -40), (30, -130), (60, -200) }));
            Assert.That(fit.StartOn.Value.Y, Is.EqualTo(30 + 3 * 260.0 / 300.0).Within(1e-9));

            // Mapped the other way, a slip road that joins the bridge: its end.
            var joining = new List<(double X, double Z)> { (80, -250), (25, -240), (10, -150) };
            fit = DeckEnds.FitApproach(joining, DeckNetwork.Road, elevated: true, RoadDeck(), RoadEnds(), sideJoins: true);
            Assert.That((fit.StartEnd, fit.EndEnd), Is.EqualTo((-1, -1)));
            Assert.That(fit.StartOn.HasValue, Is.False);
            Assert.That(fit.EndOnDeck, Is.EqualTo(0));
            Assert.That(fit.Points, Is.EqualTo(new List<(double X, double Z)> { (80, -250), (25, -240), (0, -150) }));
        }

        [Test]
        public void AStreetThatRunsOffTheDecksEndIsStillJoinedToTheEnd()
        {
            // Onto the deck and beyond its end: the end is ahead of what is kept, so it takes the cut-off part's place as before.
            var beyond = new List<(double X, double Z)> { (0, -100), (0, -290), (0, -400), (0, -600) };
            DeckEnds.Fit fit = DeckEnds.FitApproach(beyond, DeckNetwork.Road, elevated: true, RoadDeck(), RoadEnds(), sideJoins: true);
            Assert.That(fit.StartEnd, Is.EqualTo(0));
            Assert.That(fit.StartOn.HasValue, Is.False);
            Assert.That(fit.Points, Is.EqualTo(new List<(double X, double Z)> { (0, -300), (0, -400), (0, -600) }));

            // A slip road that leaves the bridge 20 m before its end starts at the deck's end beside its carriageway (ROADS.md).
            var byTheEnd = new List<(double X, double Z)> { (10, -280), (25, -320), (60, -400) };
            fit = DeckEnds.FitApproach(byTheEnd, DeckNetwork.Road, elevated: true, RoadDeck(), RoadEnds(), sideJoins: true);
            Assert.That(fit.StartEnd, Is.EqualTo(0));
            Assert.That(fit.StartOn.HasValue, Is.False);
            Assert.That(fit.Points[0], Is.EqualTo((0.0, -300.0)));

            // An approach that only ends near the deck's end: nothing cut off, joined as before.
            var approach = new List<(double X, double Z)> { (2, -312), (0, -450), (0, -900) };
            fit = DeckEnds.FitApproach(approach, DeckNetwork.Road, elevated: false, RoadDeck(), RoadEnds(), sideJoins: true);
            Assert.That(fit.StartEnd, Is.EqualTo(0));
            Assert.That(fit.StartOn.HasValue, Is.False);
        }

        [Test]
        public void TheImportTellsWhatItDidToEachStreet()
        {
            var bridge = new List<(double X, double Z)> { (1, -310), (1, 0), (-1, 310) };
            Assert.That(DeckEnds.FitApproach(bridge, DeckNetwork.Road, elevated: true, RoadDeck(), RoadEnds()).Change, Is.EqualTo(DeckEnds.ImportChange.Dropped));
            var beyond = new List<(double X, double Z)> { (0, -100), (0, -290), (0, -400), (0, -600) };
            DeckEnds.Fit cut = DeckEnds.FitApproach(beyond, DeckNetwork.Road, elevated: true, RoadDeck(), RoadEnds());
            Assert.That(cut.Cut, Is.True);
            Assert.That(cut.Change, Is.EqualTo(DeckEnds.ImportChange.Cut));
            var approach = new List<(double X, double Z)> { (2, -312), (0, -450), (0, -900) };
            DeckEnds.Fit joined = DeckEnds.FitApproach(approach, DeckNetwork.Road, elevated: false, RoadDeck(), RoadEnds());
            Assert.That(joined.Cut, Is.False);
            Assert.That(joined.Change, Is.EqualTo(DeckEnds.ImportChange.Joined));
            var away = new List<(double X, double Z)> { (0, -340), (0, -900) };
            Assert.That(DeckEnds.FitApproach(away, DeckNetwork.Road, elevated: false, RoadDeck(), RoadEnds()).Change, Is.EqualTo(DeckEnds.ImportChange.None));
        }

        [Test]
        public void TheImportCountsEachWayOnceOverItsBatches()
        {
            var tally = new DeckImportTally();
            Assert.That(tally.Any, Is.False);

            // One batch: way 1's bridge left out, way 2 cut, way 3 joined in two pieces, a piece left alone.
            tally.Note(1, DeckEnds.ImportChange.Dropped);
            tally.Note(2, DeckEnds.ImportChange.Cut);
            tally.Note(3, DeckEnds.ImportChange.Joined);
            tally.Note(3, DeckEnds.ImportChange.Joined);
            tally.Note(4, DeckEnds.ImportChange.None);
            Assert.That((tally.Dropped, tally.Cut, tally.Joined), Is.EqualTo((1, 1, 1)));

            // The next batch (as the command gives them): way 3's other end cut at the other deck end, way 2 again, a new way joined.
            tally.Add(new long[0], new long[] { 2, 3 }, new long[] { 5 });
            Assert.That(tally.Any, Is.True);
            Assert.That((tally.Dropped, tally.Cut, tally.Joined), Is.EqualTo((1, 2, 1)), "a way counts once, as the most done to it");

            // A way partly left out and partly joined counts as left out.
            tally.Note(5, DeckEnds.ImportChange.Dropped);
            Assert.That((tally.Dropped, tally.Cut, tally.Joined), Is.EqualTo((2, 2, 0)));
        }
    }
}
