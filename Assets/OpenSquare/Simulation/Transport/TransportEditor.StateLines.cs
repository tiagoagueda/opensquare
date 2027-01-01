using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The lines the state runs on its railways at the town's request (issue #893). The town asks for one between
    /// stations of the state's it names, from a depot of the state's (<c>AskStateLineCommand</c>); granted at the
    /// state's quarterly review, the national operator (<see cref="TransitOperator.NationalId"/>) opens it here, with
    /// trains of a kind that fits the track, at the frequency asked. The town may not change such a line itself
    /// (<see cref="StateLineReason"/>): a change of stops or frequency is a new request.
    /// </summary>
    public static partial class TransportEditor
    {
        /// <summary>How far from a point its depot or station is looked for, metres (as the line tool's).</summary>
        public const float StateLineRadius = 15f;

        /// <summary>The kinds of passenger line the state runs: those whose track the rules give the state (commuter, main-line and high-speed in the default rules).</summary>
        public static List<TransitMode> StateLineKinds()
        {
            var kinds = new List<TransitMode>();
            foreach (TransitMode m in LineKinds.All)
            {
                if (m != TransitMode.Freight && TrainRoutes.KindOf(m) is RailKind track && RailRules.Current.OwnerOf(track) == TransportOwner.State)
                {
                    kinds.Add(m);
                }
            }

            return kinds;
        }

        /// <summary>Whether a train depot is the state's: it runs the lines from it, and the town asks it for them.</summary>
        public static bool IsStateDepot(TransportFacilityType type) =>
            type != null && type.Kind == TransportFacilityKind.RailDepot && TransportRules.Current.OwnerOf(type) == TransportOwner.State;

        /// <summary>Whether a station is the state's.</summary>
        public static bool IsStateStation(TransportFacilityType type) =>
            type != null && type.Kind == TransportFacilityKind.RailStation && TransportRules.Current.OwnerOf(type) == TransportOwner.State;

        /// <summary>
        /// The kind of line the state would run from a depot: <paramref name="chosen"/> when the state runs that kind
        /// and the depot does, else (none chosen) the depot's first that the state runs. Null for none.
        /// </summary>
        public static TransitMode? StateKindFor(TransportFacilityType depot, TransitMode? chosen)
        {
            if (depot == null) return null;
            List<TransitMode> state = StateLineKinds();
            if (chosen.HasValue) return state.Contains(chosen.Value) && LineKinds.RunsFrom(chosen.Value, depot) ? chosen : null;
            foreach (TransitMode m in LineKinds.AutomaticFor(depot))
            {
                if (state.Contains(m)) return m;
            }

            foreach (TransitMode m in state)
            {
                if (LineKinds.RunsFrom(m, depot)) return m;
            }

            return null;
        }

        /// <summary>Whether a line is run by the national operator (issue #893).</summary>
        public static bool IsStateLine(in BusLine line) => StateLinePlan.IsNational(line.OperatorId);

        /// <summary>
        /// Why the town may not change line <paramref name="number"/> itself, in English, or null: the national operator
        /// runs it, and a change is asked of the state. The scenario editor, and god mode (the player is the state), may.
        /// </summary>
        public static string StateLineReason(EntityManager em, int number)
        {
            if (GameSession.IsScenarioEditor || TransportRules.GodMode) return null;
            Entity e = FindLine(em, number);
            return e != Entity.Null && IsStateLine(em.GetComponentData<BusLine>(e))
                ? Translations.Mark("The national operator runs this line: ask the state for a change.")
                : null;
        }

        /// <summary>Why the town may not hand a line to an operator, in English, or null: the national operator takes only the lines the state grants, a failed company none for some years (#1786).</summary>
        public static string OperatorReason(string operatorId) =>
            operatorId != null && StateLinePlan.IsNational(operatorId) && !GameSession.IsScenarioEditor && !TransportRules.GodMode
                ? Translations.Mark("The national operator runs only the lines the state grants.")
                : Economy.CompanyBooks.OutRefusal(Economy.CompanyBooks.OfOperator(operatorId));

        /// <summary>
        /// Whether the state could run a line of <paramref name="kind"/> from the depot at <paramref name="depotPoint"/>
        /// through the stations at <paramref name="stationPoints"/>, at a train every <paramref name="headwayMinutes"/>:
        /// the depot and the stations stand and are the state's, the state runs the kind, and a train of it that is
        /// made today reaches every station along the track (<paramref name="train"/>: the first that does, of the
        /// gauge and power the track takes, as the traffic's routes check them through <see cref="TrainRoutes.CanRun"/>).
        /// Null, or why not in English. <paramref name="replaces"/> is the state line it changes, if any;
        /// <paramref name="peakMinutes"/> the headway asked for at rush hours (0: none).
        /// </summary>
        public static string StateLineCheck(EntityManager em, float3 depotPoint, IReadOnlyList<float3> stationPoints, TransitMode kind, int headwayMinutes,
            int replaces, out Entity depot, out List<Entity> stations, out TransitVehicleType train, int peakMinutes = 0)
        {
            stations = new List<Entity>();
            train = null;
            depot = FindFacility(em, depotPoint, StateLineRadius, t => t.IsDepot);
            TransportFacilityType depotType = depot == Entity.Null ? null : TransportCatalog.Type(em.GetComponentData<TransportFacility>(depot).Type.ToString());
            bool kindIsStates = depotType != null && StateLineKinds().Contains(kind) && LineKinds.RunsFrom(kind, depotType);
            int missing = 0, notStates = 0;
            foreach (float3 p in stationPoints ?? new float3[0])
            {
                Entity s = LineStopAt(em, p, StateLineRadius, true, false); // drawn stations too (#1764)
                if (s == Entity.Null)
                {
                    missing++;
                    continue;
                }

                if (!IsStateStation(em, s)) notStates++;
                if (stations.Count == 0 || stations[stations.Count - 1] != s) stations.Add(s);
            }

            string reason = StateLinePlan.Reason(IsStateDepot(depotType), kindIsStates, stations.Count + missing, missing, notStates, headwayMinutes, peakMinutes);
            if (reason != null) return reason;

            if (replaces > 0)
            {
                Entity old = FindLine(em, replaces);
                if (old == Entity.Null || !IsStateLine(em.GetComponentData<BusLine>(old)))
                {
                    return Translations.Mark("The state runs no such line.");
                }
            }

            // The first train of the kind on order today that fits the platforms and gets round the track (#619: a
            // model with no gauge of its own is built to the track's).
            TransitVehicleCatalog.Refresh(Core.Assets.AssetCatalog.Current);
            bool dated = TryNow(em, out long now);
            List<TransitVehicleType> candidates = TransitVehicleCatalog.ChoicesFor(kind);
            if (dated) candidates.RemoveAll(t => !TransitVehicleCatalog.Offered(t, now));
            LineShape shape = TransitSystems.Of(kind).TwoWay ? LineShape.TwoWay : LineShape.Loop;
            foreach (TransitVehicleType candidate in candidates)
            {
                foreach (TransitVehicleType built in TransitVehicleCatalog.AtEveryGauge(candidate))
                {
                    string why = PlatformsTooShort(em, stations, built.Id) ?? CannotReach(em, depot, stations, built.Id, shape);
                    if (why == null)
                    {
                        train = built;
                        return null;
                    }

                    // The first reason, but a track too steep before one that names no cause (#1339).
                    if (reason == null || (SteepOf(why) != null && SteepOf(reason) == null)) reason = why;
                }
            }

            return reason ?? Translations.Mark("No vehicle for this kind of line is made yet.");
        }

        /// <summary>
        /// The national operator opens a line the state granted (issue #893), or changes line <paramref name="replaces"/>
        /// as granted: through the stations, with as many trains as the frequency needs and the depot has room for, run
        /// at that frequency every day (and <paramref name="peakMinutes"/> at weekday rush hours, if given). Returns the line's number, or 0 with <paramref name="reason"/> in English.
        /// <paramref name="costCents"/> is what the state spends on it: its trains and a year of running them.
        /// </summary>
        public static int OpenStateLine(EntityManager em, float3 depotPoint, IReadOnlyList<float3> stationPoints, TransitMode kind, int headwayMinutes, int replaces,
            out string reason, out long costCents, int peakMinutes = 0)
        {
            costCents = 0;
            reason = StateLineCheck(em, depotPoint, stationPoints, kind, headwayMinutes, replaces, out Entity depot, out List<Entity> stations, out TransitVehicleType train, peakMinutes);
            if (reason != null) return 0;

            var at = new List<(float x, float z)>();
            foreach (Entity s in stations)
            {
                float3 p = Stations.LinePlatforms.PositionOf(em, s);
                at.Add((p.x, p.z));
            }

            FleetEstimate estimate = StateLinePlan.Estimate(train, at, headwayMinutes, peakMinutes);
            Entity old = replaces > 0 ? FindLine(em, replaces) : Entity.Null;
            int number;
            if (old != Entity.Null && em.GetComponentData<BusLine>(old).Mode == kind)
            {
                // A change of stops or frequency: the same line and trains, its stops and timetable as granted.
                reason = SetLineStops(em, replaces, stationPoints, StateLineRadius);
                if (reason != null) return 0;
                number = replaces;
            }
            else
            {
                // A new line; a change to another kind of line takes the old one's place and its trains' bays. The old one
                // goes only once there is room for a train of the new (#1426: a long train may not fit the bays it leaves).
                int free = RoomForTrains(em, depot, kind, train.LengthMetres, old);
                if (free < 1)
                {
                    reason = NoRoom(em, depot);
                    return 0;
                }

                if (old != Entity.Null) RemoveLine(em, replaces);
                Entity line = AddLine(em, depotPoint, stationPoints, StateLinePlan.Trains(estimate, free), StateLineRadius, true, out reason, kind);
                if (line == Entity.Null) return 0;
                BusLine created = em.GetComponentData<BusLine>(line);
                created.Operator = new Unity.Collections.FixedString32Bytes(TransitOperator.NationalId);
                em.SetComponentData(line, created);
                number = created.Number;
            }

            SetLineTimetable(em, number, StateLinePlan.TimetableFor(headwayMinutes, peakMinutes));
            Entity e = FindLine(em, number);
            // By the trains the line runs, which a change keeps (#1426).
            BusLine now = em.GetComponentData<BusLine>(e);
            float length = TransitVehicleCatalog.Type(now.VehicleTypeId)?.LengthMetres ?? train.LengthMetres;
            int room = RoomForTrains(em, now.Depot, now.Mode, length, e);
            SetLineBuses(em, number, StateLinePlan.Trains(estimate, room));
            costCents = StateLinePlan.CostCents(estimate);
            reason = null;
            return number;
        }

        /// <summary>
        /// How many trains of a length a line of <paramref name="kind"/> may have at a depot (#1426): as <see cref="AddLine"/>
        /// and <see cref="SetLineBuses"/> count them, by its free bays and, with yards, the kind's own yard and the bays a long train takes.
        /// </summary>
        static int RoomForTrains(EntityManager em, Entity depot, TransitMode kind, float lengthMetres, Entity exceptLine = default)
        {
            int free = FreeBays(em, depot, exceptLine);
            TransportFacilityType type = em.Exists(depot) && em.HasComponent<TransportFacility>(depot)
                ? TransportCatalog.Type(em.GetComponentData<TransportFacility>(depot).Type.ToString()) : null;
            if (type?.Yards != null && DepotYards.IndexOf(type, kind) >= 0) free = math.min(free, FreeYardBays(em, depot, type, kind, exceptLine));
            return StateLinePlan.TrainsThatFit(type, lengthMetres, free);
        }
    }
}
