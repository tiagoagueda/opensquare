using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Paint;
using OpenSquare.Core.Surfaces;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Surfaces;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Where road paint may go (issue #1406), and where it goes for a place pointed at: the lane under it, the
    /// outline of a junction. For the command, the marking tools and the console.
    /// </summary>
    public static class RoadPaintSiting
    {
        /// <summary>Why a piece of road paint cannot lie there, marked for translation; null when it can.</summary>
        internal static string Refusal(EntityManager em, SurfaceFrame frame, SurfaceItem drawn)
        {
            float2 middle = default;
            bool any = false;
            foreach (float2 p in drawn.Points)
            {
                bool road = frame.RoadAt(p).Kind != SurfaceAnchorKind.Ground;
                if (!road && !RoadPaint.AlongLane(drawn.Kind)) return Translations.Mark("Road markings go on a road.");
                any |= road;
                middle += p / drawn.Points.Length;
            }

            if (!any) return Translations.Mark("Road markings go on a road.");
            switch (drawn.Kind)
            {
                case SurfaceKind.Hatching: return HatchingRefusal(em, frame, drawn.Points);
                case SurfaceKind.BoxJunction:
                    SurfaceAnchor at = frame.RoadAt(middle);
                    if (at.Kind != SurfaceAnchorKind.Node) return Translations.Mark("A box goes over a junction.");
                    return BoxAt(em, at.Target) != null ? Translations.Mark("There is a box here already.") : null;
                case SurfaceKind.KeepClear:
                case SurfaceKind.LaneTint:
                    List<SurfaceItem> laid = SurfaceAnchoring.Laid(frame, drawn);
                    bool lane = false;
                    foreach (SurfaceItem item in laid ?? new List<SurfaceItem>())
                    {
                        if (item.Anchor.Kind != SurfaceAnchorKind.Segment || SectionOf(em, item.Anchor.Target) is not CrossSection section) continue;
                        if (!RoadPaint.Stretch(item, section, out int strip, out float _, out float _)) return Translations.Mark("It goes along a lane.");
                        LaneType type = section.Lanes[strip].Type;
                        if (drawn.Kind == SurfaceKind.LaneTint && !RoadPaint.TakesTint(type)) return Translations.Mark("Only bus, tram and cycle lanes have a colour. The lane editor makes this lane one.");
                        if (drawn.Kind == SurfaceKind.KeepClear && type != LaneType.Driving && type != LaneType.Bus) return Translations.Mark("It goes along a traffic lane.");
                        lane = true;
                    }

                    return lane ? null : Translations.Mark("It goes along a lane.");
                default: return null;
            }
        }

        /// <summary>Hatching keeps vehicles off: beside the lanes on a road; over a junction it closes the turns it covers.</summary>
        static string HatchingRefusal(EntityManager em, SurfaceFrame frame, float2[] corners)
        {
            var seen = new HashSet<ulong>();
            for (int i = 0; i < corners.Length; i++)
            {
                float2 a = corners[i], b = corners[(i + 1) % corners.Length];
                int pieces = math.max(1, (int)math.ceil(math.distance(a, b) / 2f));
                for (int k = 0; k < pieces; k++)
                {
                    SurfaceAnchor on = frame.RoadAt(a + (b - a) * (k / (float)pieces));
                    if (on.Kind != SurfaceAnchorKind.Segment || !seen.Add(on.Target)) continue;
                    Entity segment = SurfaceRoads.EntityOf(em, on.Target);
                    if (segment == Entity.Null || !em.HasComponent<RoadSegment>(segment)) continue;
                    RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                    var along = new float2[corners.Length];
                    for (int c = 0; c < corners.Length; c++) along[c] = frame.FromWorld(on, corners[c]);
                    if (RoadPaint.CoversLane(along, SegmentCrossSection.Read(em, segment), data.StartTrim, data.Length - data.EndTrim))
                    {
                        return Translations.Mark("Hatching keeps vehicles off: on a road it lies beside the lanes.");
                    }
                }
            }

            return null;
        }

        static CrossSection SectionOf(EntityManager em, ulong id)
        {
            Entity segment = SurfaceRoads.EntityOf(em, id);
            return segment != Entity.Null && em.HasComponent<RoadSegment>(segment) ? SegmentCrossSection.Read(em, segment) : null;
        }

        /// <summary>The box painted over a junction, or null.</summary>
        public static SurfaceItem BoxAt(EntityManager em, ulong node)
        {
            if (node == 0) return null;
            SurfaceLayer layer = SurfaceLayerState.Find(em);
            if (layer == null) return null;
            foreach (SurfaceItem item in layer.AtNode(node))
            {
                if (item.Kind == SurfaceKind.BoxJunction) return item;
            }

            return null;
        }

        /// <summary>
        /// The box a junction gets: round the ends of the carriageways of every road that meets there. Null where fewer
        /// than three roads meet or it has no room for one.
        /// </summary>
        public static float2[] BoxOutline(EntityManager em, Entity node)
        {
            if (!em.HasBuffer<NodeSegment>(node)) return null;
            var ends = new List<float2>();
            int roads = 0;
            float2 middle = em.GetComponentData<RoadNode>(node).Position.xz;
            foreach (NodeSegment arm in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (!em.HasComponent<RoadSegment>(arm.Segment)) continue;
                CrossSection section = SegmentCrossSection.Read(em, arm.Segment);
                if (section == null || section.Network != TrackNetwork.Road || section.IsStairs) continue;
                float2 kerbs = section.CarriagewayEdges();
                if (kerbs.x >= kerbs.y) continue; // a footway
                RoadSegment s = em.GetComponentData<RoadSegment>(arm.Segment);
                bool start = s.Start == node;
                if (s.Length < 1f) continue;
                roads++;
                // To where the junction begins, short of the crossings and stop lines on the road itself.
                float t = start ? s.StartT : s.EndT;
                float2 at = s.Curve.Position(t).xz, right = s.Curve.Right(t).xz;
                ends.Add(math.lerp(middle, at + right * kerbs.x, 0.97f));
                ends.Add(math.lerp(middle, at + right * kerbs.y, 0.97f));
            }

            if (roads < 3) return null;
            float2[] hull = RoadPaint.Hull(ends);
            return hull.Length >= 3 && SurfaceGeometry.Area(hull) >= SurfaceRules.MinAreaSquareMetres ? hull : null;
        }

        /// <summary>The junction whose box a place is in, or Null.</summary>
        public static Entity JunctionAt(EntityManager em, float2 at)
        {
            SurfaceAnchor on = SurfaceRoads.Frame(em).RoadAt(at);
            return on.Kind == SurfaceAnchorKind.Node ? SurfaceRoads.EntityOf(em, on.Target) : Entity.Null;
        }

        /// <summary>The lane under a place.</summary>
        public struct LanePlace
        {
            public Entity Segment;
            public ulong Id;
            public int Strip;
            public CrossSection Section;

            /// <summary>Metres along the road from its Start, and the lane's middle, metres right of its centre line.</summary>
            public float Along, Middle;
            public float Width, From, To;

            /// <summary>The nearest place in the middle of the lane, on the map; and the way its traffic goes, degrees clockwise from north.</summary>
            public float2 At;
            public float Yaw;
        }

        /// <summary>The strip under a place on a road between its junctions; false beside one or over a junction.</summary>
        public static bool LaneAt(EntityManager em, float2 at, out LanePlace lane)
        {
            lane = default;
            SurfaceFrame frame = SurfaceRoads.Frame(em);
            SurfaceAnchor on = frame.RoadAt(at);
            if (on.Kind != SurfaceAnchorKind.Segment) return false;
            Entity segment = SurfaceRoads.EntityOf(em, on.Target);
            if (segment == Entity.Null || !em.HasComponent<RoadSegment>(segment)) return false;
            CrossSection section = SegmentCrossSection.Read(em, segment);
            float2 there = frame.FromWorld(on, at);
            int strip = section == null ? -1 : RoadPaint.StripAt(section, there.y);
            if (strip < 0) return false;
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            float2 edge = section.LaneEdges(strip);
            lane = new LanePlace
            {
                Segment = segment, Id = on.Target, Strip = strip, Section = section, Along = there.x, Middle = (edge.x + edge.y) * 0.5f, Width = edge.y - edge.x,
                From = data.StartTrim, To = math.max(data.StartTrim, data.Length - data.EndTrim),
            };
            lane.At = frame.ToWorld(on, new float2(there.x, lane.Middle));
            lane.Yaw = frame.HeadingAt(on, lane.At) + (section.Lanes[strip].Direction == LaneDirection.Backward ? 180f : 0f);
            return true;
        }

        /// <summary>The whole length of a lane between its junctions, as a line on the map that follows the road.</summary>
        public static float2[] LineOf(EntityManager em, in LanePlace lane)
        {
            SurfaceFrame frame = SurfaceRoads.Frame(em);
            SurfaceAnchor on = SurfaceAnchor.Segment(lane.Id);
            // A little short of the junctions, so each end is on this road.
            float from = lane.From + 0.1f, to = math.max(from + 0.1f, lane.To - 0.1f);
            int pieces = math.clamp((int)math.ceil((to - from) / 12f), 1, 24);
            var line = new float2[pieces + 1];
            for (int i = 0; i <= pieces; i++) line[i] = frame.ToWorld(on, new float2(math.lerp(from, to, i / (float)pieces), lane.Middle));
            return line;
        }

        /// <summary>The colour a player gave a lane there, or null: the newest that covers the place.</summary>
        public static SurfaceItem TintAt(EntityManager em, in LanePlace lane)
        {
            SurfaceItem found = null;
            foreach (SurfaceItem item in (IEnumerable<SurfaceItem>)SurfaceLayerState.Find(em)?.OnSegment(lane.Id) ?? System.Array.Empty<SurfaceItem>())
            {
                if (item.Kind == SurfaceKind.LaneTint && RoadPaint.Stretch(item, lane.Section, out int strip, out float from, out float to) && strip == lane.Strip &&
                    lane.Along >= from && lane.Along <= to && (found == null || item.Over(found))) found = item;
            }

            return found;
        }
    }
}
