using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    public static partial class TransportEditor
    {
        /// <summary>
        /// Puts drawn stops taken off <paramref name="old"/> (<see cref="TakeStreetStops"/>), a segment laid again, onto what
        /// was laid in its place (#1553): several pieces joined into one, or one moved to a new line. Each goes to the piece
        /// nearest its own strip, its stretch seen on it (<see cref="PlatformSpans.Onto"/>); where that piece runs the other
        /// way its side, strip and running direction turn with it. The pole keeps its place beside the lane when the line
        /// moved. A stop with no piece left is an old street stop where it stands (as when its road goes).
        /// </summary>
        public static void CarryOverStreetStops(EntityManager em, List<TakenStreetStop> taken, in Bezier3 old, CrossSection oldSection, IReadOnlyList<Entity> laid)
        {
            if (taken == null || taken.Count == 0) return;
            var arc = new ArcLength(old);
            foreach (TakenStreetStop t in taken)
            {
                if (!em.Exists(t.Stop) || !em.HasComponent<StreetStop>(t.Stop)) continue;
                StreetStop s = em.GetComponentData<StreetStop>(t.Stop);
                float middle = arc.TAt((t.From + t.To) * 0.5f);
                float strip = oldSection != null && s.Strip >= 0 && s.Strip < oldSection.Lanes.Count ? oldSection.LaneOffset(s.Strip) : 0f;
                Entity on = Stations.StationEditor.NearestOf(em, laid, old.Position(middle) + old.Right(middle) * strip);
                if (on == Entity.Null)
                {
                    ForgetStreetStop(em, t.Stop);
                    continue;
                }

                RoadSegment road = em.GetComponentData<RoadSegment>(on);
                float2 span = PlatformSpans.Onto(old, t.From, t.To, road.Curve, out bool reversed);
                CrossSection section = SegmentCrossSection.Read(em, on);
                short stripNow = StripOn(oldSection, section, s.Strip, reversed);
                float stripAt = section != null && stripNow >= 0 && stripNow < section.Lanes.Count ? section.LaneOffset(stripNow) : 0f;
                s.Segment = on;
                s.From = span.x;
                s.To = span.y;
                s.Strip = stripNow;
                s.Across = (reversed ? strip - s.Across : s.Across - strip) + stripAt;   // as far from its strip as before
                if (reversed)
                {
                    s.Side = (sbyte)-s.Side;
                    s.Runs = (sbyte)-s.Runs;
                    if (em.HasComponent<StreetStopIsland>(t.Stop))
                    {
                        StreetStopIsland island = em.GetComponentData<StreetStopIsland>(t.Stop);
                        island.End = (sbyte)-island.End;
                        em.SetComponentData(t.Stop, island);
                    }
                }

                if (em.HasComponent<KerbsideStop>(t.Stop))
                {
                    KerbsideStop kerb = em.GetComponentData<KerbsideStop>(t.Stop);
                    if (kerb.ParkingStrip >= 0) kerb.ParkingStrip = StripOn(oldSection, section, kerb.ParkingStrip, reversed);
                    em.SetComponentData(t.Stop, kerb);
                }

                em.SetComponentData(t.Stop, s);

                // The pole (or shelter) as far beside the new line as it stood beside the old one, turned with it.
                TransportFacility f = em.GetComponentData<TransportFacility>(t.Stop);
                float was = old.ClosestT(f.Position, 64);
                float3 from = old.Position(was);
                float2 oldDir = math.normalizesafe(old.Direction(was).xz, new float2(1f, 0f));
                float now = road.Curve.ClosestT(from, 64);
                float2 dir = math.normalizesafe(road.Curve.Direction(now).xz, new float2(1f, 0f)) * (reversed ? -1f : 1f);
                float3 to = SurfaceOf(em, on, road.Vertical, road.Curve.Position(now));
                float across = math.dot(f.Position.xz - from.xz, new float2(oldDir.y, -oldDir.x)) - strip + (reversed ? -stripAt : stripAt);
                if (math.distance(to.xz, from.xz) > 0.01f || math.dot(dir, oldDir) < 0.99999f)
                {
                    f.Position = StopPoint(to, to.xz + new float2(dir.y, -dir.x) * across);
                    f.Yaw += math.atan2(dir.x, dir.y) - math.atan2(oldDir.x, oldDir.y);
                    em.SetComponentData(t.Stop, f);
                }
            }

            Bump(em);
        }

        /// <summary>
        /// Takes the drawn stops off a street a roundabout is about to cut (#1608), but only those whose whole stretch lies
        /// clear of the ring, <paramref name="radius"/> metres round <paramref name="centre"/>: they still fit on a piece left
        /// outside it. One the ring reaches is left on the street, and is an old street stop once that goes.
        /// </summary>
        public static List<TakenStreetStop> TakeStreetStopsClearOf(EntityManager em, Entity segment, float3 centre, float radius)
        {
            var clear = new List<TakenStreetStop>();
            List<Entity> stops = StreetStopsOn(em, segment);
            if (stops.Count == 0) return clear;
            Bezier3 curve = em.GetComponentData<RoadSegment>(segment).Curve;
            var arc = new ArcLength(curve);
            foreach (Entity e in stops)
            {
                StreetStop s = em.GetComponentData<StreetStop>(e);
                int steps = math.max(1, (int)math.ceil(s.Length));   // a metre at a time
                bool reached = false;
                for (int k = 0; k <= steps && !reached; k++)
                {
                    reached = Bezier3.DistanceSqXZ(curve.Position(arc.TAt(math.lerp(s.From, s.To, k / (float)steps))), centre) < radius * radius;
                }

                if (reached) continue;
                clear.Add(new TakenStreetStop { Stop = e, From = s.From, To = s.To });
                s.Segment = Entity.Null;
                em.SetComponentData(e, s);
            }

            return clear;
        }

        /// <summary>
        /// The strip of <paramref name="now"/> that was <paramref name="strip"/> of <paramref name="was"/>: the same place in a
        /// section with as many strips (counted from the other side where it runs the other way), else the first of its type;
        /// −1 for none.
        /// </summary>
        static short StripOn(CrossSection was, CrossSection now, short strip, bool reversed)
        {
            if (was == null || now == null || strip < 0 || strip >= was.Lanes.Count) return strip;
            LaneType type = was.Lanes[strip].Type;
            if (now.Lanes.Count == was.Lanes.Count)
            {
                int same = reversed ? was.Lanes.Count - 1 - strip : strip;
                if (now.Lanes[same].Type == type) return (short)same;
            }

            for (int i = 0; i < now.Lanes.Count; i++)
            {
                if (now.Lanes[i].Type == type) return (short)i;
            }

            return -1;
        }
    }
}
