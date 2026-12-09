using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Which railway track a train may run on: its kind of line, its gauge and
    /// how it is powered. High-speed trains run on high-speed lines and on
    /// main and commuter lines of their gauge; main-line and commuter trains
    /// never run on high-speed lines, whatever the gauge; metro and light rail
    /// keep to their own track. A gauge changer lets only variable-gauge trains
    /// through, from one of their gauges to the other (as Spain's high-speed
    /// trains do between standard-gauge high-speed lines and Iberian-gauge main
    /// lines). Electric trains need their wire or third rail at a voltage
    /// they take (<see cref="SystemFits"/>); diesel and bi-mode trains run
    /// anywhere they fit.
    /// </summary>
    public static class TrainRoutes
    {
        /// <summary>
        /// The kind of line a rail transit mode runs on (its system's
        /// <see cref="TransitSystem.TrackKind"/>), or null for anything not on
        /// railway track. Freight trains run on main-line and commuter track (#207).
        /// </summary>
        public static RailKind? KindOf(TransitMode mode) => TransitSystems.Of(mode).Track;

        /// <summary>The gauge a train runs on: its own, or (0) the rules' gauge for its kind of line.</summary>
        public static int GaugeOf(TransitVehicleType type, RailRules rules)
        {
            if (type.GaugeMm > 0) return type.GaugeMm;
            RailKind? kind = KindOf(type.Mode);
            return kind != null && rules != null ? rules.Kind(kind.Value).GaugeMm : Traction.StandardGaugeMm;
        }

        /// <summary>
        /// Whether a train of one kind may run on a line of another. Kinds
        /// other than the main lines keep to their own track, unless their
        /// rules let them onto others (<see cref="RailKindRules.AlsoRunsOn"/>:
        /// rack trains on light-rail and commuter track between rack sections).
        /// Nothing else runs on rack track, a maglev guideway or a vacuum tube.
        /// </summary>
        public static bool KindRunsOn(RailKind train, RailKind track) => train switch
        {
            RailKind.HighSpeed => track == RailKind.HighSpeed || track == RailKind.Heavy || track == RailKind.Commuter,
            RailKind.Heavy or RailKind.Commuter => track == RailKind.Heavy || track == RailKind.Commuter,
            _ => track == train || RailRules.Current.AlsoRunsOn(train, track),
        };

        /// <summary>
        /// Whether railway track of one kind may join another's at a junction
        /// (issue #433): track of the same kind; kinds where some train runs on
        /// both (<see cref="KindRunsOn"/> either way: main lines and high speed,
        /// rack and the adhesion track it runs on, a ruleset's tram-trains
        /// through <see cref="RailKindRules.AlsoRunsOn"/>); or an interchange the
        /// rules allow (<see cref="RailRules.Interchange"/>). Metro track never
        /// joins commuter or main-line track otherwise: the two systems' running
        /// tracks are kept apart outside the depots.
        /// </summary>
        public static bool TracksJoin(RailKind a, RailKind b) =>
            a == b || KindRunsOn(a, b) || KindRunsOn(b, a) || RailRules.Current.Interchange(a, b);

        /// <summary>
        /// Whether a train of these gauges fits a track: either gauge matches,
        /// and a gauge changer takes only trains that have two.
        /// </summary>
        public static bool GaugeFits(int gaugeMm, int secondGaugeMm, int trackGaugeMm, bool gaugeChanger)
        {
            if (gaugeChanger) return secondGaugeMm > 0;
            int track = Traction.TrackGauge(trackGaugeMm);
            return track == Traction.TrackGauge(gaugeMm) || (secondGaugeMm > 0 && track == secondGaugeMm);
        }

        /// <summary>
        /// Whether a train with these energy sources can move on a track by the
        /// kind of supply alone: its wire, its third rail, or something it
        /// carries. Voltages are <see cref="PowerFits(TransitVehicleType, bool, bool, PowerSystem, bool, RailRules)"/>'s.
        /// </summary>
        public static bool PowerFits(EnergySource energy, EnergySource secondEnergy, bool wired, bool thirdRail, bool gaugeChanger) =>
            gaugeChanger || Fits(energy, wired, thirdRail) || (secondEnergy != EnergySource.None && Fits(secondEnergy, wired, thirdRail));

        /// <summary>
        /// Whether a train can move on a track by its power: something it
        /// carries (diesel, battery, hydrogen), or the track's wire or third
        /// rail at a system it takes (<see cref="SystemFits"/>). A gauge
        /// changer passes every train. A track of no known system
        /// (<paramref name="system"/> none: a street's tram wire, a freight
        /// yard's siding) takes any train of its supply, as before voltages.
        /// </summary>
        public static bool PowerFits(TransitVehicleType type, bool wired, bool thirdRail, PowerSystem system, bool gaugeChanger, RailRules rules = null)
        {
            if (gaugeChanger) return true;
            if (OwnPower(type.Energy) || (type.SecondEnergy != EnergySource.None && OwnPower(type.SecondEnergy))) return true;
            bool supply = Fits(type.Energy, wired, thirdRail) || (type.SecondEnergy != EnergySource.None && Fits(type.SecondEnergy, wired, thirdRail));
            return supply && SystemFits(type, system, rules ?? RailRules.Current);
        }

        /// <summary>Whether a source of energy is carried on board (not the track's wire or third rail).</summary>
        public static bool OwnPower(EnergySource e) => e != EnergySource.None && e != EnergySource.OverheadWire && e != EnergySource.ThirdRail;

        /// <summary>
        /// The power systems a train takes from wire or third rail: its own
        /// (<see cref="TransitVehicleType.PowerSystems"/>, the vehicle pack's
        /// <c>power_systems</c>), or, where its pack does not say, every system
        /// the rules offer for its supply (wire or third rail) on the kinds of
        /// line it runs on, so a train of no stated voltage runs wherever its
        /// electrification is. Empty for a train with no wire or third rail.
        /// </summary>
        public static IReadOnlyList<PowerSystem> SystemsOf(TransitVehicleType type, RailRules rules)
        {
            if (type == null) return Array.Empty<PowerSystem>();
            if (type.PowerSystems != null && type.PowerSystems.Length > 0) return type.PowerSystems;
            bool wire = type.Energy == EnergySource.OverheadWire || type.SecondEnergy == EnergySource.OverheadWire;
            bool third = type.Energy == EnergySource.ThirdRail || type.SecondEnergy == EnergySource.ThirdRail;
            RailKind? train = KindOf(type.Mode);
            var systems = new List<PowerSystem>();
            if (train == null || rules == null || (!wire && !third)) return systems;
            foreach (RailKind kind in s_Kinds)
            {
                if (!KindRunsOn(train.Value, kind) || !rules.TryKind(kind, out RailKindRules k)) continue;
                if (wire) AddAll(systems, k.OverheadSystems);
                if (third) AddAll(systems, k.ThirdRailSystems);
            }

            return systems;
        }

        static readonly RailKind[] s_Kinds = (RailKind[])Enum.GetValues(typeof(RailKind));

        static void AddAll(List<PowerSystem> to, PowerSystem[] from)
        {
            if (from == null) return;
            foreach (PowerSystem p in from)
            {
                if (!p.IsNone && !to.Contains(p)) to.Add(p);
            }
        }

        /// <summary>
        /// Whether a train takes a track's power system: one of
        /// <see cref="SystemsOf"/> (a dual- or multi-system train takes each it
        /// lists). A system of none (not known) is taken by any.
        /// </summary>
        public static bool SystemFits(TransitVehicleType type, PowerSystem system, RailRules rules)
        {
            if (system.IsNone || type == null) return true;
            if (type.PowerSystems != null && type.PowerSystems.Length > 0) return Array.IndexOf(type.PowerSystems, system) >= 0;

            // No systems of its own: as SystemsOf, without making the list (lane filters ask this while routing).
            bool wire = type.Energy == EnergySource.OverheadWire || type.SecondEnergy == EnergySource.OverheadWire;
            bool third = type.Energy == EnergySource.ThirdRail || type.SecondEnergy == EnergySource.ThirdRail;
            RailKind? train = KindOf(type.Mode);
            if (train == null || rules == null) return false;
            foreach (RailKind kind in s_Kinds)
            {
                if (!KindRunsOn(train.Value, kind) || !rules.TryKind(kind, out RailKindRules k)) continue;
                if (wire && k.OverheadSystems != null && Array.IndexOf(k.OverheadSystems, system) >= 0) return true;
                if (third && k.ThirdRailSystems != null && Array.IndexOf(k.ThirdRailSystems, system) >= 0) return true;
            }

            return false;
        }

        static bool Fits(EnergySource e, bool wired, bool thirdRail) => e switch
        {
            EnergySource.OverheadWire => wired,
            EnergySource.ThirdRail => thirdRail,
            EnergySource.None => false,
            _ => true,
        };

        /// <summary>
        /// All three together, for a train of a transit type on a railway lane
        /// (kind of line + 1, as lanes keep it). On a guideway that drives its
        /// trains (maglev, vacuum tube) power is not checked; its trains fit
        /// it whatever their nominal gauge, since nothing else runs there.
        /// <paramref name="system"/> is the track's power system (none where it
        /// is not known: any train of its supply runs).
        /// </summary>
        public static bool CanRun(TransitVehicleType type, int gaugeMm, byte laneRailKind, int trackGaugeMm, bool wired, bool thirdRail, bool gaugeChanger, PowerSystem system = default)
        {
            RailKind? train = KindOf(type.Mode);
            if (train == null) return false;
            // A rack-only locomotive (#427) has no adhesion drive: its train keeps to the rack.
            if (type.RackOnly && (gaugeChanger || laneRailKind != (byte)(RailKind.Rack + 1))) return false;
            bool kind = gaugeChanger || (laneRailKind > 0 && KindRunsOn(train.Value, (RailKind)(laneRailKind - 1)));
            if (kind && !gaugeChanger && RailRules.Current.PoweredGuideway((RailKind)(laneRailKind - 1)))
            {
                return true;
            }

            return kind && GaugeFits(gaugeMm, type.SecondGaugeMm, trackGaugeMm, gaugeChanger) &&
                   PowerFits(type, wired, thirdRail, system, gaugeChanger);
        }
    }

    /// <summary>
    /// Rack locomotives pushing their coaches (issue #427), as on the Brienz
    /// Rothorn, the Schynige Platte and Austria's Schafberg and Schneeberg:
    /// the locomotive is never coupled above its coaches, so they cannot run
    /// away down the rack. It stays at the downhill end: on the climb it pushes
    /// from behind, coming down it leads. Pure rules; the presenter draws the
    /// train by them. Its speed on the rack is the rack's
    /// (<see cref="RackSystemRules.RackSpeed"/>, the lane's limit) or the
    /// locomotive's own top speed, whichever is lower.
    /// </summary>
    public static class RackTrains
    {
        /// <summary>Rise over the train's length, metres, below which it counts as level: the locomotive keeps its end (stations, sidings).</summary>
        public const float LevelRise = 0.5f;

        /// <summary>
        /// Whether a pushing train's locomotive is at its front, going this way:
        /// at the front when the front is the lower end (descending), at the back
        /// when it climbs; on the level where it was (<paramref name="wasAtFront"/>).
        /// A train whose locomotive does not push always has it at the front.
        /// </summary>
        public static bool LocoAtFront(bool pushesUphill, float frontHeight, float backHeight, bool wasAtFront)
        {
            if (!pushesUphill) return true;
            float rise = frontHeight - backHeight;
            if (rise > LevelRise) return false;
            if (rise < -LevelRise) return true;
            return wasAtFront;
        }
    }
}
