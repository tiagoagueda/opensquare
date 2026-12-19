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
    /// The motorway and trunk road diverges and merges drawn as a piece of their own (#1250, <see cref="MotorwayForkPiece"/>),
    /// for the road meshes: which nodes they are, how far back each of their segments is drawn and the pushes its mesh
    /// takes, and the piece itself (<see cref="RoadMeshBuilder.AddMotorwayForkPiece"/>) in place of the node's plate.
    /// The carriageway is drawn through the node untrimmed; the slip road from its nose. Only the drawing changes.
    /// Plans are kept per network version.
    /// </summary>
    public sealed class MotorwayForkDrawing
    {
        sealed class ArmInfo
        {
            public Entity Segment;
            public bool AtStart;
            public RoadSegment Data;
            public CrossSection Section; // seen from the node
            public float3 Direction;
        }

        sealed class NodePiece
        {
            public bool Valid;
            public float3 Position;
            public MotorwayForkPiece.Plan Plan;
            public readonly List<ArmInfo> Arms = new List<ArmInfo>();
            public RoadMeshBuilder.ForkWarp MainWarp, LinkWarp;
            public bool HasMainWarp, HasLinkWarp;
            public float LinkTrim;
        }

        /// <summary>The piece's cross-sections are this many metres apart, at most.</summary>
        const float Step = 2f;

        readonly Dictionary<Entity, NodePiece> m_Pieces = new Dictionary<Entity, NodePiece>();
        readonly List<MotorwayForkPiece.Arm> m_PieceArms = new List<MotorwayForkPiece.Arm>();
        readonly List<RoadMeshBuilder.ForkPieceStation> m_Stations = new List<RoadMeshBuilder.ForkPieceStation>();
        readonly List<float3> m_Joint = new List<float3>(4);
        uint m_Version = uint.MaxValue;

        /// <summary>Forgets the plans when the network has changed since they were made.</summary>
        public void Refresh(uint networkVersion)
        {
            if (networkVersion == m_Version) return;
            m_Version = networkVersion;
            m_Pieces.Clear();
        }

        /// <summary>Whether a node is drawn as a fork piece (and gets no plate).</summary>
        public bool IsPiece(EntityManager em, Entity node) => PieceOf(em, node)?.Valid == true;

        /// <summary>
        /// For a segment with an end at a fork piece: that end's drawn trim (0 for the carriageway, the nose for the slip
        /// road) and its push (added to <paramref name="warps"/>), in place of any fork's push there. False when neither
        /// end is at a piece: <paramref name="startTrim"/> and <paramref name="endTrim"/> are left as they are.
        /// </summary>
        public bool Segment(EntityManager em, Entity segment, in RoadSegment s, List<RoadMeshBuilder.ForkWarp> warps, ref float startTrim, ref float endTrim)
        {
            bool any = false;
            for (int e = 0; e < 2; e++)
            {
                bool atStart = e == 0;
                Entity node = atStart ? s.Start : s.End;
                NodePiece piece = PieceOf(em, node);
                if (piece == null || !piece.Valid) continue;
                MotorwayForkPiece.Plan plan = piece.Plan;
                for (int i = 0; i < piece.Arms.Count; i++)
                {
                    ArmInfo arm = piece.Arms[i];
                    if (arm.Segment != segment || arm.AtStart != atStart) continue;
                    any = true;
                    // The fork drawing (RoadForkLayout) does not push the arms of a piece.
                    float2 at = piece.Position.xz;
                    warps.RemoveAll(w => math.all(w.Node == at));
                    float trim = i == plan.Link ? piece.LinkTrim : 0f;
                    if (atStart) startTrim = trim;
                    else endTrim = trim;
                    if (i == plan.Main && piece.HasMainWarp) warps.Add(piece.MainWarp);
                    if (i == plan.Link && piece.HasLinkWarp) warps.Add(piece.LinkWarp);
                }
            }

            return any;
        }

        /// <summary>The piece at a fork node, in place of its plate: the auxiliary lane, the gore and the nose.</summary>
        public void AddPiece(EntityManager em, Entity node, RoadMeshBuilder builder)
        {
            NodePiece piece = PieceOf(em, node);
            if (piece == null || !piece.Valid) return;
            MotorwayForkPiece.Plan plan = piece.Plan;
            ArmInfo main = piece.Arms[plan.Main], stem = piece.Arms[plan.Stem];
            bool deck = main.Data.Vertical.Elevates();
            Stations(piece, main, m_Stations);
            m_Joint.Clear();
            float3 p = piece.Position;
            float stemHalf = stem.Section.HalfWidth, mainHalf = main.Section.HalfWidth;
            float3 stemRight = Bezier3.RightOf(math.normalizesafe(new float3(stem.Direction.x, 0f, stem.Direction.z)));
            float3 mainRight = Bezier3.RightOf(math.normalizesafe(new float3(main.Direction.x, 0f, main.Direction.z)));
            m_Joint.Add(p - stemRight * stemHalf);
            m_Joint.Add(p + stemRight * stemHalf);
            m_Joint.Add(Pushed(piece, p - mainRight * mainHalf));
            m_Joint.Add(Pushed(piece, p + mainRight * mainHalf));
            builder.SurfaceBias = SurfaceBias(main.Section) + RoadSurfaceOrder.MarkingLift + 0.002f;
            builder.AddMotorwayForkPiece(m_Stations, deck, RoadMeshBuilder.SurfaceSubMesh(RoadMeshBuilder.CarriagewaySurface(main.Section)), m_Joint);
            builder.SurfaceBias = 0f;
        }

        static float3 Pushed(NodePiece piece, float3 p) => piece.HasMainWarp ? RoadMeshBuilder.Pushed(piece.MainWarp, p) : p;

        /// <summary>A road's raise by its rank, as its own mesh has it (#1203).</summary>
        static float SurfaceBias(CrossSection section)
        {
            int lanes = section.Count(LaneType.Driving, LaneDirection.Forward) + section.Count(LaneType.Driving, LaneDirection.Backward);
            return RoadSurfaceOrder.Bias(RoadSurfaceOrder.Rank(section.Class, lanes, section.Link));
        }

        /// <summary>The piece's cross-sections from the node to the nose, along the main as its mesh is drawn (pushed).</summary>
        static void Stations(NodePiece piece, ArmInfo main, List<RoadMeshBuilder.ForkPieceStation> stations)
        {
            stations.Clear();
            MotorwayForkPiece.Plan plan = piece.Plan;
            float length = math.max(0.01f, main.Data.Length);
            int steps = math.max(2, (int)math.ceil(plan.Nose / Step));
            for (int k = 0; k <= steps; k++)
            {
                float x = plan.Nose * k / steps;
                float t = math.saturate(x / length);
                t = main.AtStart ? t : 1f - t;
                float3 c = main.Data.Curve.Position(t);
                float3 away = main.AtStart ? main.Data.Curve.Direction(t) : -main.Data.Curve.Direction(t);
                away.y = 0f;
                float3 outwards = Bezier3.RightOf(math.normalizesafe(away, new float3(0f, 0f, 1f))) * plan.Side;
                stations.Add(new RoadMeshBuilder.ForkPieceStation
                {
                    Edge = Pushed(piece, c + outwards * plan.Near),
                    Out = outwards,
                    Gap = MotorwayForkPiece.Gap(plan, x),
                    Width = MotorwayForkPiece.Width(plan, x),
                });
            }
        }

        NodePiece PieceOf(EntityManager em, Entity node)
        {
            if (node == Entity.Null || !em.Exists(node) || !em.HasBuffer<NodeSegment>(node)) return null;
            if (m_Pieces.TryGetValue(node, out NodePiece piece)) return piece;
            piece = Make(em, node);
            m_Pieces[node] = piece;
            return piece;
        }

        static V2 ToV2(float2 v) => new V2(v.x, v.y);

        NodePiece Make(EntityManager em, Entity node)
        {
            var piece = new NodePiece { Position = em.GetComponentData<RoadNode>(node).Position };
            DynamicBuffer<NodeSegment> buffer = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            if (buffer.Length != 3) return piece;
            m_PieceArms.Clear();
            for (int k = 0; k < buffer.Length; k++)
            {
                Entity segment = buffer[k].Segment;
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                bool atStart = data.Start == node;
                CrossSection section = SegmentCrossSection.Read(em, segment);
                CrossSection seen = atStart ? section : section.Reversed();
                var arm = new ArmInfo { Segment = segment, AtStart = atStart, Data = data, Section = seen, Direction = RoadGeometry.ArmDirection(data.Curve, atStart) };
                piece.Arms.Add(arm);
                float2 driving = DrivingEdges(seen);
                bool road = section.Network == TrackNetwork.Road && !RoundaboutDesign.IsRing(section) && data.Start != data.End &&
                            !RoadNetworkEditor.IsLandmarkDeck(em, segment);
                m_PieceArms.Add(new MotorwayForkPiece.Arm
                {
                    Direction = V2.Normalize(new V2(arm.Direction.x, arm.Direction.z)),
                    DrivingLeft = driving.x,
                    DrivingRight = driving.y,
                    Length = data.Length,
                    OneWay = road && section.IsOneWay,
                    // Seen from the node, a lane running away from it is Forward.
                    Arriving = seen.Count(LaneType.Driving, LaneDirection.Forward) == 0,
                    Link = section.Link,
                    MotorwayOrTrunk = section.Class == RoadClass.Motorway || section.Class == RoadClass.Trunk,
                    Tunnel = data.Vertical.Tunnels(),
                    DesignKmh = RoadCurves.DesignSpeedKmh(section.Class, section.SpeedLimit * 3.6f, section.Link),
                    // The shared fork classifier's view (#1250): the lanes mapped through the node are the same fork's.
                    Section = seen,
                    Ahead = ToV2(MotorwayForks.AheadOnCurve(data.Curve, data.Length, atStart, (driving.x + driving.y) * 0.5f)),
                });
            }

            MotorwayForkPiece.Plan plan = MotorwayForkPiece.Layout(m_PieceArms);
            if (!plan.Valid) return piece;
            piece.Plan = plan;
            ArmInfo main = piece.Arms[plan.Main], link = piece.Arms[plan.Link];
            V2 mainDir = m_PieceArms[plan.Main].Direction, linkDir = m_PieceArms[plan.Link].Direction;
            V2 right = OpenSquare.Core.Roads.StripJoints.RightOf(mainDir);
            float2 at = piece.Position.xz;
            if (math.abs(plan.MainShift) > 1e-3f)
            {
                piece.MainWarp = new RoadMeshBuilder.ForkWarp { Node = at, Along = new float2(mainDir.X, mainDir.Y), Side = MotorwayForkPiece.MainFade(plan, right, main.Data.Length) };
                piece.HasMainWarp = piece.MainWarp.Side.InFork;
            }

            // The slip road from its nose: pushed so its inner edge is there, worked out on its own curve and the main's as drawn.
            piece.LinkTrim = math.min(plan.LinkTrim, link.Data.Length * IntersectionGeometry.MaxTrimShare);
            float tl = math.saturate(piece.LinkTrim / math.max(0.01f, link.Data.Length));
            tl = link.AtStart ? tl : 1f - tl;
            float3 lc = link.Data.Curve.Position(tl);
            float3 lAway = link.AtStart ? link.Data.Curve.Direction(tl) : -link.Data.Curve.Direction(tl);
            lAway.y = 0f;
            float3 inner = lc + Bezier3.RightOf(math.normalizesafe(lAway, new float3(0f, 0f, 1f))) * (-plan.Side * plan.LinkInner);
            Stations(piece, main, m_Stations);
            RoadMeshBuilder.ForkPieceStation nose = m_Stations[m_Stations.Count - 1];
            float3 wanted = nose.Edge + nose.Out * nose.Gap;
            float3 pushDir = new float3(right.X, 0f, right.Y) * plan.Side;
            float push = math.dot((wanted - inner).xz, pushDir.xz);
            float along = math.dot(inner.xz - at, new float2(linkDir.X, linkDir.Y));
            if (math.abs(push) > 1e-3f && plan.PushZero > along + 1f)
            {
                RoadForks.Side side = MotorwayForkPiece.FadeThrough(right * (plan.Side * math.sign(push)), push, along, plan.PushZero, link.Data.Length);
                piece.LinkWarp = new RoadMeshBuilder.ForkWarp { Node = at, Along = new float2(linkDir.X, linkDir.Y), Side = side };
                piece.HasLinkWarp = side.InFork;
            }

            piece.Valid = true;
            return piece;
        }

        /// <summary>The outer edges of a road's driving lanes, as offsets to the right of its centre line; its carriageway's where it has none.</summary>
        static float2 DrivingEdges(CrossSection section)
        {
            float low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneType type = section.Lanes[i].Type;
                if (type != LaneType.Driving && type != LaneType.Bus) continue;
                float2 e = section.LaneEdges(i);
                low = math.min(low, e.x);
                high = math.max(high, e.y);
            }

            return low <= high ? new float2(low, high) : section.CarriagewayEdges();
        }
    }
}
