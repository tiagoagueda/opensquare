using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.UI;

namespace OpenSquare.Tests
{
    /// <summary>The card of a cargo port (#2124, UI/Inspect/PortFacts.cs) and the months it shows (<see cref="PortLedger"/>).</summary>
    public class PortCardTests
    {
        static readonly MapPoint Quay = new MapPoint(1200, -800);

        static ulong Ticks(long seconds) => (ulong)seconds * SimConstants.TicksPerSecond;

        static PortFacility Part(int id, PortKind kind, float x = 0f, PortCargo? handles = null, float depth = 12f)
        {
            PortSpec spec = PortSpec.Defaults(kind);
            if (handles.HasValue) spec.Handles = handles.Value;
            return PortSiting.Measure(id, "x", spec, 50, 40, x, -20, 0, (px, z) => z > 0 ? depth : 0f);
        }

        static PortFacilities Ports(params PortFacility[] parts)
        {
            var ports = new PortFacilities();
            ports.SetFacilities(parts);
            return ports;
        }

        static SeaService Service(int ships = 1) => new SeaService
        {
            Line = SeaFreight.LineNumberFor(7), LinkId = 7, Link = Quay, Port = CargoPort.At(Quay, 1), Ships = ships, VoyageSeconds = 600,
        };

        static Consignment Goods(SeaService s, long shipment, long kg, CargoClass cargo, bool import) => new Consignment
        {
            Shipment = shipment, MassKg = kg, Cargo = cargo, ToFirm = import ? 4 : -1, LinkId = s.LinkId, Yard = s.Port.Gate, Line = s.Line,
            BoardKey = import ? SeaFreight.LinkKeyFor(s.Line) : s.Port.Key, AlightKey = import ? s.Port.Key : SeaFreight.LinkKeyFor(s.Line),
        };

        [Test]
        public void OnlyQuaysAndJettiesForCargoHaveTheCard()
        {
            bool Has(PortFacility f) => PortFacts.HasCard(Ports(f).LineOf(f.Id));
            Assert.That(Has(Part(1, PortKind.Quay, handles: PortCargo.General | PortCargo.Fish)), Is.True);
            Assert.That(Has(Part(1, PortKind.Jetty)), Is.True);
            Assert.That(Has(Part(1, PortKind.Quay, handles: PortCargo.Fish)), Is.False);
            Assert.That(Has(Part(1, PortKind.Quay, handles: PortCargo.Cruise)), Is.False);
            Assert.That(Has(Part(1, PortKind.FerryTerminal)), Is.False);
            Assert.That(PortFacts.HasCard(null), Is.False);
        }

        [Test]
        public void TheShipsSayWhereTheyAreAndWhenTheNextIsThere()
        {
            var fleet = new SeaFreightFleet();
            SeaService s = Service();
            fleet.SetServices(new[] { s }, 0);
            fleet.Book.Consign(Goods(s, 1, 24_000, CargoClass.General, true));
            long port = s.Port.Key;
            ulong sails = fleet.Ships[0].UntilTick;

            PortShip away = PortFacts.Ships(fleet, port, 0).Single();
            Assert.That(away.Phase, Is.EqualTo(ShipPhase.Away));
            Assert.That(away.Days, Is.EqualTo((sails / (double)SimConstants.TicksPerSecond + 600) / 3600).Within(1e-6), "a day an hour: beyond the map and the voyage in");
            Assert.That(PortFacts.NextDays(new[] { away }), Is.EqualTo(away.Days));
            Assert.That(PortFacts.Ships(fleet, port + 1, 0), Is.Empty, "another port's");

            fleet.Advance(sails);
            PortShip inbound = PortFacts.Ships(fleet, port, sails + Ticks(300)).Single();
            Assert.That(inbound.Phase, Is.EqualTo(ShipPhase.Inbound));
            Assert.That(inbound.Days, Is.EqualTo(300 / 3600.0).Within(1e-6));

            fleet.Advance(sails + Ticks(600));
            List<PortShip> alongside = PortFacts.Ships(fleet, port, sails + Ticks(600));
            Assert.That(alongside.Single().Phase, Is.EqualTo(ShipPhase.Berthed));
            Assert.That(double.IsNaN(PortFacts.NextDays(alongside)), Is.True, "no other is on its way");
        }

        [Test]
        public void TheFleetSaysWhatIsLiftedByClassOnceEach()
        {
            var fleet = new SeaFreightFleet();
            SeaService s = Service();
            fleet.SetServices(new[] { s }, 0);
            fleet.Book.Consign(Goods(s, 1, 24_000, CargoClass.General, true));
            fleet.Book.Consign(Goods(s, 2, 30_000, CargoClass.Bulk, false));
            (long[] here, long[] beyond) = PortFacts.Waiting(fleet, s.Port.Key);
            Assert.That(here[(int)StockClass.Bulk], Is.EqualTo(30_000L));
            Assert.That(beyond[(int)StockClass.General], Is.EqualTo(24_000L));
            Assert.That(here.Sum() + beyond.Sum(), Is.EqualTo(54_000L));

            PortFacilities ports = Ports(Part(1, PortKind.Quay));
            PortLedger ledger = ports.Ledger;
            long off = 0, on = 0;
            fleet.Called = (_, kgOff, kgOn) => (off, on) = (off + kgOff, on + kgOn);
            fleet.Lifted = (_, kg, isOff) =>
            {
                for (int i = 0; i < kg.Length; i++) ledger.Lift(ports.Line(1), 5, (StockClass)i, kg[i], isOff);
            };
            fleet.Advance(Ticks(SeaFreight.RoundSecondsAt(600, 1) * 2L));
            PortMonth month = ledger.Of(ports, 1, 5);
            Assert.That(month.OffKg[(int)StockClass.General], Is.EqualTo(24_000L));
            Assert.That(month.OnKg[(int)StockClass.Bulk], Is.EqualTo(30_000L));
            Assert.That(month.OffKg.Sum(), Is.EqualTo(off));
            Assert.That(month.OnKg.Sum(), Is.EqualTo(on));
        }

        [Test]
        public void TheMonthsRollOnAndAreForgottenWithTheLine()
        {
            PortFacilities ports = Ports(Part(1, PortKind.Quay));
            PortLedger ledger = ports.Ledger;
            PortLine line = ports.Line(1);
            ledger.Lift(line, 10, StockClass.Box, 5_000, true);
            ledger.Pay(line, 10, 1_000_00);
            ledger.Lift(line, 11, StockClass.Box, 7_000, false);
            Assert.That(ledger.Of(ports, 1, 10).OffKg[(int)StockClass.Box], Is.EqualTo(5_000L));
            Assert.That(ledger.Of(ports, 1, 10).DuesCents, Is.EqualTo(1_000_00L));
            Assert.That(ledger.Of(ports, 1, 11).OnKg[(int)StockClass.Box], Is.EqualTo(7_000L));
            Assert.That(ledger.Of(ports, 1, 12).OnKg.Sum(), Is.Zero, "nothing yet in the month after");
            ledger.Lift(line, 14, StockClass.Box, 1, true);
            Assert.That(ledger.Of(ports, 1, 13).OnKg.Sum(), Is.Zero, "nothing was lifted the month before");
            Assert.That(ledger.Of(ports, 1, 11).OnKg.Sum(), Is.Zero, "two months are kept");
            ports.SetFacilities(new[] { Part(2, PortKind.Quay, 500f) });
            ports.Settle(14);
            ports.SetFacilities(new[] { Part(1, PortKind.Quay) });
            Assert.That(ledger.Of(ports, 1, 14).OffKg.Sum(), Is.Zero);
        }

        static byte[] Saved(PortFacilities ports)
        {
            var bytes = new MemoryStream();
            ports.Write(new BinaryWriter(bytes));
            return bytes.ToArray();
        }

        [Test]
        public void DrawingBetweenTwoCommandsChangesNothingThatIsSaved()
        {
            PortFacility[] Apart() => new[] { Part(1, PortKind.Quay), Part(3, PortKind.Quay, 100f) };
            PortFacilities drawn = Ports(Apart()), not = Ports(Apart());
            foreach (PortFacilities p in new[] { drawn, not })
            {
                p.Ledger.Pay(p.Line(1), 10, 100);
                p.Ledger.Pay(p.Line(3), 10, 20);
                p.Take(3, PortCargo.Bulk, 10, 5 * 3_600_000L);
                Assert.That(p.Book(new[] { PortBerth.Of(3, 0) }, 7, 0, 1_000_000_000L), Is.True);
                p.Settle(10);
            }

            // Two lines joined, then undone, before the next tick; only one computer draws in between.
            drawn.SetFacilities(Apart().Append(Part(4, PortKind.Quay, 50f)));
            Assert.That(drawn.Lines.Count, Is.EqualTo(1));
            Assert.That(drawn.Ledger.Of(drawn, 1, 10).DuesCents, Is.EqualTo(120L), "the card adds them at once");
            drawn.SetFacilities(new[] { Part(1, PortKind.Quay) });
            drawn.SetFacilities(Apart());
            Assert.That(Saved(drawn), Is.EqualTo(Saved(not)));
            drawn.Settle(10);
            not.Settle(10);
            Assert.That(Saved(drawn), Is.EqualTo(Saved(not)));
            Assert.That(drawn.Ledger.Of(drawn, 3, 10).DuesCents, Is.EqualTo(20L), "undone: each has its own again");
        }

        [Test]
        public void TheMonthsGoWithTheSections()
        {
            PortFacilities ports = Ports(Part(1, PortKind.Quay), Part(3, PortKind.Quay, 100f));
            ports.Ledger.Lift(ports.Line(1), 9, StockClass.Box, 1_000, true);
            ports.Ledger.Lift(ports.Line(1), 10, StockClass.Box, 2_000, true);
            ports.Ledger.Lift(ports.Line(3), 10, StockClass.Box, 30_000, true);
            ports.Ledger.Lift(ports.Line(3), 11, StockClass.Box, 40_000, true);

            // Joined: added together, month by month.
            ports.SetFacilities(new[] { Part(1, PortKind.Quay), Part(4, PortKind.Quay, 50f), Part(3, PortKind.Quay, 100f) });
            ports.Settle(11);
            Assert.That(ports.Ledger.Of(ports, 1, 10).OffKg[(int)StockClass.Box], Is.EqualTo(32_000L));
            Assert.That(ports.Ledger.Of(ports, 1, 11).OffKg[(int)StockClass.Box], Is.EqualTo(40_000L));

            // The lowest section goes: the rest keeps them under its new number, saved and loaded too.
            ports.SetFacilities(new[] { Part(4, PortKind.Quay, 50f), Part(3, PortKind.Quay, 100f) });
            ports.Settle(11);
            var again = new PortFacilities();
            again.Read(new BinaryReader(new MemoryStream(Saved(ports))));
            again.SetFacilities(new[] { Part(4, PortKind.Quay, 50f) });
            again.Settle(11);
            Assert.That(again.Ledger.Of(again, 4, 11).OffKg[(int)StockClass.Box], Is.EqualTo(40_000L));

            // All of it goes, or the file is of a later month.
            PortFacilities early = Ports(Part(3, PortKind.Quay, 100f), Part(4, PortKind.Quay, 50f));
            early.Read(new BinaryReader(new MemoryStream(Saved(ports))));
            early.Settle(8);
            Assert.That(early.Ledger.Of(early, 3, 11).OffKg.Sum(), Is.Zero);
        }

        [Test]
        public void AClickThroughACraneFindsWhatIsBehindIt()
        {
            Assert.That(PortFacts.PickDistance(40f, 100f, true), Is.InRange(99.5f, 99.75f), "on the quay: before its wall and the ground");
            Assert.That(PortFacts.PickDistance(40f, 100f, false), Is.GreaterThan(100f), "only through the crane: the road behind first");
            Assert.That(PortFacts.PickDistance(40f, float.MaxValue, false), Is.EqualTo(40f), "against the sky");
        }

        [Test]
        public void TheMonthsAreSavedAndAnOlderSaveHasNone()
        {
            PortFacilities ports = Ports(Part(1, PortKind.Quay));
            ports.Ledger.Lift(ports.Line(1), 10, StockClass.Bulk, 5_000, true);
            ports.Ledger.Lift(ports.Line(1), 11, StockClass.Gas, 6_000, false);
            ports.Ledger.Pay(ports.Line(1), 11, 42);
            var bytes = new MemoryStream();
            ports.Write(new BinaryWriter(bytes));
            PortFacilities again = Ports(Part(1, PortKind.Quay));
            again.Read(new BinaryReader(new MemoryStream(bytes.ToArray())));
            Assert.That(again.Ledger.Of(again, 1, 10).OffKg, Is.EqualTo(ports.Ledger.Of(ports, 1, 10).OffKg));
            Assert.That(again.Ledger.Of(again, 1, 11).OnKg, Is.EqualTo(ports.Ledger.Of(ports, 1, 11).OnKg));
            Assert.That(again.Ledger.Of(again, 1, 11).DuesCents, Is.EqualTo(42L));

            // Format 1: no bookings, nothing handled, and the file ends there.
            var old = new BinaryReader(new MemoryStream(new byte[] { 1, 0, 0, 0, 0, 0, 0, 0, 0 }));
            again.Read(old);
            Assert.That(again.Ledger.Of(again, 1, 10).OffKg.Sum(), Is.Zero);
            Assert.That(old.BaseStream.Position, Is.EqualTo(old.BaseStream.Length));
        }

        [Test]
        public void TheCardSaysTheFirstThingMissing()
        {
            PortFacilities ports = Ports(Part(1, PortKind.Quay, handles: PortCargo.General));
            PortLine line = ports.LineOf(1);
            CargoPort deep = CargoPort.At(Quay, 1), shallow = deep;
            deep.DepthMetres = 12f;
            shallow.DepthMetres = 6f;
            PortNeed Need(CargoPort? port, bool sea, bool road) => PortFacts.Need(ports, line, port, new TankerType[0], sea, road);
            Assert.That(Need(null, false, false), Is.EqualTo(PortNeed.Depth));
            Assert.That(Need(shallow, true, true), Is.EqualTo(PortNeed.Depth));
            Assert.That(Need(deep, false, false), Is.EqualTo(PortNeed.Sea));
            Assert.That(Need(deep, true, false), Is.EqualTo(PortNeed.Road));
            Assert.That(Need(deep, true, true), Is.EqualTo(PortNeed.Crane));

            PortFacilities craned = Ports(Part(1, PortKind.Quay, handles: PortCargo.General), Part(2, PortKind.Crane, handles: PortCargo.Containers));
            Assert.That(craned.LineOf(2).Id, Is.EqualTo(1), "the crane is on the quay");
            Assert.That(PortFacts.Need(craned, craned.LineOf(1), deep, new TankerType[0], true, true), Is.EqualTo(PortNeed.None));
            Assert.That(craned.Parts(craned.LineOf(1)).Select(f => f.Id), Is.EqualTo(new[] { 1, 2 }));

            PortFacilities jetty = Ports(Part(1, PortKind.Jetty));
            var oil = new TankerType { Id = "oil", CargoTonnes = 45_000, DraughtM = 5, LengthM = 50 };
            Assert.That(PortFacts.Need(jetty, jetty.LineOf(1), null, new TankerType[0], true, true), Is.EqualTo(PortNeed.Depth));
            Assert.That(PortFacts.Need(jetty, jetty.LineOf(1), null, new[] { oil }, true, true), Is.EqualTo(PortNeed.None), "a jetty needs no crane");
        }

        [Test]
        public void ATankerShowsWhileItIsOnTheMap()
        {
            PortLine line = Ports(Part(1, PortKind.Jetty)).LineOf(1);
            var oil = new TankerType { Id = "oil", CargoTonnes = 45_000, DraughtM = 5, LengthM = 50 };
            const long at = 1_000L * 86_400_000;
            var calls = new[] { new TankerPortCall(1, 0, 0, "oil", at), new TankerPortCall(2, 0, 0, "oil", at) };
            List<PortShip> At(long ms) => PortFacts.Tankers(calls, line, new[] { oil }, ms);
            double hours = TankerTerminals.BerthHours(oil, oil.CargoTonnes, line.PerHour[(int)PortUnit.Tonnes]);
            Assert.That(At(at - 86_400_000), Is.Empty);
            Assert.That(At(at).Single().Phase, Is.EqualTo(ShipPhase.Berthed));
            Assert.That(At(at).Single().Days, Is.EqualTo(hours / 24).Within(1e-6));
            Assert.That(At(at - 60_000).Single().Phase, Is.EqualTo(ShipPhase.Inbound));
            Assert.That(At(at + (long)(hours * 3_600_000) + 60_000).Single().Phase, Is.EqualTo(ShipPhase.Outbound));
        }
    }
}
