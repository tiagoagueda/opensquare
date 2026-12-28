using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Zoning;
using Unity.Mathematics;

namespace OpenSquare.Tests
{
    /// <summary>What an airport takes of the ground, its own height limits, cargo at every ready-made airport, and what opens at once (issue #1703).</summary>
    public class AirportGroundTests
    {
        GameSetup m_Setup;

        [SetUp]
        public void SetUp()
        {
            AerodromeRules.Set(null, null);
            m_Setup = GameSetup.Current;
            GameSetup.Current = new GameSetup();
        }

        [TearDown]
        public void TearDown()
        {
            AerodromeRules.Set(null, null);
            GameSetup.Current = m_Setup;
        }

        static AirportRunway Runway(int length, float heading = 90f) => new AirportRunway(0f, 0f, heading, length, 45f, 20f, 20f);

        static Airport Preset(string id, int length = 0, int side = 1, float heading = 90f)
        {
            AirportPreset p = AirportPresets.Find(id);
            AirportRunway rw = Runway(AirportPresets.ClampRunway(p, length), heading);
            return new Airport { Number = 1, TypeId = p.TypeId, Runway = rw, Side = side, Plan = AirportPresets.Build(p, rw, side) };
        }

        static bool Taken(Airport a, (float x, float z) p, GroundUse use) => a.Taken.Any(g => g.Use == use && g.Reaches(p.x, p.z, 0.05f));

        // ---------------------------------------------------------------- the ground

        [Test]
        public void AnAirportTakesItsRunwayStripTaxiwaysApronsStandsAndBuildings()
        {
            Airport a = Preset("regional");
            Assert.IsTrue(Taken(a, (0f, 0f), GroundUse.Runway));
            Assert.IsTrue(Taken(a, (0f, 100f), GroundUse.Runway), "its strip, on the side without buildings too");
            foreach (AirportPart p in a.Plan.Parts)
            {
                switch (p.Kind)
                {
                    case AirportPartKind.Taxiway: Assert.IsTrue(Taken(a, p.At, GroundUse.Taxiway)); break;
                    case AirportPartKind.Apron: Assert.IsTrue(Taken(a, p.At, GroundUse.Apron)); break;
                    case AirportPartKind.Stand: Assert.IsTrue(Taken(a, p.At, GroundUse.Stand)); break;
                    case AirportPartKind.Terminal:
                    case AirportPartKind.Tower:
                    case AirportPartKind.FireStation:
                    case AirportPartKind.Hangar: Assert.IsTrue(Taken(a, p.At, GroundUse.Building), p.Kind.ToString()); break;
                }
            }
        }

        [Test]
        public void EmptyGroundInsideTheOutlineIsFree()
        {
            Airport a = Preset("regional", 3_000);
            // Level with the terminal, at the runway's end: inside the outline, nothing on it.
            AirportPart hall = AirportTerminals.MainBuilding(a.Plan);
            (float x, float z) = (-a.Runway.LengthM * 0.5f + 20f, hall.At.z);
            Assert.IsTrue(a.WholeLayout.Area.Contains(x, z, 0f));
            Assert.IsFalse(a.Taken.Any(g => g.Reaches(x, z, 5f)));
        }

        [Test]
        public void AnOldAirportTakesWhatItsPartsWould()
        {
            var old = new Airport { Number = 1, TypeId = "airport.regional", Runway = Runway(2_500), Side = 1 };
            Assert.IsTrue(old.IsLegacy);
            // Its stands are paved to the taxiway: it has no apron of its own.
            foreach (GroundUse use in new[] { GroundUse.Runway, GroundUse.Taxiway, GroundUse.Stand, GroundUse.Building })
            {
                Assert.IsTrue(old.Taken.Any(g => g.Use == use), use.ToString());
            }
        }

        [Test]
        public void TheKerbTheAidsAndWhatLiesUndergroundTakeNone()
        {
            var kinds = new[]
            {
                AirportPartKind.Kerb, AirportPartKind.Windsock, AirportPartKind.HydrantLine, AirportPartKind.FuelPipeline, AirportPartKind.RailHub,
                AirportPartKind.Ils, AirportPartKind.ApproachLights,
            };
            foreach (AirportPreset p in AirportPresets.All)
            {
                Airport a = Preset(p.Id);
                foreach (AirportPart part in a.Plan.Parts.Where(x => kinds.Contains(x.Kind))) Assert.IsFalse(a.Taken.Any(g => g.PartId == part.Id), $"{p.Id}: {part.Kind}");
            }
        }

        [Test]
        public void APartAddedTakesItsGroundAtOnce()
        {
            Airport a = Preset("regional");
            int before = a.Taken.Count;
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.Hangar, HeadingDeg = 0f, Points = { (0f, 900f) } });
            a.Invalidate();
            Assert.That(a.Taken.Count, Is.EqualTo(before + 1));
        }

        [Test]
        public void OnlyRunwaysTaxiwaysAndBuildingsStopARoad()
        {
            var crossed = new HashSet<AirportPartKind>();
            foreach (AirportPreset p in AirportPresets.All)
            {
                Airport a = Preset(p.Id, p.DefaultRunwayM);
                if (AirportTerminals.MainBuilding(a.Plan) == null) continue;
                foreach (TakenGround g in a.Taken)
                {
                    AirportPart part = a.Plan.Find(g.PartId);
                    bool open = part != null && (part.Kind == AirportPartKind.Apron || part.Kind == AirportPartKind.Stand || part.Kind == AirportPartKind.ServiceRoad ||
                        part.Kind == AirportPartKind.DeIcingPad || part.Kind == AirportPartKind.LorryYard || (part.Kind == AirportPartKind.CarPark && AirportTerminals.Levels(part) == 1));
                    Assert.That(g.StopsRoads, Is.EqualTo(!open), $"{p.Id}: {part?.Kind.ToString() ?? "a taxiway's fillet"}");
                    if (open && !crossed.Contains(part.Kind) && AirportCargoSite.RoadOver(a, part) != null) crossed.Add(part.Kind);
                }
            }

            Assert.That(crossed, Is.SupersetOf(new[] { AirportPartKind.Apron, AirportPartKind.Stand, AirportPartKind.ServiceRoad, AirportPartKind.CarPark }), "there is room for a whole road over them");
        }

        [Test]
        public void ACarParkOfDecksAndTruckDocksAreBuildingsAndAYardIsNot()
        {
            Airport a = Preset("regional");
            bool Stops(AirportPart part)
            {
                AirportPart added = a.Plan.Add(part);
                a.Invalidate();
                return a.Taken.Single(g => g.PartId == added.Id).StopsRoads;
            }

            AirportPart Of(AirportPartKind kind, int value) => new AirportPart { Kind = kind, Value = value, Count = 200, Points = { (0f, 900f) } };
            Assert.IsFalse(Stops(Of(AirportPartKind.CarPark, 1)));
            Assert.IsTrue(Stops(Of(AirportPartKind.CarPark, 2)));
            Assert.IsTrue(Stops(Of(AirportPartKind.TruckDocks, 0)));
            Assert.IsFalse(Stops(Of(AirportPartKind.LorryYard, 0)));
            Assert.IsFalse(Stops(Of(AirportPartKind.DeIcingPad, 0)));
            Assert.IsTrue(Stops(Of(AirportPartKind.GseYard, 0)), "a depot");
        }

        // ---------------------------------------------------------------- its grounds, where nothing new grows (#1728)

        static AirportArea Plot((float x, float z) at) => new AirportArea(at.x, at.z, 0f, 1f, 8f, 15f);

        [Test]
        public void AnAirportsGroundsAreItsOutlineAndWhatStandsOutsideIt()
        {
            foreach ((string preset, int length, int side) in AirportCargoSite.Presets())
            {
                foreach (float heading in new[] { 90f, 137f })
                {
                    Airport a = Preset(preset, length, side, heading);
                    string at = $"{preset} {length} m side {side} heading {heading}";
                    a.OpensDay = 1_000;
                    foreach (AirportPart p in a.Plan.Parts) p.OpensDay = 1_000;
                    a.Today = 1;
                    AirportArea area = a.WholeLayout.Area;
                    Assert.IsTrue(a.GroundsMeet(Plot((area.CentreX, area.CentreZ))), $"{at}: from the day it is ordered");
                    foreach ((float x, float z) in area.Corners()) Assert.IsTrue(a.GroundsMeet(Plot((x, z))), $"{at}: partly inside");
                    foreach (TakenGround g in a.Taken.Where(g => g.Use == GroundUse.Building))
                    {
                        Assert.IsTrue(a.GroundsMeet(Plot(((g.Points[0].x + g.Points[2].x) * 0.5f, (g.Points[0].z + g.Points[2].z) * 0.5f))), $"{at}: {a.Plan.Find(g.PartId)?.Kind}");
                    }

                    // Across the road at its forecourt the town may grow.
                    var site = new AirportCargoSite(a);
                    ((float x, float z) from, (float x, float z) to) = site.ForecourtRoad();
                    (float x, float z) middle = ((from.x + to.x) * 0.5f, (from.z + to.z) * 0.5f);
                    float dx = middle.x - area.CentreX, dz = middle.z - area.CentreZ, out1 = dx * area.RightX + dz * area.RightZ > 0f ? 24f : -24f;
                    Assert.IsFalse(a.GroundsMeet(Plot((middle.x + area.RightX * out1, middle.z + area.RightZ * out1))), $"{at}: across the road");
                }
            }
        }

        [Test]
        public void APlotAlongTheOutlineIsBesideIt()
        {
            Airport a = Preset("regional");
            AirportArea g = a.WholeLayout.Area;
            AirportArea Beside(float gap) => new AirportArea(g.CentreX + g.ForwardX * (g.HalfLength + 10f + gap), g.CentreZ + g.ForwardZ * (g.HalfLength + 10f + gap), g.ForwardX, g.ForwardZ, 8f, 10f);
            Assert.IsFalse(a.GroundsMeet(Beside(0f)));
            Assert.IsTrue(a.GroundsMeet(Beside(-1f)));
        }

        [Test]
        public void APartAddedOutsideTheOutlineIsOfTheGroundsAtOnceAndAnOldAirportHasGroundsToo()
        {
            Airport a = Preset("regional");
            AirportArea far = Plot((0f, 3_000f));
            Assert.IsFalse(a.GroundsMeet(far));
            a.Plan.Add(new AirportPart { Kind = AirportPartKind.SurveillanceRadar, Points = { (0f, 3_000f) } });
            a.Invalidate();
            Assert.IsFalse(a.WholeLayout.Area.Contains(0f, 3_000f), "far out: it does not stretch the outline");
            Assert.IsTrue(a.GroundsMeet(far));
            Assert.IsFalse(a.GroundsMeet(Plot((0f, 2_500f))), "the ground between is not the airport's");

            var old = new Airport { Number = 1, TypeId = "airport.regional", Runway = Runway(2_500), Side = 1 };
            Assert.IsTrue(old.GroundsMeet(Plot((0f, 0f))));
            Assert.IsFalse(old.GroundsMeet(Plot((0f, 3_000f))));
        }

        [Test]
        public void TheRoadAtEveryPresetsForecourtKeepsOffWhatItTakes()
        {
            foreach ((string preset, int length, int side) in AirportCargoSite.Presets())
            {
                Airport a = Preset(preset, length, side);
                var road = new AirportCargoSite(a).ForecourtRoad();
                AssertClear(a, road, $"{preset} {length} m");
                Assert.That(TaxiNetwork.Distance(a.WholeLayout.Forecourt, road.from, road.to, out float _), Is.LessThan(80f), $"{preset} {length} m: the forecourt's road");
                foreach (AirportPart kerb in a.Plan.Of(AirportPartKind.Kerb))
                {
                    ((float x, float z) k0, (float x, float z) k1) = (kerb.Points[0], kerb.Points[kerb.Points.Count - 1]);
                    Assert.That(TaxiNetwork.Distance(((k0.x + k1.x) * 0.5f, (k0.z + k1.z) * 0.5f), road.from, road.to, out float _), Is.LessThan(80f), $"{preset} {length} m: the kerb's road");
                }
            }
        }

        [Test]
        public void EveryPresetsFuelKeepsItsDistanceToTheRoadsAtItsForecourtAndItsCargo()
        {
            int farms = 0;
            float half = RoadPresets.Get(RoadPresets.LocalStreet).HalfWidth;
            foreach (AirportPreset p in AirportPresets.All)
            {
                foreach (int length in new[] { p.MinRunwayM, p.DefaultRunwayM, p.MaxRunwayM })
                {
                    foreach (int side in new[] { 1, -1 })
                    {
                        Airport a = Preset(p.Id, length, side);
                        var place = new AirportCargoSite(a);
                        Bezier3[] roads = new[] { place.ForecourtRoad(), place.CargoRoad() }
                            .Select(r => Bezier3.Line(new float3(r.from.x, 20f, r.from.z), new float3(r.to.x, 20f, r.to.z))).ToArray();
                        foreach (AirportPart fuel in a.Plan.Parts.Where(x => x.Kind == AirportPartKind.FuelFarm || x.Kind == AirportPartKind.FuelRack))
                        {
                            (float w, float d) = AirportPartCatalog.Size(fuel);
                            float h = math.radians(fuel.HeadingDeg);
                            var site = new HazardSite
                            {
                                Kind = HazardSiteKind.Other, GroundY = 20f, Classes = HazardSources.JetFuel,
                                Footprint = new Rect2(new float2(fuel.At.x, fuel.At.z), new float2(math.sin(h), math.cos(h)), new float2(w, d) * 0.5f),
                            };
                            foreach (Bezier3 curve in roads) Assert.That(HazardZones.Road(curve, 20f, 20f, false, half, new[] { site }).IsRefused, Is.False, $"{p.Id} {length} m side {side}: {fuel.Kind}");
                            farms++;
                        }
                    }
                }
            }

            Assert.That(farms, Is.GreaterThan(0));
        }

        [Test]
        public void TheGroundWhereAnApronWouldGoIsFreeForARoadUntilItIsLaid()
        {
            foreach ((string preset, int length, int side) in AirportCargoSite.Presets())
            {
                Airport a = Preset(preset, length, side);
                var site = new AirportCargoSite(a);
                AssertClear(a, site.RoadOverApron(), $"{preset} {length} m");
                AirportPart apron = site.Apron();
                a.Plan.Add(apron);
                a.Invalidate();
                (float x, float z) = site.RoadOverApron().from;
                Assert.IsTrue(Taken(a, apron.At, GroundUse.Apron), $"{preset}: laid");
                Assert.IsTrue(Taken(a, (x, z), GroundUse.Apron), $"{preset}: up to its edge");
            }
        }

        static void AssertClear(Airport a, ((float x, float z) from, (float x, float z) to) road, string what)
        {
            for (int i = 0; i <= 200; i++)
            {
                float t = i / 200f, x = road.from.x + (road.to.x - road.from.x) * t, z = road.from.z + (road.to.z - road.from.z) * t;
                foreach (TakenGround g in a.Taken) Assert.IsFalse(g.Reaches(x, z, 11f), $"{what}: the road meets a {g.Use}, part {a.Plan.Find(g.PartId)?.Kind}");
            }
        }

        // ---------------------------------------------------------------- cargo at every ready-made airport

        [Test]
        public void EveryPresetTakesAWholeCargoAreaByTheAirportsOwnChecks()
        {
            foreach ((string preset, int length, int side) in AirportCargoSite.Presets())
            {
                foreach (float heading in new[] { 90f, 137f })
                {
                    Airport a = Preset(preset, length, side, heading);
                    string at = $"{preset} {length} m side {side} heading {heading}";
                    var site = new AirportCargoSite(a);
                    AirportPart Add(AirportPart part, string what)
                    {
                        Assert.IsNotNull(part, $"{at}: {what}");
                        Assert.IsNull(AirportPartLimits.ShapeRefusal(part), $"{at}: {what}");
                        AirportPart added = a.Plan.Add(part.Clone());
                        a.Invalidate();
                        foreach (AirportFinding f in AirportReview.Check(a.WholeLayout))
                        {
                            Assert.IsFalse(f.Level == FindingLevel.Refuse && f.PartId == added.Id, $"{at}: {what}: {f.English}");
                        }

                        Assert.IsNull(AirportCargoPlacing.FenceRefusal(a.WholeLayout, added), $"{at}: {what}");
                        Assert.IsNull(HeliportParts.OverRefusal(a.Plan, added), $"{at}: {what}");
                        return added;
                    }

                    Add(site.Apron(), "apron");
                    AirportPart shed = Add(site.Shed(), "shed");
                    Assert.That(AirportCargo.AirsideFaceM(a.Plan, shed), Is.GreaterThan(0), $"{at}: the shed's front is on the apron");
                    Add(site.Stand(AirportPresets.Find(preset).Letter), "freighter stand");
                    AirportPart docks = Add(site.Docks(shed), "truck docks");
                    AirportPart yard = Add(site.Yard(), "lorry yard");
                    Add(new AirportPart { Kind = AirportPartKind.BondedZone, Count = 300, HeadingDeg = shed.HeadingDeg, Points = { shed.At } }, "bonded zone");
                    AssertClear(a, site.CargoRoad(), $"{at}: behind the yard");
                    Assert.IsNotNull(AirportCargoSite.RoadOver(a, yard), $"{at}: a road over the yard (#1728)");
                    Assert.That(ToRoad(docks, site.CargoRoad()), Is.LessThan(80f + AirportPartCatalog.Size(docks).z * 0.5f), $"{at}: the docks' road");
                    Assert.That(ToRoad(yard, site.CargoRoad()), Is.LessThan(40f + AirportPartCatalog.Size(yard).z * 0.5f), $"{at}: the yard's road, from its edge");
                    Assert.That(AirportCargo.LacksOf(a.Plan, shed), Is.EqualTo(CargoLack.None), at);
                }
            }
        }

        static float ToRoad(AirportPart p, ((float x, float z) from, (float x, float z) to) road) => TaxiNetwork.Distance(p.At, road.from, road.to, out float _);

        // ---------------------------------------------------------------- height limits

        [Test]
        public void AnAirportsOwnSurfacesCanBeLeftOutAndNobodyElses()
        {
            var limits = new HeightLimitSet(null);
            limits.SetRunway(1, 0, AerodromeClass.International, 20f, -1500f, 0f, 1500f, 0f);
            float own = limits.LimitAt(0f, 200f);
            Assert.That(own, Is.LessThan(20f + 45f), "beside the strip");
            Assert.That(limits.LimitAt(0f, 200f, 1), Is.EqualTo(float.PositiveInfinity), "not against itself");
            Assert.That(limits.LimitAt(0f, 200f, 2), Is.EqualTo(own), "another airport is held to it");
            limits.SetRunway(2, 0, AerodromeClass.International, 20f, -1500f, 3000f, 1500f, 3000f);
            Assert.That(limits.LimitAt(0f, 200f, 1), Is.EqualTo(20f + 45f).Within(1e-3f), "the neighbour's inner horizontal surface still counts");
            Assert.That(limits.SourceAt(0f, 200f, 1), Is.EqualTo(HeightLimitSource.Airport));
            limits.AddView("castle", 0f, -500f, 30f, 0f, 1000f, 30f, 50f, 50f);
            Assert.That(limits.LimitAt(0f, 200f, 1), Is.EqualTo(30f).Within(1e-3f), "and so does a protected view");
        }

        // ---------------------------------------------------------------- open at once

        [Test]
        public void InstantConstructionOpensAtOnceAndTheRestTakesItsDays()
        {
            Assert.That(ConstructionSpeeds.OpensDay(1_000, 180, false), Is.EqualTo(1_000 + ConstructionSpeeds.Days(180, GameSetup.Current.ConstructionSpeed)));
            Assert.That(ConstructionSpeeds.OpensDay(1_000, 180, true), Is.EqualTo(long.MinValue), "the scenario editor");
            Assert.That(ConstructionSpeeds.OpensDay(long.MinValue, 180, false), Is.EqualTo(long.MinValue), "no clock yet");
            GameSetup.Current.Cheats |= Cheats.InstantConstruction;
            Assert.That(ConstructionSpeeds.OpensDay(1_000, 180, false), Is.EqualTo(long.MinValue));
        }

        [Test]
        public void TheCheatTurnedOnFinishesWhatIsUnderWay()
        {
            var airports = new AirportBook();
            airports.Advance(1_000);
            Airport a = Preset("regional");
            foreach (AirportPart p in a.Plan.Parts) p.OpensDay = 1_200;
            a.OpensDay = 1_200;
            airports.Add(a);
            Assert.IsFalse(a.IsOpenOn(1_000));
            uint revision = airports.Revision;
            airports.OpenAll();
            Assert.IsTrue(a.IsOpenOn(1_000));
            Assert.IsTrue(a.Plan.Parts.All(p => p.IsOpenOn(1_000)));
            Assert.That(airports.Revision, Is.Not.EqualTo(revision));
            revision = airports.Revision;
            airports.OpenAll();
            Assert.That(airports.Revision, Is.EqualTo(revision), "nothing left to finish");

            var heliports = new HeliportBook();
            var pad = new Heliport { OpensDay = 1_100 };
            pad.Plan.Add(new AirportPart { Kind = AirportPartKind.HeliPad, OpensDay = 1_100, Points = { (0f, 0f) } });
            heliports.Add(pad);
            heliports.OpenAll(1_000);
            Assert.That((pad.OpensDay, pad.Plan.Parts[0].OpensDay), Is.EqualTo((long.MinValue, long.MinValue)));

            var seaplanes = new SeaplaneBook();
            var water = new SeaplaneBase();
            water.Plan.Add(new AirportPart { Kind = AirportPartKind.Waterlane, OpensDay = 1_100, Points = { (0f, 0f), (1_000f, 0f) } });
            seaplanes.Add(water, out _);
            seaplanes.OpenAll(1_000);
            Assert.IsTrue(water.IsOpenOn(1_000));
        }
    }
}
