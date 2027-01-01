using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>Goods terminals a part makes one (#2123): which they are, what the undo keeps of them, and where their goods and trains go.</summary>
    public class TerminalJoinTests
    {
        const long A = 101, B = 202, EndA = 9_001, EndB = 9_002, EndA2 = 9_003;
        static readonly MapPoint GateA = new MapPoint(0, 0), GateB = new MapPoint(300, 0), North = new MapPoint(0, 5_000), South = new MapPoint(0, -5_000), Buyer = new MapPoint(900, 900);

        // ---- which -----------------------------------------------------------------------

        static NearTerminal Near(int number, float distance, string by = "", bool parcels = false, bool yard = false) =>
            new NearTerminal { Number = number, Distance = distance, Operator = by, Parcels = parcels, Yard = yard };

        static List<int> Numbers(params NearTerminal[] near) => TerminalJoins.Of(near).ConvertAll(i => near[i].Number);

        [Test]
        public void AllWithinReachAreOneAndTheOldestStays()
        {
            Assert.That(Numbers(), Is.Empty);
            Assert.That(Numbers(Near(4, 12f)), Is.EqualTo(new[] { 4 }));
            Assert.That(Numbers(Near(9, 1f), Near(2, 39f)), Is.EqualTo(new[] { 2, 9 }), "however near the younger is");
            Assert.That(Numbers(Near(9, 1f), Near(2, 39f), Near(5, 20f)), Is.EqualTo(new[] { 2, 5, 9 }));
        }

        [Test]
        public void AnothersTerminalStaysApart()
        {
            Assert.That(Numbers(Near(3, 5f, "org.a"), Near(1, 6f), Near(7, 30f, "org.a")), Is.EqualTo(new[] { 3, 7 }));
            Assert.That(Numbers(Near(3, 5f, null), Near(1, 6f)), Is.EqualTo(new[] { 1, 3 }), "nobody's");
        }

        [Test]
        public void AParcelTerminalStaysApart()
        {
            Assert.That(Numbers(Near(3, 5f), Near(1, 6f, parcels: true), Near(2, 7f)), Is.EqualTo(new[] { 2, 3 }));
            Assert.That(Numbers(Near(3, 5f), Near(1, 2f, parcels: true), Near(2, 7f)), Is.EqualTo(new[] { 1 }), "the nearest is joined as ever, alone");
        }

        [Test]
        public void ASecondSortingYardStaysApart()
        {
            Assert.That(Numbers(Near(3, 5f), Near(1, 6f, yard: true)), Is.EqualTo(new[] { 1, 3 }));
            Assert.That(Numbers(Near(3, 5f), Near(1, 6f, yard: true), Near(2, 7f, yard: true)), Is.EqualTo(new[] { 1, 3 }));
            Assert.That(Numbers(Near(3, 5f, yard: true), Near(1, 6f, yard: true), Near(2, 7f)), Is.EqualTo(new[] { 2, 3 }), "the nearest is always joined");
        }

        [Test]
        public void WhatWasPaidForTheLineStays()
        {
            Assert.That(TerminalJoins.Better(YardConnection.GroundFrame, YardConnection.Signalled), Is.EqualTo(YardConnection.Signalled));
            Assert.That(TerminalJoins.Better(YardConnection.GroundFrame, YardConnection.None), Is.EqualTo(YardConnection.GroundFrame));
        }

        // ---- what the undo keeps -----------------------------------------------------------

        static FreightTerminalState.Terminal Terminal(ulong id, int number, string name) => new FreightTerminalState.Terminal
        {
            Id = id, Number = number, Name = name, Train = "a|b", Operator = "", OpenMinute = 300, CloseMinute = 900, Days = 31, Connection = YardConnection.GroundFrame, YardX = 2f,
        };

        static TerminalJoinRecord Record()
        {
            var r = new TerminalJoinRecord { Stays = Terminal(11, 1, "North") };
            var one = new TerminalJoinRecord.Gone { Terminal = Terminal(22, 2, "South"), YardType = "rail.yard", YardX = 1f, YardY = 2f, YardZ = 3f, YardYaw = 0.5f, YardLevels = 1, Ramp = true,
                TrackGaugeMm = 1_668, TrackWired = true, YardLocomotive = "core:loco", YardWagons = "core:wagon", Staff = new[] { 4, 0, 1 } };
            r.Had.AddRange(new ulong[] { 3, 4 });
            one.Parts.AddRange(new ulong[] { 5, 1UL << 40 });
            one.Shipments.AddRange(new long[] { 7, 1L << 35 });
            one.Switched.Add((1L << 41, true));
            r.Went.Add(one);
            r.Went.Add(new TerminalJoinRecord.Gone { Terminal = Terminal(33, 300, "") });
            return r;
        }

        [Test]
        public void TheRecordComesBackWhole()
        {
            TerminalJoinRecord a = Record(), b = TerminalJoinRecord.Of(a.ToBytes());
            Assert.That(b.Stays, Is.EqualTo(a.Stays));
            Assert.That(b.Went.Count, Is.EqualTo(2));
            Assert.That(b.Went[0].Terminal, Is.EqualTo(a.Went[0].Terminal));
            Assert.That(b.Went[0].Parts, Is.EqualTo(a.Went[0].Parts));
            Assert.That(b.Went[0].Shipments, Is.EqualTo(a.Went[0].Shipments));
            Assert.That(b.Went[0].Switched, Is.EqualTo(a.Went[0].Switched));
            Assert.That(b.Went[0].YardType, Is.EqualTo("rail.yard"));
            Assert.That(b.Went[0].YardYaw, Is.EqualTo(0.5f));
            Assert.That(b.Went[0].Ramp, Is.True);
            Assert.That(b.Had, Is.EqualTo(a.Had));
            Assert.That((b.Went[0].TrackGaugeMm, b.Went[0].TrackWired, b.Went[0].TrackThirdRail), Is.EqualTo((1_668, true, false)));
            Assert.That((b.Went[0].YardLocomotive, b.Went[0].YardWagons), Is.EqualTo(("core:loco", "core:wagon")));
            Assert.That(b.Went[0].Staff, Is.EqualTo(new[] { 4, 0, 1 }));
            Assert.That(b.Went[1].Staff, Is.Empty);
            Assert.That(b.Went[1].Terminal.Number, Is.EqualTo(300));
            Assert.That(b.ToBytes(), Is.EqualTo(a.ToBytes()));
        }

        [Test]
        public void DamagedBytesAreNoRecord()
        {
            byte[] good = Record().ToBytes();
            Assert.That(TerminalJoinRecord.Of(null), Is.Null);
            for (int cut = 0; cut < good.Length; cut++)
            {
                var part = new byte[cut];
                System.Array.Copy(good, part, cut);
                Assert.That(TerminalJoinRecord.Of(part), Is.Null, $"{cut} bytes");
            }
        }

        // ---- goods -------------------------------------------------------------------------

        static FreightRoute Direct(int line, long yard, MapPoint gate, long end, MapPoint at, int trains = 1) =>
            new FreightRoute { Line = line, YardKey = yard, Yard = gate, EdgeKey = end, Edge = at, Trains = trains, Work = new TerminalModel { Key = yard } };

        static Consignment Import(long shipment, int line, long yard, MapPoint gate, long end) => new Consignment
        {
            Shipment = shipment, MassKg = 1_000, Cargo = CargoClass.General, Stock = StockClass.Box, ToFirm = 3, LinkId = 1, To = Buyer, Yard = gate, Line = line, BoardKey = end, AlightKey = yard,
        };

        static Consignment Export(long shipment, int line, long yard, MapPoint gate, long end) => new Consignment
        {
            Shipment = shipment, MassKg = 1_000, Cargo = CargoClass.General, Stock = StockClass.Box, ToFirm = -1, LinkId = 1, Yard = gate, Line = line, BoardKey = yard, AlightKey = end,
        };

        // Terminal A with a line north and B with one north or south, each with goods waiting, aboard, unloaded and on a lorry.
        static RailFreightBook Two(MapPoint endOfB)
        {
            var book = new RailFreightBook();
            book.SetRoutes(new[] { Direct(1, A, GateA, EndA, North), Direct(2, B, GateB, EndB, endOfB) });
            book.Consign(Export(11, 1, A, GateA, EndA));
            book.Consign(Export(20, 2, B, GateB, EndB));
            book.Load(2, 0, B, 10, 1_000);
            book.Consign(Export(21, 2, B, GateB, EndB));
            book.Consign(Import(22, 2, B, GateB, EndB));
            book.Consign(Import(23, 2, B, GateB, EndB));
            book.Load(2, 0, EndB, 10, 2_000);
            book.AddLorry(7, Export(24, 2, B, GateB, EndB));
            return book;
        }

        static long[] Shipments(RailFreightBook book, long terminal)
        {
            var found = new SortedSet<long>();
            book.ShipmentsAt(terminal, found);
            var list = new long[found.Count];
            found.CopyTo(list);
            return list;
        }

        [Test]
        public void TheGoodsOfTheOneThatGoesAreTheOthers()
        {
            RailFreightBook book = Two(North);
            Assert.That(Shipments(book, B), Is.EqualTo(new long[] { 20, 21, 22, 23, 24 }));
            book.Hand(B, A, null, false);
            Assert.That(Shipments(book, B), Is.Empty);
            Assert.That(Shipments(book, A), Is.EqualTo(new long[] { 11, 20, 21, 22, 23, 24 }));
            Assert.That(book.AboardKg(2, 0), Is.EqualTo(2_000), "its train runs on until the lines are built");

            book.SetRoutes(new[] { Direct(1, A, GateB, EndA, North) });
            Assert.That(book.Stats.Released, Is.EqualTo(0), "nothing is sent by road");
            Assert.That(Shipments(book, A), Is.EqualTo(new long[] { 11, 20, 21, 22, 23, 24 }));
            foreach (Consignment c in book.Waiting)
            {
                Assert.That(c.Line, Is.EqualTo(1));
                Assert.That(c.IsImport ? c.BoardKey : c.AlightKey, Is.EqualTo(EndA));
            }

            Assert.That(book.TryLorry(7, out Consignment lorry), Is.True);
            Assert.That((lorry.Line, lorry.BoardKey), Is.EqualTo((1, A)));
        }

        [Test]
        public void ATrainThatRunsOnKeepsItsGoods()
        {
            RailFreightBook book = Two(North);
            book.Hand(B, A, null, false);
            book.MoveTrain((2, 0), (1, 1), EndB, EndA);
            book.SetRoutes(new[] { Direct(1, A, GateA, EndA, North, trains: 2) });
            Assert.That(book.AboardKg(1, 1), Is.EqualTo(2_000));
            Assert.That(book.Unload(1, 1, A, 50), Is.EqualTo(1_000), "the import it had");
        }

        [Test]
        public void EachRailwayEndKeepsItsGoods()
        {
            RailFreightBook book = Two(South);
            book.Hand(B, A, null, false);
            book.SetRoutes(new[] { Direct(1, A, GateA, EndA, North), Direct(5, A, GateA, EndA2, South) });
            foreach (Consignment c in book.Waiting) Assert.That(c.Line, Is.EqualTo(c.Shipment == 11 ? 1 : 5), $"shipment {c.Shipment}");
        }

        [Test]
        public void UndoneEachHasItsGoodsAgain()
        {
            RailFreightBook book = Two(South);
            var had = new HashSet<long>(Shipments(book, B));
            book.Hand(B, A, null, false);
            book.SetRoutes(new[] { Direct(1, A, GateA, EndA, North), Direct(5, A, GateA, EndA2, South) });
            book.Consign(Export(30, 5, A, GateA, EndA2));

            book.Hand(A, B, had.Contains, false);
            book.SetRoutes(new[] { Direct(1, A, GateA, EndA, North), Direct(2, B, GateB, EndB, South), Direct(5, A, GateA, EndA2, South) });
            Assert.That(Shipments(book, B), Is.EqualTo(new long[] { 20, 21, 22, 23, 24 }));
            Assert.That(Shipments(book, A), Is.EqualTo(new long[] { 11, 30 }), "what was booked since stays");
            Assert.That(book.Stats.Released, Is.EqualTo(0));
            foreach (Consignment c in book.Waiting) Assert.That(c.Line, Is.EqualTo(c.Shipment == 11 ? 1 : c.Shipment == 30 ? 5 : 2), $"shipment {c.Shipment}");
        }

        [Test]
        public void GoodsHandedOnTwiceFindTheirRailwayEnd()
        {
            const long Third = 303, EndC = 9_004, EndC2 = 9_005;
            var book = new RailFreightBook();
            book.SetRoutes(new[] { Direct(1, A, GateA, EndA, North), Direct(5, A, GateA, EndA2, South) });
            book.Consign(Export(40, 5, A, GateA, EndA2));
            book.Hand(A, B, _ => true, false);
            book.Hand(B, Third, _ => true, false);
            book.SetRoutes(new[] { Direct(3, Third, GateB, EndC, North), Direct(4, Third, GateB, EndC2, South) });
            Assert.That(book.Waiting[0].Line, Is.EqualTo(4));
        }

        // ---- the sorting yard --------------------------------------------------------------

        // Goods between terminal A and the north by the sorting yard B.
        static RailFreightBook Sorted(out FreightRoute trip, out FreightRoute through)
        {
            trip = new FreightRoute { Line = 6, YardKey = A, Yard = GateA, EdgeKey = B, Edge = GateB, Trains = 1, Work = new TerminalModel { Key = A }, Leg = WagonloadLeg.Trip };
            through = new FreightRoute { Line = 7, YardKey = B, Yard = GateB, EdgeKey = EndB, Edge = North, Trains = 1, Work = new TerminalModel { Key = B }, Leg = WagonloadLeg.Through };
            var book = new RailFreightBook();
            book.SetYards(new[] { new SortingYard { Key = B, Number = 2, At = GateB, Open = true, WagonsPerDay = 100, TrainsHeld = 2, WagonsHeld = 60, TrainWagons = 30 } });
            book.SetRoutes(new[] { trip, through });
            return book;
        }

        static Consignment ByYard(Consignment c, int line, long board, long alight)
        {
            (c.TerminalKey, c.EndKey, c.Line, c.BoardKey, c.AlightKey) = (A, EndB, line, board, alight);
            return c;
        }

        [Test]
        public void GoodsBetweenATerminalAndTheYardItIsNowAreThere()
        {
            RailFreightBook book = Sorted(out _, out _);
            book.Consign(ByYard(Import(50, 6, A, GateA, EndB), 6, B, A));
            book.Consign(ByYard(Import(51, 7, A, GateA, EndB), 7, EndB, B));
            book.Consign(ByYard(Export(52, 6, A, GateA, EndB), 6, A, B));
            Assert.That(book.Waiting.Count, Is.EqualTo(3));
            book.Hand(B, A, null, true);
            Assert.That(book.TryYard(A, out _), Is.True);
            Assert.That(book.TryYard(B, out _), Is.False);

            var off = new List<FreightUnloaded>();
            book.SetYards(new SortingYard[0]);
            book.SetRoutes(new[] { Direct(1, A, GateA, EndA, North) });
            book.TakeUnloaded(off, null);
            Assert.That(off.ConvertAll(u => u.Goods.Shipment), Is.EqualTo(new List<long> { 50 }), "sorted already: it has arrived");
            Assert.That(off[0].Released, Is.False);
            Assert.That(off[0].Goods.AlightKey, Is.EqualTo(A));
            Assert.That(book.Waiting.Count, Is.EqualTo(2));
            foreach (Consignment c in book.Waiting) Assert.That((c.ByYard, c.Line), Is.EqualTo((false, 1)), $"shipment {c.Shipment}");
        }

        [Test]
        public void AYardKeepsItsQueueUnderItsNewKey()
        {
            var queue = new SortingQueue();
            ulong free = queue.Sort(B, 10, 100, 5);
            queue.Move(B, A);
            Assert.That(queue.Sorted(A), Is.EqualTo(10));
            Assert.That(queue.Sorted(B), Is.EqualTo(0));
            Assert.That(queue.Sort(A, 0, 100, 5), Is.EqualTo(free));
            queue.Move(B, A);
            Assert.That(queue.Sorted(A), Is.EqualTo(10), "nothing to move");
        }

        static byte[] Bytes(SortingQueue queue)
        {
            var stream = new MemoryStream();
            queue.Write(new BinaryWriter(stream));
            return stream.ToArray();
        }

        /// <summary>A working terminal sorts by its switch alone, without a track that makes it a yard: whoever goes takes the sorting along, queue and all.</summary>
        [Test]
        public void ATerminalThatGoesAlwaysHandsItsSortingOn()
        {
            RailFreightBook book = Sorted(out FreightRoute trip, out FreightRoute through);
            book.Consign(ByYard(Import(51, 7, A, GateA, EndB), 7, EndB, B));
            ulong free = book.Sorting.Sort(B, 10, 100, 5);
            book.Hand(B, 303, null, false);
            Assert.That(book.TryYard(B, out _), Is.False);
            Assert.That(book.TryYard(303, out _), Is.True);
            Assert.That((book.Sorting.Sorted(B), book.Sorting.Sorted(303)), Is.EqualTo((0L, 10L)));
            Assert.That(book.Sorting.Sort(303, 0, 100, 5), Is.EqualTo(free));
            Assert.That(book.Waiting[0].AlightKey, Is.EqualTo(303), "it is sorted there now");
            trip.EdgeKey = through.YardKey = 303;
            book.SetYards(new[] { new SortingYard { Key = 303, Number = 2, At = GateB, Open = true, WagonsPerDay = 100, TrainsHeld = 2, WagonsHeld = 60, TrainWagons = 30 } });
            book.SetRoutes(new[] { trip, through });
            Assert.That(book.Sorting.Sorted(303), Is.EqualTo(10));
            Assert.That((book.Waiting.Count, book.Stats.Released), Is.EqualTo((1, 0)));
        }

        [Test]
        public void TwoQueuesBecomeOneAndNoWagonIsLost()
        {
            var queue = new SortingQueue();
            ulong a = queue.Sort(A, 10, 100, 0), b = queue.Sort(B, 10, 200, 0), last = queue.Sort(B, 20, 200, 0);
            queue.Move(B, A);
            Assert.That((queue.Sorted(A), queue.Sorted(B)), Is.EqualTo((40L, 0L)));
            Assert.That(queue.Sort(A, 0, 300, 0), Is.EqualTo(System.Math.Max(a, last)), "all is done when it was to be");

            // A saved queue must have its lots in order, each done once.
            byte[] bytes = Bytes(queue);
            var read = new SortingQueue();
            read.Read(new BinaryReader(new MemoryStream(bytes)));
            Assert.That(Bytes(read), Is.EqualTo(bytes));

            // At one rate all the work is what both had: 10 wagons at 100 a day and 30 at 200, of 40.
            Dictionary<ulong, ulong> moved = queue.Retime(A, 300, 0);
            Assert.That(moved.Keys, Is.SupersetOf(new[] { a, b, last }));
            Assert.That((double)moved[last], Is.EqualTo((double)SortingQueue.TicksOf(40, 300)).Within(5.0));
        }

        [Test]
        public void AnIdleQueueTakesNothingFromTheOther()
        {
            var queue = new SortingQueue();
            queue.Sort(A, 1, 100, 0);
            ulong late = queue.Sort(B, 50, 100, 0);
            queue.Retime(B, 200, late + 10);
            queue.Move(B, A);
            byte[] bytes = Bytes(queue);
            Assert.DoesNotThrow(() => new SortingQueue().Read(new BinaryReader(new MemoryStream(bytes))));
            Assert.That(queue.Sorted(A), Is.EqualTo(51));
        }

        // ---- lorry trains ------------------------------------------------------------------

        [Test]
        public void ALorryTrainsLineTakesAFreeNumberOnly()
        {
            var shuttles = new CarShuttles();
            foreach (int number in new[] { 3, 5, 9 }) shuttles.Keep(number, null, 0f, 0f, 1f, 1f, 60f, 60f, 600, 1);
            ShuttleLine nine = shuttles.Find(9);
            Assert.That(shuttles.Renumber(9, 5), Is.False, "that one runs");
            Assert.That(shuttles.Renumber(8, 4), Is.False, "no such line");
            Assert.That(shuttles.Renumber(9, 4), Is.True);
            Assert.That(shuttles.Find(4), Is.SameAs(nine));
            Assert.That(shuttles.Find(9), Is.Null);
            Assert.That((shuttles.Lines[0].Number, shuttles.Lines[1].Number, shuttles.Lines[2].Number), Is.EqualTo((3, 4, 5)));
        }
    }
}
