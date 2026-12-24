using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// What the walks of an airport's passengers run through (issue #1451): the
    /// ways to its gates, the inside of its halls and where its passengers
    /// come from. Worked out once for an airport as it is, and used by every flight.
    /// </summary>
    public sealed class TerminalScene
    {
        /// <summary>The airport, as it was when the scene was made.</summary>
        public Airport Airport { get; private set; }

        /// <summary>The way to each gate joined to a hall, by the gate's part id.</summary>
        public readonly Dictionary<int, GatePath> Paths = new Dictionary<int, GatePath>();

        /// <summary>The inside of each open hall and satellite, by its part id; and in the parts' order.</summary>
        public readonly Dictionary<int, TerminalInterior> Inside = new Dictionary<int, TerminalInterior>();
        public readonly List<TerminalInterior> Interiors = new List<TerminalInterior>();

        /// <summary>The open kerbs, car parks, rail hubs and hotels.</summary>
        public readonly List<AirportPart> Kerbs = new List<AirportPart>(), CarParks = new List<AirportPart>(), RailHubs = new List<AirportPart>(), Hotels = new List<AirportPart>();

        /// <summary>The gate lounges that contact and MARS stands' bridges reach.</summary>
        readonly HashSet<int> m_Bridged = new HashSet<int>();

        /// <summary>The floor of the piers and connectors over the ground, metres: the halls' first floor when they have one, else the ground.</summary>
        public float LineFloorM { get; private set; }

        /// <summary>The floor of a gate its way leads to, metres over the ground: the ground for a bus gate and for a lounge passengers walk out of, else <see cref="BoardingFloor"/>.</summary>
        public float GateFloorOf(GatePath path)
        {
            if (path.Gate.Kind == AirportPartKind.BusGate || !m_Bridged.Contains(path.Gate.Id)) return 0f;
            return BoardingFloor(path.Points[path.Points.Count - 1].Area);
        }

        /// <summary>The floor passengers walk on to their gates in a building, pier or connector: the first floor where there is one.</summary>
        public float BoardingFloor(AirportPart area)
        {
            if (area != null && AirportTerminals.IsTerminalBuilding(area.Kind)) return AirportTerminals.Levels(area) >= 2 ? TerminalInterior.LevelM : 0f;
            return LineFloorM;
        }

        /// <summary>Whether an airport has an inside to show now: a processor hall, and a terminal building that is open.</summary>
        public static bool Exists(Airport airport)
        {
            AirportPlan plan = airport?.Layout?.Plan;
            if (!AirportTerminals.HasHall(plan)) return false;
            foreach (AirportPart p in plan.Parts)
            {
                if (AirportTerminals.IsTerminalBuilding(p.Kind) && (airport.Today == long.MinValue || p.IsOpenOn(airport.Today))) return true;
            }

            return false;
        }

        /// <summary>The scene of an airport with an inside to show (<see cref="Exists"/>); null without one.</summary>
        public static TerminalScene Of(Airport airport, AerodromeRules rules = null)
        {
            if (!Exists(airport)) return null;
            AirportPlan plan = airport.Layout.Plan;
            long day = airport.Today;
            var s = new TerminalScene { Airport = airport };
            foreach (GatePath p in AirportTerminals.Paths(plan, day)) s.Paths[p.Gate.Id] = p;
            foreach (AirportPart p in plan.Parts)
            {
                if (day != long.MinValue && !p.IsOpenOn(day)) continue;
                switch (p.Kind)
                {
                    case AirportPartKind.ProcessorHall:
                    case AirportPartKind.Satellite:
                        TerminalInterior inside = TerminalInterior.Of(plan, p, day);
                        s.Inside[p.Id] = inside;
                        s.Interiors.Add(inside);
                        if (p.Kind == AirportPartKind.ProcessorHall && inside.Levels >= 2) s.LineFloorM = TerminalInterior.LevelM;
                        break;
                    case AirportPartKind.Kerb:
                        if (p.Points.Count >= 2) s.Kerbs.Add(p);
                        break;
                    case AirportPartKind.CarPark: s.CarParks.Add(p); break;
                    case AirportPartKind.RailHub: s.RailHubs.Add(p); break;
                    case AirportPartKind.Hotel: s.Hotels.Add(p); break;
                }
            }

            foreach (AirportPart stand in plan.Stands())
            {
                AirportPart g = AirportTerminals.GateOf(plan, stand, day, rules);
                if (g != null) s.m_Bridged.Add(g.Id);
            }

            return s;
        }

        /// <summary>
        /// The way to the gate the passengers of a stand go through: the lounge its
        /// bridges reach; for a walk-out stand the nearest lounge no bridges reach;
        /// for a remote stand, or one whose bridges reach no lounge, the
        /// nearest bus gate. Null when none is joined to a hall.
        /// </summary>
        public GatePath GateFor(AirportPart stand, AerodromeRules rules = null)
        {
            AirportPlan plan = Airport.Layout.Plan;
            AirportPart own = AirportTerminals.GateOf(plan, stand, Airport.Today, rules);
            if (own != null) return Paths.TryGetValue(own.Id, out GatePath p) ? p : null;
            bool walkOut = stand.Stand == StandKind.WalkOut;
            (float x, float z) head = AirportTerminals.StandHead(stand);
            GatePath best = null;
            double nearest = double.MaxValue;
            foreach (AirportPart g in plan.Parts)
            {
                if (g.Kind != (walkOut ? AirportPartKind.GateLounge : AirportPartKind.BusGate) || !Paths.TryGetValue(g.Id, out GatePath way)) continue;
                if (walkOut && m_Bridged.Contains(g.Id)) continue;
                double dx = g.At.x - head.x, dz = g.At.z - head.z, d = dx * dx + dz * dz;
                if (d >= nearest) continue;
                nearest = d;
                best = way;
            }

            return best;
        }
    }
}
