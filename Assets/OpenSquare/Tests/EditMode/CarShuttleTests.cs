using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Transit;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Car shuttles (#1197): road vehicles booked onto a rail line whose trains carry them, checked
    /// in at the terminal, queued, driven onto a train standing there, carried to the other end and
    /// driven off; the carriers' loads, the quotes against the road, and the save.
    /// </summary>
    public class CarShuttleTests
    {
        const int Tps = 30;

        static readonly ShuttleVehicle C = ShuttleVehicle.Car, K = ShuttleVehicle.Coach, L = ShuttleVehicle.Lorry;

        // A passenger shuttle in small: two single-deck carriers (a car, a coach, a car) and two double-deck ones of eight cars.
        static ShuttleTrain Passenger() => new ShuttleTrain(new[]
        {
            new[] { C, K, C }, new[] { C, K, C }, new[] { C, C, C, C, C, C, C, C }, new[] { C, C, C, C, C, C, C, C },
        });

        static ShuttleTrain Lorries(int n)
        {
            var carriers = new List<ShuttleVehicle[]>();
            for (int i = 0; i < n; i++) carriers.Add(new[] { L });
            return new ShuttleTrain(carriers);
        }

        static (CarShuttles shuttles, ShuttleLine line) Line(ShuttleTrain train, int headway = 600)
        {
            var s = new CarShuttles();
            ShuttleLine line = s.Keep(7, train, 0f, 0f, 2000f, 0f, 120f, 130f, headway, 0);
            return (s, line);
        }

        // Runs the train standing at an end until nothing more moves, from tick `from`; gives the tick it stopped.
        static ulong WorkUntilIdle(CarShuttles s, ShuttleLine line, int end, ulong from)
        {
            ulong t = from;
            for (int i = 0; i < 100_000; i++, t++)
            {
                s.Work(line, 0, end, t, Tps);
                ShuttleRun r = line.RunOf(0);
                bool unloading = r.BoundFor == end && r.Aboard > 0;
                bool canLoad = false;
                foreach (ShuttleArrival a in line.Ends[end].Waiting)
                {
                    if (a.ReadyTick <= t) canLoad = true;
                }

                if (!unloading && (!canLoad || r.Aboard >= line.Train.Places) && t >= r.NextMoveTick) return t;
            }

            return t;
        }

        [Test]
        public void PlacesTakeTheirKindAndCoachesPlacesTakeCars()
        {
            Assert.That(ShuttlePlaces.Takes(K, C), Is.True, "a car on a coach's place");
            Assert.That(ShuttlePlaces.Takes(C, K), Is.False, "no coach on a double deck");
            Assert.That(ShuttlePlaces.Takes(L, C), Is.False);
            Assert.That(ShuttlePlaces.Takes(C, ShuttleVehicle.None), Is.False);
            Assert.That(ShuttlePlaces.Parse("lorry"), Is.EqualTo(L));
            Assert.That(ShuttlePlaces.Parse("van"), Is.EqualTo(ShuttleVehicle.None));

            ShuttleTrain t = Passenger();
            Assert.That(t.Carriers, Is.EqualTo(4));
            Assert.That(t.Places, Is.EqualTo(22));
            Assert.That(t.PlacesFor(C), Is.EqualTo(22));
            Assert.That(t.PlacesFor(K), Is.EqualTo(2));
            Assert.That(t.PlacesFor(L), Is.Zero);
            Assert.That(t.HasRoom(0, 2, 0, 0, K), Is.True, "two cars on the car places leave the coach's place");
            Assert.That(t.HasRoom(0, 3, 0, 0, K), Is.False, "a car on the coach's place");
            Assert.That(t.HasRoom(0, 2, 1, 0, C), Is.False, "full");
            Assert.That(t.HasRoom(2, 7, 0, 0, C), Is.True);
            Assert.That(t.HasRoom(2, 0, 0, 0, K), Is.False);
        }

        [Test]
        public void TrainsAreMadeFromTheWagonsThatCarryVehicles()
        {
            var loco = new VehicleSpec();
            var carrier = new VehicleSpec { CarriesVehicles = new[] { "car", "coach", "car" } };
            var lorry = new VehicleSpec { CarriesVehicles = new[] { "lorry" } };
            Assert.That(ShuttleTrain.Of(new[] { loco, loco }), Is.Null, "no carriers, no shuttle");
            ShuttleTrain t = ShuttleTrain.Of(new[] { loco, carrier, lorry, carrier });
            Assert.That(t.Carriers, Is.EqualTo(3));
            Assert.That(t.PlacesOf(1), Is.EqualTo(1));
            Assert.That(t.Places, Is.EqualTo(7));
        }

        [Test]
        public void CarriesVehiclesIsReadAndWrittenWithTheAsset()
        {
            const string toml = "id = \"w\"\ntype = \"vehicle\"\nmodel = \"m.glb\"\n[vehicle]\nmode = \"rail\"\nmax_speed_kmh = 100\npassengers = 10\n"
                + "carries_vehicles = [\"car\", \"coach\", \"car\"]\n";
            AssetDefinition a = AssetDefinition.Parse(toml);
            Assert.That(a.Spec.CarriesVehicles, Is.EqualTo(new[] { "car", "coach", "car" }));
            Assert.That(a.ToToml(), Does.Contain("carries_vehicles = [\"car\", \"coach\", \"car\"]"));

            Assert.Throws<ModException>(() => AssetDefinition.Parse(toml.Replace("\"coach\"", "\"tank\"")), "an unknown vehicle is refused");
            Assert.Throws<ModException>(() => AssetDefinition.Parse(toml.Replace("[\"car\", \"coach\", \"car\"]", "3")), "a list is needed");
        }

        [Test]
        public void VehiclesCheckInQueueBoardRideAndDriveOff()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger());
            Assert.That(s.Book(7, 0, C, 10, 300, Tps), Is.True);
            ShuttleArrival a = line.Ends[0].Waiting[0];
            // Ten cars through six booths at 30 s each: two rounds, 50 s.
            Assert.That(a.ReadyTick, Is.EqualTo(300UL + 50UL * Tps));

            // A train standing there before they are through check-in takes nobody.
            Assert.That(s.Work(line, 0, 0, 400, Tps), Is.Zero);
            ulong t = WorkUntilIdle(s, line, 0, a.ReadyTick);
            ShuttleRun r = line.RunOf(0);
            Assert.That(r.Aboard, Is.EqualTo(10));
            Assert.That(line.Boarded, Is.EqualTo(10));
            Assert.That(r.BoundFor, Is.EqualTo(1));
            Assert.That(line.Ends[0].Waiting, Is.Empty);
            // Two lanes, 8 s a move: five moves.
            Assert.That(t - a.ReadyTick, Is.GreaterThanOrEqualTo(4UL * 8 * Tps));
            // The front carriers fill first.
            Assert.That(r.Cars[0], Is.EqualTo(3));
            Assert.That(r.Cars[1], Is.EqualTo(3));
            Assert.That(r.Cars[2], Is.EqualTo(4));
            Assert.That(r.Cars[3], Is.Zero);

            // At the same end again they stay aboard; at the far end they drive off.
            Assert.That(s.Work(line, 0, 0, t + 10_000, Tps), Is.Zero);
            WorkUntilIdle(s, line, 1, t + 20_000);
            Assert.That(r.Aboard, Is.Zero);
            Assert.That(line.DrivenOff, Is.EqualTo(10));
        }

        [Test]
        public void CarsAndLorriesKeepToTheirOwnShuttlesAndCoachesToTheirPlaces()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger());
            Assert.That(s.Book(7, 0, L, 1, 0, Tps), Is.False, "no lorries on a passenger shuttle");
            Assert.That(s.Quote(line, 0, L, 1, 0, Tps).Reason, Is.EqualTo("This shuttle carries no lorries."));
            (CarShuttles h, ShuttleLine lorries) = Line(Lorries(4));
            Assert.That(h.Book(7, 0, C, 1, 0, Tps), Is.False, "no cars on a lorry shuttle");
            Assert.That(h.Book(7, 0, L, 6, 0, Tps), Is.True);
            WorkUntilIdle(h, lorries, 0, 10_000);
            Assert.That(lorries.RunOf(0).Aboard, Is.EqualTo(4), "a lorry a carrier");
            Assert.That(lorries.Ends[0].Vehicles, Is.EqualTo(2), "the rest wait for the next train");

            // Three coaches for two coach places: the third waits, and the cars behind it still board.
            Assert.That(s.Book(7, 0, K, 3, 0, Tps), Is.True);
            Assert.That(s.Book(7, 0, C, 2, 0, Tps), Is.True);
            WorkUntilIdle(s, line, 0, 10_000);
            ShuttleRun r = line.RunOf(0);
            Assert.That(r.Coaches[0] + r.Coaches[1], Is.EqualTo(2));
            Assert.That(line.Ends[0].Vehicles, Is.EqualTo(1));
            Assert.That(line.Ends[0].Waiting[0].Kind, Is.EqualTo(K));
            Assert.That(r.Cars[0], Is.EqualTo(2), "both cars either side of the first coach");
        }

        [Test]
        public void CarrierLoadsFollowTheVehiclesAboard()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger());
            s.Book(7, 0, C, 4, 0, Tps);
            WorkUntilIdle(s, line, 0, 10_000);
            var fill = new float[4];
            Assert.That(line.RunOf(0).Fill(line.Train, fill), Is.EqualTo(4));
            Assert.That(fill, Is.EqualTo(new[] { 1f, 1f / 3f, 0f, 0f }).Within(1e-4f));

            // Driving off, the front carrier empties first.
            s.Work(line, 0, 1, 100_000, Tps);
            line.RunOf(0).Fill(line.Train, fill);
            Assert.That(fill, Is.EqualTo(new[] { 1f / 3f, 1f / 3f, 0f, 0f }).Within(1e-4f));
        }

        [Test]
        public void QueuesHaveRoomForSoManyAndQuotesCountTheTrainsAhead()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger(), headway: 600);
            ShuttleQuote first = s.Quote(line, 0, C, 1, 0, Tps);
            Assert.That(first.Ok, Is.True);
            // Check-in 5 s (one car, six booths, rounded up), half a headway, the run, half the train driving off ahead.
            Assert.That(first.Seconds, Is.EqualTo(5f + 300f + 120f + 0.5f * 22 / 2 * 5).Within(0.01f));
            Assert.That(first.FareCents, Is.EqualTo(ShuttleRules.Default.CarFareCents));
            Assert.That(s.Quote(line, 1, C, 1, 0, Tps).Seconds - first.Seconds, Is.EqualTo(10f).Within(0.01f), "back is 130 s");

            Assert.That(s.Book(7, 0, C, 44, 0, Tps), Is.True);
            ShuttleQuote later = s.Quote(line, 0, C, 1, 0, Tps);
            Assert.That(later.Seconds - first.Seconds, Is.GreaterThanOrEqualTo(2 * 600f), "two trains full ahead of it");

            // 2 500 m of lanes, 7 m a car.
            Assert.That(s.Book(7, 0, C, 2500 / 7 - 44, 0, Tps), Is.True);
            ShuttleQuote full = s.Quote(line, 0, C, 1, 0, Tps);
            Assert.That(full.Ok, Is.False);
            Assert.That(full.Reason, Is.EqualTo("The shuttle terminal's queueing lanes are full."));
            Assert.That(s.Book(7, 0, C, 1, 0, Tps), Is.False);

            line.HeadwaySeconds = 0;
            Assert.That(s.Quote(line, 1, C, 1, 0, Tps).Reason, Is.EqualTo("The car shuttle does not run now."));
        }

        [Test]
        public void TheBestTripTakesTheShuttleOnlyWhereItBeatsTheRoad()
        {
            (CarShuttles s, ShuttleLine _) = Line(Passenger(), headway: 600);
            // The terminals are at (0, 0) and (2000, 0): a straight-line drive at 10 m/s.
            float Drive(float ax, float az, float bx, float bz) => (float)System.Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az)) / 10f;
            ShuttleQuote q = s.BestTrip(-100f, 0f, 2100f, 0f, C, 1, Drive, 1200, 0, Tps);
            Assert.That(q.Ok, Is.True);
            Assert.That(q.From, Is.EqualTo(0));
            Assert.That(q.DriveThereSeconds, Is.EqualTo(10f).Within(0.01f));
            ShuttleQuote back = s.BestTrip(2100f, 0f, -100f, 0f, C, 1, Drive, 1200, 0, Tps);
            Assert.That(back.From, Is.EqualTo(1));

            Assert.That(CarShuttles.BeatsRoad(q, 0f, 0, 1200), Is.True, "no road: the shuttle");
            Assert.That(CarShuttles.BeatsRoad(q, 240f, 0, 1200), Is.False, "a four-minute road beats it");
            Assert.That(CarShuttles.BeatsRoad(q, 100_000f, 0, 1200), Is.True);
            Assert.That(CarShuttles.BeatsRoad(default, 0f, 0, 1200), Is.False);

            // From far out of the way, with onTheWay no terminal is tried.
            Assert.That(s.BestTrip(-9000f, 0f, -8000f, 0f, C, 1, Drive, 1200, 0, Tps, onTheWay: true).Ok, Is.False);
            Assert.That(s.BestTrip(-100f, 0f, 2100f, 0f, C, 1, Drive, 1200, 0, Tps, onTheWay: true).Ok, Is.True);

            float NoRoad(float ax, float az, float bx, float bz) => -1f;
            ShuttleQuote none = s.BestTrip(-100f, 0f, 2100f, 0f, C, 1, NoRoad, 1200, 0, Tps);
            Assert.That(none.Ok, Is.False);
            Assert.That(none.Reason, Is.Not.Empty);
        }

        [Test]
        public void LinesThatGoLeaveTheirVehiclesBehind()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger());
            s.Book(7, 0, C, 5, 0, Tps);
            Assert.That(s.CloseGone((CarShuttles.GoneSeconds - 1) * Tps, Tps), Is.Zero, "kept while lines are rebuilt");
            Assert.That(s.CloseGone(CarShuttles.GoneSeconds * Tps, Tps), Is.EqualTo(1));
            Assert.That(s.Lines, Is.Empty);
            Assert.That(s.Stranded, Is.EqualTo(5));

            (CarShuttles t, ShuttleLine other) = Line(Passenger());
            t.Book(7, 0, C, 3, 0, Tps);
            WorkUntilIdle(t, other, 0, 10_000);
            other.TrimRuns(0);
            Assert.That(other.Stranded, Is.EqualTo(3), "a train taken off the line leaves its vehicles");
            Assert.That(other.Runs, Is.Empty);
        }

        [Test]
        public void TheQueuesAndTheVehiclesAboardAreSaved()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger());
            s.Keep(3, Lorries(2), 0f, 0f, 1000f, 0f, 60f, 60f, 900, 0);
            s.Book(7, 0, C, 6, 0, Tps);
            s.Book(7, 0, K, 1, 0, Tps);
            s.Book(7, 1, C, 2, 0, Tps);
            WorkUntilIdle(s, line, 0, 10_000);
            s.Book(7, 0, C, 3, 20_000, Tps);
            s.Stranded = 4;

            var bytes = new MemoryStream();
            using (var w = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) s.Write(w);
            var read = new CarShuttles();
            bytes.Position = 0;
            using (var r = new BinaryReader(bytes)) read.Read(r, 50_000);

            Assert.That(read.Lines.Count, Is.EqualTo(2));
            Assert.That(read.Lines[0].Number, Is.EqualTo(3));
            ShuttleLine back = read.Find(7);
            Assert.That(back.SeenTick, Is.EqualTo(50_000UL), "kept until the lines are built again");
            Assert.That(back.Boarded, Is.EqualTo(line.Boarded));
            Assert.That(back.Ends[0].Waiting.Count, Is.EqualTo(line.Ends[0].Waiting.Count));
            Assert.That(back.Ends[0].CheckInFreeTick, Is.EqualTo(line.Ends[0].CheckInFreeTick));
            Assert.That(back.Ends[1].Vehicles, Is.EqualTo(2));
            ShuttleRun run = back.RunOf(0);
            Assert.That(run.Cars, Is.EqualTo(line.RunOf(0).Cars));
            Assert.That(run.Coaches, Is.EqualTo(line.RunOf(0).Coaches));
            Assert.That(run.BoundFor, Is.EqualTo(1));
            Assert.That(run.NextMoveTick, Is.EqualTo(line.RunOf(0).NextMoveTick));
            Assert.That(read.Stranded, Is.EqualTo(4));

            // And written again, the same bytes.
            var again = new MemoryStream();
            using (var w = new BinaryWriter(again, System.Text.Encoding.UTF8, true)) read.Write(w);
            Assert.That(again.ToArray(), Is.EqualTo(bytes.ToArray()));
        }

        [Test]
        public void ADamagedOrHostileSaveIsRefused()
        {
            byte[] Save(System.Action<BinaryWriter> write)
            {
                var m = new MemoryStream();
                using (var w = new BinaryWriter(m)) write(w);
                return m.ToArray();
            }

            void Refused(byte[] bytes, string why)
            {
                using var r = new BinaryReader(new MemoryStream(bytes));
                Assert.Throws<InvalidDataException>(() => new CarShuttles().Read(r, 0), why);
            }

            Refused(Save(w => w.Write((byte)9)), "an unknown layout");
            Refused(Save(w => { w.Write((byte)1); w.Write(0L); w.Write(int.MaxValue); }), "more lines than the bytes hold");
            Refused(Save(w => { w.Write((byte)1); w.Write(0L); w.Write(-1); }), "a negative count");

            // A booking of a kind the game has not.
            Refused(Save(w =>
            {
                w.Write((byte)1); w.Write(0L); w.Write(1);
                w.Write(7); w.Write(0L); w.Write(0L); w.Write(0L);
                w.Write(0UL); w.Write(1); w.Write((byte)42); w.Write(1); w.Write(0UL); w.Write(0UL);
                w.Write(0UL); w.Write(0);
                w.Write(0);
            }), "a vehicle of no kind");

            // A train bound for an end the line has not.
            Refused(Save(w =>
            {
                w.Write((byte)1); w.Write(0L); w.Write(1);
                w.Write(7); w.Write(0L); w.Write(0L); w.Write(0L);
                w.Write(0UL); w.Write(0);
                w.Write(0UL); w.Write(0);
                w.Write(1); w.Write(0); w.Write((byte)5); w.Write(0UL); w.Write(0);
            }), "a third end");
        }

        [Test]
        public void BookingsAreReleasedWhenTheirLastVehicleDrivesOff()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger());
            Assert.That(s.Book(7, 0, C, 2, 0, Tps, ticket: 41), Is.True);
            Assert.That(s.Book(7, 0, K, 1, 0, Tps, ticket: 42), Is.True);
            Assert.That(s.Book(7, 0, C, 1, 0, Tps), Is.True, "a booking without a ticket is only counted");
            ulong t = WorkUntilIdle(s, line, 0, 10_000);
            ShuttleRun r = line.RunOf(0);
            Assert.That(r.Aboard, Is.EqualTo(4));
            Assert.That(r.Tickets.Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(s.Released, Is.Empty, "nobody is released while aboard");

            WorkUntilIdle(s, line, 1, t + 20_000);
            var released = new List<ShuttleRelease>();
            s.TakeReleased(released);
            Assert.That(released.Count, Is.EqualTo(2));
            Assert.That(released.Exists(x => x.Ticket == 41 && x.Kind == C && x.End == 1 && !x.Lost && !x.Beyond), Is.True);
            Assert.That(released.Exists(x => x.Ticket == 42 && x.Kind == K), Is.True);
            Assert.That(r.Tickets, Is.Empty);
            Assert.That(s.Released, Is.Empty, "taken once");
        }

        [Test]
        public void VehiclesBoardOnlyBetweenTwoShuttleTerminals()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger());
            s.SetEnds(line, (6, 2500, 2), (0, 0, 0), -1, 0);
            Assert.That(line.Ends[1].IsTerminal, Is.False);
            ShuttleQuote q = s.Quote(line, 0, C, 1, 0, Tps);
            Assert.That(q.Ok, Is.False, "an ordinary station at the far end: the train runs empty");
            Assert.That(q.Reason, Is.EqualTo("Road vehicles board car shuttles only at shuttle terminals."));
            Assert.That(s.Book(7, 1, C, 1, 0, Tps), Is.False);

            // Booked while both were terminals, then the far one rebuilt as an ordinary station: left behind.
            s.SetEnds(line, (6, 2500, 2), (6, 2500, 2), -1, 0);
            Assert.That(s.Book(7, 1, C, 3, 0, Tps, ticket: 9), Is.True);
            Assert.That(s.Book(7, 0, C, 1, 0, Tps, ticket: 10), Is.True);
            s.SetEnds(line, (6, 2500, 2), (0, 0, 0), -1, 500);
            Assert.That(line.Ends[1].Waiting, Is.Empty);
            Assert.That(line.Stranded, Is.EqualTo(3));
            var released = new List<ShuttleRelease>();
            s.TakeReleased(released);
            Assert.That(released.Count, Is.EqualTo(1));
            Assert.That(released[0].Ticket, Is.EqualTo(9));
            Assert.That(released[0].Lost, Is.True);
            Assert.That(s.Work(line, 0, 0, 100_000, Tps), Is.Zero, "the car at the terminal does not board for an ordinary station");
            Assert.That(line.Ends[0].Vehicles, Is.EqualTo(1));
        }

        [Test]
        public void TheTerminalsBoothsAndLanesSetCheckInAndRoom()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger());
            s.SetEnds(line, (2, 70, 1), (6, 2500, 2), -1, 0);
            Assert.That(s.Book(7, 0, C, 4, 300, Tps), Is.True);
            // Four cars through two booths at 30 s each: 60 s.
            Assert.That(line.Ends[0].Waiting[0].ReadyTick, Is.EqualTo(300UL + 60UL * Tps));
            // 70 m of lanes hold ten cars; four are queued.
            Assert.That(s.Book(7, 0, C, 6, 300, Tps), Is.True);
            Assert.That(s.Book(7, 0, C, 1, 300, Tps), Is.False);

            // One loading lane: a car a move.
            ulong ready = line.Ends[0].Waiting[1].ReadyTick;
            Assert.That(s.Work(line, 0, 0, ready, Tps), Is.EqualTo(1));
        }

        [Test]
        public void BoardingClosesBeforeTheTrainLeaves()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger());
            s.Book(7, 0, C, 1, 0, Tps);
            ulong ready = line.Ends[0].Waiting[0].ReadyTick;
            ulong closes = (ulong)ShuttleRules.Default.BoardingClosesSeconds * Tps;
            ulong departs = ready + closes;
            Assert.That(s.Work(line, 0, 0, ready, Tps, departs), Is.Zero, "too late for this train");
            Assert.That(line.Ends[0].Vehicles, Is.EqualTo(1));
            Assert.That(s.Work(line, 0, 0, ready, Tps, departs + 60UL * Tps), Is.EqualTo(1), "in time for the next");
        }

        [Test]
        public void ALineBeyondTheMapEdgeCarriesVehiclesOutAndIn()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger());
            s.SetEnds(line, (6, 2500, 2), (0, 0, 0), 1, 0);
            Assert.That(line.Beyond, Is.EqualTo(1));
            Assert.That(line.Ends[1].IsTerminal, Is.True, "the far terminal beyond the edge is the rules'");

            // Out: they board on the map and leave it with the train.
            s.Book(7, 0, C, 2, 0, Tps, ticket: 5);
            ulong t = WorkUntilIdle(s, line, 0, 10_000);
            Assert.That(line.RunOf(0).Aboard, Is.EqualTo(2));
            // In: a car arriving from beyond waits at the far end.
            s.Book(7, 1, C, 1, 0, Tps, ticket: 6);
            Assert.That(s.CarryBeyond(line, 0, t + 1), Is.EqualTo(3), "two off, one on");
            var released = new List<ShuttleRelease>();
            s.TakeReleased(released);
            Assert.That(released.Count, Is.EqualTo(1));
            Assert.That(released[0].Ticket, Is.EqualTo(5));
            Assert.That(released[0].Beyond, Is.True);
            Assert.That(released[0].Lost, Is.False);
            ShuttleRun r = line.RunOf(0);
            Assert.That(r.Aboard, Is.EqualTo(1));
            Assert.That(r.BoundFor, Is.EqualTo(0));

            // And it drives off at the terminal on the map like any other.
            WorkUntilIdle(s, line, 0, t + 10_000);
            s.TakeReleased(released);
            Assert.That(released.Exists(x => x.Ticket == 6 && x.End == 0 && !x.Beyond), Is.True);

            // Trips across the map do not take a line to beyond it.
            float Drive(float ax, float az, float bx, float bz) => (float)System.Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az)) / 10f;
            Assert.That(s.BestTrip(-100f, 0f, 2100f, 0f, C, 1, Drive, 1200, 0, Tps).Ok, Is.False);
        }

        [Test]
        public void VehiclesLeftBehindReleaseTheirBookingsAsLost()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger());
            s.Book(7, 0, C, 2, 0, Tps, ticket: 1);
            WorkUntilIdle(s, line, 0, 10_000);
            s.TrimRuns(line, 0, 20_000);
            var released = new List<ShuttleRelease>();
            s.TakeReleased(released);
            Assert.That(released.Count, Is.EqualTo(1));
            Assert.That(released[0].Ticket, Is.EqualTo(1));
            Assert.That(released[0].Lost, Is.True);

            s.Book(7, 1, C, 1, 30_000, Tps, ticket: 2);
            Assert.That(s.Close(7), Is.True);
            s.TakeReleased(released);
            Assert.That(released.Exists(x => x.Ticket == 2 && x.Lost), Is.True, "a closed line leaves its queues behind");
        }

        [Test]
        public void TheBookingsAboardAreSavedAndOldSavesStillRead()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger());
            s.Book(7, 0, C, 2, 0, Tps, ticket: 77);
            s.Book(7, 0, C, 1, 0, Tps, ticket: 78);
            WorkUntilIdle(s, line, 0, 10_000);
            s.Book(7, 1, K, 1, 20_000, Tps, ticket: 79);

            var bytes = new MemoryStream();
            using (var w = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) s.Write(w);
            var read = new CarShuttles();
            bytes.Position = 0;
            using (var r = new BinaryReader(bytes)) read.Read(r, 50_000);
            ShuttleLine back = read.Find(7);
            Assert.That(back.RunOf(0).Tickets, Is.EqualTo(line.RunOf(0).Tickets));
            Assert.That(back.Ends[1].Waiting[0].Ticket, Is.EqualTo(79));

            // Driven off after the load, the bookings are released as before.
            back.Train = line.Train;
            back.HeadwaySeconds = line.HeadwaySeconds;
            WorkUntilIdle(read, back, 1, 60_000);
            var released = new List<ShuttleRelease>();
            read.TakeReleased(released);
            Assert.That(released.ConvertAll(x => x.Ticket), Is.EquivalentTo(new long[] { 77, 78 }));

            // A save of the first layout (#1197 before the terminals): no tickets.
            var old = new MemoryStream();
            using (var w = new BinaryWriter(old, System.Text.Encoding.UTF8, true))
            {
                w.Write((byte)1); w.Write(3L); w.Write(1);
                w.Write(7); w.Write(1L); w.Write(0L); w.Write(0L);
                w.Write(0UL); w.Write(1); w.Write((byte)C); w.Write(2); w.Write(0UL); w.Write(0UL);
                w.Write(0UL); w.Write(0);
                w.Write(1); w.Write(0); w.Write((byte)1); w.Write(0UL); w.Write(1); w.Write(1); w.Write(0); w.Write(0);
            }

            var v1 = new CarShuttles();
            old.Position = 0;
            using (var r = new BinaryReader(old)) v1.Read(r, 0);
            Assert.That(v1.Stranded, Is.EqualTo(3));
            Assert.That(v1.Find(7).Ends[0].Waiting[0].Ticket, Is.Zero);
            Assert.That(v1.Find(7).RunOf(0).Aboard, Is.EqualTo(1));
            Assert.That(v1.Find(7).RunOf(0).Tickets, Is.Empty);

            // A booking aboard on a carrier the train has not.
            var bad = new MemoryStream();
            using (var w = new BinaryWriter(bad, System.Text.Encoding.UTF8, true))
            {
                w.Write((byte)2); w.Write(0L); w.Write(1);
                w.Write(7); w.Write(0L); w.Write(0L); w.Write(0L);
                w.Write(0UL); w.Write(0);
                w.Write(0UL); w.Write(0);
                w.Write(1); w.Write(0); w.Write((byte)1); w.Write(0UL); w.Write(1); w.Write(1); w.Write(0); w.Write(0);
                w.Write(1); w.Write(5L); w.Write((byte)C); w.Write(3); w.Write(1);
            }

            bad.Position = 0;
            using (var r = new BinaryReader(bad)) Assert.Throws<InvalidDataException>(() => new CarShuttles().Read(r, 0));
        }

        // ---------------------------------------------------------------- fares in step with the trains' costs (#1581)

        [Test]
        public void APlaceStandsForAsManyVehiclesAsTheTrainStandsForTrains()
        {
            long part = 0;
            int places = 0;
            for (int i = 0; i < 100; i++) places += CarriedVehicles.Places(ref part, 7, 168);
            Assert.That(places, Is.EqualTo(700 / 168));
            Assert.That(part, Is.EqualTo(700 % 168), "the rest wait for more to come");

            part = 0;
            Assert.That(CarriedVehicles.Places(ref part, 3, 1), Is.EqualTo(3), "a calendar as fast as the trains: a place each");
            Assert.That(part, Is.Zero);
            Assert.That(CarriedVehicles.Places(ref part, 50, 24), Is.EqualTo(2));
            Assert.That(part, Is.EqualTo(2));

            part = 700;
            Assert.That(CarriedVehicles.Places(ref part, 1, 24), Is.EqualTo(1), "a slower pace does not turn what was left into a queue");
            Assert.That(CarriedVehicles.Places(ref part, 0, 24), Is.Zero);

            Assert.That(CarriedVehicles.PlacesAtMost(1, 24), Is.EqualTo(1));
            Assert.That(CarriedVehicles.PlacesAtMost(25, 24), Is.EqualTo(2));
            Assert.That(CarriedVehicles.PlacesAtMost(0, 0), Is.EqualTo(1));

            Assert.That(CarriedVehicles.FareCents(15_000, 1, 720), Is.EqualTo(15_000L * 720));
            Assert.That(CarriedVehicles.FareCents(3_000, 132, 24), Is.EqualTo(3_000L * 132 * 24));
            Assert.That(CarriedVehicles.FareCents(3_000, 2, 0), Is.EqualTo(6_000), "never less than one each");
        }

        [Test]
        public void AWellFilledShuttleCoversItsCostsAtEveryPace()
        {
            // The passenger shuttle of core.vehicles-channel-tunnel over 55 km in 35 minutes: EUR 20 a km, one crew.
            const double km = 55.0, hours = 35.0 / 60.0;
            const int places = 132;
            var type = new TransitVehicleType { Id = "shuttle", Mode = TransitMode.HeavyRail, MaintenanceCentsPerKm = 2_000, CostPerHourCents = 2_800 };
            var company = new TransitOperator { Id = "shuttle", Kind = OperatorKind.Concession, Contract = ConcessionContract.NetCost };
            long fare = ShuttleRules.Default.CarFareCents;

            foreach (CalendarPace pace in new[] { CalendarPace.DayPerHour, CalendarPace.WeekPerHour, CalendarPace.MonthPerHour, CalendarPace.QuarterPerHour })
            {
                int scale = TransitSampling.Factor(GameCalendar.MsPerTick(pace), 1), weight = TripSampling.SampleEvery(pace);

                // Trips come, each paying for the cars it stands for, until half a train is full.
                long part = 0, fares = 0;
                int aboard = 0;
                while (aboard < places / 2)
                {
                    aboard += CarriedVehicles.Places(ref part, weight, scale);
                    fares += fare * weight;
                }

                // The leg's costs as BusService books them, track access included.
                long costs = TransitAccounting.Settle(company, type, new LineMonth { VehicleKm = km * scale, VehicleHours = hours * scale }).OperatorCostCents
                    + (long)(new TransitRules().TrackAccessPerKmCents * km * scale);
                Assert.That(fares, Is.GreaterThan(costs), $"{pace}: half full, it covers its leg");
                Assert.That(fares / (double)CarriedVehicles.FareCents(fare, aboard, scale), Is.EqualTo(1.0).Within(0.01), $"{pace}: the two ways to charge agree");
                Assert.That(fare * places / 6, Is.LessThan(costs / scale), $"{pace}: a sixth full, it does not");
            }
        }

        [Test]
        public void ALinesOwnFaresAreQuotedAndLeaveTheTimesAlone()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger());
            s.Keep(8, Passenger(), 0f, 0f, 2000f, 0f, 120f, 130f, 600, 0);
            ShuttleQuote before = s.Quote(line, 0, C, 1, 0, Tps);
            ShuttleFares fares = s.FaresOf(line);
            Assert.That(fares, Is.EqualTo(ShuttleFares.From(ShuttleRules.Default)), "the ruleset's until its operator sets some");
            Assert.That(fares.FareOf(K, true), Is.EqualTo(ShuttleRules.Default.CoachFareCents), "the same in the peak season");

            line.Fares = fares.With(C, false, 2_500).With(C, true, 6_000);
            ShuttleQuote ordinary = s.Quote(line, 0, C, 1, 0, Tps);
            Assert.That(ordinary.FareCents, Is.EqualTo(2_500));
            Assert.That(ordinary.Seconds, Is.EqualTo(before.Seconds), "a fare changes no time");
            Assert.That(s.Quote(line, 0, K, 1, 0, Tps).FareCents, Is.EqualTo(ShuttleRules.Default.CoachFareCents));
            s.Peak = true;
            Assert.That(s.Quote(line, 0, C, 1, 0, Tps).FareCents, Is.EqualTo(6_000));
            Assert.That(s.Quote(s.Find(8), 0, C, 1, 0, Tps).FareCents, Is.EqualTo(before.FareCents), "the other line keeps the ruleset's");
            line.Fares = null;
            Assert.That(s.FareOf(line, C), Is.EqualTo(before.FareCents));

            Assert.That(fares.With(L, true, -5).PeakLorry, Is.Zero);
            Assert.That(fares.With(L, true, long.MaxValue).PeakLorry, Is.EqualTo(ShuttleFares.MaxCents));
        }

        [Test]
        public void ThePeakSeasonFollowsTheHemisphereAndTheHolidays()
        {
            int august = (int)GameCalendar.DayNumber(GameCalendar.ToMilliseconds(1998, 8, 10, 12));
            int november = (int)GameCalendar.DayNumber(GameCalendar.ToMilliseconds(1998, 11, 10, 12));
            int january = (int)GameCalendar.DayNumber(GameCalendar.ToMilliseconds(1998, 1, 20, 12));
            Assert.That(ShuttleFares.IsPeak(august, null, false, true), Is.True, "summer holidays in the north");
            Assert.That(ShuttleFares.IsPeak(november, null, false, false), Is.False);
            Assert.That(ShuttleFares.IsPeak(january, null, false, false), Is.False);
            Assert.That(ShuttleFares.IsPeak(january, null, true, true), Is.True, "summer holidays in the south");
            Assert.That(ShuttleFares.IsPeak(august, null, true, false), Is.False);
        }

        [Test]
        public void FaresAndTheSeasonAreSavedAndDamagedOnesRefused()
        {
            byte[] Bytes(CarShuttles s)
            {
                var m = new MemoryStream();
                using (var w = new BinaryWriter(m)) s.Write(w);
                return m.ToArray();
            }

            (CarShuttles shuttles, ShuttleLine line) = Line(Passenger());
            shuttles.Keep(8, Passenger(), 0f, 0f, 2000f, 0f, 120f, 130f, 600, 0);
            var fares = new ShuttleFares(1, 2, 3, 4, 5, 6);
            line.Fares = fares;
            shuttles.Peak = true;
            byte[] saved = Bytes(shuttles);
            var read = new CarShuttles();
            using (var r = new BinaryReader(new MemoryStream(saved))) read.Read(r, 0);
            Assert.That(read.Find(7).Fares, Is.EqualTo((ShuttleFares?)fares));
            Assert.That(read.Find(8).Fares, Is.Null);
            Assert.That(read.Peak, Is.True);
            Assert.That(Bytes(read), Is.EqualTo(saved));

            line.Fares = new ShuttleFares(-1, 2, 3, 4, 5, 6);
            byte[] bad = Bytes(shuttles);
            using (var r = new BinaryReader(new MemoryStream(bad))) Assert.Throws<InvalidDataException>(() => new CarShuttles().Read(r, 0));
        }

        [Test]
        public void VehiclesShortOfAPlaceAreSaved()
        {
            (CarShuttles s, ShuttleLine line) = Line(Passenger());
            line.PartOf(0, C) = 23;
            line.PartOf(1, L) = 5;
            var bytes = new MemoryStream();
            using (var w = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) s.Write(w);
            var read = new CarShuttles();
            bytes.Position = 0;
            using (var r = new BinaryReader(bytes, System.Text.Encoding.UTF8, true)) read.Read(r, 0);
            Assert.That(read.Find(7).PartOf(0, C), Is.EqualTo(23));
            Assert.That(read.Find(7).PartOf(0, K), Is.Zero);
            Assert.That(read.Find(7).PartOf(1, L), Is.EqualTo(5));
            Assert.That(bytes.Position, Is.EqualTo(bytes.Length), "all of it read");
        }
    }
}
