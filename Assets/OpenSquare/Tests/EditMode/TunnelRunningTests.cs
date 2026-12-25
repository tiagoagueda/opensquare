using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Underground;
using Unity.Mathematics;
using Lane = OpenSquare.Core.Traffic.Lane;
using LaneKind = OpenSquare.Core.Traffic.LaneKind;
using TrafficNetwork = OpenSquare.Core.Traffic.TrafficNetwork;

namespace OpenSquare.Tests
{
    /// <summary>What happens in tunnels over the years (#1679): the rules, and the slow entrances on the tracks.</summary>
    public class TunnelRunningTests
    {
        static readonly TunnelRules Rules = new TunnelRules();

        // ---- entrances

        [Test]
        public void TrainsSlowOnlyWithoutALongEnoughHood()
        {
            float needed = PressureWave.HoodLength(TunnelUse.HighSpeed, 300f, 63.4f, 5000f);
            Assert.That(needed, Is.GreaterThan(5f));
            Assert.That(TunnelMouths.SlowTo(TunnelUse.HighSpeed, 300f, 0f, 63.4f, 5000f), Is.InRange(180f, 290f));
            Assert.That(TunnelMouths.SlowTo(TunnelUse.HighSpeed, 300f, needed, 63.4f, 5000f), Is.EqualTo(0f), "its own hood is enough");
            Assert.That(TunnelMouths.SlowTo(TunnelUse.MainLine, 160f, 0f, 63.4f, 5000f), Is.EqualTo(0f));
            Assert.That(TunnelMouths.SlowTo(TunnelUse.Metro, 300f, 0f, 20f, 5000f), Is.EqualTo(0f), "a metro makes no such wave");
        }

        /// <summary>A double-track high-speed line along x: open, a tunnel in two segments, open.</summary>
        static NetworkInput Line(float speed, float hood, int[] half = null)
        {
            CrossSection rail = RoadPresets.Get(RailPresets.DefaultId(RailKind.HighSpeed, 2, Electrification.Overhead, RailRules.Current));
            var input = new NetworkInput();
            float3[] at = { float3.zero, new float3(1000, 0, 0), new float3(3000, 0, 0), new float3(5000, 0, 0), new float3(6000, 0, 0) };
            foreach (float3 p in at) input.Nodes.Add(new NetworkInput.Node { Position = p });
            for (int i = 0; i < 4; i++)
            {
                bool tunnel = i == 1 || i == 2;
                input.Segments.Add(new NetworkInput.Segment { Key = (ulong)(i + 1), Start = i, End = i + 1, Curve = Bezier3.Line(at[i], at[i + 1]), Section = rail, Tunnel = tunnel });
            }

            if (speed > 0f)
            {
                input.Segments[1].Mouths = new List<TunnelMouth> { new TunnelMouth(0f, true, speed, hood) };
                input.Segments[2].Mouths = new List<TunnelMouth> { new TunnelMouth(1f, false, speed, hood) };
            }

            input.ShapeJunctions();
            return input;
        }

        static List<Lane> Slowed(TrafficNetwork network) => network.Lanes.Where(l => l.Kind == LaneKind.Rail && l.Curves != null && l.Curves.Count > 0).ToList();

        [Test]
        public void OnlyTracksIntoATunnelAreSlowBothWaysRound()
        {
            TrafficNetwork network = TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(Line(60f, 30f))).Network;
            List<Lane> slow = Slowed(network);
            Assert.That(slow.Count, Is.EqualTo(2), "one track in at each end");
            foreach (Lane lane in slow)
            {
                float a = lane.Path.PointAt(0f).x, b = lane.Path.PointAt(lane.Length).x;
                Assert.That(b > a ? a : 6000f - a, Is.EqualTo(1000f).Within(40f), "it starts at a mouth and runs in");
                Assert.That(lane.Curves.Count, Is.EqualTo(1));
                Assert.That(lane.Curves[0].Speed, Is.EqualTo(60f));
                Assert.That(lane.Curves[0].From, Is.EqualTo(-30f).Within(0.01f), "from the front of the hood, on the track before");
                Assert.That(lane.Curves[0].To, Is.EqualTo(1f).Within(0.01f));
            }

            Assert.That(Slowed(TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(Line(0f, 0f))).Network), Is.Empty);
            Assert.That(Slowed(TrafficNetworkAdapter.Build(LaneNetworkBuilder.Build(Line(200f, 0f))).Network), Is.Empty, "faster than the line");
        }

        [Test]
        public void ATrainHoldsTheSpeedUntilItsLastCarIsIn()
        {
            SpeedStretch s = TunnelMouths.Stretch(new TunnelMouth(0f, true, 60f, 30f), 2000f);
            var slow = new[] { s };
            Assert.That(SpeedStretches.Allowed(slow, -2000f, 200f, 0.5f, 83f), Is.InRange(61f, 82f), "braking ahead of it");
            Assert.That(SpeedStretches.Allowed(slow, -30f, 200f, 0.5f, 83f), Is.EqualTo(60f));
            Assert.That(SpeedStretches.Allowed(slow, 200f, 200f, 0.5f, 83f), Is.EqualTo(60f), "its tail still outside");
            Assert.That(SpeedStretches.Allowed(slow, 202f, 200f, 0.5f, 83f), Is.EqualTo(83f));
            Assert.That(TunnelMouths.Stretch(new TunnelMouth(1f, false, 60f, 0f), 2000f).From, Is.EqualTo(0f), "the other way it is where the track starts");
        }

        // ---- one track closed

        [Test]
        public void TrainsOnTheWrongLineRunThroughATunnelWithItsOtherTrackClosed()
        {
            NetworkInput input = Line(0f, 0f);
            CrossSection rail = input.Segments[0].Section;
            int forth = Enumerable.Range(0, rail.Lanes.Count).First(i => rail.Lanes[i].Type == LaneType.Rail && rail.Lanes[i].Direction == LaneDirection.Forward);
            int back = Enumerable.Range(0, rail.Lanes.Count).First(i => rail.Lanes[i].Type == LaneType.Rail && rail.Lanes[i].Direction == LaneDirection.Backward);
            // A crossover before the tunnel, in the middle of nowhere: split the first segment at 500 m.
            input.Nodes.Add(new NetworkInput.Node { Position = new float3(500, 0, 0) });
            NetworkInput.Segment first = input.Segments[0];
            input.Segments.Add(new NetworkInput.Segment { Key = 5, Start = 5, End = 1, Curve = Bezier3.Line(new float3(500, 0, 0), new float3(1000, 0, 0)), Section = rail });
            first.End = 5;
            first.Curve = Bezier3.Line(float3.zero, new float3(500, 0, 0));
            input.Nodes[5].Junction = new JunctionInput { LaneRules = new List<LaneRule> { LaneRule.Connect(0, forth, 4, back) } };
            Close(input.Segments[1]);
            Close(input.Segments[2]);

            HashSet<(int segment, int lane)> wrong = LaneNetworkBuilder.WrongLineTracks(input);
            Assert.That(wrong, Does.Contain((4, back)));
            Assert.That(wrong, Does.Contain((1, back)), "into the tunnel");
            Assert.That(wrong, Does.Contain((2, back)));
            Assert.That(wrong, Does.Contain((3, back)), "and out again");
            Assert.That(wrong.Any(w => w.lane == forth), Is.False);

            void Close(NetworkInput.Segment s)
            {
                s.Built = s.Section;
                s.Section = s.Section.Clone();
                LaneSpec lane = s.Section.Lanes[forth];
                lane.Type = LaneType.Construction;
                s.Section.Lanes[forth] = lane;
            }
        }

        // ---- traffic, heat, power

        [Test]
        public void LongBusyTunnelsGetHot()
        {
            Assert.That(TunnelTraffic.PerBoreADay(1000.0, 10_000.0, 2), Is.EqualTo(50.0).Within(1e-9));
            Assert.That(TunnelHeat.NeedsCooling(Rules, TunnelUse.MainLine, 150.0, 50_000.0), Is.True, "the Channel Tunnel is cooled");
            Assert.That(TunnelHeat.NeedsCooling(Rules, TunnelUse.MainLine, 75.0, 57_000.0), Is.False, "the Gotthard base tunnel is ventilated only");
            Assert.That(TunnelHeat.NeedsCooling(Rules, TunnelUse.Road, 50_000.0, 50_000.0), Is.False);
        }

        [Test]
        public void DuctsSaveTractionPowerAndPumpsDrawIt()
        {
            double bare = TunnelTractionPower.DragKw(Rules, TunnelUse.HighSpeed, 10_000.0, 250.0, 20_000.0, false);
            double ducts = TunnelTractionPower.DragKw(Rules, TunnelUse.HighSpeed, 10_000.0, 250.0, 20_000.0, true);
            Assert.That(bare, Is.GreaterThan(100.0));
            Assert.That(ducts, Is.EqualTo(bare * 0.3).Within(1e-6));
            Assert.That(TunnelTractionPower.DragKw(Rules, TunnelUse.HighSpeed, 10_000.0, 250.0, 1_000.0, false), Is.EqualTo(0.0), "too short to matter");
            Assert.That(TunnelTractionPower.PumpKw(Rules, TunnelUse.VacuumTube, 10_000.0), Is.EqualTo(100.0).Within(1e-6));
            Assert.That(TunnelTractionPower.PumpKw(Rules, TunnelUse.Metro, 10_000.0), Is.EqualTo(0.0));
            Assert.That(TunnelTractionPower.CoolingKw(Rules, TunnelFittings.ReliefDucts, 10_000.0), Is.EqualTo(0.0));
            Assert.That(TunnelTractionPower.CoolingKw(Rules, TunnelFittings.Cooling, 10_000.0), Is.EqualTo(600.0).Within(1e-6));
        }

        [Test]
        public void HeatAndMooringsAddToUpkeep()
        {
            var brief = new TunnelUpkeepBrief { Use = TunnelUse.MainLine, BoreLength = 10_000f, EquipmentCents = 1_000_000_000 };
            long cool = TunnelUpkeep.PerYearCents(brief, Rules.For(TunnelUse.MainLine));
            brief.Hot = true;
            Assert.That(TunnelUpkeep.PerYearCents(brief, Rules.For(TunnelUse.MainLine)), Is.EqualTo(cool * 1.25).Within(2.0));
            brief.Hot = false;
            brief.ExtraPerYearCents = 777;
            Assert.That(TunnelUpkeep.PerYearCents(brief, Rules.For(TunnelUse.MainLine)), Is.EqualTo(cool + 777));
            foreach (TunnelUse use in new[] { TunnelUse.Road, TunnelUse.Metro, TunnelUse.VacuumTube })
            {
                Assert.That(TunnelUpkeep.PerMetreYearCents(Rules, use), Is.EqualTo(Rules.For(use).UpkeepPerMetreYearCents));
            }
        }

        // ---- renewal

        [Test]
        public void TheRenewalIsToldWhenDueAndEveryFiveYearsAfter()
        {
            TunnelUseRules metro = Rules.For(TunnelUse.Metro);
            const long built = 10_000;
            long due = built + (long)System.Math.Ceiling(metro.RenewalYears * TunnelRenewal.DaysPerYear);
            int told = 0;
            for (long day = built; day < built + 32 * 365; day++) told += TunnelRenewal.Tell(built, day, day + 1, metro) ? 1 : 0;
            Assert.That(told, Is.EqualTo(3), "at 20, 25 and 30 years");
            Assert.That(TunnelRenewal.Tell(built, due - 1, due, metro), Is.True);
            Assert.That(TunnelRenewal.Tell(built, due - 40, due + 40, metro), Is.True, "days gone by at once");
            Assert.That(TunnelRenewal.Tell(0, due - 1, due, metro), Is.False, "age not known");
            Assert.That(TunnelRenewal.AgeYears(20_000, 10_000), Is.EqualTo(0.0), "still being renewed");
        }

        [Test]
        public void OnlyOverdueEquipmentBreaksDownAndMoreEachYear()
        {
            int Failures(double age) => Enumerable.Range(0, 20_000).Count(day => TunnelRenewal.BreaksDown(Rules, TunnelUse.Metro, 7, day, 42, age));
            Assert.That(Failures(20.0), Is.EqualTo(0));
            int five = Failures(25.0), ten = Failures(30.0);
            Assert.That(five, Is.InRange(35, 75), "about one a year");
            Assert.That(ten, Is.GreaterThan(five));
        }

        [Test]
        public void WorksTakeLongerInLongTunnelsAndOneBoreAtATime()
        {
            Assert.That(TunnelRenewal.Days(Rules, 100.0, false), Is.EqualTo(7));
            Assert.That(TunnelRenewal.Days(Rules, 10_000.0, false), Is.EqualTo(100));
            Assert.That(TunnelRenewal.Days(Rules, 10_000.0, true), Is.EqualTo(125));
            Assert.That(TunnelRenewal.Days(Rules, 500_000.0, false), Is.EqualTo(240));
            Assert.That(TunnelTrackMaintenance.Needs(Rules, 500f), Is.False);
            Assert.That(TunnelTrackMaintenance.ClosureDays(Rules, 10_000f), Is.EqualTo(2));
        }

        // ---- incidents

        [Test]
        public void TrainsBurnAsOftenAsTheRulesSay()
        {
            Assert.That(TunnelTrainFires.Roll(Rules, 1, 1, 1, 0.0), Is.EqualTo(TunnelFireKind.None));
            int fires = 0, major = 0;
            for (long day = 0; day < 100_000; day++)
            {
                TunnelFireKind kind = TunnelTrainFires.Roll(Rules, 3, day, 9, 400_000.0);   // one in a hundred days
                if (kind == TunnelFireKind.None) continue;
                fires++;
                if (kind == TunnelFireKind.Major) major++;
                else Assert.That(kind, Is.EqualTo(TunnelFireKind.Train));
            }

            Assert.That(fires, Is.InRange(850, 1150));
            Assert.That(major / (double)fires, Is.InRange(0.22, 0.38));
        }

        [Test]
        public void ALeakShutsOneSectionForTheRepairAndThePumping()
        {
            Assert.That(TubeLeaks.Section(Rules, 50_000f), Is.EqualTo(5_000f));
            Assert.That(TubeLeaks.Section(Rules, 2_000f), Is.EqualTo(2_000f));
            Assert.That(TubeLeaks.ClosedHours(Rules, 50_000f), Is.GreaterThan(48.0 + 30.0), "repair, 5 km of pumping, and the people out first");
            Assert.That(TubeLeaks.ClosedHours(Rules, 50_000f), Is.LessThan(48.0 + 30.0 + 2.0));
            int leaks = Enumerable.Range(0, 100_000).Count(day => TubeLeaks.Strikes(Rules, 5, day, 11, 1_000_000.0));
            Assert.That(leaks / (100_000 / 365.25), Is.InRange(4.0, 6.0), "five a year in 1000 km");
        }

        [Test]
        public void PeopleWalkToTheNearestExitOrMouth()
        {
            TunnelUseRules metro = Rules.For(TunnelUse.Metro);
            Assert.That(TunnelEvacuation.Minutes(metro, 5_000f), Is.EqualTo(5.0 + metro.ExitSpacing * 0.5 / 60.0).Within(1e-6));
            Assert.That(TunnelEvacuation.Minutes(metro, 300f), Is.EqualTo(5.0 + 150.0 / 60.0).Within(1e-6), "no exits: out by the mouths");
            Assert.That(TunnelEvacuation.Minutes(Rules.For(TunnelUse.Rack), 600f), Is.EqualTo(5.0 + 300.0 / 0.5 / 60.0).Within(1e-6), "up the stairs beside the track");
        }

        // ---- new entrances

        [Test]
        public void ANewEntranceCostsTheDifferenceAndTheWorks()
        {
            long bare = TunnelPortals.CostCents(TunnelPortalKind.Headwall, 12f, 0f, Rules.PortalCents, Rules.HoodPerMetreCents);
            long hood = TunnelPortals.CostCents(TunnelPortalKind.Hood, 12f, 40f, Rules.PortalCents, Rules.HoodPerMetreCents);
            Assert.That(TunnelEntranceWorks.CostCents(Rules, TunnelUse.HighSpeed, TunnelPortalKind.Headwall, 0f, TunnelPortalKind.Hood, 40f, 12f), Is.EqualTo(hood - bare + hood * 0.15).Within(1.0));
            Assert.That(TunnelEntranceWorks.CostCents(Rules, TunnelUse.HighSpeed, TunnelPortalKind.Auto, 0f, TunnelPortalKind.Hood, 40f, 12f), Is.EqualTo(hood - bare + hood * 0.15).Within(1.0), "an older save's");
            Assert.That(TunnelEntranceWorks.CostCents(Rules, TunnelUse.HighSpeed, TunnelPortalKind.Hood, 40f, TunnelPortalKind.Headwall, 0f, 12f), Is.EqualTo(bare * 0.15).Within(1.0), "nothing back");
            Assert.That(TunnelEntranceWorks.CostCents(Rules, TunnelUse.HighSpeed, TunnelPortalKind.Hood, 40f, TunnelPortalKind.Hood, 40f, 12f), Is.EqualTo(0));
            Assert.That(TunnelEntranceWorks.Days(Rules, 0f, 40f), Is.EqualTo(60));
            Assert.That(TunnelEntranceWorks.HoodKind(61f), Is.EqualTo(TunnelPortalKind.VentedHood));
            Assert.That(TunnelEntranceWorks.Problem(TunnelUse.HighSpeed, TunnelPortalKind.Hood, 40f), Is.Null);
            Assert.That(TunnelEntranceWorks.Problem(TunnelUse.Metro, TunnelPortalKind.Hood, 40f), Is.Not.Null);
            Assert.That(TunnelEntranceWorks.Problem(TunnelUse.HighSpeed, TunnelPortalKind.Hood, 900f), Is.Not.Null);
        }

        [Test]
        public void FittingsArePaidOnce()
        {
            TunnelFittings both = TunnelFittings.ReliefDucts | TunnelFittings.Cooling;
            Assert.That(TunnelEntranceWorks.FittingsCents(Rules, TunnelFittings.None, both, 1_000.0), Is.EqualTo(1_000 * (Rules.ReliefDuctPerMetreCents + Rules.CoolingPerMetreCents)));
            Assert.That(TunnelEntranceWorks.FittingsCents(Rules, TunnelFittings.Cooling, both, 1_000.0), Is.EqualTo(1_000 * Rules.ReliefDuctPerMetreCents));
            Assert.That(TunnelEntranceWorks.FittingsCents(Rules, both, both, 1_000.0), Is.EqualTo(0));
        }

        [Test]
        public void TheRunningNumbersAreSetByKeyAndCloned()
        {
            TunnelRules mine = Rules.Clone();
            Assert.That(mine.Running.Set("hot_train_km", 123.0), Is.True);
            Assert.That(mine.Running.HotTrainKm, Is.EqualTo(123.0));
            Assert.That(Rules.Running.HotTrainKm, Is.EqualTo(5_000.0), "a copy's own");
            Assert.That(mine.Running.Set("nonsense", 1.0), Is.False);
            foreach (string key in TunnelRunningRules.Keys) Assert.That(mine.Running.Get(key), Is.GreaterThan(0.0), key);
        }
    }
}
