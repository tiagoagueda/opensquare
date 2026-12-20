using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The lane gains and drops of imported motorways and trunk roads, for the
    /// road meshes (#1251, <see cref="LaneTaper"/>): at a node where only two
    /// pieces of such a road meet in line with different numbers of lanes, the
    /// wider piece is drawn narrowing over a taper before the node
    /// (<see cref="RoadMeshBuilder.Tapers"/>), and the node's joint carries the
    /// other piece's strips through, one to one, with no plate. Only the drawing
    /// changes. Plans are kept per network version.
    /// </summary>
    public sealed class RoadTaperLayout
    {
        sealed class NodeTaper
        {
            public Entity Wide;
            public bool WideAtStart;
            public LaneTaper Plan;
            public int WideStrips, NarrowStrips;
        }

        readonly Dictionary<Entity, NodeTaper> m_Plans = new Dictionary<Entity, NodeTaper>();
        uint m_Version = uint.MaxValue;

        /// <summary>Forgets the plans when the network has changed since they were made.</summary>
        public void Refresh(uint networkVersion)
        {
            if (networkVersion == m_Version) return;
            m_Version = networkVersion;
            m_Plans.Clear();
        }

        /// <summary>
        /// The tapers of a segment drawn <paramref name="drawnLength"/> metres long (one per end at such a node where
        /// it is the wider piece), into <paramref name="into"/>, but at an end whose taper is the road's ribbon's
        /// (<paramref name="startTaken"/>, <paramref name="endTaken"/>). False when it has none.
        /// </summary>
        public bool Segment(EntityManager em, Entity segment, in RoadSegment s, float drawnLength, List<RoadMeshBuilder.TaperEnd> into, bool startTaken = false, bool endTaken = false)
        {
            bool any = false;
            for (int end = 0; end < 2; end++)
            {
                bool atStart = end == 0;
                if (atStart ? startTaken : endTaken) continue;
                NodeTaper plan = PlanOf(em, atStart ? s.Start : s.End);
                if (plan == null || plan.Wide != segment || plan.WideAtStart != atStart) continue;
                float length = plan.Plan.FittedLength(drawnLength);
                if (length <= 0.5f) continue;
                into.Add(new RoadMeshBuilder.TaperEnd { AtStart = atStart, Plan = plan.Plan, Length = length });
                any = true;
            }

            return any;
        }

        /// <summary>
        /// At such a node, the wider piece's arm meets the joint with the other piece's strips, as its mesh ends
        /// there, so the joint carries them through one to one (<c>RoadMeshBuilder.TryCarryThrough</c>).
        /// </summary>
        public void NodeArms(EntityManager em, Entity node, List<RoadMeshBuilder.JunctionArm> arms)
        {
            NodeTaper plan = PlanOf(em, node);
            if (plan == null || arms.Count != 2) return;
            for (int i = 0; i < 2; i++)
            {
                RoadMeshBuilder.JunctionArm wide = arms[i], narrow = arms[1 - i];
                if (wide.Section == null || narrow.Section == null || wide.Track || narrow.Track ||
                    wide.Section.Lanes.Count != plan.WideStrips || narrow.Section.Lanes.Count != plan.NarrowStrips)
                {
                    continue;
                }

                // Both are seen from the node: the narrow piece looking back the wider one's way is the wider one's end.
                wide.Section = narrow.Section.Reversed();
                wide.Carriageway = -narrow.Carriageway.yx;
                wide.Outer = -narrow.Outer.yx;
                arms[i] = wide;
                return;
            }
        }

        /// <summary>Whether two arms of a node, each seen from it, are pieces of an imported motorway or trunk road that gain or drop a lane there (and so are not cut back as a plain in-line joint is).</summary>
        public static bool Tapers(CrossSection a, CrossSection b, TrafficSide side)
        {
            if (!LaneTaper.Applies(a, b) || a.Lanes.Count == b.Lanes.Count) return false;
            CrossSection wide = a.Lanes.Count > b.Lanes.Count ? a : b, narrow = wide == a ? b : a;
            // Seen from the node, the other arm looking back is the wide one's frame.
            return LaneTaper.Plan(wide, narrow.Reversed(), side) != null;
        }

        /// <summary>The road's traffic side in the game being played (right where none is set up).</summary>
        public static TrafficSide Side => GameSetup.Current?.TrafficSides.Road ?? TrafficSide.Right;

        NodeTaper PlanOf(EntityManager em, Entity node)
        {
            if (node == Entity.Null || !em.Exists(node) || !em.HasBuffer<NodeSegment>(node)) return null;
            if (m_Plans.TryGetValue(node, out NodeTaper plan)) return plan;
            plan = Make(em, node);
            m_Plans[node] = plan;
            return plan;
        }

        static NodeTaper Make(EntityManager em, Entity node)
        {
            DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            if (buffer.Length != 2) return null;
            Entity a = buffer[0].Segment, b = buffer[1].Segment;
            if (a == b || !em.HasComponent<RoadSegment>(a) || !em.HasComponent<RoadSegment>(b)) return null;
            RoadSegment sa = em.GetComponentData<RoadSegment>(a), sb = em.GetComponentData<RoadSegment>(b);
            if (sa.Start == sa.End || sb.Start == sb.End) return null;
            CrossSection ca = SegmentCrossSection.Read(em, a), cb = SegmentCrossSection.Read(em, b);
            if (!LaneTaper.Applies(ca, cb) || ca.Lanes.Count == cb.Lanes.Count) return null;

            bool aAtStart = sa.Start == node, bAtStart = sb.Start == node;
            float3 da = RoadGeometry.ArmDirection(sa.Curve, aAtStart), db = RoadGeometry.ArmDirection(sb.Curve, bAtStart);
            float straight = -math.dot(math.normalizesafe(da.xz), math.normalizesafe(db.xz));
            if (straight < math.cos(math.radians(JunctionPlate.StraightOnDegrees))) return null;

            bool aWide = ca.Lanes.Count > cb.Lanes.Count;
            Entity wide = aWide ? a : b;
            bool wideAtStart = aWide ? aAtStart : bAtStart, narrowAtStart = aWide ? bAtStart : aAtStart;
            CrossSection wideSection = aWide ? ca : cb, narrowSection = aWide ? cb : ca;
            // The other piece in the wider one's frame (its Start to its End): it runs on the same way unless both start, or both end, here.
            if (wideAtStart == narrowAtStart) narrowSection = narrowSection.Reversed();
            LaneTaper taper = LaneTaper.Plan(wideSection, narrowSection, Side);
            if (taper == null) return null;
            return new NodeTaper
            {
                Wide = wide,
                WideAtStart = wideAtStart,
                Plan = taper,
                WideStrips = wideSection.Lanes.Count,
                NarrowStrips = narrowSection.Lanes.Count,
            };
        }
    }
}
