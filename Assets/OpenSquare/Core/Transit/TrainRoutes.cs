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
    /// anywhere they fit. Rubber-tyred trains keep to track equipped for them
    /// (<see cref="RunningGearFits"/>, #1189).
    /// </summary>
    public static class TrainRoutes
    {
        /// <summary>
        /// The kind of line a rail transit mode runs on (its system's
        /// <see cref="TransitSystem.TrackKind"/>), or null for anything not on
        /// railway track. Freight trains run on main-line and commuter track (#207).
        /// </summary>
        public static RailKind? KindOf(TransitMode mode) => TransitSystems.Of(mode).Track;

        /// <summary>
        /// The kind of line a train runs on: its mode's (<see cref="KindOf(TransitMode)"/>),
        /// except a freight train built for track of its own (#1228: a vacuum tube's
        /// container train, <c>line_kind = "vacuum_tube"</c>), which runs there only
        /// (<see cref="FreightKind"/>). Null for anything not on railway track.
        /// </summary>
        public static RailKind? KindOf(TransitVehicleType type)
        {
            if (type == null) return null;
            RailKind? kind = KindOf(type.Mode);
            if (kind == null || !TransitSystems.Of(type.Mode).Freight) return kind;
            return FreightKind(type.Spec);
        }

        /// <summary>
        /// Whether freight trains of their own run on track of this kind (#1228): a
        /// vacuum tube carries container trains built for it, which run nowhere else.
        /// Ordinary freight trains keep to main-line and commuter track.
        /// </summary>
        public static bool OwnFreightTrack(RailKind kind) => kind == RailKind.VacuumTube;

        /// <summary>
        /// The kind of line freight stock runs on (#1228): the kind its <c>line_kind</c>
        /// names when that is track with freight of its own (<see cref="OwnFreightTrack"/>:
        /// a vacuum tube), else main-line track (and commuter track, <see cref="KindRunsOn"/>).
        /// </summary>
        public static RailKind FreightKind(VehicleSpec spec) =>
            spec != null && RailKindExtensions.TryParse(spec.LineKind, out RailKind kind) && OwnFreightTrack(kind) ? kind : RailKind.Heavy;

        /// <summary>The gauge a train runs on: its own (0: a guided tram's central rail), or the rules' gauge for its kind of line.</summary>
        public static int GaugeOf(TransitVehicleType type, RailRules rules)
        {
            if (TrackGauges.IsSet(type.GaugeMm)) return type.GaugeMm;
            RailKind? kind = KindOf(type);
            return kind != null && rules != null ? rules.Kind(kind.Value).GaugeMm : Traction.StandardGaugeMm;
        }

        /// <summary>
        /// Whether a train of one kind may run on a line of another. Kinds
        /// other than the main lines keep to their own track, unless their
        /// rules let them onto others (<see cref="RailKindRules.AlsoRunsOn"/>:
        /// rack trains on light-rail and commuter track between rack sections).
        /// Nothing else runs on rack track, a maglev guideway or a vacuum tube
        /// (a vacuum tube's own container trains are of its kind, #1228:
        /// <see cref="KindOf(TransitVehicleType)"/>).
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
        /// or is of the same family (#1151: 1524 mm trains on 1520 mm track,
        /// <see cref="RailRules.GaugesWork"/>), and a gauge changer takes only
        /// trains that have two.
        /// </summary>
        public static bool GaugeFits(int gaugeMm, int secondGaugeMm, int trackGaugeMm, bool gaugeChanger)
        {
            if (gaugeChanger) return secondGaugeMm > 0;
            int track = Traction.TrackGauge(trackGaugeMm);
            RailRules rules = RailRules.Current;
            return rules.GaugesWork(Traction.TrackGauge(gaugeMm), track) || (secondGaugeMm > 0 && rules.GaugesWork(secondGaugeMm, track));
        }

        /// <summary>
        /// Whether a train with these energy sources can move on a track by the
        /// kind of supply alone: its wire, its third rail, or something it
        /// carries. Voltages are <see cref="PowerFits(TransitVehicleType, bool, bool, PowerSystem, bool)"/>'s.
        /// </summary>
        public static bool PowerFits(EnergySource energy, EnergySource secondEnergy, bool wired, bool thirdRail, bool gaugeChanger) =>
            gaugeChanger || Fits(energy, wired, thirdRail) || (secondEnergy != EnergySource.None && Fits(secondEnergy, wired, thirdRail));

        /// <summary>
        /// Whether a train can move on a track by its power (#823, #932):
        /// something it carries (diesel, battery, hydrogen), or the track's wire
        /// or third rail of a system it is built for (<see cref="SystemFits"/>;
        /// a wire of another system is none to it). A gauge changer passes every
        /// train. A track of no known system (<paramref name="system"/> none: a
        /// street's tram wire, a freight yard the player set) takes any train of
        /// its supply, and so does a train whose pack names no system.
        /// </summary>
        public static bool PowerFits(TransitVehicleType type, bool wired, bool thirdRail, PowerSystem system, bool gaugeChanger)
        {
            if (!SystemFits(type.Spec?.PowerSystems, system))
            {
                wired = false;
                thirdRail = false;
            }

            return PowerFits(type.Energy, type.SecondEnergy, wired, thirdRail, gaugeChanger);
        }

        static bool Fits(EnergySource e, bool wired, bool thirdRail) => e switch
        {
            EnergySource.OverheadWire => wired,
            EnergySource.ThirdRail => thirdRail,
            EnergySource.None => false,
            _ => true,
        };

        /// <summary>
        /// Whether a train built for <paramref name="trainSystems"/> (its <c>power_systems</c>)
        /// draws from a wire or conductor rail of <paramref name="trackSystem"/> (#932): it
        /// is one of them. A train that names none, or track whose system is not known,
        /// fits any, as before power systems were checked.
        /// </summary>
        public static bool SystemFits(IReadOnlyCollection<PowerSystem> trainSystems, PowerSystem trackSystem)
        {
            if (trainSystems == null || trainSystems.Count == 0 || trackSystem.IsNone) return true;
            foreach (PowerSystem s in trainSystems)
            {
                if (s == trackSystem) return true;
            }

            return false;
        }

        /// <summary>
        /// Whether a train's running gear fits a track (issue #1189): steel wheels
        /// run on any track, rubber tyres only where there are rolling tracks for
        /// them. A gauge changer has none, so no rubber-tyred train passes one.
        /// </summary>
        public static bool RunningGearFits(bool rubberTyredTrain, bool rubberTyredTrack, bool gaugeChanger) =>
            !rubberTyredTrain || (rubberTyredTrack && !gaugeChanger);

        /// <summary>
        /// All three together, for a train of a transit type on a railway lane
        /// (kind of line + 1, as lanes keep it). On a guideway that drives its
        /// trains (maglev, vacuum tube) power is not checked; its trains fit
        /// it whatever their nominal gauge, since nothing else runs there.
        /// An electric train takes the lane's wire or conductor rail only when
        /// it is of a power system the train is built for (<paramref name="trackPower"/>,
        /// <see cref="SystemFits"/>; #932: a 25 kV unit runs on no 1.5 kV DC line);
        /// a bi-mode train runs on there on its engine.
        /// A rubber-tyred train (<see cref="TransitVehicleType.RubberTyred"/>, issue #1189)
        /// runs only on track equipped for rubber tyres (<paramref name="rubberTyredTrack"/>:
        /// rolling tracks and guide bars beside the rails); a steel-wheeled train runs
        /// on both, since the rails stay. The guide bars carry the current, so such
        /// track counts as having a third rail of its power system.
        /// A guided tram on a central rail (<see cref="TransitVehicleType.CentralRail"/>, #1261)
        /// runs only on light rail with a central guide rail (#1283), and nothing else runs there.
        /// A maglev for a trough guideway (<see cref="TransitVehicleType.Trough"/>, #1178) runs only on
        /// maglev track laid as a trough (<paramref name="troughTrack"/>), and one that wraps round a
        /// T-shaped beam never there.
        /// </summary>
        public static bool CanRun(TransitVehicleType type, int gaugeMm, byte laneRailKind, int trackGaugeMm, bool wired, bool thirdRail, bool gaugeChanger,
            PowerSystem trackPower = default, bool rubberTyredTrack = false, bool troughTrack = false)
        {
            RailKind? train = KindOf(type);
            if (train == null) return false;
            if (!RunningGearFits(type.RubberTyred, rubberTyredTrack, gaugeChanger)) return false;
            if (type.Trough != (troughTrack && !gaugeChanger)) return false;   // #1178: the two maglev guideways take only their own trains
            // A guided tram and track with a central rail are for each other only (#1261, #1283).
            if (type.CentralRail != (!gaugeChanger && Rail.CentralRail.Is(trackGaugeMm))) return false;
            thirdRail |= rubberTyredTrack;
            // A rack-only locomotive (#427) has no adhesion drive: its train keeps to the rack.
            if (type.RackOnly && (gaugeChanger || laneRailKind != (byte)(RailKind.Rack + 1))) return false;
            bool kind = gaugeChanger || (laneRailKind > 0 && KindRunsOn(train.Value, (RailKind)(laneRailKind - 1)));
            if (kind && !gaugeChanger && RailRules.Current.PoweredGuideway((RailKind)(laneRailKind - 1)))
            {
                return true;
            }

            // Wire or rail of another power system is none to this train (#932, PowerFits).
            return kind && GaugeFits(gaugeMm, type.SecondGaugeMm, trackGaugeMm, gaugeChanger) &&
                   PowerFits(type, wired, thirdRail, trackPower, gaugeChanger);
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
