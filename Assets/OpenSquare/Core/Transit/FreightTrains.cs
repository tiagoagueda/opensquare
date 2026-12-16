using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The track at a freight yard as its trains find it (#919): the gauge and
    /// power of the main-line or commuter track nearest it. A yard with no
    /// track near it is taken as unwired track of the rules' main-line gauge.
    /// </summary>
    public readonly struct YardTrack : IEquatable<YardTrack>
    {
        public readonly int GaugeMm;
        public readonly bool Wired;
        public readonly bool ThirdRail;

        /// <summary>
        /// The power system of its wire or third rail (#823), as the track near
        /// the yard has it; none where it is not known (a yard the player set,
        /// whose track is saved without it): any locomotive of the supply fits.
        /// </summary>
        public readonly PowerSystem Power;

        /// <summary>The narrowest and widest gauge a yard may be set to, millimetres.</summary>
        public const int MinGaugeMm = 300, MaxGaugeMm = 3000;

        public YardTrack(int gaugeMm, bool wired, bool thirdRail, PowerSystem power = default)
        {
            GaugeMm = gaugeMm;
            Wired = wired;
            ThirdRail = thirdRail;
            Power = wired || thirdRail ? power : default;
        }

        /// <summary>Unwired track of the rules' main-line gauge: what a yard with no track near it offers.</summary>
        public static YardTrack Unwired(RailRules rules) => new YardTrack((rules ?? RailRules.Current).Kind(RailKind.Heavy).GaugeMm, false, false);

        public bool Equals(YardTrack other) => GaugeMm == other.GaugeMm && Wired == other.Wired && ThirdRail == other.ThirdRail && Power == other.Power;

        public override bool Equals(object obj) => obj is YardTrack other && Equals(other);

        public override int GetHashCode() => (GaugeMm * 4 + (Wired ? 2 : 0) + (ThirdRail ? 1 : 0)) * 31 + Power.GetHashCode();

        public override string ToString() => $"{GaugeMm} mm{(Wired ? ", wired" : string.Empty)}{(ThirdRail ? ", third rail" : string.Empty)}{(Power.IsNone ? string.Empty : ", " + Power)}";
    }

    /// <summary>
    /// The train a freight yard sends out (#919): by default the base game's
    /// container train (<see cref="RailFreight.Train"/>); the player may pick a
    /// freight locomotive and a kind of wagon instead, from the loaded stock
    /// that fits the yard's track (<see cref="Locomotives"/>, <see cref="Wagons"/>).
    /// The train is the locomotive and as many of the wagons as its usual
    /// train has (<see cref="VehicleSpec.TrainCars"/>, else
    /// <see cref="RailFreight.Wagons"/>), and carries their payload
    /// (<see cref="TransitVehicleType.CargoKg"/>). Its type id is a hash of the
    /// two asset ids, so every machine makes the same one.
    /// </summary>
    public static class FreightTrains
    {
        /// <summary>The longest asset id a choice may name, UTF-8 bytes (a package id, a slash and an asset id).</summary>
        public const int MaxIdBytes = 256;

        /// <summary>Whether a string may be a chosen asset id: not empty, at most <see cref="MaxIdBytes"/>.</summary>
        public static bool ValidId(string id) => !string.IsNullOrEmpty(id) && System.Text.Encoding.UTF8.GetByteCount(id) <= MaxIdBytes;

        /// <summary>Type ids of chosen freight trains start with this.</summary>
        public const string IdPrefix = "freight:";

        /// <summary>The freight transit system's id, which freight stock names (<c>system = "freight"</c>).</summary>
        public const string SystemId = "freight";

        /// <summary>A freight locomotive: a powered rail vehicle of the freight system.</summary>
        public static bool IsLocomotive(AssetDefinition a) =>
            a != null && a.Mode == VehicleMode.Rail && a.Spec.SystemId == SystemId && a.Role == "locomotive" && a.Spec.PowerKw > 0;

        /// <summary>A freight wagon: a hauled rail vehicle of the freight system that carries goods.</summary>
        public static bool IsWagon(AssetDefinition a) =>
            a != null && a.Mode == VehicleMode.Rail && a.Spec.SystemId == SystemId && a.Role == "wagon" && a.CargoTonnes > 0;

        /// <summary>Whether a rail vehicle stands on a gauge: its own, or the second of a variable-gauge one, or one of their family (#1151).</summary>
        public static bool OnGauge(AssetDefinition a, int gaugeMm) =>
            a != null && gaugeMm > 0 && (RailRules.Current.GaugesWork(a.Spec.GaugeMm, gaugeMm) || (a.Spec.SecondGaugeMm > 0 && RailRules.Current.GaugesWork(a.Spec.SecondGaugeMm, gaugeMm)));

        /// <summary>
        /// The gauges a player may set a freight yard to (#919): those of the rules'
        /// main lines and commuter lines, the main lines' first, in the rules' order.
        /// </summary>
        public static List<int> YardGauges(RailRules rules)
        {
            rules ??= RailRules.Current;
            var list = new List<int>();
            foreach (RailKind kind in new[] { RailKind.Heavy, RailKind.Commuter })
            {
                foreach (int g in rules.GaugesOf(kind))
                {
                    if (g >= YardTrack.MinGaugeMm && g <= YardTrack.MaxGaugeMm && !list.Contains(g)) list.Add(g);
                }
            }

            return list;
        }

        /// <summary>Whether a locomotive may work a yard on <paramref name="track"/>: its gauge, and its power (wire or third rail at a system it takes, or its own diesel).</summary>
        public static bool Fits(AssetDefinition loco, YardTrack track)
        {
            if (!IsLocomotive(loco) || !OnGauge(loco, track.GaugeMm)) return false;
            TransitVehicleType probe = TransitVehicleCatalog.FromSpec("probe", loco.Name, TransitMode.Freight, "probe/" + loco.Id, loco.Spec);
            return TrainRoutes.CanRun(probe, track.GaugeMm, (byte)(RailKind.Heavy + 1), track.GaugeMm, track.Wired, track.ThirdRail, false, track.Power);
        }

        /// <summary>
        /// The freight locomotives a yard on <paramref name="track"/> may choose:
        /// loaded, on sale at <paramref name="calendarMs"/> (null: any date), fitting
        /// its gauge and power; by full id, so every machine lists them alike.
        /// </summary>
        public static List<CatalogAsset> Locomotives(AssetCatalog catalog, YardTrack track, long? calendarMs = null)
        {
            var list = new List<CatalogAsset>();
            if (catalog == null) return list;
            foreach (CatalogAsset a in catalog.Vehicles)
            {
                if (Fits(a.Definition, track) && OnSale(a, calendarMs)) list.Add(a);
            }

            list.Sort((x, y) => string.CompareOrdinal(x.FullId, y.FullId));
            return list;
        }

        /// <summary>The freight wagons a yard on a <paramref name="gaugeMm"/> track may choose: loaded, on sale, on its gauge; by full id.</summary>
        public static List<CatalogAsset> Wagons(AssetCatalog catalog, int gaugeMm, long? calendarMs = null)
        {
            var list = new List<CatalogAsset>();
            if (catalog == null) return list;
            foreach (CatalogAsset a in catalog.Vehicles)
            {
                if (IsWagon(a.Definition) && OnGauge(a.Definition, gaugeMm) && OnSale(a, calendarMs)) list.Add(a);
            }

            list.Sort((x, y) => string.CompareOrdinal(x.FullId, y.FullId));
            return list;
        }

        /// <summary>
        /// The cargo kind of the wagons that carry goods of <paramref name="cargo"/>
        /// (<see cref="VehicleSpec.CargoKinds"/>): logs and lumber timber (#939), loose
        /// solids bulk, cold goods chilled, and so on; empty for services.
        /// </summary>
        public static string CargoKindOf(CargoClass cargo) => cargo switch
        {
            CargoClass.Bulk => "bulk",
            CargoClass.Liquid => "liquid",
            CargoClass.Gas => "gas",
            CargoClass.General => "general",
            CargoClass.Refrigerated => "chilled",
            CargoClass.Vehicles => "vehicles",
            CargoClass.Timber => "timber",
            _ => string.Empty,
        };

        /// <summary>
        /// The wagon a yard on a <paramref name="gaugeMm"/> track takes for goods of
        /// <paramref name="cargoKind"/> (#939): of the wagons it may choose
        /// (<see cref="Wagons"/>), the first by full id that carries that kind (the
        /// stanchion wagon for timber); null when none does.
        /// </summary>
        public static CatalogAsset WagonFor(AssetCatalog catalog, int gaugeMm, string cargoKind, long? calendarMs = null)
        {
            if (string.IsNullOrEmpty(cargoKind)) return null;
            foreach (CatalogAsset a in Wagons(catalog, gaugeMm, calendarMs))
            {
                if (a.Definition.Spec.CargoKind == cargoKind) return a;
            }

            return null;
        }

        /// <summary>
        /// The cargo with the most kilograms waiting at a stop for a freight service
        /// (#939), ready or not; null when nothing waits there or two classes lead
        /// with the same mass.
        /// </summary>
        public static CargoClass? MostWaiting(IReadOnlyList<Consignment> waiting, int line, long stopKey)
        {
            if (waiting == null) return null;
            var kg = new Dictionary<CargoClass, long>();
            foreach (Consignment c in waiting)
            {
                if (c.Line != line || c.BoardKey != stopKey || c.MassKg <= 0) continue;
                kg.TryGetValue(c.Cargo, out long had);
                kg[c.Cargo] = had + c.MassKg;
            }

            CargoClass? most = null;
            long best = 0;
            bool tie = false;
            foreach (KeyValuePair<CargoClass, long> kv in kg)
            {
                if (kv.Value > best)
                {
                    most = kv.Key;
                    best = kv.Value;
                    tie = false;
                }
                else if (kv.Value == best)
                {
                    tie = true;
                }
            }

            return tie ? null : most;
        }

        /// <summary>
        /// Whether a yard sends its timber train (#939): timber is the largest
        /// share by mass of the goods waiting there for the service. A tie, or
        /// nothing waiting, keeps the player's train.
        /// </summary>
        public static bool SendsTimber(IReadOnlyList<Consignment> waiting, int line, long stopKey) =>
            MostWaiting(waiting, line, stopKey) == CargoClass.Timber;

        /// <summary>
        /// The goods a freight train of <paramref name="runType"/> (a run's own type,
        /// null for the line's) loads (#939): a timber train its yard made it up as,
        /// timber only, the rest waiting for the yard's own train; null, anything.
        /// </summary>
        public static CargoClass? LoadsOnly(TransitVehicleType runType) =>
            runType != null && runType.Mode == TransitMode.Freight && CargoKindOf(runType) == "timber" ? CargoClass.Timber : (CargoClass?)null;

        /// <summary>
        /// The train a yard on <paramref name="track"/> sends when most goods
        /// waiting are timber (#939): the stanchion wagon for its gauge
        /// (<see cref="WagonFor"/>) behind the locomotive the player chose when
        /// it fits the track, else the first that fits from the wagon's own
        /// package, else the first that fits. Null when no timber wagon or no
        /// locomotive is on the gauge, or when that is the player's train already.
        /// </summary>
        public static TransitVehicleType TimberTrain(AssetCatalog catalog, YardTrack track, string chosenLocomotive, string chosenWagons, long? calendarMs = null)
        {
            CatalogAsset wagon = WagonFor(catalog, track.GaugeMm, "timber", calendarMs);
            if (wagon == null) return null;
            if (wagon.FullId == chosenWagons) return null;
            CatalogAsset loco = string.IsNullOrEmpty(chosenLocomotive) ? null : catalog.Find(chosenLocomotive);
            if (loco == null || !Fits(loco.Definition, track))
            {
                loco = null;
                List<CatalogAsset> locos = Locomotives(catalog, track, calendarMs);
                foreach (CatalogAsset l in locos)
                {
                    if (l.Package != null && wagon.Package != null && l.Package.Id == wagon.Package.Id)
                    {
                        loco = l;
                        break;
                    }
                }

                if (loco == null && locos.Count > 0) loco = locos[0];
            }

            return Make(loco, wagon);
        }

        static bool OnSale(CatalogAsset a, long? calendarMs) => calendarMs == null || AssetAvailability.IsAvailable(a, calendarMs.Value);

        /// <summary>
        /// Why a yard on <paramref name="track"/> may not send out trains of this
        /// locomotive and these wagons (an English sentence, translated when shown),
        /// or null when it may. Both empty is the default container train, always allowed.
        /// </summary>
        public static string Refusal(AssetCatalog catalog, string locomotive, string wagons, YardTrack track, long? calendarMs = null)
        {
            bool noLoco = string.IsNullOrEmpty(locomotive), noWagons = string.IsNullOrEmpty(wagons);
            if (noLoco && noWagons) return null;
            if (noLoco || noWagons) return Translations.Mark("Choose both a locomotive and its wagons, or neither for the container train.");
            if (!ValidId(locomotive) || !ValidId(wagons)) return Translations.Mark("No such rolling stock is loaded.");
            CatalogAsset loco = catalog?.Find(locomotive), wagon = catalog?.Find(wagons);
            if (loco == null || wagon == null) return Translations.Mark("No such rolling stock is loaded.");
            if (!IsLocomotive(loco.Definition)) return Translations.Mark("That is not a freight locomotive.");
            if (!IsWagon(wagon.Definition)) return Translations.Mark("Those are not freight wagons.");
            if (!OnGauge(loco.Definition, track.GaugeMm) || !OnGauge(wagon.Definition, track.GaugeMm)) return Translations.Mark("That stock is not built for the yard's gauge.");
            if (!Fits(loco.Definition, track)) return Translations.Mark("That locomotive needs power the yard's track does not have.");
            if (!OnSale(loco, calendarMs) || !OnSale(wagon, calendarMs)) return Translations.Mark("That stock is not on sale now.");
            return null;
        }

        /// <summary>
        /// Whether a yard's chosen train still fits after its track changed to
        /// <paramref name="track"/> (#919): false only when its stock is loaded and
        /// its gauge or power no longer fit. Stock not loaded now, or off sale now, is kept.
        /// </summary>
        public static bool StillFits(AssetCatalog catalog, string locomotive, string wagons, YardTrack track)
        {
            CatalogAsset loco = catalog?.Find(locomotive ?? string.Empty), wagon = catalog?.Find(wagons ?? string.Empty);
            if (loco == null || wagon == null) return true;
            return OnGauge(wagon.Definition, track.GaugeMm) && Fits(loco.Definition, track);
        }

        /// <summary>The type id of a train of this locomotive and these wagons: <see cref="IdPrefix"/> and a 64-bit hash of both ids, in hex.</summary>
        public static string TypeIdOf(string locomotive, string wagons)
        {
            if (string.IsNullOrEmpty(locomotive) || string.IsNullOrEmpty(wagons)) return RailFreight.TypeId;
            // FNV-1a over the UTF-16 code units: the same on every machine and every run.
            ulong h = 14695981039346656037UL;
            foreach (char c in locomotive + "|" + wagons)
            {
                h ^= c;
                h *= 1099511628211UL;
            }

            return IdPrefix + h.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
        }

        static readonly Dictionary<string, TransitVehicleType> s_Made = new Dictionary<string, TransitVehicleType>(StringComparer.Ordinal);

        /// <summary>A chosen freight train made so far (<see cref="Make"/>), by type id; null when none.</summary>
        public static TransitVehicleType Find(string id) => id != null && s_Made.TryGetValue(id, out TransitVehicleType t) ? t : null;

        /// <summary>Forgets the trains made (the asset catalog changed; tests).</summary>
        public static void Clear() => s_Made.Clear();

        /// <summary>Wagons behind a locomotive: its usual train's (<c>train_cars</c> less the locomotive), else <see cref="RailFreight.Wagons"/>.</summary>
        public static int WagonsBehind(AssetDefinition loco) => loco != null && loco.Spec.TrainCars > 1 ? loco.Spec.TrainCars - 1 : RailFreight.Wagons;

        /// <summary>
        /// The freight train of a locomotive and its wagons: the consist's masses,
        /// prices, upkeep and energy (the locomotive's), its length, the lower top
        /// speed of the two and of <see cref="RailFreight.MaxSpeedKmh"/>, and the
        /// wagons' payload. Made once for each pair and kept for <see cref="Find"/>.
        /// </summary>
        public static TransitVehicleType Make(CatalogAsset loco, CatalogAsset wagon)
        {
            if (loco == null || wagon == null) return null;
            string id = TypeIdOf(loco.FullId, wagon.FullId);
            if (s_Made.TryGetValue(id, out TransitVehicleType made)) return made;

            AssetDefinition l = loco.Definition, w = wagon.Definition;
            int wagons = WagonsBehind(l);
            VehicleSpec s = l.Spec.Clone();
            VehicleSpec ws = w.Spec;
            s.Seats = 0;
            s.Standing = 0;
            s.WheelchairSpaces = 0;
            s.Doors = 0;
            s.Crew = Math.Max(1, l.Spec.Crew);
            s.EmptyMassTonnes = l.Spec.EmptyMassTonnes + ws.EmptyMassTonnes * wagons;
            s.GrossMassTonnes = l.Spec.GrossMassTonnes + ws.GrossMassTonnes * wagons;
            s.Axles = l.Spec.Axles + ws.Axles * wagons;
            s.PriceEuros = l.Spec.PriceEuros + ws.PriceEuros * wagons;
            s.MaintenanceEurosPerKm = l.Spec.MaintenanceEurosPerKm + ws.MaintenanceEurosPerKm * wagons;
            s.MaintenanceEurosPerYear = l.Spec.MaintenanceEurosPerYear + ws.MaintenanceEurosPerYear * wagons;

            TransitVehicleType t = TransitVehicleCatalog.FromSpec(id, l.Name, TransitMode.Freight, loco.FullId, s);
            t.Cars = wagons + 1;
            t.EndCars = 1;
            t.MiddleAssetId = wagon.FullId;
            t.LengthMetres = (float)(l.DepthMetres + w.DepthMetres * wagons);
            t.MaxSpeedKmh = (float)Math.Min(RailFreight.MaxSpeedKmh, Math.Min(l.MaxSpeedKmh, w.MaxSpeedKmh));
            t.CargoKg = (long)Math.Round(w.CargoTonnes * 1000.0) * wagons;
            t.CargoKind = ws.CargoKind ?? string.Empty;
            t.WagonKg = (long)Math.Round(w.CargoTonnes * 1000.0);
            s_Made[id] = t;
            return t;
        }

        /// <summary>
        /// Seconds each wagon of a freight train takes at a yard working at
        /// <paramref name="yardSecondsPerWagon"/> (#919): by its cargo kind's
        /// handling in the rules and its wagons' payload. The container train,
        /// or a train whose wagons say no kind, is worked as containers of 60 t.
        /// </summary>
        public static int SecondsPerWagon(TransitVehicleType type, int yardSecondsPerWagon, RailRules rules = null) =>
            RailFreight.SecondsPerWagonOf((rules ?? RailRules.Current).HandlingOf(CargoKindOf(type)), WagonKg(type), yardSecondsPerWagon);

        /// <summary>The cargo kind a freight train's wagons carry: theirs, else containers (the container train).</summary>
        public static string CargoKindOf(TransitVehicleType type) =>
            type != null && !string.IsNullOrEmpty(type.CargoKind) ? type.CargoKind : "container";

        /// <summary>Kilograms each wagon of a freight train carries: its wagons', else the container wagon's.</summary>
        public static long WagonKg(TransitVehicleType type) => type != null && type.WagonKg > 0 ? type.WagonKg : RailFreight.KgPerWagon;

        /// <summary>Kilograms of goods a freight train carries when full: its own payload, else the container train's.</summary>
        public static long CargoKg(TransitVehicleType type) => type != null && type.CargoKg > 0 ? type.CargoKg : RailFreight.TrainKg;
    }
}
