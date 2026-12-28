using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Rules;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Traffic;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Lines with both ends beyond the map (issue #1414, <see cref="ThroughLines"/>): opening one, and what is different when
    /// one is changed. They run on railways, need no depot, and may call at stations on the map or at none; a goods line
    /// (<see cref="TransitMode.Freight"/>) calls at none and runs a locomotive with its wagons (<see cref="FreightYardTrain"/>, on the line).
    /// </summary>
    public static partial class TransportEditor
    {
        /// <summary>The depot type whose owner says who may open a train line without a depot.</summary>
        public const string TrainDepotType = "rail.depot";

        /// <summary>Where a line comes in to the map now: the railway end at the edge nearest its chosen point; null for a line without a near end beyond the map, or when that way in is gone.</summary>
        public static float2? NearPoint(EntityManager em, BusLine line) => line.IsThrough ? NearestMapEdge(MapEdgeEndsFor(em, line.Mode), line.NearAt) : null;

        /// <summary>Whether lines of this kind may run through the map: trains that may leave it, and goods trains.</summary>
        public static bool RunsThrough(TransitMode mode) => TransitSystems.Of(mode).Freight || (OutsideLinks.CanLeaveMap(mode) && OutsideLinks.ByRail(mode));

        static readonly string GoodsKeepTheirTrain = Translations.Mark("A goods line keeps its train: open another for a different one.");

        /// <summary>
        /// The way a line is drawn while it does not run: straight from stop to stop, from its near end beyond the map and to its
        /// far one where it has them, round the loop where it is one.
        /// </summary>
        public static List<float3> StraightPath(in BusLine line, IReadOnlyList<float3> stops)
        {
            var path = new List<float3>();
            if (line.IsThrough) path.Add(OnGround(line.NearAt));
            path.AddRange(stops);
            if (line.LeavesMap) path.Add(OnGround(line.OutsideAt));
            else if (line.Shape == (byte)LineShape.Loop && stops.Count > 2) path.Add(stops[0]);
            return path;

            static float3 OnGround(float2 at) => new float3(at.x, MapSession.HasMap ? MapSession.GroundHeight(at.x, at.y) : 0f, at.y);
        }

        /// <summary>Whether a line is a goods line through the map.</summary>
        public static bool IsThroughFreight(in BusLine line) => line.IsThrough && TransitSystems.Of(line.Mode).Freight;

        /// <summary>
        /// Opens a line of <paramref name="mode"/> that comes in at the railway end at the map edge nearest <paramref name="nearAt"/> and goes
        /// out at the one nearest <paramref name="farAt"/>, calling at the stations at <paramref name="stopPoints"/> (none is fine), and back.
        /// <paramref name="vehicleType"/> is its train, or null for the first on sale that can run it; a goods line takes
        /// <paramref name="locomotive"/> and <paramref name="wagons"/> instead (both, or neither for the container train). The
        /// kilometres are to the towns beyond either end, 0 for the usual distance. Returns the line, or Entity.Null with the reason.
        /// </summary>
        public static Entity AddThroughLine(EntityManager em, float3 nearAt, float3 farAt, IReadOnlyList<float3> stopPoints, TransitMode mode, string vehicleType,
            string locomotive, string wagons, int trains, int nearKm, int farKm, float radius, bool editor, out string reason)
        {
            bool goods = TransitSystems.Of(mode).Freight;
            if (!RunsThrough(mode))
            {
                reason = Translations.Mark("Only commuter, intercity and high-speed trains and goods trains run through the map.");
                return Entity.Null;
            }

            if (!editor && TransportCatalog.Type(TrainDepotType) is TransportFacilityType depotType && OwnerReason(TransportRules.Current.OwnerOf(depotType)) is string owner)
            {
                reason = owner;
                return Entity.Null;
            }

            if (!editor && (!RulesStateAccess.IsUnlocked(em, Features.Rail) || (TransitSystems.Of(mode).Feature is string feature && !RulesStateAccess.IsUnlocked(em, feature))))
            {
                reason = Translations.Mark("Not unlocked yet in this scenario.");
                return Entity.Null;
            }

            reason = ThroughTrains(trains);
            if (reason != null) return Entity.Null;

            List<(long id, float x, float z)> edges = MapEdgeEndsFor(em, mode);
            float2? near = NearestMapEdge(edges, nearAt.xz), far = NearestMapEdge(edges, farAt.xz);
            reason = !near.HasValue || !far.HasValue ? Translations.Mark("No railway leaves the map near there.") : SameEnds(near.Value, far.Value);
            if (reason != null) return Entity.Null;

            var stops = new List<Entity>();
            reason = ThroughStops(em, stopPoints, radius, goods, stops);
            if (reason != null) return Entity.Null;

            TransitVehicleCatalog.Refresh(Core.Assets.AssetCatalog.Current);
            string train = goods
                ? GoodsTrainFor(em, near.Value, far.Value, locomotive, wagons, editor, out reason)
                : PassengerTrainFor(em, near.Value, far.Value, stops, mode, vehicleType, editor, out reason);
            if (train == null) return Entity.Null;

            Entity networks = GetOrCreateNetworks(em);
            TransportNetworks n = em.GetComponentData<TransportNetworks>(networks);
            Entity line = em.CreateEntity(typeof(BusLine));
            PersistentIds.Assign(em, line);
            em.SetComponentData(line, new BusLine
            {
                Number = n.NextLineNumber, Buses = trains, Shape = (byte)LineShape.TwoWay,
                VehicleType = new FixedString32Bytes(train),
                Operator = new FixedString32Bytes(goods ? ThroughLines.FreightOperator : TransitRules.Current.DefaultOperatorFor(mode).Id),
                NearAt = near.Value, NearKm = ThroughKm(mode, nearKm),
                OutsideAt = far.Value, OutsideKm = ThroughKm(mode, farKm),
            });
            if (goods && !string.IsNullOrEmpty(locomotive)) em.AddComponentData(line, new FreightYardTrain { Locomotive = locomotive, Wagons = wagons });
            DynamicBuffer<BusLineStop> buffer = em.AddBuffer<BusLineStop>(line);
            foreach (Entity stop in stops) buffer.Add(new BusLineStop { Stop = stop });
            if ((goods ? RailFreight.Timetable() : LineKinds.DefaultTimetable(mode)) is Timetable timetable) BusLinePeriod.Write(em.AddBuffer<BusLinePeriod>(line), timetable);

            n.NextLineNumber++;
            em.SetComponentData(networks, n);
            Stations.LinePlatforms.Refresh(em, line);
            if (!goods) LineFares.SetDefault(em, line, mode);
            Bump(em);
            return line;
        }

        /// <summary>The distance to the town beyond an end as a line keeps it; 0 asks for the usual one (goods trains': <see cref="RailFreight.OutsideKm"/>).</summary>
        static ushort ThroughKm(TransitMode mode, int km) =>
            (ushort)OutsideLinks.ClampKm(mode, km > 0 ? km : TransitSystems.Of(mode).Freight ? RailFreight.OutsideKm : OutsideLinks.DefaultDistanceKm(mode));

        static string ThroughTrains(int trains) =>
            // TRANSLATORS: why a railway line that crosses the map cannot have this many trains. {0} is the most it may run
            trains < 1 || trains > ThroughLines.MaxTrains ? Translations.T("A line through the map runs from 1 to {0} trains.", ThroughLines.MaxTrains) : null;

        static string SameEnds(float2 near, float2 far) => ThroughLines.SameEnd(near.x, near.y, far.x, far.y)
            ? Translations.Mark("Trains through the map come in at one railway end and go out at another: choose two.") : null;

        /// <summary>The stations a line through the map calls at, found by their points; the reason, or null.</summary>
        static string ThroughStops(EntityManager em, IReadOnlyList<float3> points, float radius, bool goods, List<Entity> into)
        {
            if (goods && points != null && points.Count > 0) return Translations.Mark("Goods trains through the map do not call on it.");
            foreach (float3 p in points ?? System.Array.Empty<float3>())
            {
                Entity stop = LineStopAt(em, p, radius, rail: true, tram: false);
                if (stop == Entity.Null) return Translations.Mark("Every point of a train line must be a rail station.");
                if (into.Count == 0 || into[into.Count - 1] != stop) into.Add(stop);
            }

            return null;
        }

        /// <summary>The train a goods line through the map runs, by its id, or null with the reason: the stock must fit the track at both ends and get from one to the other.</summary>
        static string GoodsTrainFor(EntityManager em, float2 near, float2 far, string locomotive, string wagons, bool editor, out string reason)
        {
            Core.Assets.AssetCatalog catalog = Core.Assets.AssetCatalog.Current;
            TrafficSystem traffic = em.World?.GetExistingSystemManaged<TrafficSystem>();
            long? today = !editor && TryNow(em, out long now) && now > 0 ? now : (long?)null;
            foreach (float2 end in new[] { near, far })
            {
                YardTrack track = TransportSystem.TrackAtPoint(traffic?.Sim, end);
                reason = FreightTrains.Refusal(catalog, locomotive, wagons, track, today);
                if (reason != null) return null;
            }

            TransitVehicleType train = string.IsNullOrEmpty(locomotive) ? RailFreight.Train : FreightTrains.Make(catalog.Find(locomotive), catalog.Find(wagons));
            if (train == null)
            {
                reason = Translations.Mark("No such rolling stock is loaded.");
                return null;
            }

            reason = CannotRunThrough(em, near, far, System.Array.Empty<Entity>(), train.Id);
            // The line keeps the container train's id, as the yards' lines do: its own train is in its FreightYardTrain, whose id may be longer than a line's.
            return reason == null ? RailFreight.TypeId : null;
        }

        /// <summary>The train a passenger line through the map opens with: the one asked for, or the first on sale that can run it; null with the reason.</summary>
        static string PassengerTrainFor(EntityManager em, float2 near, float2 far, IReadOnlyList<Entity> stops, TransitMode mode, string vehicleType, bool editor, out string reason)
        {
            reason = null;
            bool dated = TryNow(em, out long now);
            List<TransitVehicleType> candidates;
            if (string.IsNullOrEmpty(vehicleType))
            {
                candidates = TransitVehicleCatalog.ChoicesFor(mode);
                if (dated) candidates.RemoveAll(t => !TransitVehicleCatalog.Offered(t, now));
                candidates.RemoveAll(IsCarShuttle);
            }
            else
            {
                TransitVehicleType asked = TransitVehicleCatalog.Type(vehicleType);
                reason = asked == null ? Translations.Mark("There is no such vehicle.")
                    : asked.Mode != mode ? Translations.Mark("That train is not made for this kind of line.")
                    : IsCarShuttle(asked) ? NoShuttleThrough
                    : dated && !editor && !TransitVehicleCatalog.Offered(asked, now) ? NotOffered(asked, now) : null;
                if (reason != null) return null;
                candidates = new List<TransitVehicleType> { asked };
            }

            foreach (TransitVehicleType candidate in candidates)
            {
                foreach (TransitVehicleType built in TransitVehicleCatalog.AtEveryGauge(candidate))
                {
                    string why = PlatformsTooShort(em, stops, built.Id, LineShape.TwoWay, default, (near, far)) ?? AirlocksMissing(em, stops, mode) ?? CannotRunThrough(em, near, far, stops, built.Id);
                    if (why == null)
                    {
                        reason = null;
                        return built.Id;
                    }

                    reason ??= why;
                }
            }

            reason ??= Translations.Mark("No vehicle for this kind of line is made yet.");
            return null;
        }

        static string NoShuttleThrough => Translations.Mark("A car shuttle runs between its own two terminals, not beyond the map.");

        /// <summary>Whether a train takes cars, coaches or lorries on board: its line is a car shuttle's, with its own service.</summary>
        static bool IsCarShuttle(TransitVehicleType type) => ShuttleTrain.Of(Core.Assets.AssetCatalog.Current, type) != null;

        /// <summary>Null when a train can run in at one edge, through every stop and out at the other, and back; else which leg is cut (as <see cref="CannotReach(EntityManager, Entity, IReadOnlyList{Entity}, string, LineShape, float2?)"/> says it).</summary>
        static string CannotRunThrough(EntityManager em, float2 near, float2 far, IReadOnlyList<Entity> stops, string vehicleTypeId)
        {
            TrafficSystem traffic = em.World?.GetExistingSystemManaged<TrafficSystem>();
            if (traffic == null || !traffic.FollowsRoads) return null;
            int km = CoachLinks.DefaultDistanceKm;
            var input = new BusLineInput
            {
                Number = 0, Shape = LineShape.TwoWay, VehicleType = vehicleTypeId, Buses = 1,
                Depot = (CoachLinks.NearEdgeKey(0), near),
                Near = (CoachLinks.NearEdgeKey(0), near), NearKm = km,
                Outside = (CoachLinks.EdgeKey(0), far), OutsideKm = km,
            };
            FillStops(em, input, stops, vehicleTypeId, LineShape.TwoWay, (near, far));
            if (BusService.Reachable(traffic.Sim, input, out long from, out long to)) return null;
            string Name(long key) => CoachLinks.IsEdgeKey(key) ? Translations.T("the edge of the map") : Translations.T("stop {0}", key);
            string trains = Translations.T("trains");
            if (SteepReason(em, traffic.Sim, input, from, to, trains, Name(from), Name(to)) is string steep) return steep;
            return WithWorks(em, Translations.T("The line's {0} cannot get from {1} to {2}.", trains, Name(from), Name(to)));
        }

        /// <summary><see cref="CannotReach(EntityManager, Entity, IReadOnlyList{Entity}, string, LineShape, float2?)"/> for a line that is open: from its depot, or from the edge it comes in at when both its ends are beyond the map.</summary>
        static string LineCannotReach(EntityManager em, in BusLine line, IReadOnlyList<Entity> stops, string vehicleTypeId)
        {
            if (!line.IsThrough) return CannotReach(em, line.Depot, stops, vehicleTypeId, (LineShape)line.Shape, OutsidePoint(em, line));
            float2? near = NearPoint(em, line), far = OutsidePoint(em, line);
            return near.HasValue && far.HasValue ? CannotRunThrough(em, near.Value, far.Value, stops, vehicleTypeId) : Translations.Mark("No railway leaves the map near there.");
        }

        /// <summary>
        /// Why how a line through the map runs cannot change like this, or null (also for every other line): it runs there and
        /// back; a goods line keeps its kind of train and its railway, and no passenger line becomes one or a car shuttle's.
        /// </summary>
        static string ThroughServiceReason(in BusLine line, LineShape? shape, string vehicleType, string operatorId)
        {
            if (!line.IsThrough) return null;
            if (shape == LineShape.Loop) return Translations.Mark("A line through the map runs there and back.");
            if (IsThroughFreight(line))
            {
                if (vehicleType != null) return GoodsKeepTheirTrain;
                return operatorId != null && operatorId != line.OperatorId ? Translations.Mark("Goods trains through the map belong to a railway beyond it.") : null;
            }

            if (operatorId == ThroughLines.FreightOperator) return Translations.Mark("There is no such operator for municipal lines.");
            return vehicleType != null && TransitVehicleCatalog.Type(vehicleType) is TransitVehicleType type && IsCarShuttle(type) ? NoShuttleThrough : null;
        }

        /// <summary>Sets how many trains a line through the map runs: no depot limits them. Null, or why not.</summary>
        static string SetThroughTrains(EntityManager em, Entity e, BusLine line, int trains)
        {
            if (ThroughTrains(trains) is string wrong) return wrong;
            if (trains > line.Buses && !IsThroughFreight(line) && TryNow(em, out long now))
            {
                TransitVehicleCatalog.Refresh(Core.Assets.AssetCatalog.Current);
                if (TransitVehicleCatalog.Type(line.VehicleTypeId) is TransitVehicleType type && !TransitVehicleCatalog.Offered(type, now))
                {
                    return Translations.Mark("This line's vehicle is no longer made: choose another before ordering more.");
                }
            }

            line.Buses = trains;
            em.SetComponentData(e, line);
            Bump(em);
            return null;
        }

        /// <summary>Gives a line through the map other stations to call at, or none. Null, or why not.</summary>
        static string SetThroughStops(EntityManager em, Entity e, in BusLine line, IReadOnlyList<float3> stopPoints, float radius)
        {
            var stops = new List<Entity>();
            string reason = ThroughStops(em, stopPoints, radius, IsThroughFreight(line), stops)
                            ?? PlatformsTooShort(em, stops, line.VehicleTypeId, LineShape.TwoWay, e) ?? MixPlatformsTooShort(em, e, stops)
                            ?? AirlocksMissing(em, stops, line.Mode) ?? LineCannotReach(em, line, stops, line.VehicleTypeId);
            if (reason != null) return reason;
            DynamicBuffer<BusLineStop> buffer = em.GetBuffer<BusLineStop>(e);
            buffer.Clear();
            foreach (Entity stop in stops) buffer.Add(new BusLineStop { Stop = stop });
            Stations.LinePlatforms.Refresh(em, e);
            Bump(em);
            return null;
        }

        /// <summary>Moves one end of a line through the map to another railway end at the edge, or its town nearer or further (<paramref name="km"/>, 0 keeps it). Null, or why not.</summary>
        static string SetThroughEnd(EntityManager em, Entity e, BusLine line, bool near, float3? at, int km)
        {
            if (!at.HasValue) return Translations.Mark("Both ends of this line are beyond the map: close it, or open one from a depot.");
            float2? edge = NearestMapEdge(MapEdgeEndsFor(em, line.Mode), at.Value.xz);
            if (!edge.HasValue) return Translations.Mark("No railway leaves the map near there.");
            if (near)
            {
                line.NearAt = edge.Value;
                if (km > 0) line.NearKm = ThroughKm(line.Mode, km);
            }
            else
            {
                line.OutsideAt = edge.Value;
                if (km > 0) line.OutsideKm = ThroughKm(line.Mode, km);
            }

            if (SameEnds(line.NearAt, line.OutsideAt) is string same) return same;
            var stops = new List<Entity>();
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(e, true)) stops.Add(s.Stop);
            string train = IsThroughFreight(line) ? TransportSystem.YardTrain(em, e).Id : line.VehicleTypeId;
            if (LineCannotReach(em, line, stops, train) is string cut) return cut;
            em.SetComponentData(e, line);
            Stations.LinePlatforms.Refresh(em, e);
            Bump(em);
            return null;
        }
    }
}
