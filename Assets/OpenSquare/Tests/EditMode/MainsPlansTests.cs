using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Services;
using OpenSquare.Core.Utilities;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Filling an area with mains (#739), joining a building to the nearest network (#697), what failed in an
    /// outage (#745) and what a service vehicle's call says (#744): the logic that needs no Unity.
    /// </summary>
    public class MainsPlansTests
    {
        const ushort Water150 = 150;

        static StreetPiece Street(ulong key, int a, int b, float x0, float x1, float z = 0f, bool eligible = true, params StreetModule[] modules)
        {
            var piece = new StreetPiece
            {
                Key = key,
                NodeA = a,
                NodeB = b,
                Length = System.Math.Abs(x1 - x0),
                Xs = new float[5],
                Zs = new float[5],
                Eligible = eligible,
            };
            for (int i = 0; i < 5; i++)
            {
                piece.Xs[i] = x0 + (x1 - x0) * i / 4f;
                piece.Zs[i] = z;
            }

            piece.Modules.AddRange(modules);
            return piece;
        }

        static readonly StreetModule Water = new StreetModule(UtilityKind.Water, Water150);

        // ---- #739

        [Test]
        public void FillTakesOnlyStreetsWhollyInsideAndInKeyOrder()
        {
            AreaSelection area = AreaSelection.Drag(0, -10, 100, 10);
            var streets = new List<StreetPiece>
            {
                Street(30, 3, 4, 60, 90),
                Street(10, 1, 2, 0, 50),
                Street(20, 2, 3, 50, 150),   // runs out of the rectangle: left for another drag
            };
            List<MainsLay> plan = MainsFill.Plan(streets, area, new[] { new MainsWanted(UtilityKind.Water, Water150) }, true, out int leftOut);
            Assert.That(plan.Count, Is.EqualTo(2));
            Assert.That(plan[0].Key, Is.EqualTo(10UL));
            Assert.That(plan[1].Key, Is.EqualTo(30UL));
            Assert.That(leftOut, Is.EqualTo(0));
        }

        [Test]
        public void FillLeavesAStreetThatHasTheUtilityAtAnySize()
        {
            AreaSelection area = AreaSelection.Drag(0, -10, 100, 10);
            var streets = new List<StreetPiece>
            {
                Street(1, 1, 2, 0, 40, 0, true, new StreetModule(UtilityKind.Water, 300)),
                Street(2, 2, 3, 40, 80),
            };
            List<MainsLay> plan = MainsFill.Plan(streets, area, new[] { new MainsWanted(UtilityKind.Water, Water150) }, true, out _);
            Assert.That(plan.Count, Is.EqualTo(1), "the bigger main stays");
            Assert.That(plan[0].Key, Is.EqualTo(2UL));
        }

        [Test]
        public void FillSkipsStreetsTheCityMayNotLayUnder()
        {
            AreaSelection area = AreaSelection.Drag(0, -10, 100, 10);
            var streets = new List<StreetPiece> { Street(1, 1, 2, 0, 40, 0, false), Street(2, 2, 3, 40, 80) };
            Assert.That(MainsFill.Plan(streets, area, new[] { new MainsWanted(UtilityKind.Power, 4) }, true, out _).Count, Is.EqualTo(1));
        }

        [Test]
        public void FillLaysEveryUtilityAsked()
        {
            AreaSelection area = AreaSelection.Drag(0, -10, 100, 10);
            var streets = new List<StreetPiece> { Street(1, 1, 2, 0, 40), Street(2, 2, 3, 40, 80) };
            List<MainsLay> plan = MainsFill.Plan(streets, area,
                new[] { new MainsWanted(UtilityKind.Power, 4), new MainsWanted(UtilityKind.Water, Water150) }, true, out _);
            Assert.That(plan.Count, Is.EqualTo(4), "power and water along both streets");
            int power = 0;
            foreach (MainsLay lay in plan)
            {
                if (lay.Kind == UtilityKind.Power) power++;
            }

            Assert.That(power, Is.EqualTo(2));
        }

        [Test]
        public void FillTakingOutPicksOnlyStreetsThatHaveIt()
        {
            AreaSelection area = AreaSelection.Drag(0, -10, 100, 10);
            var streets = new List<StreetPiece> { Street(1, 1, 2, 0, 40, 0, true, Water), Street(2, 2, 3, 40, 80) };
            List<MainsLay> plan = MainsFill.Plan(streets, area, new[] { new MainsWanted(UtilityKind.Water, Water150) }, false, out _);
            Assert.That(plan.Count, Is.EqualTo(1));
            Assert.That(plan[0].Key, Is.EqualTo(1UL));
        }

        [Test]
        public void FillStopsAtTheBoundOfOneGo()
        {
            AreaSelection area = AreaSelection.Drag(0, -10, 1000, 10);
            var streets = new List<StreetPiece>();
            for (int i = 0; i < MainsFill.MaxStreets + 25; i++)
            {
                streets.Add(Street((ulong)(i + 1), i, i + 1, 0, 10));
            }

            List<MainsLay> plan = MainsFill.Plan(streets, area, new[] { new MainsWanted(UtilityKind.Water, Water150) }, true, out int leftOut);
            Assert.That(plan.Count, Is.EqualTo(MainsFill.MaxStreets));
            Assert.That(leftOut, Is.EqualTo(25));
            Assert.That(plan[0].Key, Is.EqualTo(1UL), "the lowest keys first, on every machine");
        }

        // ---- #697

        [Test]
        public void ConnectLaysTheStreetsBetweenTheBuildingAndTheNearestMain()
        {
            var streets = new List<StreetPiece>
            {
                Street(1, 0, 1, 0, 50),
                Street(2, 1, 2, 50, 100),
                Street(3, 2, 3, 100, 150, 0, true, Water),
            };
            List<ulong> route = ConnectPlan.Route(streets, 1, UtilityKind.Water, 0, out string refusal);
            Assert.That(refusal, Is.Null);
            Assert.That(route, Is.EqualTo(new List<ulong> { 1, 2 }), "its own street first, then on to the street that has it");
        }

        [Test]
        public void ConnectNeedsOnlyItsOwnStreetWhenANeighbourHasTheMain()
        {
            var streets = new List<StreetPiece> { Street(1, 0, 1, 0, 50), Street(2, 1, 2, 50, 100, 0, true, Water) };
            Assert.That(ConnectPlan.Route(streets, 1, UtilityKind.Water, 0, out _), Is.EqualTo(new List<ulong> { 1 }));
        }

        [Test]
        public void ConnectLaysNothingWhenItsStreetAlreadyHasIt()
        {
            var streets = new List<StreetPiece> { Street(1, 0, 1, 0, 50, 0, true, Water) };
            Assert.That(ConnectPlan.Route(streets, 1, UtilityKind.Water, 0, out string refusal), Is.Empty);
            Assert.That(refusal, Is.Null);
        }

        [Test]
        public void ConnectSaysWhyWhenNothingIsInReach()
        {
            var streets = new List<StreetPiece> { Street(1, 0, 1, 0, 50), Street(2, 1, 2, 50, 100) };
            Assert.That(ConnectPlan.Route(streets, 1, UtilityKind.Water, 0, out string refusal), Is.Null);
            Assert.That(refusal, Is.Not.Null.And.Not.Empty);
            Assert.That(ConnectPlan.Route(streets, 99, UtilityKind.Water, 0, out string noStreet), Is.Null);
            Assert.That(noStreet, Is.Not.Null.And.Not.EqualTo(refusal));
        }

        [Test]
        public void ConnectRefusesAFarAwayMain()
        {
            var streets = new List<StreetPiece>
            {
                Street(1, 0, 1, 0, 600),
                Street(2, 1, 2, 600, 1200),
                Street(3, 2, 3, 1200, 1800),
                Street(4, 3, 4, 1800, 2400, 0, true, Water),
            };
            Assert.That(ConnectPlan.Route(streets, 1, UtilityKind.Water, 0, out string refusal), Is.Null, "past the longest run of one link");
            Assert.That(refusal, Is.Not.Null);
        }

        [Test]
        public void ConnectWillNotRunThroughAStreetItMayNotLayUnder()
        {
            var streets = new List<StreetPiece>
            {
                Street(1, 0, 1, 0, 50),
                Street(2, 1, 2, 50, 100, 0, false),
                Street(3, 2, 3, 100, 150, 0, true, Water),
            };
            Assert.That(ConnectPlan.Route(streets, 1, UtilityKind.Water, 0, out _), Is.Null);
        }

        [Test]
        public void ConnectGivesTheSameRouteWhateverOrderTheStreetsAreListedIn()
        {
            // Two ways round a block, both 50 m, each ending at a street that has the main.
            var streets = new List<StreetPiece>
            {
                Street(1, 0, 1, 0, 10),
                Street(9, 1, 2, 10, 60),
                Street(5, 1, 3, 10, 60),
                Street(8, 2, 4, 60, 110, 0, true, Water),
                Street(7, 3, 4, 60, 110, 0, true, Water),
            };
            List<ulong> forward = ConnectPlan.Route(streets, 1, UtilityKind.Water, 0, out _);
            streets.Reverse();
            List<ulong> backward = ConnectPlan.Route(streets, 1, UtilityKind.Water, 0, out _);
            Assert.That(forward, Is.EqualTo(backward));
            Assert.That(forward.Count, Is.EqualTo(2));
            Assert.That(forward[0], Is.EqualTo(1UL));
        }

        [Test]
        public void ConnectMatchesTheSizeForPower()
        {
            var low = new StreetModule(UtilityKind.Power, 4);
            var medium = new StreetModule(UtilityKind.Power, 150);
            var streets = new List<StreetPiece>
            {
                Street(1, 0, 1, 0, 50),
                Street(2, 1, 2, 50, 100, 0, true, medium),
                Street(3, 2, 3, 100, 150, 0, true, low),
            };
            Assert.That(ConnectPlan.Route(streets, 1, UtilityKind.Power, 4, out _), Is.EqualTo(new List<ulong> { 1, 2 }),
                "a building joins low voltage, so the medium voltage street beside it does not count");
        }

        [Test]
        public void ConnectCardOffersOnlyWhatIsMissing()
        {
            Assert.That(ConnectPlan.Missing(PowerService.On, WaterService.Ok, DrainService.Ok), Is.Empty);
            Assert.That(ConnectPlan.Missing(PowerService.NotConnected, WaterService.Ok, DrainService.NotConnected),
                Is.EqualTo(new List<UtilityKind> { UtilityKind.Power, UtilityKind.Sewage }));
            Assert.That(ConnectPlan.Missing(PowerService.Tripped, WaterService.Dry, DrainService.NoOutlet), Is.Empty, "an outage is not a missing connection");
        }

        // ---- #745

        [Test]
        public void OutageSaysNothingWhenNothingFailed()
        {
            Assert.That(OutageCauses.Of(default), Is.Empty);
        }

        [Test]
        public void OutageNamesTrippedLinesAndSheddingApart()
        {
            var facts = new OutageFacts { BuildingsTripped = 12, LinesTripped = 2, BuildingsShed = 30 };
            List<OutageCause> causes = OutageCauses.Of(facts);
            Assert.That(causes.Count, Is.EqualTo(2));
            Assert.That(causes[0].Key, Is.EqualTo("power.tripped"));
            Assert.That(causes[0].Count, Is.EqualTo(12));
            Assert.That(causes[0].Detail, Is.EqualTo(2));
            Assert.That(causes[1].Key, Is.EqualTo("power.shed"));
            Assert.That(OutageCauses.Describe(causes[0]), Does.Contain("12").And.Contain("2"));
        }

        [Test]
        public void OutageBlamesUnpoweredWorksBeforeThePipes()
        {
            var facts = new OutageFacts { BuildingsDry = 40, WorksWithoutPower = 3 };
            List<OutageCause> causes = OutageCauses.Of(facts);
            Assert.That(causes.Count, Is.EqualTo(1));
            Assert.That(causes[0].Key, Is.EqualTo("water.nopower"));
            Assert.That(OutageCauses.Of(new OutageFacts { BuildingsDry = 5 })[0].Key, Is.EqualTo("water.short"));
            Assert.That(OutageCauses.Of(new OutageFacts { BuildingsDry = 5, WellsDry = 1 })[0].Key, Is.EqualTo("water.wells"));
        }

        [Test]
        public void OutageCauseListsCanBeCutByNetwork()
        {
            var facts = new OutageFacts { BuildingsTripped = 1, BuildingsDry = 2, SewersBackedUp = 3, SewersNoOutlet = 4 };
            Assert.That(OutageCauses.Of(facts, UtilityKind.Power).Count, Is.EqualTo(1));
            Assert.That(OutageCauses.Of(facts, UtilityKind.Water).Count, Is.EqualTo(1));
            Assert.That(OutageCauses.Of(facts, UtilityKind.Sewage).Count, Is.EqualTo(2));
        }

        // ---- #744

        [Test]
        public void ServiceCallSaysWhyEachServiceWasSent()
        {
            string Why(string category, string kind, bool emergency = true) =>
                ServiceCallFacts.Why(new ServiceCall { Category = category, Kind = kind, Emergency = emergency });

            Assert.That(Why(FireRules.Category, FireRules.Kind), Is.EqualTo("A building is on fire"));
            Assert.That(Why(HealthRules.HospitalCategory, HealthRules.AmbulanceCall), Is.EqualTo("Somebody needs an ambulance"));
            Assert.That(Why(PoliceRules.Category, PoliceRules.IncidentKind), Is.EqualTo("A crime was reported"));
            Assert.That(Why(PoliceRules.Category, PoliceRules.CrashKind), Is.EqualTo("A road crash with people hurt"));
            Assert.That(Why(WasteRules.Category, WasteRules.CallKind, false), Is.EqualTo("Rubbish to collect"));
            Assert.That(Why("something-new", null), Is.EqualTo("Answering a call"));
            Assert.That(ServiceCallFacts.Why(new ServiceCall { Category = FireRules.Category }), Is.EqualTo("Answering a call"), "the category alone names no cause");
        }

        [Test]
        public void ServiceCallSaysWhatTheVehicleIsDoing()
        {
            Assert.That(ServiceCallFacts.Doing(ServiceVehicleLeg.Outbound), Is.EqualTo("On its way to the call"));
            Assert.That(ServiceCallFacts.Doing(ServiceVehicleLeg.OnSite), Is.EqualTo("At the call, working"));
            Assert.That(ServiceCallFacts.Doing(ServiceVehicleLeg.Returning), Is.EqualTo("Driving back to its building"));
            Assert.That(ServiceCallFacts.DoingTone(ServiceVehicleLeg.Outbound, true), Is.EqualTo(FactTone.Warning));
            Assert.That(ServiceCallFacts.DoingTone(ServiceVehicleLeg.Returning, true), Is.EqualTo(FactTone.Normal));
            Assert.That(ServiceCallFacts.Urgency(new ServiceCall { Emergency = true }), Does.StartWith("Emergency"));
            Assert.That(ServiceCallFacts.Urgency(new ServiceCall { Emergency = false }), Does.StartWith("Not urgent"));
        }
    }
}
