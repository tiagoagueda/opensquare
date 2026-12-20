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
    /// meshes and all that stands or drives on those roads: reads them from the world, lays out those near an edit
    /// (<see cref="MotorwayRibbonLayout"/>), and gives each segment its ribbon and each fork its paint. Other roads are not
    /// looked at, so a city without imported motorways pays nothing and an edit to another street lays nothing out again.
    /// While an import is still building its streets the layout waits (<see cref="End"/>), and is worked out once after it.
    /// Only the drawing changes.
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
        readonly List<(Entity segment, RoadSegment data)> m_Others = new List<(Entity, RoadSegment)>();
        readonly MotorwayRibbonLayout m_Layout = new MotorwayRibbonLayout();
        readonly List<bool> m_StationDecks = new List<bool>();

        /// <summary>The ribbons the roads are drawn with now; null while no roads are drawn.</summary>
        public static MotorwayRibbonDrawing Current { get; private set; }

        /// <summary>Changes each time roads are laid out: what stands on them is placed again.</summary>
        public static int Version => Current == null ? 0 : Current.m_Layout.Version;

        /// <summary>Makes these the ones the roads are drawn with (the road presenter's), or no longer.</summary>
        public void SetCurrent(bool on)
        {
            if (on) Current = this;
            else if (Current == this) Current = null;
        }

        /// <summary>
        /// Where a place on or beside a road is drawn: its built place, moved as the road there is (on the ground plane, its
        /// height kept). Any other road's is left as it is.
        /// </summary>
        public static float3 Drawn(Entity segment, float3 at)
        {
            MotorwayRibbons.Ribbon ribbon = Current?.Of(segment);
            if (ribbon != null && ribbon.Moved) at.xz = ribbon.Lay(at.xz);
            return at;
        }

        /// <summary>Whether the roads have changed since they were laid out (an import was still building).</summary>
        public bool Waiting => m_Layout.Waiting;

        /// <summary>Whether any road is laid here at all.</summary>
        public bool Any => m_Layout.Count > 0;

        static long Number(Entity e) => ((long)e.Version << 32) | (uint)e.Index;

        /// <summary>Forgets everything (another world).</summary>
        public void Clear()
        {
            m_Known.Clear();
            m_Others.Clear();
            m_Layout.Clear();
        }

        /// <summary>Starts reading the roads: <see cref="Add"/> for every segment, then <see cref="End"/>.</summary>
        public void Begin()
        {
            m_Others.Clear();
            m_Layout.Side = RoadTaperLayout.Side;
            m_Layout.Begin();
        }

        /// <summary>One road segment of the world.</summary>
        public void Add(EntityManager em, Entity segment, in RoadSegment data)
        {
            if (!m_Known.TryGetValue(segment, out Known known) || known.Revision != data.Revision)
            {
                CrossSection section = SegmentCrossSection.Read(em, segment);
                bool mine = section.Id == OsmStreetSections.Id && (MotorwayForks.OneWayCarriageway(section, out _, out _) || MotorwayRibbons.IsTwoWay(section)) &&
                            !RoundaboutDesign.IsRing(section) && !RoadNetworkEditor.IsLandmarkDeck(em, segment);
                known = new Known { Revision = data.Revision, Section = mine ? section : null };
                m_Known[segment] = known;
            }

            if (known.Section == null)
            {
                m_Others.Add((segment, data));
                return;
            }

            if (!m_Layout.Add(Number(segment), data.Revision, out MotorwayRibbonLayout.Road road)) return;
            road.Start = Number(data.Start);
            road.End = Number(data.End);
            road.StartAt = em.GetComponentData<RoadNode>(data.Start).Position;
            road.EndAt = em.GetComponentData<RoadNode>(data.End).Position;
            road.Piece = new MotorwayRibbons.Piece
            {
                Curve = data.Curve, Length = math.max(0.1f, data.Length), Section = known.Section, OffGround = data.Vertical.Elevates() || data.Vertical.Tunnels(),
                Deck = data.Vertical.Elevates(), StartTrim = data.StartTrim, EndTrim = data.EndTrim,
            };
        }

        /// <summary>Lays out again the roads near those that changed, unless <paramref name="wait"/> (an import is still building them).</summary>
        public void End(EntityManager em, bool wait)
        {
            if (!m_Layout.Read() || wait) return;
            if (m_Known.Count > 2 * (m_Layout.Count + m_Others.Count) + 64) m_Known.Clear();
            m_Layout.Lay(OtherEnds());
        }

        IEnumerable<long> OtherEnds()
        {
            foreach ((Entity _, RoadSegment data) in m_Others)
            {
                yield return Number(data.Start);
                yield return Number(data.End);
            }
        }

        /// <summary>The roads a segment was laid with and its piece among them; false for a road that is drawn as it is built.</summary>
        public bool TryPiece(Entity segment, out MotorwayRibbons ribbons, out int piece) => m_Layout.TryRoad(Number(segment), out ribbons, out piece);

        bool TryNode(Entity node, out MotorwayRibbons ribbons, out int n) => m_Layout.TryNode(Number(node), out ribbons, out n);

        /// <summary>How a segment is laid; null as it is.</summary>
        public MotorwayRibbons.Ribbon Of(Entity segment) => TryPiece(segment, out MotorwayRibbons ribbons, out int piece) ? ribbons.Ribbons[piece] : null;

        /// <summary>Whether no plate is drawn at a node: its roads' own meshes meet there.</summary>
        public bool IsOpen(Entity node) => TryNode(node, out MotorwayRibbons ribbons, out int n) && ribbons.Open[n];

        /// <summary>The crossroads a node is part of (<see cref="MotorwayRibbons.Crossroads"/>), -1 for none.</summary>
        int CrossroadsOf(Entity node, out MotorwayRibbons ribbons, out int n) => TryNode(node, out ribbons, out n) ? ribbons.Crossroads[n] : -1;

        /// <summary>Whether nothing of a segment is drawn: it lies within a crossroads' surface.</summary>
        public bool Within(Entity segment) => TryPiece(segment, out MotorwayRibbons ribbons, out int piece) && ribbons.Within(piece);

        /// <summary>Changes when the segment must be drawn again.</summary>
        public int SegmentStamp(Entity segment) => Of(segment)?.Stamp ?? (Within(segment) ? 2 : 0);

        /// <summary>Changes when the node must be drawn again.</summary>
        public int NodeStamp(Entity node)
        {
            if (!TryNode(node, out MotorwayRibbons ribbons, out int n)) return 0;
            if (ribbons.Open[n]) return ribbons.Forks[n]?.Stamp ?? 1;
            return ribbons.Crossroads[n] < 0 ? 0 : 2 + ribbons.Generation;
        }

        readonly List<System.Numerics.Vector2> m_Corners = new List<System.Numerics.Vector2>();

        /// <summary>
        /// For a node of a crossroads: at its first node, one surface from the ends of all the roads that lead into the
        /// group; nothing at the others. False for any other node.
        /// </summary>
        public bool AddCrossroads(Entity node, RoadMeshBuilder builder)
        {
            int group = CrossroadsOf(node, out MotorwayRibbons ribbons, out int own);
            if (group < 0) return false;
            if (group != own) return true;
            m_Corners.Clear();
            int surface = RoadMeshBuilder.AsphaltSubMesh;
            for (int i = 0; i < ribbons.Pieces.Count; i++)
            {
                MotorwayRibbons.Piece piece = ribbons.Pieces[i];
                if (ribbons.Crossroads[piece.Start] != group && ribbons.Crossroads[piece.End] != group || ribbons.Within(i)) continue;
                foreach (bool atStart in new[] { true, false })
                {
                    if (ribbons.Crossroads[atStart ? piece.Start : piece.End] != group) continue;
                    // A little way under the road's end, so no crack shows between the two.
                    float t = math.saturate(((atStart ? piece.StartTrim : piece.EndTrim) + 0.5f) / piece.Length);
                    if (!atStart) t = 1f - t;
                    float3 at = piece.Curve.Position(t), across = piece.Curve.Right(t) * piece.Section.HalfWidth;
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
            else if (CrossroadsOf(s.Start, out _, out _) >= 0)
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
            else if (CrossroadsOf(s.End, out _, out _) >= 0)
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
            MotorwayRibbons.ForkPlan fork = TryNode(node, out MotorwayRibbons ribbons, out int n) ? ribbons.Forks[n] : null;
            if (fork == null) return;
            m_StationDecks.Clear();
            foreach (MotorwayRibbons.Station station in fork.Stations) m_StationDecks.Add(ribbons.Pieces[station.Piece].Deck);
            builder.AddMotorwayFork(fork, m_StationDecks, RoadMeshBuilder.SurfaceSubMesh(RoadMeshBuilder.CarriagewaySurface(ribbons.Pieces[fork.MainPiece].Section)));
        }
    }
}
