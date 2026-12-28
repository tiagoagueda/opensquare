using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Assets
{
    public enum CheckSeverity
    {
        /// <summary>Worth knowing; nothing to fix.</summary>
        Info,
        /// <summary>Probably wrong; the asset can still be packed.</summary>
        Warning,
        /// <summary>The game would refuse or misplace the asset; packing is blocked.</summary>
        Error,
    }

    public readonly struct CheckResult
    {
        public readonly CheckSeverity Severity;
        /// <summary>Stable code, for tests and for the editor to point at a field.</summary>
        public readonly string Code;
        public readonly string Message;

        public CheckResult(CheckSeverity severity, string code, string message)
        {
            Severity = severity;
            Code = code;
            Message = message;
        }

        public override string ToString() => $"{Severity} {Code}: {Message}";
    }

    /// <summary>
    /// The checks an asset must pass before it is packed: true 1:1 size
    /// (the model's units, its declared size against the measured one, storey
    /// heights, standing on the ground), metadata that fits its type, and an
    /// underground footprint usable for clash checks. The game can run the
    /// same checks when it loads a package.
    /// </summary>
    public static class AssetChecks
    {
        /// <summary>Declared and measured sizes may differ by this much (centimetre rounding and exporter noise).</summary>
        public const double SizeTolerance = 0.05;
        public const double MinStoreyMetres = 2.4;
        public const double MaxStoreyMetres = 6.0;
        /// <summary>Taller than any real building today, with room to spare.</summary>
        public const double MaxPlausibleMetres = 1200;

        /// <summary>Landmarks can be long structures (a suspension bridge, a dam, a breakwater): this long at most.</summary>
        public const double MaxLandmarkMetres = 5000;

        /// <summary>The largest believable size of an asset of this type, in its largest dimension.</summary>
        public static double MaxSize(BuildingType type) => type == BuildingType.Landmark ? MaxLandmarkMetres : MaxPlausibleMetres;
        /// <summary>The smallest believable building, in its largest dimension.</summary>
        public const double MinBuildingMetres = 2.0;
        /// <summary>The smallest believable prop (a bollard, a bin), in its largest dimension.</summary>
        public const double MinPropMetres = 0.3;
        /// <summary>Props sit on a footing or a root ball rather than foundations.</summary>
        public const double MinPropFootingMetres = 0.3;
        public const double MinResidentialAreaPerHousehold = 20;
        public const double MinAreaPerJob = 5;
        public const long ManyTriangles = 500_000;

        // ---- Boarding data (#1382; research on #1346, comment 36433) ----
        /// <summary>The narrowest passenger door, mm: EU 2001/85/EC's single door.</summary>
        public const int MinDoorWidthMm = 650;
        /// <summary>The lowest passenger door, mm: EU 2001/85/EC's Class II and III coaches (1,800 for city buses).</summary>
        public const int MinDoorHeightMm = 1650;
        /// <summary>The lowest door of a minibus or van on the road, mm (#1548): the vans that run shared routes (a HiAce,
        /// an Urvan) open 1,300 to 1,580, the smallest (an angkot) about 1,150; UN R107's Class A and B buses carry at most 22 passengers.</summary>
        public const int MinVanDoorHeightMm = 1100, MaxVanPassengers = 22;

        /// <summary>The lowest door a vehicle may have, mm: <see cref="MinVanDoorHeightMm"/> for a road vehicle of at most
        /// <see cref="MaxVanPassengers"/> passengers, else <see cref="MinDoorHeightMm"/> (#1548).</summary>
        public static int MinDoorHeightMmFor(AssetDefinition asset) =>
            asset.Mode == VehicleMode.Road && asset.Passengers <= MaxVanPassengers ? MinVanDoorHeightMm : MinDoorHeightMm;
        /// <summary>A low-floor bus's floor at most, mm, and a high-floor one's (BRT, coaches) at least: nothing is built between.</summary>
        public const int MaxLowFloorBusMm = 450, MinHighFloorBusMm = 850;

        /// <summary>The door floors vehicles of its kind have, mm: road 200 to 1,400, tram 200 to 1,300 (interurbans, #1548), other rail 200 to 1,800 (maglevs over their guideway).</summary>
        public static (int low, int high) FloorRangeMm(AssetDefinition asset) =>
            asset.Mode == VehicleMode.Road ? (200, 1400) : asset.Role == "tram" ? (200, 1300) : (200, 1800);

        /// <summary>
        /// Whether a vehicle that says step_free can be, by its floor (#1382): at a kerb or a tram stop (road vehicles
        /// and trams) a floor over <see cref="VehicleSpec.LowFloorMm"/> less kneeling needs steps unless it carries a
        /// ramp or a lift. Trains and metros are judged at their platforms, by the stops' own heights.
        /// </summary>
        public static bool StepFreeFloorFits(AssetDefinition asset)
        {
            VehicleSpec s = asset.Spec;
            if (asset.Mode != VehicleMode.Road && asset.Role != "tram") return true;
            if (s.StepFreeFloorMm - s.KneelMm <= VehicleSpec.LowFloorMm) return true;
            return (s.Aids & (BoardingAids.Ramp | BoardingAids.PoweredRamp | BoardingAids.Lift)) != 0;
        }
        /// <summary>A car needs about 12.5 m² of bay and as much again of aisle; less than this per space cannot be driven.</summary>
        public const double MinAreaPerParkingSpace = 20;
        /// <summary>A 12 m bus in a 3.5 m lane, with room to pull out.</summary>
        public const double MinAreaPerBusBay = 45;

        /// <summary>Floor a tram depot gives each tram at least: a 30 m tram on its road at 4.5 m spacing, m².</summary>
        public const double MinAreaPerTramBay = 135;

        public static bool HasErrors(IEnumerable<CheckResult> results) => results.Any(r => r.Severity == CheckSeverity.Error);

        /// <summary>
        /// Runs every check. <paramref name="model"/> may be null when the model
        /// could not be read; <paramref name="missingFiles"/> lists files the
        /// model needs that are not next to it.
        /// </summary>
        public static List<CheckResult> Run(AssetDefinition asset, GltfInfo model, IEnumerable<string> missingFiles = null)
        {
            var r = new List<CheckResult>();
            void Add(CheckSeverity s, string code, string message) => r.Add(new CheckResult(s, code, message));

            // Identity and metadata.
            if (!AssetDefinition.IsValidId(asset.Id))
            {
                // TRANSLATORS: An asset check message in the asset checks. Short text: keep the translation short too
                Add(CheckSeverity.Error, "id", T("The asset id must be lower-case letters, digits, '-' or '_', such as \"corner-house\"."));
            }

            if (string.IsNullOrWhiteSpace(asset.Name))
            {
                // TRANSLATORS: An asset check message in the asset checks. Short text: keep the translation short too
                Add(CheckSeverity.Warning, "name", T("The asset has no name; players will see its id."));
            }

            // A unit in the name that the game cannot convert shows as written (issue #776).
            foreach (string unit in NameUnits.Unreadable(asset.Name))
            {
                // TRANSLATORS: "name_units": An asset check message in the asset checks. Short text: keep the translation short too | "The name writes "{0}", a unit ": An asset check message in the asset checks. {0} is a value
                Add(CheckSeverity.Warning, "name_units", T("The name writes \"{0}\", a unit the game cannot read: it shows as written, in every unit system.", unit));
            }

            foreach (string z in asset.Zones.Where(z => !AssetDefinition.ZoneGroups.Contains(z)))
            {
                // TRANSLATORS: "zones": An asset check message in the asset checks. Short text: keep the translation short too | "'{0}' is not a zone the game k": An asset check message in the asset checks. {0} is a value
                Add(CheckSeverity.Error, "zones", T("'{0}' is not a zone the game knows.", z));
            }

            if (AssetDefinition.IsGrowable(asset.Type) && asset.Zones.Count == 0)
            {
                // TRANSLATORS: An asset check message in the asset checks. Short text: keep the translation short too
                Add(CheckSeverity.Error, "zones", T("This type of building grows on zoned land: pick at least one zone it fits."));
            }

            if (asset.Storeys < 1)
            {
                // TRANSLATORS: An asset check message in the asset checks. Short text: keep the translation short too
                Add(CheckSeverity.Error, "storeys", T("A building has at least one storey."));
            }

            if (asset.Households < 0 || asset.Jobs < 0 || asset.Visitors < 0)
            {
                // TRANSLATORS: An asset check message in the asset checks. Short text: keep the translation short too
                Add(CheckSeverity.Error, "capacity", T("Capacity cannot be negative."));
            }

            CheckCapacity(asset, Add);
            CheckVehicle(asset, Add);
            CheckTransport(asset, Add);
            CheckLandmark(asset, Add);
            CheckDates(asset, Add);
            CheckAnimation(asset, model, Add);
            CheckSeason(asset, Add);
            CheckRegionLook(asset, Add);
            CheckSections(asset, model, Add);

            // The model itself.
            if (model == null)
            {
                // TRANSLATORS: An asset check message in the asset checks. Short text: keep the translation short too
                Add(CheckSeverity.Error, "model", T("The model could not be read."));
                if (asset.Type != BuildingType.Vehicle) CheckUnderground(asset, Bounds3.Empty, Add);
                return r;
            }

            foreach (string problem in model.Problems)
            {
                // TRANSLATORS: An asset check message in the asset checks. Short text: keep the translation short too
                Add(CheckSeverity.Warning, "model", problem);
            }

            if (model.MeshCount == 0)
            {
                // TRANSLATORS: An asset check message in the asset checks. Short text: keep the translation short too
                Add(CheckSeverity.Error, "model", T("The model has no meshes in its scene."));
            }

            foreach (string ext in model.RequiredExtensions.Where(e => !GltfInfo.SupportedExtensions.Contains(e)))
            {
                // TRANSLATORS: "extension": An asset check message in the asset checks. Short text: keep the translation short too | "The model needs the glTF exten": An asset check message in the asset checks. {0} is a value
                Add(CheckSeverity.Error, "extension", T("The model needs the glTF extension {0}, which the game cannot load. Export it without compression.", ext));
            }

            foreach (string file in missingFiles ?? Enumerable.Empty<string>())
            {
                // TRANSLATORS: "files": An asset check message in the asset checks. Short text: keep the translation short too | "The model needs '{0}', which i": An asset check message in the asset checks. {0} is a value
                Add(CheckSeverity.Error, "files", T("The model needs '{0}', which is not next to it. Export as .glb to keep everything in one file.", file));
            }

            if (model.Triangles > ManyTriangles)
            {
                // TRANSLATORS: "triangles": An asset check message in the asset checks. Short text: keep the translation short too | "{0} triangles is a lot for one": An asset check message in the asset checks. {0} is a value
                Add(CheckSeverity.Warning, "triangles", T("{0} triangles is a lot for one building; cities hold thousands of them.", DisplayUnits.Number(model.Triangles)));
            }

            Bounds3 measured = model.Bounds.Scaled(AssetDefinition.UnitsToMetres(asset.Units));
            if (measured.IsEmpty)
            {
                if (asset.Type != BuildingType.Vehicle) CheckUnderground(asset, measured, Add);
                return r;
            }

            CheckUnits(asset, measured, Add);
            CheckSize(asset, measured, Add);
            CheckPlacement(measured, asset.Structure != null && asset.Structure.SeaDatum, Add);
            if (asset.Type == BuildingType.Vehicle)
            {
                // Vehicles have no storeys and nothing underground; a hull below the waterline is fine.
                return r;
            }

            CheckStoreys(asset, Add);
            CheckUnderground(asset, measured, Add);
            return r;
        }

        /// <summary>A seasonal look (season, variant_of) names both a season the game knows and another asset.</summary>
        static void CheckSeason(AssetDefinition asset, Action<CheckSeverity, string, string> add)
        {
            bool season = !string.IsNullOrEmpty(asset.Season), of = !string.IsNullOrEmpty(asset.VariantOf);
            if (season && !SeasonalLooks.TryParse(asset.Season, out _))
            {
                // TRANSLATORS: "'{0}' is not a season the game": An asset check message in the asset checks. {0} is a value
                add(CheckSeverity.Warning, "season", T("'{0}' is not a season the game knows (spring, summer, autumn, winter); this look will not be shown.", asset.Season));
            }

            if (season && !of)
            {
                add(CheckSeverity.Warning, "season", T("A seasonal look also needs variant_of: the asset it is a look of."));
            }
            else if (of && !season)
            {
                add(CheckSeverity.Warning, "season", T("variant_of needs a season: the time of year this look is for."));
            }

            if (of && asset.VariantOf == asset.Id)
            {
                add(CheckSeverity.Error, "season", T("An asset cannot be a seasonal look of itself."));
            }
        }

        /// <summary>A region look (look_of, #962) is of another asset, and nothing that only an asset of its own can be.</summary>
        static void CheckRegionLook(AssetDefinition asset, Action<CheckSeverity, string, string> add)
        {
            if (string.IsNullOrEmpty(asset.LookOf)) return;
            if (asset.LookOf == asset.Id)
            {
                add(CheckSeverity.Error, "look", T("An asset cannot be a region look of itself."));
            }

            if (asset.Location != null || asset.Unique)
            {
                add(CheckSeverity.Warning, "look", T("A region look is only drawn in place of the asset it names: its own location, and whether it is unique, are never used."));
            }
        }

        static void CheckUnits(AssetDefinition asset, Bounds3 m, Action<CheckSeverity, string, string> add)
        {
            double tallest = Math.Max(m.Height, Math.Max(m.Width, m.Depth));
            if (tallest > MaxSize(asset.Type) || tallest < MinSize(asset.Type))
            {
                ModelUnits? better = SuggestUnits(asset, m);
                // TRANSLATORS: "At {0} by {1} and {2} tall, th": An asset check message in the asset checks. {0} is a value; {1} is a value; {2} is a value
                string size = T("At {0} by {1} and {2} tall, this is not a real building size.", Metres(m.Width), Metres(m.Depth), Metres(m.Height));
                string hint = better.HasValue
                    // TRANSLATORS: "If it was made in {0}, set the": An asset check message in the asset checks. {0} is a value; {1} is a value
                    ? T("If it was made in {0}, set the model units to {1}: the size will be converted, not scaled.", Long(better.Value), AssetDefinition.UnitsName(better.Value))
                    : T("Check the units it was exported in.");
                // TRANSLATORS: two sentences of a check result, joined.
                add(CheckSeverity.Error, "units", T("{0} {1}", size, hint));
            }
        }

        /// <summary>The smallest believable size of an asset of this type, in its largest dimension.</summary>
        public static double MinSize(BuildingType type) => type == BuildingType.Prop || type == BuildingType.Vehicle ? MinPropMetres : MinBuildingMetres;

        /// <summary>Faster than any vehicle the game models (airliners cruise near 900 km/h).</summary>
        public const double MaxVehicleKmh = 1200;

        /// <summary>The units that would bring a wrongly scaled model to a believable building size, if one does. With storeys below 1 (unknown), only the overall size is judged.</summary>
        public static ModelUnits? SuggestUnits(AssetDefinition asset, Bounds3 metres)
        {
            double current = AssetDefinition.UnitsToMetres(asset.Units);
            Bounds3 raw = metres.Scaled(1 / current);
            foreach (ModelUnits u in new[] { ModelUnits.Metres, ModelUnits.Centimetres, ModelUnits.Millimetres, ModelUnits.Feet, ModelUnits.Inches })
            {
                Bounds3 b = raw.Scaled(AssetDefinition.UnitsToMetres(u));
                double largest = b.Largest;
                double perStorey = b.Height / Math.Max(1, asset.Storeys);
                bool storeysFit = asset.Storeys < 1 || (perStorey >= MinStoreyMetres * 0.75 && perStorey <= MaxStoreyMetres * 3);
                if (largest >= MinSize(asset.Type) && largest <= MaxSize(asset.Type) && storeysFit)
                {
                    return u == asset.Units ? (ModelUnits?)null : u;
                }
            }

            return null;
        }

        static void CheckSize(AssetDefinition asset, Bounds3 m, Action<CheckSeverity, string, string> add)
        {
            void Compare([Localised] string what, double declared, double actual)
            {
                if (Math.Abs(declared - actual) > Math.Max(SizeTolerance, actual * 0.01))
                {
                    add(CheckSeverity.Error, "size", T(what, Metres(declared), Metres(actual)));
                }
            }

            // TRANSLATORS: An asset check message in the asset checks. {0} is a value; {1} is a value
            Compare("The width is set to {0} but the model measures {1}. Measure again to take the model's size.", asset.WidthMetres, m.Width);
            // TRANSLATORS: An asset check message in the asset checks. {0} is a value; {1} is a value
            Compare("The depth is set to {0} but the model measures {1}. Measure again to take the model's size.", asset.DepthMetres, m.Depth);
            // TRANSLATORS: An asset check message in the asset checks. {0} is a value; {1} is a value
            Compare("The height is set to {0} but the model measures {1}. Measure again to take the model's size.", asset.HeightMetres, AssetDefinition.HeightAboveGround(m));
        }

        static void CheckPlacement(Bounds3 m, bool seaDatum, Action<CheckSeverity, string, string> add)
        {
            // On the sea datum the origin is sea level, not the ground: a viaduct whose piers stand on a valley 350 m up floats
            // above its origin by its own true height.
            if (m.MinY > 0.25 && !seaDatum)
            {
                // TRANSLATORS: "The model floats {0} above the": An asset check message in the asset checks. {0} is a value
                add(CheckSeverity.Warning, "ground", T("The model floats {0} above the ground. Its origin should be at ground level.", Metres(m.MinY)));
            }
            else if (m.MinY < -0.5 && m.MaxY <= 0)
            {
                add(CheckSeverity.Error, "ground", T("The whole model is below the ground. Its origin should be at ground level."));
            }
            else if (m.MinY < -0.5)
            {
                // TRANSLATORS: "The model reaches {0} below th": An asset check message in the asset checks. {0} is a value
                add(CheckSeverity.Info, "ground", T("The model reaches {0} below the ground; that part is hidden like a basement.", Metres(-m.MinY)));
            }

            double offX = Math.Abs(m.CentreX), offZ = Math.Abs(m.CentreZ);
            if ((offX > 1 && offX > m.Width * 0.1) || (offZ > 1 && offZ > m.Depth * 0.1))
            {
                // TRANSLATORS: "The model is {0} off its origi": An asset check message in the asset checks. {0} is a value
                add(CheckSeverity.Warning, "origin", T("The model is {0} off its origin. Put the origin in the middle of the footprint so it sits on its plot.", Metres(Math.Sqrt(offX * offX + offZ * offZ))));
            }
        }

        static void CheckStoreys(AssetDefinition asset, Action<CheckSeverity, string, string> add)
        {
            if (asset.Storeys < 1 || asset.HeightMetres <= 0 || asset.Type == BuildingType.Prop)
            {
                return;
            }

            double perStorey = asset.HeightMetres / asset.Storeys;
            bool tallSpaces = asset.Type == BuildingType.Landmark || asset.Type == BuildingType.Transport || asset.Type == BuildingType.Utility || asset.Type == BuildingType.Industrial || asset.Type == BuildingType.Agricultural;
            if (perStorey < MinStoreyMetres)
            {
                // TRANSLATORS: An asset check message in the asset checks. {0} is the count; {1} is the storeys; {2} is the metres
                add(CheckSeverity.Warning, "storeys", Translations.N(asset.Storeys, "{0} storey in {1} is lower than people can stand in.", "{0} storeys in {1} is {2} a storey, lower than people can stand in.", asset.Storeys, Metres(asset.HeightMetres), Metres(perStorey)));
            }
            else if (perStorey > MaxStoreyMetres * 1.5 && !tallSpaces)
            {
                // TRANSLATORS: An asset check message in the asset checks. {0} is the count; {1} is the storeys; {2} is the metres
                add(CheckSeverity.Warning, "storeys", Translations.N(asset.Storeys, "{0} storey of {1} is very tall. Is the storey count right?", "{0} storeys in {1} is {2} a storey. Is the storey count right?", asset.Storeys, Metres(asset.HeightMetres), Metres(perStorey)));
            }
        }

        static void CheckCapacity(AssetDefinition asset, Action<CheckSeverity, string, string> add)
        {
            double area = asset.FloorArea;
            if (asset.Type == BuildingType.Residential && asset.Households == 0)
            {
                add(CheckSeverity.Warning, "capacity", T("A residential building with no households will stay empty."));
            }

            if ((asset.Type == BuildingType.Commercial || asset.Type == BuildingType.Office || asset.Type == BuildingType.Industrial || asset.Type == BuildingType.Agricultural) && asset.Jobs == 0)
            {
                add(CheckSeverity.Warning, "capacity", T("A building of this type with no jobs has no one working in it."));
            }

            if (area <= 0)
            {
                return;
            }

            if (asset.Households > 0 && area / asset.Households < MinResidentialAreaPerHousehold)
            {
                // TRANSLATORS: An asset check message in the asset checks. {0} is the count; {1} is the households; {2} is an area; {3} is an area
                add(CheckSeverity.Warning, "capacity", Translations.N(asset.Households, "{0} household in {1} of floor is too little room for a home.", "{0} households in {1} of floor is {2} each; homes are rarely under {3}.", asset.Households, Area(area), Area(area / asset.Households), Area(MinResidentialAreaPerHousehold)));
            }

            if (asset.Jobs > 0 && area / asset.Jobs < MinAreaPerJob)
            {
                // TRANSLATORS: An asset check message in the asset checks. {0} is the count; {1} is the jobs; {2} is an area
                add(CheckSeverity.Warning, "capacity", Translations.N(asset.Jobs, "{0} job in {1} of floor is too little room to work.", "{0} jobs in {1} of floor is {2} each, too little room to work.", asset.Jobs, Area(area), Area(area / asset.Jobs)));
            }
        }

        static void CheckVehicle(AssetDefinition asset, Action<CheckSeverity, string, string> add)
        {
            if (asset.Type != BuildingType.Vehicle)
            {
                return;
            }

            if (asset.MaxSpeedKmh <= 0 || asset.MaxSpeedKmh > MaxVehicleKmh)
            {
                // TRANSLATORS: "A vehicle needs a top speed be": An asset check message in the asset checks. {0} is a value
                add(CheckSeverity.Error, "vehicle", T("A vehicle needs a top speed between 1 and {0} km/h.", DisplayUnits.Number((long)MaxVehicleKmh)));
            }

            if (asset.Passengers < 0 || asset.CargoTonnes < 0)
            {
                add(CheckSeverity.Error, "vehicle", T("Passengers and cargo cannot be negative."));
            }

            CheckVehicleSpec(asset, asset.Spec, add);
        }

        /// <summary>Most a road axle may carry in the EU (a driven axle), tonnes.</summary>
        public const double MaxRoadAxleTonnes = 11.5;
        /// <summary>Most a road vehicle or combination may weigh in the EU (44 t for intermodal transport), tonnes.</summary>
        public const double MaxRoadGrossTonnes = 44;
        /// <summary>
        /// Heaviest axle on European main lines (line class E), tonnes: the limit where the rail rules
        /// name none for the asset's country (#919; see <see cref="MaxRailAxleTonnesFor"/>).
        /// </summary>
        public const double MaxRailAxleTonnes = 25;

        /// <summary>
        /// Heaviest axle a rail vehicle made for <paramref name="countryOrRegion"/> may carry, tonnes,
        /// as the rules in play set it (#919): 32.5 t in North America, 25 t in Europe and by default.
        /// </summary>
        public static double MaxRailAxleTonnesFor(string countryOrRegion) => Rail.RailRules.Current.MaxAxleTonnes(countryOrRegion);
        public const double MaxAccelerationMs2 = 15;
        /// <summary>Narrowest and widest track gauges a rail vehicle may run on, mm (the rail presets' range).</summary>
        public const int MinGaugeMm = 600, MaxGaugeMm = 1700;
        public const double MaxBrakingMs2 = 12;
        /// <summary>The range a rail vehicle's tightest curve (<c>min_curve_radius_m</c>, #1258) is checked against, metres.</summary>
        public const double MinCurveRadiusMetres = 5, MaxCurveRadiusMetres = 2000;

        static void CheckVehicleSpec(AssetDefinition asset, VehicleSpec s, Action<CheckSeverity, string, string> add)
        {
            double[] amounts =
            {
                s.Seats, s.Standing, s.WheelchairSpaces, s.Crew, s.CargoCubicMetres, s.Doors, s.BoardingSeconds, s.LoadingMinutes, s.MaxUnits, s.GaugeMm == Rail.TrackGauges.Unset ? 0 : s.GaugeMm, s.Cabs, s.SecondGaugeMm, s.TrainCars, s.EndCars,
                s.AccelerationMs2, s.BrakingMs2, s.EmergencyBrakingMs2, s.PowerKw, s.EmptyMassTonnes, s.GrossMassTonnes, s.Axles, s.TurningRadiusMetres, s.MaxGradientPercent, s.MinCurveRadiusMetres,
                s.PrimaryPerKm, s.PrimaryRangeKm, s.SecondaryPerKm, s.SecondaryRangeKm, s.Co2GramsPerKm, s.NoxGramsPerKm, s.ParticulatesMgPerKm, s.NoiseDb,
                s.PriceEuros, s.LifeYears, s.LifeKm, s.DepreciationPercentPerYear, s.ResidualPercent, s.MaintenanceEurosPerKm, s.MaintenanceEurosPerYear,
                s.MaintenanceGrowthPercentPerYear, s.MdbfKm, s.WearPercentPerYear, s.WearPercentPer100kKm,
            };
            if (amounts.Any(v => v < 0))
            {
                add(CheckSeverity.Error, "vehicle", T("Vehicle figures (capacity, performance, energy, emissions, costs) cannot be negative."));
                return;
            }

            // Capacity and boarding.
            if (s.Seats + s.Standing != asset.Passengers)
            {
                // TRANSLATORS: "Seats ({0}) and standing place": An asset check message in the asset checks. {0} is a value; {1} is a value; {2} is a value
                add(CheckSeverity.Warning, "vehicle-capacity", T("Seats ({0}) and standing places ({1}) should add up to the passengers ({2}).", s.Seats, s.Standing, asset.Passengers));
            }

            if (asset.Passengers > 0 && (s.Doors == 0 || s.BoardingSeconds <= 0))
            {
                add(CheckSeverity.Warning, "vehicle-capacity", T("A vehicle with passengers needs doors and a boarding time per passenger."));
            }

            // Boarding data (#1382): a floor in its kind's range, doors a person fits through, and step_free that the floor allows.
            if (asset.Passengers > 0 && s.BoardsAtPlatforms)
            {
                (int low, int high) = FloorRangeMm(asset);
                if (s.FloorMm < low || s.FloorMm > high || (asset.Mode == VehicleMode.Road && s.FloorMm > MaxLowFloorBusMm && s.FloorMm < MinHighFloorBusMm))
                {
                    // TRANSLATORS: An asset check. floor_mm is a file key: keep it as it is. {0} is the floor in mm; {1} and {2} are the range.
                    add(CheckSeverity.Warning, "vehicle-boarding", T("A floor of {0} mm (floor_mm) is outside what vehicles of its kind have, {1} to {2} mm at the doors.", s.FloorMm, low, high));
                }

                int minDoorHeight = MinDoorHeightMmFor(asset);
                if (s.DoorWidthMm < MinDoorWidthMm || s.DoorHeightMm < minDoorHeight || s.DoorGroups.Any(g => g.WidthMm < MinDoorWidthMm || g.HeightMm < minDoorHeight))
                {
                    // TRANSLATORS: An asset check. {0} and {1} are the narrowest door width and lowest door height in mm.
                    add(CheckSeverity.Warning, "vehicle-boarding", T("A passenger door should be at least {0} mm wide and {1} mm high.", MinDoorWidthMm, minDoorHeight));
                }

                if (s.DoorGroups.Length > 0 && s.DoorGroups.Sum(g => g.Count) != s.Doors)
                {
                    // TRANSLATORS: An asset check. [[vehicle_doors]] and doors are file keys: keep them as they are. {0} and {1} are counts.
                    add(CheckSeverity.Warning, "vehicle-boarding", T("The [[vehicle_doors]] groups have {0} doors a side, but doors says {1}.", s.DoorGroups.Sum(g => g.Count), s.Doors));
                }

                if (s.StepFree && s.FloorGiven && !StepFreeFloorFits(asset))
                {
                    // TRANSLATORS: An asset check. step_free and floor_mm are file keys: keep them as they are. {0} is the floor in mm.
                    add(CheckSeverity.Warning, "vehicle-boarding", T("It says step_free, but a floor of {0} mm at a kerb or tram stop needs steps, and it has no ramp or lift.", s.StepFreeFloorMm));
                }
            }

            if (asset.CargoTonnes > 0 && s.CargoKind.Length == 0)
            {
                add(CheckSeverity.Warning, "vehicle-capacity", T("A vehicle with cargo needs a cargo kind, such as \"general\" or \"container\"."));
            }

            // Performance.
            if (s.AccelerationMs2 > MaxAccelerationMs2 || s.BrakingMs2 > MaxBrakingMs2 || s.EmergencyBrakingMs2 > MaxBrakingMs2)
            {
                // TRANSLATORS: "Acceleration over {0} m/s² or ": An asset check message in the asset checks. {0} is a value; {1} is a value
                add(CheckSeverity.Warning, "vehicle-performance", T("Acceleration over {0} m/s² or braking over {1} m/s² is beyond any real vehicle.", MaxAccelerationMs2, MaxBrakingMs2));
            }

            if (s.IsPowered && s.AccelerationMs2 <= 0)
            {
                add(CheckSeverity.Warning, "vehicle-performance", T("A powered vehicle needs an acceleration."));
            }

            if (s.BrakingMs2 <= 0 || s.EmergencyBrakingMs2 < s.BrakingMs2)
            {
                add(CheckSeverity.Warning, "vehicle-performance", T("A vehicle needs service braking, and emergency braking at least as strong."));
            }

            if (s.GrossMassTonnes <= 0 || s.GrossMassTonnes < s.EmptyMassTonnes)
            {
                add(CheckSeverity.Warning, "vehicle-performance", T("A vehicle needs an empty and a gross mass, the gross mass at least the empty one."));
            }

            if (asset.Mode == VehicleMode.Rail && s.RunningGear != RunningGear.CentralRail && (s.GaugeMm < MinGaugeMm || s.GaugeMm > MaxGaugeMm))
            {
                // TRANSLATORS: "A rail vehicle needs a track g": An asset check message in the asset checks. {0} is a value; {1} is a value
                add(CheckSeverity.Warning, "vehicle-performance", T("A rail vehicle needs a track gauge between {0} and {1} mm, such as 1435 (standard) or 1000 (metre gauge).", MinGaugeMm, MaxGaugeMm));
            }
            else if (asset.Mode != VehicleMode.Rail && Rail.TrackGauges.IsSet(s.GaugeMm))
            {
                add(CheckSeverity.Warning, "vehicle-performance", T("Only rail vehicles have a track gauge."));
            }

            if (asset.Mode == VehicleMode.Rail
                ? s.SecondGaugeMm != 0 && (s.SecondGaugeMm < MinGaugeMm || s.SecondGaugeMm > MaxGaugeMm || s.SecondGaugeMm == s.GaugeMm)
                : s.SecondGaugeMm != 0 || s.PowerSystems.Length > 0 || s.LineKind.Length > 0 || s.TrainCars > 0 || s.EndCars > 0 || s.MiddleCar.Length > 0 || s.RackOnly || s.PushesUphill || s.PushPull ||
                  s.Formation.Length > 0 || s.Coupler.Length > 0 || s.TiltMaxDegrees != 0 || s.Articulated || s.TramTrain)
            {
                // TRANSLATORS: "Only rail vehicles have a seco": An asset check message in the asset checks. {0} is a value; {1} is a value
                add(CheckSeverity.Warning, "vehicle-performance", T("Only rail vehicles have a second gauge, power systems, a line kind or a train formation; a second gauge is another gauge between {0} and {1} mm.", MinGaugeMm, MaxGaugeMm));
            }

            // A rail vehicle's tightest curve (#1258): a tram's lines are refused through tighter corners.
            if (asset.Mode != VehicleMode.Rail && s.MinCurveRadiusMetres != 0)
            {
                add(CheckSeverity.Warning, "vehicle-performance", T("Only rail vehicles have a tightest curve (min_curve_radius_m); road vehicles give their turning radius."));
            }
            else if (asset.Mode == VehicleMode.Rail && s.MinCurveRadiusMetres != 0 &&
                     (s.MinCurveRadiusMetres < MinCurveRadiusMetres || s.MinCurveRadiusMetres > MaxCurveRadiusMetres))
            {
                // TRANSLATORS: An asset check. min_curve_radius_m is a file key: keep it as it is. {0} and {1} are metres.
                add(CheckSeverity.Warning, "vehicle-performance", T("A rail vehicle's tightest curve (min_curve_radius_m) should be between {0} and {1} m: a Lisbon tram takes about 10 m, a modern tram 18 to 25 m.",
                    MinCurveRadiusMetres, MaxCurveRadiusMetres));
            }
            else if (asset.Mode == VehicleMode.Rail && asset.Role == "tram" && s.MinCurveRadiusMetres == 0)
            {
                add(CheckSeverity.Info, "vehicle-performance", T("A tram should give its tightest curve (min_curve_radius_m), so its lines keep off street corners it cannot take."));
            }

            if (s.SystemId.Length > 0)
            {
                // Issue #434: the system must be one in play, and its vehicles must run on what this one does.
                Transit.TransitSystem system = Transit.TransitSystems.Find(s.SystemId);
                if (system == null)
                {
                    // TRANSLATORS: "No transit system has the id "": An asset check message in the asset checks. {0} is a value
                    add(CheckSeverity.Warning, "vehicle-system", T("No transit system has the id \"{0}\": the game's are bus, tram, metro, commuter, intercity and others in core.transport.", s.SystemId));
                }
                else if (!Transit.TransitVehicleCatalog.RunsOn(asset.Mode, system.Guideway))
                {
                    // TRANSLATORS: "Its transit system "{0}" runs ": An asset check message in the asset checks. {0} is a value
                    add(CheckSeverity.Warning, "vehicle-system", T("Its transit system \"{0}\" runs on another kind of way than this vehicle.", s.SystemId));
                }
            }

            if (asset.Mode == VehicleMode.Rail && s.TrainCars > 0 && (s.EndCars > s.TrainCars || s.EndCars > 2 || (s.MiddleCar.Length > 0 && s.TrainCars < 3 && s.EndCars != 1)))
            {
                add(CheckSeverity.Warning, "vehicle-performance", T("A train has at most two end cars, no more than its cars, and room for its middle cars."));
            }

            // #932: a formation names each car between the end cars; a tilting train leans a few degrees, as real ones do.
            if (asset.Mode == VehicleMode.Rail && s.Formation.Length > 0 &&
                s.Formation.Length != s.TrainCars - (s.EndCars == 1 ? 1 : 2))
            {
                // TRANSLATORS: "A train's formation lists each": An asset check message in the asset checks. {0} is a value
                add(CheckSeverity.Warning, "vehicle-performance", T("A train's formation lists each car between its end cars: {0} of them.", Math.Max(0, s.TrainCars - (s.EndCars == 1 ? 1 : 2))));
            }

            if (asset.Mode == VehicleMode.Rail && (s.TiltMaxDegrees < 0 || s.TiltMaxDegrees > BodyTilt.MostDegrees))
            {
                // TRANSLATORS: "A tilting train leans between ": An asset check message in the asset checks. {0} is a value
                add(CheckSeverity.Warning, "vehicle-performance", T("A tilting train leans between 0 and {0} degrees.", BodyTilt.MostDegrees));
            }

            // Every electric train says which systems it runs on, every one of them for a multi-system train (#932):
            // the route rules keep it to wires and third rails of those systems.
            if (asset.Mode == VehicleMode.Rail && s.PowerSystems.Length == 0 && TakesWireOrRail(s))
            {
                add(CheckSeverity.Warning, "vehicle-performance", T("An electric rail vehicle names the power systems it runs on, such as \"25kV 50Hz\" or \"750V DC\", every one of them if it takes several."));
            }

            bool onGround = asset.Mode == VehicleMode.Road || asset.Mode == VehicleMode.Rail;
            if (onGround && s.Axles <= 0)
            {
                add(CheckSeverity.Warning, "vehicle-performance", T("A road or rail vehicle needs its number of axles."));
            }
            else if (onGround && s.Axles > 0)
            {
                double axleLoad = s.GrossMassTonnes / s.Axles;
                if (asset.Mode == VehicleMode.Road && axleLoad > MaxRoadAxleTonnes)
                {
                    // TRANSLATORS: "{0} t on each axle is over the": An asset check message in the asset checks. {0} is a value; {1} is a value
                    add(CheckSeverity.Warning, "vehicle-performance", T("{0} t on each axle is over the {1} t European limit.", Math.Round(axleLoad, 1), MaxRoadAxleTonnes));
                }
                else if (asset.Mode == VehicleMode.Rail && axleLoad > MaxRailAxleTonnesFor(asset.Country))
                {
                    // TRANSLATORS: "{0} t on each axle is over the": An asset check message in the asset checks. {0} is a value; {1} is a value
                    // The limit of the country or region its package is made for (#919).
                    add(CheckSeverity.Warning, "vehicle-performance", T("{0} t on each axle is over the {1} t limit of the railways it is made for.", Math.Round(axleLoad, 1), MaxRailAxleTonnesFor(asset.Country)));
                }
            }

            if (asset.Mode == VehicleMode.Road && s.GrossMassTonnes > MaxRoadGrossTonnes)
            {
                // TRANSLATORS: "Road vehicles in Europe weigh ": An asset check message in the asset checks. {0} is a value
                add(CheckSeverity.Warning, "vehicle-performance", T("Road vehicles in Europe weigh at most {0} t.", MaxRoadGrossTonnes));
            }

            // Energy.
            if (s.IsPowered && s.Primary == EnergySource.None)
            {
                add(CheckSeverity.Error, "vehicle-energy", T("A powered vehicle needs a primary energy source."));
            }

            foreach (EnergySource source in new[] { s.Primary, s.Secondary }.Where(e => e != EnergySource.None))
            {
                if (!SuitsMode(source, asset.Mode))
                {
                    // TRANSLATORS: "A {0} vehicle cannot run on {1": An asset check message in the asset checks. {0} is a value; {1} is a value
                    add(CheckSeverity.Error, "vehicle-energy", T("A {0} vehicle cannot run on {1}.", AssetDefinition.ModeName(asset.Mode), VehicleSpec.SourceName(source)));
                }
            }

            if ((s.Secondary == EnergySource.None) != (s.Powertrain == PowertrainKind.Single) || (s.Secondary != EnergySource.None && s.Secondary == s.Primary))
            {
                add(CheckSeverity.Error, "vehicle-energy", T("A single powertrain has no secondary source; a hybrid or dual-mode one needs a different secondary source."));
            }

            CheckSource(s.Primary, s.PrimaryPerKm, s.PrimaryRangeKm, false, add);
            if (s.Secondary != EnergySource.None)
            {
                // A self-charging hybrid's battery is charged by the engine: it draws nothing of its own.
                bool selfCharging = s.Secondary == EnergySource.Battery && s.Powertrain != PowertrainKind.DualMode;
                CheckSource(s.Secondary, s.SecondaryPerKm, s.SecondaryRangeKm, selfCharging, add);
            }

            // Costs and ageing.
            if (s.PriceEuros <= 0 || s.LifeYears <= 0 || s.LifeKm <= 0 || s.MdbfKm <= 0)
            {
                add(CheckSeverity.Warning, "vehicle-costs", T("A vehicle needs a price, a service life in years and km, and a mean distance between failures."));
            }

            if (s.ResidualPercent > 100 || s.DepreciationPercentPerYear > 100)
            {
                add(CheckSeverity.Error, "vehicle-costs", T("Residual value and yearly depreciation are percentages from 0 to 100."));
            }

            if (s.Depreciation == DepreciationCurve.DecliningBalance && s.DepreciationPercentPerYear <= 0)
            {
                add(CheckSeverity.Warning, "vehicle-costs", T("Declining-balance depreciation needs a yearly percentage."));
            }

            if (s.WearPercentPerYear <= 0 && s.WearPercentPer100kKm <= 0)
            {
                add(CheckSeverity.Warning, "vehicle-costs", T("A vehicle needs to wear with age or distance."));
            }
        }

        /// <summary>How far a section's body may stop short of its joint, or a bogie or joint lie beyond the vehicle's end, metres.</summary>
        const double SectionReach = 1.0;

        /// <summary>
        /// An articulated vehicle's table (#1330, <see cref="VehicleSections"/>) and its model agree: a
        /// <c>section-N</c> node for each section, reaching its joints, the joints and bogies within the
        /// vehicle, bellows at joints it has, and nothing left outside the sections.
        /// </summary>
        static void CheckSections(AssetDefinition asset, GltfInfo model, Action<CheckSeverity, string, string> add)
        {
            VehicleSections s = asset.Type == BuildingType.Vehicle ? asset.Spec.Sections : null;
            if (s == null)
            {
                // TRANSLATORS: An asset check. section-N is a node name and [vehicle_sections] a file table: keep them as they are.
                if (model != null && model.Sections.Count > 1) add(CheckSeverity.Warning, "vehicle-sections", T("The model has section-N nodes but the asset no [vehicle_sections] table: it is drawn as one rigid piece."));
                return;
            }

            double half = asset.DepthMetres * 0.5 + SectionReach;
            if (s.Joints.Concat(s.Carried.SelectMany(c => c)).Any(z => Math.Abs(z) > half))
            {
                add(CheckSeverity.Error, "vehicle-sections", T("A joint or bogie in [vehicle_sections] is beyond the vehicle's ends."));
            }

            if (model == null || s.Count == 1) return;
            double metres = AssetDefinition.UnitsToMetres(asset.Units);
            for (int i = 0; i < s.Count; i++)
            {
                if (!model.Sections.TryGetValue(i + 1, out Bounds3 b) || b.IsEmpty)
                {
                    // TRANSLATORS: An asset check. section-{0} is a node name ({0} a number) and [vehicle_sections] a file table: keep them as they are; {1} is how many sections the table lists.
                    add(CheckSeverity.Error, "vehicle-sections", T("The model has no mesh in a node named section-{0}: [vehicle_sections] lists {1} sections.", i + 1, s.Count));
                    continue;
                }

                b = b.Scaled(metres);
                if ((i > 0 && (b.MaxZ < s.Joints[i - 1] - SectionReach || b.CentreZ > s.Joints[i - 1])) ||
                    (i < s.Count - 1 && (b.MinZ > s.Joints[i] + SectionReach || b.CentreZ < s.Joints[i])))
                {
                    // TRANSLATORS: An asset check. section-{0} is a node name, {0} a number: keep it as it is; +Z is the axis the front points along.
                    add(CheckSeverity.Error, "vehicle-sections", T("The node section-{0} does not reach its joint: sections are numbered from the front (+Z), and modelled straight, where they belong in the vehicle.", i + 1));
                }
            }

            if (model.Sections.Keys.Any(n => n > s.Count))
            {
                // TRANSLATORS: An asset check. section-N is a node name and [vehicle_sections] a file table: keep them as they are; {0} is a number.
                add(CheckSeverity.Error, "vehicle-sections", T("The model has more section-N nodes than the {0} sections of [vehicle_sections].", s.Count));
            }

            if (model.Bellows.Any(n => n >= s.Count))
            {
                add(CheckSeverity.Error, "vehicle-sections", T("The model has bellows-N nodes for a joint the vehicle does not have: bellows-1 is between sections 1 and 2."));
            }

            if (model.MeshesOutsideSections > 0)
            {
                // TRANSLATORS: An asset check. section-N and bellows-N are node names: keep them as they are; {0} is how many meshes.
                add(CheckSeverity.Warning, "vehicle-sections", T("Meshes outside every section-N and bellows-N node do not bend with the vehicle: {0} of them.", model.MeshesOutsideSections));
            }
        }

        static void CheckSource(EnergySource source, double perKm, double rangeKm, bool mayDrawNothing, Action<CheckSeverity, string, string> add)
        {
            if (source == EnergySource.None || VehicleSpec.UnitOf(source) == EnergyUnit.None)
            {
                return;
            }

            if (perKm <= 0 && !mayDrawNothing)
            {
                // TRANSLATORS: "Give how much {0} it uses per ": An asset check message in the asset checks. {0} is a value
                add(CheckSeverity.Warning, "vehicle-energy", T("Give how much {0} it uses per km.", VehicleSpec.SourceName(source)));
            }

            if (VehicleSpec.IsStored(source) && rangeKm <= 0)
            {
                // TRANSLATORS: "Give its range on {0}.": An asset check message in the asset checks. {0} is a value
                add(CheckSeverity.Warning, "vehicle-energy", T("Give its range on {0}.", VehicleSpec.SourceName(source)));
            }
            else if (VehicleSpec.IsFromInfrastructure(source) && rangeKm > 0)
            {
                add(CheckSeverity.Warning, "vehicle-energy", T("Energy from wires or a conductor rail has no range: leave it at 0."));
            }
        }

        /// <summary>Whether a vehicle of this mode can use the source at all.</summary>
        public static bool SuitsMode(EnergySource source, VehicleMode mode) => source switch
        {
            EnergySource.ThirdRail => mode == VehicleMode.Rail,
            EnergySource.OverheadWire => mode == VehicleMode.Road || mode == VehicleMode.Rail,
            EnergySource.Kerosene or EnergySource.Avgas => mode == VehicleMode.Air,
            EnergySource.FuelOil => mode == VehicleMode.Water,
            EnergySource.Wind => mode == VehicleMode.Water || mode == VehicleMode.Air,
            EnergySource.Muscle => mode == VehicleMode.Road || mode == VehicleMode.Water,
            _ => true,
        };

        static void CheckTransport(AssetDefinition asset, Action<CheckSeverity, string, string> add)
        {
            if (!asset.HasTransport)
            {
                return;
            }

            if (asset.ParkingSpaces < 0 || asset.ParkingLevels < 0 || asset.BusBays < 0 || asset.StopBays < 0 || asset.TramBays < 0)
            {
                add(CheckSeverity.Error, "transport", T("Parking spaces, levels, bus bays, tram bays and stop bays cannot be negative."));
                return;
            }

            if (asset.ParkingSpaces > 0 && asset.ParkingLevels < 1)
            {
                add(CheckSeverity.Error, "transport", T("A car park has its spaces on at least one level."));
                return;
            }

            // Basements may reach beyond the building above them: use whichever is larger.
            double plan = Math.Max(asset.WidthMetres * asset.DepthMetres, asset.UndergroundFootprint.Count >= 3 ? asset.FootprintArea() : 0);
            if (plan <= 0)
            {
                return;
            }

            if (asset.ParkingSpaces > 0 && plan * asset.ParkingLevels / asset.ParkingSpaces < MinAreaPerParkingSpace)
            {
                // TRANSLATORS: An asset check message in the asset checks. {0} is the count; {1} is the parking spaces; {2} is an area; {3} is an area
                add(CheckSeverity.Warning, "transport", Translations.N(asset.ParkingSpaces, "{0} parking space on {1} of floor is too little room to drive in.", "{0} parking spaces on {1} of floor is {2} each; a car needs at least {3} with its share of the aisle.", asset.ParkingSpaces, Area(plan * asset.ParkingLevels), Area(plan * asset.ParkingLevels / asset.ParkingSpaces), Area(MinAreaPerParkingSpace)));
            }

            if (asset.BusBays > 0 && plan / asset.BusBays < MinAreaPerBusBay)
            {
                // TRANSLATORS: An asset check message in the asset checks. {0} is the count; {1} is the bus bays; {2} is an area; {3} is an area
                add(CheckSeverity.Warning, "transport", Translations.N(asset.BusBays, "{0} bus bay on {1} is too little room for a bus.", "{0} bus bays on {1} is {2} each; a bus needs at least {3}.", asset.BusBays, Area(plan), Area(plan / asset.BusBays), Area(MinAreaPerBusBay)));
            }

            if (asset.TramBays > 0 && plan / asset.TramBays < MinAreaPerTramBay)
            {
                // TRANSLATORS: An asset check message in the asset checks. {0} is the count; {1} is the tram bays; {2} is an area; {3} is an area
                add(CheckSeverity.Warning, "transport", Translations.N(asset.TramBays, "{0} tram bay on {1} is too little room for a tram.", "{0} tram bays on {1} is {2} each; a 30 m tram needs at least {3}.", asset.TramBays, Area(plan), Area(plan / asset.TramBays), Area(MinAreaPerTramBay)));
            }
        }

        /// <summary>A hill a transmitter may stand on, above the land it serves, for the horizon check (Monsanto is about 150 m above Lisbon's riverside).</summary>
        public const double MaxSiteAboveSurroundingsMetres = 500;

        static void CheckLandmark(AssetDefinition asset, Action<CheckSeverity, string, string> add)
        {
            if (asset.Unique && (AssetDefinition.IsGrowable(asset.Type) || asset.Type == BuildingType.Vehicle))
            {
                add(CheckSeverity.Error, "landmark", T("Only an asset placed by hand can be unique; buildings that grow on zoned land and vehicles cannot."));
            }

            AssetLocation l = asset.Location;
            if (l != null)
            {
                if (!l.IsValid)
                {
                    add(CheckSeverity.Error, "location", T("The latitude must be between -90 and 90 and the longitude between -180 and 180 degrees."));
                }

                if (!double.IsNaN(l.HeadingDegrees) && (l.HeadingDegrees < 0 || l.HeadingDegrees >= 360))
                {
                    add(CheckSeverity.Error, "location", T("The heading is in degrees clockwise from north, from 0 up to 360."));
                }

                if (asset.Type == BuildingType.Vehicle)
                {
                    add(CheckSeverity.Error, "location", T("Vehicles move: they have no place in the real world to stand on."));
                }
                else if (!asset.Unique)
                {
                    add(CheckSeverity.Warning, "location", T("An asset with a real-world location stands for one real thing; make it unique so it is not placed twice."));
                }

                // Issue #977: the located assets it stands in for, each named by its full id.
                foreach (string named in l.StandsInFor)
                {
                    if (!IsFullId(named))
                    {
                        // TRANSLATORS: an asset check; stands_in_for is a key in the asset file, kept as written; {0} is what the file gives.
                        add(CheckSeverity.Error, "stands-in", T("stands_in_for names assets by their full id, package and asset: \"{0}\" is not one.", named));
                    }
                }
            }

            BroadcastSpec b = asset.Broadcast;
            if (b == null)
            {
                return;
            }

            if (b.AntennaHeightMetres < 0 || new[] { b.Tv, b.Radio, b.Mobile }.Any(s => s.RangeKm < 0 || s.ErpKw < 0 || s.Channels < 0))
            {
                add(CheckSeverity.Error, "broadcast", T("Antenna height, ranges, powers and channel counts cannot be negative."));
                return;
            }

            if (!b.Services.Any())
            {
                add(CheckSeverity.Error, "broadcast", T("A transmitter gives at least one service: TV, radio or mobile, with its range."));
                return;
            }

            if (b.Services.Any(s => s.RangeKm <= 0))
            {
                add(CheckSeverity.Error, "broadcast", T("Every service needs a range in kilometres."));
            }

            if (b.AntennaHeightMetres <= 0)
            {
                add(CheckSeverity.Error, "broadcast", T("A transmitter needs the height of its antennas above the ground."));
                return;
            }

            if (asset.HeightMetres > 0 && b.AntennaHeightMetres > asset.HeightMetres + SizeTolerance)
            {
                // TRANSLATORS: "The antennas are set at {0}, a": An asset check message in the asset checks. {0} is a value; {1} is a value
                add(CheckSeverity.Warning, "broadcast", T("The antennas are set at {0}, above the top of the model ({1}).", Metres(b.AntennaHeightMetres), Metres(asset.HeightMetres)));
            }

            foreach (BroadcastService s in b.Services)
            {
                double receiver = s.Kind == BroadcastKind.Mobile ? BroadcastSpec.HandsetHeightMetres : BroadcastSpec.ReceiverHeightMetres;
                double horizon = BroadcastSpec.RadioHorizonKm(b.AntennaHeightMetres + MaxSiteAboveSurroundingsMetres, receiver);
                if (s.RangeKm > horizon)
                {
                    // TRANSLATORS: "A range of {0} km is beyond th": An asset check message in the asset checks. {0} is a value; {1} is a value
                    add(CheckSeverity.Warning, "broadcast", T("A range of {0} km is beyond the radio horizon ({1} km), even from a hilltop.", s.RangeKm.ToString("#,0", Translations.Culture), horizon.ToString("#,0", Translations.Culture)));
                }
            }
        }

        static void CheckDates(AssetDefinition asset, Action<CheckSeverity, string, string> add)
        {
            if (asset.Available.HasValue && asset.Discontinued.HasValue && AssetDate.CompareShared(asset.Discontinued.Value, asset.Available.Value) < 0)
            {
                // TRANSLATORS: "It is discontinued ({0}) befor": An asset check message in the asset checks. {0} is a value; {1} is a value
                add(CheckSeverity.Warning, "dates", T("It is discontinued ({0}) before it is available ({1}).", asset.Discontinued.Value.ToString(), asset.Available.Value.ToString()));
            }
        }

        /// <summary>How far an animation point may stand outside the declared size (a plume starts just above a chimney's rim).</summary>
        public const double AnimationPointSlackMetres = 1.0;

        static void CheckAnimation(AssetDefinition asset, GltfInfo model, Action<CheckSeverity, string, string> add)
        {
            AssetAnimation anim = asset.Animation;
            if (anim == null)
            {
                return;
            }

            foreach (AnimationEffect e in anim.Living)
            {
                if (!AssetAnimation.Effects.Contains(e.Effect))
                {
                    // TRANSLATORS: "'{0}' is not an effect the gam": An asset check message in the asset checks. {0} is a value; {1} is a value
                    add(CheckSeverity.Warning, "animation", T("'{0}' is not an effect the game knows ({1}); it will not be drawn.", e.Effect, string.Join(", ", AssetAnimation.Effects)));
                }

                if (!anim.TryGetPoint(e.Point, out _))
                {
                    // TRANSLATORS: "The effect '{0}' comes from th": An asset check message in the asset checks. {0} is a value; {1} is a value
                    add(CheckSeverity.Error, "animation", T("The effect '{0}' comes from the point '{1}', which is not in [animation-points].", e.ToString(), e.Point));
                }

                if (e.Driver == AnimationDriver.Unknown)
                {
                    // TRANSLATORS: "'{0}' is not a driver the game": An asset check message in the asset checks. {0} is a value; {1} is a value
                    add(CheckSeverity.Warning, "animation", T("'{0}' is not a driver the game knows ({1}).", e.DriverName, string.Join(", ", AssetAnimation.DriverNames)));
                }
            }

            foreach (AnimatedPart p in anim.Parts)
            {
                if (p.Driver == AnimationDriver.Unknown)
                {
                    // TRANSLATORS: "'{0}' is not a driver the game": An asset check message in the asset checks. {0} is a value; {1} is a value
                    add(CheckSeverity.Warning, "animation", T("'{0}' is not a driver the game knows ({1}).", p.DriverName, string.Join(", ", AssetAnimation.DriverNames)));
                }

                if (anim.Parts.Count(o => string.Equals(o.Node, p.Node, StringComparison.OrdinalIgnoreCase)) > 1)
                {
                    // TRANSLATORS: "The part '{0}' is listed more ": An asset check message in the asset checks. {0} is a value
                    add(CheckSeverity.Warning, "animation", T("The part '{0}' is listed more than once; only the first counts.", p.Node));
                }

                if (model != null && model.NodeNames.Count > 0 && !model.NodeNames.Any(n => AssetAnimation.NodeMatches(n, p.Node)))
                {
                    // TRANSLATORS: "The model has no node named '{": An asset check message in the asset checks. {0} is a value
                    add(CheckSeverity.Warning, "animation", T("The model has no node named '{0}' to move.", p.Node));
                }
            }

            foreach (string state in anim.Degradation ?? new List<string>())
            {
                if (!AssetAnimation.DegradationStates.Contains(state))
                {
                    // TRANSLATORS: "'{0}' is not a damage state th": An asset check message in the asset checks. {0} is a value; {1} is a value
                    add(CheckSeverity.Warning, "animation", T("'{0}' is not a damage state the game knows ({1}).", state, string.Join(", ", AssetAnimation.DegradationStates)));
                }
            }

            double s = AnimationPointSlackMetres;
            foreach (AnimationPoint p in anim.Points)
            {
                if (asset.WidthMetres > 0 && (Math.Abs(p.X) > asset.WidthMetres / 2 + s || Math.Abs(p.Z) > asset.DepthMetres / 2 + s || p.Y > asset.HeightMetres + s || p.Y < -asset.UndergroundDepthMetres - s))
                {
                    // TRANSLATORS: "The point '{0}' is outside the": An asset check message in the asset checks. {0} is a value
                    add(CheckSeverity.Warning, "animation", T("The point '{0}' is outside the model. Points are in metres from the model's origin, +Y up.", p.Name));
                }

                if (!anim.Living.Any(e => e.Point == p.Name))
                {
                    // TRANSLATORS: "No effect comes from the point": An asset check message in the asset checks. {0} is a value
                    add(CheckSeverity.Info, "animation", T("No effect comes from the point '{0}'.", p.Name));
                }
            }
        }

        static void CheckUnderground(AssetDefinition asset, Bounds3 m, Action<CheckSeverity, string, string> add)
        {
            if (asset.BasementLevels < 0)
            {
                add(CheckSeverity.Error, "basement", T("Basement levels cannot be negative."));
            }

            bool prop = asset.Type == BuildingType.Prop;
            if (prop && asset.UndergroundDepthMetres < MinPropFootingMetres)
            {
                // TRANSLATORS: "Street furniture and trees tak": An asset check message in the asset checks. {0} is a value
                add(CheckSeverity.Error, "underground", T("Street furniture and trees take at least {0} below ground for a footing or roots.", Metres(MinPropFootingMetres)));
            }
            else if (!prop && asset.UndergroundDepthMetres < 1.0)
            {
                add(CheckSeverity.Error, "underground", T("Every building takes at least 1 m below ground for its foundations."));
            }
            else if (asset.BasementLevels > 0 && asset.UndergroundDepthMetres < asset.BasementLevels * MinStoreyMetres)
            {
                // TRANSLATORS: An asset check message in the asset checks. {0} is the count; {1} is the basement levels; {2} is the metres
                add(CheckSeverity.Error, "underground", Translations.N(asset.BasementLevels, "{0} basement level needs at least {1} below ground, not {2}.", "{0} basement levels need at least {1} below ground, not {2}.", asset.BasementLevels, Metres(asset.BasementLevels * MinStoreyMetres), Metres(asset.UndergroundDepthMetres)));
            }

            if (!m.IsEmpty && m.MinY < -0.5 && -m.MinY > asset.UndergroundDepthMetres + SizeTolerance)
            {
                // TRANSLATORS: "The model goes {0} below groun": An asset check message in the asset checks. {0} is a value; {1} is a value
                add(CheckSeverity.Error, "underground", T("The model goes {0} below ground but the underground depth is {1}; tunnels would cut through it.", Metres(-m.MinY), Metres(asset.UndergroundDepthMetres)));
            }

            if (asset.Foundations != null)
            {
                CheckFoundations(asset, m, add);
                if (asset.UndergroundFootprint.Count == 0)
                {
                    return; // the foundations say what is below ground (#1686)
                }
            }

            if (asset.UndergroundFootprint.Count < 3)
            {
                add(CheckSeverity.Error, "footprint", T("The underground footprint needs at least three corners."));
                return;
            }

            double area = asset.FootprintArea();
            if (area < (prop || asset.Type == BuildingType.Utility ? 0.05 : 1))
            {
                add(CheckSeverity.Error, "footprint", T("The underground footprint has no area."));
                return;
            }

            if (m.IsEmpty)
            {
                return;
            }

            // Trees, lamps, pylons and water towers spread far wider above ground than their footing.
            bool spreads = prop || asset.Type == BuildingType.Utility;
            double ground = m.Width * m.Depth;
            if (ground > 0 && area < ground * 0.5 && !spreads)
            {
                // TRANSLATORS: "The underground footprint ({0}": An asset check message in the asset checks. {0} is a value; {1} is a value
                add(CheckSeverity.Warning, "footprint", T("The underground footprint ({0}) covers less than half of the building ({1}); foundations usually reach the whole of it.", Area(area), Area(ground)));
            }

            double reach = asset.UndergroundFootprint.Max(p => Math.Max(Math.Max(m.MinX - p.X, p.X - m.MaxX), Math.Max(m.MinZ - p.Z, p.Z - m.MaxZ)));
            if (reach > 20)
            {
                // TRANSLATORS: "The underground footprint reac": An asset check message in the asset checks. {0} is a value
                add(CheckSeverity.Warning, "footprint", T("The underground footprint reaches {0} beyond the building. That is fine for a car park, but check it.", Metres(reach)));
            }
        }

        /// <summary>The foundations of a structure on piers (#1686): each of a size that can be, and under the asset or close beside it.</summary>
        static void CheckFoundations(AssetDefinition asset, Bounds3 m, Action<CheckSeverity, string, string> add)
        {
            if (asset.Foundations.Count > 0 && asset.Type == BuildingType.Prop)
            {
                add(CheckSeverity.Error, "foundations", T("Street furniture and trees list no foundations; their depth is enough."));
                return;
            }

            if (asset.Foundations.Count > AssetFoundation.Max)
            {
                // TRANSLATORS: An asset check message in the asset checks. {0} is the most foundations an asset may list
                add(CheckSeverity.Error, "foundations", T("An asset lists at most {0} foundations.", AssetFoundation.Max));
                return;
            }

            double minX = -asset.WidthMetres / 2, maxX = asset.WidthMetres / 2, minZ = -asset.DepthMetres / 2, maxZ = asset.DepthMetres / 2;
            if (!m.IsEmpty)
            {
                (minX, maxX, minZ, maxZ) = (m.MinX, m.MaxX, m.MinZ, m.MaxZ);
            }

            for (int i = 0; i < asset.Foundations.Count; i++)
            {
                AssetFoundation f = asset.Foundations[i];
                // As "not within", so a number that is none is wrong too.
                if (!(f.HalfX > 0 && f.HalfX <= AssetFoundation.MaxHalfMetres && f.HalfZ > 0 && f.HalfZ <= AssetFoundation.MaxHalfMetres
                      && f.Depth > 0 && f.Depth <= AssetFoundation.MaxDepthMetres && Math.Abs(f.Heading) <= 360))
                {
                    // TRANSLATORS: An asset check message in the asset checks. {0} is the number of the foundation in its list; {1} and {2} are lengths
                    add(CheckSeverity.Error, "foundations", T("Foundation {0} needs a size of up to {1} each way and a depth of up to {2}, both above 0, and a heading within 360 degrees.",
                        i + 1, Metres(AssetFoundation.MaxHalfMetres * 2), Metres(AssetFoundation.MaxDepthMetres)));
                    continue;
                }

                (double rx, double rz) = f.Reach;
                double beyond = Math.Max(Math.Max(minX - (f.X - rx), f.X + rx - maxX), Math.Max(minZ - (f.Z - rz), f.Z + rz - maxZ));
                if (!(beyond <= AssetFoundation.MaxReachMetres))
                {
                    // TRANSLATORS: An asset check message in the asset checks. {0} is the number of the foundation in its list; {1} and {2} are lengths
                    add(CheckSeverity.Warning, "foundations", T("Foundation {0} reaches {1} beyond the structure, more than the usual {2}; check its position.",
                        i + 1, Metres(beyond), Metres(AssetFoundation.MaxReachMetres)));
                }
            }
        }

        static string Long(ModelUnits u) => u switch
        {
            // TRANSLATORS: "centimetres": An asset check message in the asset checks. Short text: keep the translation short too
            ModelUnits.Centimetres => T("centimetres"),
            // TRANSLATORS: "millimetres": An asset check message in the asset checks. Short text: keep the translation short too
            ModelUnits.Millimetres => T("millimetres"),
            // TRANSLATORS: "inches": An asset check message in the asset checks. Short text: keep the translation short too
            ModelUnits.Inches => T("inches"),
            // TRANSLATORS: "feet": An asset check message in the asset checks. Short text: keep the translation short too
            ModelUnits.Feet => T("feet"),
            // TRANSLATORS: "metres": An asset check message in the asset checks. Short text: keep the translation short too
            _ => T("metres"),
        };

        /// <summary>Whether a text is a full asset id, &lt;package id&gt;/&lt;asset id&gt;, both parts given.</summary>
        public static bool IsFullId(string id)
        {
            if (string.IsNullOrEmpty(id)) return false;
            int slash = id.IndexOf('/');
            return slash > 0 && slash < id.Length - 1 && id.IndexOf('/', slash + 1) < 0 && id.Trim() == id;
        }

        /// <summary>
        /// The checks of an asset's <c>stands_in_for</c> that need the other
        /// packages (issue #977): each asset it names, when loaded
        /// (<paramref name="find"/> gives its definition by full id, null when
        /// it is not), must be a located asset, not itself; and a warning when
        /// the two stand more than <see cref="AssetLocation.StandInWarnMetres"/>
        /// apart. An asset not loaded is fine: there is nothing to stand in for.
        /// </summary>
        public static List<CheckResult> StandIns(AssetDefinition asset, string fullId, Func<string, AssetDefinition> find)
        {
            var results = new List<CheckResult>();
            AssetLocation l = asset?.Location;
            if (l == null || find == null) return results;
            foreach (string named in l.StandsInFor)
            {
                if (named == fullId)
                {
                    results.Add(new CheckResult(CheckSeverity.Error, "stands-in", T("An asset cannot stand in for itself.")));
                    continue;
                }

                AssetDefinition other = find(named);
                if (other == null) continue;
                if (other.Location == null || !other.Location.IsValid)
                {
                    // TRANSLATORS: an asset check; {0} is an asset's full id, such as core.landmarks-portugal/torre-vasco-da-gama.
                    results.Add(new CheckResult(CheckSeverity.Error, "stands-in", T("{0} has no real-world location: only a located asset can be stood in for.", named)));
                    continue;
                }

                double apart = l.IsValid ? l.MetresTo(other.Location) : 0;
                if (apart > AssetLocation.StandInWarnMetres)
                {
                    // TRANSLATORS: an asset check; {0} is a distance such as "2,226 m", {1} an asset's full id.
                    results.Add(new CheckResult(CheckSeverity.Warning, "stands-in", T("It stands {0} from {1}, which it stands in for. Is its location right?", Metres(apart), named)));
                }
            }

            return results;
        }

        static string T([Localised] string english) => Translations.T(english);
        static string T([Localised] string englishFormat, params object[] args) => Translations.T(englishFormat, args);

        /// <summary>A length in metres to the centimetre: the asset editor always works in true metres.</summary>
        public static string Metres(double m) =>
            Translations.TC(DisplayUnits.UnitContext, "{0} m", m.ToString(Math.Abs(m) >= 100 ? "#,0" : "#,0.##", Translations.Culture));

        public static string Area(double m2) =>
            Translations.TC(DisplayUnits.UnitContext, "{0} m²", m2.ToString(m2 >= 100 ? "#,0" : "#,0.#", Translations.Culture));

        /// <summary>Whether a vehicle draws power from overhead wires or a third rail, first or second (#932).</summary>
        public static bool TakesWireOrRail(VehicleSpec s) =>
            s != null && (s.Primary == EnergySource.OverheadWire || s.Primary == EnergySource.ThirdRail ||
                          s.Secondary == EnergySource.OverheadWire || s.Secondary == EnergySource.ThirdRail);
    }
}
