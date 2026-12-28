using System;
using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The track at a freight yard as its trains find it (#919): the gauge and
    /// power of the main-line or commuter track nearest it, or (#1228) a vacuum
    /// tube, whose own container trains work the yard (<see cref="Kind"/>). A
    /// yard with no track near it is taken as unwired track of the rules'
    /// main-line gauge.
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

        /// <summary>
        /// The kind of track (#1228): <see cref="RailKind.Heavy"/> for main-line and
        /// commuter track, else track whose freight trains are its own
        /// (<see cref="TrainRoutes.OwnFreightTrack"/>: a vacuum tube).
        /// </summary>
        public readonly RailKind Kind;

        /// <summary>Whether it is track with freight trains of its own (#1228: a vacuum tube), where gauge and power are the guideway's.</summary>
        public bool OwnTrains => TrainRoutes.OwnFreightTrack(Kind);

        /// <summary>The narrowest and widest gauge a yard may be set to, millimetres.</summary>
        public const int MinGaugeMm = 300, MaxGaugeMm = 3000;

        public YardTrack(int gaugeMm, bool wired, bool thirdRail, PowerSystem power = default, RailKind kind = RailKind.Heavy)
        {
            GaugeMm = gaugeMm;
            Wired = wired;
            ThirdRail = thirdRail;
            Power = wired || thirdRail ? power : default;
            Kind = TrainRoutes.OwnFreightTrack(kind) ? kind : RailKind.Heavy;
        }

        /// <summary>Unwired track of the rules' main-line gauge: what a yard with no track near it offers.</summary>
        public static YardTrack Unwired(RailRules rules) => new YardTrack((rules ?? RailRules.Current).Kind(RailKind.Heavy).GaugeMm, false, false);

        public bool Equals(YardTrack other) => GaugeMm == other.GaugeMm && Wired == other.Wired && ThirdRail == other.ThirdRail && Power == other.Power && Kind == other.Kind;

        public override bool Equals(object obj) => obj is YardTrack other && Equals(other);

        public override int GetHashCode() => ((GaugeMm * 4 + (Wired ? 2 : 0) + (ThirdRail ? 1 : 0)) * 31 + Power.GetHashCode()) * 31 + (int)Kind;

        public override string ToString() => $"{GaugeMm} mm{(Wired ? ", wired" : string.Empty)}{(ThirdRail ? ", third rail" : string.Empty)}{(Power.IsNone ? string.Empty : ", " + Power)}" +
                                             (Kind == RailKind.Heavy ? string.Empty : ", " + Kind.Key());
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
    /// two asset ids, so every machine makes the same one. A locomotive with a
    /// cab at each end of its train (<c>end_cars = 2</c>, #1228: a vacuum tube's
    /// container train) runs one at each end of its wagons, so the train just
    /// reverses at a terminus (<see cref="TwoEnded"/>). Stock built for a vacuum
    /// tube (<see cref="TrainRoutes.FreightKind"/>) works only yards on one, and
    /// ordinary stock only yards on main-line or commuter track (<see cref="OnTrack"/>).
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

        /// <summary>
        /// Whether freight stock stands on a yard's track (#1228): it is built for
        /// that kind of track (<see cref="TrainRoutes.FreightKind"/>: a vacuum tube's
        /// stock for a tube, the rest for main-line track), and on its gauge, unless
        /// the track is a guideway of its own that carries whatever is built for it.
        /// </summary>
        public static bool OnTrack(AssetDefinition a, YardTrack track) =>
            a != null && TrainRoutes.FreightKind(a.Spec) == track.Kind && (track.OwnTrains || OnGauge(a, track.GaugeMm));

        /// <summary>Whether a locomotive may work a yard on <paramref name="track"/>: its kind of track and gauge (<see cref="OnTrack"/>), and its power (wire or third rail at a system it takes, or its own diesel).</summary>
        public static bool Fits(AssetDefinition loco, YardTrack track)
        {
            if (!IsLocomotive(loco) || !OnTrack(loco, track)) return false;
            TransitVehicleType probe = TransitVehicleCatalog.FromSpec("probe", loco.Name, TransitMode.Freight, "probe/" + loco.Id, loco.Spec);
            return TrainRoutes.CanRun(probe, track.GaugeMm, (byte)(track.Kind + 1), track.GaugeMm, track.Wired, track.ThirdRail, false, track.Power);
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

        /// <summary>The freight wagons a yard on main-line track of <paramref name="gaugeMm"/> may choose: loaded, on sale, on its gauge; by full id.</summary>
        public static List<CatalogAsset> Wagons(AssetCatalog catalog, int gaugeMm, long? calendarMs = null) =>
            Wagons(catalog, new YardTrack(gaugeMm, false, false), calendarMs);

        /// <summary>The freight wagons a yard on <paramref name="track"/> may choose: loaded, on sale, standing on it (<see cref="OnTrack"/>); by full id.</summary>
        public static List<CatalogAsset> Wagons(AssetCatalog catalog, YardTrack track, long? calendarMs = null)
        {
            var list = new List<CatalogAsset>();
            if (catalog == null) return list;
            foreach (CatalogAsset a in catalog.Vehicles)
            {
                // Wagons lorries drive onto with their drivers (#1363) are a rolling road's, never a yard's.
                if (IsWagon(a.Definition) && a.Definition.Spec.CarriesVehicles.Length == 0 && OnTrack(a.Definition, track) && OnSale(a, calendarMs)) list.Add(a);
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
            CargoClass.Livestock => "livestock",
            _ => string.Empty,
        };

        /// <summary>The package of wagons for everywhere (#1363): what the game takes only where no other package has one.</summary>
        public const string GeneralPack = "core.freight-parts";

        /// <summary>
        /// Whether the game, choosing stock by itself, takes <paramref name="a"/> before <paramref name="b"/> (#1365): what is made
        /// for the map's country (<see cref="Regions.ActiveRegions.IsOfCountry"/>), then what is the active regions' own (as for
        /// lorries; not where every region is active), then other stock, then that of <see cref="GeneralPack"/>; by full id among equals.
        /// </summary>
        public static bool ComesBefore(CatalogAsset a, CatalogAsset b)
        {
            int x = Rank(a), y = Rank(b);
            return x != y ? x < y : string.CompareOrdinal(a.FullId, b.FullId) < 0;
        }

        static int Rank(CatalogAsset a)
        {
            if (Regions.ActiveRegions.IsOfCountry(a.Definition)) return 0;
            if (Regions.ActiveRegions.PreferTagged && Regions.ActiveRegions.IsOwn(a.Definition)) return 1;
            return a.Package?.Id == GeneralPack ? 3 : 2;
        }

        static CatalogAsset FirstOf(List<CatalogAsset> stock, Func<CatalogAsset, bool> fits)
        {
            CatalogAsset first = null;
            foreach (CatalogAsset a in stock)
            {
                if (fits(a) && (first == null || ComesBefore(a, first))) first = a;
            }

            return first;
        }

        /// <summary>
        /// The wagon a yard on a <paramref name="gaugeMm"/> track takes for goods of
        /// <paramref name="cargoKind"/> (#939): of the wagons it may choose
        /// (<see cref="Wagons"/>), the first (<see cref="ComesBefore"/>) that carries that kind (the
        /// stanchion wagon for timber); null when none does.
        /// </summary>
        public static CatalogAsset WagonFor(AssetCatalog catalog, int gaugeMm, string cargoKind, long? calendarMs = null) =>
            WagonFor(catalog, new YardTrack(gaugeMm, false, false), cargoKind, calendarMs);

        /// <summary>The same for a yard on <paramref name="track"/> (#1228: a vacuum tube's yard takes only its own wagons).</summary>
        public static CatalogAsset WagonFor(AssetCatalog catalog, YardTrack track, string cargoKind, long? calendarMs = null)
        {
            if (string.IsNullOrEmpty(cargoKind)) return null;
            return FirstOf(Wagons(catalog, track, calendarMs), a => a.Definition.Spec.CargoKind == cargoKind);
        }

        /// <summary>
        /// The wagon a yard takes for goods of a class (#1363): the first (<see cref="ComesBefore"/>) that carries it
        /// (<see cref="StockClasses.Fits"/>: a food-grade tank for food liquids, and for them alone); null when none does.
        /// </summary>
        public static CatalogAsset WagonFor(AssetCatalog catalog, YardTrack track, StockClass stock, long? calendarMs = null)
        {
            if (stock == StockClass.None) return null;
            return FirstOf(Wagons(catalog, track, calendarMs), a => StockClasses.Fits(stock, a.Definition.Spec));
        }

        /// <summary>The wagon of a rolling road on <paramref name="track"/> (#1363): the first (<see cref="ComesBefore"/>) that lorries drive onto; null when there is none.</summary>
        public static CatalogAsset RollingRoadWagon(AssetCatalog catalog, YardTrack track, long? calendarMs = null)
        {
            CatalogAsset first = null;
            foreach (CatalogAsset a in catalog?.Vehicles ?? (IReadOnlyList<CatalogAsset>)Array.Empty<CatalogAsset>())
            {
                if (!IsWagon(a.Definition) || !OnTrack(a.Definition, track) || !OnSale(a, calendarMs)) continue;
                if (!Array.Exists(a.Definition.Spec.CarriesVehicles, w => ShuttlePlaces.Parse(w) == ShuttleVehicle.Lorry)) continue;
                if (first == null || ComesBefore(a, first)) first = a;
            }

            return first;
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
            CatalogAsset wagon = WagonFor(catalog, track, "timber", calendarMs);
            if (wagon == null) return null;
            return wagon.FullId == chosenWagons ? null : Make(LocomotiveFor(catalog, track, wagon, chosenLocomotive, calendarMs), wagon);
        }

        /// <summary>
        /// The locomotive the game puts before a wagon on <paramref name="track"/>: the player's when it fits the track, else the
        /// first that fits from the wagon's own package, else the first that fits (<see cref="ComesBefore"/>); null when none does.
        /// </summary>
        public static CatalogAsset LocomotiveFor(AssetCatalog catalog, YardTrack track, CatalogAsset wagon, string chosenLocomotive, long? calendarMs = null)
        {
            if (catalog == null || wagon == null) return null;
            CatalogAsset chosen = string.IsNullOrEmpty(chosenLocomotive) ? null : catalog.Find(chosenLocomotive);
            if (chosen != null && Fits(chosen.Definition, track)) return chosen;
            List<CatalogAsset> locos = Locomotives(catalog, track, calendarMs);
            foreach (CatalogAsset l in locos)
            {
                if (l.Package != null && wagon.Package != null && l.Package.Id == wagon.Package.Id) return l;
            }

            return FirstOf(locos, _ => true);
        }

        /// <summary>
        /// A player's choice of train at a drawn terminal as it is kept (#1363): the full ids of the locomotive and of the
        /// wagon with a bar between them; empty when the game chooses.
        /// </summary>
        public static string ChoiceText(string locomotive, string wagon) =>
            string.IsNullOrEmpty(locomotive) || string.IsNullOrEmpty(wagon) ? string.Empty : locomotive + "|" + wagon;

        /// <summary>The two ids of a <see cref="ChoiceText"/>; false, with both null, for no choice or a text that is none.</summary>
        public static bool TryChoice(string text, out string locomotive, out string wagon)
        {
            locomotive = wagon = null;
            int bar = text == null ? -1 : text.IndexOf('|');
            if (bar <= 0 || bar == text.Length - 1 || text.IndexOf('|', bar + 1) >= 0) return false;
            locomotive = text.Substring(0, bar);
            wagon = text.Substring(bar + 1);
            return true;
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
            if (TrainRoutes.FreightKind(loco.Definition.Spec) != track.Kind || TrainRoutes.FreightKind(wagon.Definition.Spec) != track.Kind)
            {
                return track.OwnTrains
                    ? Translations.Mark("Only stock built for the vacuum tube works a yard on one.")
                    : Translations.Mark("Stock built for a vacuum tube works only yards on one.");
            }

            if (!OnTrack(loco.Definition, track) || !OnTrack(wagon.Definition, track)) return Translations.Mark("That stock is not built for the yard's gauge.");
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
            return OnTrack(wagon.Definition, track) && Fits(loco.Definition, track);
        }

        /// <summary>
        /// The type id of a train of this locomotive and these wagons: <see cref="IdPrefix"/> and a 64-bit hash of both ids, in
        /// hex; with a number of wagons (#1363), of the number too. 0 is the locomotive's usual number
        /// (<see cref="WagonsBehind"/>), as <see cref="Make"/> gives it.
        /// </summary>
        public static string TypeIdOf(string locomotive, string wagons, int count = 0)
        {
            if (string.IsNullOrEmpty(locomotive) || string.IsNullOrEmpty(wagons)) return RailFreight.TypeId;
            return IdPrefix + Hash(locomotive + "|" + wagons + (count > 0 ? "|" + count.ToString(CultureInfo.InvariantCulture) : string.Empty));
        }

        static string Hash(string text)
        {
            // FNV-1a over the UTF-16 code units: the same on every machine and every run.
            ulong h = 14695981039346656037UL;
            foreach (char c in text)
            {
                h ^= c;
                h *= 1099511628211UL;
            }

            return h.ToString("x16", CultureInfo.InvariantCulture);
        }

        static readonly Dictionary<string, TransitVehicleType> s_Made = new Dictionary<string, TransitVehicleType>(StringComparer.Ordinal);

        // Mixed trains (#1364) are made up anew at every call, so only those a train still is are kept.
        static readonly Dictionary<string, WeakReference<TransitVehicleType>> s_Mixed = new Dictionary<string, WeakReference<TransitVehicleType>>(StringComparer.Ordinal);
        const int MixedKept = 256;
        static int s_TrimAt = MixedKept;

        /// <summary>Type ids of mixed trains start with this (<see cref="MakeMixed"/>).</summary>
        public const string MixedPrefix = IdPrefix + "mixed:";

        /// <summary>A chosen freight train made so far (<see cref="Make"/>), or a mixed one in use (<see cref="MakeMixed"/>), by type id; null when none.</summary>
        public static TransitVehicleType Find(string id)
        {
            if (id == null) return null;
            if (s_Made.TryGetValue(id, out TransitVehicleType t)) return t;
            return s_Mixed.TryGetValue(id, out WeakReference<TransitVehicleType> mixed) && mixed.TryGetTarget(out t) ? t : null;
        }

        /// <summary>Forgets the trains made (the asset catalog changed; tests).</summary>
        public static void Clear()
        {
            s_Made.Clear();
            s_Mixed.Clear();
            s_TrimAt = MixedKept;
        }

        /// <summary>
        /// Whether a freight locomotive runs one at each end of its wagons (#1228):
        /// its usual train has two end cars (<c>end_cars = 2</c>) and wagons between
        /// them, as a vacuum tube's container train has a power capsule at each end.
        /// Such a train reverses at a terminus with no run-round, as a multiple unit does.
        /// </summary>
        public static bool TwoEnded(AssetDefinition loco) => loco != null && loco.Spec.EndCars == 2 && loco.Spec.TrainCars > 2;

        /// <summary>Locomotives in a train of this one: two for a two-ended train (<see cref="TwoEnded"/>), else one.</summary>
        public static int LocomotivesOf(AssetDefinition loco) => TwoEnded(loco) ? 2 : 1;

        /// <summary>Wagons behind a locomotive: its usual train's (<c>train_cars</c> less the locomotive, or both of a two-ended train's), else <see cref="RailFreight.Wagons"/>.</summary>
        public static int WagonsBehind(AssetDefinition loco) => loco != null && loco.Spec.TrainCars > 1 ? loco.Spec.TrainCars - LocomotivesOf(loco) : RailFreight.Wagons;

        /// <summary>
        /// The train a yard on <paramref name="track"/> sends when the player chose none
        /// (#1228): on a vacuum tube, its own container train, the first locomotive
        /// that fits (by full id) with its usual wagons when they stand on the track,
        /// else the first wagons that do; null on main-line track, where the container
        /// train (<see cref="RailFreight.Train"/>) goes, and when no stock fits.
        /// </summary>
        public static TransitVehicleType DefaultTrain(AssetCatalog catalog, YardTrack track, long? calendarMs = null)
        {
            if (catalog == null || !track.OwnTrains) return null;
            List<CatalogAsset> wagons = Wagons(catalog, track, calendarMs);
            if (wagons.Count == 0) return null;
            foreach (CatalogAsset loco in Locomotives(catalog, track, calendarMs))
            {
                string own = loco.Package != null && loco.Definition.Spec.MiddleCar.Length > 0 ? AssetDefinition.FullId(loco.Package.Id, loco.Definition.Spec.MiddleCar) : null;
                CatalogAsset usual = own == null ? null : wagons.Find(w => w.FullId == own);
                if (usual != null) return Make(loco, usual);
            }

            List<CatalogAsset> locos = Locomotives(catalog, track, calendarMs);
            return locos.Count > 0 ? Make(locos[0], wagons[0]) : null;
        }

        /// <summary>
        /// The freight train of a locomotive and its wagons: the consist's masses,
        /// prices, upkeep and energy (each locomotive's), its length, the lower top
        /// speed of the two and of <see cref="RailFreight.MaxSpeedKmh"/>, and the
        /// wagons' payload. A two-ended locomotive (<see cref="TwoEnded"/>, #1228)
        /// is at each end, its wagons between; stock on track of its own (a vacuum
        /// tube, <see cref="TrainRoutes.OwnFreightTrack"/>) shares it with no
        /// passenger train, so it keeps its own top speed. Made once for each pair
        /// and kept for <see cref="Find"/>. <paramref name="count"/> wagons (#1363), or 0 for the
        /// locomotive's usual number; that number itself gives the same train.
        /// </summary>
        public static TransitVehicleType Make(CatalogAsset loco, CatalogAsset wagon, int count = 0)
        {
            if (loco == null || wagon == null) return null;
            count = Math.Min(count, RailFreight.MaxWagons);
            if (count <= 0 || count == WagonsBehind(loco.Definition)) count = 0;
            string id = TypeIdOf(loco.FullId, wagon.FullId, count);
            if (s_Made.TryGetValue(id, out TransitVehicleType made)) return made;

            int wagons = count > 0 ? count : WagonsBehind(loco.Definition);
            return s_Made[id] = Consist(id, loco, new[] { (wagon, wagons) });
        }

        /// <summary>
        /// A freight train with wagons of several classes (#1364), in the order given; a class named twice has its wagons
        /// together. With one class it is the train <see cref="Make"/> gives. Null without a locomotive or a wagon. Its id is a
        /// hash of all it is made up of, so every machine makes the same one; <see cref="Find"/> knows it as long as it is in use.
        /// </summary>
        public static TransitVehicleType MakeMixed(CatalogAsset loco, IReadOnlyList<(StockClass stock, CatalogAsset wagon, int wagons)> groups)
        {
            if (loco == null || groups == null) return null;
            var list = new List<(StockClass stock, CatalogAsset wagon, int wagons)>();
            int room = RailFreight.MaxWagons;
            foreach ((StockClass stock, CatalogAsset wagon, int wagons) in groups)
            {
                int its = Math.Min(wagons, room);
                if (wagon == null || its <= 0) continue;
                room -= its;
                int had = list.FindIndex(g => g.stock == stock);
                if (had >= 0) list[had] = (stock, list[had].wagon, list[had].wagons + its);
                else list.Add((stock, wagon, its));
            }

            if (list.Count == 0) return null;
            if (list.Count == 1) return Make(loco, list[0].wagon, list[0].wagons);
            var parts = new List<string>();
            foreach ((StockClass stock, CatalogAsset wagon, int wagons) in list) parts.Add(string.Join("|", ((int)stock).ToString(CultureInfo.InvariantCulture), wagon.FullId, wagons.ToString(CultureInfo.InvariantCulture)));
            string id = MixedPrefix + Hash(loco.FullId + "|" + string.Join("|", parts));
            if (s_Mixed.TryGetValue(id, out WeakReference<TransitVehicleType> known) && known.TryGetTarget(out TransitVehicleType made)) return made;

            TransitVehicleType t = Consist(id, loco, list.ConvertAll(g => (g.wagon, g.wagons)));
            t.WagonGroups = list.ConvertAll(g => new WagonGroup(g.stock, g.wagon.FullId, g.wagons, PayloadKg(g.wagon.Definition))).ToArray();
            if (s_Mixed.Count >= s_TrimAt)
            {
                foreach (string gone in new List<string>(s_Mixed.Keys))
                {
                    if (!s_Mixed[gone].TryGetTarget(out _)) s_Mixed.Remove(gone);
                }

                s_TrimAt = Math.Max(MixedKept, 2 * s_Mixed.Count);
            }

            s_Mixed[id] = new WeakReference<TransitVehicleType>(t);
            return t;
        }

        /// <summary>What a wagon carries when full, kilograms.</summary>
        public static long PayloadKg(AssetDefinition wagon) => (long)Math.Round(wagon.CargoTonnes * 1000.0);

        // The locomotive, or both of a two-ended train's, and its wagons: every sum over the whole train.
        static TransitVehicleType Consist(string id, CatalogAsset loco, IReadOnlyList<(CatalogAsset wagon, int count)> behind)
        {
            AssetDefinition l = loco.Definition, first = behind[0].wagon.Definition;
            int locos = LocomotivesOf(l), wagons = 0;
            VehicleSpec s = l.Spec.Clone();
            s.Seats = 0;
            s.Standing = 0;
            s.WheelchairSpaces = 0;
            s.Doors = 0;
            s.Crew = Math.Max(1, l.Spec.Crew);
            s.EmptyMassTonnes = l.Spec.EmptyMassTonnes * locos;
            s.GrossMassTonnes = l.Spec.GrossMassTonnes * locos;
            s.Axles = l.Spec.Axles * locos;
            s.PriceEuros = l.Spec.PriceEuros * locos;
            s.MaintenanceEurosPerKm = l.Spec.MaintenanceEurosPerKm * locos;
            s.MaintenanceEurosPerYear = l.Spec.MaintenanceEurosPerYear * locos;
            double metres = l.DepthMetres * locos, slowest = l.MaxSpeedKmh;
            long cargo = 0;
            foreach ((CatalogAsset wagon, int count) in behind)
            {
                AssetDefinition w = wagon.Definition;
                wagons += count;
                s.EmptyMassTonnes += w.Spec.EmptyMassTonnes * count;
                s.GrossMassTonnes += w.Spec.GrossMassTonnes * count;
                s.Axles += w.Spec.Axles * count;
                s.PriceEuros += w.Spec.PriceEuros * count;
                s.MaintenanceEurosPerKm += w.Spec.MaintenanceEurosPerKm * count;
                s.MaintenanceEurosPerYear += w.Spec.MaintenanceEurosPerYear * count;
                metres += w.DepthMetres * count;
                slowest = Math.Min(slowest, w.MaxSpeedKmh);
                cargo += PayloadKg(w) * count;
            }

            // Each locomotive draws its own energy a kilometre, as it costs its own price (#1373); wagons draw none.
            s.PrimaryPerKm = l.Spec.PrimaryPerKm * locos;
            s.SecondaryPerKm = l.Spec.SecondaryPerKm * locos;
            s.Co2GramsPerKm = l.Spec.Co2GramsPerKm * locos;
            s.NoxGramsPerKm = l.Spec.NoxGramsPerKm * locos;
            s.ParticulatesMgPerKm = l.Spec.ParticulatesMgPerKm * locos;

            TransitVehicleType t = TransitVehicleCatalog.FromSpec(id, l.Name, TransitMode.Freight, loco.FullId, s);
            t.Cars = wagons + locos;
            t.EndCars = locos;
            t.MiddleAssetId = behind[0].wagon.FullId;
            t.LengthMetres = (float)metres;
            float top = (float)slowest;
            t.MaxSpeedKmh = TrainRoutes.OwnFreightTrack(TrainRoutes.FreightKind(l.Spec)) ? top : Math.Min(RailFreight.MaxSpeedKmh, top);
            t.CargoKg = cargo;
            t.CargoKind = first.Spec.CargoKind ?? string.Empty;
            t.WagonKg = cargo / wagons;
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

        /// <summary>The same for the wagons of one group of a mixed train (#1364): each class is worked its own way.</summary>
        public static int SecondsPerWagon(AssetCatalog catalog, in WagonGroup group, int yardSecondsPerWagon, RailRules rules = null)
        {
            string kind = catalog?.Find(group.Wagon)?.Definition.Spec.CargoKind;
            return RailFreight.SecondsPerWagonOf((rules ?? RailRules.Current).HandlingOf(string.IsNullOrEmpty(kind) ? "container" : kind), group.WagonKg, yardSecondsPerWagon);
        }

        /// <summary>The cargo kind a freight train's wagons carry: theirs, else containers (the container train).</summary>
        public static string CargoKindOf(TransitVehicleType type) =>
            type != null && !string.IsNullOrEmpty(type.CargoKind) ? type.CargoKind : "container";

        /// <summary>Kilograms each wagon of a freight train carries: its wagons', else the container wagon's.</summary>
        public static long WagonKg(TransitVehicleType type) => type != null && type.WagonKg > 0 ? type.WagonKg : RailFreight.KgPerWagon;

        /// <summary>Kilograms of goods a freight train carries when full: its own payload, else the container train's.</summary>
        public static long CargoKg(TransitVehicleType type) => type != null && type.CargoKg > 0 ? type.CargoKg : RailFreight.TrainKg;
    }
}
