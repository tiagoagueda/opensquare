using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>What a kind of line needs, and whether its depot and stops are ones it can use (issue #829).</summary>
    public class LineNeedsTests
    {
        static TransportFacilityType Of(TransportFacilityKind kind, params string[] yards) =>
            new TransportFacilityType { Id = "t." + kind, Kind = kind, Yards = yards.Length == 0 ? null : yards };

        static readonly TransportFacilityType BusDepot = Of(TransportFacilityKind.BusDepot);
        static readonly TransportFacilityType TramDepot = Of(TransportFacilityKind.TramDepot);
        static readonly TransportFacilityType MetroDepot = Of(TransportFacilityKind.RailDepot, "metro");
        static readonly TransportFacilityType CombinedDepot = Of(TransportFacilityKind.RailDepot, "metro", "tram");
        static readonly TransportFacilityType BusStop = Of(TransportFacilityKind.BusStop);
        static readonly TransportFacilityType Station = Of(TransportFacilityKind.RailStation);

        [Test]
        public void EveryKindTheLineToolMakesNeedsADepotAndStops()
        {
            Assert.That(TransportContent.Current, Is.Not.Null, "the base game's lists are in play");
            foreach (TransitMode mode in LineKinds.All)
            {
                Assert.That(LineNeeds.Of(mode), Is.EqualTo(new[] { LineNeeds.Depot, LineNeeds.Stops }), mode.ToString());
                Assert.That(LineNeeds.Hint(mode), Does.StartWith("To work, this needs:"), mode.ToString());
            }

            Assert.That(LineNeeds.Text(TransitMode.Metro, LineNeeds.Stops), Does.Contain("rail stations"));
            Assert.That(LineNeeds.Text(TransitMode.Bus, LineNeeds.Stops), Does.Not.Contain("rail"));
        }

        [Test]
        public void FerriesMonorailsCableCarsFunicularsLiftsAndAirServicesEachHaveAList()
        {
            Assert.That(TransportContent.Current, Is.Not.Null);
            Assert.That(LineNeeds.Of(TransitMode.Ferry), Is.EqualTo(new[] { LineNeeds.Piers }));
            Assert.That(LineNeeds.Of(TransitMode.Monorail), Is.EqualTo(new[] { LineNeeds.Stations, LineNeeds.Beam }));
            Assert.That(LineNeeds.Of(TransitMode.CableCar), Is.EqualTo(new[] { LineNeeds.Stations, LineNeeds.Cable }));
            Assert.That(LineNeeds.Of(TransitMode.Funicular), Is.EqualTo(new[] { LineNeeds.Stations, LineNeeds.Slope }));
            Assert.That(LineNeeds.Of("lift"), Is.EqualTo(new[] { LineNeeds.Levels }));
            Assert.That(LineNeeds.Of("air"), Is.EqualTo(new[] { LineNeeds.Pads }));
            Assert.That(LineNeeds.Hint(TransitMode.CableCar), Does.Contain("cable"));
            Assert.That(LineNeeds.Hint("lift"), Does.StartWith("To work, this needs:"));
            Assert.That(LineNeeds.Of("no-such-kind"), Is.Empty);
            foreach (LineNeedList list in LineNeeds.All)
            {
                foreach (string need in list.Needs) Assert.That(LineNeeds.Text(list.Id, need), Is.Not.Empty, list.Id + " " + need);
            }
        }

        [Test]
        public void APackageGivesAKindItsNeedsAndAWrongWordIsRefused()
        {
            var errors = new List<string>();
            TransportContent content = TransportContent.LoadBase(errors);
            Assert.That(errors, Is.Empty);
            Assert.That(content.LineNeedLists.Find("ferry").Needs, Is.EqualTo(new[] { "piers" }));
            content.AddFile("test.toml", "catalog = \"line-needs\"\n[ferry]\nname = \"Ferry line\"\nneeds = [\"piers\", \"stations\"]\n", errors);
            Assert.That(errors, Is.Empty);
            Assert.That(content.LineNeedLists.Find("ferry").Needs, Is.EqualTo(new[] { "piers", "stations" }), "a package retunes a list by its id");
            content.AddFile("test.toml", "catalog = \"line-needs\"\n[ferry]\nname = \"Ferry line\"\nneeds = [\"luck\"]\n", errors);
            Assert.That(errors.Single(), Does.Contain("'luck' is not a need of a line"));
        }

        [Test]
        public void ATramLineFromABusDepotIsRefused()
        {
            Assert.That(LineNeeds.Problem(TransitMode.Tram, BusDepot, new[] { BusStop, BusStop }), Is.Not.Null);
            Assert.That(LineNeeds.Problem(TransitMode.Tram, TramDepot, new[] { BusStop, BusStop }), Is.Null);
            Assert.That(LineNeeds.Problem(TransitMode.Bus, TramDepot, new[] { BusStop }), Is.Not.Null);
            Assert.That(LineNeeds.Problem(TransitMode.Bus, BusDepot, new[] { BusStop, BusStop }), Is.Null);
            Assert.That(LineNeeds.Problem(TransitMode.Metro, BusDepot, new[] { Station }), Is.Not.Null);
        }

        [Test]
        public void ARoadLineAtAStationOrATrainAtABusStopIsRefused()
        {
            Assert.That(LineNeeds.Problem(TransitMode.Bus, BusDepot, new[] { BusStop, Station }), Is.Not.Null);
            Assert.That(LineNeeds.Problem(TransitMode.Metro, MetroDepot, new[] { Station, BusStop }), Is.Not.Null);
            Assert.That(LineNeeds.Problem(TransitMode.Metro, MetroDepot, new[] { Station, Station }), Is.Null);
            Assert.That(LineNeeds.Problem(TransitMode.Coach, BusDepot, new[] { Of(TransportFacilityKind.CoachTerminal), BusStop }), Is.Null);
        }

        [Test]
        public void ACombinedDepotRunsBothItsSystemsAndAnOldSharedDepotKeepsRunning()
        {
            Assert.That(LineNeeds.Problem(TransitMode.Tram, CombinedDepot, new[] { BusStop, BusStop }), Is.Null);
            Assert.That(LineNeeds.Problem(TransitMode.Metro, CombinedDepot, new[] { Station, Station }), Is.Null);
            Assert.That(LineNeeds.Problem(TransitMode.Tram, MetroDepot, new[] { BusStop, BusStop }), Is.Not.Null, "a metro depot has no tram yard");
            // A commuter line from a depot with yards but none for it: made before depots were per system, so it runs.
            Assert.That(LineNeeds.Problem(TransitMode.CommuterRail, MetroDepot, new[] { Station, Station }), Is.Null);
        }

        [Test]
        public void KindsTheToolDoesNotMakeAreNotChecked()
        {
            Assert.That(LineNeeds.Problem(TransitMode.Ferry, BusDepot, new List<TransportFacilityType> { Station }), Is.Null);
            Assert.That(LineNeeds.Problem(TransitMode.Bus, null, null), Is.Null);
        }
    }
}
