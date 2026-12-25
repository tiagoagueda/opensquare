using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>How a ground vehicle takes part (decision AG1).</summary>
    public enum GseTier : byte
    {
        /// <summary>Drives from its yard over the apron roads to the stand, stays for its task, drives back; counted, and a turn waits when none is free.</summary>
        Agent,

        /// <summary>Stands at the stand while its task runs, without driving there (power and air units, toilet and water trucks, the cleaning van, chocks and cones).</summary>
        DrawnOnly,

        /// <summary>Not in this version (air-start units, maintenance tow tractors, sweepers): named, not drawn or counted.</summary>
        Later,
    }

    /// <summary>One kind of ground support vehicle: its model, tier, pool, size, speed, price and energy (from core.vehicles-airport's asset data).</summary>
    public sealed class GseType
    {
        /// <summary>Its model's id in <see cref="Pack"/> (empty for a <see cref="GseTier.Later"/> kind without one); the electric version is the id and <c>-e</c>.</summary>
        public readonly string Id;

        public readonly string Pack;
        public readonly GseTier Tier;

        /// <summary>The pool it is counted in (<see cref="GroundPool"/>), or -1 (a trailer, a prop, or a later kind).</summary>
        public readonly int Pool;

        /// <summary>Whether it comes in an electric version (<c>&lt;id&gt;-e</c>).</summary>
        public readonly bool HasElectric;

        /// <summary>Its length (without a tow bar or trailers), metres, and its top speed, km/h.</summary>
        public readonly float LengthM;

        public readonly double SpeedKmh;

        /// <summary>What the diesel version costs, euros (the electric one 1.35 times as much), and what each burns, litres or kWh a km.</summary>
        public readonly long PriceEur;

        public readonly double LitresPerKm, KwhPerKm;

        public GseType(string id, string pack, GseTier tier, int pool, bool electric, float lengthM, double speedKmh, long priceEur, double litresPerKm, double kwhPerKm)
        {
            Id = id;
            Pack = pack;
            Tier = tier;
            Pool = pool;
            HasElectric = electric;
            LengthM = lengthM;
            SpeedKmh = speedKmh;
            PriceEur = priceEur;
            LitresPerKm = litresPerKm;
            KwhPerKm = kwhPerKm;
        }

        /// <summary>Its model, as &lt;package&gt;/&lt;asset&gt;: the electric one where asked and there is one; empty when it has none.</summary>
        public string Model(bool electric) => Id.Length == 0 ? string.Empty : Pack + "/" + Id + (electric && HasElectric ? "-e" : "");

        /// <summary>Its price, euros: the electric version's 1.35 times the diesel's (the asset generator's rule).</summary>
        public long Price(bool electric) => electric && HasElectric ? (long)Math.Round(PriceEur * 1.35) : PriceEur;

        public override string ToString() => Id.Length > 0 ? Id : Tier.ToString();
    }

    /// <summary>
    /// The ground support vehicles (issue #1417 follow-up, decisions AG1, AG4,
    /// AT5; docs/AVIATION.md "Ground handling"): each kind, which tier it is in
    /// (agents drive, drawn-only ones stand at the stand, later ones are not in
    /// yet), which pool it is counted in, and the standard fleet a yard keeps for
    /// the stands it serves (handling research §7.5: a tug for each nose-in stand,
    /// two baggage trains, a hold loader for each hold of a container plane, a
    /// belt loader, a catering truck, three for a twin-aisle, buses for remote
    /// stands, two stairs for each stand without bridges, a hydrant dispenser for
    /// each two hydrant stands, a cabin service set for each two stands). The
    /// models are core.vehicles-airport's (45, each with an electric version but
    /// the trailers), and the chocks, cones and tail stand of core.europe-airports.
    /// Plain arithmetic, the same on every machine.
    /// </summary>
    public static class GroundVehicles
    {
        public const string VehiclesPack = "core.vehicles-airport";
        public const string PropsPack = Airports.AirportsPack;

        /// <summary>How many pools there are (<see cref="GroundPool"/>, by value).</summary>
        public const int PoolCount = (int)GroundPool.FollowMe + 1;

        static GseType V(string id, GseTier tier, GroundPool pool, float length, double kmh, long price, double l, double kwh) =>
            new GseType(id, VehiclesPack, tier, (int)pool, true, length, kmh, price, l, kwh);

        static GseType Trailer(string id, float length, long price) => new GseType(id, VehiclesPack, GseTier.Agent, -1, false, length, 25, price, 0, 0);

        static GseType Unpooled(string id, float length, double kmh, long price, double l, double kwh) =>
            new GseType(id, VehiclesPack, GseTier.DrawnOnly, -1, true, length, kmh, price, l, kwh);

        static GseType Prop(string id, float length) => new GseType(id, PropsPack, GseTier.DrawnOnly, -1, false, length, 0, 0, 0, 0);

        static GseType Later() => new GseType(string.Empty, string.Empty, GseTier.Later, -1, false, 0, 0, 0, 0, 0);

        // The asset generator's data (Tools/assets/airport_vehicles.py): length, top speed, price, litres and kWh a km.
        public static readonly GseType TugTowbar = V("gse-tug-towbar", GseTier.Agent, GroundPool.Tug, 6.0f, 25, 180_000, 0.80, 3.0);
        public static readonly GseType TugTowbarless = V("gse-tug-towbarless", GseTier.Agent, GroundPool.Tug, 7.5f, 32, 750_000, 1.60, 6.0);
        public static readonly GseType TugHeavy = V("gse-tug-towbarless-heavy", GseTier.Agent, GroundPool.Tug, 9.0f, 32, 1_400_000, 2.80, 10.0);
        public static readonly GseType BaggageTractor = V("gse-baggage-tractor", GseTier.Agent, GroundPool.BaggageTrain, 3.0f, 25, 45_000, 0.25, 0.7);
        public static readonly GseType BaggageCart = Trailer("gse-baggage-cart", 3.0f, 9_000);
        public static readonly GseType UldDolly = Trailer("gse-uld-dolly", 2.0f, 8_000);
        public static readonly GseType PalletDolly = Trailer("gse-pallet-dolly", 3.4f, 10_000);
        public static readonly GseType BeltLoader = V("gse-belt-loader", GseTier.Agent, GroundPool.BeltLoader, 8.1f, 25, 120_000, 0.35, 1.0);
        public static readonly GseType HoldLoader = V("gse-hold-loader", GseTier.Agent, GroundPool.HoldLoader, 9.5f, 25, 300_000, 0.60, 2.0);
        public static readonly GseType MainDeckLoader = V("gse-main-deck-loader", GseTier.Agent, GroundPool.HoldLoader, 11f, 20, 600_000, 0.90, 3.2);
        public static readonly GseType Catering = V("gse-catering-truck", GseTier.Agent, GroundPool.Catering, 9.5f, 30, 280_000, 0.35, 1.6);
        public static readonly GseType CateringUpper = V("gse-catering-truck-a380", GseTier.Agent, GroundPool.Catering, 10f, 30, 340_000, 0.40, 1.8);
        public static readonly GseType Stairs = V("gse-stairs", GseTier.Agent, GroundPool.Stairs, 8.0f, 20, 90_000, 0.25, 1.0);
        public static readonly GseType ApronBus = V("gse-apron-bus", GseTier.Agent, GroundPool.Bus, 13.8f, 30, 340_000, 0.55, 1.8);
        public static readonly GseType Ambulift = V("gse-ambulift", GseTier.Agent, GroundPool.Ambulift, 10f, 30, 420_000, 0.45, 1.8);
        public static readonly GseType FuelTruck = V("gse-fuel-truck", GseTier.Agent, GroundPool.FuelDispenser, 12f, 40, 450_000, 0.55, 2.2);
        public static readonly GseType HydrantDispenser = V("gse-hydrant-dispenser", GseTier.Agent, GroundPool.FuelDispenser, 8.5f, 30, 380_000, 0.40, 1.8);
        public static readonly GseType DeIcer = V("gse-deicer", GseTier.Agent, GroundPool.DeIcer, 10.5f, 30, 900_000, 0.80, 4.0);
        public static readonly GseType FollowMe = V("gse-follow-me", GseTier.Agent, GroundPool.FollowMe, 4.7f, 60, 38_000, 0.10, 0.2);
        public static readonly GseType Gpu = Unpooled("gse-gpu", 3.5f, 15, 60_000, 0.15, 0.5);
        public static readonly GseType Pca = Unpooled("gse-pca", 3.0f, 15, 75_000, 0.15, 0.5);
        public static readonly GseType CleaningVan = V("gse-cleaning-van", GseTier.DrawnOnly, GroundPool.Cleaning, 6.0f, 40, 70_000, 0.15, 0.5);
        public static readonly GseType LavTruck = V("gse-lav-truck", GseTier.DrawnOnly, GroundPool.Cleaning, 6.5f, 30, 190_000, 0.35, 1.5);
        public static readonly GseType WaterTruck = V("gse-water-truck", GseTier.DrawnOnly, GroundPool.Cleaning, 6.5f, 30, 170_000, 0.35, 1.5);
        public static readonly GseType ChocksCones = Prop("gse-chocks-cones", 3.4f);
        public static readonly GseType TailStand = Prop("gse-tail-stand", 1f);

        /// <summary>Every kind with a model, then the later ones (air-start unit, maintenance tow tractor, sweeper).</summary>
        public static readonly IReadOnlyList<GseType> All = new[]
        {
            TugTowbar, TugTowbarless, TugHeavy, BaggageTractor, BaggageCart, UldDolly, PalletDolly, BeltLoader, HoldLoader, MainDeckLoader,
            Catering, CateringUpper, Stairs, ApronBus, Ambulift, FuelTruck, HydrantDispenser, DeIcer, FollowMe, Gpu, Pca, CleaningVan,
            LavTruck, WaterTruck, ChocksCones, TailStand, Later(), Later(), Later(),
        };

        /// <summary>The carts or dollies a baggage tractor tows (at most five at a time; four [E]).</summary>
        public const int TrailersPerTrain = 4;

        /// <summary>
        /// The vehicle a pool's member is, for stands up to <paramref name="letter"/>
        /// (null for none): a tow-bar tug to C, towbarless for D, the heavy towbarless
        /// for E and F; the upper-deck catering truck for F; a hold loader (the
        /// main-deck loader is for freighters, <see cref="ForFreighter"/>).
        /// </summary>
        public static GseType Of(GroundPool pool, CodeLetter letter) => pool switch
        {
            GroundPool.Tug => letter <= CodeLetter.C ? TugTowbar : letter == CodeLetter.D ? TugTowbarless : TugHeavy,
            GroundPool.BaggageTrain => BaggageTractor,
            GroundPool.HoldLoader => HoldLoader,
            GroundPool.BeltLoader => BeltLoader,
            GroundPool.Catering => letter >= CodeLetter.F ? CateringUpper : Catering,
            GroundPool.Bus => ApronBus,
            GroundPool.Stairs => Stairs,
            GroundPool.FuelDispenser => HydrantDispenser,
            GroundPool.Cleaning => CleaningVan,
            GroundPool.Ambulift => Ambulift,
            GroundPool.DeIcer => DeIcer,
            GroundPool.FollowMe => FollowMe,
            _ => null,
        };

        /// <summary>A freighter's loader and dollies instead of a passenger plane's (issue #1421 builds the cargo; the loading place is #1363's).</summary>
        public static GseType ForFreighter(GseType t) => t == HoldLoader ? MainDeckLoader : t == BaggageCart || t == UldDolly ? PalletDolly : t;

        /// <summary>What one member of a pool costs, euros: its vehicle, a baggage train with its trailers (carts to C, container dollies above), a cabin service set the van and the toilet and water trucks.</summary>
        public static long UnitPrice(GroundPool pool, CodeLetter letter, bool electric)
        {
            GseType t = Of(pool, letter);
            if (t == null) return 0;
            long price = t.Price(electric);
            if (pool == GroundPool.BaggageTrain) price += TrailersPerTrain * (letter >= CodeLetter.D ? UldDolly : BaggageCart).PriceEur;
            if (pool == GroundPool.Cleaning) price += LavTruck.Price(electric) + WaterTruck.Price(electric);
            return price;
        }

        /// <summary>What one member of a pool burns a km: litres (diesel) or kWh (electric), its trucks together for a cabin service set.</summary>
        public static double EnergyPerKm(GroundPool pool, CodeLetter letter, bool electric)
        {
            GseType t = Of(pool, letter);
            if (t == null) return 0;
            double e = electric ? t.KwhPerKm : t.LitresPerKm;
            if (pool == GroundPool.Cleaning) e += electric ? LavTruck.KwhPerKm + WaterTruck.KwhPerKm : LavTruck.LitresPerKm + WaterTruck.LitresPerKm;
            return e;
        }

        /// <summary>Whether a vehicle is too wide to pass another such one on two lanes (3.4 to 4.4 m, core.vehicles-airport's width_m): the loaders and the towbarless tugs.</summary>
        public static bool IsWide(GseType t) => t == HoldLoader || t == MainDeckLoader || t == TugTowbarless || t == TugHeavy;

        /// <summary>Whether planes park nose-in at a stand (contact, MARS), however its passengers board: a tug pushes them back.</summary>
        public static bool NoseIn(AirportPart stand) => stand != null && (stand.Stand == StandKind.Contact || stand.Stand == StandKind.Mars);

        /// <summary>
        /// What one stand needs of each pool for the standard fleet (handling
        /// research §7.5, [E]): a tug at a nose-in stand (contact, MARS); two baggage
        /// trains; two hold loaders at a stand of C and up (containers), a belt
        /// loader; a catering truck, three from D; at a remote stand the buses for a
        /// full plane of its letter (110 a bus); two stairs at a stand without
        /// bridges; half a hydrant dispenser at a stand with a pit; half a cabin
        /// service set; a tenth of an ambulift. A freighter stand (issue #1421): a tug
        /// when nose-in, two trains of dollies, two loaders, a stair for the crew and
        /// half a dispenser at a pit; no bags, buses, meals or cabin service.
        /// </summary>
        public static void AddStandNeeds(AirportPart stand, double[] into) => AddStandNeeds(stand, stand?.Stand ?? StandKind.Remote, into);

        /// <summary>The same, its passengers boarding as <paramref name="boards"/> (a contact stand whose bridges reach no gate boards by bus as a remote one, #1416's <see cref="AirportTerminals.BoardsAs"/>): buses and stairs for it, the tug still for its nose-in place.</summary>
        public static void AddStandNeeds(AirportPart stand, StandKind boards, double[] into)
        {
            if (stand == null || into == null || into.Length < PoolCount) return;
            CodeLetter letter = stand.Stand == StandKind.Mars ? (CodeLetter)Math.Max((int)CodeLetter.E, (int)stand.Letter) : stand.Letter;
            bool noseIn = NoseIn(stand);
            if (noseIn) into[(int)GroundPool.Tug] += 1;
            into[(int)GroundPool.BaggageTrain] += 2;
            if (AirportCargo.IsFreighterStand(stand))
            {
                into[(int)GroundPool.HoldLoader] += 2;
                into[(int)GroundPool.Stairs] += 1;
                if (stand.Has(AirportPart.Hydrant)) into[(int)GroundPool.FuelDispenser] += 0.5;
                return;
            }

            if (letter >= CodeLetter.C) into[(int)GroundPool.HoldLoader] += 2;
            into[(int)GroundPool.BeltLoader] += 1;
            into[(int)GroundPool.Catering] += letter >= CodeLetter.D ? 3 : 1;
            if (boards == StandKind.Remote) into[(int)GroundPool.Bus] += letter >= CodeLetter.F ? 5 : letter >= CodeLetter.D ? 3 : letter >= CodeLetter.C ? 2 : 1;
            if (!noseIn || boards == StandKind.Remote) into[(int)GroundPool.Stairs] += 2;
            if (stand.Has(AirportPart.Hydrant)) into[(int)GroundPool.FuelDispenser] += 0.5;
            into[(int)GroundPool.Cleaning] += 0.5;
            into[(int)GroundPool.Ambulift] += 0.1;
        }

        /// <summary>
        /// The standard fleet for a yard's stands at <paramref name="fleetPct"/> of it
        /// (each pool rounded up, none of a pool its stands do not need), with a
        /// follow-me car and, at an airport with a de-icing pad, a de-icer for each
        /// ten stands. By <see cref="GroundPool"/>.
        /// </summary>
        public static int[] Fleet(IEnumerable<AirportPart> stands, int fleetPct, bool deIcing, Func<AirportPart, StandKind> boardsAs = null)
        {
            var need = new double[PoolCount];
            int n = 0;
            if (stands != null)
            {
                foreach (AirportPart s in stands)
                {
                    AddStandNeeds(s, boardsAs != null ? boardsAs(s) : s.Stand, need);
                    n++;
                }
            }

            var fleet = new int[PoolCount];
            if (n == 0) return fleet;
            need[(int)GroundPool.FollowMe] = 1;
            if (deIcing) need[(int)GroundPool.DeIcer] = Math.Max(1, n / 10.0);
            double share = Math.Max(0, fleetPct) / 100.0;
            for (int p = 0; p < PoolCount; p++)
            {
                // A whisker off so 2.0000001 stays 2 (sums of tenths).
                fleet[p] = need[p] <= 0 ? 0 : (int)Math.Ceiling(need[p] * share - 1e-6);
            }

            return fleet;
        }

        /// <summary>How many of each pool are electric at <paramref name="electricPct"/>: the share of each, rounded to the nearest (half up).</summary>
        public static int[] ElectricOf(int[] fleet, int electricPct)
        {
            var e = new int[PoolCount];
            if (fleet == null) return e;
            int pct = Math.Max(0, Math.Min(100, electricPct));
            for (int p = 0; p < PoolCount && p < fleet.Length; p++) e[p] = (fleet[p] * pct + 50) / 100;
            return e;
        }
    }
}
