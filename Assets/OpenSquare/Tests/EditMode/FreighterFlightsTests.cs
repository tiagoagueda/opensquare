using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The flights' freight (issue #1421): freighters on stands of their own
    /// (decision T13), coming as goods wait, the goods of every plane from the
    /// air trade and back to it, the night wave, the turnaround by the goods,
    /// and saves of version 6 and older (docs/AVIATION.md "Air cargo").
    /// </summary>
    public class FreighterFlightsTests
    {
        static readonly FlightBounds Bounds = new FlightBounds(-2000, -2000, 2000, 2000);

        [SetUp, TearDown]
        public void Reset()
        {
            AerodromeRules.Set(null, null);
            AirFreight.Current = null;
        }

        /// <summary>An air trade with goods waiting both ways that counts every kilogram.</summary>
        sealed class Trade : IAirFreight
        {
            public long InKg, OutKg, UnloadedKg, DepartedKg;
            public readonly SortedDictionary<long, (long kg, bool inbound)> Aboard = new SortedDictionary<long, (long, bool)>();
            public readonly List<string> Calls = new List<string>();

            public long TotalKg => InKg + OutKg + UnloadedKg + DepartedKg + Aboard.Values.Sum(v => v.kg);

            static AirCargoLoad Of(long kg)
            {
                var load = new AirCargoLoad();
                load[AirTreatment.General] = kg;
                return load;
            }

            public AirCargoLoad Waiting(int airport, bool inbound, AirCargoOffer offer) => Of(inbound ? InKg : OutKg);

            public AirCargoLoad Board(in AirFlight flight, bool inbound)
            {
                Assert.That(Aboard.ContainsKey(flight.PlaneId), Is.False, "nothing is aboard yet");
                long kg = Math.Min(flight.RoomKg, inbound ? InKg : OutKg);
                Calls.Add($"board {flight.PlaneId} {(inbound ? "in" : "out")} {kg}");
                if (kg <= 0) return Of(0);
                if (inbound) InKg -= kg;
                else OutKg -= kg;
                Aboard[flight.PlaneId] = (kg, inbound);
                return Of(kg);
            }

            public void Unload(in AirFlight flight)
            {
                Calls.Add("unload " + flight.PlaneId);
                Assert.That(Aboard[flight.PlaneId].inbound, Is.True);
                UnloadedKg += Aboard[flight.PlaneId].kg;
                Aboard.Remove(flight.PlaneId);
            }

            public void Depart(in AirFlight flight)
            {
                Calls.Add("depart " + flight.PlaneId);
                Assert.That(Aboard[flight.PlaneId].inbound, Is.False);
                DepartedKg += Aboard[flight.PlaneId].kg;
                Aboard.Remove(flight.PlaneId);
            }

            public void Lost(long planeId)
            {
                Calls.Add("lost " + planeId);
                (long kg, bool inbound) = Aboard[planeId];
                if (inbound) InKg += kg;
                else OutKg += kg;
                Aboard.Remove(planeId);
            }

            public AirCargoUse UseOf(int airport) => new AirCargoUse();

            public Trade Clone()
            {
                var t = new Trade { InKg = InKg, OutKg = OutKg, UnloadedKg = UnloadedKg, DepartedKg = DepartedKg };
                foreach (KeyValuePair<long, (long, bool)> kv in Aboard) t.Aboard[kv.Key] = kv.Value;
                return t;
            }
        }

        static AircraftType Jet(uint key = 1) => new AircraftType { Key = key, FullId = "test/jet", Seats = 180 };

        static AircraftType Freighter(uint key = 3) => new AircraftType { Key = key, FullId = "test/freighter", CargoTonnes = 100 };

        static readonly AircraftType[] Both = { Jet(), Freighter() };

        /// <summary>A 3 km runway with four stands: <paramref name="freighterStands"/> of them for freighters only, the others for passengers.</summary>
        static Airfield Field(int freighterStands = 2, long id = 7)
        {
            var f = new Airfield(id);
            f.Runways.Add(new Runway(-1500, 0, 1500, 0, 10));
            double[] xs = { -150.0, -50.0, 50.0, 150.0 };
            for (int i = 0; i < 4; i++)
            {
                f.Stands.Add(new Stand(xs[i], 10, 300, 0) { Use = freighterStands == 0 ? StandUse.Any : i < freighterStands ? StandUse.Freighters : StandUse.Passengers });
            }

            f.Taxiway.Add(new FlightPoint(-1400, 10, 150));
            f.Taxiway.Add(new FlightPoint(1400, 10, 150));
            f.MovementsPerHour = 6;
            if (freighterStands > 0) f.FreighterMovementsPerHour = 4;
            return f;
        }

        static void Run(AirTraffic t, Airfield f, double seconds, Action each = null)
        {
            var fields = new[] { f };
            for (double s = 0; s < seconds; s += 1)
            {
                t.Step(1, fields, Both, Bounds);
                each?.Invoke();
            }
        }

        static byte[] Bytes(AirTraffic t)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream)) t.Write(w);
            return stream.ToArray();
        }

        static AirTraffic Load(byte[] bytes, int version = AirTraffic.FormatVersion)
        {
            var t = new AirTraffic();
            using var stream = new MemoryStream(bytes);
            using var r = new BinaryReader(stream);
            t.Read(r, version);
            Assert.That(stream.Position, Is.EqualTo(stream.Length), "the whole save is read");
            return t;
        }

        // ---------------------------------------------------------------- who comes to which stand

        [Test]
        public void EachStandTakesThePlanesItIsFor()
        {
            AircraftType jet = Jet(), freighter = Freighter();
            Assert.That(freighter.Design.Freighter, Is.True);
            foreach ((StandUse use, bool passengers, bool cargo) in new[] { (StandUse.Any, true, true), (StandUse.Passengers, true, false), (StandUse.Freighters, false, true) })
            {
                var s = new Stand(0, 0, 0, 0) { Use = use };
                Assert.That((s.Takes(jet), s.Takes(freighter)), Is.EqualTo((passengers, cargo)), use.ToString());
            }
        }

        [Test]
        public void FreightersKeepToTheirStandsAndPassengersToTheirs()
        {
            AirFreight.Current = new Trade { InKg = long.MaxValue / 4, OutKg = long.MaxValue / 4 };
            var t = new AirTraffic { Seed = 3 };
            Airfield f = Field();
            var seen = new HashSet<int>();
            int freighters = 0;
            Run(t, f, 6 * 3600, () =>
            {
                foreach (Aircraft a in t.Aircraft)
                {
                    if (!seen.Add(a.Id)) continue;
                    freighters += a.Type.Design.Freighter ? 1 : 0;
                    Assert.That(a.Stand <= 2, Is.EqualTo(a.Type.Design.Freighter), "stands 1 and 2 are the freighters'");
                }
            });
            Assert.That(freighters, Is.InRange(5, 14), "two arrivals an hour for six hours");
            Assert.That(seen.Count - freighters, Is.GreaterThan(8), "the passenger planes come beside them");
        }

        [Test]
        public void NoGoodsNoFreighters()
        {
            var t = new AirTraffic { Seed = 3 };   // no air trade: nothing waits
            Run(t, Field(), 4 * 3600, () => Assert.That(t.Aircraft.Any(a => a.Type.Design.Freighter), Is.False));
            Assert.That(t.Landings, Is.GreaterThan(5));
        }

        [Test]
        public void FewGoodsBringFewFreighters()
        {
            int Come(long kg)
            {
                AirFreight.Current = new Standing(kg);
                var t = new AirTraffic { Seed = 11 };
                var seen = new HashSet<int>();
                Run(t, Field(), 24 * 3600, () => seen.UnionWith(t.Aircraft.Where(a => a.Type.Design.Freighter).Select(a => a.Id)));
                return seen.Count;
            }

            int full = Come(1_000_000), tenth = Come(10_000);
            Assert.That(full, Is.GreaterThan(30));
            Assert.That(tenth, Is.InRange(1, full / 4), "a tenth of a load: about one in ten");
        }

        /// <summary>An air trade where the same goods always wait beyond the map and nothing is ever boarded.</summary>
        sealed class Standing : IAirFreight
        {
            readonly long m_Kg;

            public Standing(long kg) => m_Kg = kg;

            public AirCargoLoad Waiting(int airport, bool inbound, AirCargoOffer offer)
            {
                var load = new AirCargoLoad();
                if (inbound) load[AirTreatment.General] = m_Kg;
                return load;
            }

            public AirCargoLoad Board(in AirFlight flight, bool inbound) => new AirCargoLoad();

            public void Unload(in AirFlight flight) => Assert.Fail("nothing was aboard");

            public void Depart(in AirFlight flight) => Assert.Fail("nothing was aboard");

            public void Lost(long planeId) => Assert.Fail("nothing was aboard");

            public AirCargoUse UseOf(int airport) => new AirCargoUse();
        }

        [Test]
        public void ASmallAirportsGoodsFlyBeforeTheyAreSentOnByRoad()
        {
            // 100 t a calendar day (an hour of the planes' clock), three days of it at most: the trade sends older goods by road.
            var trade = new Trade();
            AirFreight.Current = trade;
            Airfield f = Field(4);
            f.MovementsPerHour = 0;   // no holds of passenger planes to take them
            f.FreighterMovementsPerHour = 0.75;   // as one code E stand
            var t = new AirTraffic { Seed = 6, StandsFor = 24 };
            long made = 0, flown = 0;
            var freighters = new HashSet<int>();
            for (int day = 0; day < 30; day++)
            {
                trade.OutKg = Math.Min(300_000, trade.OutKg + 100_000);
                made += 100_000;
                Run(t, f, 3600, () =>
                {
                    foreach (Aircraft a in t.Aircraft)
                    {
                        if (a.Type.Design.Freighter && a.Cargo.Stage == CargoStage.Outbound && freighters.Add(a.Id)) flown += a.Cargo.Load.TotalKg;
                    }
                });
            }

            Assert.That(freighters.Count, Is.GreaterThan(5));
            Assert.That(flown, Is.GreaterThan(made / 2));
        }

        [Test]
        public void PassengersComeOnceACargoOnlyAirportHasStandsForThem()
        {
            Airfield f = Field(4);
            f.MovementsPerHour = 0;
            var t = new AirTraffic { Seed = 5, ArrivalShare = id => 0.3 };   // quiet hours, when most looks bring nobody
            Run(t, f, 2 * 3600);
            Assert.That(t.Aircraft, Is.Empty);
            Run(t, Field(2), 6 * 3600);
            Assert.That(t.Landings, Is.GreaterThan(0));
        }

        [Test]
        public void ACargoOnlyAirportFliesItsFreightersAlone()
        {
            AirFreight.Current = new Trade { InKg = 100_000_000, OutKg = 100_000_000 };
            Airfield f = Field(4);
            f.MovementsPerHour = 0;
            Assert.That((f.PassengerMovementsPerHour, f.MovementsPerHourOrDefault), Is.EqualTo((0.0, 4.0)));
            var t = new AirTraffic { Seed = 5 };
            Run(t, f, 6 * 3600, () => Assert.That(t.Aircraft.All(a => a.Type.Design.Freighter), Is.True));
            Assert.That(t.Landings, Is.GreaterThan(4));
            Assert.That(t.TakeOffs, Is.GreaterThan(2));
        }

        [Test]
        public void WithoutFreighterStandsTheyComeAmongTheOthersAsBefore()
        {
            var t = new AirTraffic { Seed = 3 };
            var types = new HashSet<bool>();
            Run(t, Field(0), 6 * 3600, () => types.UnionWith(t.Aircraft.Select(a => a.Type.Design.Freighter)));
            Assert.That(types, Is.EquivalentTo(new[] { true, false }));
        }

        // ---------------------------------------------------------------- their goods

        [Test]
        public void EveryKilogramIsBoardedUnloadedAndSoldOnce()
        {
            var trade = new Trade { InKg = 40_000_000, OutKg = 40_000_000 };
            AirFreight.Current = trade;
            var t = new AirTraffic { Seed = 9, StandsFor = 24 };
            Run(t, Field(), 5 * 3600, () =>
            {
                Assert.That(trade.TotalKg, Is.EqualTo(80_000_000));
                Assert.That(t.Aircraft.Sum(a => a.Cargo.Load.TotalKg), Is.EqualTo(trade.Aboard.Values.Sum(v => v.kg)), "what the planes say is what the trade says");
            });
            Assert.That(trade.UnloadedKg, Is.GreaterThan(0));
            Assert.That(trade.DepartedKg, Is.GreaterThan(0));
            Assert.That(trade.Calls.Any(c => c.EndsWith(" in 2400000")), Is.True, "a freighter of 100 t brings the goods of 24 flights");
            Assert.That(trade.Calls.Any(c => c.EndsWith(" in 60000")), Is.True, "a single-aisle's belly 2.5 t of each");
        }

        [Test]
        public void AnAirportThatGoesPutsTheGoodsAboardBackToWaiting()
        {
            var trade = new Trade { InKg = 9_000_000, OutKg = 9_000_000 };
            AirFreight.Current = trade;
            var t = new AirTraffic { Seed = 9 };
            Run(t, Field(), 2 * 3600);
            Assert.That(trade.Aboard, Is.Not.Empty);
            t.Step(1, new Airfield[0], Both, Bounds);
            Assert.That(t.Aircraft, Is.Empty);
            Assert.That(trade.Aboard, Is.Empty);
            Assert.That(trade.TotalKg, Is.EqualTo(18_000_000));
        }

        [Test]
        public void ASaveHalfWayGoesOnAsIfNothingHadHappened()
        {
            var first = new Trade { InKg = 40_000_000, OutKg = 40_000_000 };
            AirFreight.Current = first;
            Airfield f = Field();
            f.NightWavePerHour = 4;
            var a = new AirTraffic { Seed = 21, StandsFor = 24, HourOfDay = 23 };
            Run(a, f, 2 * 3600 + 1_234);
            bool Mixed() => a.Aircraft.Select(p => p.Cargo.Stage).Distinct().Count() > 1;
            for (int i = 0; i < 3600 && !Mixed(); i++) Run(a, f, 1);
            Assert.That(a.Aircraft.Select(p => p.Cargo.Stage).Distinct().Count(), Is.GreaterThan(1), "some with goods in, some with goods out");
            byte[] saved = Bytes(a);
            AirTraffic b = Load(saved);
            b.StandsFor = 24;
            b.HourOfDay = 23;
            Assert.That(Bytes(b), Is.EqualTo(saved), "written again it is the same");
            Trade second = first.Clone();
            Run(a, f, 3 * 3600);
            AirFreight.Current = second;
            Run(b, f, 3 * 3600);
            Assert.That(Bytes(b), Is.EqualTo(Bytes(a)));
            Assert.That((second.InKg, second.OutKg, second.UnloadedKg, second.DepartedKg), Is.EqualTo((first.InKg, first.OutKg, first.UnloadedKg, first.DepartedKg)));
        }

        // ---------------------------------------------------------------- saves

        /// <summary>The bytes version 6 added to a save (<see cref="AirTraffic.Write"/>): the freighters due, the share of the goods flown, the waves' logs, each plane's class and goods.</summary>
        static int BytesOfVersion6(AirTraffic t, Airfield f)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream))
            {
                foreach (AirTraffic.RunwayState rs in t.StateOf(f.Id).Runways)
                {
                    rs.WaveLog.Write(w);
                    rs.WaveLogged.Write(w);
                }

                w.Flush();
                return (int)stream.Length + 4 * 8 + t.Aircraft.Count * (1 + 1 + 4 + 8 + 1 + AirTreatments.Count * 8);
            }
        }

        [Test]
        public void AVersion5SaveLoadsWithNothingAboardAndFliesOn()
        {
            Assert.That(AirTraffic.FormatVersion, Is.EqualTo(6));
            Airfield f = Field(0);
            var t = new AirTraffic { Seed = 3, HourOfDay = 9 };
            Run(t, f, 2 * 3600);
            byte[] now = Bytes(t);
            AirTraffic old = Load(now.Take(now.Length - BytesOfVersion6(t, f)).ToArray(), 5);
            Assert.That(old.Aircraft.Count, Is.EqualTo(t.Aircraft.Count));
            for (int i = 0; i < old.Aircraft.Count; i++)
            {
                Aircraft was = t.Aircraft[i], a = old.Aircraft[i];
                Assert.That((a.Id, a.Phase, a.Stand, a.Agent.Distance), Is.EqualTo((was.Id, was.Phase, was.Stand, was.Agent.Distance)));
                Assert.That((a.Cargo.Class, a.Cargo.Load.TotalKg), Is.EqualTo((MovementClass.Scheduled, 0L)));
            }

            // From then on they carry goods: those that come, and those still at their stands.
            var trade = new Trade { InKg = 9_000_000, OutKg = 9_000_000 };
            AirFreight.Current = trade;
            long landed = old.Landings;
            Run(old, f, 2 * 3600, () => Assert.That(trade.TotalKg, Is.EqualTo(18_000_000)));
            Assert.That(old.Landings, Is.GreaterThan(landed));
            Assert.That(trade.DepartedKg, Is.GreaterThan(0));
        }

        [Test]
        public void ADamagedClassIsRefused()
        {
            var t = new AirTraffic { Seed = 3 };
            Airfield f = Field(0);
            Run(t, f, 60);
            byte[] bytes = Bytes(t);
            Assert.That(t.Aircraft, Is.Not.Empty);
            bytes[bytes.Length - (1 + 1 + 4 + 8 + 1 + AirTreatments.Count * 8)] = 9;   // the last plane's class
            Assert.Throws<InvalidDataException>(() => Load(bytes));
        }

        // ---------------------------------------------------------------- the night wave

        static AirportCurfew Curfew(CurfewScheme scheme, bool exempt, int cap = 0)
        {
            var rules = new NoiseRules();
            if (exempt) rules.Apply("night_waves_exempt", "true");
            return new AirportCurfew(scheme, cap, rules);
        }

        static AirTraffic FlyANight(AirportCurfew curfew, out Airfield f, int hour = 1)
        {
            f = Field();
            f.NightWavePerHour = 6;
            var gate = new CurfewGate { Curfew = curfew, UsualPerHour = id => 12 };
            var t = new AirTraffic { Seed = 4, Gate = gate, HourOfDay = hour };
            AirFreight.Current = new Trade { InKg = 90_000_000, OutKg = 90_000_000 };
            long hours = 0;
            var fields = new[] { f };
            for (int s = 0; s < 4 * 3600; s++)
            {
                gate.SetTime(hour, hours + s / 3600);
                t.Step(1, fields, Both, Bounds);
            }

            return t;
        }

        [Test]
        public void ACurfewStopsTheNightWaveUnlessTheRulesExemptIt()
        {
            long Waves(AirTraffic t, Airfield f) => t.Aircraft.Count(a => a.Cargo.Class == MovementClass.NightWave) + (long)t.StateOf(f.Id).Runways.Sum(r => r.WaveLog.Counts.Values.Sum(c => c.Sum()));
            AirTraffic free = FlyANight(AirportCurfew.None, out Airfield f);
            Assert.That(Waves(free, f), Is.GreaterThan(5));
            AirTraffic banned = FlyANight(Curfew(CurfewScheme.NightBan, false), out f);
            Assert.That(Waves(banned, f), Is.EqualTo(0));
            Assert.That(banned.Landings, Is.EqualTo(0));
            AirTraffic exempt = FlyANight(Curfew(CurfewScheme.NightBan, true), out f);
            Assert.That(Waves(exempt, f), Is.GreaterThan(5), "the wave flies");
            Assert.That(exempt.StateOf(f.Id).Runways.Sum(r => r.Log.Counts.Count), Is.EqualTo(0), "and nothing else does");
            Assert.That(exempt.TakeOffs, Is.GreaterThan(1), "it leaves again too");
            AirTraffic noon = FlyANight(AirportCurfew.None, out f, 12);
            Assert.That(Waves(noon, f), Is.EqualTo(0), "by day there is none");
        }

        [Test]
        public void TheGateAsksTheFlightsClass()
        {
            var gate = new CurfewGate { Curfew = Curfew(CurfewScheme.NightBan, true, 3), UsualPerHour = id => 12 };
            gate.SetTime(2, 50);
            Assert.That((gate.Closed(7), gate.Closed(7, MovementClass.NightWave)), Is.EqualTo((true, false)));
            for (int i = 0; i < 3; i++) gate.Moved(7, MovementClass.NightWave);
            Assert.That(gate.Closed(7, MovementClass.NightWave), Is.True, "the cap holds for every class");
            gate.Curfew = Curfew(CurfewScheme.NightBan, false);
            gate.SetTime(2, 51);
            Assert.That(gate.Closed(7, MovementClass.NightWave), Is.True);
        }

        [Test]
        public void TheContoursHearTheNightWaveAndTheFreightersThatFly()
        {
            double At(List<AirportNoiseSource> sources, int hour) => sources.Sum(s => s.Movements.Sum(m => m.TakeOffs[hour] + m.Landings[hour]));
            double[] flat = DailyTraffic.Profile(0);
            Airfield f = Field();
            f.NightWavePerHour = 5;
            f.FreighterKgPerDay = 1_000;
            List<AirportNoiseSource> now = AirportMovements.Sources(f, Both, null, flat);
            Assert.That(At(now, 12), Is.EqualTo(6).Within(1e-9), "no goods flew yesterday: the passengers' alone");
            Assert.That(At(now, 1), Is.EqualTo(11).Within(1e-9), "and the wave at night");
            Assert.That(At(now, 23), Is.EqualTo(11).Within(1e-9));
            Assert.That(At(now, 4), Is.EqualTo(6).Within(1e-9), "it ends at four");
            Assert.That(At(AirportMovements.Sources(f, Both, Curfew(CurfewScheme.NightBan, false), flat), 1), Is.EqualTo(0));
            Assert.That(At(AirportMovements.Sources(f, Both, Curfew(CurfewScheme.NightBan, true), flat), 1), Is.EqualTo(5).Within(1e-9));
            Assert.That(At(AirportMovements.Sources(f, Both, Curfew(CurfewScheme.None, false, 8), flat), 1), Is.EqualTo(8).Within(1e-9), "a cap leaves the wave what the others do not fly");
            Assert.That(At(AirportMovements.Sources(f, Both, Curfew(CurfewScheme.NightBan, true, 3), flat), 1), Is.EqualTo(3).Within(1e-9));

            // A runway with no room for freighters: the passengers' movements stay the passenger planes'.
            Airfield full = Field();
            full.FreighterMovementsPerHour = 0;
            List<AirportNoiseSource> none = AirportMovements.Sources(full, Both, null, flat);
            Assert.That(At(none, 12), Is.EqualTo(6).Within(1e-9));
            Assert.That(none.Sum(s => s.Movements.Where(m => m.Type.Design.Freighter).Sum(m => m.TakeOffs[12] + m.Landings[12])), Is.EqualTo(0));

            // What was logged of the waves weighs in as the other movements do.
            AirTraffic flown = FlyANight(Curfew(CurfewScheme.NightBan, true), out Airfield g);
            foreach (AirTraffic.RunwayState rs in flown.StateOf(g.Id).Runways) rs.WaveLogged.Fold(rs.WaveLog);
            g.NightWavePerHour = 0;
            Assert.That(At(AirportMovements.Sources(g, Both, Curfew(CurfewScheme.NightBan, true), flat, flown.StateOf(g.Id)), 1), Is.GreaterThan(0.5));
        }

        // ---------------------------------------------------------------- the turnaround

        static double Minutes(AircraftDesign d, Turnaround.FreightWork? work) =>
            Turnaround.Work(d, new Turnaround.Setting { Stand = StandKind.Remote, Fuel = FuelSupply.Hydrant, Freight = work }).Minutes;

        [Test]
        public void AFreightersTurnFollowsItsTonnesAndTheShedsRate()
        {
            AircraftDesign wide = AircraftDesign.Derive(64.8, 63.8, 0, 100, 149, 3_000, 0, null), narrow = AircraftDesign.Derive(35.8, 44.5, 0, 22, 140, 2_300, 0, null);
            Assert.That(Minutes(wide, new Turnaround.FreightWork { InT = 100, OutT = 100 }), Is.EqualTo(150).Within(0.01), "full both ways: the rules' time");
            Assert.That(Minutes(narrow, new Turnaround.FreightWork { InT = 22, OutT = 22 }), Is.EqualTo(75).Within(0.01));
            double half = Minutes(wide, new Turnaround.FreightWork { InT = 100 }), empty = Minutes(wide, new Turnaround.FreightWork());
            Assert.That(half, Is.EqualTo(78).Within(0.01), "one way only");
            Assert.That(empty, Is.InRange(20, half), "it still takes on fuel");
            // A shed that passes 40 t an hour needs two and a half hours for 100 t; two freighters share it.
            Assert.That(Minutes(wide, new Turnaround.FreightWork { InT = 100, OutT = 100, ShedTPerHour = 40 }), Is.EqualTo(306).Within(0.01));
            Assert.That(Minutes(wide, new Turnaround.FreightWork { InT = 100, OutT = 100, ShedTPerHour = 40, Others = 1 }), Is.EqualTo(606).Within(0.01));
            Assert.That(Minutes(wide, new Turnaround.FreightWork { InT = 100, OutT = 100, ShedTPerHour = 4_000 }), Is.EqualTo(150).Within(0.01), "a fast shed makes the loaders no faster");
        }

        [Test]
        public void APassengerPlanesTurnTakesNoNoticeOfFreight()
        {
            AircraftDesign a320 = AircraftDesign.Derive(35.8, 37.57, 180, 0, 138, 2_100, 0, null);
            Assert.That(Minutes(a320, new Turnaround.FreightWork { InT = 500, OutT = 500, ShedTPerHour = 1 }), Is.EqualTo(Minutes(a320, null)));
        }

        [Test]
        public void TheTrafficAsksForTheTurnWithTheGoodsOfThePlane()
        {
            AirFreight.Current = new Trade { InKg = 90_000_000, OutKg = 90_000_000 };
            Airfield f = Field();
            var asked = new List<(double, double)>();
            f.FreighterTurnSeconds = (type, stand, busy, others, goods) =>
            {
                asked.Add((goods.InT, goods.OutT));
                return 600;
            };
            f.TurnaroundSeconds = (type, stand, busy) =>
            {
                Assert.That(type.Design.Freighter, Is.False);
                return 600;
            };
            Run(new AirTraffic { Seed = 3, StandsFor = 24 }, f, 3 * 3600);
            Assert.That(asked, Is.Not.Empty);
            Assert.That(asked, Is.All.EqualTo((100.0, 100.0)), "the tonnes of one flight, not of the 24 it stands for");
        }
    }
}
