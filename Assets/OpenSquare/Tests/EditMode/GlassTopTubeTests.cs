using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The glass-topped vacuum tube (issue #1179): a preset beside every closed tube's, half as dear
    /// again a metre, kept by its id in a save, offered in the track menu's rows and the console's
    /// words; its pods seen running, hidden in a closed tube or a tunnel, and docked at a station
    /// between its two airlocks (<see cref="TubeView"/>).
    /// </summary>
    public class GlassTopTubeTests
    {
        const string Closed = "core.rail.vacuum-tube-double-none-standard";
        const string Glazed = "core.rail.vacuum-tube-double-none-standard-glazed";

        static byte Tube => (byte)(RailKind.VacuumTube + 1);

        [TearDown]
        public void TearDown()
        {
            RailRules.Current = null;
            RailPresets.ResetToBuiltIn();
        }

        [Test]
        public void EveryVacuumTubePresetHasAGlassToppedTwin()
        {
            foreach (string tracks in new[] { "single", "double" })
            {
                string closed = "core.rail.vacuum-tube-" + tracks + "-none-standard";
                Assert.That(RailPresets.Ids, Has.Member(closed));
                Assert.That(RailPresets.Ids, Has.Member(closed + "-" + RailPresets.GlazedWord));
                Assert.That(RailPresets.Get(closed).Glazed, Is.False);
                RailCrossSection glazed = RailPresets.Get(closed + "-" + RailPresets.GlazedWord);
                Assert.That(glazed.Glazed, Is.True);
                Assert.That(glazed.Kind, Is.EqualTo(RailKind.VacuumTube));
                Assert.That(glazed.Name, Is.EqualTo(RailPresets.GlazedName));
                Assert.That(glazed.Strips, Is.EqualTo(RailPresets.Get(closed).Strips), "the same twin tubes, only glazed");
            }
        }

        [Test]
        public void NoOtherKindOfTrackIsGlazed()
        {
            RailRules rules = RailRules.Current;
            foreach (RailKind kind in new[] { RailKind.LightRail, RailKind.Metro, RailKind.Commuter, RailKind.Heavy, RailKind.HighSpeed, RailKind.Rack, RailKind.Maglev })
            {
                Assert.That(RailPresets.OffersGlazed(kind, rules), Is.False, kind.ToString());
                Assert.That(RailPresets.Compose(kind, 2, Electrification.None, rules, glazed: true).Glazed, Is.False, kind.ToString());
            }

            Assert.That(RailPresets.OffersGlazed(RailKind.VacuumTube, rules), Is.True);
            foreach (string id in RailPresets.Ids)
            {
                RailCrossSection s = RailPresets.Get(id);
                Assert.That(s.Glazed, Is.EqualTo(id.EndsWith("-" + RailPresets.GlazedWord)), id);
                if (s.Glazed) Assert.That(s.Kind, Is.EqualTo(RailKind.VacuumTube), id);
            }
        }

        [Test]
        public void TheGlassToppedTubeCostsHalfAsMuchAgainToBuildAndKeep()
        {
            RailRules rules = RailRules.Current;
            RailCrossSection closed = RailPresets.Get(Closed), glazed = RailPresets.Get(Glazed);
            Assert.That(rules.Kind(RailKind.VacuumTube).GlazedPremiumBp, Is.EqualTo(5_000), "in the rules' data, where a ruleset retunes it");
            Assert.That(rules.CostPerMetreCents(glazed) * 2, Is.EqualTo(rules.CostPerMetreCents(closed) * 3));
            Assert.That(rules.UpkeepPerKmCents(glazed) * 2, Is.EqualTo(rules.UpkeepPerKmCents(closed) * 3));

            // A ruleset's figure is the one used.
            RailRules dearer = rules.Clone();
            dearer.Kind(RailKind.VacuumTube).GlazedPremiumBp = 10_000;
            Assert.That(dearer.CostPerMetreCents(glazed), Is.EqualTo(dearer.CostPerMetreCents(closed) * 2));
        }

        [Test]
        public void ASavedSegmentKeepsItsGlassByItsPresetId()
        {
            // A segment keeps its cross-section's preset id (core.roads), so the flag comes back from the id.
            Assert.That(Glazed.Length, Is.LessThanOrEqualTo(RailPresets.MaxIdBytes));
            Assert.That(RailPresets.Get(Glazed).Glazed, Is.True);
            Assert.That(RailPresets.Get(Glazed).Clone().Glazed, Is.True, "copied for undo and mirroring");
            Assert.That(RailPresets.Get(Glazed).Mirrored().Glazed, Is.True);
            // A save from before has only closed tubes: their ids are unchanged.
            Assert.That(RailPresets.Get(Closed).Glazed, Is.False);
        }

        [Test]
        public void TheTrackMenuAndTheConsoleSwitchBetweenClosedAndGlazed()
        {
            RailRules rules = RailRules.Current;
            RailCrossSection closed = RailPresets.Get(Closed), glazed = RailPresets.Get(Glazed);
            Assert.That(RailPicker.With(closed, rules, glazed: true), Is.EqualTo(Glazed));
            Assert.That(RailPicker.With(glazed, rules, glazed: false), Is.EqualTo(Closed));
            Assert.That(RailPicker.With(glazed, rules, tracks: 1), Is.EqualTo("core.rail.vacuum-tube-single-none-standard-glazed"), "the glass stays when another axis changes");
            Assert.That(RailPicker.With(RailPresets.Get(RailPresets.Default), rules, glazed: true), Is.Null, "no glass on a railway");

            var choice = new RailPresetChoice();
            Assert.That(choice.Apply(new[] { "vacuum-tube", "double", "none", "glazed" }, rules), Is.Null);
            Assert.That(choice.Section(rules).Id, Is.EqualTo(Glazed));
            Assert.That(choice.Apply(new[] { "closed" }, rules), Is.Null);
            Assert.That(choice.Section(rules).Id, Is.EqualTo(Closed));
            choice.From(glazed);
            Assert.That(choice.Glazed, Is.True);
        }

        [Test]
        public void APackagesTubeMayBeGlazedButNoOtherTrack()
        {
            var rails = new List<RailCrossSection>();
            var errors = new List<string>();
            RoadPresetFile.Parse("test.pack: roads.toml", "[\"test.rail.glass\"]\nnetwork = \"rail\"\nkind = \"vacuum_tube\"\nspeed = 600\nglazed = true\nstrips = [\"cess 1\", \"track both main 5 1435\", \"cess 1\"]\n" +
                "[\"test.rail.bad\"]\nnetwork = \"rail\"\nkind = \"heavy\"\nspeed = 100\nglazed = true\nstrips = [\"cess 3\", \"track both main 4 1435\", \"cess 3\"]\n",
                new List<RoadPresetData>(), rails, errors);
            Assert.That(rails, Has.Count.EqualTo(1));
            Assert.That(rails[0].Glazed, Is.True);
            Assert.That(errors, Has.Count.EqualTo(1));
            Assert.That(errors[0], Does.Contain("glazed"));
            Assert.That(RoadPresetFile.Write(new RoadPresetData[0], rails), Does.Contain("glazed = true"));
        }

        [Test]
        public void PodsAreHiddenInAClosedTubeAndSeenThroughGlass()
        {
            RailRules rules = RailRules.Current;
            Assert.That(TubeView.IsTube(Tube, rules), Is.True);
            Assert.That(TubeView.IsTube((byte)(RailKind.Heavy + 1), rules), Is.False);
            Assert.That(TubeView.IsTube(0, rules), Is.False);
            Assert.That(TubeView.HidesPods(glazed: false), Is.True, "a closed tube");
            Assert.That(TubeView.HidesPods(glazed: true), Is.False, "seen through the glass");
            // The stock stands on the tube's floor as drawn (#1228), the tube round it as its profile says.
            Assert.That(TubeView.PodLift(), Is.EqualTo(0f));
            Assert.That(TubeView.TubeCentreHeight, Is.EqualTo(TubeProfile.RunningLevelOverLine + TubeProfile.CentreHeight).Within(1e-5));
        }

        [Test]
        public void AStationsAirlocksStandBeyondItsPlatformAndThePodDocksBetweenThem()
        {
            const double platform = 60, pod = 30;
            (double before, double after) = TubeView.AirlockCentres(platform);
            Assert.That(before, Is.EqualTo(-(30 + TubeView.AirlockLength / 2)).Within(1e-9));
            Assert.That(after, Is.EqualTo(30 + TubeView.AirlockLength / 2).Within(1e-9));
            Assert.That(TubeView.DockingStretch(platform), Is.EqualTo((-30.0, 30.0)));
            // A train stands centred on its station (BusService: its front half its length past the middle).
            Assert.That(TubeView.Docked(pod, pod / 2, platform), Is.True);
            Assert.That(TubeView.Docked(pod, 40, platform), Is.False, "its nose in the airlock");
            Assert.That(TubeView.Docked(70, 35, platform), Is.False, "longer than the platform");
        }

        [Test]
        public void AGlassTopTubeUndergroundIsRefusedInPlainWords()
        {
            // The plan puts the refusal where a tunnel's problem goes; the player reads it as it stands,
            // with no hint to dig deeper.
            var facts = new BuildProblemFacts
            {
                Problem = BuildProblem.Tunnel,
                Noun = WayNoun.Railway,
                TunnelProblem = TubeView.GlazedUnderground,
                TunnelDeeper = float.NaN,
            };
            Assert.That(BuildProblemText.Sentence(facts), Is.EqualTo(TubeView.GlazedUnderground));
            Assert.That(TubeView.GlazedUnderground, Does.Contain("glass-topped").And.Contain("tunnel"));
        }

        [Test]
        public void AnAirlockWrapsTheTubeBesideThePlatform()
        {
            // Twin tubes 6 m apart along +X at 7 m up; the station to the north (+Z).
            double edge = 3.0 + 1.7;
            Assert.That(TubeView.ServedTubeOffset(edge), Is.EqualTo(3.0).Within(1e-9));
            Assert.That(TubeView.AirlockAt(100, 7, 50, 1, 0, 100, 90, edge, out double x, out double y, out double z), Is.True);
            Assert.That(x, Is.EqualTo(100).Within(1e-9));
            Assert.That(z, Is.EqualTo(53.0).Within(1e-9));
            Assert.That(y, Is.EqualTo(7 + TubeView.TubeCentreHeight).Within(1e-5));
            // The twin across the line.
            Assert.That(TubeView.AirlockAt(100, 7, 50, -1, 0, 100, 10, edge, out _, out _, out z), Is.True);
            Assert.That(z, Is.EqualTo(47.0).Within(1e-9));
            Assert.That(TubeView.AirlockAt(0, 0, 0, 0, 0, 0, 10, edge, out _, out _, out _), Is.False);
        }

        [Test]
        public void TheTubeIsGlazedBesideAStationsPlatformOnTheSegmentItLiesOn()
        {
            // A 60 m platform whose middle lies half way along a 300 m segment running its way: 30 m either side.
            Assert.That(TubeView.DockOnCurve(0.5, true, 0, 60, 300, out double from, out double to), Is.True);
            Assert.That(from, Is.EqualTo(0.4).Within(1e-9));
            Assert.That(to, Is.EqualTo(0.6).Within(1e-9));
            // The segment runs the other way: the same stretch.
            Assert.That(TubeView.DockOnCurve(0.5, false, 0, 60, 300, out from, out to), Is.True);
            Assert.That(from, Is.EqualTo(0.4).Within(1e-9));
            Assert.That(to, Is.EqualTo(0.6).Within(1e-9));
            // The platform's far end lies 6 m into the next segment (100 m long, running the platform's way):
            // only those 6 m of it, from its start.
            Assert.That(TubeView.DockOnCurve(0.06, true, 30, 60, 100, out from, out to), Is.True);
            Assert.That(from, Is.EqualTo(0).Within(1e-9));
            Assert.That(to, Is.EqualTo(0.06).Within(1e-9));
            // A segment the platform does not reach, and nothing to draw on.
            Assert.That(TubeView.DockOnCurve(1.5, true, 0, 60, 100, out _, out _), Is.False);
            Assert.That(TubeView.DockOnCurve(0.5, true, 0, 60, 0, out _, out _), Is.False);
        }
    }
}
