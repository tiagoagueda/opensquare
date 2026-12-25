using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;

namespace OpenSquare.Tests
{
    /// <summary>What an airport keeps and tells of its cargo (issue #1421): the plan's format 4 and its older forms, the marks of decisions T11 and T13, the rules' table, the seams.</summary>
    public class AirportCargoPlanTests
    {
        [SetUp, TearDown]
        public void Reset()
        {
            AerodromeRules.Set(null, null);
            AirFreight.Current = null;
        }

        static byte[] Bytes(Action<BinaryWriter> write)
        {
            var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) write(w);
            return ms.ToArray();
        }

        static AirportPlan Read(byte[] bytes)
        {
            var r = new BinaryReader(new MemoryStream(bytes));
            AirportPlan plan = AirportPlan.Read(r);
            Assert.AreEqual(bytes.Length, r.BaseStream.Position, "read to the end");
            return plan;
        }

        /// <summary>A plan's bytes as format 3 wrote them.</summary>
        static byte[] Format3(AirportPlan plan)
        {
            byte[] now = Bytes(plan.Write), old = now.Take(now.Length - plan.CargoBlockBytes()).ToArray();
            BitConverter.GetBytes(3).CopyTo(old, 0);
            return old;
        }

        static string PackagesFolder
        {
            get
            {
                for (string d = Directory.GetCurrentDirectory(); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(candidate)) return candidate;
                }

                throw new DirectoryNotFoundException("Assets/StreamingAssets/Packages");
            }
        }

        // ---------------------------------------------------------------- the save

        [Test]
        public void TheCargoBlockSurvivesASaveAndACopyIsItsOwn()
        {
            Airport a = AirportCargoTests.Finished(out AirportPart _);
            a.Plan.Cargo.ShedOpened = a.Plan.Cargo.FreighterStandOpened = true;
            a.Plan.Cargo.Integrator = new AirIntegrator { Firm = 3, SinceDay = 700, LacksSinceDay = 812 };
            byte[] bytes = Bytes(a.Plan.Write);
            AirportPlan back = Read(bytes);
            Assert.IsTrue(back.Cargo.ShedOpened && back.Cargo.FreighterStandOpened);
            Assert.AreEqual((3, 700L, 812L), (back.Cargo.Integrator.Firm, back.Cargo.Integrator.SinceDay, back.Cargo.Integrator.LacksSinceDay));
            Assert.IsTrue(AirportCargo.IsFreighterStand(back.Stands()[0]));
            CollectionAssert.AreEqual(bytes, Bytes(back.Write), "the same bytes again");

            AirportPlan copy = a.Plan.Clone();
            CollectionAssert.AreEqual(bytes, Bytes(copy.Write));
            copy.Cargo.ShedOpened = false;
            copy.Cargo.Integrator.Firm = 0;
            Assert.IsTrue(a.Plan.Cargo.ShedOpened && a.Plan.Cargo.Integrator.IsIn);
        }

        [Test]
        public void EveryPresetHeliportAndSeaplaneBaseOfFormat3StillLoads()
        {
            var plans = new List<AirportPlan>();
            foreach (AirportPreset p in AirportPresets.All)
            {
                var rw = new AirportRunway(0f, 0f, 90f, AirportPresets.ClampRunway(p, 0), 45f, 20f, 20f);
                plans.Add(AirportPresets.Build(p, rw, 1));
            }

            plans.Add(HeliportPresets.Build(AirportPresets.Find("vertiport-roof"), 12f, 34f, 56f, 1_000));
            var water = new AirportPlan();
            water.Add(new AirportPart { Kind = AirportPartKind.Waterlane, WidthM = 75f, Points = { (0f, 0f), (800f, 0f) } });
            water.Add(new AirportPart { Kind = AirportPartKind.Terminal, Points = { (0f, 200f) } });
            plans.Add(water);
            foreach (AirportPlan plan in plans)
            {
                AirportPlan back = Read(Format3(plan));
                Assert.AreEqual(plan.Parts.Count, back.Parts.Count);
                Assert.AreEqual(plan.Ground, back.Ground);
                Assert.AreEqual(plan.Handlers.Count, back.Handlers.Count);
                Assert.IsFalse(back.Cargo.ShedOpened || back.Cargo.FreighterStandOpened || back.Cargo.Integrator.IsIn);
                Assert.AreEqual(long.MinValue, back.Cargo.Integrator.LacksSinceDay);
                CollectionAssert.AreEqual(Bytes(plan.Write), Bytes(back.Write), "written as format 4 it is the same plan");
            }
        }

        [Test]
        public void ANewerPlanIsRefused()
        {
            byte[] bytes = Bytes(new AirportPlan().Write);
            BitConverter.GetBytes(AirportPlan.FormatVersion + 1).CopyTo(bytes, 0);
            Assert.Throws<InvalidDataException>(() => AirportPlan.Read(new BinaryReader(new MemoryStream(bytes))));
        }

        // ---------------------------------------------------------------- from then on (T11, T13)

        [Test]
        public void UntilItsFirstShedOpensAnAirportTradesAsBeforeAndFromThenOnItsShedsDecide()
        {
            Airport a = AirportCargoTests.Finished(out AirportPart shed);
            shed.OpensDay = 100;
            foreach (AirportPart s in a.Plan.Stands()) s.OpensDay = 50;
            var book = new AirportBook();
            book.Advance(10);
            book.Add(a);
            AirportSite before = a.ToSite();
            Assert.IsFalse(before.HasCargoShed);
            Assert.AreEqual(1_800_000 / 2, AirLinkCapacity.FreightKgPerDay(before), "one long runway, as before (#223)");
            Assert.IsFalse(a.Plan.Cargo.FreighterStandOpened);
            book.Advance(50);
            Assert.IsTrue(a.Plan.Cargo.FreighterStandOpened);
            Assert.IsFalse(a.Plan.Cargo.ShedOpened);
            book.Advance(100);
            Assert.IsTrue(a.Plan.Cargo.ShedOpened);
            AirportSite with = a.ToSite();
            Assert.IsTrue(with.HasCargoShed);
            Assert.AreEqual(3_240 * 10_000L / 365, with.CargoKgPerDay);
            Assert.AreEqual((200, -638), (with.CargoPosition.X, with.CargoPosition.Z), "the truck docks");
            Assert.AreEqual((before.Position, before.Runways, before.LongestRunwayM, before.TerminalPassengersPerDay), (with.Position, with.Runways, with.LongestRunwayM, with.TerminalPassengersPerDay));

            // With both removed it carries nothing, and freighters have nowhere to go: not what it did before.
            a.Plan.Remove(shed.Id);
            foreach (AirportPart s in a.Plan.Stands()) a.Plan.Remove(s.Id);
            book.Touch(a);
            Assert.IsTrue(a.Plan.Cargo.ShedOpened && a.Plan.Cargo.FreighterStandOpened);
            AirportSite after = a.ToSite();
            Assert.AreEqual((true, 0L), (after.HasCargoShed, after.CargoKgPerDay));
            var passenger = new AirportPart { Kind = AirportPartKind.Stand };
            Assert.IsFalse(AirportCargo.StandTakes(a.Plan, passenger, true));
        }

        [Test]
        public void AnAirportWithoutAShedReportsTheSameSiteWhateverCargoPartsItHas()
        {
            foreach (AirportPreset p in AirportPresets.All)
            {
                var rw = new AirportRunway(0f, 0f, 90f, AirportPresets.ClampRunway(p, 0), 45f, 20f, 20f);
                var a = new Airport { Number = 1, TypeId = p.TypeId, Runway = rw, Side = 1, Plan = AirportPresets.Build(p, rw, 1) };
                var book = new AirportBook();
                book.Add(a);
                book.Advance(400);
                AirportSite site = a.ToSite();
                Assert.AreEqual((false, 0L, default(MapPoint)), (site.HasCargoShed, site.CargoKgPerDay, site.CargoPosition), p.Id);
                Assert.IsFalse(a.Plan.Cargo.ShedOpened || a.Plan.Cargo.FreighterStandOpened, p.Id);
                Assert.AreEqual(0, AirportCargo.IdlePosts(a));
            }
        }

        [Test]
        public void StandsAreForPassengersOrFreightersByTheMarkOfT13()
        {
            var plan = new AirportPlan();
            var passenger = new AirportPart { Kind = AirportPartKind.Stand };
            var cargo = new AirportPart { Kind = AirportPartKind.Stand, Flags = AirportPart.Freighter };
            Assert.IsTrue(AirportCargo.StandTakes(plan, passenger, false) && AirportCargo.StandTakes(plan, passenger, true));
            Assert.IsTrue(!AirportCargo.StandTakes(plan, cargo, false) && AirportCargo.StandTakes(plan, cargo, true));
            plan.Cargo.FreighterStandOpened = true;
            Assert.IsTrue(AirportCargo.StandTakes(plan, passenger, false) && !AirportCargo.StandTakes(plan, passenger, true));
        }

        // ---------------------------------------------------------------- the rules

        [Test]
        public void TheShippedTableHasEveryFieldAtTheCodesDefault()
        {
            string lua = Regex.Replace(File.ReadAllText(Path.Combine(PackagesFolder, "core.rules", "rulesets", "default.lua")), "--[^\n]*", "");
            int from = lua.IndexOf("cargo = {", lua.IndexOf("aerodrome_rules = {", StringComparison.Ordinal), StringComparison.Ordinal);
            string table = lua.Substring(from + 9, lua.IndexOf('}', from) - from - 9);
            var given = Regex.Matches(table, @"(\w+)\s*=\s*([\w.]+)").Cast<Match>().ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);
            CollectionAssert.AreEquivalent(AirCargoRules.Fields.Select(f => f.Key).ToArray(), given.Keys.ToArray());
            var rules = new AerodromeRules();
            var defaults = new AirCargoRules();
            foreach (KeyValuePair<string, string> kv in given) rules.Apply("cargo." + kv.Key, kv.Value);
            foreach (AirCargoRules.RuleField f in AirCargoRules.Fields) Assert.AreEqual(f.Get(defaults), f.Get(rules.Cargo), f.Key);
        }

        [Test]
        public void EveryFieldIsSetByItsNameAndNoOther()
        {
            Assert.AreEqual(AirCargoRules.Fields.Count, AirCargoRules.Fields.Select(f => f.Key).Distinct().Count());
            foreach (AirCargoRules.RuleField f in AirCargoRules.Fields)
            {
                var r = new AirCargoRules();
                double was = f.Get(r), to = f.YesNo ? 1 - was : was == f.Min ? f.Max : f.Min;
                r.Apply(f.Key, f.YesNo ? (to != 0 ? "true" : "false") : to.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                Assert.AreEqual(to, f.Get(r), f.Key);
                foreach (AirCargoRules.RuleField other in AirCargoRules.Fields)
                {
                    if (other != f) Assert.AreEqual(other.Get(new AirCargoRules()), other.Get(r), f.Key + " also set " + other.Key);
                }
            }
        }

        [Test]
        public void ARegionOverridesAFieldAndMistakesAreRefused()
        {
            var region = new AerodromeRegion("x", new[] { "XX" });
            region.Fields.Add(new KeyValuePair<string, string>("cargo.needs_bonded", "false"));
            region.Fields.Add(new KeyValuePair<string, string>("cargo.belly_t_wide", "15"));
            AerodromeRules rules = AerodromeRules.Read(new List<KeyValuePair<string, string>> { new KeyValuePair<string, string>("cargo.uld_t", "3") }, new List<AerodromeRegion> { region });
            AirCargoRules there = rules.ForCountry("XX").Cargo, elsewhere = rules.ForCountry("YY").Cargo;
            Assert.AreEqual((false, 15.0, 3.0), (there.NeedsBonded, there.BellyTWide, there.UldT));
            Assert.AreEqual((true, 20.0, 3.0), (elsewhere.NeedsBonded, elsewhere.BellyTWide, elsewhere.UldT));
            Assert.Throws<FormatException>(() => rules.Apply("cargo.no_such", "1"));
            Assert.Throws<FormatException>(() => rules.Apply("cargo.uld_t", "0"));
            Assert.Throws<FormatException>(() => rules.Apply("cargo.uld_t", "much"));
            Assert.Throws<FormatException>(() => rules.Apply("cargo.needs_bonded", "2"));
        }

        // ---------------------------------------------------------------- the seams

        [Test]
        public void TheTreatmentsAreTheGoodsSharesInOrder()
        {
            Assert.AreEqual(AirTreatments.Count, AirShares.Keys.Length + 1);
            for (int i = 0; i < AirShares.Keys.Length; i++) Assert.AreEqual(AirShares.Keys[i].Replace("_", ""), AirTreatments.OfKey(i).ToString().ToLowerInvariant());
        }

        [Test]
        public void ALoadAddsUpAndIsReadBackAlsoWithFewerOrMoreTreatments()
        {
            var load = new AirCargoLoad { [AirTreatment.General] = 1_000, [AirTreatment.Outsize] = 30 };
            var more = new AirCargoLoad { [AirTreatment.General] = 5, [AirTreatment.Mail] = -7 };
            load.Add(more);
            Assert.AreEqual((1_005L, 0L, 1_035L), (load[AirTreatment.General], load[AirTreatment.Mail], load.TotalKg));
            AirCargoLoad back = AirCargoLoad.Read(new BinaryReader(new MemoryStream(Bytes(load.Write))));
            Assert.AreEqual((1_005L, 30L, 1_035L), (back[AirTreatment.General], back[AirTreatment.Outsize], back.TotalKg));
            byte[] later = Bytes(w =>
            {
                w.Write((byte)11);
                for (int i = 0; i < 11; i++) w.Write(1L);
            });
            back = AirCargoLoad.Read(new BinaryReader(new MemoryStream(later)));
            Assert.AreEqual((3L, 11L), (back[AirTreatment.General], back.TotalKg), "an unknown treatment's goods are general cargo, never lost");
        }

        [Test]
        public void WithoutATradePlanesFlyEmpty()
        {
            Assert.AreSame(AirFreight.None, AirFreight.Current);
            var flight = new AirFlight { PlaneId = 1, Airport = 1, Freighter = true, HoldKg = 100_000 };
            Assert.AreEqual(100_000, flight.RoomKg);
            flight.StandsFor = 24;
            Assert.AreEqual(2_400_000, flight.RoomKg);
            IAirFreight f = AirFreight.Current;
            Assert.IsTrue(f.Board(flight, true).IsEmpty && f.Waiting(1, false, AirCargoOffer.Freighter).IsEmpty);
            f.Unload(flight);
            f.Depart(flight);
            f.Lost(1);
            Assert.AreEqual(0, f.UseOf(1).KgPerDay);
        }

        [Test]
        public void ThePanelsStatusSaysWhatWorksAndWhatIsMissing()
        {
            Airport a = AirportCargoTests.Finished(out AirportPart shed);
            a.Today = 5;
            AirportPart second = AirportCargoTests.Building(a, 400f);
            AirportCargoStatus s = AirportCargo.StatusOf(a);
            Assert.AreEqual((2, 1, false), (s.Buildings.Count, s.FreighterStands, s.ShedOpened));
            Assert.AreEqual((shed.Id, CargoLack.None), (s.Buildings[0].Building.Id, s.Buildings[0].Lacks));
            Assert.AreEqual((second.Id, CargoLack.TruckDocks), (s.Buildings[1].Building.Id, s.Buildings[1].Lacks));
            Assert.AreEqual((AirCargoLimit.Floor, 0.0, AirCargoBand.Free), (s.Capacity.Limit, s.Share, s.Band));
            Assert.IsNull(AirportCargo.StatusOf(new Airport { TypeId = "airport.regional" }), "an old airport has no parts");
        }

        [Test]
        public void TheLoadingPlacesAreReportedInTheTerminalsTerms()
        {
            Airport a = AirportCargoTests.Finished(out AirportPart shed);
            AirportCargoTests.Room(a, shed, AirportPartKind.ColdRoom, 100);
            var places = new List<TerminalPlace>();
            AirportCargo.LoadingPlaces(a, places);
            CollectionAssert.AreEqual(new[] { LoadingPlaceKind.UldHall, LoadingPlaceKind.GoodsDockRoad, LoadingPlaceKind.CargoStand }, places.Select(p => p.Kind).ToArray());
            CollectionAssert.AreEqual(new[] { 18, 24, 1 }, places.Select(p => p.Positions).ToArray());
            Assert.AreEqual(PlaceFlags.Reefer, places[0].Flags);
            Assert.AreEqual((1L << 32) + shed.Id, places[0].Id);
        }

        [Test]
        public void RentAndFeesFollowTheWorkingBuildingsAndTheGoods()
        {
            Airport a = AirportCargoTests.Finished(out AirportPart shed);
            Assert.AreEqual(3_240 * 60 * 100L, AirCargoCharges.RentCentsPerYear(a));
            shed.OpensDay = 9;
            a.Today = 8;
            Assert.AreEqual(0, AirCargoCharges.RentCentsPerYear(a));
            Assert.AreEqual(2_500, AirCargoCharges.FeeCents(1_000));
        }
    }
}
