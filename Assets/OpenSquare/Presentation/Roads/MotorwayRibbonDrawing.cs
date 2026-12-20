using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The ribbons of the imported motorways and trunk roads (#1250, #1251, <see cref="MotorwayRibbons"/>), for the road
    /// meshes: reads those roads from the world, lays them all out when one of them changed, and gives each segment its
    /// ribbon and each fork its paint. Other roads are not looked at, so a city without imported motorways pays
    /// nothing and an edit to another street lays nothing out again. While an import is still building its streets the
    /// layout waits (<see cref="End"/>), and is worked out once after it. Only the drawing changes.
    /// </summary>
    public sealed class MotorwayRibbonDrawing
    {
        struct Known
        {
            public uint Revision;

            /// <summary>Null for a road that is not one of these.</summary>
            public CrossSection Section;
        }

        readonly Dictionary<Entity, Known> m_Known = new Dictionary<Entity, Known>();
        readonly List<(Entity segment, RoadSegment data)> m_Mine = new List<(Entity, RoadSegment)>(), m_Others = new List<(Entity, RoadSegment)>();
        readonly Dictionary<Entity, int> m_PieceOf = new Dictionary<Entity, int>(), m_NodeOf = new Dictionary<Entity, int>();
        readonly List<bool> m_Decks = new List<bool>(), m_StationDecks = new List<bool>();
        MotorwayRibbons m_Ribbons;
        int m_Stamp, m_Solved;

        /// <summary>Whether the roads have changed since they were laid out (an import was still building).</summary>
        public bool Waiting => m_Stamp != m_Solved;

        /// <summary>Forgets everything (another world).</summary>
        public void Clear()
        {
            m_Known.Clear();
            m_PieceOf.Clear();
            m_NodeOf.Clear();
            m_Ribbons = null;
            m_Stamp = m_Solved = 0;
        }

        /// <summary>Starts reading the roads: <see cref="Add"/> for every segment, then <see cref="End"/>.</summary>
        public void Begin()
        {
            m_Mine.Clear();
            m_Others.Clear();
        }

        /// <summary>One road segment of the world.</summary>
        public void Add(EntityManager em, Entity segment, in RoadSegment data)
        {
            if (!m_Known.TryGetValue(segment, out Known known) || known.Revision != data.Revision)
            {
                CrossSection section = SegmentCrossSection.Read(em, segment);
                bool mine = section.Id == OsmStreetSections.Id && MotorwayForks.OneWayCarriageway(section, out _, out _) &&
                            !RoundaboutDesign.IsRing(section) && !RoadNetworkEditor.IsLandmarkDeck(em, segment);
                known = new Known { Revision = data.Revision, Section = mine ? section : null };
                m_Known[segment] = known;
            }

            (known.Section != null ? m_Mine : m_Others).Add((segment, data));
        }

        /// <summary>Lays the roads out again where one changed, unless <paramref name="wait"/> (an import is still building them).</summary>
        public void End(EntityManager em, bool wait)
        {
            int stamp = 17;
            foreach ((Entity segment, RoadSegment data) in m_Mine) stamp = unchecked((stamp * 31 + segment.Index) * 31 + (int)data.Revision);
            m_Stamp = m_Mine.Count == 0 ? 0 : stamp == 0 ? 1 : stamp;
            if (wait || m_Stamp == m_Solved) return;
            m_Solved = m_Stamp;
            m_PieceOf.Clear();
            m_NodeOf.Clear();
            m_Decks.Clear();
            if (m_Known.Count > 2 * (m_Mine.Count + m_Others.Count) + 64) Forget();
            m_Ribbons = null;
            if (m_Mine.Count == 0) return;
            var ribbons = new MotorwayRibbons { Side = RoadTaperLayout.Side };
            foreach ((Entity segment, RoadSegment data) in m_Mine)
            {
                m_PieceOf[segment] = ribbons.Pieces.Count;
                m_Decks.Add(data.Vertical.Elevates());
                ribbons.Pieces.Add(new MotorwayRibbons.Piece
                {
                    Start = NodeOf(em, ribbons, data.Start), End = NodeOf(em, ribbons, data.End), Curve = data.Curve,
                    Length = math.max(0.1f, data.Length), Section = m_Known[segment].Section, OffGround = data.Vertical.Elevates() || data.Vertical.Tunnels(),
                    StartTrim = data.StartTrim, EndTrim = data.EndTrim,
                });
            }

            foreach ((Entity _, RoadSegment data) in m_Others)
            {
                CountOther(ribbons, data.Start);
                CountOther(ribbons, data.End);
            }

            ribbons.Solve();
            m_Ribbons = ribbons;
        }

        /// <summary>Drops what is known of segments that are gone.</summary>
        void Forget()
        {
            var kept = new Dictionary<Entity, Known>(m_Mine.Count + m_Others.Count);
            foreach ((Entity segment, RoadSegment _) in m_Mine) kept[segment] = m_Known[segment];
            foreach ((Entity segment, RoadSegment _) in m_Others) kept[segment] = m_Known[segment];
            m_Known.Clear();
            foreach (KeyValuePair<Entity, Known> kv in kept) m_Known[kv.Key] = kv.Value;
        }

        int NodeOf(EntityManager em, MotorwayRibbons ribbons, Entity node)
        {
            if (m_NodeOf.TryGetValue(node, out int n)) return n;
            n = ribbons.Nodes.Count;
            ribbons.Nodes.Add(new MotorwayRibbons.Node { Position = em.GetComponentData<RoadNode>(node).Position });
            m_NodeOf[node] = n;
            return n;
        }

        void CountOther(MotorwayRibbons ribbons, Entity node)
        {
            if (!m_NodeOf.TryGetValue(node, out int n)) return;
            MotorwayRibbons.Node at = ribbons.Nodes[n];
            at.Others++;
            ribbons.Nodes[n] = at;
        }

        /// <summary>How a segment is laid; null as it is.</summary>
        public MotorwayRibbons.Ribbon Of(Entity segment) =>
            m_Ribbons != null && m_PieceOf.TryGetValue(segment, out int piece) ? m_Ribbons.Ribbons[piece] : null;

        /// <summary>Whether no plate is drawn at a node: its roads' own meshes meet there.</summary>
        public bool IsOpen(Entity node) => m_Ribbons != null && m_NodeOf.TryGetValue(node, out int n) && m_Ribbons.Open[n];

        /// <summary>The fork at a node; null for none.</summary>
        MotorwayRibbons.ForkPlan ForkAt(Entity node) => m_Ribbons != null && m_NodeOf.TryGetValue(node, out int n) ? m_Ribbons.Forks[n] : null;

        /// <summary>The crossroads a node is part of (<see cref="MotorwayRibbons.Crossroads"/>), -1 for none.</summary>
        int CrossroadsOf(Entity node, out int n)
        {
            n = -1;
            return m_Ribbons != null && m_NodeOf.TryGetValue(node, out n) ? m_Ribbons.Crossroads[n] : -1;
        }

        /// <summary>Whether nothing of a segment is drawn: it lies within a crossroads' surface.</summary>
        public bool Within(Entity segment) => m_Ribbons != null && m_PieceOf.TryGetValue(segment, out int piece) && m_Ribbons.Within(piece);

        /// <summary>Changes when the segment must be drawn again.</summary>
        public int SegmentStamp(Entity segment) => Of(segment)?.Stamp ?? (Within(segment) ? 2 : 0);

        /// <summary>Changes when the node must be drawn again.</summary>
        public int NodeStamp(Entity node)
        {
            if (IsOpen(node)) return ForkAt(node)?.Stamp ?? 1;
            return CrossroadsOf(node, out _) < 0 ? 0 : 2 + m_Stamp;
        }

        readonly List<System.Numerics.Vector2> m_Corners = new List<System.Numerics.Vector2>();

        /// <summary>
        /// For a node of a crossroads: at its first node, one surface from the ends of all the roads that lead into the
        /// group; nothing at the others. False for any other node.
        /// </summary>
        public bool AddCrossroads(EntityManager em, Entity node, RoadMeshBuilder builder)
        {
            int group = CrossroadsOf(node, out int own);
            if (group < 0) return false;
            if (group != own) return true;
            m_Corners.Clear();
            int surface = RoadMeshBuilder.AsphaltSubMesh;
            for (int i = 0; i < m_Mine.Count; i++)
            {
                MotorwayRibbons.Piece piece = m_Ribbons.Pieces[i];
                if (m_Ribbons.Within(i)) continue;
                foreach (bool atStart in new[] { true, false })
                {
                    if (m_Ribbons.Crossroads[atStart ? piece.Start : piece.End] != group) continue;
                    RoadSegment s = em.GetComponentData<RoadSegment>(m_Mine[i].segment);
                    // A little way under the road's end, so no crack shows between the two.
                    float under = 0.5f / math.max(1f, s.Length), t = atStart ? math.min(1f, s.StartT + under) : math.max(0f, s.EndT - under);
                    float3 at = s.Curve.Position(t), across = s.Curve.Right(t) * piece.Section.HalfWidth;
                    m_Corners.Add(new System.Numerics.Vector2(at.x - across.x, at.z - across.z));
                    m_Corners.Add(new System.Numerics.Vector2(at.x + across.x, at.z + across.z));
                    surface = RoadMeshBuilder.SurfaceSubMesh(RoadMeshBuilder.CarriagewaySurface(piece.Section));
                }
            }

            builder.AddSurface(OpenSquare.Core.Underground.TunnelJunctions.ConvexHull(m_Corners), surface);
            return true;
        }

        /// <summary>
        /// For a segment with an end at an open node: drawn right up to it, without any other fork's push there, and
        /// with the ribbon's tapers; with an end at a crossroads, up to its own trim. Other ends are left as they are.
        /// </summary>
        public MotorwayRibbons.Ribbon Segment(Entity segment, in RoadSegment s, RoadMeshBuilder builder, ref float startTrim, ref float endTrim)
        {
            MotorwayRibbons.Ribbon ribbon = Of(segment);
            if (ribbon != null && ribbon.StartOpen)
            {
                startTrim = 0f;
                DropPushes(builder, s.Curve.A.xz);
                if (ribbon.StartTaper != null) builder.Tapers.Add(new RoadMeshBuilder.TaperEnd { AtStart = true, Plan = ribbon.StartTaper, Length = ribbon.StartTaperLength });
            }
            else if (CrossroadsOf(s.Start, out _) >= 0)
            {
                startTrim = s.StartTrim;
                DropPushes(builder, s.Curve.A.xz);
            }

            if (ribbon != null && ribbon.EndOpen)
            {
                endTrim = 0f;
                DropPushes(builder, s.Curve.D.xz);
                if (ribbon.EndTaper != null) builder.Tapers.Add(new RoadMeshBuilder.TaperEnd { AtStart = false, Plan = ribbon.EndTaper, Length = ribbon.EndTaperLength });
            }
            else if (CrossroadsOf(s.End, out _) >= 0)
            {
                endTrim = s.EndTrim;
                DropPushes(builder, s.Curve.D.xz);
            }

            return ribbon;
        }

        /// <summary>Takes away another fork's push at a node (<see cref="RoadForkLayout"/>): the road is drawn there by itself.</summary>
        static void DropPushes(RoadMeshBuilder builder, float2 node) => builder.ForkWarps.RemoveAll(w => math.distancesq(w.Node, node) < 1e-4f);

        /// <summary>What is drawn at an open node in place of its plate: a fork's paint, nothing where two pieces meet in line.</summary>
        public void AddNode(Entity node, RoadMeshBuilder builder)
        {
            MotorwayRibbons.ForkPlan fork = ForkAt(node);
            if (fork == null) return;
            m_StationDecks.Clear();
            foreach (MotorwayRibbons.Station station in fork.Stations) m_StationDecks.Add(m_Decks[station.Piece]);
            builder.AddMotorwayFork(fork, m_StationDecks, RoadMeshBuilder.SurfaceSubMesh(RoadMeshBuilder.CarriagewaySurface(m_Ribbons.Pieces[fork.MainPiece].Section)));
        }
    }
}
