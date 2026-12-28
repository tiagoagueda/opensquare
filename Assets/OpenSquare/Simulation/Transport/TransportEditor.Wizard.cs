using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>What the player asks the line wizard for (issue #715).</summary>
    public sealed class WizardRequest
    {
        /// <summary>The line's depot; Null for the nearest that is connected and has room.</summary>
        public Entity Depot;

        /// <summary>The kind of line, or null for the depot's usual one.</summary>
        public TransitMode? Kind;

        public float3 Start, End;

        /// <summary>Places the way goes by, in order from the start.</summary>
        public readonly List<float3> Via = new List<float3>();

        public readonly WizardEdits Edits = new WizardEdits();

        /// <summary>Vehicles, or 0 for as many as the timetable takes.</summary>
        public int Vehicles;

        public bool Editor;

        /// <summary>The type of the new stops.</summary>
        public string StopType = "bus.stop";
    }

    /// <summary>A line the wizard proposes: its way, stops, vehicle and figures; or why not (<see cref="Reason"/>).</summary>
    public sealed class WizardPlan
    {
        /// <summary>Why there is no line, translated or marked for translation; null when it can be built.</summary>
        public string Reason;

        /// <summary>The depot is why (it is not connected, runs no such line, or is full).</summary>
        public bool DepotFails;

        public Entity Depot;
        public float3 DepotAt;
        public TransitMode Mode;
        public TransitVehicleType Vehicle;
        public IReadOnlyList<float3> Out = Array.Empty<float3>();
        public IReadOnlyList<float3> Back = Array.Empty<float3>();
        public LineProposal Stops = new LineProposal();
        public WizardFigures Figures;
        public int FreeBays;
        public string StopType;

        public bool Ready => Reason == null && Figures != null;
    }

    /// <summary>A line suggested where many commuters have none (issue #716): its corridor, the line the wizard proposes along it and what it would do.</summary>
    public sealed class SuggestedLine
    {
        public SuggestedCorridor Corridor;
        public float3 Start, End;
        public WizardPlan Plan;

        /// <summary>Riders a weekday, of the corridor's commuters.</summary>
        public int Riders;

        /// <summary>Households in reach of its stops and of no open line's; filled in by who shows it.</summary>
        public int NewHouseholds;

        /// <summary>The share of its running costs its riders' fares would cover, thousandths.</summary>
        public int CoverPermille => Plan?.Figures == null || Plan.Figures.BreakEvenRiders <= 0 ? 0 : (int)(1000L * Riders / Plan.Figures.BreakEvenRiders);
    }

    /// <summary>What the wizard keeps between two looks at the same network (issue #715): the player drags, and most places were asked before.</summary>
    public sealed class WizardCache
    {
        internal LaneLocator Locator;
        internal readonly Dictionary<(int, int, int, int), (bool ok, float3 at, float3 cursor)> Stands = new Dictionary<(int, int, int, int), (bool, float3, float3)>();
        uint m_Version;
        int m_Kind;

        internal void For(TrafficSim sim, uint version, int kind)
        {
            if (sim == null) Locator = null;
            else if (Locator == null || Locator.Network != sim.Network)
            {
                Locator = new LaneLocator(sim.Network);
                Stands.Clear();
            }

            if (version == m_Version && kind == m_Kind && Stands.Count < 20_000) return;
            m_Version = version;
            m_Kind = kind;
            Stands.Clear();
        }
    }

    public static partial class TransportEditor
    {
        /// <summary>How near a click a station must be to start or end a line there, metres.</summary>
        public const float WizardStationReach = 60f;

        /// <summary>Vehicle models the wizard tries for a way, and depots it tries for a line with none chosen.</summary>
        const int WizardVehicles = 6, WizardDepots = 6;

        /// <summary>
        /// The line the wizard proposes for a request (issue #715): the vehicles' own way out and back
        /// (<see cref="BusService.WayThrough"/>), the stops along it (<see cref="LineWizard"/>) and what it costs. Only reads the
        /// city; <c>AddBusLineCommand.FromPlan</c> builds it.
        /// </summary>
        public static WizardPlan PlanLine(EntityManager em, WizardRequest request, WizardCache cache = null)
        {
            cache ??= new WizardCache();
            if (request.Depot != Entity.Null) return PlanFrom(em, request, request.Depot, cache);

            // The nearest depot that is connected and has room (#716).
            var depots = new List<(float away, ulong id, Entity depot)>();
            foreach ((Entity e, TransportFacility f) in Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || !type.IsDepot || FreeBays(em, e) < 1) continue;
                if (request.Kind.HasValue && LineKinds.DepotReason(request.Kind.Value, type) != null) continue;
                if (!request.Editor && OwnerReason(TransportRules.Current.OwnerOf(type)) != null) continue;
                float2 at = f.Position.xz;
                depots.Add((math.min(math.distance(at, request.Start.xz), math.distance(at, request.End.xz)), PersistentIds.Of(em, e), e));
            }

            depots.Sort((a, b) => a.away != b.away ? a.away.CompareTo(b.away) : a.id.CompareTo(b.id));
            WizardPlan plan = null;
            for (int i = 0; i < depots.Count && i < WizardDepots; i++)
            {
                WizardPlan next = PlanFrom(em, request, depots[i].depot, cache);
                if (next.Ready || !next.DepotFails) return next;
                plan ??= next;
            }

            return plan ?? new WizardPlan { DepotFails = true, Reason = Translations.Mark("No depot with room for it.") };
        }

        /// <summary>How far from a corridor's end a suggested line's end looks for a street, metres.</summary>
        const float SuggestedEndReach = 800f;

        /// <summary>The bus line suggested along a corridor (issue #716), from the nearest connected depot with room; null when none can run there.</summary>
        public static SuggestedLine Suggest(EntityManager em, SuggestedCorridor corridor, bool editor, WizardCache cache)
        {
            Traffic.TrafficSystem traffic = em.World?.GetExistingSystemManaged<Traffic.TrafficSystem>();
            if (traffic == null || !traffic.FollowsRoads) return null;
            cache.For(traffic.Sim, Version(em), (int)TransitMode.Bus);
            if (!OnStreet(cache.Locator, corridor.From, out float3 from) || !OnStreet(cache.Locator, corridor.To, out float3 to)) return null;
            var request = new WizardRequest { Kind = TransitMode.Bus, Start = from, End = to, Editor = editor };
            WizardPlan plan = PlanLine(em, request, cache);
            if (!plan.Ready) return null;
            var suggested = new SuggestedLine { Corridor = corridor, Start = from, End = to, Plan = plan };
            double speed = plan.Figures.RoundKm * 1000.0 / Math.Max(1.0, plan.Figures.RoundSeconds);
            suggested.Riders = (int)Math.Round(LineSuggestions.RidersPerDay(corridor.Flows, plan.Stops.Out, TransitModes.WalkReachMetres(plan.Mode), speed,
                (LineKinds.DefaultTimetable(plan.Mode) ?? Timetable.UrbanDefault()).PeakHeadwaySeconds, FareState.Effective(em, TransitRules.Current.Fares), TransitRules.Current.ModeChoice));
            return suggested.Riders > 0 ? suggested : null;
        }

        static bool OnStreet(LaneLocator locator, float2 at, out float3 on)
        {
            on = default;
            if (!locator.TryNearest(at, TravelMode.Bus, SuggestedEndReach, out int lane, out float along, out float _)) return false;
            on = locator.Network.Lanes[lane].Path.PointAt(along);
            return true;
        }

        /// <summary>The stops of the lines open now, both ways, with how far people walk to each (issue #716); freight takes nobody.</summary>
        public static List<ServedStop> ServedStops(EntityManager em)
        {
            var served = new List<ServedStop>();
            void Take(int number, float reach, Entity stop)
            {
                if (Stations.LinePlatforms.PositionOf(em, stop, out float3 at)) served.Add(new ServedStop { Line = number, At = at.xz, Reach = reach }); // a drawn station too (#1764)
            }

            foreach ((Entity e, BusLine line) in Lines(em))
            {
                if (TransitSystems.Of(line.Mode).Freight) continue;
                float reach = TransitModes.WalkReachMetres(line.Mode);
                foreach (BusLineStop s in em.GetBuffer<BusLineStop>(e, true)) Take(line.Number, reach, s.Stop);
                if (!em.HasBuffer<BusLineReturnStop>(e)) continue;
                foreach (BusLineReturnStop s in em.GetBuffer<BusLineReturnStop>(e, true)) Take(line.Number, reach, s.Stop);
            }

            return served;
        }

        static WizardPlan PlanFrom(EntityManager em, WizardRequest request, Entity depot, WizardCache cache)
        {
            var plan = new WizardPlan { Depot = depot, StopType = request.StopType };
            WizardPlan Refuse(string reason, bool depotFails = false)
            {
                plan.Reason = reason;
                plan.DepotFails = depotFails;
                return plan;
            }

            if (!em.Exists(depot) || !em.HasComponent<TransportFacility>(depot) ||
                !(TransportCatalog.Type(em.GetComponentData<TransportFacility>(depot).Type.ToString()) is TransportFacilityType depotType) || !depotType.IsDepot)
            {
                return Refuse(Translations.Mark("A line starts from a bus or tram depot."), true);
            }

            TransportFacility facility = em.GetComponentData<TransportFacility>(depot);
            plan.DepotAt = facility.Position;
            if (!request.Editor && OwnerReason(TransportRules.Current.OwnerOf(depotType)) is string owner) return Refuse(owner, true);
            if (request.Kind.HasValue && LineKinds.DepotReason(request.Kind.Value, depotType) is string wrong) return Refuse(wrong, true);

            Traffic.TrafficSystem traffic = em.World?.GetExistingSystemManaged<Traffic.TrafficSystem>();
            TrafficSim sim = traffic != null && traffic.FollowsRoads ? traffic.Sim : null;
            TransitVehicleCatalog.Refresh(Core.Assets.AssetCatalog.Current);
            bool dated = TryNow(em, out long now);
            BusService.WizardWay furthest = null;
            string reason = null;
            foreach (TransitMode mode in request.Kind.HasValue ? new[] { request.Kind.Value } : LineKinds.AutomaticFor(depotType))
            {
                TransitSystem system = TransitSystems.Of(mode);
                if (!request.Editor && system.Feature is string feature && !RulesStateAccess.IsUnlocked(em, feature))
                {
                    reason ??= Translations.Mark("Not unlocked yet in this scenario.");
                    continue;
                }

                List<TransitVehicleType> candidates = TransitVehicleCatalog.ChoicesFor(mode);
                if (dated) candidates.RemoveAll(t => !TransitVehicleCatalog.Offered(t, now));
                int tried = 0;
                foreach (TransitVehicleType candidate in candidates)
                {
                    foreach (TransitVehicleType built in TransitVehicleCatalog.AtEveryGauge(candidate))
                    {
                        if (tried++ >= WizardVehicles) break;
                        cache.For(sim, Version(em), (int)mode);
                        if (!WizardEnds(em, request, mode, built, out List<float3> places, out string noStation))
                        {
                            reason ??= noStation;
                            continue;
                        }

                        BusService.WizardWay way = BusService.WayThrough(sim, cache.Locator, built.Id, facility.Entrance(depotType), places);
                        if (!way.Whole)
                        {
                            if (furthest == null || way.Reached > furthest.Reached) furthest = way;
                            continue;
                        }

                        plan.Mode = mode;
                        plan.Vehicle = built;
                        return Fill(em, request, plan, depotType, facility.Entrance(depotType), places, way, sim, cache);
                    }
                }

                if (candidates.Count == 0) reason ??= Translations.Mark("No vehicle for this kind of line is made yet.");
            }

            if (furthest == null) return Refuse(reason ?? Translations.Mark("No vehicle for this kind of line is made yet."));
            bool cutAtDepot = furthest.CutFrom < 0 || furthest.CutTo < 0;
            return Refuse(cutAtDepot
                // TRANSLATORS: The line wizard's reason (#715). {0} is the depot's vehicles: buses, trams or trains
                ? Translations.T("The depot's {0} cannot get to the line and back.", VehiclesOf(em, depot))
                // TRANSLATORS: The line wizard's reason (#715). {0} is the depot's vehicles: buses, trams or trains
                : Translations.T("The depot's {0} have no way there and back.", VehiclesOf(em, depot)), cutAtDepot);
        }

        /// <summary>The places a way goes through: the clicked ones, or for lines that only call at stations the stations there.</summary>
        static bool WizardEnds(EntityManager em, WizardRequest request, TransitMode mode, TransitVehicleType vehicle, out List<float3> places, out string reason)
        {
            places = new List<float3>();
            reason = null;
            if (ReusesOnly(mode))
            {
                Entity start = WizardStopNear(em, request.Start, WizardStationReach, mode, vehicle, true, out float3 startAt);
                Entity end = WizardStopNear(em, request.End, WizardStationReach, mode, vehicle, true, out float3 endAt);
                if (start == Entity.Null || end == Entity.Null)
                {
                    reason = TrainRoutes.KindOf(mode) != null ? Translations.Mark("Start and end the line at stations its trains fit.")
                        : Translations.Mark("Coaches call only at coach terminals, bus interchanges and stops in a hub with a railway station.");
                    return false;
                }

                places.Add(startAt);
                places.AddRange(request.Via);
                places.Add(endAt);
                return true;
            }

            places.Add(request.Start);
            places.AddRange(request.Via);
            places.Add(request.End);
            return true;
        }

        /// <summary>
        /// The stop a player puts at <paramref name="cursor"/> on a proposed line (issue #715): the one that stands there, else a new
        /// one beside the street. Returns null, or why not.
        /// </summary>
        public static string WizardStopAt(EntityManager em, WizardPlan plan, bool editor, float3 cursor, out WizardStop stop)
        {
            stop = new WizardStop { At = cursor, Cursor = cursor, Pinned = true };
            Entity there = WizardStopNear(em, cursor, 12f, plan.Mode, plan.Vehicle, false, out float3 stands);
            if (there != Entity.Null)
            {
                stop.Key = (long)PersistentIds.Of(em, there);
                stop.At = stop.Cursor = stands;
                return null;
            }

            if (ReusesOnly(plan.Mode)) return Translations.Mark("This kind of line calls only at stations that stand.");
            TransportFacilityType type = TransportCatalog.Type(plan.StopType);
            if (!SnapStop(em, type, cursor, out float3 at, out float yaw, TransitSystems.Of(plan.Mode).StreetTrack)) return Translations.Mark("A stop stands beside a road.");
            stop.At = at;
            return Check(em, type, at, yaw, editor);
        }

        /// <summary>Kinds the wizard builds no stop for: trains call at stations, coaches at terminals and interchanges.</summary>
        static bool ReusesOnly(TransitMode mode) => TrainRoutes.KindOf(mode) != null || TransitSystems.Of(mode).CoachStops;

        /// <summary>Whether a line of the kind may call at a facility that stands.</summary>
        static bool WizardMayCall(EntityManager em, Entity e, TransportFacilityType type, TransitMode mode, TransitVehicleType vehicle)
        {
            if (TrainRoutes.KindOf(mode) != null) return type.Kind == TransportFacilityKind.RailStation && RailStations.Fits(type, vehicle) && RailStations.CallsAt(type, mode);
            TransitSystem system = TransitSystems.Of(mode);
            if (system.CoachStops)
            {
                return (type.Kind == TransportFacilityKind.CoachTerminal || type.Kind == TransportFacilityKind.BusStop) && BusesCallAt(em, e) &&
                       CoachStopsReason(em, new[] { e }) == null;
            }

            return type.Kind == TransportFacilityKind.BusStop && (system.StreetTrack ? BesideTramTrack(em, e) : BusesCallAt(em, e));
        }

        static WizardPlan Fill(EntityManager em, WizardRequest request, WizardPlan plan, TransportFacilityType depotType, float2 gate, List<float3> ends,
            BusService.WizardWay way, TrafficSim sim, WizardCache cache)
        {
            TransitSystem system = TransitSystems.Of(plan.Mode);
            bool reuse = ReusesOnly(plan.Mode);
            bool left = (system.StreetTrack ? GameSetup.Current.TrafficSides.Tram : GameSetup.Current.TrafficSides.Road) == TrafficSide.Left;
            float spacing = LineWizard.SpacingOf(system);
            LineWizard.StandsAt stands = reuse ? null : StandsAt(em, request, system, left, cache);
            LineProposal Propose(BusService.WizardWay w) =>
                LineWizard.Propose(w.Out, w.Back, WizardPlaces(em, w, plan.Mode, plan.Vehicle), spacing, reuse, left, stands, request.Edits);
            LineProposal stops = Propose(way);

            // Stops off the way: the vehicles go round by them, or do without.
            if (!reuse && way.Out.Count > 1)
            {
                var measure = new WayMeasure(way.Out);
                bool Off(WizardStop s)
                {
                    measure.Project(s.At.xz, out float away, out _);
                    return away > LineWizard.OnWayMetres;
                }

                if (stops.Out.Exists(Off))
                {
                    var through = new List<(float along, float3 at)>();
                    foreach (WizardStop s in stops.Out) if (Off(s)) through.Add((s.Along, s.At));
                    foreach (float3 v in request.Via) through.Add((measure.Project(v.xz, out _, out _), v));
                    through.Sort((a, b) => a.along.CompareTo(b.along));
                    var places = new List<float3> { ends[0] };
                    foreach ((float _, float3 at) in through) places.Add(at);
                    places.Add(ends[ends.Count - 1]);
                    BusService.WizardWay round = BusService.WayThrough(sim, cache.Locator, plan.Vehicle.Id, gate, places);
                    if (round.Whole)
                    {
                        way = round;
                        stops = Propose(way);
                    }
                    else
                    {
                        stops.Out.RemoveAll(s => Off(s) && !s.Pinned);
                    }
                }
            }

            plan.Out = way.Out;
            plan.Back = way.Back;
            plan.Stops = stops;
            if (stops.Out.Count < 2)
            {
                plan.Reason = Translations.Mark("A line needs at least two stops.");
                return plan;
            }

            plan.FreeBays = depotType.Yards != null ? FreeYardBays(em, plan.Depot, depotType, plan.Mode) : FreeBays(em, plan.Depot);
            if (plan.FreeBays < 1)
            {
                plan.Reason = NoRoom(em, plan.Depot);
                plan.DepotFails = true;
                return plan;
            }

            long cents = 0;
            TransportFacilityType stopType = TransportCatalog.Type(request.StopType);
            if (!request.Editor && stopType != null)
            {
                foreach (WizardStop s in stops.Out) if (s.IsNew) cents += CostCents(em, stopType, s.At, 0f, 0);
                foreach (WizardStop s in stops.Back) if (s.IsNew && !stops.Out.Exists(o => LineWizard.Same(o, s))) cents += CostCents(em, stopType, s.At, 0f, 0);
            }

            int calls = stops.Out.Count + (stops.Back.Count > 0 ? stops.Back.Count : stops.Out.Count - 2);
            long fare = FareState.Effective(em, TransitRules.Current.Fares).TypicalSingle(way.Metres);
            plan.Figures = WizardFigures.Of(plan.Vehicle, way.Metres, way.Seconds, calls, LineKinds.DefaultTimetable(plan.Mode), plan.FreeBays, request.Vehicles,
                IdleVehicles(em, plan.Vehicle, plan.Mode), cents, fare);
            return plan;
        }

        /// <summary>Vehicles of a model standing idle in the fleet a new line of the kind runs with.</summary>
        static int IdleVehicles(EntityManager em, TransitVehicleType vehicle, TransitMode mode)
        {
            TransitFleet fleet = TransportSystem.Of(em.World)?.Fleet;
            if (fleet == null) return 0;
            string own = TransitRules.Current.DefaultOperatorFor(mode).Id;
            int n = 0;
            foreach (FleetVehicle v in fleet.Vehicles) if (v.Line == 0 && v.TypeId == vehicle.Id && v.OperatorId == own) n++;
            return n;
        }

        /// <summary>The stops near a way that a line of the kind may call at.</summary>
        static List<WizardPlace> WizardPlaces(EntityManager em, BusService.WizardWay way, TransitMode mode, TransitVehicleType vehicle)
        {
            var places = new List<WizardPlace>();
            if (way.Out.Count < 2 || way.Back.Count < 2) return places;
            var there = new WayMeasure(way.Out);
            var back = new WayMeasure(way.Back);
            bool track = TransitSystems.Of(mode).StreetTrack, left = (track ? GameSetup.Current.TrafficSides.Tram : GameSetup.Current.TrafficSides.Road) == TrafficSide.Left;
            float2 lo = float.MaxValue, hi = float.MinValue;
            foreach (IReadOnlyList<float3> path in new[] { way.Out, way.Back })
            {
                foreach (float3 p in path)
                {
                    lo = math.min(lo, p.xz);
                    hi = math.max(hi, p.xz);
                }
            }

            foreach ((Entity e, TransportFacility f) in Facilities(em))
            {
                float2 at = f.Position.xz;
                const float reach = LineWizard.NearWayMetres;
                if (at.x < lo.x - reach || at.y < lo.y - reach || at.x > hi.x + reach || at.y > hi.y + reach) continue;
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || (type.Kind != TransportFacilityKind.BusStop && type.Kind != TransportFacilityKind.RailStation && type.Kind != TransportFacilityKind.CoachTerminal)) continue;
                there.Project(at, out float away, out _);
                if (away > reach) back.Project(at, out away, out _);
                if (away > reach || !WizardMayCall(em, e, type, mode, vehicle)) continue;
                places.Add(new WizardPlace
                {
                    Key = (long)PersistentIds.Of(em, e), At = f.Position,
                    EitherSide = type.OffStreet || type.Kind != TransportFacilityKind.BusStop || StopForm(em, e) == TramStopForm.CentralPlatform,
                    OtherSide = OtherSideThan(em, left, f.Position, track), // #1729
                });
            }

            // The drawn stations (#1764), each by its platform nearest the way.
            if (LineCalls.KindOf(mode) != null && Stations.StationQueries.Any(em))
            {
                var drawn = new SortedDictionary<long, (float away, float3 at, Entity station)>();
                foreach (Entity platform in Stations.StationQueries.Platforms(em))
                {
                    Entity station = Stations.StationQueries.StationOf(em, platform);
                    if (station == Entity.Null) continue;
                    Entity old = em.GetComponentData<Stations.Station>(station).Facility;
                    if (old != Entity.Null && em.Exists(old) && em.HasComponent<TransportFacility>(old)) continue; // an old station: above
                    float3 at = Stations.StationQueries.Extent(em, platform).Middle;
                    there.Project(at.xz, out float away, out _);
                    if (away > LineWizard.NearWayMetres) back.Project(at.xz, out away, out _);
                    long key = (long)PersistentIds.Of(em, station);
                    if (away <= LineWizard.NearWayMetres && (!drawn.TryGetValue(key, out (float away, float3 at, Entity station) best) || away < best.away)) drawn[key] = (away, at, station);
                }

                foreach (KeyValuePair<long, (float away, float3 at, Entity station)> d in drawn)
                {
                    if (WizardMayCall(em, d.Value.station, mode, vehicle, false)) places.Add(new WizardPlace { Key = d.Key, At = d.Value.at, EitherSide = true });
                }
            }

            places.Sort((a, b) => a.Key.CompareTo(b.Key));
            return places;
        }

        /// <summary>How far from the lane's middle, towards the kerb, the wizard looks for a stop's place, metres.</summary>
        static readonly float[] s_KerbLooks = { 6f, 10f, 16f, 3f };

        /// <summary>Where a new stop may stand beside a place on the way: at the kerb on the side its doors open, passing the build's own checks.</summary>
        static LineWizard.StandsAt StandsAt(EntityManager em, WizardRequest request, TransitSystem system, bool left, WizardCache cache)
        {
            TransportFacilityType type = TransportCatalog.Type(request.StopType);
            return (float3 onWay, float2 direction, out float3 at, out float3 cursor) =>
            {
                at = cursor = onWay;
                if (type == null || type.Kind != TransportFacilityKind.BusStop) return false;
                (int, int, int, int) key = ((int)math.round(onWay.x), (int)math.round(onWay.z), (int)math.round(math.atan2(direction.y, direction.x) * 8f), (int)math.round(onWay.y));
                if (cache.Stands.TryGetValue(key, out (bool ok, float3 at, float3 cursor) known))
                {
                    at = known.at;
                    cursor = known.cursor;
                    return known.ok;
                }

                bool there = left != OtherSideThan(em, left, onWay, system.StreetTrack); // #1729: the street's own side
                float2 kerb = there ? new float2(-direction.y, direction.x) : new float2(direction.y, -direction.x);
                bool ok = false;
                foreach (float off in s_KerbLooks)
                {
                    var look = new float3(onWay.x + kerb.x * off, onWay.y, onWay.z + kerb.y * off);
                    if (!SnapStop(em, type, look, out float3 stands, out float yaw, system.StreetTrack)) continue;
                    float2 from = stands.xz - onWay.xz;
                    if (math.dot(from, kerb) < 0f || math.abs(math.dot(from, direction)) > 15f || math.length(from) > LineWizard.OnWayMetres) continue;
                    if (Check(em, type, stands, yaw, request.Editor) != null) continue;
                    at = stands;
                    cursor = look;
                    ok = true;
                    break;
                }

                cache.Stands[key] = (ok, at, cursor);
                return ok;
            };
        }
    }
}
