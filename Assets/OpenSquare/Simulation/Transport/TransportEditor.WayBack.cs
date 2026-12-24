using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Saving;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The stops a line calls at on its way back (#1321). The player names one stop of a pair; the one across the
    /// street is found (<see cref="OppositeStops"/>) whenever the lines are built, so a stop built there later is
    /// used, and one pulled down is done without. An imported line may carry its own stops for the way back instead
    /// (<see cref="SetLineReturnStops"/>).
    /// </summary>
    public static partial class TransportEditor
    {
        /// <summary>The stops in the street and the streets they face, looked up once while the lines are built.</summary>
        internal sealed class StreetStops
        {
            readonly EntityManager m_Em;
            readonly List<(Entity stop, TransportFacility at, TransportFacilityType type, long key)> m_Stops = new List<(Entity, TransportFacility, TransportFacilityType, long)>();
            readonly Dictionary<Entity, Street> m_Streets = new Dictionary<Entity, Street>();
            NativeArrays m_Roads;

            /// <summary>The road a stop faces: how wide, and what calls there. Central platforms serve both ways by themselves.</summary>
            struct Street
            {
                public float HalfWidth;
                public bool Track, Buses, Central;
            }

            sealed class NativeArrays
            {
                public Entity[] Entities;
                public RoadSegment[] Segments;
                public float4[] Bounds;
            }

            public StreetStops(EntityManager em, Dictionary<Entity, long> keys)
            {
                m_Em = em;
                foreach ((Entity e, TransportFacility f) in Facilities(em))
                {
                    TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                    if (type != null && type.Kind == TransportFacilityKind.BusStop && !type.OffStreet && keys.TryGetValue(e, out long key)) m_Stops.Add((e, f, type, key));
                }
            }

            Street StreetOf(Entity stop, TransportFacility f, TransportFacilityType type)
            {
                if (m_Streets.TryGetValue(stop, out Street street)) return street;
                Entity segment = NearestRoad(f);
                if (segment != Entity.Null)
                {
                    CrossSection section = SegmentCrossSection.Read(m_Em, segment);
                    street.HalfWidth = section.HalfWidth;
                    street.Track = HasTramTrack(m_Em, segment) && !OnBusMedian(m_Em, stop); // a stop drawn for buses on a median is no tram stop
                    TramStopForm form = TramStopForm.Pavement;
                    if (street.Track)
                    {
                        RoadSegment s = m_Em.GetComponentData<RoadSegment>(segment);
                        float t = s.Curve.ClosestT(f.Position);
                        float2 along = math.normalizesafe(s.Curve.Direction(t).xz, new float2(1f, 0f));
                        float across = math.dot(f.Position.xz - s.Curve.Position(t).xz, new float2(along.y, -along.x));
                        if (LayoutAcross(m_Em, segment, across, out TramStopLayout layout)) form = layout.Form;
                    }

                    if (!TramsMayCall(m_Em, stop)) street.Track = false; // drawn for buses alone (#1401): no tram's way back
                    street.Central = form == TramStopForm.CentralPlatform;
                    street.Buses = TramStops.BusesCall(form) || BusesCallAtTramStop(m_Em, stop); // a tram island or cape buses call at too (#1558)
                }

                return m_Streets[stop] = street;
            }

            /// <summary>The road in front of a stop, as <see cref="StopRoadOf(EntityManager, TransportFacilityType, float3, float, out float)"/> finds it; only roads near it are asked, from one list for all.</summary>
            Entity NearestRoad(TransportFacility f)
            {
                if (m_Roads == null)
                {
                    using EntityQuery query = m_Em.CreateEntityQuery(typeof(RoadSegment));
                    using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
                    using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
                    m_Roads = new NativeArrays { Entities = entities.ToArray(), Segments = segments.ToArray(), Bounds = new float4[segments.Length] };
                    for (int i = 0; i < segments.Length; i++) m_Roads.Bounds[i] = segments[i].Curve.BoundsXZ();
                }

                var forward = new float2(math.sin(f.Yaw), math.cos(f.Yaw));
                float2 kerb = f.Position.xz + forward * StopSetback;
                return PickStopRoad(m_Em, m_Roads.Entities, m_Roads.Segments, m_Roads.Bounds, new float3(kerb.x, f.Position.y, kerb.y), StopSnapRadius, out _,
                    standing: new StandingStop { Position = f.Position, Forward = forward, Reach = StopSetback });
            }

            static FacingStop Facing(EntityManager em, Entity stop, long key, TransportFacility f, float halfWidth)
            {
                var facing = new FacingStop
                {
                    Key = key, X = f.Position.x, Y = f.Position.y, Z = f.Position.z,
                    FacingX = math.sin(f.Yaw), FacingZ = math.cos(f.Yaw), StreetHalfWidth = halfWidth,
                };
                if (!OnBusMedian(em, stop)) return facing;
                float2 runs = MedianWay(em, stop);
                facing.Median = true; // the other way's stands behind it (#1579)
                facing.MedianHalfWidth = em.GetComponentData<StreetStop>(stop).PlatformWidth * 0.5f;
                facing.RunsX = runs.x;
                facing.RunsZ = runs.y;
                return facing;
            }

            /// <summary>
            /// The stop across the street from each of a line's, or Null: one its vehicles call at, beside
            /// <paramref name="tram"/> track for a tram line. None for a central platform (it serves both ways
            /// by itself) nor for stops off the street.
            /// </summary>
            public Entity[] Across(IReadOnlyList<Entity> stops, bool tram)
            {
                var found = new Entity[stops.Count];
                float reach = TransitRules.Current.WayBackStopMetres;
                if (reach <= 0f) return found;
                var own = new List<FacingStop>();
                var places = new List<int>();
                var others = new List<FacingStop>();
                var entities = new List<Entity>();
                var listed = new HashSet<Entity>(stops);
                for (int i = 0; i < stops.Count; i++)
                {
                    int at = m_Stops.FindIndex(s => s.stop == stops[i]);
                    if (at < 0) continue;
                    (Entity stop, TransportFacility f, TransportFacilityType type, long key) = m_Stops[at];
                    Street street = StreetOf(stop, f, type);
                    if (street.HalfWidth <= 0f || street.Central) continue;
                    FacingStop here = Facing(m_Em, stop, key, f, street.HalfWidth);
                    own.Add(here);
                    places.Add(i);
                    foreach ((Entity other, TransportFacility g, TransportFacilityType otherType, long otherKey) in m_Stops)
                    {
                        // Near enough and facing back, whatever its street's width; only then its street is looked up.
                        if (listed.Contains(other) || !OppositeStops.AreOpposite(here, Facing(m_Em, other, otherKey, g, MaxHalfWidth), reach, out _)) continue;
                        Street there = StreetOf(other, g, otherType);
                        if (there.HalfWidth <= 0f || there.Central || (tram ? !there.Track : !there.Buses)) continue;
                        if (entities.Contains(other)) continue;
                        others.Add(Facing(m_Em, other, otherKey, g, there.HalfWidth));
                        entities.Add(other);
                    }
                }

                int[] pairs = OppositeStops.Pair(own, others, reach);
                for (int i = 0; i < pairs.Length; i++)
                {
                    if (pairs[i] >= 0) found[places[i]] = entities[pairs[i]];
                }

                return found;
            }

            /// <summary>Whether <paramref name="other"/> stands so that <see cref="Across"/> could find it for <paramref name="stop"/>, by the two stops alone: false rules it out without asking any street.</summary>
            public static bool MayFace(EntityManager em, Entity stop, Entity other)
            {
                float reach = TransitRules.Current.WayBackStopMetres;
                return reach > 0f && stop != other && OppositeStops.AreOpposite(Facing(em, stop, 0, em.GetComponentData<TransportFacility>(stop), MaxHalfWidth),
                    Facing(em, other, 1, em.GetComponentData<TransportFacility>(other), MaxHalfWidth), reach, out _);
            }

            /// <summary>Wider than half any street, for the first look at which stops are near.</summary>
            const float MaxHalfWidth = 40f;
        }

        /// <summary>
        /// Gives a line its own stops for the way back (#1321), in the order it calls at them from its far end to its
        /// first stop, each found within <paramref name="radius"/> of its point: for an imported line, whose route each
        /// way is known. The far end's and the first stop's may be the same as on the way out, or their own. The line
        /// becomes one there and back. Null (no points) takes them away again: the stops across the street are then found
        /// as for any line. Returns null, or why not; while its vehicles cannot run it so, the line finds its own.
        /// </summary>
        public static string SetLineReturnStops(EntityManager em, int number, IReadOnlyList<float3> stopPoints, float radius)
        {
            Entity e = FindLine(em, number);
            if (e == Entity.Null)
            {
                return Translations.Mark("There is no such line.");
            }

            if (stopPoints == null || stopPoints.Count == 0)
            {
                if (em.HasBuffer<BusLineReturnStop>(e)) em.RemoveComponent<BusLineReturnStop>(e);
                Bump(em);
                return null;
            }

            BusLine line = em.GetComponentData<BusLine>(e);
            TransitSystem system = TransitSystems.Of(line.Mode);
            if (TrainRoutes.KindOf(line.Mode) != null || system.CoachStops || line.LeavesMap)
            {
                return Translations.Mark("Only bus and tram lines in town have their own stops for the way back.");
            }

            var stops = new List<Entity>();
            foreach (float3 p in stopPoints)
            {
                Entity stop = FindFacility(em, p, radius, (f, t) => t.Kind == TransportFacilityKind.BusStop && (system.StreetTrack ? BesideTramTrack(em, f) && TramsMayCall(em, f) : BusesCallAt(em, f)));
                if (stop == Entity.Null)
                {
                    return Translations.Mark("Every point of a line must be a bus stop.");
                }

                if (stops.Count == 0 || stops[stops.Count - 1] != stop) stops.Add(stop);
            }

            if (stops.Count < 2)
            {
                return Translations.Mark("A line needs at least two stops.");
            }

            DynamicBuffer<BusLineReturnStop> buffer = em.HasBuffer<BusLineReturnStop>(e) ? em.GetBuffer<BusLineReturnStop>(e) : em.AddBuffer<BusLineReturnStop>(e);
            buffer.Clear();
            foreach (Entity stop in stops) buffer.Add(new BusLineReturnStop { Stop = stop });
            line.Shape = (byte)LineShape.TwoWay;
            em.SetComponentData(e, line);
            Bump(em);
            return null;
        }

        /// <summary>Takes a stop pulled down out of a line's own way back; with fewer than two left the line finds its way back again.</summary>
        static void DropReturnStop(EntityManager em, Entity line, Entity stop)
        {
            if (!em.HasBuffer<BusLineReturnStop>(line)) return;
            DynamicBuffer<BusLineReturnStop> stops = em.GetBuffer<BusLineReturnStop>(line);
            for (int i = stops.Length - 1; i >= 0; i--)
            {
                if (stops[i].Stop == stop) stops.RemoveAt(i);
            }

            if (stops.Length < 2) em.RemoveComponent<BusLineReturnStop>(line);
        }

        /// <summary>Whether a line calls at a stop, either way (#1321): one it was given, or one it found for the way back.</summary>
        public static bool CallsAt(EntityManager em, Entity lineEntity, in BusLine line, Entity stop)
        {
            if (em.HasBuffer<BusLineStop>(lineEntity))
            {
                foreach (BusLineStop s in em.GetBuffer<BusLineStop>(lineEntity, true))
                {
                    if (s.Stop == stop) return true;
                }
            }

            BusService.Line running = em.World?.GetExistingSystemManaged<TransportSystem>()?.Buses.LineByNumber(line.Number);
            return running != null && running.CallsAt((long)PersistentIds.Of(em, stop));
        }

        /// <summary>Whether a line's vehicles call at the stop on their own side of the street (#1321): bus and tram lines in town.</summary>
        static bool ChoosesSides(in BusLine line) =>
            TrainRoutes.KindOf(line.Mode) == null && !TransitSystems.Of(line.Mode).CoachStops && !line.LeavesMap;

        /// <summary>Gives a line's input the stops each way (#1321): those across the street, or its own way back.</summary>
        internal static void AddWayBack(EntityManager em, Entity lineEntity, in BusLine line, BusLineInput input, IReadOnlyList<Entity> stops, Dictionary<Entity, long> keys, StreetStops street, ICollection<Entity> used)
        {
            TransitSystem system = TransitSystems.Of(line.Mode);
            input.ChoosesSides = ChoosesSides(line);
            if (!input.ChoosesSides) return;
            foreach (Entity stop in stops)
            {
                if (!em.HasComponent<TransportFacility>(stop))
                {
                    // A drawn station (#1516): vehicles stand at the platform of each way there (LineCall), and no stop across the street is looked for.
                    input.EitherSide.Add(keys[stop]);
                    continue;
                }

                TransportFacilityType type = TransportCatalog.Type(em.GetComponentData<TransportFacility>(stop).Type.ToString());
                if (type != null && (type.OffStreet || type.Kind != TransportFacilityKind.BusStop)) input.EitherSide.Add(keys[stop]);
            }

            if (input.Shape != LineShape.TwoWay) return;
            (long key, float2 at) Take(Entity stop)
            {
                TransportFacility f = em.GetComponentData<TransportFacility>(stop);
                input.Levels[keys[stop]] = (f.Position.y, StopOffGround(f.Position));
                if (TransportCatalog.Type(f.Type.ToString())?.OffStreet == true) input.EitherSide.Add(keys[stop]);
                used?.Add(stop);
                return (keys[stop], f.Position.xz);
            }

            foreach (Entity other in street.Across(stops, system.StreetTrack))
            {
                input.Across.Add(other != Entity.Null ? Take(other) : ((long, float2)?)null);
            }

            if (!em.HasBuffer<BusLineReturnStop>(lineEntity)) return;
            foreach (BusLineReturnStop s in em.GetBuffer<BusLineReturnStop>(lineEntity, true).ToNativeArray(Allocator.Temp))
            {
                if (em.Exists(s.Stop) && em.HasComponent<TransportFacility>(s.Stop) && keys.ContainsKey(s.Stop)) input.Return.Add(Take(s.Stop));
            }
        }
    }
}
