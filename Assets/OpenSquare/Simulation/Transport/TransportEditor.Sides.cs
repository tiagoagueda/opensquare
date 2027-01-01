using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>Stops where streets keep to sides of their own (issue #1729, <see cref="SegmentSides"/>).</summary>
    public static partial class TransportEditor
    {
        /// <summary>Whether any road or track has sides of its own. Where none has, everything reads the map's.</summary>
        public static bool AnyOwnSides(EntityManager em)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<SegmentSides>());
            return !query.IsEmptyIgnoreFilter;
        }

        /// <summary>
        /// Whether the vehicles of a street at <paramref name="at"/> keep to the other side than <paramref name="left"/>
        /// says; <paramref name="trams"/>: its trams.
        /// </summary>
        public static bool OtherSideThan(EntityManager em, bool left, float3 at, bool trams)
        {
            if (!AnyOwnSides(em)) return false;
            Entity street = RoadNetworkEditor.FindSegment(em, at, StopSnapRadius, out float _);
            if (street == Entity.Null) return false;
            TrafficSides sides = SegmentSides.Of(em, street);
            return ((trams ? sides.Tram : sides.Road) == TrafficSide.Left) != left;
        }

        // TRANSLATORS: Why a bus or tram cannot run a line: some of its stops are on the vehicle's right and some on its left, and its doors are on one side only.
        public static readonly string DoorsOnOneSide = Translations.Mark("This line has stops on both sides of the vehicle: it needs doors on both sides.");

        /// <summary>
        /// Null when a road or tram vehicle's doors open at every stop, else <see cref="DoorsOnOneSide"/>: the line runs
        /// through streets that keep right and streets that keep left, and the vehicle has doors on one side. A line all in
        /// streets of one side takes any: its vehicles are built for that side.
        /// </summary>
        public static string DoorsRefusal(EntityManager em, IReadOnlyList<Entity> stops, TransitVehicleType type)
        {
            if (type?.Spec == null || type.Spec.DoorSides == Core.Assets.DoorSides.Both || !AnyOwnSides(em)) return null;
            bool trams = TransitSystems.Of(type.Mode).StreetTrack, right = false, left = false;
            foreach (Entity stop in stops)
            {
                if (!em.Exists(stop) || !em.HasComponent<TransportFacility>(stop)) continue;
                TransportFacility f = em.GetComponentData<TransportFacility>(stop);
                TransportFacilityType place = TransportCatalog.Type(f.Type.ToString());
                if (place == null || place.Kind != TransportFacilityKind.BusStop || place.OffStreet) continue; // bays off the street are driven into from either side
                float3 kerb = f.Position + new float3(math.sin(f.Yaw), 0f, math.cos(f.Yaw)) * StopSetback;
                Entity street = IsDrawnStreetStop(em, stop) ? em.GetComponentData<StreetStop>(stop).Segment : RoadNetworkEditor.FindSegment(em, kerb, StopSnapRadius, out float _);
                TrafficSides sides = street != Entity.Null ? SegmentSides.Of(em, street) : SegmentSides.OfMap;
                if ((trams ? sides.Tram : sides.Road) == TrafficSide.Right) right = true;
                else left = true;
            }

            return right && left ? DoorsOnOneSide : null;
        }

        /// <summary>As <see cref="DoorsRefusal"/> for a vehicle a line is to get; a line that has such stops already (its street was turned) keeps its kind.</summary>
        static string DoorsRefusal(EntityManager em, IReadOnlyList<Entity> stops, TransitVehicleType type, Entity line)
        {
            if (DoorsRefusal(em, stops, type) is not string refusal) return null;
            if (line == Entity.Null || !em.HasBuffer<BusLineStop>(line)) return refusal;
            var had = new List<Entity>();
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(line, true)) had.Add(s.Stop);
            return DoorsRefusal(em, had, TransitVehicleCatalog.Type(em.GetComponentData<BusLine>(line).VehicleTypeId)) == null ? refusal : null;
        }

        /// <summary>
        /// The street stops of roads whose traffic is about to keep to the other side (the driving-side brush, #1729). Made
        /// before the roads change; <see cref="MoveAcross"/> after it takes each stop over to the other kerb with the
        /// traffic it serves, as Sweden's went in 1967. A stop keeps its name, its lines and the people waiting there, and
        /// vehicles call at it going the way they did. Bays off the street (a lay-by, an interchange) stay where they are:
        /// the lines find the side they call on anew.
        /// </summary>
        public sealed class StopsOfStreets
        {
            struct Street
            {
                public Entity Segment;
                public CrossSection Was;
                public TrafficSides Sides;
                public List<Entity> Drawn;
                public List<(Entity stop, bool trams)> Old;
            }

            readonly List<Street> m_Streets = new List<Street>();

            public StopsOfStreets(EntityManager em, IReadOnlyList<Entity> segments)
            {
                var facilities = new List<(Entity stop, float3 at)>();
                foreach ((Entity e, TransportFacility f) in Facilities(em))
                {
                    TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                    if (type != null && type.Kind == TransportFacilityKind.BusStop && !type.OffStreet && !IsDrawnStreetStop(em, e)) facilities.Add((e, f.Position));
                }

                foreach (Entity segment in segments)
                {
                    if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) continue;
                    var street = new Street
                    {
                        Segment = segment, Was = SegmentCrossSection.Read(em, segment), Sides = SegmentSides.Of(em, segment), Drawn = StreetStopsOn(em, segment),
                    };
                    Bezier3 curve = em.GetComponentData<RoadSegment>(segment).Curve;
                    float reach = street.Was.HalfWidth + StopSetback + 1f;
                    foreach ((Entity stop, float3 at) in facilities)
                    {
                        // Only a stop beside the street is asked which road it belongs to (that asks every road).
                        if (math.sqrt(Bezier3.DistanceSqXZ(curve.Position(curve.ClosestT(at)), at)) > reach || StopRoadOf(em, stop, out float _) != segment) continue;
                        List<(Entity entity, BusLine line)> calling = LinesCallingAt(em, stop);
                        bool trams = street.Was.Has(LaneType.LightRail) && !LinesCallAt(calling, trams: false) &&
                                     (LinesCallAt(calling, trams: true) || !BusesCallAt(em, stop));
                        (street.Old ??= new List<(Entity, bool)>()).Add((stop, trams));
                    }

                    if (street.Drawn.Count > 0 || street.Old != null) m_Streets.Add(street);
                }
            }

            /// <summary>Takes the stops across where their street's traffic now keeps to the other side. Returns how many went.</summary>
            public int MoveAcross(EntityManager em)
            {
                int moved = 0;
                foreach (Street street in m_Streets)
                {
                    if (!em.Exists(street.Segment)) continue;
                    TrafficSides now = SegmentSides.Of(em, street.Segment);
                    if (now.Equals(street.Sides)) continue;
                    if (RoundaboutDesign.IsRing(street.Was))
                    {
                        // A ring is turned round, not laid out the other way: its stops stay at its outer kerb, no longer as drawn.
                        foreach (Entity e in street.Drawn) ForgetStreetStop(em, e);
                        continue;
                    }

                    CrossSection becomes = SegmentCrossSection.Read(em, street.Segment);
                    foreach (Entity e in street.Drawn)
                    {
                        if (em.Exists(e) && TurnDrawn(em, e, street, becomes, now)) moved++;
                    }

                    if (street.Old == null) continue;
                    foreach ((Entity e, bool trams) in street.Old)
                    {
                        if (!em.Exists(e) || (trams ? now.Tram == street.Sides.Tram : now.Road == street.Sides.Road)) continue;
                        Across(em, e, street.Segment, 0f);
                        moved++;
                    }
                }

                if (m_Streets.Count > 0) Bump(em);
                return moved;
            }

            /// <summary>A drawn stop's lane, parking lane and place in the street as it is laid out now; one without a place there any more is a plain stop again.</summary>
            static bool TurnDrawn(EntityManager em, Entity e, in Street street, CrossSection becomes, TrafficSides now)
            {
                StreetStop s = em.GetComponentData<StreetStop>(e);
                StreetStopFit fit = FitOf(em, e);
                bool stands = StreetStopPlan.Turned(street.Was, street.Sides, becomes, now, ref fit, out bool moves);
                float beside = moves ? -s.Across : s.Across;
                if (moves) Across(em, e, street.Segment, stands && s.Layout != StreetStopLayout.Kerbside ? fit.Across - beside : 0f);
                if (!stands)
                {
                    ForgetStreetStop(em, e);
                    return moves;
                }

                s.Side = (sbyte)fit.Side;
                s.Strip = (short)fit.Strip;
                s.Across = fit.Across;
                s.PlatformWidth = fit.PlatformWidth;
                s.Runs = (sbyte)StreetStopPlan.RunsOf(becomes, fit.Strip, now.Road, now.Tram);
                em.SetComponentData(e, s);
                if (em.HasComponent<KerbsideStop>(e))
                {
                    KerbsideStop kerb = em.GetComponentData<KerbsideStop>(e);
                    kerb.ParkingStrip = (short)fit.ParkingStrip;
                    kerb.RaisedRoadWidth = fit.RaisedRoadWidth;
                    em.SetComponentData(e, kerb);
                }

                return moves;
            }

            /// <summary>Puts a stop at its place mirrored across its street, <paramref name="shift"/> metres further right, facing the street as it did.</summary>
            static void Across(EntityManager em, Entity stop, Entity segment, float shift)
            {
                RoadSegment road = em.GetComponentData<RoadSegment>(segment);
                TransportFacility f = em.GetComponentData<TransportFacility>(stop);
                float t = road.Curve.ClosestT(f.Position);
                float2 dir = math.normalizesafe(road.Curve.Direction(t).xz, new float2(1f, 0f)), right = new float2(dir.y, -dir.x);
                float3 on = SurfaceOf(em, segment, road.Vertical, road.Curve.Position(t));
                float across = math.dot(f.Position.xz - on.xz, right);
                f.Position = StopPoint(on, on.xz + right * (shift - across));
                var faces = new float2(math.sin(f.Yaw), math.cos(f.Yaw));
                faces -= 2f * math.dot(faces, right) * right;
                f.Yaw = math.atan2(faces.x, faces.y);
                em.SetComponentData(stop, f);
            }
        }
    }
}
