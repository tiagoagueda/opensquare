using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Modding;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Vehicle boarding data (#1382) and the vehicle data fixes of #1371: the [vehicle] keys floor_mm,
    /// door_width_mm, door_height_mm, boarding_aid, kneel_mm and door_sides and the [[vehicle_doors]] groups,
    /// read, written and defaulted by role; boarding channels by door width (X15); and every shipped passenger
    /// vehicle that boards at platforms or kerbs has sane boarding data, with the floors and step_free flags
    /// #1371 corrected. Free of Unity.
    /// </summary>
    public class VehicleBoardingTests
    {
        static AssetDefinition Parse(string role, string mode, string vehicleKeys, string extra = "", double heightMetres = 3.2, string top = "") =>
            AssetDefinition.Parse(
                $"id = \"v\"\ntype = \"vehicle\"\nmodel = \"m.glb\"\nwidth_m = 2.6\ndepth_m = 20.0\nheight_m = {heightMetres.ToString(System.Globalization.CultureInfo.InvariantCulture)}\n{top}" +
                $"[vehicle]\nmode = \"{mode}\"\nmax_speed_kmh = 80\npassengers = 100\nrole = \"{role}\"\n{vehicleKeys}{extra}");

        [Test]
        public void TheKeysReadAndRoundTrip()
        {
            AssetDefinition a = Parse("tram", "rail",
                "doors = 3\nfloor_mm = 350\ndoor_width_mm = 1300\ndoor_height_mm = 2000\nboarding_aid = [\"powered_ramp\", \"gap_filler\"]\ndoor_sides = \"right\"\n",
                "[[vehicle_doors]]\ncount = 1\nfloor_mm = 350\nwidth_mm = 1300\nheight_mm = 2000\nat_m = [4.5]\naccessible = true\n" +
                "[[vehicle_doors]]\ncount = 2\nfloor_mm = 800\nwidth_mm = 1000\nheight_mm = 1900\n");
            VehicleSpec s = a.Spec;
            Assert.That(s.FloorMm, Is.EqualTo(350));
            Assert.That(s.FloorGiven, Is.True);
            Assert.That(s.Aids, Is.EqualTo(BoardingAids.PoweredRamp | BoardingAids.GapFiller));
            Assert.That(s.DoorSides, Is.EqualTo(DoorSides.Right));
            Assert.That(s.DoorGroups.Length, Is.EqualTo(2));
            Assert.That(s.DoorGroups[0].Accessible, Is.True);
            Assert.That(s.DoorGroups[0].AtMetres, Is.EqualTo(new[] { 4.5 }));
            Assert.That(s.StepFreeFloorMm, Is.EqualTo(350), "a step-free rider boards at the accessible door");
            Assert.That(s.BoardingChannels, Is.EqualTo(1 * 2 + 2 * 1), "1.3 m: two channels; 1.0 m: one (X15)");

            AssetDefinition back = AssetDefinition.Parse(a.ToToml());
            Assert.That(back.ToToml(), Is.EqualTo(a.ToToml()));
            Assert.That(back.Spec.DoorGroups.Sum(g => g.Count), Is.EqualTo(3));
            Assert.That(back.Spec.Aids, Is.EqualTo(s.Aids));
        }

        [Test]
        public void DoorGroupsGiveTheFloorWidthAndCountWhenTheFileDoesNot()
        {
            AssetDefinition a = Parse("train", "rail", string.Empty,
                "[[vehicle_doors]]\ncount = 2\nfloor_mm = 1000\nwidth_mm = 1950\nheight_mm = 2000\n[[vehicle_doors]]\ncount = 1\nfloor_mm = 970\nwidth_mm = 1300\nheight_mm = 2000\n");
            Assert.That(a.Spec.Doors, Is.EqualTo(3));
            Assert.That(a.Spec.FloorMm, Is.EqualTo(970), "no accessible door: the lowest");
            Assert.That(a.Spec.DoorWidthMm, Is.EqualTo(1950));
            Assert.That(a.Spec.BoardingChannels, Is.EqualTo(2 * 3 + 1 * 2));
        }

        [Test]
        public void ChannelsFollowDoorWidth()
        {
            // X15: max(1, floor(width / 650 mm)).
            Assert.That(VehicleSpec.ChannelsOf(0), Is.EqualTo(1));
            Assert.That(VehicleSpec.ChannelsOf(650), Is.EqualTo(1));
            Assert.That(VehicleSpec.ChannelsOf(900), Is.EqualTo(1));
            Assert.That(VehicleSpec.ChannelsOf(1300), Is.EqualTo(2));
            Assert.That(VehicleSpec.ChannelsOf(1900), Is.EqualTo(2));
            Assert.That(VehicleSpec.ChannelsOf(1950), Is.EqualTo(3));
            Assert.That(Parse("bus", "road", "doors = 3\ndoor_width_mm = 1250\n").Spec.BoardingChannels, Is.EqualTo(3 * 1));
        }

        [Test]
        public void AFileWithoutThemGetsItsRolesDefaults()
        {
            // V4: bus and trolleybus 330, tram 350, metro 1,100, train 1,150, double-deck 600, high-speed 1,250 mm.
            VehicleSpec bus = Parse("bus", "road", string.Empty).Spec;
            Assert.That(bus.FloorMm, Is.EqualTo(330));
            Assert.That(bus.FloorGiven, Is.False);
            Assert.That(bus.Aids, Is.EqualTo(BoardingAids.Ramp), "a low-floor bus kneels and puts out a ramp");
            Assert.That(bus.KneelMm, Is.GreaterThan(0));
            Assert.That(bus.DoorSides, Is.EqualTo(DoorSides.Right), "a bus's doors are on its kerb side");
            Assert.That(Parse("bus", "road", string.Empty, top: "traffic_side = \"left\"\n").Spec.DoorSides, Is.EqualTo(DoorSides.Left));
            Assert.That(Parse("trolleybus", "road", string.Empty).Spec.FloorMm, Is.EqualTo(330));
            Assert.That(Parse("coach", "road", string.Empty).Spec.FloorMm, Is.EqualTo(370));
            Assert.That(Parse("tram", "rail", string.Empty).Spec.FloorMm, Is.EqualTo(350));
            Assert.That(Parse("metro", "rail", string.Empty).Spec.FloorMm, Is.EqualTo(1100));
            VehicleSpec train = Parse("train", "rail", string.Empty).Spec;
            Assert.That(train.FloorMm, Is.EqualTo(1150));
            Assert.That(train.DoorSides, Is.EqualTo(DoorSides.Both));
            Assert.That(Parse("train", "rail", "line_kind = \"high_speed\"\n").Spec.FloorMm, Is.EqualTo(1250));
            Assert.That(Parse("train", "rail", string.Empty, heightMetres: 4.6).Spec.FloorMm, Is.EqualTo(600), "a double-deck car");
            Assert.That(Parse("car", "road", string.Empty).Spec.FloorMm, Is.Zero, "a car boards at no platform");
            Assert.That(Parse("ship", "water", string.Empty).Spec.BoardsAtPlatforms, Is.False);
            Assert.That(VehicleSpec.Defaults("bus", VehicleMode.Road, 0, 10, 12).FloorMm, Is.Zero, "no passengers, no floor");
        }

        [Test]
        public void StepFreeIsTheFilesFlagElseFollowsAKerbOrTramStopFloor()
        {
            // V2: the file's flag stays the truth while stops do not compare heights yet (#1391, #1393).
            Assert.That(Parse("tram", "rail", "floor_mm = 870\nstep_free = true\n").Spec.StepFree, Is.True);
            Assert.That(Parse("tram", "rail", "floor_mm = 870\nstep_free = true\n").Spec.StepFreeGiven, Is.True);
            // A file with a floor and no flag (a mod): a high-floor tram has steps, a low-floor bus with a ramp none.
            Assert.That(Parse("tram", "rail", "floor_mm = 870\n").Spec.StepFree, Is.False);
            Assert.That(Parse("tram", "rail", "floor_mm = 350\n").Spec.StepFree, Is.True);
            Assert.That(Parse("bus", "road", "floor_mm = 320\nkneel_mm = 70\n").Spec.StepFree, Is.True);
            Assert.That(Parse("bus", "road", "floor_mm = 320\nboarding_aid = \"none\"\n").Spec.StepFree, Is.False, "no ramp onto a kerb");
            Assert.That(Parse("bus", "road", "floor_mm = 900\nboarding_aid = \"lift\"\n").Spec.StepFree, Is.True, "a high-floor bus with a lift");
        }

        [Test]
        public void BadValuesAreRefusedAndOddOnesWarned()
        {
            Assert.Throws<ModException>(() => Parse("bus", "road", "boarding_aid = \"stairs\"\n"));
            Assert.Throws<ModException>(() => Parse("bus", "road", "door_sides = \"top\"\n"));
            Assert.Throws<ModException>(() => Parse("bus", "road", "floor_mm = -5\n"));
            Assert.Throws<ModException>(() => Parse("tram", "rail", string.Empty, "[[vehicle_doors]]\ncount = 0\n"));

            IEnumerable<string> Warnings(AssetDefinition a) => AssetChecks.Run(a, null).Where(c => c.Code == "vehicle-boarding").Select(c => c.Message);
            Assert.That(Warnings(Parse("bus", "road", "doors = 3\nboarding_s = 2.0\n")), Is.Empty, "the defaults pass");
            Assert.That(Warnings(Parse("bus", "road", "doors = 3\nboarding_s = 2.0\nfloor_mm = 600\n")), Is.Not.Empty, "between low and high floor");
            Assert.That(Warnings(Parse("tram", "rail", "doors = 3\nboarding_s = 2.0\ndoor_width_mm = 500\n")), Is.Not.Empty, "too narrow");
            Assert.That(Warnings(Parse("tram", "rail", "doors = 3\nboarding_s = 2.0\nfloor_mm = 870\nstep_free = true\n")), Is.Not.Empty, "steps, but step_free");
            Assert.That(Warnings(Parse("tram", "rail", "doors = 2\nboarding_s = 2.0\n", "[[vehicle_doors]]\ncount = 3\n")), Is.Not.Empty, "groups and doors disagree");
        }

        [Test]
        public void AMinibusOrVanMayHaveALowerDoorThanABus()
        {
            // #1548: shared-route vans open about 1,150 (an angkot) to 1,580 (an Urvan); buses and every rail vehicle keep 1,650.
            AssetDefinition Road(int passengers, int doorHeight) => AssetDefinition.Parse(
                "id = \"v\"\ntype = \"vehicle\"\nmodel = \"m.glb\"\nwidth_m = 2.0\ndepth_m = 5.5\nheight_m = 2.4\n" +
                $"[vehicle]\nmode = \"road\"\nmax_speed_kmh = 100\npassengers = {passengers}\nrole = \"bus\"\n" +
                $"doors = 1\nboarding_s = 3.0\nfloor_mm = 400\ndoor_width_mm = 1000\ndoor_height_mm = {doorHeight}\n");
            IEnumerable<string> Warnings(AssetDefinition a) => AssetChecks.Run(a, null).Where(c => c.Code == "vehicle-boarding").Select(c => c.Message);
            Assert.That(AssetChecks.MinDoorHeightMmFor(Road(15, 1580)), Is.EqualTo(AssetChecks.MinVanDoorHeightMm));
            Assert.That(Warnings(Road(15, 1580)), Is.Empty, "a 15-seat van's 1,580 door");
            Assert.That(Warnings(Road(22, 1300)), Is.Empty, "a 22-place minibus's 1,300 door");
            Assert.That(Warnings(Road(14, 1150)), Is.Empty, "an angkot's 1,150 door");
            Assert.That(Warnings(Road(15, 1100)), Is.Empty, "the lowest allowed");
            Assert.That(Warnings(Road(15, 1090)), Is.Not.Empty, "lower than any van");
            Assert.That(Warnings(Road(23, 1580)), Is.Not.Empty, "a bus keeps 1,650");
            Assert.That(AssetChecks.MinDoorHeightMmFor(Parse("tram", "rail", string.Empty)), Is.EqualTo(AssetChecks.MinDoorHeightMm));
        }

        [Test]
        public void ATramsFloorMayBeAsHighAsAnInterurbans()
        {
            // #1548: heavy interurbans have floors of about 1,200 mm over their steps; 1,300 is the most.
            IEnumerable<string> Warnings(int floor) => AssetChecks.Run(Parse("tram", "rail", $"doors = 2\nboarding_s = 2.0\nstep_free = false\nfloor_mm = {floor}\n"), null)
                .Where(c => c.Code == "vehicle-boarding").Select(c => c.Message);
            Assert.That(Warnings(1200), Is.Empty, "an interurban");
            Assert.That(Warnings(1300), Is.Empty, "the highest allowed");
            Assert.That(Warnings(1310), Is.Not.Empty, "higher than any tram");
        }

        // ---- The shipped vehicles ----

        static string PackagesFolder()
        {
            foreach (string start in new[] { TestContext.CurrentContext.TestDirectory, Directory.GetCurrentDirectory() })
            {
                for (string d = Path.GetFullPath(start); d != null; d = Path.GetDirectoryName(d))
                {
                    string candidate = Path.Combine(d, "Assets", "StreamingAssets", "Packages");
                    if (Directory.Exists(Path.Combine(candidate, "core.europe-vehicles"))) return candidate;
                }
            }

            Assert.Fail("core.europe-vehicles not found");
            return null;
        }

        static readonly string[] PlatformRoles = { "bus", "trolleybus", "coach", "tram", "metro", "train" };

        static Dictionary<string, AssetDefinition> s_Shipped;

        /// <summary>Every vehicle of the vehicle packs, by id; the region packs' are <see cref="RegionPacks"/>.</summary>
        static Dictionary<string, AssetDefinition> Shipped() =>
            s_Shipped ??= VehiclesOf(name => name == "core.europe-vehicles" || name.StartsWith("core.vehicles-"));

        /// <summary>Every vehicle of the region packs (core.region-*), by id.</summary>
        static Dictionary<string, AssetDefinition> RegionPacks() => VehiclesOf(name => name.StartsWith("core.region-"));

        static Dictionary<string, AssetDefinition> VehiclesOf(System.Func<string, bool> packages)
        {
            var all = new Dictionary<string, AssetDefinition>();
            foreach (string folder in Directory.GetDirectories(PackagesFolder()).Where(f => packages(Path.GetFileName(f))))
            {
                using ModPackage package = ModPackage.Open(folder);
                var errors = new List<string>();
                foreach (AssetDefinition a in AssetDefinition.ReadAll(package, errors).Where(a => a.Type == BuildingType.Vehicle)) all[a.Id] = a;
                Assert.That(errors, Is.Empty, string.Join("\n", errors));
            }

            return all;
        }

        [Test]
        public void EveryShippedPassengerVehicleHasSaneBoardingData()
        {
            List<AssetDefinition> boarding = Shipped().Values
                .Where(a => a.Passengers > 0 && PlatformRoles.Contains(a.Role) && a.Spec.CarriesVehicles.Length == 0).ToList();
            Assert.That(boarding.Count, Is.GreaterThanOrEqualTo(199), "the research counted 201 such vehicles, car-shuttle wagons among them");
            foreach (AssetDefinition a in boarding)
            {
                VehicleSpec s = a.Spec;
                Assert.That(s.FloorGiven, Is.True, $"{a.Id}: floor_mm in its file (#1382)");
                (int low, int high) = AssetChecks.FloorRangeMm(a);
                Assert.That(s.FloorMm, Is.InRange(low, high), a.Id);
                if (a.Mode == VehicleMode.Road)
                {
                    Assert.That(s.FloorMm, Is.LessThanOrEqualTo(AssetChecks.MaxLowFloorBusMm), $"{a.Id}: a low-floor bus or a coach's first step");
                }

                Assert.That(s.DoorWidthMm, Is.GreaterThanOrEqualTo(AssetChecks.MinDoorWidthMm), a.Id);
                Assert.That(s.DoorHeightMm, Is.GreaterThanOrEqualTo(AssetChecks.MinDoorHeightMmFor(a)), a.Id);
                Assert.That(s.BoardingChannels, Is.GreaterThanOrEqualTo(s.Doors), a.Id);
                if (s.DoorGroups.Length > 0)
                {
                    Assert.That(s.DoorGroups.Sum(g => g.Count), Is.EqualTo(s.Doors), $"{a.Id}: its door groups are its doors");
                }

                if (s.StepFree)
                {
                    Assert.That(AssetChecks.StepFreeFloorFits(a), Is.True, $"{a.Id}: step_free, but a {s.StepFreeFloorMm} mm floor at a kerb or tram stop");
                }

                Assert.That(AssetChecks.Run(a, null).Where(c => c.Code == "vehicle-boarding").Select(c => c.Message), Is.Empty, a.Id);
            }

            // Low-floor buses kneel and put out a ramp; coaches are step-free only with a lift.
            foreach (AssetDefinition a in boarding.Where(a => a.Role == "bus" || a.Role == "trolleybus"))
            {
                Assert.That(a.Spec.Aids & (BoardingAids.Ramp | BoardingAids.PoweredRamp), Is.Not.EqualTo(BoardingAids.None), a.Id);
            }

            Assert.That(boarding.Where(a => a.Role == "coach").All(a => a.Spec.Aids.HasFlag(BoardingAids.Lift) && !a.Spec.StepFree), Is.True);
            // Doors on one side only: Toronto's and Hong Kong's single-ended trams, and buses on their kerb side.
            Assert.That(Shipped()["ca-toronto-streetcar"].Spec.DoorSides, Is.EqualTo(DoorSides.Right));
            Assert.That(Shipped()["hk-double-deck-tram"].Spec.DoorSides, Is.EqualTo(DoorSides.Left));
            Assert.That(Shipped()["city-bus"].Spec.DoorSides, Is.EqualTo(DoorSides.Right));
            Assert.That(Shipped()["city-bus-lh"].Spec.DoorSides, Is.EqualTo(DoorSides.Left));
        }

        [Test]
        public void EveryRegionPackPassengerVehicleHasSaneBoardingData()
        {
            // #1548: the region packs also have high-floor buses, BRT buses and coaches without a lift, so what holds
            // for them is the data itself and the asset checks, not the vehicle packs' rules on ramps and lifts.
            List<AssetDefinition> boarding = RegionPacks().Values
                .Where(a => a.Passengers > 0 && PlatformRoles.Contains(a.Role) && a.Spec.CarriesVehicles.Length == 0).ToList();
            Assert.That(boarding.Select(a => a.Id), Has.Member("na-transit-bus"));
            Assert.That(boarding.Where(a => !a.Spec.FloorGiven).Select(a => a.Id), Is.Empty, "floor_mm in their files (#1382)");
            List<string> warnings = boarding
                .SelectMany(a => AssetChecks.Run(a, null).Where(c => c.Code == "vehicle-boarding").Select(c => $"{a.Id}: {c.Message}")).ToList();
            Assert.That(warnings, Is.Empty, string.Join("\n", warnings));
        }

        [Test]
        public void TheFloorsAndFlagsThe1371ResearchFoundWrongAreFixed()
        {
            Dictionary<string, AssetDefinition> v = Shipped();
            // step_free (#1371): high-floor cars with steps are not; cars level at their platforms are.
            foreach (string id in new[] { "pt-lisbon-two-axle-tram", "us-light-rail", "es-commuter-emu" })
            {
                Assert.That(v[id].Spec.StepFree, Is.False, id);
            }

            foreach (string id in new[] { "ch-intercity-double-deck", "us-commuter-emu", "jp-commuter-emu", "es-variable-gauge-car", "es-variable-gauge-end" })
            {
                Assert.That(v[id].Spec.StepFree, Is.True, id);
            }

            // Door floors at the research's figures (mm).
            var floors = new Dictionary<string, int>
            {
                ["uk-tube-car"] = 735, ["pt-light-metro"] = 350, ["fr-regional-bimode"] = 600, ["it-regional-emu"] = 600,
                ["jp-shinkansen-car"] = 1300, ["jp-shinkansen-end"] = 1300, ["cn-high-speed-car"] = 1250, ["cn-high-speed-end"] = 1250,
                ["es-variable-gauge-car"] = 760, ["es-variable-gauge-end"] = 760, ["us-light-rail"] = 991, ["pt-lisbon-two-axle-tram"] = 870,
                ["ch-intercity-double-deck"] = 550, ["us-commuter-emu"] = 1295, ["jp-commuter-emu"] = 1130, ["city-bus"] = 320,
            };
            foreach (KeyValuePair<string, int> f in floors)
            {
                Assert.That(v[f.Key].Spec.FloorMm, Is.EqualTo(f.Value), f.Key);
            }

            // A partly low-floor tram boards step-free at its low middle door; the RER NG's first door is narrower.
            Assert.That(v["pt-lisbon-articulated-tram"].Spec.StepFreeFloorMm, Is.EqualTo(350));
            Assert.That(v["fr-rer-ng-6"].Spec.DoorGroups.Select(g => g.WidthMm), Is.EquivalentTo(new[] { 1300, 1950 }));
        }

        [Test]
        public void DoorCountsAreTheRealDoorwaysASide()
        {
            // #1371 with the dwell fix (#1368, X16): doors counts doorways a side, as the research found them.
            Dictionary<string, AssetDefinition> v = Shipped();
            var doors = new Dictionary<string, int>
            {
                ["jp-shinkansen-car"] = 2, ["es-commuter-emu"] = 2, ["pt-riverside-emu"] = 3, ["jp-regional-dmu"] = 3,
                ["it-metro-car"] = 4, ["cn-metro-car"] = 5, ["uk-tram"] = 4, ["coach"] = 2, ["fr-articulated-bus"] = 4,
                ["uk-tube-car"] = 3, ["translohr-ste3"] = 3, ["translohr-ste4"] = 4, ["translohr-ste5"] = 5, ["translohr-ste6"] = 6,
            };
            foreach (KeyValuePair<string, int> d in doors)
            {
                Assert.That(v[d.Key].Spec.Doors, Is.EqualTo(d.Value), d.Key);
            }

            // The tube car's two double doors pass two people each, its single-leaf door one.
            Assert.That(v["uk-tube-car"].Spec.BoardingChannels, Is.EqualTo(2 * 2 + 1));
        }

        [Test]
        public void TheTubeCarsModelsHaveTheLeavesOfTheirDoors()
        {
            // #1518: a doorway one person wide has one leaf, a wider one two, on both sides of the car.
            foreach ((string pack, string id, int singles, int doubles) in new[]
            {
                ("vehicles-united-kingdom", "uk-tube-car", 1, 2), ("vehicles-future", "fu-vacuum-tube-pod", 1, 0),
                ("vehicles-future", "fu-vacuum-train-end", 1, 0), ("vehicles-future", "fu-vacuum-train-car", 2, 0),
            })
            {
                string path = System.IO.Path.Combine(PackagesFolder(), "core." + pack, "assets", id, "model.glb");
                int leaves = GltfInfo.Read(System.IO.File.ReadAllBytes(path)).NodeNames.Count(n => n.StartsWith("door+z", System.StringComparison.Ordinal) || n.StartsWith("door-z", System.StringComparison.Ordinal));
                Assert.That(leaves, Is.EqualTo(2 * (singles + 2 * doubles)), id);
                Assert.That(Shipped()[id].Spec.Doors, Is.EqualTo(singles + doubles), id + ": as its data counts them");
                Assert.That(Shipped()[id].Spec.BoardingChannels, Is.EqualTo(singles + 2 * doubles), id + ": and as people board");
            }
        }
    }
}
