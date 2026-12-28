using NUnit.Framework;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Tests
{
    /// <summary>Road build times and the strips phased works close (#152): the Unity-free parts.</summary>
    public class RoadWorksRulesTests
    {
        static RoadBuildQuantities Street(double metres) => new RoadBuildQuantities { Class = RoadClass.Local, Length = metres, Width = 12.0 };

        /// <summary>What is left of works that build takes a new construction speed's time: a wider tunnel (#1758) and a wider bridge (#1765) as a road, not upkeep.</summary>
        [Test]
        public void TunnelAndBridgeWideningFollowTheConstructionSpeed()
        {
            foreach (RoadWorksKind kind in new[] { RoadWorksKind.Construction, RoadWorksKind.Rebuild, RoadWorksKind.TunnelWidening, RoadWorksKind.BridgeWidening, RoadWorksKind.BridgeReplacement })
                Assert.That(RoadWorksRules.Builds(kind), Is.True, kind.ToString());
            foreach (RoadWorksKind kind in new[] { RoadWorksKind.Repair, RoadWorksKind.TunnelRenewal, RoadWorksKind.BridgeRenewal, RoadWorksKind.BridgeClosure })
                Assert.That(RoadWorksRules.Builds(kind), Is.False, kind.ToString());
        }

        [Test]
        public void ALocalStreetTakesWeeksAndALongerOneLonger()
        {
            var rules = new RoadWorksRules();
            int short_ = rules.BuildDays(Street(100));
            int long_ = rules.BuildDays(Street(600));
            // 4 days set-up, 1200 m² at 400 a day.
            Assert.That(short_, Is.EqualTo(7));
            Assert.That(long_, Is.EqualTo(4 + 18));
            Assert.That(rules.BuildDays(Street(0)), Is.EqualTo(rules.MinDays + 2), "the set-up still takes its days");
        }

        [Test]
        public void AMotorwayTakesLongerThanAStreetOfTheSameSize()
        {
            var rules = new RoadWorksRules();
            RoadBuildQuantities street = Street(500);
            RoadBuildQuantities motorway = street;
            motorway.Class = RoadClass.Motorway;
            Assert.That(rules.BuildDays(motorway), Is.GreaterThan(rules.BuildDays(street)));
        }

        [Test]
        public void EarthworksTakeLongerInRock()
        {
            var rules = new RoadWorksRules();
            RoadBuildQuantities soil = Street(200);
            soil.Cut = 40_000;
            soil.DigCostBp = 10_000;
            RoadBuildQuantities rock = soil;
            rock.DigCostBp = 40_000;
            Assert.That(rules.BuildDays(soil), Is.EqualTo(rules.BuildDays(Street(200)) + 20), "40 000 m³ at 2000 a day");
            Assert.That(rules.BuildDays(rock), Is.EqualTo(rules.BuildDays(soil) + 60), "four times as hard to dig");

            RoadBuildQuantities fill = Street(200);
            fill.Fill = 40_000;
            fill.DigCostBp = 40_000;
            Assert.That(rules.BuildDays(fill), Is.EqualTo(rules.BuildDays(soil)), "fill goes at the ordinary rate");
        }

        [Test]
        public void AViaductAddsItsSetUpAndGoesSlowerThanPaving()
        {
            var rules = new RoadWorksRules();
            RoadBuildQuantities ground = Street(400);
            RoadBuildQuantities bridged = ground;
            bridged.StructureLength = 200;
            // 200 m less paving (6 days), 30 days of set-up and 100 of deck.
            Assert.That(rules.BuildDays(bridged), Is.EqualTo(rules.BuildDays(ground) - 6 + 30 + 100));
        }

        [Test]
        public void ARebuildTakesItsReworkedWidthAndPhasingCostsTime()
        {
            var rules = new RoadWorksRules();
            Assert.That(rules.RebuildDays(RoadClass.Local, 200, 0, false), Is.EqualTo(0), "nothing reworked");
            int whole = rules.RebuildDays(RoadClass.Local, 200, 7, false);
            Assert.That(whole, Is.EqualTo(2 + 4), "half the set-up, 1400 m²");
            Assert.That(rules.RebuildDays(RoadClass.Local, 200, 7, true), Is.GreaterThan(whole));
        }

        [Test]
        public void PhasedWorksDoOneHalfThenTheOther()
        {
            Assert.That(RoadWorksRules.PhaseAt(10, 0.0), Is.EqualTo(0));
            Assert.That(RoadWorksRules.PhaseAt(10, 4.9), Is.EqualTo(0));
            Assert.That(RoadWorksRules.PhaseAt(10, 5.0), Is.EqualTo(1));
            Assert.That(RoadWorksRules.PhaseAt(0, 3.0), Is.EqualTo(0));
        }

        [Test]
        public void AStreetKeepsOneLaneAndOnePavementOpenInEachPhase()
        {
            LaneType[] types = { LaneType.Sidewalk, LaneType.Driving, LaneType.Driving, LaneType.Sidewalk };
            LaneDirection[] dirs = { LaneDirection.Both, LaneDirection.Backward, LaneDirection.Forward, LaneDirection.Both };
            bool[] a = RoadWorksRules.ClosedStrips(types, dirs, 0);
            bool[] b = RoadWorksRules.ClosedStrips(types, dirs, 1);
            Assert.That(a, Is.EqualTo(new[] { true, true, false, false }));
            Assert.That(b, Is.EqualTo(new[] { false, false, true, true }));
        }

        [Test]
        public void AnAvenueKeepsALaneEachWayInEachPhase()
        {
            LaneType[] types =
            {
                LaneType.Sidewalk, LaneType.Driving, LaneType.Driving, LaneType.Median, LaneType.Driving, LaneType.Driving, LaneType.Sidewalk,
            };
            LaneDirection[] dirs =
            {
                LaneDirection.Both, LaneDirection.Backward, LaneDirection.Backward, LaneDirection.Both,
                LaneDirection.Forward, LaneDirection.Forward, LaneDirection.Both,
            };

            for (int phase = 0; phase < 2; phase++)
            {
                bool[] closed = RoadWorksRules.ClosedStrips(types, dirs, phase);
                Assert.That(closed[1] && closed[2], Is.False, $"phase {phase}: a lane westbound stays open");
                Assert.That(closed[4] && closed[5], Is.False, $"phase {phase}: a lane eastbound stays open");
                Assert.That(closed[0] && closed[6], Is.False, $"phase {phase}: a pavement stays open");
            }

            // Every strip is worked on in one phase or the other.
            bool[] first = RoadWorksRules.ClosedStrips(types, dirs, 0);
            bool[] second = RoadWorksRules.ClosedStrips(types, dirs, 1);
            for (int i = 0; i < types.Length; i++)
            {
                Assert.That(first[i] ^ second[i], Is.True, $"strip {i}");
            }
        }

        [Test]
        public void NoPhaseClosesTheOnlyLaneOrEveryLaneAtOnce()
        {
            // Both lanes in the left half, beside parking: by halves of the road they would close together (#730).
            LaneType[] types = { LaneType.Driving, LaneType.Driving, LaneType.Median, LaneType.Parking, LaneType.Sidewalk };
            LaneDirection[] dirs = { LaneDirection.Backward, LaneDirection.Forward, LaneDirection.Both, LaneDirection.Forward, LaneDirection.Both };
            LaneType[] one = { LaneType.Sidewalk, LaneType.Driving, LaneType.Sidewalk };
            LaneDirection[] oneWay = { LaneDirection.Both, LaneDirection.Forward, LaneDirection.Both };
            for (int phase = 0; phase < 2; phase++)
            {
                bool[] closed = RoadWorksRules.ClosedStrips(types, dirs, phase);
                Assert.That(closed[0] ^ closed[1], Is.True, $"phase {phase}: one direction open");
                Assert.That(RoadWorksRules.ClosedStrips(one, oneWay, phase)[1], Is.False, $"phase {phase}: an only lane stays open");
            }
        }

        [Test]
        public void KeepingALaneOpenCostsATenthMoreAndTakesAQuarterLonger()
        {
            var rules = new RoadWorksRules();
            Assert.That(rules.TrafficManagementCents(1_000_00, true), Is.EqualTo(100_00));
            Assert.That(rules.TrafficManagementCents(1_000_00, false), Is.EqualTo(0), "a closed road needs none");
            Assert.That(rules.TrafficManagementCents(-5, true), Is.EqualTo(0));
            int open = rules.RebuildDays(RoadClass.Local, 800, 10, true), shut = rules.RebuildDays(RoadClass.Local, 800, 10, false);
            Assert.That(shut, Is.EqualTo(22));
            Assert.That(open, Is.EqualTo(28), "27.5 days");
        }

        [Test]
        public void NightWorksLeaveTheRoadOpenByDay()
        {
            long day = Core.Calendar.GameCalendar.ToMilliseconds(2027, 3, 10, 0), hour = Core.Calendar.GameCalendar.MsPerHour;
            int from = 22 * 60, to = 5 * 60;
            // Closed from ten at night to five in the morning, over midnight.
            Assert.That(RoadWorksRules.NightWorksOpen(from, to, 0, day + 12 * hour), Is.True, "noon");
            Assert.That(RoadWorksRules.NightWorksOpen(from, to, 0, day + 21 * hour + 59 * 60_000), Is.True, "a minute before");
            Assert.That(RoadWorksRules.NightWorksOpen(from, to, 0, day + 22 * hour), Is.False, "ten at night");
            Assert.That(RoadWorksRules.NightWorksOpen(from, to, 0, day + 24 * hour), Is.False, "midnight");
            Assert.That(RoadWorksRules.NightWorksOpen(from, to, 0, day + 28 * hour + 59 * 60_000), Is.False, "a minute before five");
            Assert.That(RoadWorksRules.NightWorksOpen(from, to, 0, day + 29 * hour), Is.True, "five in the morning");
            // Hours within one day.
            Assert.That(RoadWorksRules.NightWorksOpen(60, 240, 0, day + 2 * hour), Is.False);
            Assert.That(RoadWorksRules.NightWorksOpen(60, 240, 0, day + 5 * hour), Is.True);

            // Works with no hours close the road all day: they never leave it open.
            Assert.That(RoadWorksRules.NightWorksOpen(0, 0, 0, day + 12 * hour), Is.False);
            Assert.That(RoadWorksRules.NightWorksOpen(600, 600, 0, day + 12 * hour), Is.False);

            // Works that close it all day joined them: closed all day until those end, at night only after.
            long until = day + 36 * hour;
            Assert.That(RoadWorksRules.NightWorksOpen(from, to, until, day + 12 * hour), Is.False, "by day, but the other works go on");
            Assert.That(RoadWorksRules.NightWorksOpen(from, to, until, day + 36 * hour), Is.True, "noon of the day after");
            Assert.That(RoadWorksRules.NightWorksOpen(from, to, until, day + 47 * hour), Is.False, "the night after");

            // Where the calendar's day lasts a few minutes the streets have no night: night works close nothing.
            Assert.That(RoadWorksRules.NightWorksOpen(from, to, 0, day + 24 * hour, nights: false), Is.True);
            Assert.That(RoadWorksRules.NightWorksOpen(from, to, until, day + 24 * hour, nights: false), Is.False, "the other works still close it");
            Assert.That(RoadWorksRules.NightWorksOpen(0, 0, 0, day + 24 * hour, nights: false), Is.False);
        }

        [Test]
        public void WorksOrderedOverNightWorksFollowTheDaysNotTheNights()
        {
            long now = Core.Calendar.GameCalendar.ToMilliseconds(2027, 3, 10, 0), day = Core.Calendar.GameCalendar.MsPerDay;
            // Night works with 60 days to go close the road all day on none of them.
            Assert.That(RoadWorksRules.AllDayDaysLeft(true, now + 60 * day, 0, now), Is.EqualTo(0));
            // So a widening of 20 days ordered now closes it all day for 20 days, not for 80 (#1758).
            Assert.That(RoadWorksRules.AllDayDaysLeft(true, now + 60 * day, 0, now) + 20, Is.EqualTo(20));
            // Works that closed it all day for five more days go on first.
            Assert.That(RoadWorksRules.AllDayDaysLeft(true, now + 60 * day, now + 5 * day, now), Is.EqualTo(5));
            Assert.That(RoadWorksRules.AllDayDaysLeft(true, now + 60 * day, now + 4 * day + 1, now), Is.EqualTo(5), "whole days");
            Assert.That(RoadWorksRules.AllDayDaysLeft(true, now + 60 * day, now - day, now), Is.EqualTo(0), "those are over");
            Assert.That(RoadWorksRules.AllDayDaysLeft(true, now + 3 * day, now + 9 * day, now), Is.EqualTo(3), "never past the works' end");
            // Works that close it all day: every day they have left.
            Assert.That(RoadWorksRules.AllDayDaysLeft(false, now + 10 * day, 0, now), Is.EqualTo(10));
            Assert.That(RoadWorksRules.AllDayDaysLeft(false, now, 0, now), Is.EqualTo(0));
        }

        [Test]
        public void AWideningGivesItsKindToTheWorksItJoins()
        {
            // The dig method is set up in the tunnel from then on, whatever was under way (#1758).
            Assert.That(RoadWorksRules.Joined(RoadWorksKind.TunnelMaintenance, RoadWorksKind.TunnelWidening), Is.EqualTo(RoadWorksKind.TunnelWidening));
            Assert.That(RoadWorksRules.Joined(RoadWorksKind.TunnelRenewal, RoadWorksKind.TunnelWidening), Is.EqualTo(RoadWorksKind.TunnelWidening));
            Assert.That(RoadWorksRules.Joined(RoadWorksKind.Rebuild, RoadWorksKind.TunnelWidening), Is.EqualTo(RoadWorksKind.TunnelWidening));
            // And keeps it when other works join it.
            Assert.That(RoadWorksRules.Joined(RoadWorksKind.TunnelWidening, RoadWorksKind.TunnelMaintenance), Is.EqualTo(RoadWorksKind.TunnelWidening));
            Assert.That(RoadWorksRules.Joined(RoadWorksKind.TunnelWidening, RoadWorksKind.TunnelRenewal), Is.EqualTo(RoadWorksKind.TunnelWidening));
            // Works that only fit a tunnel out are not a widening, and every other works keep their kind.
            Assert.That(RoadWorksRules.Joined(RoadWorksKind.TunnelMaintenance, RoadWorksKind.TunnelRenewal), Is.EqualTo(RoadWorksKind.TunnelMaintenance));
            Assert.That(RoadWorksRules.Joined(RoadWorksKind.Rebuild, RoadWorksKind.Repair), Is.EqualTo(RoadWorksKind.Rebuild));
            Assert.That(RoadWorksRules.Joined(RoadWorksKind.Construction, RoadWorksKind.Rebuild), Is.EqualTo(RoadWorksKind.Construction));
            Assert.That(RoadWorksRules.Joined(RoadWorksKind.Construction, RoadWorksKind.TunnelWidening), Is.EqualTo(RoadWorksKind.Construction), "a road still being built is not open yet");
        }

        [Test]
        public void ALaneIsKeptOpenOnlyOnThePiecesThatAreNotTunnelWorks()
        {
            // A street of 1,000 m rebuilt for 500,000: 400 m of it are tunnel works, which close their tunnel (#1758).
            Assert.That(RoadWorksRules.OpenRoadCents(50_000_000, 1000, 400), Is.EqualTo(30_000_000));
            Assert.That(RoadWorksRules.OpenRoadCents(50_000_000, 1000, 0), Is.EqualTo(50_000_000), "no tunnel works: all of it");
            Assert.That(RoadWorksRules.OpenRoadCents(50_000_000, 1000, 1000), Is.EqualTo(0), "all tunnel works: no lane is kept open");
            Assert.That(RoadWorksRules.OpenRoadCents(50_000_000, 1000, 1200), Is.EqualTo(0));
            Assert.That(RoadWorksRules.OpenRoadCents(-5, 1000, 400), Is.EqualTo(0));
            // So the traffic management shown is the one the commands charge, piece by piece.
            var rules = new RoadWorksRules();
            Assert.That(rules.TrafficManagementCents(RoadWorksRules.OpenRoadCents(50_000_000, 1000, 400), true),
                Is.EqualTo(rules.TrafficManagementCents(30_000_000, true)));
            Assert.That(rules.TrafficManagementCents(RoadWorksRules.OpenRoadCents(50_000_000, 1000, 400), true),
                Is.LessThan(rules.TrafficManagementCents(50_000_000, true)));
        }

        [Test]
        public void HalfOfABridgeStaysClosedWhileALineIsLaidInOneLane()
        {
            LaneType[] types = { LaneType.Driving, LaneType.Driving, LaneType.Driving, LaneType.Driving };
            LaneDirection[] dirs = { LaneDirection.Backward, LaneDirection.Backward, LaneDirection.Forward, LaneDirection.Forward };
            bool[] a = RoadWorksRules.ClosedStrips(types, dirs, 0), b = RoadWorksRules.ClosedStrips(types, dirs, 1);
            for (int lane = 0; lane < types.Length; lane++)
            {
                var worked = new bool[types.Length];
                worked[lane] = true;
                bool[] closed = RoadWorksRules.HalfWith(a, b, worked);
                Assert.That(closed[lane], Is.True, "the lane worked in");
                Assert.That(System.Array.FindAll(closed, c => c).Length, Is.EqualTo(2), "and half of the bridge, not one lane (#1765)");
            }

            Assert.That(RoadWorksRules.HalfWith(a, b, new bool[types.Length]), Is.EqualTo(a));
        }
    }
}
