using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using Piece = OpenSquare.Core.Rail.TramSingleTrack.Piece;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Tram network forms without Unity (#1263): single and gauntlet track, the
    /// single-track sections tram signals work from, and tram-trains.
    /// </summary>
    public class TramFormsTests
    {
        [TearDown]
        public void TearDown() => RailRules.Current = null;

        // ---------------------------------------------------------------- forms

        [Test]
        public void AGauntletIsAPresetWhoseOwnIdStartsWithTheWord()
        {
            Assert.That(TramForms.IsGauntlet(TramForms.GauntletStreet), Is.True);
            Assert.That(TramForms.IsGauntlet("mymod.tram-gauntlet-bridge"), Is.True, "a mod's own");
            Assert.That(TramForms.IsGauntlet("core.tram-street"), Is.False);
            Assert.That(TramForms.IsGauntlet("tram-gauntlet.street"), Is.False, "the word must start the part after the package");
            Assert.That(TramForms.IsGauntlet(null), Is.False);
            Assert.That(TramForms.IsGauntlet(""), Is.False);
        }

        [Test]
        public void ATramStripIsDoubleUnlessItRunsBothWays()
        {
            Assert.That(TramForms.FormOf(false, TramForms.GauntletStreet), Is.EqualTo(TramTrackForm.Double), "one way: a track of a double line");
            Assert.That(TramForms.FormOf(true, "core.tram-street"), Is.EqualTo(TramTrackForm.Single));
            Assert.That(TramForms.FormOf(true, TramForms.SingleTrackOnGrass), Is.EqualTo(TramTrackForm.Single));
            Assert.That(TramForms.FormOf(true, TramForms.GauntletStreet), Is.EqualTo(TramTrackForm.Gauntlet));
        }

        [Test]
        public void AGauntletHasFourInterlacedRailsInTheRoomOfOneTrack()
        {
            float[] track = TramForms.RailOffsets(1.435f, TramTrackForm.Single);
            Assert.That(track, Is.EqualTo(new[] { -0.7175f, 0.7175f }).Within(1e-5f));

            float[] gauntlet = TramForms.RailOffsets(1.435f, TramTrackForm.Gauntlet);
            Assert.That(gauntlet.Length, Is.EqualTo(4));
            Assert.That(gauntlet, Is.Ordered, "left to right");
            Assert.That(gauntlet.Sum(), Is.EqualTo(0f).Within(1e-5f), "symmetric about the strip's middle, so mirroring keeps it");
            // Each way's pair is the gauge apart; the pairs are the spacing apart; the near rails stand apart.
            Assert.That(gauntlet[2] - gauntlet[0], Is.EqualTo(1.435f).Within(1e-5f));
            Assert.That(gauntlet[3] - gauntlet[1], Is.EqualTo(1.435f).Within(1e-5f));
            Assert.That(gauntlet[1] - gauntlet[0], Is.EqualTo(TramForms.GauntletSpacingMetres).Within(1e-5f));
            Assert.That(gauntlet[3] - gauntlet[0], Is.LessThan(LaneType.LightRail.MinWidth()), "it fits a single track's strip");
        }

        [Test]
        public void TramTrackMayBeWorkedBothWaysInTheLaneEditor()
        {
            Assert.That(LaneType.LightRail.MayRunBothWays(), Is.True);
            Assert.That(LaneType.Rail.MayRunBothWays(), Is.True);
            Assert.That(LaneType.Driving.MayRunBothWays(), Is.False);
            Assert.That(LaneStripChoices.Directions(LaneType.LightRail), Does.Contain(LaneDirection.Both));
            Assert.That(LaneStripChoices.Directions(LaneType.Bus), Does.Not.Contain(LaneDirection.Both));
        }

        // ---------------------------------------------------------------- single-track sections

        [Test]
        public void ASingleLineWithAPassingLoopIsTwoSectionsEndingAtTheLoop()
        {
            // 0 =S1= 1 =S2= 2 -loop (double: one track each way)- 3 =S3= 4
            var pieces = new List<Piece>
            {
                new Piece(1, 0, 1, true), new Piece(2, 1, 2, true),
                new Piece(10, 2, 3, false), new Piece(11, 3, 2, false),
                new Piece(3, 3, 4, true),
            };
            TramSingleTrack.Sections s = TramSingleTrack.Find(pieces);
            Assert.That(s.All.Count, Is.EqualTo(2));
            Assert.That(s.SectionOf(1), Is.EqualTo(s.SectionOf(2)), "joined end to end at a node nothing else meets");
            Assert.That(s.SectionOf(3), Is.Not.EqualTo(s.SectionOf(1)), "the loop parts them");
            Assert.That(s.SectionOf(10), Is.EqualTo(-1), "trams pass on the loop");
            Assert.That(s.IsSingle(11), Is.False);

            TramSingleTrack.Section first = s.All[s.SectionOf(1)];
            Assert.That(first.Tracks, Is.EqualTo(new long[] { 1, 2 }), "in order along it");
            Assert.That(first.Ends, Is.EqualTo(new[] { 0, 2 }), "the line's end and the loop's");
            Assert.That(first.Gauntlet, Is.False);
            Assert.That(s.All[s.SectionOf(3)].Ends, Is.EquivalentTo(new[] { 3, 4 }));
        }

        [Test]
        public void ATrackListedEachWayCountsOnceAndPiecesDrawnEitherWayRoundStillJoin()
        {
            var pieces = new List<Piece>
            {
                new Piece(5, 0, 1, false), new Piece(5, 1, 0, true), // a two-way track's lane each way, one marked
                new Piece(6, 2, 1, true),                            // drawn the other way round
                new Piece(7, 3, 2, true, gauntlet: true),
            };
            TramSingleTrack.Sections s = TramSingleTrack.Find(pieces);
            Assert.That(s.All.Count, Is.EqualTo(1));
            Assert.That(s.All[0].Tracks, Is.EquivalentTo(new long[] { 5, 6, 7 }));
            Assert.That(s.All[0].Ends, Is.EquivalentTo(new[] { 0, 3 }));
            Assert.That(s.All[0].Gauntlet, Is.True, "a gauntlet within it");
        }

        [Test]
        public void ASectionEndsWhereThreeTracksMeet()
        {
            // A Y of single lines at node 1: three sections, each ending at the junction.
            var pieces = new List<Piece> { new Piece(1, 0, 1, true), new Piece(2, 1, 2, true), new Piece(3, 1, 3, true) };
            TramSingleTrack.Sections s = TramSingleTrack.Find(pieces);
            Assert.That(s.All.Count, Is.EqualTo(3));
            Assert.That(s.All.All(x => x.Ends.Contains(1) && x.Tracks.Count == 1), Is.True);
        }

        [Test]
        public void ALoopOfTwoSingleTracksLetsOneTramIntoEach()
        {
            // Two single tracks side by side between nodes 1 and 2 (a loop built of single tracks): one section each.
            var pieces = new List<Piece>
            {
                new Piece(1, 0, 1, true), new Piece(21, 1, 2, true), new Piece(22, 1, 2, true), new Piece(3, 2, 3, true),
            };
            TramSingleTrack.Sections s = TramSingleTrack.Find(pieces);
            Assert.That(s.All.Count, Is.EqualTo(4));
            Assert.That(s.SectionOf(21), Is.Not.EqualTo(s.SectionOf(22)));
        }

        [Test]
        public void ARingOfSingleTrackHasNoEndsAndARunRoundToItsStartHasOne()
        {
            var ring = new List<Piece> { new Piece(1, 0, 1, true), new Piece(2, 1, 2, true), new Piece(3, 2, 0, true) };
            TramSingleTrack.Sections s = TramSingleTrack.Find(ring);
            Assert.That(s.All.Count, Is.EqualTo(1));
            Assert.That(s.All[0].Tracks.Count, Is.EqualTo(3));
            Assert.That(s.All[0].Ends, Is.Empty);

            // A balloon: double track up to node 0, then single track round 0-1-2-0.
            var balloon = new List<Piece>(ring) { new Piece(9, 5, 0, false), new Piece(10, 0, 5, false) };
            s = TramSingleTrack.Find(balloon);
            Assert.That(s.All.Count, Is.EqualTo(1));
            Assert.That(s.All[0].Ends, Is.EqualTo(new[] { 0, 0 }), "in and out at the same node");
            Assert.That(s.SectionOf(9), Is.EqualTo(-1));
        }

        [Test]
        public void DoubleTrackHasNoSectionsAndALoopPieceIsLeftOut()
        {
            Assert.That(TramSingleTrack.Find(new[] { new Piece(1, 0, 1, false), new Piece(2, 1, 0, false) }).All, Is.Empty);
            Assert.That(TramSingleTrack.Find(new[] { new Piece(1, 4, 4, true) }).All, Is.Empty, "a piece from a node back to itself");
            Assert.That(TramSingleTrack.Find(new Piece[0]).All, Is.Empty);
        }

        [Test]
        public void SectionsAreNumberedTheSameWhateverOrderThePiecesCome()
        {
            var pieces = new List<Piece>
            {
                new Piece(1, 0, 1, true), new Piece(2, 1, 2, true),
                new Piece(10, 2, 3, false), new Piece(11, 3, 2, false),
                new Piece(3, 3, 4, true),
            };
            TramSingleTrack.Sections a = TramSingleTrack.Find(pieces);
            pieces.Reverse();
            TramSingleTrack.Sections b = TramSingleTrack.Find(pieces);
            foreach (long t in new long[] { 1, 2, 3, 10, 11 })
            {
                Assert.That(b.SectionOf(t), Is.EqualTo(a.SectionOf(t)), $"track {t}");
            }
        }

        // ---------------------------------------------------------------- tram-trains

        const string TramTrainToml = "id = \"tt\"\ntype = \"vehicle\"\nmodel = \"t.glb\"\nwidth_m = 2.65\ndepth_m = 37.0\nheight_m = 3.6\n" +
                                     "[vehicle]\nmode = \"rail\"\nmax_speed_kmh = 100\npassengers = 240\nrole = \"tram\"\n" +
                                     "power_systems = [\"750V DC\", \"15kV 16.7Hz AC\"]\n";

        [Test]
        public void ATramTrainIsMarkedInItsFileAndReadBack()
        {
            AssetDefinition plain = AssetDefinition.Parse(TramTrainToml);
            Assert.That(plain.Spec.TramTrain, Is.False, "a tram unless its file says");
            Assert.That(plain.ToToml(), Does.Not.Contain("tram_train"));

            AssetDefinition tt = AssetDefinition.Parse(TramTrainToml + "tram_train = true\n");
            Assert.That(tt.Spec.TramTrain, Is.True);
            Assert.That(tt.Spec.PowerSystems, Is.EquivalentTo(new[] { PowerSystem.Dc750V, PowerSystem.Ac15kV16Hz7 }), "dual-system");
            Assert.That(AssetDefinition.Parse(tt.ToToml()).Spec.TramTrain, Is.True, "round trip");

            ModException e = Assert.Throws<ModException>(() => AssetDefinition.Parse(TramTrainToml + "tram_train = \"yes\"\n"));
            Assert.That(e.Message, Does.Contain("tram_train"));
        }

        [Test]
        public void EveryTramRunsOnLightRailAndOnlyTramTrainsOnTheMainLine()
        {
            byte street = 0, light = (byte)(RailKind.LightRail + 1), commuter = (byte)(RailKind.Commuter + 1), heavy = (byte)(RailKind.Heavy + 1);
            byte highSpeed = (byte)(RailKind.HighSpeed + 1), metro = (byte)(RailKind.Metro + 1);
            PowerSystem[] none = new PowerSystem[0], dual = { PowerSystem.Dc750V, PowerSystem.Ac15kV16Hz7 };

            Assert.That(TramTrains.MayRun(false, street, none, default), Is.True, "street track");
            Assert.That(TramTrains.MayRun(false, light, none, PowerSystem.Dc750V), Is.True, "light rail, as #1111");
            Assert.That(TramTrains.MayRun(false, commuter, none, default), Is.False, "a plain tram keeps off the main line");
            Assert.That(TramTrains.MayRun(true, commuter, dual, PowerSystem.Ac15kV16Hz7), Is.True);
            Assert.That(TramTrains.MayRun(true, heavy, dual, PowerSystem.Ac15kV16Hz7), Is.True);
            Assert.That(TramTrains.MayRun(true, heavy, dual, PowerSystem.Ac25kV50Hz), Is.False, "not under a wire of a system it does not take");
            Assert.That(TramTrains.MayRun(true, heavy, dual, PowerSystem.Ac25kV50Hz, ownPower: true), Is.True, "on a source of its own");
            Assert.That(TramTrains.MayRun(true, heavy, none, PowerSystem.Ac25kV50Hz), Is.True, "a file naming no system takes any");
            Assert.That(TramTrains.MayRun(true, highSpeed, dual, default), Is.False, "never high-speed track");
            Assert.That(TramTrains.MayRun(true, metro, dual, default), Is.False, "nor metro track");
        }

        [Test]
        public void TramTrackJoinsTheMainLineOnlyWhereItEndsAtIt()
        {
            Assert.That(TramTrains.TramTrackJoins(RailKind.LightRail, false), Is.True, "light rail wherever they meet (#1111)");
            Assert.That(TramTrains.TramTrackJoins(RailKind.Commuter, true), Is.True, "a run-on");
            Assert.That(TramTrains.TramTrackJoins(RailKind.Heavy, true), Is.True);
            Assert.That(TramTrains.TramTrackJoins(RailKind.Commuter, false), Is.False, "a tram line crossing a railway stays apart from it");
            Assert.That(TramTrains.TramTrackJoins(RailKind.HighSpeed, true), Is.False);
            Assert.That(TramTrains.TramTrackJoins(RailKind.Metro, true), Is.False);
            Assert.That(TramTrains.TakesTrams(RailKind.Heavy), Is.True);
            Assert.That(TramTrains.TakesTrams(RailKind.Rack), Is.False);
        }
    }
}
