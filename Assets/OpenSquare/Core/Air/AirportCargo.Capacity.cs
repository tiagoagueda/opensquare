using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;

namespace OpenSquare.Core.Air
{
    /// <summary>What holds an airport's cargo back (<see cref="AirCargoCapacity.Limit"/>).</summary>
    public enum AirCargoLimit : byte
    {
        /// <summary>No cargo building works.</summary>
        None = 0,

        /// <summary>The buildings' floor at their grade.</summary>
        Floor = 1,

        /// <summary>The truck docks.</summary>
        TruckDocks = 2,

        /// <summary>The buildings' front on the apron.</summary>
        AirsideFace = 3,

        /// <summary>What the flights lift.</summary>
        Lift = 4,
    }

    /// <summary>What a cargo building misses to open (<see cref="AirportCargo.LacksOf"/>).</summary>
    [Flags]
    public enum CargoLack : byte
    {
        None = 0,

        /// <summary>It is still being built.</summary>
        NotBuilt = 1,

        /// <summary>No open truck dock stands against it.</summary>
        TruckDocks = 2,

        /// <summary>Its front is on no open apron.</summary>
        Apron = 4,

        /// <summary>A sort hub no integrator has moved into (decision AK2).</summary>
        Integrator = 8,
    }

    /// <summary>How full an airport's cargo is (<see cref="AirCargoRules.UseWarn"/>, <see cref="AirCargoRules.UseFull"/>).</summary>
    public enum AirCargoBand : byte
    {
        Free = 0,
        Busy = 1,
        Full = 2,
    }

    /// <summary>The floors cargo is kept on: each its own capacity (<see cref="AirCargoCapacity.PoolKg"/>).</summary>
    public enum AirCargoPool : byte
    {
        General = 0,
        ColdRoom = 1,
        DangerousGoods = 2,
        Animals = 3,
        Vault = 4,
        SortHub = 5,
        MailCentre = 6,
    }

    /// <summary>What an airport's cargo buildings handle in a day, whole kilograms both ways (<see cref="AirportCargo.CapacityOf(AirportPlan, long, long, AerodromeRules)"/>).</summary>
    public sealed class AirCargoCapacity
    {
        public const int Pools = 7;

        /// <summary>Not reckoned: <see cref="LiftKgPerDay"/> of a plan whose flights are not known.</summary>
        public const long Unknown = -1;

        readonly long[] m_Pools = new long[Pools];

        /// <summary>By the buildings' floor, the truck docks, the airside face and the flights (<see cref="Unknown"/>: not counted).</summary>
        public long FloorKgPerDay, DocksKgPerDay, AirsideKgPerDay, LiftKgPerDay = Unknown;

        /// <summary>The least of them, 0 when no building works, and which one it is (the first named above on a tie).</summary>
        public long KgPerDay;
        public AirCargoLimit Limit;

        /// <summary>The cargo buildings that work, their truck docks, the metres of their front on an apron, and the open lorry bays.</summary>
        public int Buildings, TruckDocks, AirsideM, LorryBays;

        /// <summary>Whether a working shed has a bonded zone.</summary>
        public bool Bonded;

        /// <summary>What one kind of floor handles.</summary>
        public long PoolKg(AirCargoPool pool) => m_Pools[(int)pool];

        internal void AddPool(AirCargoPool pool, long kg) => m_Pools[(int)pool] += kg;

        /// <summary>The floor a treatment's goods go to first; express and mail that do not fit there, or with no hub or centre, join <see cref="AirCargoPool.General"/>.</summary>
        public static AirCargoPool PoolOf(AirTreatment t)
        {
            switch (t)
            {
                case AirTreatment.Express: return AirCargoPool.SortHub;
                case AirTreatment.Mail: return AirCargoPool.MailCentre;
                case AirTreatment.Perishables:
                case AirTreatment.Pharma: return AirCargoPool.ColdRoom;
                case AirTreatment.LiveAnimals: return AirCargoPool.Animals;
                case AirTreatment.Valuables: return AirCargoPool.Vault;
                case AirTreatment.Dangerous: return AirCargoPool.DangerousGoods;
                default: return AirCargoPool.General;
            }
        }

        /// <summary>The most of one treatment an airport handles in a day, were it alone: 0 without the room it needs (decision AK4). Treatments of one pool share it, and all share <see cref="KgPerDay"/>.</summary>
        public long MostKg(AirTreatment t)
        {
            AirCargoPool pool = PoolOf(t);
            long kg = m_Pools[(int)pool];
            if (pool != AirCargoPool.General && AirTreatments.RoomOf(t) == null) kg += m_Pools[(int)AirCargoPool.General];
            return Math.Min(kg, KgPerDay);
        }

        /// <summary>Whether it takes a treatment's goods at all.</summary>
        public bool Takes(AirTreatment t) => MostKg(t) > 0;
    }

    /// <summary>A cargo building and what it misses to open.</summary>
    public readonly struct CargoBuildingState
    {
        public readonly AirportPart Building;
        public readonly CargoLack Lacks;

        public CargoBuildingState(AirportPart building, CargoLack lacks)
        {
            Building = building;
            Lacks = lacks;
        }
    }

    /// <summary>An airport's cargo as its panel shows it (<see cref="AirportCargo.StatusOf"/>).</summary>
    public sealed class AirportCargoStatus
    {
        /// <summary>Whether a shed has opened (decision T11): until then the airport trades as before, whatever is being built.</summary>
        public bool ShedOpened;

        /// <summary>Whether freighters use freighter stands only (decision T13), and how many of those are open.</summary>
        public bool FreighterStandsOnly;
        public int FreighterStands;

        public AirCargoCapacity Capacity;
        public AirLift Lift;
        public AirCargoUse Use;

        /// <summary>The day's cargo as a share of the capacity (0 without any), and its band.</summary>
        public double Share;
        public AirCargoBand Band;

        /// <summary>Every cargo building in part order, with what it misses.</summary>
        public readonly List<CargoBuildingState> Buildings = new List<CargoBuildingState>();

        /// <summary>The integrator in the sort hub, if one is there.</summary>
        public AirIntegrator Integrator;
    }

    /// <summary>What the cargo parts handle, and what they miss (issue #1421).</summary>
    public static partial class AirportCargo
    {
        const double DaysPerYear = 365;

        static long KgADay(double tonnesAYear) => (long)Math.Floor(tonnesAYear * 1_000 / DaysPerYear + 1e-6);

        /// <summary>
        /// What a cargo building misses to open on <paramref name="day"/>: itself, a truck
        /// dock, an apron before its front, a sort hub's integrator. On <see cref="long.MinValue"/>
        /// every part counts as built and the integrator as there, as the checks ask.
        /// </summary>
        public static CargoLack LacksOf(AirportPlan plan, AirportPart building, long day = long.MinValue)
        {
            if (plan == null || building == null || !IsBuilding(building.Kind)) return CargoLack.NotBuilt;
            CargoLack lacks = OpenOn(building, day) ? CargoLack.None : CargoLack.NotBuilt;
            if (DocksAt(plan, building, day) == 0) lacks |= CargoLack.TruckDocks;
            if (AirsideFaceM(plan, building, day) == 0) lacks |= CargoLack.Apron;
            if (building.Kind == AirportPartKind.SortHub && day != long.MinValue && !plan.Cargo.Integrator.IsIn) lacks |= CargoLack.Integrator;
            return lacks;
        }

        /// <summary>The truck docks against a building, open on a day.</summary>
        public static int DocksAt(AirportPlan plan, AirportPart building, long day = long.MinValue)
        {
            int n = 0;
            foreach (AirportPart d in plan.Of(AirportPartKind.TruckDocks))
            {
                if (OpenOn(d, day) && BuildingOfDocks(plan, d) == building) n += DocksOf(d);
            }

            return n;
        }

        /// <summary>
        /// What the cargo parts open on <paramref name="day"/> handle: the least of the
        /// buildings' floor at their grade, their truck docks, their airside face and
        /// <paramref name="liftKgPerDay"/> (<see cref="AirCargoCapacity.Unknown"/>: left out).
        /// A building that misses something (<see cref="LacksOf"/>) counts for nothing, nor do
        /// the rooms in it. A room's floor is taken from its shed's general floor; a bonded
        /// zone's stays, since it holds general cargo.
        /// </summary>
        public static AirCargoCapacity CapacityOf(AirportPlan plan, long day = long.MinValue, long liftKgPerDay = AirCargoCapacity.Unknown, AerodromeRules rules = null)
        {
            var c = new AirCargoCapacity { LiftKgPerDay = liftKgPerDay };
            if (plan == null) return c;
            AirCargoRules r = (rules ?? AerodromeRules.Current).Cargo;
            double docksT = 0;
            foreach (AirportPart b in plan.Parts)
            {
                if (!IsBuilding(b.Kind) || LacksOf(plan, b, day) != CargoLack.None) continue;
                c.Buildings++;
                int docks = DocksAt(plan, b, day);
                c.TruckDocks += docks;
                c.AirsideM += AirsideFaceM(plan, b, day);
                switch (b.Kind)
                {
                    case AirportPartKind.SortHub:
                        c.AddPool(AirCargoPool.SortHub, (long)Math.Floor(r.HubParcels(HubSizeOf(b)) * r.SortHoursPerDay * r.KgPerParcel + 1e-6));
                        docksT += docks * r.HubDockT;
                        break;
                    case AirportPartKind.MailCentre:
                        c.AddPool(AirCargoPool.MailCentre, KgADay(AreaM2(b) * r.ShedStandardT));
                        docksT += docks * r.TruckDockT;
                        break;
                    default:
                        AddShed(c, plan, b, day, r);
                        docksT += docks * r.DockT(GradeOf(b));
                        break;
                }
            }

            foreach (AirportPart y in plan.Of(AirportPartKind.LorryYard))
            {
                if (OpenOn(y, day)) c.LorryBays += BaysOf(y);
            }

            for (int i = 0; i < AirCargoCapacity.Pools; i++) c.FloorKgPerDay += c.PoolKg((AirCargoPool)i);
            c.DocksKgPerDay = KgADay(docksT);
            c.AirsideKgPerDay = (long)Math.Floor(c.AirsideM / 5 * r.UldPerHourPer5M * r.AirsideHours * r.UldT * 1_000 + 1e-6);
            if (c.Buildings == 0) return c;
            c.KgPerDay = c.FloorKgPerDay;
            c.Limit = AirCargoLimit.Floor;
            void Least(long kg, AirCargoLimit limit)
            {
                if (kg >= c.KgPerDay) return;
                c.KgPerDay = kg;
                c.Limit = limit;
            }

            Least(c.DocksKgPerDay, AirCargoLimit.TruckDocks);
            Least(c.AirsideKgPerDay, AirCargoLimit.AirsideFace);
            if (liftKgPerDay != AirCargoCapacity.Unknown) Least(Math.Max(0, liftKgPerDay), AirCargoLimit.Lift);
            return c;
        }

        /// <summary>A working shed's floors: its rooms at its grade, its high-bay stores, the rest general.</summary>
        static void AddShed(AirCargoCapacity c, AirportPlan plan, AirportPart shed, long day, AirCargoRules r)
        {
            double floor = AreaM2(shed), rate = r.ShedT(GradeOf(shed)), general = floor, racks = 0;
            foreach (AirportPart p in plan.Parts)
            {
                bool rack = p.Kind == AirportPartKind.HighBay;
                if (!(rack || IsRoom(p.Kind)) || !OpenOn(p, day) || ShedOf(plan, p) != shed) continue;
                if (p.Kind == AirportPartKind.BondedZone)
                {
                    c.Bonded = true;
                    continue;
                }

                double area = Math.Min(general, AreaM2(p));   // no more than the floor there is
                general -= area;
                if (rack) racks += area;
                else c.AddPool(PoolOfRoom(p.Kind), KgADay(area * rate));
            }

            c.AddPool(AirCargoPool.General, KgADay(general * rate + racks * r.HighBayT));
        }

        static AirCargoPool PoolOfRoom(AirportPartKind room)
        {
            switch (room)
            {
                case AirportPartKind.ColdRoom: return AirCargoPool.ColdRoom;
                case AirportPartKind.DangerousGoodsRoom: return AirCargoPool.DangerousGoods;
                case AirportPartKind.AnimalCentre: return AirCargoPool.Animals;
                case AirportPartKind.Vault: return AirCargoPool.Vault;
                default: return AirCargoPool.General;
            }
        }

        /// <summary>What an airport's cargo handles today, its flights' lift included (<see cref="LiftOf"/>).</summary>
        public static AirCargoCapacity CapacityOf(Airport airport, AerodromeRules rules = null) =>
            airport?.Plan == null ? new AirCargoCapacity() : CapacityOf(airport.Plan, airport.Today, LiftOf(airport, rules).KgPerDay, rules);

        /// <summary>How full a share of the capacity is.</summary>
        public static AirCargoBand BandOf(double share, AerodromeRules rules = null)
        {
            AirCargoRules r = (rules ?? AerodromeRules.Current).Cargo;
            return share >= r.UseFull ? AirCargoBand.Full : share >= r.UseWarn ? AirCargoBand.Busy : AirCargoBand.Free;
        }

        /// <summary>An airport's cargo for its panel, or null at an airport of the old fixed layout.</summary>
        public static AirportCargoStatus StatusOf(Airport airport, AerodromeRules rules = null)
        {
            AirportPlan plan = airport?.Plan;
            if (plan == null) return null;
            var s = new AirportCargoStatus
            {
                ShedOpened = plan.Cargo.ShedOpened,
                FreighterStandsOnly = plan.Cargo.FreighterStandOpened,
                Lift = LiftOf(airport, rules),
                Use = AirFreight.Current.UseOf(airport.Number) ?? new AirCargoUse(),
                Integrator = plan.Cargo.Integrator,
            };
            s.Capacity = CapacityOf(plan, airport.Today, s.Lift.KgPerDay, rules);
            foreach (AirportPart p in plan.Parts)
            {
                if (IsBuilding(p.Kind)) s.Buildings.Add(new CargoBuildingState(p, LacksOf(plan, p, airport.Today)));
                else if (IsFreighterStand(p) && StandWorks(airport, p)) s.FreighterStands++;
            }

            s.Share = s.Capacity.KgPerDay > 0 ? s.Use.KgPerDay / (double)s.Capacity.KgPerDay : 0;
            s.Band = BandOf(s.Share, rules);
            return s;
        }

        /// <summary>Whether a stand is open and, where the rules ask for one, reached by an apron road.</summary>
        internal static bool StandWorks(Airport airport, AirportPart stand) => stand.IsOpenOn(airport.Today) && (airport.Layout?.Ground?.Opens(stand) ?? true);

        // ---------------------------------------------------------------- from then on (decisions T11, T13)

        /// <summary>
        /// Sets the marks that stay once set: a cargo shed works for the first time
        /// (from then on the sheds decide what the airport trades, T11), and a freighter
        /// stand is open for the first time (from then on freighters use no other, T13).
        /// Called when the day moves on and when a part is added. Whether one was set.
        /// </summary>
        public static bool Step(Airport airport)
        {
            AirportPlan plan = airport?.Plan;
            if (plan == null || airport.Today == long.MinValue || (plan.Cargo.ShedOpened && plan.Cargo.FreighterStandOpened) || !airport.IsOpenOn(airport.Today)) return false;
            bool changed = false;
            foreach (AirportPart p in plan.Parts)
            {
                if (!plan.Cargo.ShedOpened && p.Kind == AirportPartKind.CargoShed && LacksOf(plan, p, airport.Today) == CargoLack.None) changed = plan.Cargo.ShedOpened = true;
                if (!plan.Cargo.FreighterStandOpened && IsFreighterStand(p) && StandWorks(airport, p)) changed = plan.Cargo.FreighterStandOpened = true;
            }

            return changed;
        }

        /// <summary>Whether a stand is for a plane: a freighter stand takes freighters only; another takes passenger planes, and freighters until the airport's first freighter stand has opened (decision T13).</summary>
        public static bool StandTakes(AirportPlan plan, AirportPart stand, bool freighter)
        {
            if (IsFreighterStand(stand)) return freighter;
            return !freighter || plan == null || !plan.Cargo.FreighterStandOpened;
        }

        // ---------------------------------------------------------------- what others read

        /// <summary>Fills an airport's cargo in the external connections' view of it: nothing until its first shed has opened (decision T11).</summary>
        public static void FillSite(Airport airport, ref AirportSite site)
        {
            if (airport?.Plan == null || !airport.Plan.Cargo.ShedOpened) return;
            site.HasCargoShed = true;
            site.Number = airport.Number;
            site.CargoKgPerDay = CapacityOf(airport).KgPerDay;
            (float x, float z) = Gate(airport, site.Position);
            site.CargoPosition = new MapPoint((int)Math.Round(x), (int)Math.Round(z));
        }

        /// <summary>Where lorries bring an airport's cargo: the first open row of truck docks at a working building, else the terminal.</summary>
        static (float x, float z) Gate(Airport airport, MapPoint terminal)
        {
            foreach (AirportPart d in airport.Plan.Of(AirportPartKind.TruckDocks))
            {
                if (OpenOn(d, airport.Today) && LacksOf(airport.Plan, BuildingOfDocks(airport.Plan, d), airport.Today) == CargoLack.None) return d.At;
            }

            return (terminal.X, terminal.Z);
        }

        /// <summary>The posts of cargo buildings that do not work (<see cref="LacksOf"/>), a sort hub without its integrator among them: nobody is hired for them.</summary>
        public static int IdlePosts(Airport airport)
        {
            if (airport?.Plan == null) return 0;
            int n = 0;
            foreach (AirportPart p in airport.Plan.Parts)
            {
                if (IsBuilding(p.Kind) && p.IsOpenOn(airport.Today) && LacksOf(airport.Plan, p, airport.Today) != CargoLack.None) n += Posts(p);
            }

            return n;
        }

        /// <summary>
        /// The loading places an airport's open cargo parts give, in the freight terminals'
        /// own terms (#1363, <see cref="LoadingHost.Airport"/>), added in part order: a building's
        /// hall with the containers an hour of its front, the lorries' dock doors, each
        /// freighter stand. The id is the airport's number (upper half) and the part's.
        /// </summary>
        public static void LoadingPlaces(Airport airport, List<TerminalPlace> into)
        {
            if (airport?.Plan == null || into == null) return;
            AirportPlan plan = airport.Plan;
            foreach (AirportPart p in plan.Parts)
            {
                if (!p.IsOpenOn(airport.Today)) continue;
                var place = new TerminalPlace { Id = ((long)airport.Number << 32) | (uint)p.Id, X = p.At.x, Z = p.At.z };
                if (IsBuilding(p.Kind) && LacksOf(plan, p, airport.Today) == CargoLack.None)
                {
                    place.Kind = LoadingPlaceKind.UldHall;
                    place.Positions = AirsideFaceM(plan, p, airport.Today) / 5;
                    foreach (AirportPart room in plan.Parts)
                    {
                        if (!room.IsOpenOn(airport.Today) || ShedOf(plan, room) != p) continue;
                        if (room.Kind == AirportPartKind.ColdRoom) place.Flags |= PlaceFlags.Reefer;
                        if (room.Kind == AirportPartKind.DangerousGoodsRoom) place.Flags |= PlaceFlags.DangerousGoods;
                    }
                }
                else if (p.Kind == AirportPartKind.TruckDocks)
                {
                    place.Kind = LoadingPlaceKind.GoodsDockRoad;
                    place.Positions = DocksOf(p);
                }
                else if (IsFreighterStand(p) && StandWorks(airport, p))
                {
                    place.Kind = LoadingPlaceKind.CargoStand;
                    place.Positions = 1;
                }
                else
                {
                    continue;
                }

                into.Add(place);
            }
        }
    }
}
