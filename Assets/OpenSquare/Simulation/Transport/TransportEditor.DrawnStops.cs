using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Undo;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// A street stop drawn along a lane (#1401): on a bus stop's <see cref="TransportFacility"/> (which lines, fleets, bays,
    /// the way back and the kerbside holds keep using), what the street stop tool drew — the road segment, the stretch along
    /// it (metres from its start, as <see cref="ArcLength"/> measures), the lane vehicles stand in and the side they board
    /// on, the layout (<see cref="StreetStopLayout"/>), who calls (<see cref="StreetStopServes"/>), its berths (C8), the
    /// waiting room's width and what was paid. A bus stop without it is an old street stop, worked out from where it stands
    /// as before and not step-free (#1404, C11) until it is drawn again. Saved by <see cref="StreetStopSaveSection"/>.
    /// </summary>
    public struct StreetStop : IComponentData
    {
        public Entity Segment;

        /// <summary>The stretch along <see cref="Segment"/>, metres from its start (From &lt; To).</summary>
        public float From, To;

        /// <summary>The strip of the segment's cross-section vehicles stand in (the bus lane, or the tram track).</summary>
        public short Strip;

        /// <summary>Which side of <see cref="Strip"/> they board on: +1 right, −1 left, looking from the segment's start.</summary>
        public sbyte Side;

        /// <summary>The way vehicles run along the stop: +1 with the segment, −1 against it, 0 both ways.</summary>
        public sbyte Runs;

        public StreetStopLayout Layout;
        public StreetStopServes Serves;
        public StreetStopFlags Flags;

        /// <summary>Vehicles that stand at once, front to back from <see cref="Front"/> (C8); further ones queue.</summary>
        public byte Berths;

        /// <summary>Where the boarding stands across the street, metres right of the centre line (the kerb, or the cape, island or median's middle).</summary>
        public float Across;

        /// <summary>The waiting room's width: the pavement, or the cape, island or median, m.</summary>
        public float PlatformWidth;

        /// <summary>The longest vehicle its berths were counted for, m.</summary>
        public float VehicleMetres;

        /// <summary>The kerb or platform's height, mm (0: the kind's; the kerbside lane, T3, raises it).</summary>
        public ushort HeightMm;

        /// <summary>What the city paid for the drawing, cents (0 in the editor).</summary>
        public long PaidCents;

        /// <summary>The calendar millisecond it was drawn (<see cref="BuildRecords.Unknown"/>: not known), for undo.</summary>
        public long DrawnMs;

        public readonly float Length => To - From;
        public readonly float Middle => (From + To) * 0.5f;

        /// <summary>Where the first vehicle's front stands: the end vehicles run towards (the middle when they run both ways).</summary>
        public readonly float Front => Runs > 0 ? To : Runs < 0 ? From : Middle;

        public readonly bool StepFree => (Flags & StreetStopFlags.StepFreeBoarding) != 0;

        /// <summary>Ticket validators stand on it (#1557).</summary>
        public readonly bool HasValidators => (Flags & StreetStopFlags.Validators) != 0;
        public readonly PlatformKind Kind => StreetStopLayouts.KindOf(Serves);

        /// <summary>How it boards a rider who needs step-free access (#1404); at a tram island or cape buses call at, a bus by a bus's rules (#1558).</summary>
        public readonly StreetBoarding Boarding => new StreetBoarding(true, StepFree, Kind, HeightMm, StreetStopBuses.Both(Serves));
    }

    public static partial class TransportEditor
    {
        /// <summary>How near across the street an old stop must stand to be the one a drawn stop redraws, m.</summary>
        public const float StreetStopReachAcross = 4f;

        /// <summary>Whether <paramref name="stop"/> is a drawn street stop on a road that is still there.</summary>
        public static bool IsDrawnStreetStop(EntityManager em, Entity stop) =>
            stop != Entity.Null && em.Exists(stop) && em.HasComponent<StreetStop>(stop) &&
            em.GetComponentData<StreetStop>(stop).Segment is Entity s && s != Entity.Null && em.Exists(s) && em.HasComponent<RoadSegment>(s);

        /// <summary>
        /// The street a stop is drawn on, as <see cref="StreetStopPlan.Check"/> reads it: its cross-section, the region's
        /// traffic sides, its length and junction clears (each end's trim), and its grade over <paramref name="from"/>–<paramref name="to"/>.
        /// Null when the segment is gone.
        /// </summary>
        public static StreetStopSite StreetStopSiteOf(EntityManager em, Entity segment, float from = 0f, float to = 0f)
        {
            if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return null;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            var arc = new ArcLength(s.Curve);
            TrafficSides sides = GameSetup.Current.TrafficSides;
            float grade = 0f;
            float lo = math.clamp(math.min(from, to), 0f, arc.Length), hi = math.clamp(math.max(from, to), 0f, arc.Length);
            if (hi - lo >= 1f)
            {
                float3 a = SurfaceOf(em, segment, s.Vertical, s.Curve.Position(arc.TAt(lo)));
                float3 b = SurfaceOf(em, segment, s.Vertical, s.Curve.Position(arc.TAt(hi)));
                float run = math.distance(a.xz, b.xz);
                if (run >= 1f) grade = math.abs(b.y - a.y) / run;
            }

            return new StreetStopSite
            {
                Section = SegmentCrossSection.Read(em, segment),
                Road = sides.Road,
                Tram = sides.Tram,
                Length = arc.Length,
                StartClear = s.StartTrim,
                EndClear = s.EndTrim,
                Grade = grade,
                // A stop keeps off a junction's stop line (#1403, C7).
                StartJunction = IsJunctionNode(em, s.Start),
                EndJunction = IsJunctionNode(em, s.End),
            };
        }

        /// <summary>
        /// The road a street stop is drawn on for a pointer at <paramref name="p"/> (the nearest a bus or tram stop goes
        /// beside, <see cref="FindStopRoad"/>), with the pointer's place along it (metres from its start) and across it (m
        /// right of its centre line). Null when no road is near.
        /// </summary>
        public static Entity StreetStopRoadAt(EntityManager em, float3 p, bool tramTrack, out float along, out float across)
        {
            along = across = 0f;
            Entity segment = FindStopRoad(em, p, StopSnapRadius, out float t, tramTrack);
            if (segment == Entity.Null) return Entity.Null;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            along = new ArcLength(s.Curve).DistanceAt(t);
            float2 dir = math.normalizesafe(s.Curve.Direction(t).xz, new float2(1f, 0f));
            across = math.dot(p.xz - s.Curve.Position(t).xz, new float2(dir.y, -dir.x));
            return segment;
        }

        /// <summary>
        /// The plan of a street stop drawn on <paramref name="segment"/> (<see cref="StreetStopPlan.Check"/>), refused also
        /// where another drawn stop is in its way (<see cref="StreetStopPlan.Overlaps"/>, <see cref="StreetStopOverlaps"/>:
        /// its platform, ramps included, or its vehicles); on a median a bus stop uses from its other side it is judged as
        /// one used from both (C10). An old street stop
        /// (#1404) standing in the stretch on that side is drawn again (<paramref name="redraws"/>, C11): its lines keep it.
        /// The longest vehicle is the longest of the lines calling at that old stop, else the request's (or the kind's default).
        /// An old stop trams call at is refused as a stop for buses alone (<see cref="TramsCallHere"/>); one buses call at,
        /// drawn for trams alone, only warns (both at one kerb cannot be drawn yet, #1565). A preview gives the
        /// <paramref name="callers"/> it keeps between frames; a command gives none.
        /// </summary>
        public static StreetStopPlan PlanStreetStop(EntityManager em, Entity segment, StreetStopRequest request, out Entity redraws, StopCallers callers = null)
        {
            redraws = Entity.Null;
            StreetStopPlan plan = PlanWithIsland(em, segment, request); // #1402: an island's crossing and ramps
            if (!plan.Allowed) return plan;
            StreetStopPose(em, segment, plan, out float3 _, out float _, out float poleAcross);
            redraws = OldStopIn(em, segment, plan.From, plan.To, poleAcross);
            List<(Entity entity, BusLine line)> calling = callers != null ? callers.At(em, redraws) : LinesCallingAt(em, redraws); // none for a new stop
            if (calling.Count > 0 && request.LongestVehicle <= 0f && LongestVehicleAt(em, calling) is float longest && longest > 0f)
            {
                request.LongestVehicle = longest;
                request.VehicleFloorsMm ??= VehicleFloorsAt(em, calling); // its raised kerb nearest their floors (#1403)
                plan = PlanWithIsland(em, segment, request);
                if (!plan.Allowed) return plan;
            }

            StreetStopMeeting meeting = StreetStopMeetingOf(em, segment, plan);
            if (meeting == StreetStopMeeting.OtherSide && !request.OtherSideUsed)
            {
                request.OtherSideUsed = true;
                plan = PlanWithIsland(em, segment, request);
                if (!plan.Allowed) return plan;
            }

            if ((plan.Serves & StreetStopServes.Trams) == 0 && LinesCallAt(calling, trams: true)) plan.Refuse(TramsCallHere);
            if ((plan.Serves & StreetStopServes.Buses) == 0 && LinesCallAt(calling, trams: false))
            {
                plan.Judgements.Add(new Judgement(LimitVerdict.Warn, BusesCallHereToo, 0f, 0f));
            }

            if (meeting == StreetStopMeeting.Clash) plan.Refuse(StreetStopPlan.Overlaps);
            JudgeCallers(em, calling, plan); // whether the lines it keeps board there step-free, for the card
            return plan;
        }

        /// <summary>
        /// Where a drawn stop's facility stands and faces: a bus stop's pole at its front (#1401: the first bus's front
        /// stands there, the berths behind it), a tram stop's in its middle (trams stand centred on it, #1322). At the kerb
        /// it stands where the stop tool puts one (<see cref="SnapStop(EntityManager, float3, out float3, out float, bool)"/>),
        /// facing the road; on a cape, island or median, on it, facing the track or lane. <paramref name="across"/> is its
        /// place across the street.
        /// </summary>
        public static void StreetStopPose(EntityManager em, Entity segment, StreetStopPlan plan, out float3 position, out float yaw, out float across)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            var arc = new ArcLength(s.Curve);
            float along = (plan.Serves & StreetStopServes.Trams) != 0 ? (plan.From + plan.To) * 0.5f : plan.Front; // buses at a tram stop stand from its far end too (#1558)
            float t = arc.TAt(along);
            float3 at = SurfaceOf(em, segment, s.Vertical, s.Curve.Position(t));
            float2 dir = math.normalizesafe(s.Curve.Direction(t).xz, new float2(1f, 0f));
            float2 right = new float2(dir.y, -dir.x);
            float2 facing;
            if (plan.Layout == StreetStopLayout.Kerbside)
            {
                across = plan.Side * (SegmentCrossSection.HalfWidth(em, segment) + StopSetback);
                facing = -right * plan.Side;
            }
            else
            {
                across = plan.Across;
                // A tram stop faces its track (#1262); a bus median faces the lane beside it.
                facing = plan.Tram != null ? right * plan.Tram.Facing : -right * plan.Side;
            }

            position = StopPoint(at, at.xz + right * across);
            yaw = math.atan2(facing.x, facing.y);
        }

        /// <summary>
        /// Builds a planned street stop: a new bus stop (with a shelter when asked), or the old one it
        /// <paramref name="redraws"/> moved to its place and given the drawing (its lines keep calling); a pole or a shelter
        /// becomes what was asked and paid for, any other type of stop on the street stays. The caller has
        /// checked and priced it; <paramref name="paidCents"/> is what the city paid. Returns the stop.
        /// </summary>
        public static Entity BuildStreetStop(EntityManager em, Entity segment, StreetStopPlan plan, bool shelter, Entity redraws, long paidCents)
        {
            StreetStopPose(em, segment, plan, out float3 position, out float yaw, out float _);
            Entity e = redraws;
            if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<TransportFacility>(e))
            {
                TransportFacilityType type = TransportCatalog.Type(shelter ? "bus.shelter" : "bus.stop");
                e = em.CreateEntity(typeof(TransportFacility));
                PersistentIds.Assign(em, e);
                em.SetComponentData(e, new TransportFacility
                {
                    Type = new FixedString64Bytes(type != null ? type.Id : "bus.stop"),
                    Position = position,
                    Yaw = yaw,
                    CostCents = paidCents,
                });
            }
            else
            {
                TransportFacility f = em.GetComponentData<TransportFacility>(e);
                f.Position = position;
                f.Yaw = yaw;
                f.CostCents += paidCents;
                string wanted = shelter ? "bus.shelter" : "bus.stop", had = f.Type.ToString();
                if (had != wanted && (had == "bus.stop" || had == "bus.shelter") && TransportCatalog.Type(wanted) != null) f.Type = new FixedString64Bytes(wanted);
                em.SetComponentData(e, f);
            }

            var stop = new StreetStop
            {
                Segment = segment,
                From = plan.From,
                To = plan.To,
                Strip = (short)math.clamp(plan.Strip, -1, short.MaxValue),
                Side = (sbyte)(plan.Side >= 0 ? 1 : -1),
                Runs = (sbyte)math.clamp(plan.Runs, -1, 1),
                Layout = plan.Layout,
                Serves = plan.Serves,
                Flags = (shelter ? StreetStopFlags.Shelter : StreetStopFlags.None) | (plan.Validators ? StreetStopFlags.Validators : StreetStopFlags.None),
                Berths = (byte)math.clamp(plan.Berths, 1, byte.MaxValue),
                Across = plan.Across,
                PlatformWidth = plan.PlatformWidth,
                VehicleMetres = plan.VehicleMetres,
                PaidCents = paidCents,
                DrawnMs = CalendarMsNow(em),
            };
            ApplyKerbside(em, e, plan, ref stop); // step-free boarding, the stop signal, ramps, the parking lane taken (#1403)
            if (em.HasComponent<StreetStop>(e)) em.SetComponentData(e, stop);
            else em.AddComponentData(e, stop);
            Bump(em);
            return e;
        }

        /// <summary>Takes the drawing off a stop (undo of a redraw, its road <paramref name="leaving"/>): it is an old street stop again, where it stands, and its new crossing goes (<see cref="UndoIslandAccess"/>).</summary>
        public static void ForgetStreetStop(EntityManager em, Entity stop, Entity leaving = default)
        {
            if (stop == Entity.Null || !em.Exists(stop) || !em.HasComponent<StreetStop>(stop)) return;
            UndoIslandAccess(em, stop, leaving); // #1402
            em.RemoveComponent<StreetStop>(stop);
            if (em.HasComponent<KerbsideStop>(stop)) em.RemoveComponent<KerbsideStop>(stop); // #1403
            if (em.HasComponent<StreetStopValidators>(stop)) em.RemoveComponent<StreetStopValidators>(stop); // #1557
            Bump(em);
        }

        /// <summary>
        /// How a bus stop boards a rider who needs step-free access (#1404): a drawn one by its drawing, an old one on the
        /// street not step-free (C11). Null for one whose bays are off the street or that boards level by its type (a
        /// lay-by, an interchange, a busway station): those stay as they were.
        /// </summary>
        public static StreetBoarding? StreetBoardingOf(EntityManager em, Entity stop, TransportFacilityType type)
        {
            if (type == null || type.Kind != TransportFacilityKind.BusStop) return null;
            if (IsDrawnStreetStop(em, stop)) return em.GetComponentData<StreetStop>(stop).Boarding;
            if (type.OffStreet || type.LevelBoarding) return null;
            return StreetBoarding.Old;
        }

        /// <summary>The drawn stops on <paramref name="segment"/>, in persistent-id order.</summary>
        public static List<Entity> StreetStopsOn(EntityManager em, Entity segment)
        {
            var list = new List<Entity>();
            if (segment == Entity.Null) return list;
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<StreetStop>(), ComponentType.ReadOnly<TransportFacility>());
            using NativeArray<Entity> stops = query.ToEntityArray(Allocator.Temp);
            foreach (Entity e in stops)
            {
                if (em.GetComponentData<StreetStop>(e).Segment == segment) list.Add(e);
            }

            list.Sort((a, b) => PersistentIds.Of(em, a).CompareTo(PersistentIds.Of(em, b)));
            return list;
        }

        /// <summary>
        /// The old street stop (#1404: a bus stop on the street without a drawing) standing on <paramref name="segment"/>
        /// within <paramref name="from"/>–<paramref name="to"/> (a metre's slack) and <see cref="StreetStopReachAcross"/> of
        /// <paramref name="across"/>, the first in persistent-id order; Null for none. Lay-bys and interchanges are not.
        /// </summary>
        public static Entity OldStopIn(EntityManager em, Entity segment, float from, float to, float across)
        {
            if (segment == Entity.Null || !em.Exists(segment)) return Entity.Null;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            var arc = new ArcLength(s.Curve);
            foreach ((Entity e, TransportFacility f) in Facilities(em))
            {
                TransportFacilityType type = TransportCatalog.Type(f.Type.ToString());
                if (type == null || type.Kind != TransportFacilityKind.BusStop || type.OffStreet || em.HasComponent<StreetStop>(e)) continue;
                float t = s.Curve.ClosestT(f.Position);
                float along = arc.DistanceAt(t);
                float2 dir = math.normalizesafe(s.Curve.Direction(t).xz, new float2(1f, 0f));
                float at = math.dot(f.Position.xz - s.Curve.Position(t).xz, new float2(dir.y, -dir.x));
                if (along < from - 1f || along > to + 1f || math.abs(at - across) > StreetStopReachAcross) continue;
                // Only a stop beside the stretch is asked which road it belongs to (that asks every road).
                if (StopRoadOf(em, e, out _) == segment) return e;
            }

            return Entity.Null;
        }

        /// <summary>The longest vehicle of the lines <paramref name="calling"/> at a stop (<see cref="LinesCallingAt"/>; their own type and the others they run), m; 0 for none.</summary>
        static float LongestVehicleAt(EntityManager em, List<(Entity entity, BusLine line)> calling)
        {
            float longest = 0f;
            foreach ((Entity e, BusLine line) in calling)
            {
                longest = math.max(longest, TransitVehicleCatalog.Type(line.VehicleTypeId)?.LengthMetres ?? 0f);
                if (!em.HasBuffer<BusLineVehicleMix>(e)) continue;
                foreach (BusLineVehicleMix other in em.GetBuffer<BusLineVehicleMix>(e, true))
                {
                    longest = math.max(longest, TransitVehicleCatalog.Type(other.VehicleType.ToString())?.LengthMetres ?? 0f);
                }
            }

            return longest;
        }

        /// <summary>The game calendar's millisecond now (<see cref="BuildRecords.Unknown"/> without a clock).</summary>
        static long CalendarMsNow(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.CalculateEntityCount() == 1 ? q.GetSingleton<SimClock>().CalendarMs : BuildRecords.Unknown;
        }

        // ---- road edits (#1401): the drawing follows its road as drawn platforms do (#1388) ---------------------------

        /// <summary>A drawn stop taken off a segment being split, with its stretch on it.</summary>
        public struct TakenStreetStop
        {
            public Entity Stop;
            public float From, To;
        }

        /// <summary>Takes the drawn stops off a segment about to be split (<see cref="CarryOverStreetStops"/> puts them on its pieces).</summary>
        public static List<TakenStreetStop> TakeStreetStops(EntityManager em, Entity segment)
        {
            var taken = new List<TakenStreetStop>();
            foreach (Entity e in StreetStopsOn(em, segment))
            {
                StreetStop s = em.GetComponentData<StreetStop>(e);
                taken.Add(new TakenStreetStop { Stop = e, From = s.From, To = s.To });
                s.Segment = Entity.Null;
                em.SetComponentData(e, s);
            }

            return taken;
        }

        /// <summary>
        /// Puts taken drawn stops on the pieces of a segment split <paramref name="at"/> metres from its start
        /// (<see cref="PlatformSpans.Split"/>): a stop the cut ran through keeps its longer part. Its berths are not counted again.
        /// </summary>
        public static void CarryOverStreetStops(EntityManager em, List<TakenStreetStop> taken, float at, float oldLength, Entity left, float leftLength, Entity right, float rightLength)
        {
            if (taken == null) return;
            foreach (TakenStreetStop t in taken)
            {
                if (!em.Exists(t.Stop) || !em.HasComponent<StreetStop>(t.Stop)) continue;
                SplitSpan span = PlatformSpans.Split(t.From, t.To, at, oldLength, leftLength, rightLength);
                StreetStop s = em.GetComponentData<StreetStop>(t.Stop);
                s.Segment = span.OnLeft ? left : right;
                s.From = span.From;
                s.To = span.To;
                em.SetComponentData(t.Stop, s);
            }

            if (taken.Count > 0) Bump(em);
        }

        /// <summary>A segment is removed: the drawn stops on it lose their drawing and stay as old street stops (#1404) where they stand.</summary>
        public static void StreetStopsGone(EntityManager em, Entity segment)
        {
            if (segment == Entity.Null) return;
            foreach (Entity e in StreetStopsOn(em, segment)) ForgetStreetStop(em, e, segment);
        }
    }
}
