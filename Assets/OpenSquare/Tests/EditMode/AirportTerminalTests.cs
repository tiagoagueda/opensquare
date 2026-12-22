using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>Airport terminals from parts (issue #1416): the processor hall and its processors, gates, walks, landside, money and rules.</summary>
    public class AirportTerminalTests
    {
        [TearDown]
        public void ResetRules() => AerodromeRules.Set(null, null);

        static AirportRunway Runway(int length, float heading = 90f) => new AirportRunway(0f, 0f, heading, length, 45f, 20f, 20f);

        static Airport Preset(string id)
        {
            AirportPreset p = AirportPresets.Find(id);
            Assert.NotNull(p, id);
            AirportRunway rw = Runway(AirportPresets.ClampRunway(p, 0));
            return new Airport { TypeId = p.TypeId, Runway = rw, Side = 1, Plan = AirportPresets.Build(p, rw, 1) };
        }

        static List<AirportFinding> Findings(Airport a) => AirportReview.Check(a.Layout);

        static bool Says(List<AirportFinding> found, string words) => found.Exists(f => f.Message.Contains(words));

        static (float x, float z) Ahead(AirportPart b, float across, float ahead) => AirportTerminals.World(b, across, ahead);

        // ---------------------------------------------------------------- the presets

        [Test]
        public void EveryPresetBuildsAHallWhoseChainCarriesItsPassengers()
        {
            foreach (AirportPreset p in AirportPresets.All)
            {
                Airport a = Preset(p.Id);
                AirportPart hall = a.Plan.First(AirportPartKind.ProcessorHall);
                Assert.NotNull(hall, p.Id + ": a processor hall");
                Assert.AreEqual(0, a.Plan.Count(AirportPartKind.Terminal), p.Id + ": no old single terminal");
                Assert.AreEqual(0f, hall.SizeX % AirportTerminals.BayM, 0.01f, p.Id + ": whole bays");
                Assert.AreEqual(0f, hall.SizeZ % AirportTerminals.BayDepthM, 0.01f, p.Id);
                Assert.That(a.Plan.Count(AirportPartKind.Kerb), Is.EqualTo(1), p.Id);
                Assert.That(a.Plan.Count(AirportPartKind.CarPark), Is.EqualTo(1), p.Id);
                Assert.AreEqual(p.International, hall.Has(AirportPart.International), p.Id);
                Assert.AreEqual(p.RailHub, a.Plan.Count(AirportPartKind.RailHub) > 0, p.Id);
                TerminalChain chain = a.Capacity.Chain;
                Assert.NotNull(chain, p.Id);
                Assert.That(chain.PassengersPerHour, Is.GreaterThan(0), p.Id + ": " + string.Join(", ", chain.Links));
                List<AirportFinding> found = Findings(a);
                Assert.IsFalse(AirportReview.Refuses(found, out string why), p.Id + ": " + why);
                foreach (string missing in new[] { "No check-in", "No security", "No baggage", "No gates", "passport control", "no kerb", "people mover" })
                {
                    Assert.IsFalse(Says(found, missing), p.Id + ": " + missing);
                }
            }
        }

        [Test]
        public void TheShippedPresetsSayWhichAreInternationalAndWhichHaveARailHub()
        {
            Assert.IsTrue(AirportPresets.Find("international").International);
            Assert.IsTrue(AirportPresets.Find("hub-starter").International);
            Assert.IsTrue(AirportPresets.Find("hub-starter").RailHub);
            Assert.IsFalse(AirportPresets.Find("regional").International);
            Assert.IsFalse(AirportPresets.Find("ga-airfield").RailHub);
        }

        // ---------------------------------------------------------------- the chain

        [Test]
        public void TheSlowestLinkIsTheBottleneckAndItsBandSaysSo()
        {
            Airport a = Preset("international");
            foreach (AirportPart s in a.Plan.Of(AirportPartKind.Security)) s.Count = 1;
            a.Invalidate();
            AirportCapacity c = a.Capacity;
            Assert.AreEqual(TerminalLink.Security, c.Chain.Bottleneck);
            Assert.AreEqual(2 * 180, c.Chain[TerminalLink.Security], "a lane's departing rate, both ways");
            Assert.AreEqual(a.Plan.First(AirportPartKind.Security).Id, c.Chain.BottleneckPartId);
            Assert.AreEqual(ServiceBand.UnderProvided, c.Chain.Band(TerminalLink.Security));
            Assert.AreEqual(AirportLimit.Terminal, c.Limit);
            Assert.AreEqual(360, c.Chain.PassengersPerHour);
        }

        [Test]
        public void ADomesticHallNeedsNoPassportControlAndAnInternationalOneDoes()
        {
            Airport regional = Preset("regional");
            Assert.AreEqual(TerminalChain.Unlimited, regional.Capacity.Chain[TerminalLink.Passport]);
            Airport international = Preset("international");
            Assert.IsTrue(international.Capacity.Chain.International);
            foreach (AirportPart p in international.Plan.Of(AirportPartKind.Passport).ToList()) international.Plan.Remove(p.Id);
            international.Invalidate();
            Assert.AreEqual(0, international.Capacity.Chain[TerminalLink.Passport]);
            Assert.AreEqual(TerminalLink.Passport, international.Capacity.Chain.Bottleneck);
            Assert.IsTrue(Says(Findings(international), "passport control"));
        }

        [Test]
        public void ProcessorsOutsideAHallOrOverItsFloorAreRefused()
        {
            Airport a = Preset("regional");
            AirportPart hall = a.Plan.First(AirportPartKind.ProcessorHall);
            var outside = new AirportPart { Kind = AirportPartKind.CheckIn, Count = 2 };
            outside.Points.Add(Ahead(hall, 0f, -hall.SizeZ * 0.5f - 200f));
            a.Plan.Add(outside);
            a.Invalidate();
            Assert.IsTrue(AirportReview.Refuses(Findings(a), out string why));
            Assert.That(why, Does.Contain("inside a terminal hall"));
            a.Plan.Remove(outside.Id);
            var crowd = new AirportPart { Kind = AirportPartKind.Reclaim, Count = 60, Letter = CodeLetter.E };
            crowd.Points.Add(hall.At);
            a.Plan.Add(crowd);
            a.Invalidate();
            Assert.IsTrue(AirportReview.Refuses(Findings(a), out why));
            Assert.That(why, Does.Contain("no room"));
            hall.Value = 3;
            hall.SizeX *= 20f;
            a.Invalidate();
            Assert.IsFalse(AirportReview.Refuses(Findings(a), out why), why);
        }

        [Test]
        public void HallsSnapToWholeBays()
        {
            var hall = new AirportPart { Kind = AirportPartKind.ProcessorHall, SizeX = 50f, SizeZ = 40f, Value = 9 };
            AirportTerminals.Snap(hall);
            Assert.AreEqual(54f, hall.SizeX);
            Assert.AreEqual(72f, hall.SizeZ);
            Assert.AreEqual(3, hall.Value, "three levels at most");
            var kerb = new AirportPart { Kind = AirportPartKind.Kerb, SizeX = 50f };
            AirportTerminals.Snap(kerb);
            Assert.AreEqual(50f, kerb.SizeX, "only halls and satellites snap");
        }

        [Test]
        public void ParkedStandsWithoutAGateBoardByBus()
        {
            Airport a = Preset("international");
            AirportPart contact = a.Plan.Stands().First(s => s.Stand == StandKind.Contact);
            Assert.AreEqual(StandKind.Contact, AirportTerminals.BoardsAs(a.Plan, contact));
            Assert.NotNull(AirportTerminals.GateOf(a.Plan, contact));
            foreach (AirportPart g in a.Plan.Of(AirportPartKind.GateLounge).ToList()) a.Plan.Remove(g.Id);
            a.Invalidate();
            Assert.AreEqual(StandKind.Remote, AirportTerminals.BoardsAs(a.Plan, contact));
            Assert.IsTrue(Says(Findings(a), "boards by bus"));
            // Without a hall (an airport of phase 1's parts) a contact stand stays one.
            var plain = new AirportPlan();
            AirportPart alone = plain.Add(contact.Clone());
            Assert.AreEqual(StandKind.Contact, AirportTerminals.BoardsAs(plain, alone));
        }

        // ---------------------------------------------------------------- walks

        [Test]
        public void AFarGateWarnsAndAPeopleMoverAnswersIt()
        {
            Airport a = Preset("regional");
            AirportPart hall = a.Plan.First(AirportPartKind.ProcessorHall);
            float side = -hall.SizeX * 0.5f;
            // A pier off the hall's far end, 700 m long, with a gate at its tip.
            var pier = new AirportPart { Kind = AirportPartKind.Pier, Letter = CodeLetter.C, HeadingDeg = hall.HeadingDeg };
            pier.Points.Add(Ahead(hall, side + 2f, 0f));
            pier.Points.Add(Ahead(hall, side - 700f, 0f));
            a.Plan.Add(pier);
            var gate = new AirportPart { Kind = AirportPartKind.GateLounge, Letter = CodeLetter.C, HeadingDeg = hall.HeadingDeg };
            gate.Points.Add(Ahead(hall, side - 690f, 0f));
            a.Plan.Add(gate);
            a.Invalidate();
            List<AirportTerminals.GateWalk> walks = AirportTerminals.Walks(a.Plan);
            AirportTerminals.GateWalk far = walks.First(w => w.GateId == gate.Id);
            Assert.That(far.WalkM, Is.GreaterThan(600).And.LessThan(800));
            Assert.IsFalse(far.PeopleMover);
            Assert.IsTrue(Says(Findings(a), "needs a people mover"));
            Assert.AreEqual(gate.Id, a.Capacity.Chain.FarthestGateId);

            // The same gate in a satellite at the end of a people mover.
            a.Plan.Remove(pier.Id);
            var satellite = new AirportPart { Kind = AirportPartKind.Satellite, SizeX = 72f, SizeZ = 36f, Value = 1, HeadingDeg = hall.HeadingDeg };
            satellite.Points.Add(Ahead(hall, side - 700f, 0f));
            a.Plan.Add(satellite);
            var mover = new AirportPart { Kind = AirportPartKind.Connector, HeadingDeg = hall.HeadingDeg };
            mover.Set(AirportPart.PeopleMover, true);
            mover.Points.Add(Ahead(hall, side + 2f, 0f));
            mover.Points.Add(Ahead(hall, side - 700f + 34f, 0f));
            a.Plan.Add(mover);
            gate.Points[0] = Ahead(hall, side - 700f, 0f);
            a.Invalidate();
            far = AirportTerminals.Walks(a.Plan).First(w => w.GateId == gate.Id);
            Assert.IsTrue(far.PeopleMover);
            Assert.That(far.WalkM, Is.LessThan(300));
            Assert.IsFalse(Says(Findings(a), "needs a people mover"));
            Assert.IsTrue(a.Capacity.Chain.PeopleMover);
        }

        [Test]
        public void AGateOnNothingJoinedToTheHallWarns()
        {
            Airport a = Preset("regional");
            AirportPart hall = a.Plan.First(AirportPartKind.ProcessorHall);
            var gate = new AirportPart { Kind = AirportPartKind.GateLounge, Letter = CodeLetter.C };
            gate.Points.Add(Ahead(hall, hall.SizeX * 0.5f + 400f, 0f));
            a.Plan.Add(gate);
            a.Invalidate();
            List<AirportFinding> found = Findings(a);
            Assert.IsTrue(found.Exists(f => f.PartId == gate.Id && f.Message.Contains("not joined")));
        }

        // ---------------------------------------------------------------- landside and money

        [Test]
        public void StationsTakePassengersOffTheRoads()
        {
            Assert.AreEqual(0.0, AirportTerminals.TransitShare(default));
            double rail = AirportTerminals.TransitShare(new TerminalAccess { RailStations = 1 });
            Assert.That(rail, Is.InRange(0.3, 0.6), "a railway station under the hall");
            double all = AirportTerminals.TransitShare(new TerminalAccess { RailStations = 1, MetroStations = 1, BusStops = 3 });
            Assert.AreEqual(0.7, all, 1e-9, "at most the rules' cap");

            Airport a = Preset("international");
            int byRoad = a.Capacity.Chain[TerminalLink.Landside];
            a.Access = new TerminalAccess { RailStations = 1 };
            a.Invalidate();
            Assert.That(a.Capacity.Chain[TerminalLink.Landside], Is.GreaterThan(byRoad), "fewer cars at the kerb");
            Assert.AreEqual(rail, a.Capacity.Chain.TransitShare, 1e-9);
            foreach (AirportPart k in a.Plan.Of(AirportPartKind.Kerb).ToList()) a.Plan.Remove(k.Id);
            foreach (AirportPart k in a.Plan.Of(AirportPartKind.CarPark).ToList()) a.Plan.Remove(k.Id);
            a.Invalidate();
            Assert.IsTrue(Says(Findings(a), "no kerb"));
        }

        [Test]
        public void ShopsAndCarParksEarnPerDepartingPassenger()
        {
            Airport a = Preset("international");
            (long retail, long parking) = AirportTerminals.EarningsPerDeparting(a.Plan, a.Today, a.Capacity);
            Assert.That(retail, Is.GreaterThan(0).And.LessThanOrEqualTo(AerodromeRules.Current.RetailCentsPerPax));
            Assert.That(parking, Is.GreaterThan(0));
            foreach (AirportPart r in a.Plan.Of(AirportPartKind.Retail)) r.Count /= 4;
            a.Invalidate();
            (long smaller, long _) = AirportTerminals.EarningsPerDeparting(a.Plan, a.Today, a.Capacity);
            Assert.That(smaller, Is.LessThan(retail), "earnings scale with the shops' floor");
            foreach (AirportPart c in a.Plan.Of(AirportPartKind.CarPark).ToList()) a.Plan.Remove(c.Id);
            a.Invalidate();
            Assert.AreEqual(0, AirportTerminals.EarningsPerDeparting(a.Plan, a.Today, a.Capacity).parking);
            (long r1, long p1) = AirportCharges.Takings(a, 180);
            Assert.AreEqual(smaller * (180 * Airports.LoadFactorPct / 100), r1);
            Assert.AreEqual(0, p1);
        }

        [Test]
        public void TenantsAndTheBorderAreNotTheCitysStaff()
        {
            Airport a = Preset("international");
            AirportPart hall = a.Plan.First(AirportPartKind.ProcessorHall);
            (int city, int other) = AirportCharges.Jobs(a);
            var hotel = new AirportPart { Kind = AirportPartKind.Hotel, Count = 300, SizeX = 60f, SizeZ = 30f, HeadingDeg = hall.HeadingDeg };
            hotel.Points.Add(Ahead(hall, hall.SizeX * 0.5f + 400f, -200f));
            a.Plan.Add(hotel);
            a.Invalidate();
            (int city2, int other2) = AirportCharges.Jobs(a);
            Assert.AreEqual(city, city2, "the hotel's staff are its own");
            Assert.AreEqual(other + 150, other2);
            var posts = new Dictionary<AirportEmployer, int>();
            AirportPartCatalog.AddPosts(a.Plan.First(AirportPartKind.Passport), posts);
            Assert.That(posts.Keys, Is.EqualTo(new[] { AirportEmployer.Border }));
            Assert.IsFalse(AirportPartCatalog.CityPays(AirportEmployer.Border, a.Plan));
            Assert.IsFalse(AirportPartCatalog.CityPays(AirportEmployer.Tenant, a.Plan));
        }

        [Test]
        public void AnOpenAirportDrawsItsTerminalsLoadFromTheGrid()
        {
            var book = new AirportBook();
            Airport a = book.Add(Preset("regional"));
            book.Advance(a.Plan.LastOpensDay);
            List<(float x, float z, long watts, int tag)> loads = AirportTerminals.GridLoads(book);
            Assert.AreEqual(1, loads.Count);
            Assert.That(loads[0].watts, Is.GreaterThan(100_000), "a terminal draws hundreds of kilowatts");
            Assert.AreEqual(AirportCharges.PostId(a.Number), loads[0].tag);
            Assert.AreEqual(a.Plan.First(AirportPartKind.ProcessorHall).At.x, loads[0].x);
        }

        // ---------------------------------------------------------------- rules and saves

        [Test]
        public void TheTerminalRulesAreASubTableWithRegionalOverrides()
        {
            var fields = new[] { new KeyValuePair<string, string>("terminals.security_pax_h", "150") };
            var regions = new[] { new AerodromeRegion("long-walks", new[] { "US" }).Set("terminals.walk_limit_m", "900") };
            AerodromeRules rules = AerodromeRules.Read(fields, regions);
            Assert.AreEqual(150, rules.SecurityPaxPerHour);
            AerodromeRules.Set(rules, "US");
            Assert.AreEqual(900, AerodromeRules.Current.WalkLimitM);
            Assert.AreEqual(150, AerodromeRules.Current.SecurityPaxPerHour);
            AerodromeRules.Set(rules, "PT");
            Assert.AreEqual(600, AerodromeRules.Current.WalkLimitM);
            Assert.Throws<FormatException>(() => AerodromeRules.Default.Clone().Apply("terminals.no_such_rule", "1"));
            Assert.Throws<FormatException>(() => AerodromeRules.Default.Clone().Apply("terminals.security_pax_h", "-1"));
            foreach (string key in AerodromeRules.TerminalKeys) Assert.That(key, Does.Match("^terminals\\.[a-z0-9_]+$"));
            Assert.AreEqual(AerodromeRules.TerminalKeys.Length, AerodromeRules.TerminalKeys.Distinct().Count());
        }

        [Test]
        public void TheTerminalsPartsAndFlagsSurviveASave()
        {
            var book = new AirportBook();
            Airport a = book.Add(Preset("hub-starter"));
            AirportPart hall = a.Plan.First(AirportPartKind.ProcessorHall);
            var tunnel = new AirportPart { Kind = AirportPartKind.Connector };
            tunnel.Set(AirportPart.Tunnel, true);
            tunnel.Points.Add(hall.At);
            tunnel.Points.Add(Ahead(hall, 0f, 300f));
            a.Plan.Add(tunnel);
            var stream = new MemoryStream();
            book.Write(new BinaryWriter(stream));
            stream.Position = 0;
            var read = new AirportBook();
            read.Read(new BinaryReader(stream), AirportBook.SaveVersion);
            AirportPlan back = read.All[0].Plan;
            Assert.IsTrue(back.First(AirportPartKind.ProcessorHall).Has(AirportPart.International));
            Assert.IsTrue(back.Find(tunnel.Id).Has(AirportPart.Tunnel));
            Assert.IsFalse(back.Find(tunnel.Id).Has(AirportPart.PeopleMover));
            Assert.AreEqual(a.Plan.First(AirportPartKind.CarPark).Count, back.First(AirportPartKind.CarPark).Count);
            Assert.AreEqual(a.Plan.Count(AirportPartKind.GateLounge), back.Count(AirportPartKind.GateLounge));
            Assert.AreEqual(1, back.Count(AirportPartKind.RailHub));
        }

        [Test]
        public void AnOldSingleTerminalStillGivesItsFigure()
        {
            Airport a = Preset("regional");
            foreach (AirportPart p in a.Plan.Parts.Where(p => AirportTerminals.IsTerminalKind(p.Kind)).ToList()) a.Plan.Remove(p.Id);
            var old = new AirportPart { Kind = AirportPartKind.Terminal, Value = 100 };
            old.Points.Add((0f, 300f));
            a.Plan.Add(old);
            a.Invalidate();
            AirportCapacity c = a.Capacity;
            Assert.IsNull(c.Chain, "no hall, no chain");
            Assert.AreEqual(AirportLimit.Terminal, c.Limit);
            foreach (AirportPart s in a.Plan.Stands()) Assert.AreEqual(s.Stand, AirportTerminals.BoardsAs(a.Plan, s), "stands board as they are");
            Assert.IsTrue(AirportPartKinds.IsKnown((int)AirportPartKind.Terminal));
            Assert.IsTrue(AirportPartKinds.IsKnown((int)AirportPartKind.GaTerminal));
            Assert.IsFalse(AirportPartKinds.IsKnown(13));
            Assert.IsFalse(AirportPartKinds.IsKnown(99));
            Assert.IsTrue(AirportPartKinds.IsKnown((int)AirportPartKind.HeliPad));
        }
    }
}
