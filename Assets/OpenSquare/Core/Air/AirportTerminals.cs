using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Air
{
    /// <summary>The links of a terminal's capacity chain (issue #1416), in the order a passenger meets them; the slowest names the bottleneck.</summary>
    public enum TerminalLink : byte
    {
        /// <summary>Check-in desks and bag drops (departing).</summary>
        CheckIn,

        /// <summary>Security lanes (departing).</summary>
        Security,

        /// <summary>Passport and customs desks, both ways, at an airport that takes international flights (decision AT2).</summary>
        Passport,

        /// <summary>Gate lounges and bus gates joined to the terminal: boarding (departing), the same doors arriving.</summary>
        Gates,

        /// <summary>Baggage reclaim belts (arriving).</summary>
        Reclaim,

        /// <summary>The kerb, the car parks and the stations: how passengers reach and leave the terminal (decision AT4).</summary>
        Landside,
    }

    /// <summary>The IATA ADRM service bands (research §2.2), of a link's capacity against the passengers the airside brings: green, yellow and red in the panel.</summary>
    public enum ServiceBand : byte
    {
        OverDesign,
        Optimum,
        SubOptimum,
        UnderProvided,
    }

    /// <summary>
    /// What serves an airport's terminal from the city's network (decision AT4):
    /// the railway and metro stations in its hall or rail hub (their exits are
    /// terminal entrances) and the bus and coach stops by its kerb. The simulation
    /// finds them (<c>AirportSystem</c>); not saved, worked out again from what is built.
    /// </summary>
    public struct TerminalAccess
    {
        public int RailStations, MetroStations, BusStops;

        public bool Any => RailStations > 0 || MetroStations > 0 || BusStops > 0;

        public override string ToString() => $"rail {RailStations}, metro {MetroStations}, bus {BusStops}";
    }

    /// <summary>
    /// A terminal's capacity as a chain of processors (issue #1416, research §8.3):
    /// each link's passengers an hour, both ways together; the least of them, the
    /// link that sets it (and its first part), and its service band against the
    /// passengers the runway and stands bring.
    /// </summary>
    public sealed class TerminalChain
    {
        /// <summary>A link the airport does not need (passport control at a domestic airport; the landside when every passenger comes by train).</summary>
        public const int Unlimited = int.MaxValue;

        public const int LinkCount = 6;

        /// <summary>Each link's passengers an hour, both ways (<see cref="Unlimited"/>: not needed).</summary>
        public readonly int[] Links = new int[LinkCount];

        /// <summary>The first part of each link (0: none).</summary>
        public readonly int[] PartOf = new int[LinkCount];

        /// <summary>The least link, and which.</summary>
        public int PassengersPerHour;
        public TerminalLink Bottleneck;

        /// <summary>The part that sets it (0: none, a link with nothing built).</summary>
        public int BottleneckPartId => PartOf[(int)Bottleneck];

        /// <summary>The passengers an hour the runway and the stands bring: what the bands are measured against.</summary>
        public int AirsidePassengersPerHour;

        /// <summary>The share of passengers the stations take off the roads (0 to 1).</summary>
        public double TransitShare;

        /// <summary>The farthest gate joined to the terminal: its walk from the hall (metres, people movers not counted), its part, whether a people mover is on its way.</summary>
        public int FarthestWalkM, FarthestGateId;
        public bool PeopleMover;

        public bool International;

        public int this[TerminalLink link] => Links[(int)link];

        /// <summary>A link's service band: over 1.5 times the airside's passengers over-designed, from 1 optimum, from 0.8 sub-optimum, below under-provided [E].</summary>
        public ServiceBand Band(TerminalLink link)
        {
            int have = Links[(int)link];
            if (have == Unlimited) return ServiceBand.Optimum;
            double need = Math.Max(1, AirsidePassengersPerHour);
            double ratio = have / need;
            return ratio > 1.5 ? ServiceBand.OverDesign : ratio >= 1.0 ? ServiceBand.Optimum : ratio >= 0.8 ? ServiceBand.SubOptimum : ServiceBand.UnderProvided;
        }
    }

    /// <summary>
    /// Terminals built from parts (issue #1416; docs/AVIATION.md "Terminals"):
    /// the processor hall, a drawn footprint snapped to bays (decision AC15)
    /// holding counted processors as modules (AT1); piers, satellites and
    /// connectors; gate lounges and bus gates; the kerb, car parks and the rail
    /// hub (AT4); the support buildings (AT6). Their prices, build days, posts,
    /// heights and grid loads; which hall a module is in and which gate a contact
    /// stand's bridges reach; the walk from the hall to each gate; the capacity
    /// chain (<see cref="Chain"/>) that replaces the single terminal figure; the
    /// checks; and the shops' and car parks' takings.
    ///
    /// The seam for stations from parts (#1362): a terminal building is a
    /// footprint with counted processors (its modules, found by the footprint
    /// that holds them) and boarding places as modules on its faces (gate
    /// lounges, bus gates), so a station-parts system can take them over as a
    /// station building with platform modules. The modular-hub seam (#1367) is
    /// the rail hub: a station standing in it, or in the hall, is a terminal
    /// entrance. The cargo parts (#1421) are <see cref="AirportCargo"/>'s, their
    /// loading places too (<see cref="AirportCargo.LoadingPlaces"/>). Plain arithmetic in the parts' order,
    /// the same on every machine.
    /// </summary>
    public static partial class AirportTerminals
    {
        /// <summary>A hall's bay, metres: across its front and deep (research §8.2, decision AC15).</summary>
        public const float BayM = 18f, BayDepthM = 36f;

        /// <summary>How far outside a building's footprint, or a pier's side, a gate or a joining pier may stand and still be part of it, metres.</summary>
        public const float JoinM = 15f;

        /// <summary>How far from a hall or kerb a bus or coach stop serves the terminal, metres.</summary>
        public const float BusReachM = 150f;

        // ---------------------------------------------------------------- kinds

        /// <summary>Whether a kind is one of the terminals' (40 to 59).</summary>
        public static bool IsTerminalKind(AirportPartKind k) => k >= AirportPartKind.ProcessorHall && k <= AirportPartKind.GaTerminal;

        /// <summary>A processor counted in a terminal building (decision AT1).</summary>
        public static bool IsModule(AirportPartKind k) => k >= AirportPartKind.CheckIn && k <= AirportPartKind.Retail;

        /// <summary>A building passengers walk through: the hall and the satellites.</summary>
        public static bool IsTerminalBuilding(AirportPartKind k) => k == AirportPartKind.ProcessorHall || k == AirportPartKind.Satellite;

        /// <summary>A gate: a gate lounge or a bus gate.</summary>
        public static bool IsGate(AirportPartKind k) => k == AirportPartKind.GateLounge || k == AirportPartKind.BusGate;

        /// <summary>A part with a footprint the airport's ground checks take as a building (the strip, the taxiways' clearance, the height layer).</summary>
        public static bool IsBuilding(AirportPartKind k) =>
            k == AirportPartKind.ProcessorHall || k == AirportPartKind.Satellite || k == AirportPartKind.CarPark || k == AirportPartKind.Catering ||
            k == AirportPartKind.MaintenanceBase || k == AirportPartKind.Hotel || k == AirportPartKind.Utilities || k == AirportPartKind.GaTerminal;

        /// <summary>
        /// Landside parts: the kerb, the car parks, the rail hub and the hotel. They
        /// stand outside the airport's fenced ground (<see cref="AirportLayout.Area"/>),
        /// by the city's roads; the ground under each is checked on its own.
        /// </summary>
        public static bool IsLandside(AirportPartKind k) =>
            k == AirportPartKind.Kerb || k == AirportPartKind.CarPark || k == AirportPartKind.RailHub || k == AirportPartKind.Hotel || AirportCargo.IsLandside(k);

        /// <summary>
        /// Landside parts with ground of their own outside the fence, which nothing else may lie over (#1695): car parks, hotels,
        /// truck docks and lorry yards. Not the kerb, a line along a road, nor the rail hub, a box under the ground.
        /// </summary>
        public static bool HasLandsideGround(AirportPartKind k) => IsLandside(k) && k != AirportPartKind.Kerb && k != AirportPartKind.RailHub;

        /// <summary>The terminal building the landside faces: the first terminal (the old single part) or processor hall, or null.</summary>
        public static AirportPart MainBuilding(AirportPlan plan)
        {
            if (plan == null) return null;
            foreach (AirportPart p in plan.Parts)
            {
                if (p.Kind == AirportPartKind.Terminal || p.Kind == AirportPartKind.ProcessorHall) return p;
            }

            return null;
        }

        /// <summary>Whether an airport has a terminal built from parts (a processor hall), so the chain is its terminal's capacity.</summary>
        public static bool HasHall(AirportPlan plan) => plan != null && plan.Count(AirportPartKind.ProcessorHall) > 0;

        // ---------------------------------------------------------------- sizes, models, prices

        /// <summary>A gate lounge's floor for the aircraft of its letter, m² (research: C 180, E 350, F 500, from the PANYNJ ratios).</summary>
        public static double LoungeAreaM2(CodeLetter letter) => letter <= CodeLetter.B ? 90 : letter == CodeLetter.C ? 180 : letter == CodeLetter.D ? 270 : letter == CodeLetter.E ? 350 : 500;

        /// <summary>Passengers a gate lounge seats and stands, at 1.2 m² each (ADRM: 1.7 seated, 1.2 standing, 60 % seated).</summary>
        public static int LoungePax(CodeLetter letter) => (int)(LoungeAreaM2(letter) / 1.2);

        /// <summary>The floor one unit of a module takes, m², queue included (research §2.3): a check-in desk or bag drop 34, a security lane 200, a passport desk 25, a reclaim belt 400 (wide-body 700), shops their own m².</summary>
        public static double UnitAreaM2(AirportPart module) => module.Kind switch
        {
            AirportPartKind.CheckIn => 34,
            AirportPartKind.BagDrop => 34,
            AirportPartKind.Security => 200,
            AirportPartKind.Passport => 25,
            AirportPartKind.Reclaim => WideBelt(module) ? 700 : 400,
            AirportPartKind.Retail => 1,
            _ => 0,
        };

        /// <summary>The floor a module takes, m².</summary>
        public static double ModuleAreaM2(AirportPart module) => UnitAreaM2(module) * Math.Max(0, module.Count);

        /// <summary>Whether a reclaim belt is a wide-body one (letter D and up).</summary>
        public static bool WideBelt(AirportPart module) => module.Letter >= CodeLetter.D;

        /// <summary>A building's levels (1 to 3; a car park up to 8).</summary>
        public static int Levels(AirportPart p) => Math.Max(1, Math.Min(p.Kind == AirportPartKind.CarPark ? 8 : 3, p.Value));

        /// <summary>A terminal building's floor, m²: its footprint by its levels.</summary>
        public static double FloorM2(AirportPart b)
        {
            (float x, float z) = AirportPartCatalog.Size(b);
            return (double)x * z * Levels(b);
        }

        /// <summary>The footprint a terminal part takes when it gives none, metres (across its front, deep).</summary>
        public static (float x, float z) DefaultSize(AirportPart p) => p.Kind switch
        {
            AirportPartKind.ProcessorHall => (BayM * 6, BayDepthM),
            AirportPartKind.Satellite => (BayM * 6, BayDepthM),
            AirportPartKind.GateLounge => ((float)Math.Sqrt(LoungeAreaM2(p.Letter) * 2), (float)Math.Sqrt(LoungeAreaM2(p.Letter) / 2)),
            AirportPartKind.BusGate => (24f, 12f),
            AirportPartKind.CarPark => CarParkSize(p.Count, Levels(p)),
            AirportPartKind.RailHub => (200f, 30f),
            AirportPartKind.Catering => (120f, 80f),
            AirportPartKind.MaintenanceBase => (120f, 80f),
            AirportPartKind.Hotel => (60f, 25f),
            AirportPartKind.Utilities => (40f, 30f),
            AirportPartKind.GaTerminal => (40f, 25f),
            _ => (0f, 0f),
        };

        /// <summary>A car park's footprint for its spaces and levels, metres: 25 m² a space and its aisle on each level [E].</summary>
        public static (float x, float z) CarParkSize(int spaces, int levels)
        {
            double area = Math.Max(400, Math.Max(1, spaces) * 25.0 / Math.Max(1, levels));
            float deep = (float)Math.Min(80, Math.Sqrt(area / 2));
            return ((float)(area / deep), deep);
        }

        /// <summary>A hall's or satellite's footprint snapped up to whole bays (decision AC15); the rest as given.</summary>
        public static void Snap(AirportPart p)
        {
            AirportCargo.Snap(p);   // the cargo buildings to their own bays (#1421)
            if (p == null || !IsTerminalBuilding(p.Kind)) return;
            (float x, float z) = AirportPartCatalog.Size(p);
            p.SizeX = Math.Max(1, (int)Math.Ceiling(x / BayM - 0.01f)) * BayM;
            p.SizeZ = Math.Max(1, (int)Math.Ceiling(z / BayDepthM - 0.01f)) * BayDepthM;
            p.Value = Levels(p);
        }

        /// <summary>The model a terminal part is drawn with (empty: a plain block, <see cref="SlabOf"/>): the halls and satellites as a terminal stretched to their footprint, a pier as #1425's pier pieces (wide-body from letter D).</summary>
        public static string DefaultAsset(AirportPart p)
        {
            string pack = AirportPartCatalog.Pack;
            switch (p?.Kind)
            {
                case AirportPartKind.ProcessorHall:
                case AirportPartKind.Satellite:
                    return pack + (Levels(p) >= 2 ? "terminal-large" : "terminal-small");
                case AirportPartKind.Pier:
                    return pack + (p.Letter >= CodeLetter.D ? "terminal-pier-wide" : "terminal-pier");
                case AirportPartKind.MaintenanceBase:
                    return pack + "hangar";
                default:
                    return string.Empty;
            }
        }

        /// <summary>The footprint of the model a terminal part is drawn with, metres: a part of another footprint stretches it.</summary>
        public static (float x, float z) ModelSize(AirportPart p) => p.Kind switch
        {
            AirportPartKind.ProcessorHall => Levels(p) >= 2 ? (244f, 75f) : (83f, 42f),
            AirportPartKind.Satellite => Levels(p) >= 2 ? (244f, 75f) : (83f, 42f),
            AirportPartKind.MaintenanceBase => (153f, 61.6f),
            _ => DefaultSize(p),
        };

        /// <summary>A pier model's length along its centre line, and its depth (the corridor's width), metres (#1425's models).</summary>
        public static (float length, float width) PierModel(CodeLetter letter) => letter >= CodeLetter.D ? (200f, 28.12f) : (102f, 28.12f);

        /// <summary>A pier's corridor width, metres: its own, else 25 (code C) or 35 (D and up) [E: research 25–40 m].</summary>
        public static float PierWidth(AirportPart p) => p.WidthM > 0f ? p.WidthM : p.Letter >= CodeLetter.D ? 35f : 25f;

        /// <summary>A building's height for the airport's height checks, metres [E].</summary>
        public static float HeightOf(AirportPart p) => p.Kind switch
        {
            AirportPartKind.ProcessorHall => Levels(p) == 1 ? 14f : Levels(p) == 2 ? 25f : 32f,
            AirportPartKind.Satellite => Levels(p) == 1 ? 14f : Levels(p) == 2 ? 25f : 32f,
            AirportPartKind.Pier => 14f,
            AirportPartKind.Connector => p.Has(AirportPart.Tunnel) ? 0f : 8f,
            AirportPartKind.CarPark => Levels(p) <= 1 ? 0f : Levels(p) * 3f,
            AirportPartKind.Catering => 12f,
            AirportPartKind.MaintenanceBase => 28f,
            AirportPartKind.Hotel => 40f,
            AirportPartKind.Utilities => 15f,
            AirportPartKind.GaTerminal => 8f,
            _ => 0f,
        };

        /// <summary>
        /// What a terminal part costs, cents [E, research §7]: a hall or satellite
        /// €3 500 a m² of floor on one level, €5 500 on more; a check-in desk €150 000,
        /// a bag drop €250 000, a security lane €1.5 M, a passport desk €200 000, a
        /// reclaim belt €2.5 M (wide-body €4 M), shops €1 500 a m² fitted; a pier
        /// €5 000 a m²; a walkway €10 000 a metre, a people mover €80 000; a gate
        /// lounge its floor at €5 500 and €300 000; a bus gate €1.5 M; the kerb
        /// €4 000 a metre; a car park €3 800 a surface space, €18 500 a multi-storey
        /// one; a rail hub's box €15 000 a m²; catering €3 000 a m², a maintenance
        /// base €1 500, a hotel €150 000 a room, a utilities plant €20 M, a
        /// general-aviation terminal €3 000 a m².
        /// </summary>
        public static long PriceCents(AirportPart p)
        {
            const long euro = 100;
            (float x, float z) = AirportPartCatalog.Size(p);
            double area = (double)x * z;
            int n = Math.Max(0, p.Count);
            switch (p.Kind)
            {
                case AirportPartKind.ProcessorHall:
                case AirportPartKind.Satellite:
                    return (long)Math.Round(FloorM2(p) * (Levels(p) == 1 ? 3_500.0 : 5_500.0)) * euro;
                case AirportPartKind.CheckIn: return 150_000L * n * euro;
                case AirportPartKind.BagDrop: return 250_000L * n * euro;
                case AirportPartKind.Security: return 1_500_000L * n * euro;
                case AirportPartKind.Passport: return 200_000L * n * euro;
                case AirportPartKind.Reclaim: return (WideBelt(p) ? 4_000_000L : 2_500_000L) * n * euro;
                case AirportPartKind.Retail: return 1_500L * n * euro;
                case AirportPartKind.Pier: return (long)Math.Round(p.Length * PierWidth(p) * 5_000.0) * euro;
                case AirportPartKind.Connector: return (long)Math.Round(p.Length * (p.Has(AirportPart.PeopleMover) ? 80_000.0 : 10_000.0)) * euro;
                case AirportPartKind.GateLounge: return ((long)Math.Round(LoungeAreaM2(p.Letter) * 5_500.0) + 300_000) * euro;
                case AirportPartKind.BusGate: return 1_500_000L * euro;
                case AirportPartKind.Kerb: return (long)Math.Round(p.Length * 4_000.0) * euro;
                case AirportPartKind.CarPark: return (Levels(p) <= 1 ? 3_800L : 18_500L) * Math.Max(1, n) * euro;
                case AirportPartKind.RailHub: return (long)Math.Round(area * 15_000.0) * euro;
                case AirportPartKind.Catering: return (long)Math.Round(area * 3_000.0) * euro;
                case AirportPartKind.MaintenanceBase: return (long)Math.Round(area * 1_500.0) * euro;
                case AirportPartKind.Hotel: return 150_000L * Math.Max(1, n == 0 ? 300 : n) * euro;
                case AirportPartKind.Utilities: return 20_000_000L * euro;
                case AirportPartKind.GaTerminal: return (long)Math.Round(area * 3_000.0) * euro;
                default: return 0;
            }
        }

        /// <summary>Days a terminal part takes to build [E]: a hall or satellite 240 and a day a 50 m² of floor (at most 900); desks 30, a security lane 60, a reclaim belt 90, shops 60; a pier 300 and a day a 20 m; a walkway 180, a people mover 540; a gate lounge 120, a bus gate 60; the kerb 90; a car park 60 (multi-storey 300); a rail hub 720; catering and a maintenance base 300, a hotel 540, utilities 360, a general-aviation terminal 240.</summary>
        public static int BuildDays(AirportPart p)
        {
            switch (p.Kind)
            {
                case AirportPartKind.ProcessorHall:
                case AirportPartKind.Satellite:
                    return Math.Min(900, 240 + (int)(FloorM2(p) / 50));
                case AirportPartKind.CheckIn:
                case AirportPartKind.BagDrop:
                case AirportPartKind.Passport:
                    return 30;
                case AirportPartKind.Security: return 60;
                case AirportPartKind.Reclaim: return 90;
                case AirportPartKind.Retail: return 60;
                case AirportPartKind.Pier: return 300 + (int)(p.Length / 20f);
                case AirportPartKind.Connector: return p.Has(AirportPart.PeopleMover) ? 540 : 180;
                case AirportPartKind.GateLounge: return 120;
                case AirportPartKind.BusGate: return 60;
                case AirportPartKind.Kerb: return 90;
                case AirportPartKind.CarPark: return Levels(p) <= 1 ? 60 : 300;
                case AirportPartKind.RailHub: return 720;
                case AirportPartKind.Catering:
                case AirportPartKind.MaintenanceBase:
                    return 300;
                case AirportPartKind.Hotel: return 540;
                case AirportPartKind.Utilities: return 360;
                case AirportPartKind.GaTerminal: return 240;
                default: return 30;
            }
        }

        /// <summary>Whether a terminal part's upkeep is a mechanical system's: bag drops, security lanes, reclaim belts and people movers.</summary>
        public static bool Mechanical(AirportPart p) =>
            p.Kind == AirportPartKind.BagDrop || p.Kind == AirportPartKind.Security || p.Kind == AirportPartKind.Reclaim ||
            (p.Kind == AirportPartKind.Connector && p.Has(AirportPart.PeopleMover));

        /// <summary>
        /// A terminal part's posts by employer (decision AC4) [E]: a hall or
        /// satellite a post a 400 m² of floor (at least 10) for the operator; a
        /// check-in desk 3, a bag drop 1, a reclaim belt 2, a gate lounge or bus gate
        /// 4 for the handler; a security lane 8 for the operator; a passport desk 4
        /// border officers; shops one a 25 m²; a pier 4 and a people mover 10 for the
        /// operator; a car park 2 and one a 500 spaces; the caterer one a 40 m², the
        /// maintenance firm one a 50 m², a hotel one a two rooms, a general-aviation
        /// terminal 15 (tenants); a utilities plant 12 for the operator.
        /// </summary>
        public static void AddPosts(AirportPart p, Dictionary<AirportEmployer, int> into)
        {
            void Add(AirportEmployer e, int n)
            {
                if (n <= 0) return;
                into.TryGetValue(e, out int had);
                into[e] = had + n;
            }

            (float x, float z) = AirportPartCatalog.Size(p);
            double area = (double)x * z;
            int n = Math.Max(0, p.Count);
            switch (p.Kind)
            {
                case AirportPartKind.ProcessorHall:
                case AirportPartKind.Satellite:
                    Add(AirportEmployer.Operator, Math.Max(10, (int)(FloorM2(p) / 400)));
                    break;
                case AirportPartKind.CheckIn: Add(AirportEmployer.Handler, 3 * n); break;
                case AirportPartKind.BagDrop: Add(AirportEmployer.Handler, n); break;
                case AirportPartKind.Security: Add(AirportEmployer.Operator, 8 * n); break;
                case AirportPartKind.Passport: Add(AirportEmployer.Border, 4 * n); break;
                case AirportPartKind.Reclaim: Add(AirportEmployer.Handler, 2 * n); break;
                case AirportPartKind.Retail: Add(AirportEmployer.Shops, n / 25); break;
                case AirportPartKind.Pier: Add(AirportEmployer.Operator, 4); break;
                case AirportPartKind.Connector: if (p.Has(AirportPart.PeopleMover)) Add(AirportEmployer.Operator, 10); break;
                case AirportPartKind.GateLounge:
                case AirportPartKind.BusGate:
                    Add(AirportEmployer.Handler, 4);
                    break;
                case AirportPartKind.CarPark: Add(AirportEmployer.Operator, 2 + n / 500); break;
                case AirportPartKind.Catering: Add(AirportEmployer.Tenant, (int)(area / 40)); break;
                case AirportPartKind.MaintenanceBase: Add(AirportEmployer.Tenant, (int)(area / 50)); break;
                case AirportPartKind.Hotel: Add(AirportEmployer.Tenant, Math.Max(1, (n == 0 ? 300 : n) / 2)); break;
                case AirportPartKind.Utilities: Add(AirportEmployer.Operator, 12); break;
                case AirportPartKind.GaTerminal: Add(AirportEmployer.Tenant, 15); break;
            }
        }

        /// <summary>
        /// What a terminal part draws from the grid, kW (decision AT6) [E: hubs draw
        /// 30–100 MW]: a hall or satellite 0.12 kW a m² of floor, a pier 0.08 a m²; a
        /// security lane 15, a reclaim belt 30, a bag drop 3, a check-in desk 1, shops
        /// 0.3 a m²; a people mover 1.5 a metre, a walkway 0.05; a multi-storey car
        /// park 0.1 a space, a surface one 0.02; the caterer 0.3 a m², a maintenance
        /// base 0.08, a hotel 3 a room, a utilities plant 2 000 (its chillers and
        /// pumps), a general-aviation terminal 0.1 a m².
        /// </summary>
        public static double GridLoadKw(AirportPart p)
        {
            (float x, float z) = AirportPartCatalog.Size(p);
            double area = (double)x * z;
            int n = Math.Max(0, p.Count);
            return p.Kind switch
            {
                AirportPartKind.ProcessorHall => FloorM2(p) * 0.12,
                AirportPartKind.Satellite => FloorM2(p) * 0.12,
                AirportPartKind.Pier => p.Length * PierWidth(p) * 0.08,
                AirportPartKind.Security => 15.0 * n,
                AirportPartKind.Reclaim => 30.0 * n,
                AirportPartKind.BagDrop => 3.0 * n,
                AirportPartKind.CheckIn => 1.0 * n,
                AirportPartKind.Retail => 0.3 * n,
                AirportPartKind.Connector => p.Length * (p.Has(AirportPart.PeopleMover) ? 1.5 : 0.05),
                AirportPartKind.CarPark => (Levels(p) <= 1 ? 0.02 : 0.1) * n,
                AirportPartKind.Catering => area * 0.3,
                AirportPartKind.MaintenanceBase => area * 0.08,
                AirportPartKind.Hotel => 3.0 * (n == 0 ? 300 : n),
                AirportPartKind.Utilities => 2_000.0,
                AirportPartKind.GaTerminal => area * 0.1,
                _ => AirportCargo.GridLoadKw(p),   // the cargo parts' (#1421), 0 for the rest
            };
        }

        /// <summary>The plain block a terminal part's piece is drawn as while it has no model (a car park's by <see cref="AirportCarPark"/>) (width, depth, height, metres; zero: skipped).</summary>
        public static (float x, float z, float height) SlabOf(in AirportPiece piece, AirportPart part)
        {
            if (part == null) return (0f, 0f, 0f);
            switch (piece.Kind)
            {
                case AirportPieceKind.Kerb: return (piece.ScaleX * KerbPieceM, 6f, 0.25f);
                case AirportPieceKind.Connector: return (piece.ScaleX * ConnectorPieceM, 8f, part.Has(AirportPart.Tunnel) ? 0f : 6f);
                case AirportPieceKind.CarPark:
                case AirportPieceKind.SupportBuilding:
                {
                    (float x, float z) = AirportPartCatalog.Size(part);
                    float h = Math.Max(0.15f, HeightOf(part));
                    return (x, z, h);
                }
                default: return (0f, 0f, 0f);
            }
        }

        /// <summary>The kerb's and a connector's pieces along their lines, metres.</summary>
        public const float KerbPieceM = 20f, ConnectorPieceM = 20f;

        // ---------------------------------------------------------------- where things are

        /// <summary>A building part's frame: a point's metres across its front (right of its facing) and towards its front from its middle.</summary>
        public static (float across, float ahead) Local(AirportPart b, (float x, float z) q)
        {
            double h = b.HeadingDeg * Math.PI / 180;
            float fx = (float)Math.Sin(h), fz = (float)Math.Cos(h), rx = fz, rz = -fx;
            float dx = q.x - b.At.x, dz = q.z - b.At.z;
            return (dx * rx + dz * rz, dx * fx + dz * fz);
        }

        /// <summary>A point of a building part's frame on the map.</summary>
        public static (float x, float z) World(AirportPart b, float across, float ahead)
        {
            double h = b.HeadingDeg * Math.PI / 180;
            float fx = (float)Math.Sin(h), fz = (float)Math.Cos(h), rx = fz, rz = -fx;
            return (b.At.x + rx * across + fx * ahead, b.At.z + rz * across + fz * ahead);
        }

        /// <summary>Whether a point lies in a building's footprint, or within <paramref name="margin"/> of it.</summary>
        public static bool Inside(AirportPart b, (float x, float z) q, float margin = 0f)
        {
            (float w, float d) = AirportPartCatalog.Size(b);
            (float a, float f) = Local(b, q);
            return Math.Abs(a) <= w * 0.5f + margin && Math.Abs(f) <= d * 0.5f + margin;
        }

        /// <summary>The terminal building (hall or satellite) holding a module or gate, open on <paramref name="day"/>, or null; the first by id when footprints overlap.</summary>
        public static AirportPart BuildingOf(AirportPlan plan, AirportPart module, long day = long.MinValue, float margin = 2f)
        {
            if (plan == null || module == null) return null;
            foreach (AirportPart b in plan.Parts)
            {
                if (!IsTerminalBuilding(b.Kind) || !Open(b, day)) continue;
                if (Inside(b, module.At, margin)) return b;
            }

            return null;
        }

        static bool Open(AirportPart p, long day) => day == long.MinValue || p.IsOpenOn(day);

        /// <summary>A contact or MARS stand's head: the middle of its front edge, where its bridges are.</summary>
        public static (float x, float z) StandHead(AirportPart stand)
        {
            (float _, float depth) = AirportPartCatalog.StandSize(stand);
            double h = stand.HeadingDeg * Math.PI / 180;
            return (stand.At.x + (float)Math.Sin(h) * depth * 0.5f, stand.At.z + (float)Math.Cos(h) * depth * 0.5f);
        }

        /// <summary>The gate lounge a contact or MARS stand's bridges reach (the nearest open one within <see cref="AerodromeRules.BridgeReachM"/> of its head), or null.</summary>
        public static AirportPart GateOf(AirportPlan plan, AirportPart stand, long day = long.MinValue, AerodromeRules rules = null)
        {
            if (plan == null || stand == null || AirportCargo.IsFreighterStand(stand) || !(stand.Stand == StandKind.Contact || stand.Stand == StandKind.Mars)) return null;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            (float x, float z) head = StandHead(stand);
            AirportPart best = null;
            double bestD = r.BridgeReachM;
            foreach (AirportPart g in plan.Parts)
            {
                if (g.Kind != AirportPartKind.GateLounge || !Open(g, day)) continue;
                double d = Dist(head, g.At);
                if (d <= bestD)
                {
                    best = g;
                    bestD = d;
                }
            }

            return best;
        }

        /// <summary>
        /// How a stand's passengers board at an airport with a processor hall: a
        /// contact or MARS stand whose bridges reach no gate lounge boards by bus,
        /// as a remote stand; the rest as their kind. An airport with no hall boards
        /// as phase 1 did (every contact stand by its bridges).
        /// </summary>
        public static StandKind BoardsAs(AirportPlan plan, AirportPart stand, long day = long.MinValue, AerodromeRules rules = null)
        {
            if (stand == null) return StandKind.Remote;
            if (!HasHall(plan) || !(stand.Stand == StandKind.Contact || stand.Stand == StandKind.Mars)) return stand.Stand;
            return GateOf(plan, stand, day, rules) != null ? stand.Stand : StandKind.Remote;
        }

        // ---------------------------------------------------------------- walking

        /// <summary>The walk to one gate (<see cref="Walks"/>): metres on foot from the hall's middle (people movers not counted), and whether a people mover is on the way.</summary>
        public struct GateWalk
        {
            public int GateId;
            public double WalkM;
            public bool PeopleMover;
        }

        sealed class AreaState
        {
            public AirportPart Part;
            public double Walk = double.MaxValue;
            public bool Mover;
            public (float x, float z) Entry;
            public bool Done;

            /// <summary>The area it is entered from (null: a hall, where the walks start).</summary>
            public AreaState From;
        }

        /// <summary>
        /// The walk from the hall to each gate joined to it (open on <paramref name="day"/>):
        /// through the halls (rectilinear in their frames from their middles, where
        /// security is), along piers (from the end that joins a building or another
        /// pier), over connectors (a people mover's ride not walked) and through
        /// satellites. A gate belongs to the buildings and piers whose footprint or
        /// side holds it (within <see cref="JoinM"/>); a pier or connector joins at an
        /// end inside another's footprint or by its side. Gates not joined to any hall
        /// are left out. Deterministic: parts in id order, the shortest walk first.
        /// </summary>
        public static List<GateWalk> Walks(AirportPlan plan, long day = long.MinValue)
        {
            var result = new List<GateWalk>();
            if (plan == null) return result;
            List<AreaState> areas = Explore(plan, day);
            foreach (AirportPart g in plan.Parts)
            {
                if (!IsGate(g.Kind) || !Open(g, day)) continue;
                AreaState best = AreaOf(areas, g, out double walk);
                if (best != null) result.Add(new GateWalk { GateId = g.Id, WalkM = walk, PeopleMover = best.Mover });
            }

            return result;
        }

        /// <summary>The area a gate is walked to through (the shortest way), and the walk; null when none joined to a hall holds it.</summary>
        static AreaState AreaOf(List<AreaState> areas, AirportPart gate, out double walk)
        {
            walk = double.MaxValue;
            AreaState best = null;
            foreach (AreaState s in areas)
            {
                if (!s.Done || s.Part.Kind == AirportPartKind.Connector || !Holds(s.Part, gate.At)) continue;
                double w = s.Walk + Within(s, gate.At);
                if (w < walk)
                {
                    walk = w;
                    best = s;
                }
            }

            return best;
        }

        /// <summary>The halls, piers, connectors and satellites open on a day, each with its shortest walk from a hall and the area it is entered from.</summary>
        static List<AreaState> Explore(AirportPlan plan, long day)
        {
            var areas = new List<AreaState>();
            foreach (AirportPart p in plan.Parts)
            {
                if (!Open(p, day)) continue;
                if (IsTerminalBuilding(p.Kind) || ((p.Kind == AirportPartKind.Pier || p.Kind == AirportPartKind.Connector) && p.Points.Count >= 2))
                {
                    var s = new AreaState { Part = p };
                    if (p.Kind == AirportPartKind.ProcessorHall)
                    {
                        s.Walk = 0;
                        s.Entry = p.At;
                    }

                    areas.Add(s);
                }
            }

            // Dijkstra over the areas (few: a linear pass for the next is enough).
            while (true)
            {
                AreaState next = null;
                foreach (AreaState s in areas)
                {
                    if (!s.Done && s.Walk < double.MaxValue && (next == null || s.Walk < next.Walk)) next = s;
                }

                if (next == null) break;
                next.Done = true;
                foreach (AreaState other in areas)
                {
                    if (other.Done) continue;
                    if (!Joins(next.Part, other.Part, out (float x, float z) at)) continue;
                    double walk = next.Walk + Within(next, at);
                    bool mover = next.Mover;
                    if (other.Part.Kind == AirportPartKind.Connector && other.Part.Has(AirportPart.PeopleMover)) mover = true;
                    if (walk < other.Walk)
                    {
                        other.Walk = walk;
                        other.Entry = at;
                        other.Mover = mover;
                        other.From = next;
                    }
                }
            }

            return areas;
        }

        /// <summary>Whether an area (a building, or a pier's side) holds a point.</summary>
        static bool Holds(AirportPart area, (float x, float z) q)
        {
            if (IsTerminalBuilding(area.Kind)) return Inside(area, q, JoinM);
            if (area.Kind == AirportPartKind.Pier) return DistanceToLine(q, area.Points, out _) <= PierWidth(area) * 0.5f + JoinM;
            return false;
        }

        /// <summary>Whether <paramref name="to"/> (a pier or connector, or a building a line ends in) is joined to <paramref name="from"/>, and where one enters it.</summary>
        static bool Joins(AirportPart from, AirportPart to, out (float x, float z) at)
        {
            at = default;
            bool fromLine = from.Kind == AirportPartKind.Pier || from.Kind == AirportPartKind.Connector;
            bool toLine = to.Kind == AirportPartKind.Pier || to.Kind == AirportPartKind.Connector;
            if (toLine)
            {
                // A line joins at an end standing in the building, or by the side of the pier or line it leaves.
                foreach ((float x, float z) end in new[] { to.Points[0], to.Points[to.Points.Count - 1] })
                {
                    if (fromLine ? DistanceToLine(end, from.Points, out _) <= LineHalf(from) + JoinM : Inside(from, end, JoinM))
                    {
                        at = end;
                        return true;
                    }
                }

                return false;
            }

            if (!fromLine) return false;   // buildings join only through piers and connectors
            foreach ((float x, float z) end in new[] { from.Points[0], from.Points[from.Points.Count - 1] })
            {
                if (Inside(to, end, JoinM))
                {
                    at = end;
                    return true;
                }
            }

            return false;
        }

        static float LineHalf(AirportPart line) => line.Kind == AirportPartKind.Pier ? PierWidth(line) * 0.5f : 5f;

        /// <summary>The walk inside an area from where one entered it to a point: rectilinear in a building, along a pier's line and across it; a people mover's ride counts nothing.</summary>
        static double Within(AreaState s, (float x, float z) q)
        {
            AirportPart p = s.Part;
            if (IsTerminalBuilding(p.Kind))
            {
                (float a0, float f0) = Local(p, s.Entry);
                (float a1, float f1) = Local(p, q);
                return Math.Abs(a1 - a0) + Math.Abs(f1 - f0);
            }

            if (p.Kind == AirportPartKind.Connector && p.Has(AirportPart.PeopleMover)) return 0;
            double side = DistanceToLine(q, p.Points, out double along);
            DistanceToLine(s.Entry, p.Points, out double entryAlong);
            return Math.Abs(along - entryAlong) + (p.Kind == AirportPartKind.Pier ? side : 0);
        }

        /// <summary>A point's distance to a polyline, and how far along it its nearest point is, metres.</summary>
        static double DistanceToLine((float x, float z) q, IReadOnlyList<(float x, float z)> line, out double along)
        {
            along = 0;
            if (line.Count == 0) return double.MaxValue;
            if (line.Count == 1) return Dist(q, line[0]);
            double best = double.MaxValue, run = 0;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                float d = TaxiNetwork.Distance(q, line[i], line[i + 1], out float t);
                double seg = Dist(line[i], line[i + 1]);
                if (d < best)
                {
                    best = d;
                    along = run + seg * t;
                }

                run += seg;
            }

            return best;
        }

        static double Dist((float x, float z) a, (float x, float z) b)
        {
            double dx = a.x - b.x, dz = a.z - b.z;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        // ---------------------------------------------------------------- capacity

        /// <summary>The share of passengers a terminal's stations take off the roads (decision AT4): a railway station's, a metro's, the buses', together at most the rules' cap; 0 to 1.</summary>
        public static double TransitShare(in TerminalAccess access, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            double pct = (access.RailStations > 0 ? r.RailSharePct : 0) + (access.MetroStations > 0 ? r.MetroSharePct : 0) + (access.BusStops > 0 ? r.BusSharePct : 0);
            return Math.Max(0, Math.Min(r.TransitShareMaxPct, pct)) / 100.0;
        }

        /// <summary>
        /// The capacity chain of an airport's terminal of parts on <paramref name="day"/>
        /// (null when it has no processor hall: its old single terminal figure stands).
        /// Each link both ways, from the processors in its open halls and satellites
        /// (research §8.3, the [E] rates of <see cref="AerodromeRules"/>):
        /// check-in (desks and bag drops) and security twice their departing rate;
        /// passport desks (when a hall takes international flights) their rate both
        /// ways; the gates twice the loads their lounges and bus gates board in an
        /// hour, each at most its lounge's passengers; the reclaim belts twice the
        /// flights they unload, a narrow belt at most its largest flight; the
        /// landside the kerb and car parks over the share that comes by road.
        /// <paramref name="passengersPerMovement"/> is the design aircraft's load;
        /// <paramref name="airside"/> what the runway and stands bring, for the bands.
        /// </summary>
        public static TerminalChain Chain(AirportPlan plan, long day, int passengersPerMovement, int airside, in TerminalAccess access, AerodromeRules rules = null)
        {
            if (!HasHall(plan)) return null;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            var c = new TerminalChain { AirsidePassengersPerHour = airside };
            int ppm = Math.Max(1, passengersPerMovement);
            double checkIn = 0, security = 0, passport = 0, reclaim = 0, gates = 0, kerb = 0, parks = 0;
            bool international = false;
            void First(TerminalLink link, AirportPart p)
            {
                if (c.PartOf[(int)link] == 0) c.PartOf[(int)link] = p.Id;
            }

            foreach (AirportPart p in plan.Parts)
            {
                if (!Open(p, day)) continue;
                if (p.Kind == AirportPartKind.ProcessorHall && p.Has(AirportPart.International)) international = true;
                if (IsModule(p.Kind) && BuildingOf(plan, p, day) == null) continue;   // a processor outside any open hall does nothing
                int n = Math.Max(0, p.Count);
                switch (p.Kind)
                {
                    case AirportPartKind.CheckIn:
                        checkIn += n * r.CheckInPaxPerHour;
                        First(TerminalLink.CheckIn, p);
                        break;
                    case AirportPartKind.BagDrop:
                        checkIn += n * r.BagDropPaxPerHour;
                        First(TerminalLink.CheckIn, p);
                        break;
                    case AirportPartKind.Security:
                        security += n * r.SecurityPaxPerHour;
                        First(TerminalLink.Security, p);
                        break;
                    case AirportPartKind.Passport:
                        passport += n * r.PassportPaxPerHour;
                        First(TerminalLink.Passport, p);
                        break;
                    case AirportPartKind.Reclaim:
                        // A narrow belt takes a flight of up to its largest at a time; a wide belt twice that; a wide-body flight takes two narrow belts.
                        reclaim += n * (60.0 / r.ReclaimMinutes) * r.ReclaimNarrowMaxPax * (WideBelt(p) ? 2 : ppm > r.ReclaimNarrowMaxPax ? 0.5 : 1);
                        First(TerminalLink.Reclaim, p);
                        break;
                    case AirportPartKind.Kerb:
                        kerb += p.Length * 1_000.0 / r.KerbMPerThousand;
                        First(TerminalLink.Landside, p);
                        break;
                    case AirportPartKind.CarPark:
                        parks += n * r.CarParkPaxPerHourPerSpace;
                        First(TerminalLink.Landside, p);
                        break;
                    case AirportPartKind.RailHub:
                        First(TerminalLink.Landside, p);
                        break;
                }
            }

            int farthestId = 0;
            double farthest = 0;
            bool mover = false;
            foreach (GateWalk w in Walks(plan, day))
            {
                AirportPart g = plan.Find(w.GateId);
                if (g.Kind == AirportPartKind.GateLounge) gates += 60.0 / r.GateCycleMin * Math.Min(ppm, LoungePax(g.Letter));
                else gates += 60.0 / r.BusGateCycleMin * ppm;
                if (c.PartOf[(int)TerminalLink.Gates] == 0) c.PartOf[(int)TerminalLink.Gates] = g.Id;
                if (w.WalkM > farthest)
                {
                    farthest = w.WalkM;
                    farthestId = w.GateId;
                    mover = w.PeopleMover;
                }
            }

            c.FarthestWalkM = (int)Math.Round(farthest);
            c.FarthestGateId = farthestId;
            c.PeopleMover = mover;
            c.International = international;
            c.TransitShare = TransitShare(access, r);
            double road = 1 - c.TransitShare;

            int Pax(double v) => v >= TerminalChain.Unlimited ? TerminalChain.Unlimited : (int)Math.Floor(v + 1e-6);
            c.Links[(int)TerminalLink.CheckIn] = Pax(2 * checkIn);
            c.Links[(int)TerminalLink.Security] = Pax(2 * security);
            c.Links[(int)TerminalLink.Passport] = international ? Pax(passport) : TerminalChain.Unlimited;
            c.Links[(int)TerminalLink.Gates] = Pax(2 * gates);
            c.Links[(int)TerminalLink.Reclaim] = Pax(2 * reclaim);
            c.Links[(int)TerminalLink.Landside] = road <= 1e-6 ? TerminalChain.Unlimited : Pax((kerb + parks) / road);

            c.PassengersPerHour = TerminalChain.Unlimited;
            for (int i = 0; i < TerminalChain.LinkCount; i++)
            {
                if (c.Links[i] < c.PassengersPerHour)
                {
                    c.PassengersPerHour = c.Links[i];
                    c.Bottleneck = (TerminalLink)i;
                }
            }

            if (c.PassengersPerHour == TerminalChain.Unlimited) c.PassengersPerHour = 0;   // cannot happen: check-in is always a link
            return c;
        }

        // ---------------------------------------------------------------- money

        /// <summary>The car park spaces an airport's passengers want on a day it handles all it can: the road share that parks, for its days.</summary>
        public static double SpacesWanted(in AirportCapacity capacity, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            return capacity.PassengersPerDay / 2.0 * ((1 - (capacity.Chain?.TransitShare ?? 0)) * r.ParkSharePct / 100.0) * r.ParkStayDays;
        }

        /// <summary>
        /// What one departing passenger brings the airport's operator besides the
        /// charges, cents (decisions AT3, AT4): the shops' share,
        /// <see cref="AerodromeRules.RetailCentsPerPax"/> scaled by their floor
        /// against <see cref="AerodromeRules.RetailM2PerMillion"/> of the airport's
        /// passengers a year (at most full); and parking: the road share that parks
        /// (<see cref="AerodromeRules.ParkSharePct"/>) for its days at the fee,
        /// scaled down when the spaces fall short of them. Nothing at an airport
        /// without a processor hall.
        /// </summary>
        public static (long retail, long parking) EarningsPerDeparting(AirportPlan plan, long day, in AirportCapacity capacity, AerodromeRules rules = null)
        {
            if (!HasHall(plan)) return (0, 0);
            AerodromeRules r = rules ?? AerodromeRules.Current;
            double shops = 0, spaces = 0;
            foreach (AirportPart p in plan.Parts)
            {
                if (!Open(p, day)) continue;
                if (p.Kind == AirportPartKind.Retail && BuildingOf(plan, p, day) != null) shops += Math.Max(0, p.Count);
                if (p.Kind == AirportPartKind.CarPark) spaces += Math.Max(0, p.Count);
            }

            long retail = 0;
            double full = r.RetailM2PerMillion * Math.Max(1, capacity.PassengersPerYear) / 1_000_000.0;
            if (shops > 0) retail = (long)Math.Round(r.RetailCentsPerPax * Math.Min(1.0, shops / Math.Max(1.0, full)));

            long parking = 0;
            double road = 1 - (capacity.Chain?.TransitShare ?? 0);
            double parkers = road * r.ParkSharePct / 100.0;
            if (spaces > 0 && parkers > 0)
            {
                double need = SpacesWanted(capacity, r);
                double fill = need > 0 ? Math.Min(1.0, spaces / need) : 1.0;
                parking = (long)Math.Round(parkers * fill * r.ParkStayDays * r.ParkingCentsPerDay);
            }

            return (retail, parking);
        }

        // ---------------------------------------------------------------- checks

        /// <summary>
        /// The terminal's checks (issue #1416), added to <paramref name="found"/>:
        /// refused, a processor outside any terminal building, processors with no room
        /// left in their building (<see cref="AerodromeRules.UsableFloorShare"/>), and a
        /// pier or walkway across a taxiway's object clearance; warned, a hall missing
        /// a link of the chain, international flights with no passport control, a
        /// terminal with no kerb or station, a contact stand whose bridges reach no
        /// gate, remote stands with no bus gate, a gate not joined to the terminal,
        /// wide-body flights without a wide belt, and the walk to the farthest gate
        /// (<see cref="AerodromeRules.WalkPreferredM"/>; past
        /// <see cref="AerodromeRules.WalkLimitM"/> without a people mover).
        /// </summary>
        public static void Check(AirportLayout layout, List<AirportFinding> found, AerodromeRules rules = null)
        {
            AirportPlan plan = layout?.Plan;
            if (plan == null) return;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            void Warn(string m, int id, params object[] args) => found.Add(new AirportFinding(FindingLevel.Warn, m, id, args));
            void Refuse(string m, int id) => found.Add(new AirportFinding(FindingLevel.Refuse, m, id));

            // Processors in their buildings, with room for them.
            var used = new Dictionary<int, (double area, int newest)>();
            foreach (AirportPart p in plan.Parts)
            {
                if (!IsModule(p.Kind)) continue;
                AirportPart b = BuildingOf(plan, p);
                if (b == null || (p.Kind != AirportPartKind.Retail && b.Kind != AirportPartKind.ProcessorHall && p.Kind != AirportPartKind.Security && p.Kind != AirportPartKind.Passport))
                {
                    // TRANSLATORS: A check of the airport tool: check-in desks, security lanes and the other processors are placed inside a terminal hall.
                    Refuse(Translations.Mark("Processors go inside a terminal hall."), p.Id);
                    continue;
                }

                used.TryGetValue(b.Id, out (double area, int newest) had);
                used[b.Id] = (had.area + ModuleAreaM2(p), Math.Max(had.newest, p.Id));
            }

            foreach (KeyValuePair<int, (double area, int newest)> kv in SortedByKey(used))
            {
                AirportPart b = plan.Find(kv.Key);
                if (kv.Value.area > FloorM2(b) * r.UsableFloorShare + 0.5)
                {
                    // TRANSLATORS: A check of the airport tool: the processors (desks, lanes, belts, shops) need more floor than the hall has.
                    Refuse(Translations.Mark("The hall has no room for these: make it bigger or add a level."), kv.Value.newest);
                }
            }

            // Piers and walkways clear of the taxiways (a tunnel passes under them).
            foreach (AirportPart p in plan.Parts)
            {
                if (!(p.Kind == AirportPartKind.Pier || (p.Kind == AirportPartKind.Connector && !p.Has(AirportPart.Tunnel))) || p.Points.Count < 2) continue;
                foreach (AirportPart t in plan.Of(AirportPartKind.Taxiway))
                {
                    bool near = false;
                    foreach ((float x, float z) q in Samples(p.Points, 10f))
                    {
                        if (t.Points.Count >= 2 && DistanceToLine(q, t.Points, out _) < AerodromeCode.TaxiwayToObject(t.Letter) + LineHalf(p) * 0.5)
                        {
                            near = true;
                            break;
                        }
                    }

                    if (near)
                    {
                        // TRANSLATORS: A check of the airport tool: a building is too close to a taxiway's centre line.
                        Refuse(Translations.Mark("It stands too close to a taxiway."), p.Id);
                        break;
                    }
                }
            }

            if (!HasHall(plan)) return;
            AirportPart hall = plan.First(AirportPartKind.ProcessorHall);
            int checkIn = 0, security = 0, passport = 0, reclaim = 0, wideBelts = 0, lounges = 0, busGates = 0, landside = 0;
            bool international = false;
            foreach (AirportPart p in plan.Parts)
            {
                bool inside = !IsModule(p.Kind) || BuildingOf(plan, p) != null;
                if (!inside) continue;
                switch (p.Kind)
                {
                    case AirportPartKind.ProcessorHall: international |= p.Has(AirportPart.International); break;
                    case AirportPartKind.CheckIn:
                    case AirportPartKind.BagDrop:
                        checkIn += p.Count;
                        break;
                    case AirportPartKind.Security: security += p.Count; break;
                    case AirportPartKind.Passport: passport += p.Count; break;
                    case AirportPartKind.Reclaim:
                        reclaim += p.Count;
                        if (WideBelt(p)) wideBelts += p.Count;
                        break;
                    case AirportPartKind.GateLounge: lounges++; break;
                    case AirportPartKind.BusGate: busGates++; break;
                    case AirportPartKind.Kerb:
                    case AirportPartKind.RailHub:
                        landside++;
                        break;
                }
            }

            // TRANSLATORS: A check of the airport tool: the terminal hall has no check-in desks or bag drops.
            if (checkIn <= 0) Warn(Translations.Mark("No check-in desks or bag drops: no one can fly."), hall.Id);
            // TRANSLATORS: A check of the airport tool: the terminal hall has no security lanes.
            if (security <= 0) Warn(Translations.Mark("No security lanes: no one can fly."), hall.Id);
            // TRANSLATORS: A check of the airport tool: the terminal has no baggage reclaim belts.
            if (reclaim <= 0) Warn(Translations.Mark("No baggage reclaim: no one can land."), hall.Id);
            // TRANSLATORS: A check of the airport tool: the terminal has no gate lounges or bus gates.
            if (lounges + busGates == 0) Warn(Translations.Mark("No gates: no one can board."), hall.Id);
            // TRANSLATORS: A check of the airport tool: an airport for international flights needs passport and customs desks.
            if (international && passport <= 0) Warn(Translations.Mark("International flights need passport control."), hall.Id);
            // TRANSLATORS: A check of the airport tool: nothing brings passengers to the terminal (no kerb at its forecourt, no railway station).
            if (landside == 0) Warn(Translations.Mark("The terminal has no kerb or station: passengers cannot reach it."), hall.Id);

            bool needBus = false, wideFlights = false;
            foreach (AirportPart s in plan.Stands())
            {
                if (AirportCargo.IsFreighterStand(s)) continue;   // no passengers (#1421)
                if (s.Stand == StandKind.Mars || s.Letter >= CodeLetter.D) wideFlights = true;
                if (s.Stand == StandKind.Remote) needBus = true;
                if ((s.Stand == StandKind.Contact || s.Stand == StandKind.Mars) && GateOf(plan, s, long.MinValue, r) == null)
                {
                    needBus = true;
                    // TRANSLATORS: A check of the airport tool: a contact stand's passenger bridges reach no gate lounge, so its passengers ride a bus.
                    Warn(Translations.Mark("No gate lounge within the bridges' reach: it boards by bus."), s.Id);
                }
            }

            // TRANSLATORS: A check of the airport tool: remote stands need a bus gate in the terminal.
            if (needBus && busGates == 0) Warn(Translations.Mark("Remote stands need a bus gate."), hall.Id);
            // TRANSLATORS: A check of the airport tool: wide-body planes need a long baggage reclaim belt.
            if (wideFlights && reclaim > 0 && wideBelts == 0) Warn(Translations.Mark("Wide-body flights need a wide reclaim belt."), hall.Id);

            List<GateWalk> walks = Walks(plan);
            var joined = new HashSet<int>();
            GateWalk far = default;
            foreach (GateWalk w in walks)
            {
                joined.Add(w.GateId);
                if (w.WalkM > far.WalkM) far = w;
            }

            foreach (AirportPart g in plan.Parts)
            {
                // TRANSLATORS: A check of the airport tool: a gate lounge stands on no pier or terminal building joined to the hall.
                if (IsGate(g.Kind) && !joined.Contains(g.Id)) Warn(Translations.Mark("This gate is not joined to the terminal."), g.Id);
            }

            if (far.GateId != 0 && far.WalkM > r.WalkLimitM && !far.PeopleMover)
            {
                // TRANSLATORS: A check of the airport tool: the walk from the terminal hall to its farthest gate is too long; {0} is a distance.
                Warn(Translations.Mark("The farthest gate is {0} from the hall: it needs a people mover."), far.GateId, DisplayUnits.Length(Math.Round(far.WalkM)));
            }
            else if (far.GateId != 0 && far.WalkM > r.WalkPreferredM)
            {
                // TRANSLATORS: A check of the airport tool: the walk from the terminal hall to its farthest gate is longer than recommended; {0} is a distance.
                Warn(Translations.Mark("The farthest gate is {0} from the hall."), far.GateId, DisplayUnits.Length(Math.Round(far.WalkM)));
            }
        }

        static List<KeyValuePair<int, T>> SortedByKey<T>(Dictionary<int, T> d)
        {
            var list = new List<KeyValuePair<int, T>>(d);
            list.Sort((a, b) => a.Key.CompareTo(b.Key));
            return list;
        }

        /// <summary>Points along a polyline every <paramref name="stepM"/> metres, its ends included.</summary>
        static IEnumerable<(float x, float z)> Samples(IReadOnlyList<(float x, float z)> line, float stepM)
        {
            for (int i = 0; i + 1 < line.Count; i++)
            {
                (float x0, float z0) = line[i];
                (float x1, float z1) = line[i + 1];
                int n = Math.Max(1, (int)Math.Ceiling(Dist(line[i], line[i + 1]) / stepM));
                for (int k = 0; k < n; k++) yield return (x0 + (x1 - x0) * k / n, z0 + (z1 - z0) * k / n);
            }

            if (line.Count > 0) yield return line[line.Count - 1];
        }

        // ---------------------------------------------------------------- grid

        /// <summary>Every open airport of parts' grid load (decision AT6), one consumer each at its main terminal building (or runway's middle): map metres, watts, and the airport's post id as its tag.</summary>
        public static List<(float x, float z, long watts, int tag)> GridLoads(AirportBook book)
        {
            var list = new List<(float, float, long, int)>();
            if (book == null) return list;
            foreach (Airport a in book.Open)
            {
                if (a.Plan == null) continue;
                double kw = 0;
                foreach (AirportPart p in a.Plan.Parts)
                {
                    if (p.IsOpenOn(a.Today)) kw += GridLoadKw(p);
                }

                if (kw <= 0) continue;
                AirportPart main = MainBuilding(a.Plan);
                (float x, float z) at = main != null ? main.At : (a.Runway.CentreX, a.Runway.CentreZ);
                list.Add((at.x, at.z, (long)Math.Round(kw * 1_000), AirportCharges.PostId(a.Number)));
            }

            return list;
        }

        // ---------------------------------------------------------------- presets

        /// <summary>
        /// The processors a hall needs for <paramref name="passengersPerHour"/> (both
        /// ways) at the rules' rates: departing half, six in ten at check-in desks and
        /// the rest at bag drops; security lanes; passport desks for an international
        /// airport; reclaim belts for <paramref name="passengersPerMovement"/> a flight
        /// (wide-body belts for <paramref name="wide"/>); shops at full provision for
        /// the year's passengers.
        /// </summary>
        public static (int checkIn, int bagDrops, int security, int passport, int reclaim, int retailM2) Size(int passengersPerHour, int passengersPerMovement, bool international, bool wide, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            double departing = Math.Max(1, passengersPerHour) / 2.0;
            int checkIn = Math.Max(1, (int)Math.Ceiling(departing * 0.6 / r.CheckInPaxPerHour));
            int drops = Math.Max(1, (int)Math.Ceiling(departing * 0.4 / r.BagDropPaxPerHour));
            int lanes = Math.Max(1, (int)Math.Ceiling(departing / r.SecurityPaxPerHour));
            int desks = international ? Math.Max(1, (int)Math.Ceiling(passengersPerHour / r.PassportPaxPerHour)) : 0;
            double perBelt = 60.0 / r.ReclaimMinutes * r.ReclaimNarrowMaxPax * (wide ? 2 : passengersPerMovement > r.ReclaimNarrowMaxPax ? 0.5 : 1);
            int belts = Math.Max(1, (int)Math.Ceiling(departing / perBelt));
            long year = (long)passengersPerHour * AirportReview.BusyHours(passengersPerHour, r);
            int shops = (int)Math.Ceiling(r.RetailM2PerMillion * year / 1_000_000.0 / 50.0) * 50;
            return (checkIn, drops, lanes, desks, belts, shops);
        }
    }
}
