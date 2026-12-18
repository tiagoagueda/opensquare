using System;
using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Monorail switches and junctions (issue #1145): a crossover beside each
    /// terminus (a loop beyond it, suspended), priced and timed into the turn
    /// back; a new line starting on another's station or beam, sharing it, at
    /// a switch that stands on straight beam clear of the platforms; and the
    /// junctions' throw time sharing out how many trains may pass.
    /// </summary>
    public class MonorailJunctionTests
    {
        static MonorailType Straddle => MonorailCatalog.Type(MonorailCatalog.Straddle);
        static MonorailType Suspended => MonorailCatalog.Type(MonorailCatalog.Suspended);

        static float Flat(float x, float z) => 0f;

        static MonorailWaypoint S(float x, float z) => new MonorailWaypoint(x, z, true);
        static MonorailWaypoint Via(float x, float z) => new MonorailWaypoint(x, z, false);

        // Three stations along +Z, at 0, 1000 and 2000.
        static List<MonorailSupport> Host(MonorailType type)
        {
            MonorailLayout host = MonorailLayout.Plan(type, new[] { S(0f, 0f), S(0f, 1000f), S(0f, 2000f) }, Flat);
            Assert.That(host.Ok, Is.True, host.Problem);
            return host.Supports;
        }

        static MonorailJoin Join(List<MonorailSupport> host, float px, float pz, float nx, float nz, params (float X, float Z)[] switches) =>
            MonorailJunctions.Join(Straddle, host, 0, px, pz, nx, nz, switches);

        // Half a platform, a switch's length for the crossover, then half a switch: where a switch past a station stands.
        static float Clear(MonorailType type) => type.StationLength * 0.5f + type.SwitchLengthM * 1.5f;

        [Test]
        public void EveryTerminusHasACrossoverOrALoop()
        {
            MonorailType type = Straddle;
            MonorailLayout line = MonorailLayout.Of(Host(type));
            List<MonorailSwitch> switches = line.Switches(type);
            Assert.That(switches.Count, Is.EqualTo(2));
            float d = type.StationLength * 0.5f + type.SwitchLengthM * 0.5f;
            Assert.That(switches[0].Kind, Is.EqualTo(MonorailSwitchKind.Crossover));
            Assert.That(switches[0].Z, Is.EqualTo(d).Within(0.01f), "past the first platform, toward the line");
            Assert.That(switches[0].Yaw, Is.EqualTo(0f).Within(1e-4f));
            Assert.That(switches[1].Z, Is.EqualTo(2000f - d).Within(0.01f));
            Assert.That(Math.Abs(switches[1].Yaw), Is.EqualTo((float)Math.PI).Within(1e-4f));
            line.CountSwitches(type, out int count, out int loops);
            Assert.That(count, Is.EqualTo(4), "a crossover is two switches");
            Assert.That(loops, Is.EqualTo(0));
            Assert.That(MonorailJunctions.TerminusCents(type), Is.EqualTo(2 * type.SwitchCents));

            // A switch costs several times a railway turnout (EUR 0.2 to 1 million) and takes 10 to 30 s to throw.
            Assert.That(type.SwitchCents / 100.0, Is.InRange(1e6, 10e6));
            Assert.That(type.SwitchThrowSeconds, Is.InRange(10f, 30f));

            // A suspended line turns round a loop beyond each end station, as Wuppertal: no switch.
            MonorailType hung = Suspended;
            MonorailLayout suspended = MonorailLayout.Of(Host(hung));
            List<MonorailSwitch> ends = suspended.Switches(hung);
            Assert.That(ends.Count, Is.EqualTo(2));
            Assert.That(ends[0].Kind, Is.EqualTo(MonorailSwitchKind.Loop));
            Assert.That(ends[0].Z, Is.EqualTo(-(hung.StationLength * 0.5f + hung.LoopRadiusM)).Within(0.01f), "beyond the station");
            suspended.CountSwitches(hung, out int none, out int two);
            Assert.That(none, Is.EqualTo(0));
            Assert.That(two, Is.EqualTo(2));
            Assert.That(MonorailJunctions.TerminusCents(hung), Is.EqualTo((long)Math.Round(MonorailJunctions.LoopMetres(hung) * hung.BeamCentsPerMetre / 2.0)));
        }

        [Test]
        public void TheTurnBackTakesTheCrossoverOrTheLoop()
        {
            MonorailType type = Straddle;
            Assert.That(MonorailJunctions.TerminusSeconds(type),
                Is.EqualTo(type.TurnbackSeconds + type.SwitchThrowSeconds + type.SwitchLengthM / type.SwitchSpeedMs).Within(1e-4));
            MonorailType hung = Suspended;
            Assert.That(MonorailJunctions.TerminusSeconds(hung),
                Is.EqualTo(hung.TurnbackSeconds + MonorailJunctions.LoopMetres(hung) / hung.SwitchSpeedMs).Within(1e-4));

            // The trains' run takes as long as the cycle says.
            MonorailLayout line = MonorailLayout.Plan(type, new[] { S(0f, 0f), S(0f, 1000f), S(0f, 2000f) }, Flat);
            var run = new MonorailRun(type, line.Supports, 3);
            Assert.That(run.CycleSeconds, Is.EqualTo(Monorails.CycleSeconds(type, line.SectionMetres)).Within(1.0));

            // A crossover is thrown for each train coming in and back for the one going out: no closer than that, nor than the signalling.
            Assert.That(MonorailJunctions.MinHeadwaySeconds(type), Is.EqualTo(Math.Max(type.MinHeadwaySeconds, 2 * MonorailJunctions.ThroughSwitchSeconds(type))));
            var slow = new MonorailType
            {
                Id = "slow", CarsPerTrain = 4, CarLengthM = 15f, MinHeadwaySeconds = 60, SwitchThrowSeconds = 60f, SwitchLengthM = 25f, SwitchSpeedMs = 5f,
            };
            Assert.That(MonorailJunctions.MinHeadwaySeconds(slow), Is.EqualTo(2 * (60.0 + 85.0 / 5.0)).Within(1e-6), "a slow switch sets the headway");
            Assert.That(Monorails.MaxTrains(slow, 1540), Is.EqualTo(10));
        }

        [Test]
        public void ALineMayStartAtASwitchOnAnothersBeam()
        {
            List<MonorailSupport> host = Host(Straddle);

            // Clicked 3 m off the beam at 510 m, heading off to the right and on: the trains come from the first station.
            MonorailJoin ahead = Join(host, 3f, 510f, 300f, 900f);
            Assert.That(ahead.Ok, Is.True, ahead.Problem);
            Assert.That(ahead.Z, Is.EqualTo(510f).Within(0.01f));
            Assert.That(ahead.X, Is.EqualTo(0f).Within(0.01f), "on the beam");
            Assert.That(ahead.Y, Is.EqualTo(Straddle.BeamHeightM).Within(0.01f));
            Assert.That(ahead.DirZ, Is.EqualTo(1f).Within(1e-4f));
            Assert.That(ahead.Shared[0].Station, Is.True);
            Assert.That(ahead.Shared[0].Z, Is.EqualTo(0f));
            int before = 0;
            foreach (MonorailSupport s in host) if (s.Z < 510f) before++;
            Assert.That(ahead.Shared.Count, Is.EqualTo(before));
            Assert.That(ahead.Flags, Is.EqualTo(MonorailJunctions.JoinSwitch | MonorailJunctions.SharesCrossover), "the first station's crossover turns its trains");

            // Heading back down the line: from the middle station, whose crossover it builds.
            MonorailJoin back = Join(host, 0f, 510f, 300f, 100f);
            Assert.That(back.Ok, Is.True, back.Problem);
            Assert.That(back.Shared[0].Z, Is.EqualTo(1000f));
            Assert.That(back.DirZ, Is.EqualTo(-1f).Within(1e-4f));
            Assert.That(back.Flags, Is.EqualTo(MonorailJunctions.JoinSwitch));
            foreach (MonorailSupport s in back.Shared) Assert.That(s.Z, Is.GreaterThan(510f));
        }

        [Test]
        public void ALineMayStartAtAnothersStation()
        {
            MonorailType type = Straddle;
            List<MonorailSupport> host = Host(type);

            // On the middle station's platform: it shares the station, and its switches stand past the platform and the room for a crossover.
            MonorailJoin mid = Join(host, 2f, 1010f, 300f, 1500f);
            Assert.That(mid.Ok, Is.True, mid.Problem);
            Assert.That(mid.Shared[0].Station, Is.True);
            Assert.That(mid.Shared[0].Z, Is.EqualTo(1000f));
            Assert.That(mid.Z, Is.EqualTo(1000f + Clear(type)).Within(0.01f));
            Assert.That(mid.Flags, Is.EqualTo(MonorailJunctions.JoinSwitch));

            // At the last station, heading back: the host's crossover there serves.
            MonorailJoin end = Join(host, 0f, 2000f, 300f, 1500f);
            Assert.That(end.Ok, Is.True, end.Problem);
            Assert.That(end.Z, Is.EqualTo(2000f - Clear(type)).Within(0.01f));
            Assert.That((end.Flags & MonorailJunctions.SharesCrossover) != 0, Is.True);

            // Carrying on past the last station: no switch, the platforms shared.
            MonorailJoin on = Join(host, 0f, 2000f, 0f, 3000f);
            Assert.That(on.Ok, Is.True, on.Problem);
            Assert.That(on.Switch, Is.False);
            Assert.That(on.Shared.Count, Is.EqualTo(1));
            Assert.That(on.Z, Is.EqualTo(2000f + type.StationLength * 0.5f).Within(0.01f));

            // Not past a suspended line's end: its loop is there.
            MonorailJoin hung = MonorailJunctions.Join(Suspended, Host(Suspended), 0, 0f, 2000f, 0f, 3000f, null);
            Assert.That(hung.Ok, Is.False);
        }

        [Test]
        public void SwitchesAreRefusedOnCurvesPlatformsAndEachOther()
        {
            MonorailType type = Straddle;
            List<MonorailSupport> host = Host(type);
            Assert.That(Join(host, 0f, 1050f, 300f, 1500f).Problem, Is.EqualTo("A switch cannot stand at a station's platform."));
            Assert.That(Join(host, 0f, 1080f, 300f, 1500f).Ok, Is.True, "past the platform and the crossover's room");
            Assert.That(Join(host, 0f, 1500f, 300f, 1900f, (0f, 1490f)).Problem, Is.EqualTo("Another switch is too close."));
            Assert.That(Join(host, 0f, 1500f, 300f, 1900f, (0f, 1400f)).Ok, Is.True);

            // A bend of 90 degrees round 100 m at (0, 800): its middle is on the curve.
            MonorailLayout bend = MonorailLayout.Plan(type, new[] { S(0f, 0f), Via(0f, 800f), S(800f, 800f) }, Flat);
            Assert.That(bend.Ok, Is.True, bend.Problem);
            float m = 100f - 100f * (float)Math.Sqrt(0.5);
            MonorailJoin curve = MonorailJunctions.Join(type, bend.Supports, 0, m, 700f + 100f * (float)Math.Sqrt(0.5), 400f, 400f, null);
            Assert.That(curve.Problem, Is.EqualTo("The beam curves too tightly here for a switch."));
        }

        [Test]
        public void TheBranchCurvesOffTheBeamOnTheLeastRadius()
        {
            float r = Straddle.MinCurveRadiusM;

            // A point a radius to the side and two ahead: the beam turns 30 degrees, the legs meeting r tan 15 degrees ahead.
            Assert.That(MonorailJunctions.Departure(Straddle, 0f, 0f, 0f, 1f, r, 2f * r, out bool bend, out float bx, out float bz), Is.Null);
            Assert.That(bend, Is.True);
            Assert.That(bx, Is.EqualTo(0f).Within(1e-3f));
            Assert.That(bz, Is.EqualTo(r * (float)Math.Tan(Math.PI / 12)).Within(0.01f));

            // Straight ahead: no bend. Behind: it would turn back on itself.
            Assert.That(MonorailJunctions.Departure(Straddle, 0f, 0f, 0f, 1f, 0f, 500f, out bool straight, out float _, out float _), Is.Null);
            Assert.That(straight, Is.False);
            Assert.That(MonorailJunctions.Departure(Straddle, 0f, 0f, 0f, 1f, 10f, -500f, out bool _, out float _, out float _), Is.Not.Null);

            // Too close beside it to turn to.
            Assert.That(MonorailJunctions.Departure(Straddle, 0f, 0f, 0f, 1f, 50f, 10f, out bool _, out float _, out float _), Is.Not.Null);
        }

        [Test]
        public void ABranchSharesTheBeamBackToItsStationAndPaysForItsOwn()
        {
            MonorailType type = Straddle;
            List<MonorailSupport> host = Host(type);
            MonorailJoin join = Join(host, 0f, 510f, 400f, 1300f);
            MonorailLayout branch = MonorailLayout.Plan(type, join, new[] { S(0f, 510f), S(400f, 1300f) }, Flat);
            Assert.That(branch.Ok, Is.True, branch.Problem);
            Assert.That(branch.Shared, Is.EqualTo(join.Shared.Count));
            Assert.That(branch.Stations, Is.EqualTo(2));
            Assert.That(branch.OwnStations, Is.EqualTo(1));
            Assert.That(branch.SectionMetres.Count, Is.EqualTo(1));

            // Its own beam leaves at the switch, at the host's height, with no pier of its own there, along the host's beam.
            MonorailSupport q = branch.Supports[branch.Shared];
            Assert.That(q.Z, Is.EqualTo(510f).Within(0.01f));
            Assert.That(q.Y, Is.EqualTo(join.Y).Within(0.01f));
            Assert.That(q.Pier, Is.False);
            MonorailSupport after = branch.Supports[branch.Shared + 1];
            double leaving = Math.Atan2(after.X - q.X, after.Z - q.Z);
            Assert.That(Math.Abs(leaving), Is.LessThan(MonorailLayout.ArcStep), "tangent to the host's beam");
            for (int i = 1; i < branch.Supports.Count; i++)
            {
                MonorailSupport a = branch.Supports[i - 1], b = branch.Supports[i];
                Assert.That(Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z)), Is.GreaterThan(0.005), "no point twice, at " + i);
                Assert.That(Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z)), Is.LessThanOrEqualTo(type.MaxSpanM + 0.01), "spans at " + i);
            }

            // It pays for its own beam, piers and station, the junction's two switches and the crossover at its far end; not the shared ones.
            Assert.That(branch.SharedMetres, Is.EqualTo(510f).Within(0.5f));
            branch.CountSwitches(type, out int switches, out int loops);
            Assert.That(switches, Is.EqualTo(4));
            Assert.That(loops, Is.EqualTo(0));
            long expected = (long)Math.Round(branch.OwnBeamMetres) * type.BeamCentsPerMetre + branch.OwnPiers * type.PierCents
                + (long)Math.Round(branch.PierMetres) * type.PierCentsPerMetre + type.StationCents + 4 * type.SwitchCents + 2 * type.TrainCents;
            Assert.That(branch.BuildCents(type, 2), Is.EqualTo(expected));
            Assert.That(branch.OwnPiers, Is.LessThan(branch.Piers));

            // The switch is drawn at the junction, the branch leaving to the right of the beam (+x).
            MonorailSwitch junction = branch.Switches(type).Find(w => w.Kind == MonorailSwitchKind.Branch);
            Assert.That(junction.Z, Is.EqualTo(510f).Within(0.01f));
            Assert.That(junction.Side, Is.EqualTo(1f));

            // As built, it reads back the same.
            MonorailLayout built = MonorailLayout.Of(branch.Supports, branch.Shared, branch.JoinFlags);
            Assert.That(built.BuildCents(type, 2), Is.EqualTo(expected - (long)Math.Round(branch.PierMetres) * type.PierCentsPerMetre), "a line read back has no pier heights");

            // Its trains run from the shared station through the switch and out, smoothly.
            var run = new MonorailRun(type, branch.Supports, 2);
            Assert.That(run.TrainAt(0, 0.0, out float px, out float py, out float pz, out float _), Is.True);
            const double dt = 0.5;
            for (double t = dt; t < run.CycleSeconds; t += dt)
            {
                run.TrainAt(0, t, out float x, out float y, out float z, out float _);
                float step = (float)Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py) + (z - pz) * (z - pz));
                Assert.That(step, Is.LessThanOrEqualTo(type.TopSpeedMs * dt + 0.5f), "no jumps at t = " + t);
                px = x;
                py = y;
                pz = z;
            }
        }

        [Test]
        public void ASecondBranchToTheOtherSideMakesTheSwitchThreeWay()
        {
            MonorailType type = Straddle;
            List<MonorailSupport> host = Host(type);
            MonorailJoin first = Join(host, 0f, 510f, 400f, 1300f);
            MonorailLayout right = MonorailLayout.Plan(type, first, new[] { S(0f, 510f), S(400f, 1300f) }, Flat);
            Assert.That(right.Ok, Is.True, right.Problem);
            MonorailSwitch branch = right.Switches(type).Find(w => w.Kind == MonorailSwitchKind.Branch);
            var on = new List<MonorailSwitchAt> { MonorailSwitchAt.Of(branch) };

            // Started a few metres on, leaving to the left the same way: it leaves at the same switch, now three-way.
            MonorailJoin left = MonorailJunctions.JoinAt(type, host, 0, -2f, 518f, -400f, 1300f, on);
            Assert.That(left.Ok, Is.True, left.Problem);
            Assert.That(left.Z, Is.EqualTo(510f).Within(0.01f), "at the first branch's switch");
            Assert.That(left.Flags & MonorailJunctions.JoinThreeWay, Is.EqualTo(MonorailJunctions.JoinThreeWay));
            MonorailLayout other = MonorailLayout.Plan(type, left, new[] { S(-2f, 518f), S(-400f, 1300f) }, Flat);
            Assert.That(other.Ok, Is.True, other.Problem);
            MonorailSwitch three = other.Switches(type).Find(w => w.Kind == MonorailSwitchKind.ThreeWay);
            Assert.That(three.Kind, Is.EqualTo(MonorailSwitchKind.ThreeWay));
            Assert.That(three.Side, Is.EqualTo(-1f), "to the left");
            other.CountSwitches(type, out int switches, out int _);
            Assert.That(switches, Is.EqualTo(4), "its tongues on each beam and its far crossover, priced as a branch's");

            // To the same side, or heading back down the line, it is still too close; and a three-way switch takes no fourth way.
            Assert.That(MonorailJunctions.JoinAt(type, host, 0, 2f, 518f, 400f, 1200f, on).Problem, Is.EqualTo("Another switch is too close."));
            Assert.That(MonorailJunctions.JoinAt(type, host, 0, -2f, 518f, -400f, 100f, on).Problem, Is.EqualTo("Another switch is too close."));
            on.Add(MonorailSwitchAt.Of(three));
            on[0] = new MonorailSwitchAt { X = on[0].X, Z = on[0].Z, DirX = on[0].DirX, DirZ = on[0].DirZ, SideX = on[0].SideX, SideZ = on[0].SideZ, ThreeWay = true };
            Assert.That(MonorailJunctions.JoinAt(type, host, 0, -2f, 518f, -400f, 1300f, on).Problem, Is.EqualTo("This switch already has a branch to each side."));
        }

        [Test]
        public void ALineMayJoinOtherLinesAtBothEnds()
        {
            MonorailType type = Straddle;
            List<MonorailSupport> a = Host(type);
            MonorailLayout other = MonorailLayout.Plan(type, new[] { S(1000f, 0f), S(1000f, 1000f), S(1000f, 2000f) }, Flat);
            Assert.That(other.Ok, Is.True, other.Problem);
            List<MonorailSupport> b = other.Supports;

            // From a switch on the first line at 510 m, through a station of its own, to a switch on the second at 1490 m.
            MonorailWaypoint[] points = { S(0f, 510f), S(500f, 1000f), S(1000f, 1490f) };
            MonorailJoin start = Join(a, 0f, 510f, 500f, 1000f);
            MonorailJoin end = MonorailJunctions.Join(type, b, 0, 1000f, 1490f, 500f, 1000f, null);
            Assert.That(start.Ok && end.Ok, Is.True, start.Problem ?? end.Problem);
            MonorailLayout link = MonorailLayout.Plan(type, start, end, points, Flat);
            Assert.That(link.Ok, Is.True, link.Problem);
            Assert.That(link.Shared, Is.EqualTo(start.Shared.Count));
            Assert.That(link.EndShared, Is.EqualTo(end.Shared.Count));
            Assert.That(link.Stations, Is.EqualTo(3));
            Assert.That(link.OwnStations, Is.EqualTo(1));
            Assert.That(link.SectionMetres.Count, Is.EqualTo(2));

            // It ends at the second line's last station, over its beam from the switch, its own beam joining at that beam's height with no pier of its own.
            MonorailSupport last = link.Supports[link.Supports.Count - 1];
            Assert.That(last.Station, Is.True);
            Assert.That(last.X, Is.EqualTo(1000f).Within(0.01f));
            Assert.That(last.Z, Is.EqualTo(2000f).Within(0.01f));
            MonorailSupport q = link.Supports[link.OwnLast];
            Assert.That(q.Z, Is.EqualTo(1490f).Within(0.01f));
            Assert.That(q.Y, Is.EqualTo(end.Y).Within(0.01f));
            Assert.That(q.Pier, Is.False);
            MonorailSupport before = link.Supports[link.OwnLast - 1];
            Assert.That(Math.Abs(before.X - q.X), Is.LessThan(Math.Abs(before.Z - q.Z) * 0.1f), "tangent to the second line's beam");
            for (int i = 1; i < link.Supports.Count; i++)
            {
                MonorailSupport p0 = link.Supports[i - 1], p1 = link.Supports[i];
                double d = Math.Sqrt((p1.X - p0.X) * (p1.X - p0.X) + (p1.Z - p0.Z) * (p1.Z - p0.Z));
                Assert.That(d, Is.GreaterThan(0.005), "no point twice, at " + i);
                Assert.That(d, Is.LessThanOrEqualTo(type.MaxSpanM + 0.01), "spans at " + i);
            }

            // Both lines' end stations are their termini: their crossovers serve, and it pays for the two junctions only.
            List<MonorailSwitch> switches = link.Switches(type);
            Assert.That(switches.FindAll(w => w.Kind == MonorailSwitchKind.Branch).Count, Is.EqualTo(2));
            Assert.That(switches.Find(w => w.AtEnd).Z, Is.EqualTo(1490f).Within(0.01f));
            Assert.That(switches.Find(w => w.AtEnd).Side, Is.EqualTo(1f), "heading down the second line, the line leaves to its right (-x)");
            link.CountSwitches(type, out int count, out int _);
            Assert.That(count, Is.EqualTo(4));
            Assert.That(link.BranchSwitches, Is.EqualTo(2));
            Assert.That(link.CycleSeconds(type), Is.EqualTo(Monorails.CycleSeconds(type, link.SectionMetres) + 4 * MonorailJunctions.BranchSlowSeconds(type)).Within(1e-6));
            Assert.That(link.OwnBeamMetres, Is.LessThan(link.BeamMetres - 1000f), "the shared stretches are not paid for again");

            // Read back as built, the same.
            MonorailLayout built = MonorailLayout.Of(link.Supports, link.Shared, link.JoinFlags, link.EndShared, link.EndJoinFlags);
            Assert.That(built.OwnStations, Is.EqualTo(1));
            Assert.That(built.OwnPiers, Is.EqualTo(link.OwnPiers));
            Assert.That(built.Switches(type).Count, Is.EqualTo(switches.Count));

            // Its trains run from one line's station to the other's, smoothly.
            var run = new MonorailRun(type, link.Supports, 2, link.BranchSwitches);
            Assert.That(run.TrainAt(0, 0.0, out float px, out float py, out float pz, out float _), Is.True);
            const double dt = 0.5;
            for (double t = dt; t < run.CycleSeconds; t += dt)
            {
                run.TrainAt(0, t, out float x, out float y, out float z, out float _);
                float step = (float)Math.Sqrt((x - px) * (x - px) + (y - py) * (y - py) + (z - pz) * (z - pz));
                Assert.That(step, Is.LessThanOrEqualTo(type.TopSpeedMs * dt + 0.5f), "no jumps at t = " + t);
                px = x;
                py = y;
                pz = z;
            }
        }

        [Test]
        public void ABranchsTrainsSlowThroughItsSwitch()
        {
            MonorailType type = Straddle;

            // Down from top speed to the switch's and back up, and the whole train through the switch slowly.
            double v = type.TopSpeedMs, u = type.SwitchSpeedMs;
            double slow = (v - u) * (v - u) / (type.AccelerationMs2 * v) + (type.SwitchLengthM + type.TrainLengthM) * (1.0 / u - 1.0 / v);
            Assert.That(MonorailJunctions.BranchSlowSeconds(type), Is.EqualTo(slow).Within(1e-9));
            Assert.That(slow, Is.InRange(5.0, 60.0), "some seconds each time");
            Assert.That(MonorailJunctions.BranchSlowSeconds(null), Is.EqualTo(0));

            // The branch's trains take it out and back: twice round its cycle.
            List<MonorailSupport> host = Host(type);
            MonorailJoin join = Join(host, 0f, 510f, 400f, 1300f);
            MonorailLayout branch = MonorailLayout.Plan(type, join, new[] { S(0f, 510f), S(400f, 1300f) }, Flat);
            Assert.That(branch.Ok, Is.True, branch.Problem);
            Assert.That(branch.BranchSwitches, Is.EqualTo(1));
            Assert.That(branch.CycleSeconds(type), Is.EqualTo(Monorails.CycleSeconds(type, branch.SectionMetres) + 2 * slow).Within(1e-6));
            MonorailLayout built = MonorailLayout.Of(branch.Supports, branch.Shared, branch.JoinFlags);
            Assert.That(built.CycleSeconds(type), Is.EqualTo(branch.CycleSeconds(type)).Within(1e-6), "as built, the same");

            // The host's trains run straight on: no slowing, and a line carried on past another's end has no switch either.
            MonorailLayout main = MonorailLayout.Of(host);
            Assert.That(main.BranchSwitches, Is.EqualTo(0));
            Assert.That(main.CycleSeconds(type), Is.EqualTo(Monorails.CycleSeconds(type, main.SectionMetres)));
            MonorailJoin past = Join(host, 0f, 2000f, 0f, 3000f);
            Assert.That(past.Ok, Is.True, past.Problem);
            Assert.That(past.Switch, Is.False);
            MonorailLayout onward = MonorailLayout.Plan(type, past, new[] { S(0f, 2000f), S(0f, 3000f) }, Flat);
            Assert.That(onward.Ok, Is.True, onward.Problem);
            Assert.That(onward.BranchSwitches, Is.EqualTo(0));

            // The trains in motion lose the same time each way, so their cycle is the line's.
            var plain = new MonorailRun(type, branch.Supports, 2);
            var slowed = new MonorailRun(type, branch.Supports, 2, branch.BranchSwitches);
            Assert.That(slowed.CycleSeconds - plain.CycleSeconds, Is.EqualTo(2 * slow).Within(1e-3));
        }

        [Test]
        public void ABranchCannotClimbOffTheBeamTooSteeply()
        {
            MonorailType type = Straddle;
            MonorailJoin join = Join(Host(type), 0f, 510f, 0f, 1400f);
            MonorailLayout cliff = MonorailLayout.Plan(type, join, new[] { S(0f, 510f), S(0f, 1400f) }, (x, z) => z > 540f ? 25f : 0f);
            Assert.That(cliff.Ok, Is.False);
            Assert.That(cliff.Problem, Is.EqualTo("The new line cannot leave the beam here: the ground ahead rises too steeply."));
            Assert.That(MonorailLayout.Plan(type, join, new[] { S(0f, 510f), S(0f, 1400f) }, Flat).Ok, Is.True);

            // Its first station too near the one it shares.
            MonorailJoin early = Join(Host(type), 0f, 300f, 0f, 350f);
            Assert.That(early.Ok, Is.True, early.Problem);
            Assert.That(MonorailLayout.Plan(type, early, new[] { S(0f, 300f), S(0f, 350f) }, Flat).Problem, Is.EqualTo("Two stations are too close together."));
        }

        [Test]
        public void LinesSharingAJunctionShareItsTrains()
        {
            MonorailType type = Straddle;
            double perHour = MonorailJunctions.JunctionTrainsPerHour(type);
            Assert.That(perHour, Is.EqualTo(3600.0 / type.MinHeadwaySeconds).Within(1e-9));
            const double cycle = 1800;
            Assert.That(MonorailJunctions.MaxTrains(type, cycle, 0), Is.EqualTo(Monorails.MaxTrains(type, cycle)));
            Assert.That(MonorailJunctions.MaxTrains(type, cycle, perHour - 10), Is.EqualTo(5), "ten an hour left, round a half-hour cycle");
            Assert.That(MonorailJunctions.MaxTrains(type, cycle, perHour), Is.EqualTo(1), "at least one");
            Assert.That(MonorailJunctions.TrainsPerHour(cycle, 5), Is.EqualTo(10).Within(1e-9));
            Assert.That(MonorailJunctions.TrainsPerHour(0, 5), Is.EqualTo(0));
        }
    }
}
