using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Air
{
    /// <summary>A ground vehicle yard as the ground service works it out: where its gate is, whether a road reaches it, the stands it serves and its fleet.</summary>
    public sealed class GroundYard
    {
        public AirportPart Part;
        public YardSetting Setting;

        /// <summary>The middle of its front, where its vehicles come out.</summary>
        public (float x, float z) Gate;

        /// <summary>Whether an apron road passes its gate.</summary>
        public bool Reached;

        /// <summary>How many stands it serves at most ("road serves N").</summary>
        public int Capacity;

        /// <summary>The stands it serves, by part id, in id order.</summary>
        public readonly List<int> Stands = new List<int>();

        /// <summary>Its fleet by <see cref="GroundPool"/>, how many of each are electric, and how many of each can work (electric ones beyond its chargers' reach stand idle).</summary>
        public int[] Fleet = new int[GroundVehicles.PoolCount], Electric = new int[GroundVehicles.PoolCount], Available = new int[GroundVehicles.PoolCount];

        /// <summary>The electric vehicles in all, and how many its charging bays keep going.</summary>
        public int ElectricVehicles, Charged;

        /// <summary>The largest letter of the stands it serves (which tugs and catering trucks it keeps).</summary>
        public CodeLetter Letter = CodeLetter.C;

        public int Vehicles
        {
            get
            {
                int n = 0;
                foreach (int f in Fleet) n += f;
                return n;
            }
        }
    }

    /// <summary>
    /// An airport of parts' ground service on a day (issue #1417 follow-up;
    /// docs/AVIATION.md "Ground handling"): the apron roads as a network, which
    /// stands an apron road reaches (decision AG3: one it does not reach does not
    /// open), which yard serves each stand (decision AG4: the nearest by road with
    /// room, "road serves N") and the vehicles each yard has for its turns. An
    /// airport still on version 1's counted vehicles (<see cref="AirportGround.Counted"/>)
    /// needs no roads and has enough of every vehicle. Plain arithmetic in a fixed
    /// order, the same on every machine.
    /// </summary>
    public sealed class GroundService
    {
        sealed class StandGround
        {
            public AirportPart Part;
            public bool Needs, Reached;
            public (float x, float z) Head, Tail, Access;
            public GroundYard Yard;
        }

        /// <summary>The apron roads' network has no runway in it.</summary>
        static readonly AirportRunway NoRunway = default;

        readonly Dictionary<int, StandGround> m_Stands = new Dictionary<int, StandGround>();
        readonly List<StandGround> m_Order = new List<StandGround>();
        readonly List<GroundYard> m_Yards = new List<GroundYard>();

        public AirportPlan Plan { get; }

        /// <summary>Whether the vehicles come from yards over apron roads (false: version 1's counted vehicles).</summary>
        public bool UsesYards { get; }

        /// <summary>The open apron roads as a network (its "runway" is none).</summary>
        public TaxiNetwork Roads { get; }

        /// <summary>The open yards, in part id order.</summary>
        public IReadOnlyList<GroundYard> Yards => m_Yards;

        /// <summary>The open stands, in part id order.</summary>
        public int StandCount => m_Order.Count;

        GroundService(AirportPlan plan, bool yards, TaxiNetwork roads)
        {
            Plan = plan;
            UsesYards = yards;
            Roads = roads;
        }

        /// <summary>A stand's head (the nose end, with the staging strip) and tail (where the plane enters), map metres.</summary>
        public static ((float x, float z) head, (float x, float z) tail) EndsOf(AirportPart stand)
        {
            (float w, float d) = AirportPartCatalog.StandSize(stand);
            double h = stand.HeadingDeg * Math.PI / 180;
            float fx = (float)Math.Sin(h), fz = (float)Math.Cos(h);
            (float x, float z) = stand.At;
            return ((x + fx * d * 0.5f, z + fz * d * 0.5f), (x - fx * d * 0.5f, z - fz * d * 0.5f));
        }

        /// <summary>A yard's gate: the middle of its front (its heading is the way it faces).</summary>
        public static (float x, float z) GateOf(AirportPart yard)
        {
            (float _, float d) = AirportPartCatalog.Size(yard);
            double h = yard.HeadingDeg * Math.PI / 180;
            (float x, float z) = yard.At;
            return (x + (float)Math.Sin(h) * d * 0.5f, z + (float)Math.Cos(h) * d * 0.5f);
        }

        /// <summary>Whether a stand of this letter needs an apron road (an old airport's stands never do: decision AC14).</summary>
        public static bool NeedsRoad(AirportPart stand, AerodromeRules rules)
        {
            if (stand.Has(AirportPart.LegacySize)) return false;
            CodeLetter letter = stand.Stand == StandKind.Mars ? (CodeLetter)Math.Max((int)CodeLetter.E, (int)stand.Letter) : stand.Letter;
            return letter >= rules.HandlingRoadLetter;
        }

        /// <summary>Works out the ground service of <paramref name="plan"/> with the parts <paramref name="open"/> lets through (null: all).</summary>
        public static GroundService For(AirportPlan plan, Func<AirportPart, bool> open = null, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            bool Open(AirportPart p) => open == null || open(p);
            var lines = new List<(IReadOnlyList<(float x, float z)> points, CodeLetter letter)>();
            if (plan != null)
            {
                foreach (AirportPart p in plan.Of(AirportPartKind.ServiceRoad))
                {
                    if (Open(p) && p.Points.Count >= 2) lines.Add((p.Points, CodeLetter.A));
                }
            }

            var g = new GroundService(plan, plan != null && plan.Ground == AirportGround.Yards, new TaxiNetwork(NoRunway, lines, 0f));
            if (plan == null) return g;
            bool anyRoad = g.Roads.EdgeCount > 0;
            foreach (AirportPart s in plan.Stands())
            {
                if (!Open(s)) continue;
                ((float x, float z) head, (float x, float z) tail) = EndsOf(s);
                var sg = new StandGround { Part = s, Head = head, Tail = tail, Needs = g.UsesYards && NeedsRoad(s, r) };
                if (anyRoad)
                {
                    double dh = g.Gap(head, out (float x, float z) atHead), dt = g.Gap(tail, out (float x, float z) atTail);
                    sg.Reached = Math.Min(dh, dt) <= r.HandlingRoadReachM;
                    sg.Access = dh <= dt ? head : tail;
                }
                else
                {
                    sg.Access = head;
                }

                g.m_Stands[s.Id] = sg;
                g.m_Order.Add(sg);
            }

            if (!g.UsesYards) return g;
            bool deIcing = false;
            foreach (AirportPart p in plan.Of(AirportPartKind.DeIcingPad)) deIcing |= Open(p);
            foreach (AirportPart y in plan.Of(AirportPartKind.GseYard))
            {
                if (!Open(y)) continue;
                var yard = new GroundYard { Part = y, Setting = plan.YardOf(y.Id), Gate = GateOf(y), Capacity = y.Value > 0 ? y.Value : r.HandlingYardStands };
                yard.Reached = anyRoad && g.Gap(yard.Gate, out _) <= r.HandlingYardReachM;
                g.m_Yards.Add(yard);
            }

            // Each stand to the nearest yard with room: every pair by drive, then stand and yard id (decision AG4).
            var pairs = new List<(double drive, int stand, int yard)>();
            for (int si = 0; si < g.m_Order.Count; si++)
            {
                StandGround sg = g.m_Order[si];
                for (int yi = 0; yi < g.m_Yards.Count; yi++)
                {
                    GroundYard yard = g.m_Yards[yi];
                    double drive;
                    if (sg.Reached && yard.Reached) drive = g.Roads.DriveLength(yard.Gate, sg.Access);
                    else if (!sg.Needs) drive = Distance(yard.Gate, sg.Access) * 1.3;   // across the apron itself
                    else continue;
                    if (double.IsInfinity(drive) || double.IsNaN(drive)) continue;
                    pairs.Add((drive, si, yi));
                }
            }

            pairs.Sort((a, b) => a.drive != b.drive ? a.drive.CompareTo(b.drive) : a.stand != b.stand ? a.stand.CompareTo(b.stand) : a.yard.CompareTo(b.yard));
            foreach ((double _, int si, int yi) in pairs)
            {
                StandGround sg = g.m_Order[si];
                GroundYard yard = g.m_Yards[yi];
                if (sg.Yard != null || yard.Stands.Count >= yard.Capacity) continue;
                sg.Yard = yard;
                yard.Stands.Add(sg.Part.Id);
            }

            foreach (GroundYard yard in g.m_Yards)
            {
                yard.Stands.Sort();
                var served = new List<AirportPart>();
                foreach (int id in yard.Stands)
                {
                    AirportPart s = g.m_Stands[id].Part;
                    served.Add(s);
                    CodeLetter l = s.Stand == StandKind.Mars ? (CodeLetter)Math.Max((int)CodeLetter.E, (int)s.Letter) : s.Letter;
                    if (l > yard.Letter) yard.Letter = l;
                }

                // Apron buses for the remote stands and the contact stands that board by bus (no gate within reach, #1416; AT5).
                yard.Fleet = GroundVehicles.Fleet(served, yard.Setting.FleetPct, deIcing, st => AirportTerminals.BoardsAs(plan, st, long.MinValue, r));
                yard.Electric = GroundVehicles.ElectricOf(yard.Fleet, yard.Setting.ElectricPct);
                foreach (int e in yard.Electric) yard.ElectricVehicles += e;
                yard.Charged = Math.Min(yard.ElectricVehicles, (int)Math.Floor(Math.Max(0, yard.Part.Count) * r.HandlingVehiclesPerCharger + 1e-9));
                // The electric vehicles past the chargers' reach stand idle, taken from the pools in order.
                int idle = yard.ElectricVehicles - yard.Charged;
                for (int p = 0; p < GroundVehicles.PoolCount; p++)
                {
                    int off = Math.Min(idle, yard.Electric[p]);
                    yard.Available[p] = yard.Fleet[p] - off;
                    idle -= off;
                }
            }

            return g;
        }

        /// <summary>How far a point is from the nearest apron road's centre line, metres (infinity without roads).</summary>
        public double Gap((float x, float z) p, out (float x, float z) at)
        {
            at = p;
            if (Roads.EdgeCount == 0) return double.PositiveInfinity;
            Roads.Nearest(p, false, out at, out float _);
            return Distance(p, at);
        }

        static double Distance((float x, float z) a, (float x, float z) b) => Math.Sqrt((a.x - b.x) * (double)(a.x - b.x) + (a.z - b.z) * (double)(a.z - b.z));

        StandGround Of(int standId) => m_Stands.TryGetValue(standId, out StandGround s) ? s : null;

        /// <summary>Whether a stand opens (decision AG3): always on counted vehicles, for a stand that needs no apron road, or where the rules do not ask for one; else only when an apron road reaches it.</summary>
        public bool Opens(AirportPart stand, AerodromeRules rules = null)
        {
            if (!UsesYards || stand == null) return true;
            StandGround s = Of(stand.Id);
            if (s == null || !s.Needs) return true;
            return s.Reached || !(rules ?? AerodromeRules.Current).HandlingRoadRequired;
        }

        /// <summary>Whether an apron road reaches the stand (head or tail).</summary>
        public bool Reached(int standId) => Of(standId)?.Reached ?? false;

        /// <summary>Whether the stand needs an apron road.</summary>
        public bool NeedsRoad(int standId) => Of(standId)?.Needs ?? false;

        /// <summary>The yard serving a stand, or null.</summary>
        public GroundYard YardOf(int standId) => Of(standId)?.Yard;

        /// <summary>Where a stand's vehicles come and go: its head or tail, the one nearer an apron road.</summary>
        public (float x, float z) AccessOf(int standId) => Of(standId)?.Access ?? (0f, 0f);

        /// <summary>The handler that turns planes round at a stand: its yard's, else the airport company.</summary>
        public AirportHandler HandlerOf(int standId)
        {
            GroundYard y = YardOf(standId);
            return (y != null ? Plan?.Handler(y.Setting.HandlerId) : null) ?? Plan?.Handler(0);
        }

        /// <summary>
        /// The vehicles a turn at a stand may draw on, by <see cref="GroundPool"/>: its
        /// yard's that can work; none without a yard; null (enough of each) on counted
        /// vehicles, and at a stand that needs no apron road and has no yard (a light
        /// aircraft's, served across the apron by the airport's own small kit).
        /// </summary>
        public int[] PoolsFor(int standId)
        {
            if (!UsesYards) return null;
            StandGround s = Of(standId);
            // Not one of its stands (a flight's first guess, an old stand): no pools to wait on.
            if (s == null) return null;
            if (s.Yard != null) return s.Yard.Available;
            return s.Needs ? new int[GroundVehicles.PoolCount] : null;
        }

        /// <summary>The share of the airport's open stands the stand's yard serves (its turns share the yard's vehicles): 1 on counted vehicles or without a yard.</summary>
        public double ShareOf(int standId)
        {
            GroundYard y = UsesYards ? YardOf(standId) : null;
            return y == null || m_Order.Count == 0 ? 1.0 : y.Stands.Count / (double)m_Order.Count;
        }

        /// <summary>Other stands the stand's yard serves: the turns that share its vehicles at the busiest.</summary>
        public int PeersOf(int standId)
        {
            GroundYard y = UsesYards ? YardOf(standId) : null;
            return y == null ? 0 : Math.Max(0, y.Stands.Count - 1);
        }

        /// <summary>
        /// Whether an apron road's centre line runs through a stand's aircraft (the
        /// stand without its staging strip, less the 1.8 m least clearance; the
        /// handling research's ≥ 3 m preferred, 1.8 m the limit).
        /// </summary>
        public static bool RunsThrough(AirportPart road, AirportPart stand, AerodromeRules rules = null)
        {
            if (road == null || stand == null || road.Points.Count < 2) return false;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            (float w, float d) = AirportPartCatalog.StandSize(stand, r);
            float strip = stand.Has(AirportPart.LegacySize) ? 0f : r.StagingStripM;
            const float clearance = 1.8f;
            double h = stand.HeadingDeg * Math.PI / 180;
            float fx = (float)Math.Sin(h), fz = (float)Math.Cos(h), rx = fz, rz = -fx;
            (float cx, float cz) = stand.At;
            (float a, float b) Local((float x, float z) q) => ((q.x - cx) * rx + (q.z - cz) * rz, (q.x - cx) * fx + (q.z - cz) * fz);
            float minA = -w * 0.5f + clearance, maxA = w * 0.5f - clearance, minB = -d * 0.5f + clearance, maxB = d * 0.5f - strip - clearance;
            if (minA >= maxA || minB >= maxB) return false;
            for (int i = 0; i + 1 < road.Points.Count; i++)
            {
                if (SegmentHitsBox(Local(road.Points[i]), Local(road.Points[i + 1]), minA, maxA, minB, maxB)) return true;
            }

            return false;
        }

        /// <summary>Liang–Barsky: whether a segment enters an axis-aligned box.</summary>
        static bool SegmentHitsBox((float a, float b) p, (float a, float b) q, float minA, float maxA, float minB, float maxB)
        {
            double t0 = 0, t1 = 1, da = q.a - p.a, db = q.b - p.b;
            bool Clip(double den, double num)
            {
                if (Math.Abs(den) < 1e-12) return num >= 0;
                double t = num / den;
                if (den < 0)
                {
                    if (t > t1) return false;
                    if (t > t0) t0 = t;
                }
                else
                {
                    if (t < t0) return false;
                    if (t < t1) t1 = t;
                }

                return true;
            }

            return Clip(-da, p.a - minA) && Clip(da, maxA - p.a) && Clip(-db, p.b - minB) && Clip(db, maxB - p.b) && t0 <= t1;
        }
    }

    /// <summary>
    /// Ground handling at an airport of parts (issue #1417 follow-up, decisions
    /// AC7, AG3, AG4, AT5; docs/AVIATION.md "Ground handling"): its checks, the
    /// handling fee each turn earns its handler and the licence fees, the fleets'
    /// yearly cost, and the posts licensed handlers employ.
    /// </summary>
    public static class AirportHandling
    {
        /// <summary>The handling fees the city's airport company earns (a city-run airport), and the licence fees licensed handlers pay it.</summary>
        public const string FeeLine = "tariff:airport_handling";
        public const string LicenceLine = "tariff:airport_handling_licence";

        /// <summary>A yard's workshop and parking: €1.5 M and its pavement at €200 a m² [E]; a charging bay €40 000 [E].</summary>
        public const long YardBaseEuros = 1_500_000, ChargerEuros = 40_000;

        /// <summary>The charging bays a yard of <paramref name="stands"/> stands (0: the rules' yard size) needs for <paramref name="electricPct"/> percent of its fleet electric: about 8 vehicles a stand [E].</summary>
        public static int ChargersFor(int stands, int electricPct, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            int n = stands > 0 ? stands : r.HandlingYardStands;
            double share = Math.Max(0, Math.Min(100, electricPct)) / 100.0;
            return (int)Math.Ceiling(share * 8 * n / Math.Max(0.5, r.HandlingVehiclesPerCharger) - 1e-9);
        }

        /// <summary>The colours the HUD offers for a handler's vehicles, 0xRRGGBB: the airport company's yellow first, then ones that tell apart on an apron.</summary>
        public static readonly uint[] LiveryPalette =
        {
            AirportPlan.CompanyColour, 0x3070C0, 0xC8322B, 0x2E8B57, 0xF07A1A, 0x7A3FA0, 0x17A2A2, 0xD94F8C, 0xF2F2EE, 0x8A9097, 0x24313F, 0x8CC63F,
        };

        /// <summary>
        /// The colour a handler's vehicles are drawn in, 0xRRGGBB (issue #1432): its own;
        /// the airport company's (the operator's) for the company, a handler that is not there and
        /// one that has no colour set (0).
        /// </summary>
        public static uint LiveryOf(AirportPlan plan, int handlerId)
        {
            uint own = plan?.Handler(handlerId)?.Colour ?? 0;
            if (own != 0) return own;
            uint company = plan?.Handler(0)?.Colour ?? 0;
            return company != 0 ? company : AirportPlan.CompanyColour;
        }

        /// <summary>The first colour of the palette no handler of the plan has; the first after the company's when all are taken.</summary>
        public static uint FreeColour(AirportPlan plan)
        {
            foreach (uint c in LiveryPalette)
            {
                bool taken = false;
                if (plan != null)
                {
                    foreach (AirportHandler h in plan.Handlers) taken |= LiveryOf(plan, h.Id) == c;
                }

                if (!taken) return c;
            }

            return LiveryPalette[1];
        }

        /// <summary>A fleet's life, years (the assets' 12): its yearly share of the price.</summary>
        public const int FleetLifeYears = 12;

        /// <summary>A yard's footprint for the stands it serves, metres (across its front, deep): 60 × 40 for ten (handling research [E]), deeper or shallower in proportion, at least 60 × 20.</summary>
        public static (float x, float z) YardSize(int stands) => (60f, Math.Max(20f, 4f * Math.Max(1, stands)));

        /// <summary>The handling fee for one turn of an aircraft of so many seats, cents (decision AC7).</summary>
        public static long FeeCents(int seats, bool wideBody, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            double fee = Math.Max(0, seats) * (double)r.HandlingFeeCentsPerSeat * (wideBody ? r.HandlingWideBodyFactor : 1.0);
            return (long)Math.Round(fee);
        }

        /// <summary>The handling fee of a freighter's turn, cents: by the tonnes it can carry (<see cref="AirCargoRules.FreighterHandlingEurT"/>, issue #1421).</summary>
        public static long FreighterFeeCents(AircraftDesign d, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            return (long)Math.Round(AirportCargo.HoldKg(d, r) / 1_000.0 * r.Cargo.FreighterHandlingEurT * 100);
        }

        /// <summary>
        /// Books a landed plane's handling at an airport of parts (decision AC7): the
        /// fee for its turn goes to its stand's handler. The airport company's is the
        /// operator's: the city's (<see cref="FeeLine"/>) when it runs the airport, else
        /// the concessionaire's, who pays the city its share. A licensed handler (or a
        /// self-handling airline) keeps it and pays the operator the licence fee
        /// (<see cref="LicenceLine"/>, or a concession's share of it). What the city got, cents, for
        /// <paramref name="flightsMilli"/> thousandths of real turns (<see cref="AirportCharges.RealFlightsMilli"/>).
        /// </summary>
        public static long Book(Airport airport, MunicipalBudget budget, Aircraft plane, AerodromeRules rules = null, long flightsMilli = AirportCharges.OneFlight)
        {
            if (airport?.Plan == null || plane?.Type == null) return 0;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            AircraftDesign d = plane.Type.Design;
            int seats = d.Seats > 0 ? d.Seats : Airports.AircraftOfLength(plane.Type.Length)?.Seats ?? 0;
            long fee = d.Freighter ? FreighterFeeCents(d, r) : FeeCents(seats, d.Letter >= CodeLetter.D, r);   // a freighter's by the tonne (issue #1421)
            if (fee <= 0) return 0;
            AirportLayout layout = airport.Layout;
            AirportHandler handler = layout?.Ground?.HandlerOf(plane.Stand) ?? airport.Plan.Handler(0);
            bool company = handler == null || handler.Kind == HandlerKind.AirportCompany;
            long operatorGets = company ? fee : fee * r.HandlingLicenceFeeBp / 10_000;
            if (operatorGets <= 0) return 0;
            long city;
            string line = company ? FeeLine : LicenceLine;
            if (airport.Plan.Ownership == AirportOwnership.Concession)
            {
                city = operatorGets * r.ConcessionFeeBp / 10_000;
                line = AirportCharges.ConcessionLine;
            }
            else
            {
                city = operatorGets;
            }

            city = AirportCharges.ForFlights(city, flightsMilli);
            if (city > 0) budget?.Receive(line, city);
            return city;
        }

        /// <summary>
        /// What the city pays a year for its airport company's fleets (decision AG4),
        /// cents: each yard of the company's at an airport the city runs, its vehicles'
        /// price over their life plus their upkeep, and the diesel or electricity they
        /// use over the rules' km a year. Nothing on counted vehicles, a concession or a
        /// licensed handler's yard (they pay their own).
        /// </summary>
        public static long FleetCentsPerYear(Airport airport, AerodromeRules rules = null)
        {
            if (airport?.Plan == null || airport.Plan.Ownership != AirportOwnership.City) return 0;
            GroundService g = airport.Layout?.Ground;
            if (g == null || !g.UsesYards) return 0;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            long electricity = Roads.RoadCostRules.Current?.TariffElectricityCentsPerKwh ?? 20;
            long total = 0;
            foreach (GroundYard y in g.Yards)
            {
                AirportHandler h = airport.Plan.Handler(y.Setting.HandlerId);
                if (h != null && h.Kind != HandlerKind.AirportCompany) continue;
                total += FleetCentsPerYear(y, r, electricity);
            }

            return total;
        }

        /// <summary>One yard's fleet's cost a year, cents (see <see cref="FleetCentsPerYear(Airport, AerodromeRules)"/>).</summary>
        public static long FleetCentsPerYear(GroundYard y, AerodromeRules r, long electricityCentsPerKwh)
        {
            double cents = 0;
            for (int p = 0; p < GroundVehicles.PoolCount; p++)
            {
                int electric = y.Electric[p], diesel = y.Fleet[p] - electric;
                foreach ((int n, bool e) in new[] { (diesel, false), (electric, true) })
                {
                    if (n <= 0) continue;
                    double price = GroundVehicles.UnitPrice((GroundPool)p, y.Letter, e) * 100.0;
                    double energy = GroundVehicles.EnergyPerKm((GroundPool)p, y.Letter, e) * r.HandlingKmPerVehicleYear * (e ? electricityCentsPerKwh : r.HandlingDieselCentsPerLitre);
                    cents += n * (price / FleetLifeYears + price * r.HandlingFleetUpkeepBp / 10_000.0 + energy);
                }
            }

            return (long)Math.Round(cents);
        }

        /// <summary>What a yard's fleet costs to buy, cents (the airport company leases it: <see cref="FleetCentsPerYear(Airport, AerodromeRules)"/>).</summary>
        public static long FleetPriceCents(GroundYard y)
        {
            long cents = 0;
            for (int p = 0; p < GroundVehicles.PoolCount; p++)
            {
                int electric = y.Electric[p], diesel = y.Fleet[p] - electric;
                cents += diesel * GroundVehicles.UnitPrice((GroundPool)p, y.Letter, false) * 100 + electric * GroundVehicles.UnitPrice((GroundPool)p, y.Letter, true) * 100;
            }

            return cents;
        }

        /// <summary>A yard's posts for the handler (decision AC4) [E]: four in the workshop and one for each two stands it serves.</summary>
        public static int YardPosts(AirportPart yard, AerodromeRules rules = null) =>
            4 + (yard.Value > 0 ? yard.Value : (rules ?? AerodromeRules.Current).HandlingYardStands) / 2;

        /// <summary>
        /// The handler posts licensed handlers employ at an airport on its day
        /// (decision AC7): the stands their yards serve (each stand's 20) and their
        /// yards'. The city never pays them.
        /// </summary>
        public static int LicensedPosts(Airport airport)
        {
            if (airport?.Plan == null) return 0;
            GroundService g = airport.Layout?.Ground;
            if (g == null || !g.UsesYards) return 0;
            var by = new Dictionary<AirportEmployer, int>();
            int posts = 0;
            foreach (GroundYard y in g.Yards)
            {
                AirportHandler h = airport.Plan.Handler(y.Setting.HandlerId);
                if (h == null || h.Kind == HandlerKind.AirportCompany) continue;
                posts += YardPosts(y.Part);
                foreach (int id in y.Stands)
                {
                    by.Clear();
                    AirportPart s = airport.Plan.Find(id);
                    if (s != null) AirportPartCatalog.AddPosts(s, by);
                    posts += by.TryGetValue(AirportEmployer.Handler, out int n) ? n : 0;
                }
            }

            return posts;
        }

        /// <summary>The handlers working at an airport: those with an open yard serving a stand (the airport company too when a stand has no yard).</summary>
        public static int WorkingHandlers(GroundService g)
        {
            if (g == null) return 0;
            if (!g.UsesYards) return 1;
            var ids = new HashSet<int>();
            foreach (GroundYard y in g.Yards)
            {
                if (y.Stands.Count > 0) ids.Add(y.Setting.HandlerId);
            }

            return Math.Max(1, ids.Count);
        }

        /// <summary>
        /// The ground handling checks of an airport of parts (added to
        /// <see cref="AirportReview.Check"/>): an apron road through a stand's aircraft
        /// refuses (named on the later of the two parts); a stand no apron road reaches
        /// warns that it will not open (decision AG3); one no yard serves, a yard no
        /// road reaches, a yard short of charging bays, and too few handlers for the
        /// rules (EU: two above 2 M passengers, decision AC7) warn.
        /// </summary>
        public static void Check(AirportLayout layout, List<AirportFinding> found, AerodromeRules rules = null)
        {
            if (layout?.Plan == null || found == null) return;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            AirportPlan plan = layout.Plan;
            void Warn(string m, int id, params object[] args) => found.Add(new AirportFinding(FindingLevel.Warn, m, id, args));

            List<AirportPart> stands = plan.Stands();
            foreach (AirportPart road in plan.Of(AirportPartKind.ServiceRoad))
            {
                foreach (AirportPart s in stands)
                {
                    // TRANSLATORS: A check of the airport tool: an apron service road (for the ground vehicles) runs where a parked plane stands.
                    if (GroundService.RunsThrough(road, s, r)) found.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("An apron road runs through a stand."), Math.Max(road.Id, s.Id)));
                }
            }

            GroundService g = layout.Ground;
            if (g == null || !g.UsesYards) return;
            foreach (AirportPart s in stands)
            {
                if (g.NeedsRoad(s.Id) && !g.Reached(s.Id))
                {
                    // TRANSLATORS: A check of the airport tool: no apron service road comes to a stand's head or tail, so the stand stays shut.
                    if (r.HandlingRoadRequired) Warn(Translations.Mark("No apron road reaches this stand: it will not open."), s.Id);
                    // TRANSLATORS: A check of the airport tool: no apron service road comes to a stand, so its vehicles cross the apron.
                    else Warn(Translations.Mark("No apron road reaches this stand."), s.Id);
                    continue;
                }

                // TRANSLATORS: A check of the airport tool: no ground vehicle yard has room to serve a stand, so its turnarounds wait for vehicles.
                if (g.NeedsRoad(s.Id) && g.YardOf(s.Id) == null) Warn(Translations.Mark("No vehicle yard serves this stand: its turns wait for vehicles."), s.Id);
            }

            foreach (GroundYard y in g.Yards)
            {
                // TRANSLATORS: A check of the airport tool: a ground vehicle yard's gate is not on an apron service road.
                if (!y.Reached) Warn(Translations.Mark("No apron road reaches this vehicle yard."), y.Part.Id);
                int idle = y.ElectricVehicles - y.Charged;
                // TRANSLATORS: A check of the airport tool: a ground vehicle yard has too few charging bays; {0} is how many electric vehicles stand idle.
                if (idle > 0) Warn(Translations.Mark("Too few charging bays: {0} electric vehicles stand idle."), y.Part.Id, idle);
            }

            if (r.HandlingMinHandlers > 1 && WorkingHandlers(g) < r.HandlingMinHandlers)
            {
                AirportCapacity c = AirportReview.Capacity(layout, long.MinValue, null, r);
                if (c.PassengersPerYear > r.HandlingMinHandlersPassengers)
                {
                    // TRANSLATORS: A check of the airport tool: the rules ask a busy airport for competing ground handlers; {0} is millions of passengers a year, {1} how many handlers.
                    Warn(Translations.Mark("Above {0} million passengers a year the rules ask for at least {1} ground handlers."), 0,
                        Math.Round(r.HandlingMinHandlersPassengers / 1e6, 1), r.HandlingMinHandlers);
                }
            }
        }
    }
}
