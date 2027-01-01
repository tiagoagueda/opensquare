using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using V2 = System.Numerics.Vector2;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The forks at each node, for the road meshes (#1125, <see cref="RoadForks"/>):
    /// which arms fork, how far back each segment is drawn from the node, the
    /// pushes its mesh takes, and the node's arms with each fork as one wide arm.
    /// Only the drawing changes: the trims the simulation keeps, and the lanes,
    /// are those of the junction as built. Plans are kept per network version.
    /// </summary>
    public sealed class RoadForkLayout
    {
        sealed class ArmInfo
        {
            public Entity Segment;
            public bool AtStart;
            public RoadSegment Data;
            public CrossSection Section; // seen from the node
            public float3 Direction;
            public float Half;
            public Core.Setup.TrafficSide Keeps; // the side its traffic keeps to (#1729)
        }

        sealed class NodePlan
        {
            public readonly List<ArmInfo> Arms = new List<ArmInfo>();
            public RoadForks.Side[] Sides;

            /// <summary>Drawn trim of each arm, metres from the node along it.</summary>
            public float[] Trims;

            /// <summary>Of each fork, by its right-hand arm: how far out along the bisector the wide arm ends.</summary>
            public float[] MouthAt;

            public float3 Position;
            public bool Any;
        }

        /// <summary>The gore is drawn no further out than this share of the shorter road of its fork.</summary>
        const float GoreShare = 0.75f;

        /// <summary>The gore's edges are drawn every this many metres.</summary>
        const float GoreStep = 2f;

        readonly Dictionary<Entity, NodePlan> m_Plans = new Dictionary<Entity, NodePlan>();
        uint m_Version = uint.MaxValue;
        readonly List<RoadForks.Arm> m_ForkArms = new List<RoadForks.Arm>();
        readonly List<IntersectionGeometry.Arm> m_GeometryArms = new List<IntersectionGeometry.Arm>();
        readonly List<int> m_GeometryOf = new List<int>();
        readonly List<float3> m_Right = new List<float3>(), m_Left = new List<float3>();

        /// <summary>Forgets the plans when the network has changed since they were made.</summary>
        public void Refresh(uint networkVersion)
        {
            if (networkVersion == m_Version) return;
            m_Version = networkVersion;
            m_Plans.Clear();
        }

        /// <summary>
        /// Where a segment's mesh starts and ends along its curve, and the pushes
        /// for its ends in forks (added to <paramref name="warps"/>). False when
        /// neither end is in a fork: it is drawn between its own trims.
        /// </summary>
        public bool Segment(EntityManager em, Entity segment, in RoadSegment s, List<RoadMeshBuilder.ForkWarp> warps, out float startTrim, out float endTrim)
        {
            startTrim = s.StartTrim;
            endTrim = s.EndTrim;
            bool any = false;
            foreach (bool atStart in new[] { true, false })
            {
                NodePlan plan = PlanOf(em, atStart ? s.Start : s.End);
                if (plan == null || !plan.Any) continue;
                for (int i = 0; i < plan.Arms.Count; i++)
                {
                    ArmInfo arm = plan.Arms[i];
                    if (arm.Segment != segment || arm.AtStart != atStart) continue;
                    if (atStart) startTrim = plan.Trims[i];
                    else endTrim = plan.Trims[i];
                    any |= plan.Trims[i] != (atStart ? s.StartTrim : s.EndTrim) || plan.Sides[i].InFork;
                    if (plan.Sides[i].InFork)
                    {
                        warps.Add(new RoadMeshBuilder.ForkWarp { Node = plan.Position.xz, Along = math.normalizesafe(arm.Direction.xz), Side = plan.Sides[i] });
                    }
                }
            }

            return any;
        }

        /// <summary>
        /// The arms a node's junction is drawn with, when it has a fork: each fork
        /// as one wide arm, the other arms at their drawn trims. Then
        /// <see cref="AddGores"/> adds the gores. False (arms untouched) for a node with no fork.
        /// </summary>
        public bool NodeArms(EntityManager em, Entity node, List<RoadMeshBuilder.JunctionArm> arms)
        {
            NodePlan plan = PlanOf(em, node);
            if (plan == null || !plan.Any) return false;
            arms.Clear();
            for (int i = 0; i < plan.Arms.Count; i++)
            {
                ArmInfo arm = plan.Arms[i];
                RoadForks.Side side = plan.Sides[i];
                if (side.InFork && !side.Split)
                {
                    if (!side.OnRight) continue;
                    arms.Add(WideArm(plan, i));
                    continue;
                }

                // A carriageway splitting (#1200) meets the junction as its pieces, each pushed as its mesh is.
                arms.Add(PlainArm(arm, plan.Trims[i], side.InFork ? new RoadMeshBuilder.ForkWarp { Node = plan.Position.xz, Along = math.normalizesafe(arm.Direction.xz), Side = side } : default, side.InFork));
            }

            return true;
        }

        /// <summary>The gores of a node's forks, and a turning apron where the fork is all there is.</summary>
        public void AddGores(EntityManager em, Entity node, RoadMeshBuilder builder, int arms)
        {
            NodePlan plan = PlanOf(em, node);
            if (plan == null || !plan.Any) return;
            for (int i = 0; i < plan.Arms.Count; i++)
            {
                RoadForks.Side side = plan.Sides[i];
                if (!side.InFork || !side.OnRight) continue;
                int j = side.Partner;
                ArmInfo a = plan.Arms[i], b = plan.Arms[j];
                RoadForks.Side other = plan.Sides[j];
                if (side.Split)
                {
                    // A carriageway splitting (#1200): a painted gore from where the two have parted until it is an island's width.
                    float tip = math.max(plan.Trims[i], plan.Trims[j]);
                    float until = math.min(tip + RoadMeshBuilder.GoreIslandWidth / math.max(0.02f, 2f * side.Sin), GoreShare * math.min(a.Data.Length, b.Data.Length));
                    AddGore(builder, plan, a, side, b, other, tip, until);
                    continue;
                }

                if (arms < 2)
                {
                    RoadMeshBuilder.JunctionArm wide = WideArm(plan, i);
                    builder.AddForkTip(plan.Position, wide.Direction, wide.Carriageway, wide.Outer, plan.MouthAt[i]);
                }

                float from = math.max(plan.Trims[i], plan.Trims[j]);
                float to = math.min(math.min(RoadForks.PartsAt(side), RoadForks.PartsAt(other)), GoreShare * math.min(a.Data.Length, b.Data.Length));
                AddGore(builder, plan, a, side, b, other, from, to);
            }
        }

        /// <summary>The gore between a fork's right-hand road <paramref name="a"/> and the other, from <paramref name="from"/> to <paramref name="to"/> metres out.</summary>
        void AddGore(RoadMeshBuilder builder, NodePlan plan, ArmInfo a, in RoadForks.Side side, ArmInfo b, in RoadForks.Side other, float from, float to)
        {
            if (to - from < GoreStep) return;
            m_Right.Clear();
            m_Left.Clear();
            int steps = math.max(1, (int)math.ceil((to - from) / GoreStep));
            for (int k = 0; k <= steps; k++)
            {
                float d = math.lerp(from, to, k / (float)steps);
                m_Right.Add(InnerEdge(plan, a, side, d, -a.Half));
                m_Left.Add(InnerEdge(plan, b, other, d, b.Half));
            }

            bool raised = Raised(a.Section, first: true) && Raised(b.Section, first: false);
            builder.AddForkGore(m_Right, m_Left, raised, RoadMeshBuilder.SurfaceSubMesh(RoadMeshBuilder.CarriagewaySurface(a.Section)));
        }

        /// <summary>Whether a road's strip on that side (the first, its left looking away from the node, or the last) is raised behind a kerb.</summary>
        static bool Raised(CrossSection section, bool first)
        {
            if (section.Lanes.Count == 0) return false;
            LaneSpec lane = section.Lanes[first ? 0 : section.Lanes.Count - 1];
            return (lane.Type == LaneType.Sidewalk || lane.Type == LaneType.Planting || lane.Type == LaneType.Median || lane.Type == LaneType.Buffer) &&
                   lane.Surface != Surface.Ballast;
        }

        /// <summary>A point on an arm's edge <paramref name="offset"/> to the right of its centre (looking away from the node), <paramref name="distance"/> metres out, pushed as its mesh is.</summary>
        static float3 InnerEdge(NodePlan plan, ArmInfo arm, in RoadForks.Side side, float distance, float offset)
        {
            float length = math.max(0.01f, arm.Data.Length);
            float t = math.saturate(distance / length);
            t = arm.AtStart ? t : 1f - t;
            float3 p = arm.Data.Curve.Position(t);
            float3 away = arm.AtStart ? arm.Data.Curve.Direction(t) : -arm.Data.Curve.Direction(t);
            p += Bezier3.RightOf(away) * offset;
            float along = math.dot(p.xz - plan.Position.xz, math.normalizesafe(arm.Direction.xz));
            float shift = RoadForks.Shift(side, along);
            p.x += side.Push.X * shift;
            p.z += side.Push.Y * shift;
            return p;
        }

        static RoadMeshBuilder.JunctionArm PlainArm(ArmInfo arm, float trim) => PlainArm(arm, trim, default, false);

        /// <summary>An arm at its drawn trim; with <paramref name="pushed"/>, its centre line pushed by <paramref name="warp"/> as its mesh is (#1200).</summary>
        static RoadMeshBuilder.JunctionArm PlainArm(ArmInfo arm, float trim, RoadMeshBuilder.ForkWarp warp, bool pushed)
        {
            float t = arm.Data.Length > 0f ? math.saturate(trim / arm.Data.Length) : 0f;
            float2 carriageway = Carriageway(arm.Section);
            float3 end = arm.Data.Curve.Position(arm.AtStart ? t : 1f - t);
            if (pushed) end = RoadMeshBuilder.Pushed(warp, end);
            return new RoadMeshBuilder.JunctionArm
            {
                End = end,
                Warp = warp,
                HasWarp = pushed,
                Direction = arm.Direction,
                Carriageway = carriageway,
                Outer = new float2(-arm.Half, arm.Half),
                Track = arm.Section.Network != TrackNetwork.Road,
                OtherSide = arm.Keeps != SegmentSides.OfMap.Road,
                Surface = RoadMeshBuilder.CarriagewaySurface(arm.Section),
                Section = RoundaboutDesign.IsRing(arm.Section) ? null : arm.Section,
                Stub = arm.AtStart ? arm.Data.Curve.Sub(0f, t) : arm.Data.Curve.Sub(1f - t, 1f).Reversed(), // the junction's surface follows it (#1200)
                HasStub = t > 1e-4f,
            };
        }

        static float2 Carriageway(CrossSection section)
        {
            float2 c = section.CarriagewayEdges();
            return math.all(c == float2.zero) ? new float2(-0.01f, 0.01f) : c;
        }

        /// <summary>A fork as one arm along its bisector: the right-hand road on the right of it, the other on the left, inner edges meeting on it.</summary>
        static RoadMeshBuilder.JunctionArm WideArm(NodePlan plan, int right)
        {
            RoadForks.Side side = plan.Sides[right];
            ArmInfo a = plan.Arms[right], b = plan.Arms[side.Partner];
            float2 ca = Carriageway(a.Section), cb = Carriageway(b.Section);
            float3 along = new float3(side.Bisector.X, 0f, side.Bisector.Y);
            float3 end = plan.Position + along * plan.MouthAt[right];
            return new RoadMeshBuilder.JunctionArm
            {
                End = end,
                Direction = along,
                Carriageway = new float2(cb.x - b.Half, ca.y + a.Half),
                Outer = new float2(-2f * b.Half, 2f * a.Half),
                Track = false,
                Surface = RoadMeshBuilder.CarriagewaySurface(a.Section),
            };
        }

        /// <summary>
        /// Two pieces of a road in line (#1200): where one is wider, it is drawn
        /// from a taper's length back (<see cref="JunctionPlate.TaperLength"/>), so
        /// the junction's surface or the strips carried through narrow it to the
        /// other's width instead of a step. True (and the plan's trims set) when
        /// either piece is cut back further than its own trim.
        /// </summary>
        static bool InLine(NodePlan plan)
        {
            if (plan.Arms.Count != 2) return false;
            ArmInfo a = plan.Arms[0], b = plan.Arms[1];
            if (a.Section.Network != TrackNetwork.Road || b.Section.Network != TrackNetwork.Road || a.Segment == b.Segment ||
                RoundaboutDesign.IsRing(a.Section) || RoundaboutDesign.IsRing(b.Section))
            {
                return false;
            }

            float straight = -math.dot(math.normalizesafe(a.Direction.xz), math.normalizesafe(b.Direction.xz));
            if (straight < math.cos(math.radians(JunctionPlate.StraightOnDegrees))) return false;
            float2 ca = Carriageway(a.Section), cb = Carriageway(b.Section);
            float ta = JunctionPlate.TaperLength(new V2(ca.x, ca.y), new V2(-a.Half, a.Half), new V2(cb.x, cb.y), new V2(-b.Half, b.Half));
            float tb = JunctionPlate.TaperLength(new V2(cb.x, cb.y), new V2(-b.Half, b.Half), new V2(ca.x, ca.y), new V2(-a.Half, a.Half));
            plan.Trims = new float[2];
            plan.MouthAt = new float[2];
            for (int k = 0; k < 2; k++)
            {
                ArmInfo arm = plan.Arms[k];
                float own = arm.AtStart ? arm.Data.StartTrim : arm.Data.EndTrim;
                plan.Trims[k] = math.max(own, math.min(k == 0 ? ta : tb, arm.Data.Length * IntersectionGeometry.MaxTrimShare));
                plan.Any |= plan.Trims[k] > own + 1e-3f;
            }

            return plan.Any;
        }

        NodePlan PlanOf(EntityManager em, Entity node)
        {
            if (node == Entity.Null || !em.Exists(node) || !em.HasBuffer<NodeSegment>(node)) return null;
            if (m_Plans.TryGetValue(node, out NodePlan plan)) return plan;
            plan = Make(em, node);
            m_Plans[node] = plan;
            return plan;
        }

        NodePlan Make(EntityManager em, Entity node)
        {
            var plan = new NodePlan { Position = em.GetComponentData<RoadNode>(node).Position };
            DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            m_ForkArms.Clear();
            for (int k = 0; k < buffer.Length; k++)
            {
                Entity segment = buffer[k].Segment;
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                bool atStart = data.Start == node;
                CrossSection section = SegmentCrossSection.Read(em, segment);
                bool ring = RoundaboutDesign.IsRing(section);
                var arm = new ArmInfo
                {
                    Segment = segment,
                    AtStart = atStart,
                    Data = data,
                    Section = atStart ? section : section.Reversed(),
                    Direction = RoadGeometry.ArmDirection(data.Curve, atStart),
                    Half = section.HalfWidth,
                    Keeps = SegmentSides.Of(em, segment).Road,
                };
                plan.Arms.Add(arm);
                m_ForkArms.Add(new RoadForks.Arm
                {
                    Direction = V2.Normalize(new V2(arm.Direction.x, arm.Direction.z)),
                    LeftHalf = arm.Half,
                    RightHalf = arm.Half,
                    Length = data.Length,
                    CanFork = section.Network == TrackNetwork.Road && !ring && data.Start != data.End && arm.Half > 0f &&
                              !data.Vertical.Elevates() && !data.Vertical.Tunnels() && !RoadNetworkEditor.IsLandmarkDeck(em, segment),
                    // A motorway's diverge or merge, on a viaduct too (#1200).
                    CanSplit = section.Network == TrackNetwork.Road && !ring && data.Start != data.End && arm.Half > 0f && section.IsOneWay &&
                               !RoadNetworkEditor.IsLandmarkDeck(em, segment),
                    Fixed = data.Vertical.Elevates() || data.Vertical.Tunnels(),
                });
            }

            plan.Sides = RoadForks.Plan(m_ForkArms);
            foreach (RoadForks.Side side in plan.Sides) plan.Any |= side.InFork;
            if (!plan.Any)
            {
                InLine(plan);
                return plan;
            }

            // Trims for the junction with each fork as one wide arm along its bisector.
            m_GeometryArms.Clear();
            m_GeometryOf.Clear();
            for (int i = 0; i < plan.Arms.Count; i++)
            {
                ArmInfo arm = plan.Arms[i];
                RoadForks.Side side = plan.Sides[i];
                if (side.InFork && !side.OnRight && !side.Split) continue;
                if (side.InFork && !side.Split)
                {
                    ArmInfo b = plan.Arms[side.Partner];
                    float length = math.min(arm.Data.Length, b.Data.Length);
                    float2 start = plan.Position.xz, dir = new float2(side.Bisector.X, side.Bisector.Y);
                    m_GeometryArms.Add(new IntersectionGeometry.Arm
                    {
                        Centre = new[] { start, start + dir * math.max(length, 0.01f) },
                        LeftHalfWidth = 2f * b.Half,
                        RightHalfWidth = 2f * arm.Half,
                    });
                }
                else
                {
                    m_GeometryArms.Add(new IntersectionGeometry.Arm
                    {
                        Centre = IntersectionGeometry.Sample(arm.Data.Curve, !arm.AtStart),
                        LeftHalfWidth = arm.Half,
                        RightHalfWidth = arm.Half,
                    });
                }

                m_GeometryOf.Add(i);
            }

            float[] trims = IntersectionGeometry.Compute(m_GeometryArms).Trims;
            float[] tram = TramTrims(plan);
            plan.Trims = new float[plan.Arms.Count];
            plan.MouthAt = new float[plan.Arms.Count];
            for (int g = 0; g < m_GeometryOf.Count; g++)
            {
                int i = m_GeometryOf[g];
                RoadForks.Side side = plan.Sides[i];
                if (side.Split)
                {
                    // Each piece of a carriageway splitting is drawn from where it has parted from the other (#1200), its square end clear of it.
                    plan.Trims[i] = math.max(tram[i],
                        math.clamp(math.max(trims[g], RoadForks.Tip(side, plan.Sides[side.Partner])), 0f, plan.Arms[i].Data.Length * IntersectionGeometry.MaxTrimShare));
                    continue;
                }

                if (!side.InFork)
                {
                    plan.Trims[i] = math.max(tram[i], trims[g]);
                    continue;
                }

                // A fork alone (a hairpin) gets a turning apron as deep as its wider road is half-wide.
                int j = side.Partner;
                float mouth = m_GeometryArms.Count == 1
                    ? math.min(math.max(plan.Arms[i].Half, plan.Arms[j].Half), 0.2f * math.min(plan.Arms[i].Data.Length, plan.Arms[j].Data.Length))
                    : trims[g];
                // Trams turning into either road (#1290): the wide arm ends where their curves do, no nearer.
                foreach (int k in new[] { i, j })
                {
                    if (tram[k] > 0f) mouth = math.max(mouth, tram[k] * side.Cos + plan.Arms[k].Half * side.Sin);
                }

                plan.MouthAt[i] = mouth;
                // Each road starts where no part of its end lies beyond the wide arm's end (its end is square to it, not to the bisector).
                foreach (int k in new[] { i, j })
                {
                    float drawn = (mouth - plan.Arms[k].Half * side.Sin) / math.max(0.1f, side.Cos);
                    plan.Trims[k] = math.max(tram[k], math.clamp(drawn, 0f, plan.Arms[k].Data.Length * IntersectionGeometry.MaxTrimShare));
                }
            }

            return plan;
        }

        /// <summary>
        /// How far each arm is cut back for the curves trams take at the node (#1290), as the junction is built
        /// (<see cref="IntersectionGeometry.TramTrims"/>; never more than the arm's own trim there): the drawing
        /// leaves them that room, however much nearer its fork would end the arm. 0 where no tram turns.
        /// </summary>
        static float[] TramTrims(NodePlan plan)
        {
            var arms = new List<IntersectionGeometry.Arm>(plan.Arms.Count);
            int trams = 0;
            foreach (ArmInfo arm in plan.Arms)
            {
                IntersectionGeometry.Arm a = IntersectionGeometry.WithTram(new IntersectionGeometry.Arm
                {
                    Centre = IntersectionGeometry.Sample(arm.Data.Curve, !arm.AtStart),
                    LeftHalfWidth = arm.Half,
                    RightHalfWidth = arm.Half,
                    TrackRadius = TrackJunctionRoom.RadiusOf(arm.Section),
                }, arm.Section);
                if (a.TramRadius > 0f) trams++;
                arms.Add(IntersectionGeometry.WithSide(a, arm.Section, arm.Keeps)); // and where a road changes side (#1729)
            }

            float[] trims = trams < 2 ? new float[plan.Arms.Count] : IntersectionGeometry.TramTrims(arms);
            IntersectionGeometry.RaiseForSideChange(arms, trims);
            for (int i = 0; i < trims.Length; i++)
            {
                trims[i] = math.min(trims[i], plan.Arms[i].AtStart ? plan.Arms[i].Data.StartTrim : plan.Arms[i].Data.EndTrim);
            }

            return trims;
        }
    }
}
