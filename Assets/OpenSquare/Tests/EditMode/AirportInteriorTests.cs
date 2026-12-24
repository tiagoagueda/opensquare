using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.People;

namespace OpenSquare.Tests
{
    /// <summary>The inside of terminals (issue #1450) and the passengers walking through them (issue #1451).</summary>
    public class AirportInteriorTests
    {
        static Airport Preset(string id, int side = 1, float heading = 90f)
        {
            AirportPreset p = AirportPresets.Find(id);
            Assert.NotNull(p, id);
            var rw = new AirportRunway(0f, 0f, heading, AirportPresets.ClampRunway(p, 0), 45f, 20f, 20f);
            return new Airport { TypeId = p.TypeId, Runway = rw, Side = side, Plan = AirportPresets.Build(p, rw, side) };
        }

        static Turnaround.Plan Turn()
        {
            var t = new Turnaround.Plan { Minutes = 50 };
            t.Steps.Add(new TurnStep(TurnTask.Deplane, 1, 9, 0));
            t.Steps.Add(new TurnStep(TurnTask.Board, 30, 48, 0));
            return t;
        }

        static readonly AircraftDesign s_Plane = new AircraftDesign { Seats = 180 };

        // ---------------------------------------------------------------- the inside

        [Test]
        public void EveryProcessorOfEveryPresetIsDrawnInsideItsHallClearOfTheOthersAndTheAisle()
        {
            foreach (AirportPreset p in AirportPresets.All)
            {
                Airport a = Preset(p.Id);
                foreach (AirportPart hall in a.Plan.Of(AirportPartKind.ProcessorHall))
                {
                    TerminalInterior inside = TerminalInterior.Of(a.Plan, hall);
                    foreach (AirportPart m in a.Plan.Parts.Where(x => AirportTerminals.IsModule(x.Kind)))
                    {
                        Assert.AreEqual(TerminalInterior.UnitsOf(m), inside.Units.Count(u => u.PartId == m.Id), p.Id + " " + m.Kind);
                    }

                    CheckClear(inside, p.Id);
                    Assert.That(inside.Scale, Is.GreaterThan(0.45f), p.Id + ": near its true size");
                }
            }
        }

        static void CheckClear(TerminalInterior inside, string id)
        {
            for (int i = 0; i < inside.Units.Count; i++)
            {
                InteriorUnit u = inside.Units[i];
                Assert.That(u.Level, Is.InRange(0, inside.Levels - 1), id);
                Assert.That(Math.Abs(u.Across) + u.Width * 0.5f, Is.LessThanOrEqualTo(inside.Width * 0.5f + 0.01f), $"{id} {u}");
                Assert.That(Math.Abs(u.Ahead) + u.Depth * 0.5f, Is.LessThanOrEqualTo(inside.Depth * 0.5f + 0.01f), $"{id} {u}");
                Assert.That(Math.Abs(u.Across) - u.Width * 0.5f, Is.GreaterThanOrEqualTo(Math.Min(TerminalInterior.AisleM * 0.5f, inside.Width * 0.1f) - 0.01f), $"{id} {u}: the aisle is clear");
                for (int j = 0; j < i; j++)
                {
                    InteriorUnit v = inside.Units[j];
                    bool apart = u.Level != v.Level || Math.Abs(u.Across - v.Across) >= (u.Width + v.Width) * 0.5f - 0.01f || Math.Abs(u.Ahead - v.Ahead) >= (u.Depth + v.Depth) * 0.5f - 0.01f;
                    Assert.IsTrue(apart, $"{id}: {u} and {v}");
                }
            }
        }

        [Test]
        public void ProcessorsStandInThePassengersOrderAndTheBeltsOnTheGround()
        {
            Airport a = Preset("international");
            TerminalInterior inside = TerminalInterior.Of(a.Plan, a.Plan.First(AirportPartKind.ProcessorHall));
            Assert.AreEqual(2, inside.Levels);
            IEnumerable<float> Order(AirportPartKind k) => inside.Units.Where(u => u.Kind == k).Select(u => (inside.Levels - u.Level) * 1000f + u.Ahead);
            Assert.That(Order(AirportPartKind.CheckIn).Max(), Is.LessThan(Order(AirportPartKind.Security).Min()));
            Assert.That(Order(AirportPartKind.Security).Max(), Is.LessThan(Order(AirportPartKind.Passport).Min()));
            Assert.IsTrue(inside.Units.Where(u => u.Kind == AirportPartKind.Reclaim).All(u => u.Level == 0));
        }

        [Test]
        public void MoreProcessorsThanTheFloorTakesAreDrawnSmaller()
        {
            Airport a = Preset("regional");
            AirportPart hall = a.Plan.First(AirportPartKind.ProcessorHall);
            a.Plan.First(AirportPartKind.CheckIn).Count = 400;
            TerminalInterior inside = TerminalInterior.Of(a.Plan, hall);
            Assert.AreEqual(400, inside.Units.Count(u => u.Kind == AirportPartKind.CheckIn));
            Assert.That(inside.Scale, Is.LessThan(1f));
            CheckClear(inside, "crowded");
            Assert.IsNull(TerminalInterior.Of(a.Plan, a.Plan.First(AirportPartKind.Runway)), "no terminal building");
        }

        [Test]
        public void TheInsideViewShowsTheFloorAskedForInPlaceOfTheBuildings()
        {
            Airport a = Preset("pier-airport");
            TerminalScene scene = TerminalScene.Of(a);
            Assert.That(TerminalBlocks.Of(scene, 0), Is.Empty);
            List<TerminalBlock> ground = TerminalBlocks.Of(scene, 1), first = TerminalBlocks.Of(scene, 2);
            Assert.IsTrue(ground.Exists(b => b.Kind == TerminalBlockKind.Reclaim));
            Assert.IsTrue(ground.All(b => b.HeightM < TerminalInterior.LevelM - 1f), "the first floor is off");
            Assert.IsFalse(first.Exists(b => b.Kind == TerminalBlockKind.Reclaim), "under the first floor");
            Assert.AreEqual(a.Plan.Count(AirportPartKind.Security) > 0 ? a.Plan.First(AirportPartKind.Security).Count : 0, first.Count(b => b.Kind == TerminalBlockKind.Security)
                + ground.Count(b => b.Kind == TerminalBlockKind.Security), "each lane on one floor or the other");
            Assert.AreEqual(a.Plan.Count(AirportPartKind.GateLounge), first.Count(b => b.Kind == TerminalBlockKind.Gate && b.HeightM > 1f));
            foreach (AirportPart p in a.Plan.Of(AirportPartKind.Pier)) Assert.IsTrue(TerminalBlocks.Replaces(p));
            Assert.IsFalse(TerminalBlocks.Replaces(a.Plan.First(AirportPartKind.Tower)));
            Assert.IsFalse(TerminalBlocks.Replaces(null));
        }

        [Test]
        public void APierWithNoOpenHallKeepsItsModelInTheInsideView()
        {
            Airport a = Preset("pier-airport");
            AirportPart pier = a.Plan.First(AirportPartKind.Pier), hall = a.Plan.First(AirportPartKind.ProcessorHall);
            Assert.IsTrue(TerminalBlocks.Replaces(a, pier));
            Assert.IsFalse(TerminalBlocks.Replaces(a, a.Plan.First(AirportPartKind.Tower)));
            hall.OpensDay = 200;
            a.Today = 100;
            a.Invalidate();
            Assert.IsNull(TerminalScene.Of(a));
            Assert.IsFalse(TerminalBlocks.Replaces(a, pier), "its hall is being built: nothing would be drawn in its place");
            a.Plan.Remove(hall.Id);
            a.Invalidate();
            Assert.IsFalse(TerminalBlocks.Replaces(a, pier), "nor with no hall");
        }

        [Test]
        public void APeopleMoversCarRunsToAndFro()
        {
            var line = new AirportPart { Kind = AirportPartKind.Connector };
            line.Points.Add((0f, 0f));
            line.Points.Add((90f, 0f));
            line.Points.Add((90f, 90f));
            Assert.IsTrue(TerminalBlocks.CarAt(line, 0, out float x, out float z, out float _));
            Assert.AreEqual(0f, x + z, 0.01f, "at its first stop");
            TerminalBlocks.CarAt(line, 30 + 15, out x, out z, out float yaw);
            Assert.AreEqual(90f, x, 0.01f);
            Assert.AreEqual(45f, z, 0.01f, "round the corner");
            Assert.AreEqual(0f, yaw, 0.01f);
            TerminalBlocks.CarAt(line, 30 + 20 + 10, out x, out z, out _);
            Assert.AreEqual(90f, z, 0.01f, "at the far stop");
            TerminalBlocks.CarAt(line, 100, out x, out z, out _);
            Assert.AreEqual(0f, x + z, 0.01f, "and back");
        }

        // ---------------------------------------------------------------- ways

        [Test]
        public void TheWaysToTheGatesAreAsLongAsTheirWalks()
        {
            foreach (string id in new[] { "international", "pier-airport", "satellite-hub", "hub-starter" })
            {
                Airport a = Preset(id, -1, 37f);
                List<GatePath> paths = AirportTerminals.Paths(a.Plan);
                List<AirportTerminals.GateWalk> walks = AirportTerminals.Walks(a.Plan);
                Assert.AreEqual(walks.Count, paths.Count, id);
                for (int i = 0; i < walks.Count; i++)
                {
                    Assert.AreEqual(walks[i].GateId, paths[i].Gate.Id);
                    Assert.AreEqual(walks[i].WalkM, paths[i].WalkM, 3.0, id + " gate " + walks[i].GateId);
                    Assert.AreEqual(walks[i].PeopleMover, paths[i].RideM > 0, id);
                }
            }
        }

        // ---------------------------------------------------------------- passengers

        [TestCase("ga-airfield")]
        [TestCase("regional")]
        [TestCase("international")]
        [TestCase("pier-airport")]
        [TestCase("satellite-hub")]
        public void PassengersWalkBetweenTheLandsideAndTheirGateWithoutAJump(string id)
        {
            Airport a = Preset(id, -1, 37f);
            TerminalScene scene = TerminalScene.Of(a);
            Assert.NotNull(scene);
            int both = 0;
            foreach (AirportPart stand in a.Plan.Stands())
            {
                List<TerminalWalker> list = TerminalWalkers.Of(scene, stand, s_Plane, Turn(), stand.Id * 7);
                Assert.That(list.Count, Is.GreaterThan(0), stand.Stand + " " + stand.Id);
                Assert.That(list.Count, Is.LessThanOrEqualTo(2 * TerminalWalkers.MaxEach));
                if (list.Any(w => w.Arriving) && list.Any(w => !w.Arriving)) both++;
                foreach (TerminalWalker w in list)
                {
                    Assert.That(w.Start, Is.GreaterThanOrEqualTo(0));
                    Assert.That(w.End, Is.LessThan(50), w.Arriving ? "out of the terminal before the plane, and with it its walks, leaves" : "aboard before the plane leaves");
                    WalkerPose was = default;
                    bool seen = false;
                    for (double m = w.Start; m < w.End; m += 0.05)
                    {
                        if (!TerminalWalkers.PoseOf(w, m, out WalkerPose p))
                        {
                            seen = false;   // riding, or in a tunnel
                            continue;
                        }

                        Assert.That(p.Speed, Is.LessThan(TerminalWalkers.WalkMps * TerminalWalkers.Hurry + 0.05));
                        if (seen) Assert.That(Math.Sqrt((p.X - was.X) * (p.X - was.X) + (p.Z - was.Z) * (p.Z - was.Z)), Is.LessThan(8.5), "no jump");
                        was = p;
                        seen = true;
                    }
                }
            }

            Assert.That(both, Is.GreaterThan(0));
        }

        [Test]
        public void SatellitePassengersRideUnseenAndOutsideOnlyThoseOutdoorsAreDrawn()
        {
            Airport a = Preset("satellite-hub");
            TerminalScene scene = TerminalScene.Of(a);
            AirportPart stand = a.Plan.Stands().First(s => s.Stand == StandKind.Contact);
            List<TerminalWalker> list = TerminalWalkers.Of(scene, stand, s_Plane, Turn(), 5);
            Assert.IsTrue(list.All(w => w.Steps.Any(s => s.Hidden)), "all of them ride");
            var all = new List<WalkerPose>();
            var outside = new List<WalkerPose>();
            for (double m = 0; m < 50; m += 0.5)
            {
                TerminalWalkers.Poses(list, m, int.MaxValue, true, all);
                TerminalWalkers.Poses(list, m, int.MaxValue, false, outside);
            }

            Assert.That(outside.Count, Is.GreaterThan(0).And.LessThan(all.Count));
            Assert.IsTrue(outside.All(p => p.Area == null && p.HeightM == 0f));
            var few = new List<WalkerPose>();
            TerminalWalkers.Poses(list, 5, 3, true, few);
            Assert.That(few.Count, Is.LessThanOrEqualTo(3));
        }

        [Test]
        public void WalksAreTheSameEveryTimeAndDifferFromFlightToFlight()
        {
            Airport a = Preset("international");
            AirportPart stand = a.Plan.Stands().First();
            string Print(int flight) => string.Join("|", TerminalWalkers.Of(TerminalScene.Of(a), stand, s_Plane, Turn(), flight).Select(w => $"{w.Seed} {w.Start:0.###} {w.End:0.###}"));
            Assert.AreEqual(Print(3), Print(3));
            Assert.AreNotEqual(Print(3), Print(4));
        }

        [Test]
        public void AnAirportWithoutAHallHasNoWalkers()
        {
            Airport a = Preset("regional");
            foreach (AirportPart h in a.Plan.Of(AirportPartKind.ProcessorHall).ToList()) a.Plan.Remove(h.Id);
            a.Invalidate();
            Assert.IsNull(TerminalScene.Of(a));
            Assert.That(TerminalWalkers.Of(null, a.Plan.Stands().First(), s_Plane, Turn(), 1), Is.Empty);
        }

        // ---------------------------------------------------------------- the airport's hotels

        static Airport WithHotel(int rooms, out AirportPart hotel)
        {
            Airport a = Preset("international");
            AirportPart hall = a.Plan.First(AirportPartKind.ProcessorHall);
            hotel = new AirportPart { Kind = AirportPartKind.Hotel, Count = rooms, HeadingDeg = hall.HeadingDeg };
            hotel.Points.Add(AirportTerminals.World(hall, 0f, -hall.SizeZ * 0.5f - 120f));
            a.Plan.Add(hotel);
            a.Invalidate();
            return a;
        }

        static List<TouristParty> InTown(Airport a, int day, uint seed = 7)
        {
            var list = new List<TouristParty>();
            AirportHotels.InTown(a, day, seed, list);
            return list;
        }

        [Test]
        public void AnAirportHotelsGuestsStayAFewNightsAndSpendTheirDaysInTown()
        {
            Assert.That(InTown(Preset("international"), 100), Is.Empty, "no hotel");
            Airport a = WithHotel(400, out AirportPart hotel);
            List<TouristParty> today = InTown(a, 100), tomorrow = InTown(a, 101);
            Assert.That(today.Count, Is.GreaterThan(10));
            Assert.AreEqual(today.Count, today.Select(p => p.PartyId).Distinct().Count());
            Assert.IsTrue(today.All(p => p.PartyId >= AirportHotels.FirstPartyId && p.Hotel.X == (int)Math.Round(hotel.At.x) && !p.Cruise));
            var ids = new HashSet<long>(tomorrow.Select(p => p.PartyId));
            Assert.IsTrue(today.All(p => p.LeavesToday != ids.Contains(p.PartyId)), "who does not leave today is there tomorrow");
            Assert.IsTrue(today.All(p => OutsideVisitors.IsHotelGuest(OutsideVisitors.GuestId(p.PartyId))));

            // The same day again is the same.
            Assert.AreEqual(string.Join(",", today.Select(p => p.PartyId)), string.Join(",", InTown(a, 100).Select(p => p.PartyId)));
            Assert.AreNotEqual(string.Join(",", today.Select(p => p.Guests)), string.Join(",", InTown(a, 100, 8).Select(p => p.Guests)));

            var plan = new TourismPlan();
            Tourism.PlanDays(100, 7, 1, today, null, null, null, 100, plan);
            Assert.AreEqual(today.Count, plan.Parties);
        }

        [Test]
        public void AFullHotelTakesNoMoreAndOneBeingBuiltNone()
        {
            Airport small = WithHotel(30, out AirportPart hotel);
            int guests = AirportHotels.GuestsTonight(small, 100, 7);
            Assert.That(guests, Is.GreaterThan(0).And.LessThan(30 * 3));
            Assert.AreEqual(30 * 85 / 150, AirportHotels.PartiesPerDay(small, hotel, 100), "its rooms, not the passengers, set it");
            hotel.OpensDay = 200;
            small.Invalidate();
            Assert.That(InTown(small, 100), Is.Empty);
            Assert.That(InTown(small, 200), Is.Not.Empty);
            var none = AerodromeRules.Current;
            double was = none.HotelGuestPermille;
            try
            {
                none.HotelGuestPermille = 0;
                Assert.That(InTown(small, 200), Is.Empty);
            }
            finally
            {
                none.HotelGuestPermille = was;
            }
        }

        // ---------------------------------------------------------------- staff and processors by name

        [Test]
        public void PostsAreListedByEmployerTheTenantsAndTheBorderAmongThem()
        {
            Airport a = WithHotel(200, out AirportPart _);
            int[] posts = AirportStaff.Posts(a);
            Assert.AreEqual(8, posts.Length);
            Assert.AreEqual(100, posts[(int)AirportEmployer.Tenant], "a post for two rooms");
            Assert.AreEqual(4 * a.Plan.Of(AirportPartKind.Passport).Sum(p => p.Count), posts[(int)AirportEmployer.Border]);
            (int city, int other) = AirportCharges.Jobs(a);
            Assert.AreEqual(city + other, posts.Sum());
            Assert.IsFalse(AirportPartCatalog.CityPays(AirportEmployer.Border, a.Plan));
            Assert.IsFalse(AirportPartCatalog.CityPays(AirportEmployer.Tenant, a.Plan));
        }

        [Test]
        public void EveryProcessorHasAConsoleWordAndIsCountedByIt()
        {
            Airport a = Preset("international");
            AirportPart hall = a.Plan.First(AirportPartKind.ProcessorHall);
            Assert.AreEqual(a.Plan.First(AirportPartKind.Security).Count, AirportStaff.CountOf(a.Plan, hall, AirportStaff.ProcessorOf("Security")));
            int wide = AirportStaff.CountOf(a.Plan, hall, AirportStaff.ProcessorOf("wide-reclaim")), narrow = AirportStaff.CountOf(a.Plan, hall, AirportStaff.ProcessorOf("reclaim"));
            Assert.AreEqual(a.Plan.Of(AirportPartKind.Reclaim).Sum(p => p.Count), wide + narrow);
            Assert.AreEqual(-1, AirportStaff.ProcessorOf("runway"));
            for (var k = AirportPartKind.CheckIn; k <= AirportPartKind.Retail; k++) Assert.IsTrue(AirportStaff.Processors.Any(p => p.kind == k), k.ToString());
        }
    }
}
