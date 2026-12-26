using System.Collections.Generic;
using NUnit.Framework;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>Stops with several bays, and bays off the carriageway (#194): the pure rules.</summary>
    public class StopBerthsTests
    {
        [Test]
        public void StopsTakeTheirBaysAndOtherFacilitiesAnyNumber()
        {
            StopBerths pole = StopBerths.Of(TransportCatalog.Type("bus.stop"));
            Assert.That((pole.Bays, pole.OffStreet), Is.EqualTo((1, false)), "a pole at the kerb, one bus at a time");

            StopBerths layby = StopBerths.Of(TransportCatalog.Type("bus.layby"));
            Assert.That((layby.Bays, layby.OffStreet), Is.EqualTo((1, true)), "a lay-by takes its bus out of the lane");

            StopBerths interchange = StopBerths.Of(TransportCatalog.Type("bus.interchange"));
            Assert.That((interchange.Bays, interchange.OffStreet), Is.EqualTo((3, true)), "three bays off the street");

            Assert.That(StopBerths.Of(TransportCatalog.Type("rail.station")).Limited, Is.False, "trains keep to their blocks");
            Assert.That(StopBerths.Of(TransportCatalog.Type("bus.depot")).Limited, Is.False);
            Assert.That(StopBerths.Of(null).Limited, Is.False);
            Assert.That(StopBerths.Unlimited.Limited, Is.False);
        }

        [Test]
        public void TheInterchangeIsAFacilityOnItsModel()
        {
            TransportFacilityType t = TransportCatalog.Type("bus.interchange");
            Assert.That(t, Is.Not.Null);
            Assert.That(t.Kind, Is.EqualTo(TransportFacilityKind.BusStop), "lines call there like at any stop");
            Assert.That(t.IsStop, Is.True);
            Assert.That(t.AssetId, Is.EqualTo(TransportCatalog.TransitPack + "/bus-interchange"));
            TransportRules rules = TransportRules.Default();
            Assert.That(rules.BuildCostCents(t, 0), Is.GreaterThan(rules.BuildCostCents(TransportCatalog.Type("bus.layby"), 0)));
            Assert.That(rules.BuildCostCents(TransportCatalog.Type("bus.layby"), 0), Is.GreaterThan(rules.BuildCostCents(TransportCatalog.Type("bus.shelter"), 0)),
                "a lay-by costs the kerb works on top of the shelter");
        }

        [Test]
        public void BusesTakeTheLowestFreeBay()
        {
            Assert.That(StopBerths.FreeBay(3, new List<int>()), Is.EqualTo(0));
            Assert.That(StopBerths.FreeBay(3, new List<int> { 0, 2 }), Is.EqualTo(1));
            Assert.That(StopBerths.FreeBay(3, new List<int> { 1, 0, 2 }), Is.EqualTo(-1), "all taken: wait");
            Assert.That(StopBerths.FreeBay(1, new List<int> { 0 }), Is.EqualTo(-1));
        }

        [Test]
        public void TheFirstToComeIsLetInFirstThenByLineAndBus()
        {
            var waiting = new List<(ulong since, int line, int run)> { (50, 2, 0), (40, 7, 1), (50, 1, 3), (50, 1, 2) };
            waiting.Sort(StopBerths.CompareWaiting);
            Assert.That(waiting, Is.EqualTo(new List<(ulong, int, int)> { (40, 7, 1), (50, 1, 2), (50, 1, 3), (50, 2, 0) }));
        }

        [Test]
        public void BusesStandInARowAndQueueBehindIt()
        {
            Assert.That(StopBerths.StandBack(0, 3, 0, 12f), Is.EqualTo(0f), "the first bay at the stop");
            Assert.That(StopBerths.StandBack(2, 3, 0, 12f), Is.EqualTo(2 * (12f + StopBerths.GapMetres)));
            Assert.That(StopBerths.StandBack(-1, 3, 0, 12f), Is.EqualTo(3 * (12f + StopBerths.GapMetres)), "the first in the queue behind the last bay");
            Assert.That(StopBerths.StandBack(-1, 1, 1, 12f), Is.EqualTo(2 * (12f + StopBerths.GapMetres)), "the second in the queue");
        }

        [Test]
        public void TramsAndBusesAtOneStopStandInOneRow()
        {
            StopBerths shared = StopBerths.Shared(3, 75f);
            Assert.That((shared.Bays, shared.OffStreet, shared.ForTrams, shared.OneRow), Is.EqualTo((3, false, true, true)));
            Assert.That(shared.NextBay(new List<int>()), Is.EqualTo(0), "at the front");
            Assert.That(shared.NextBay(new List<int> { 0 }), Is.EqualTo(1));
            Assert.That(shared.NextBay(new List<int> { 1 }), Is.EqualTo(2), "behind the last: it cannot pass it to the free front");
            Assert.That(shared.NextBay(new List<int> { 2 }), Is.EqualTo(3), "the length decides whether it waits, not the berths counted (#1611)");
            Assert.That(shared.BackOf(3, 0, 12f), Is.EqualTo(shared.BackOf(2, 0, 12f)), "never past the row");
            Assert.That(shared.BackOf(1, 0, 12f), Is.EqualTo(25f).Within(0.001f), "a berth is its share of the stop, for a bus");
            Assert.That(shared.BackOf(1, 0, 22f), Is.EqualTo(25f).Within(0.001f), "and for a tram");
            Assert.That(shared.BackOf(-1, 1, 12f), Is.EqualTo(100f).Within(0.001f), "a queue stands behind the row");
            Assert.That(shared.HasRoom(32f, 43f), Is.True, "up to the row's end behind the one ahead (#1611)");
            Assert.That(shared.HasRoom(33f, 43f), Is.False, "not over it");
            Assert.That(shared.HasRoom(33f, 43f, 1f), Is.True, "but for the slack given");

            StopBerths tram = StopBerths.Shared(1, 30f);
            Assert.That(tram.HasRoom(12f + StopBerths.GapMetres, 12f), Is.True, "two buses where one tram stands (#1611)");
            Assert.That(tram.HasRoom(12f + StopBerths.GapMetres, 30f), Is.False);
            Assert.That(tram.HasRoom(30f + StopBerths.GapMetres, 12f), Is.False);

            StopBerths apart = StopBerths.Drawn(3);
            Assert.That(apart.OneRow, Is.False, "a stop of trams or of buses alone");
            Assert.That(apart.NextBay(new List<int> { 1 }), Is.EqualTo(0));
            Assert.That(apart.BackOf(1, 0, 12f), Is.EqualTo(StopBerths.StandBack(1, 3, 0, 12f)));
        }
    }
}
