using System;

namespace OpenSquare.Core.Air
{
    /// <summary>How a cargo shed is worked (<see cref="AirportPart.Value"/> of a <see cref="AirportPartKind.CargoShed"/>). Part of the save format (by value).</summary>
    public enum CargoGrade : byte
    {
        /// <summary>Forklifts and floor space.</summary>
        Manual = 0,

        /// <summary>Racks and roller beds.</summary>
        Standard = 1,

        /// <summary>Automated stores and container lifts.</summary>
        Automated = 2,
    }

    /// <summary>
    /// The cargo parts of an airport (issue #1421; docs/AVIATION.md "Air cargo"):
    /// what each part is, its size, model, price, posts and place. A cargo
    /// building (shed, sort hub, mail centre) stands with its front, the way its
    /// heading points, on an apron and its back to the city's roads; truck docks
    /// stand against that back, a lorry yard before them. The rooms for special
    /// cargo are floor inside a shed, one point each and their m² in
    /// <see cref="AirportPart.Count"/>, as a terminal's processors are; a high-bay
    /// store is a footprint inside one. Plain arithmetic in the parts' order, the
    /// same on every machine.
    /// </summary>
    public static partial class AirportCargo
    {
        /// <summary>A cargo building's bay, metres each way, and the least depth of one.</summary>
        public const float BayM = 18f, MinDepthM = 36f;

        /// <summary>A truck dock's door along the wall, and how far a row of docks stands out from it, metres.</summary>
        public const float DockPitchM = 3.75f, DockDepthM = 4f;

        /// <summary>A lorry yard's ground for a bay with its share of the lanes, m², its depth, metres, and the least ground a bay may have, m².</summary>
        public const float YardM2PerBay = 100f, YardDepthM = 25f, YardMinM2PerBay = 60f;

        /// <summary>The doors and bays of a part that gives none.</summary>
        public const int DefaultDocks = 8, DefaultBays = 10;

        /// <summary>The largest numbers of one part.</summary>
        public const int MaxDocks = 400, MaxBays = 2_000, MaxRoomM2 = 200_000;

        /// <summary>How far a row of docks may stand from the wall it belongs to, metres.</summary>
        public const float DockReachM = 1.5f;

        /// <summary>The models (docs/AVIATION.md "Air cargo"): the sheds of the airports pack, the others of the freight parts; a room's is its tool's picture.</summary>
        public const string ManualShedAsset = "core.europe-airports/cargo-shed-manual", ShedAsset = "core.europe-airports/cargo-shed", AutomatedShedAsset = "core.europe-airports/cargo-shed-automated",
            MailAsset = "core.freight-parts/air-mail-centre", RoomAsset = "core.freight-parts/air-cargo-room",
            DangerousRoomAsset = "core.freight-parts/air-dangerous-goods-room", AnimalAsset = "core.freight-parts/air-animal-centre", VaultAsset = "core.freight-parts/air-vault",
            BondedAsset = "core.freight-parts/air-bonded-zone", DockAsset = "core.freight-parts/air-truck-dock",
            RackAsset = "core.freight-parts/air-uld-rack", HubAsset = "core.freight-parts/air-sort-hub";

        // ---------------------------------------------------------------- kinds

        /// <summary>Whether a kind is one of air cargo's (160 to 170).</summary>
        public static bool Is(AirportPartKind k) => k >= AirportPartKind.CargoShed && k <= AirportPartKind.HighBay;

        /// <summary>A building cargo goes through, with an airside face and truck docks.</summary>
        public static bool IsBuilding(AirportPartKind k) => k == AirportPartKind.CargoShed || k == AirportPartKind.SortHub || k == AirportPartKind.MailCentre;

        /// <summary>A room: floor inside a shed, its m² in <see cref="AirportPart.Count"/>.</summary>
        public static bool IsRoom(AirportPartKind k) => k >= AirportPartKind.ColdRoom && k <= AirportPartKind.BondedZone;

        /// <summary>The parts outside the airport's fence, by the city's roads.</summary>
        public static bool IsLandside(AirportPartKind k) => k == AirportPartKind.TruckDocks || k == AirportPartKind.LorryYard;

        /// <summary>A part with a footprint on the ground (all but the rooms).</summary>
        public static bool HasFootprint(AirportPartKind k) => Is(k) && !IsRoom(k);

        /// <summary>A stand for freighters only (<see cref="AirportPart.Freighter"/>): no passengers use it. Asks the kind too: on a runway the bit means something else.</summary>
        public static bool IsFreighterStand(AirportPart p) => p != null && p.Kind == AirportPartKind.Stand && p.Has(AirportPart.Freighter);

        /// <summary>A shed's or high-bay store's grade.</summary>
        public static CargoGrade GradeOf(AirportPart p) => (CargoGrade)Math.Max(0, Math.Min(2, p.Value));

        /// <summary>A sort hub's size, 0 to 2.</summary>
        public static int HubSizeOf(AirportPart p) => Math.Max(0, Math.Min(2, p.Value));

        /// <summary>The doors of a row of docks.</summary>
        public static int DocksOf(AirportPart p) => p.Count > 0 ? p.Count : DefaultDocks;

        /// <summary>The lorry bays of a yard.</summary>
        public static int BaysOf(AirportPart p) => p.Count > 0 ? p.Count : DefaultBays;

        // ---------------------------------------------------------------- sizes and models

        /// <summary>The footprint of a part that gives none, metres (across its front, deep); nothing for a room.</summary>
        public static (float x, float z) DefaultSize(AirportPart p)
        {
            switch (p.Kind)
            {
                case AirportPartKind.CargoShed: return (BayM * 5, BayM * 2);
                case AirportPartKind.SortHub:
                {
                    int size = HubSizeOf(p);
                    return size == 0 ? (BayM * 7, BayM * 4) : size == 1 ? (BayM * 12, BayM * 6) : (BayM * 19, BayM * 10);
                }

                case AirportPartKind.MailCentre: return (BayM * 3, BayM * 2);
                case AirportPartKind.TruckDocks: return (DocksOf(p) * DockPitchM, DockDepthM);
                case AirportPartKind.LorryYard: return (BaysOf(p) * YardM2PerBay / YardDepthM, YardDepthM);
                case AirportPartKind.HighBay: return (BayM * 2, BayM * 2);
                default: return (0f, 0f);
            }
        }

        /// <summary>The model a cargo part is drawn with, a shed's by its grade (no part: the standard one), or for a room its tool's picture (empty: plain ground).</summary>
        public static string DefaultAsset(AirportPartKind kind, AirportPart part = null)
        {
            switch (kind)
            {
                case AirportPartKind.CargoShed:
                {
                    CargoGrade grade = part == null ? CargoGrade.Standard : GradeOf(part);
                    return grade == CargoGrade.Automated ? AutomatedShedAsset : grade == CargoGrade.Standard ? ShedAsset : ManualShedAsset;
                }

                case AirportPartKind.MailCentre: return MailAsset;
                case AirportPartKind.DangerousGoodsRoom: return DangerousRoomAsset;
                case AirportPartKind.AnimalCentre: return AnimalAsset;
                case AirportPartKind.Vault: return VaultAsset;
                case AirportPartKind.BondedZone: return BondedAsset;
                case AirportPartKind.SortHub: return HubAsset;
                case AirportPartKind.TruckDocks: return DockAsset;
                case AirportPartKind.HighBay: return RackAsset;
                default: return IsRoom(kind) ? RoomAsset : string.Empty;
            }
        }

        /// <summary>The footprint a part's model is made to, metres: a shed's walls (its canopy reaches 5 m beyond the front), another building with its canopies, one dock door, one bay of racks.</summary>
        public static (float x, float z) ModelSize(AirportPart p)
        {
            switch (p.Kind)
            {
                case AirportPartKind.CargoShed: return (90f, 40f);
                case AirportPartKind.MailCentre: return (BayM * 3, BayM * 2);
                case AirportPartKind.SortHub: return (BayM * 7, BayM * 4);
                case AirportPartKind.TruckDocks: return (DockPitchM, DockDepthM);
                case AirportPartKind.HighBay: return (BayM, BayM);
                default: return DefaultSize(p);
            }
        }

        /// <summary>A part's height for the height checks, metres: a high-bay store stands out of its shed's roof.</summary>
        public static float HeightOf(AirportPart p)
        {
            switch (p.Kind)
            {
                case AirportPartKind.CargoShed:
                case AirportPartKind.MailCentre: return 12.5f;
                case AirportPartKind.SortHub: return 14f;
                case AirportPartKind.HighBay: return 22f;
                case AirportPartKind.TruckDocks: return 5f;
                default: return 0f;
            }
        }

        /// <summary>The plain block a piece is drawn as while it has no model (across, deep, high, metres).</summary>
        public static (float x, float z, float height) SlabOf(in AirportPiece piece, AirportPart part)
        {
            if (part == null) return (0f, 0f, 0f);
            switch (piece.Kind)
            {
                case AirportPieceKind.LorryYard:
                {
                    (float x, float z) = AirportPartCatalog.Size(part);
                    return (x, z, 0.1f);
                }

                case AirportPieceKind.CargoBuilding:
                case AirportPieceKind.TruckDock:
                case AirportPieceKind.HighBay:
                {
                    (float x, float z) = ModelSize(part);
                    return (x * piece.ScaleX, z * piece.ScaleZ, HeightOf(part));
                }

                default: return (0f, 0f, 0f);
            }
        }

        /// <summary>A part's floor or ground, m²: its footprint, or a room's own.</summary>
        public static double AreaM2(AirportPart p)
        {
            if (IsRoom(p.Kind)) return Math.Max(0, p.Count);
            (float x, float z) = AirportPartCatalog.Size(p);
            return (double)x * z;
        }

        // ---------------------------------------------------------------- money, time, posts, power

        /// <summary>What a cargo part costs to build, cents (a freighter stand's: <see cref="StandPriceCents"/>).</summary>
        public static long PriceCents(AirportPart p, AerodromeRules rules = null)
        {
            AirCargoRules r = (rules ?? AerodromeRules.Current).Cargo;
            double euros;
            switch (p.Kind)
            {
                case AirportPartKind.CargoShed: euros = AreaM2(p) * r.ShedEur(GradeOf(p)); break;
                case AirportPartKind.HighBay: euros = AreaM2(p) * r.ShedEur(GradeOf(p)) * r.HighBayPremiumPct / 100.0; break;   // over the shed's own price
                case AirportPartKind.SortHub: euros = AreaM2(p) * r.SortHubEur; break;
                case AirportPartKind.MailCentre: euros = AreaM2(p) * r.MailCentreEur; break;
                case AirportPartKind.TruckDocks: euros = DocksOf(p) * r.TruckDockEur; break;
                case AirportPartKind.LorryYard: euros = AreaM2(p) * r.LorryYardEur; break;
                default: euros = AreaM2(p) * r.RoomEur(p.Kind); break;
            }

            return (long)Math.Round(euros) * 100;
        }

        /// <summary>What a freighter stand costs without its hydrant pit, cents: heavy pavement, no passenger bridges.</summary>
        public static long StandPriceCents(AerodromeRules rules = null) => (long)Math.Round((rules ?? AerodromeRules.Current).Cargo.FreighterStandEur) * 100;

        /// <summary>Days a cargo part takes to build (decision AN2).</summary>
        public static int BuildDays(AirportPart p, AerodromeRules rules = null)
        {
            AirCargoRules r = (rules ?? AerodromeRules.Current).Cargo;
            switch (p.Kind)
            {
                case AirportPartKind.CargoShed: return (int)Math.Max(1, Math.Min(r.DaysShedMax, r.DaysShed + Math.Floor(AreaM2(p) / 100.0) * r.DaysShedPer100M2));
                case AirportPartKind.HighBay: return (int)r.DaysHighBay;
                case AirportPartKind.Vault: return (int)r.DaysVault;
                case AirportPartKind.BondedZone: return (int)r.DaysBondedZone;
                case AirportPartKind.SortHub: return (int)r.DaysSortHub;
                case AirportPartKind.MailCentre: return (int)r.DaysMailCentre;
                case AirportPartKind.TruckDocks: return (int)r.DaysTruckDocks;
                case AirportPartKind.LorryYard: return (int)r.DaysLorryYard;
                default: return (int)r.DaysRoom;
            }
        }

        /// <summary>Whether a part's upkeep is machinery's: an automated shed, a high-bay store, a cold room, a sort hub.</summary>
        public static bool Mechanical(AirportPart p) =>
            p.Kind == AirportPartKind.HighBay || p.Kind == AirportPartKind.ColdRoom || p.Kind == AirportPartKind.SortHub || (p.Kind == AirportPartKind.CargoShed && GradeOf(p) == CargoGrade.Automated);

        /// <summary>A cargo part's posts, all of the cargo firms' (a sort hub's are its integrator's: none while it stands empty, <see cref="IdlePosts"/>). A high-bay store runs by itself.</summary>
        public static int Posts(AirportPart p, AerodromeRules rules = null)
        {
            AirCargoRules r = (rules ?? AerodromeRules.Current).Cargo;
            double posts;
            switch (p.Kind)
            {
                case AirportPartKind.CargoShed: posts = AreaM2(p) / 1_000.0 * r.ShedJobs(GradeOf(p)); break;
                case AirportPartKind.SortHub: posts = r.HubJobs(HubSizeOf(p)); break;
                case AirportPartKind.MailCentre: posts = r.JobsMailCentre; break;
                case AirportPartKind.Vault: posts = r.JobsVault; break;
                case AirportPartKind.TruckDocks: posts = DocksOf(p) * r.JobsTruckDock; break;
                case AirportPartKind.LorryYard: posts = r.JobsLorryYard; break;
                default: posts = IsRoom(p.Kind) ? r.JobsRoom : 0; break;
            }

            return (int)Math.Round(posts, MidpointRounding.AwayFromZero);
        }

        /// <summary>
        /// What a cargo part draws from the grid, kW [G]: a shed 0.03, 0.05 or 0.12 a m² by
        /// grade and its high-bay store 0.05 more, a cold room 0.25, an animal centre 0.15, the
        /// other rooms 0.05, a sort hub 0.1, a mail centre 0.06; a truck dock 2; a lorry yard's
        /// lamps 0.002 a m².
        /// </summary>
        public static double GridLoadKw(AirportPart p)
        {
            double area = AreaM2(p);
            switch (p.Kind)
            {
                case AirportPartKind.CargoShed: return area * (GradeOf(p) == CargoGrade.Manual ? 0.03 : GradeOf(p) == CargoGrade.Standard ? 0.05 : 0.12);
                case AirportPartKind.ColdRoom: return area * 0.25;
                case AirportPartKind.AnimalCentre: return area * 0.15;
                case AirportPartKind.DangerousGoodsRoom:
                case AirportPartKind.Vault:
                case AirportPartKind.BondedZone:
                case AirportPartKind.HighBay: return area * 0.05;
                case AirportPartKind.SortHub: return area * 0.1;
                case AirportPartKind.MailCentre: return area * 0.06;
                case AirportPartKind.TruckDocks: return 2.0 * DocksOf(p);
                case AirportPartKind.LorryYard: return area * 0.002;
                default: return 0;
            }
        }

        // ---------------------------------------------------------------- limits

        /// <summary>Why a cargo part's numbers are not its kind's (English, for the log), or null: <see cref="AirportPartLimits.Problem"/> for these kinds and for a freighter stand.</summary>
        public static string Problem(AirportPart p)
        {
            if (p.Kind == AirportPartKind.Stand)
            {
                if (!IsFreighterStand(p)) return null;
                if (p.Stand != StandKind.Contact && p.Stand != StandKind.Remote) return $"A freighter stand is a contact or remote one, not {p.Stand}";
                return p.Bridges == 0 ? null : "A freighter stand has no passenger bridges";
            }

            string Range(string what, int v, int max) => v >= 0 && v <= max ? null : $"{what} {v} of a {p.Kind} is not from 0 to {max}";
            bool sized = p.SizeX != 0f || p.SizeZ != 0f;
            if (IsRoom(p.Kind))
            {
                if (sized) return $"A {p.Kind} has no footprint of its own";
                if (p.Value != 0) return $"Value {p.Value} of a {p.Kind} is not 0";
                return p.Count > 0 ? Range("Count", p.Count, MaxRoomM2) : $"A {p.Kind} needs its floor, m²";
            }

            switch (p.Kind)
            {
                case AirportPartKind.CargoShed:
                case AirportPartKind.SortHub:
                case AirportPartKind.HighBay: return Range("Value", p.Value, 2) ?? Range("Count", p.Count, 0);
                case AirportPartKind.MailCentre: return Range("Value", p.Value, 0) ?? Range("Count", p.Count, 0);
                case AirportPartKind.TruckDocks: return sized ? "Truck docks are as long as their doors" : Range("Value", p.Value, 0) ?? Range("Count", p.Count, MaxDocks);
                case AirportPartKind.LorryYard:
                {
                    if ((Range("Value", p.Value, 0) ?? Range("Count", p.Count, MaxBays)) is string bad) return bad;
                    double area = AreaM2(p);
                    return BaysOf(p) * (double)YardMinM2PerBay <= area + 0.01 ? null : $"A lorry yard of {area:0} m² does not hold {BaysOf(p)} bays";
                }

                default: return null;
            }
        }

        // ---------------------------------------------------------------- places

        /// <summary>A cargo building's footprint snapped up to whole bays, its depth to at least <see cref="MinDepthM"/> (a high-bay store's to one bay); the rest as given (decision AC15).</summary>
        public static void Snap(AirportPart p)
        {
            if (p == null || !(IsBuilding(p.Kind) || p.Kind == AirportPartKind.HighBay)) return;
            (float x, float z) = AirportPartCatalog.Size(p);
            p.SizeX = Bays(x) * BayM;
            p.SizeZ = Math.Max(Bays(z) * BayM, p.Kind == AirportPartKind.HighBay ? BayM : MinDepthM);
        }

        static int Bays(float metres) => Math.Max(1, (int)Math.Ceiling(metres / BayM - 0.01f));

        /// <summary>Whether a cargo building's footprint is whole bays.</summary>
        public static bool OnBays(AirportPart p)
        {
            (float x, float z) = AirportPartCatalog.Size(p);
            return Math.Abs(x - Bays(x) * BayM) < 0.05f && Math.Abs(z - Bays(z) * BayM) < 0.05f && (p.Kind == AirportPartKind.HighBay || z >= MinDepthM - 0.05f);
        }

        /// <summary>
        /// Puts a row of docks against the back of a cargo building: its middle
        /// <paramref name="across"/> metres along the wall (to the right of the building's
        /// front), moved in from the corners, turned to face the lorries. False, and
        /// nothing changed, when the wall is too short for its doors.
        /// </summary>
        public static bool PlaceDocks(AirportPart docks, AirportPart building, float across)
        {
            if (docks == null || building == null || !IsBuilding(building.Kind)) return false;
            (float w, float d) = AirportPartCatalog.Size(building);
            float room = w * 0.5f - DocksOf(docks) * DockPitchM * 0.5f;
            if (room < -0.01f) return false;
            room = Math.Max(0f, room);
            across = Math.Max(-room, Math.Min(room, across));
            docks.Points.Clear();
            docks.Points.Add(AirportTerminals.World(building, across, -(d + DockDepthM) * 0.5f));
            docks.HeadingDeg = AirportRunway.NormaliseDegrees(building.HeadingDeg + 180f);
            docks.SizeX = docks.SizeZ = 0f;
            return true;
        }

        /// <summary>The most truck docks a cargo building's back has room for.</summary>
        public static int MostDocks(AirportPart building) => (int)Math.Floor(AirportPartCatalog.Size(building).x / DockPitchM + 0.01f);

        /// <summary>The truck docks a cargo building should have: one for so many m², no more than its back has room for.</summary>
        public static int AdvisedDocks(AirportPart building, AerodromeRules rules = null) =>
            Math.Max(1, Math.Min(MostDocks(building), (int)Math.Ceiling(AreaM2(building) / (rules ?? AerodromeRules.Current).Cargo.M2PerTruckDock - 1e-9)));

        /// <summary>The cargo building whose back a row of docks stands against, built or being built, or null.</summary>
        public static AirportPart BuildingOfDocks(AirportPlan plan, AirportPart docks)
        {
            if (plan == null || docks == null) return null;
            foreach (AirportPart b in plan.Parts)
            {
                if (IsBuilding(b.Kind) && Against(b, docks)) return b;
            }

            return null;
        }

        static bool Against(AirportPart b, AirportPart docks)
        {
            (float w, float d) = AirportPartCatalog.Size(b);
            (float across, float ahead) = AirportTerminals.Local(b, docks.At);
            float half = DocksOf(docks) * DockPitchM * 0.5f;
            float turn = Math.Abs(AirportRunway.NormaliseDegrees(docks.HeadingDeg - b.HeadingDeg) - 180f);
            return turn <= 1f && Math.Abs(ahead + (d + DockDepthM) * 0.5f) <= DockReachM && Math.Abs(across) + half <= w * 0.5f + 0.25f;
        }

        /// <summary>The shed a room's point or a high-bay store's middle lies in, built or being built, or null.</summary>
        public static AirportPart ShedOf(AirportPlan plan, AirportPart inside)
        {
            if (plan == null || inside == null) return null;
            foreach (AirportPart b in plan.Of(AirportPartKind.CargoShed))
            {
                if (AirportTerminals.Inside(b, inside.At, 0.1f)) return b;
            }

            return null;
        }

        /// <summary>Whether a high-bay store lies wholly in a shed.</summary>
        static bool Holds(AirportPart shed, AirportPart rack)
        {
            (float w, float d) = AirportPartCatalog.Size(rack);
            foreach ((float a, float f) in new[] { (-0.5f, -0.5f), (0.5f, -0.5f), (0.5f, 0.5f), (-0.5f, 0.5f) })
            {
                if (!AirportTerminals.Inside(shed, AirportTerminals.World(rack, w * a, d * f), 0.1f)) return false;
            }

            return true;
        }

        /// <summary>The metres of a cargo building's front on an apron open on <paramref name="day"/> (<see cref="long.MinValue"/>: any), in steps of 5.</summary>
        public static int AirsideFaceM(AirportPlan plan, AirportPart building, long day = long.MinValue)
        {
            if (plan == null || building == null) return 0;
            (float w, float d) = AirportPartCatalog.Size(building);
            int steps = (int)Math.Floor(w / 5f + 0.01f), on = 0;
            for (int i = 0; i < steps; i++)
            {
                (float x, float z) q = AirportTerminals.World(building, -w * 0.5f + (i + 0.5f) * w / steps, d * 0.5f + 3f);
                foreach (AirportPart a in plan.Of(AirportPartKind.Apron))
                {
                    if (a.Points.Count < 3 || !OpenOn(a, day) || !AirportReview.InsidePolygon(a.Points, q)) continue;
                    on++;
                    break;
                }
            }

            return on * 5;
        }

        /// <summary>Whether a part is open on a day; <see cref="long.MinValue"/> counts every part, as the checks do.</summary>
        static bool OpenOn(AirportPart p, long day) => day == long.MinValue || p.IsOpenOn(day);
    }
}
