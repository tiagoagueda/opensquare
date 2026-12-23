using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Audit;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Roads;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace OpenSquare.UI
{
    /// <summary>The audit's reading of the road entities and its checks of segments and nodes (issue #1098).</summary>
    public sealed partial class NetworkAudit
    {
        /// <summary>Shorter than this a segment is a sliver, metres.</summary>
        const float ShortSegment = 2f;

        /// <summary>Two centre lines within this height of each other where they cross are on the level, metres.</summary>
        const float LevelGap = 1f;

        /// <summary>A road off any structure more than this above or below the ground floats or is buried, metres.</summary>
        const float GroundTolerance = 1.5f;

        /// <summary>Neighbouring arms of a junction closer than this, degrees.</summary>
        const float AcuteArms = 15f;

        /// <summary>More arms than this at one node.</summary>
        const int ManyArms = 6;

        /// <summary>A node of two railway arms turning more than this is a kink; a road, more than <see cref="RoadKink"/>. Degrees.</summary>
        const float RailKink = 6f, RoadKink = 60f;

        /// <summary>Points along a segment at most this far apart, metres; and the stretch the grade is measured over.</summary>
        const float SampleStep = 20f, GradeWindow = 20f;

        /// <summary>A dead end within this of the map's edge is where the map cuts the street, metres.</summary>
        const float MapEdge = 50f;

        /// <summary>The squares segments are filed in to find crossings, metres.</summary>
        const float CrossingCell = 100f;

        EntityManager m_Em;
        TerrainMap m_Map;

        // Nodes, densely numbered.
        int m_NodeCount;
        Entity[] m_NodeEntity;
        float3[] m_NodePos;
        int[] m_NodeRefs; // how many segment ends name the node
        int[] m_NodeDegree; // arms its buffer lists

        // Segments, densely numbered.
        int m_SegmentCount;
        Entity[] m_SegEntity;
        RoadSegment[] m_Seg;
        int[] m_SegStart, m_SegEnd; // dense nodes; a missing one gets a number of its own below zero
        TrackNetwork[] m_SegNet;
        RoadClass[] m_SegClass;
        float[] m_SegSpeed;
        RailCrossSection[] m_SegRail;
        string[] m_SegPreset;
        float[] m_SegClearance;
        float[] m_SegLength;
        float[] m_MidX, m_MidZ;
        int[] m_SegLanesAhead, m_SegLanesBack; // car driving lanes running from Start to End, and back (#1240: gores)
        int m_GoresSkipped; // nodes acute-arms leaves alone: gores meet at a sharp angle by design

        // Where OSM's pieces run, and whether each is a motorway or trunk road's slip road (#1240): for the curve check
        // and for telling a segment mainline or link until the segments carry it themselves.
        AuditPointGrid m_OsmLinks;
        bool[] m_OsmPieceLink;

        /// <summary>How far from a segment's middle an OSM piece may run and be the one it was built from, metres.</summary>
        const float OsmLinkReach = 12f;

        // Entity index -> dense index, -1 for none.
        int[] m_NodeByIndex, m_SegByIndex;

        AuditPolylines m_Lines;
        readonly Dictionary<string, RailCrossSection> m_RailPresets = new Dictionary<string, RailCrossSection>();
        readonly SortedDictionary<string, double> m_Metres = new SortedDictionary<string, double>(StringComparer.Ordinal);

        // Where the OSM pieces end, by square metre: two or more ends at a place is a join in OSM.
        AuditEnds<bool> m_OsmEnds;
        FalseJoins m_FalseJoins;

        /// <summary>The road ends nothing else meets, the caller's number their node's (#1238).</summary>
        FacingEnds m_RoadEnds;

        // Where the pieces the import refused end, with the editor's reason (#1211): a dead end there is the refusal's.
        AuditEnds<string> m_RefusedEnds;

        IEnumerator Audit()
        {
            OpenTsv();
            m_Em = World.DefaultGameObjectInjectionWorld.EntityManager;
            m_Map = MapSession.Current;
            m_Frame.Restart();

            var watch = Stopwatch.StartNew();
            Phase("read entities", 0);
            ReadEntities();
            Timed("read entities", watch);
            yield return null;

            BuildOsmLinks();
            watch.Restart();
            Phase("segments", m_SegmentCount);
            yield return CheckSegments();
            Timed("segments", watch);

            watch.Restart();
            WriteHeights();   // NetworkAudit.Heights.cs
            Timed("heights", watch);

            watch.Restart();
            Phase("nodes", m_NodeCount);
            yield return CheckNodes();
            Timed("nodes", watch);

            watch.Restart();
            CheckDuplicates();
            Timed("duplicates", watch);
            yield return null;

            watch.Restart();
            Phase("crossings", 0);
            yield return CheckCrossings();
            Timed("crossings", watch);

            watch.Restart();
            Phase("lanes", 0);
            yield return CheckLanes();
            Timed("lanes", watch);

            watch.Restart();
            CheckRefusals();
            Timed("import refusals", watch);

            CheckFurniture();

            watch.Restart();
            CheckSurfaces();   // NetworkAudit.Surfaces.cs
            Timed("drawn surfaces", watch);

            m_Tsv.Flush();
            NetworkSummary();
        }

        static AuditVec V(float3 p) => new AuditVec(p.x, p.y, p.z);

        static AuditCurve Curve(in Bezier3 b) => new AuditCurve(V(b.A), V(b.B), V(b.C), V(b.D));

        static string F(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        int NodeOf(Entity e) =>
            e.Index >= 0 && e.Index < m_NodeByIndex.Length && m_NodeByIndex[e.Index] >= 0 && m_NodeEntity[m_NodeByIndex[e.Index]] == e ? m_NodeByIndex[e.Index] : -1;

        int SegmentOf(Entity e) =>
            e.Index >= 0 && e.Index < m_SegByIndex.Length && m_SegByIndex[e.Index] >= 0 && m_SegEntity[m_SegByIndex[e.Index]] == e ? m_SegByIndex[e.Index] : -1;

        string Describe(int s) => m_SegNet[s] == TrackNetwork.Rail
            ? "rail " + (m_SegRail[s] != null ? m_SegRail[s].Kind.ToString() : m_SegPreset[s])
            : (m_SegNet[s] == TrackNetwork.Tram ? "tram " : string.Empty) + m_SegClass[s] + " " + m_SegPreset[s];

        // ---------- Reading ----------

        void ReadEntities()
        {
            int maxIndex = 0;
            using (EntityQuery query = m_Em.CreateEntityQuery(ComponentType.ReadOnly<RoadNode>()))
            {
                using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Persistent);
                using NativeArray<RoadNode> nodes = query.ToComponentDataArray<RoadNode>(Allocator.Persistent);
                m_NodeCount = entities.Length;
                m_NodeEntity = entities.ToArray();
                m_NodePos = new float3[m_NodeCount];
                for (int i = 0; i < m_NodeCount; i++)
                {
                    m_NodePos[i] = nodes[i].Position;
                    maxIndex = math.max(maxIndex, m_NodeEntity[i].Index);
                }
            }

            using (EntityQuery query = m_Em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>()))
            {
                using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Persistent);
                using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Persistent);
                m_SegmentCount = entities.Length;
                m_SegEntity = entities.ToArray();
                m_Seg = segments.ToArray();
                for (int i = 0; i < m_SegmentCount; i++) maxIndex = math.max(maxIndex, m_SegEntity[i].Index);
            }

            SortByTile();

            m_NodeByIndex = new int[maxIndex + 1];
            m_SegByIndex = new int[maxIndex + 1];
            for (int i = 0; i <= maxIndex; i++) m_NodeByIndex[i] = m_SegByIndex[i] = -1;
            for (int i = 0; i < m_NodeCount; i++) m_NodeByIndex[m_NodeEntity[i].Index] = i;
            for (int i = 0; i < m_SegmentCount; i++) m_SegByIndex[m_SegEntity[i].Index] = i;

            int n = m_SegmentCount;
            m_SegStart = new int[n];
            m_SegEnd = new int[n];
            m_SegNet = new TrackNetwork[n];
            m_SegClass = new RoadClass[n];
            m_SegSpeed = new float[n];
            m_SegRail = new RailCrossSection[n];
            m_SegPreset = new string[n];
            m_SegClearance = new float[n];
            m_SegLength = new float[n];
            m_MidX = new float[n];
            m_MidZ = new float[n];
            m_SegLanesAhead = new int[n];
            m_SegLanesBack = new int[n];
            m_NodeRefs = new int[m_NodeCount];
            m_NodeDegree = new int[m_NodeCount];
            m_Lines = new AuditPolylines();
            Debug.Log(LogPrefix + $"read {m_NodeCount} nodes and {m_SegmentCount} segments");
        }

        /// <summary>
        /// Puts the nodes and segments in map order, a row of terrain tiles at a time. The checks read the ground and the
        /// water under each piece, and the terrain keeps only some hundreds of tiles: in entity order a big map's pieces
        /// jump from one end of it to the other, nearly every piece builds its tiles again, and an audit of 13,000
        /// motorway segments on a 78 km map ran at two seconds a segment.
        /// </summary>
        void SortByTile()
        {
            MapDefinition d = m_Map.Definition;
            float tile = HeightTile.Size * d.CellSize;
            long Key(float3 p)
            {
                long tx = (long)math.floor((p.x - d.Min.x) / tile), tz = (long)math.floor((p.z - d.Min.y) / tile);
                return (tz << 20) + ((tz & 1) == 0 ? tx : (1 << 20) - 1 - tx); // back and forth, row by row
            }

            var nodeKeys = new long[m_NodeCount];
            for (int i = 0; i < m_NodeCount; i++) nodeKeys[i] = Key(m_NodePos[i]);
            var nodeOrder = new int[m_NodeCount];
            for (int i = 0; i < m_NodeCount; i++) nodeOrder[i] = i;
            Array.Sort(nodeKeys, nodeOrder);
            Entity[] nodeEntity = m_NodeEntity;
            float3[] nodePos = m_NodePos;
            m_NodeEntity = new Entity[m_NodeCount];
            m_NodePos = new float3[m_NodeCount];
            for (int i = 0; i < m_NodeCount; i++)
            {
                m_NodeEntity[i] = nodeEntity[nodeOrder[i]];
                m_NodePos[i] = nodePos[nodeOrder[i]];
            }

            var segKeys = new long[m_SegmentCount];
            for (int i = 0; i < m_SegmentCount; i++) segKeys[i] = Key(m_Seg[i].Curve.Position(0.5f));
            var segOrder = new int[m_SegmentCount];
            for (int i = 0; i < m_SegmentCount; i++) segOrder[i] = i;
            Array.Sort(segKeys, segOrder);
            Entity[] segEntity = m_SegEntity;
            RoadSegment[] seg = m_Seg;
            m_SegEntity = new Entity[m_SegmentCount];
            m_Seg = new RoadSegment[m_SegmentCount];
            for (int i = 0; i < m_SegmentCount; i++)
            {
                m_SegEntity[i] = segEntity[segOrder[i]];
                m_Seg[i] = seg[segOrder[i]];
            }
        }

        RailCrossSection RailPreset(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (!m_RailPresets.TryGetValue(id, out RailCrossSection rail))
            {
                rail = RailPresets.Get(id);
                m_RailPresets[id] = rail;
            }

            return rail;
        }

        /// <summary>The network a segment belongs to, from its strips, as <see cref="CrossSection.Network"/> works it out.</summary>
        static TrackNetwork NetworkOf(DynamicBuffer<SegmentLane> lanes)
        {
            bool tram = false;
            for (int i = 0; i < lanes.Length; i++)
            {
                LaneType type = lanes[i].Lane.Type;
                if (type == LaneType.Rail) return TrackNetwork.Rail;
                if (type == LaneType.LightRail) tram = true;
                else if (type.IsForMovingVehicles() || type.IsWalkable() || type == LaneType.Parking) return TrackNetwork.Road;
            }

            return tram ? TrackNetwork.Tram : TrackNetwork.Road;
        }

        // ---------- Segments ----------

        IEnumerator CheckSegments()
        {
            var points = new List<AuditVec>(32);
            var surface = new List<AuditVec>(32);
            var carried = new List<bool>(32);
            var spans = new List<float2>(4);
            float2 min = m_Map.Definition.Min, max = m_Map.Definition.Max;
            for (int s = 0; s < m_SegmentCount; s++)
            {
                m_PhaseDone = s;
                if (OutOfTime()) yield return null;
                CheckSegment(s, points, surface, carried, spans);
            }

            Line("Map extent: x {0:0} to {1:0}, z {2:0} to {3:0} m", min.x, max.x, min.y, max.y);
        }

        void CheckSegment(int s, List<AuditVec> points, List<AuditVec> surface, List<bool> carried, List<float2> spans)
        {
            Entity e = m_SegEntity[s];
            RoadSegment seg = m_Seg[s];
            int id = e.Index;

            // What it is.
            bool hasInfo = m_Em.HasComponent<RoadCrossSectionInfo>(e);
            RoadCrossSectionInfo info = hasInfo ? m_Em.GetComponentData<RoadCrossSectionInfo>(e) : default;
            int laneCount = 0;
            TrackNetwork net = TrackNetwork.Road;
            if (m_Em.HasBuffer<SegmentLane>(e))
            {
                DynamicBuffer<SegmentLane> lanes = m_Em.GetBuffer<SegmentLane>(e, isReadOnly: true);
                laneCount = lanes.Length;
                net = NetworkOf(lanes);
                for (int i = 0; i < lanes.Length; i++)
                {
                    LaneSpec lane = lanes[i].Lane;
                    if (lane.Type != LaneType.Driving) continue;
                    if (lane.Direction != LaneDirection.Backward) m_SegLanesAhead[s]++;
                    if (lane.Direction != LaneDirection.Forward) m_SegLanesBack[s]++;
                }
            }

            string preset = hasInfo ? info.PresetId.ToString() : "(none)";
            RailCrossSection rail = net == TrackNetwork.Rail ? RailPreset(preset) : null;
            m_SegNet[s] = net;
            m_SegClass[s] = info.Class;
            m_SegSpeed[s] = info.SpeedLimit;
            m_SegRail[s] = rail;
            m_SegPreset[s] = preset;
            m_SegClearance[s] = rail != null ? rail.Clearance : RoadEngineering.MinClearance(info.Class);

            // Its ends.
            int a = NodeOf(seg.Start), b = NodeOf(seg.End);
            m_SegStart[s] = a >= 0 ? a : -(2 * s + 2);
            m_SegEnd[s] = b >= 0 ? b : -(2 * s + 3);
            if (a >= 0) m_NodeRefs[a]++;
            if (b >= 0) m_NodeRefs[b]++;

            AuditCurve curve = Curve(seg.Curve);
            if (!curve.IsFinite || !AuditGeometry.IsFinite(seg.Length))
            {
                float3 at = a >= 0 ? m_NodePos[a] : b >= 0 ? m_NodePos[b] : float3.zero;
                Report("nan-geometry", AuditSeverity.Error, id, at.x, at.y, at.z, "curve " + seg.Curve.A + " " + seg.Curve.B + " " + seg.Curve.C + " " + seg.Curve.D + ", length " + seg.Length);
                m_Lines.Add(Array.Empty<AuditVec>(), null, m_SegStart[s], m_SegEnd[s]);
                m_MidX[s] = m_MidZ[s] = float.NaN;
                return;
            }

            AuditVec mid = curve.Position(0.5f);
            m_MidX[s] = mid.X;
            m_MidZ[s] = mid.Z;
            if (a < 0 || b < 0)
            {
                Report("segment-missing-node", AuditSeverity.Error, id, mid.X, mid.Y, mid.Z, (a < 0 ? "start " : "") + (b < 0 ? "end " : "") + "node is not a road node");
            }

            if (seg.Start == seg.End)
            {
                Report("loop-segment", AuditSeverity.Error, id, mid.X, mid.Y, mid.Z, "both ends on one node; " + Describe(s));
            }

            float length = curve.Length(32);
            m_SegLength[s] = length;
            string key = net == TrackNetwork.Rail ? "rail " + (rail != null ? rail.Kind.ToString() : preset) : net == TrackNetwork.Tram ? "tram track" : "road " + info.Class;
            m_Metres.TryGetValue(key, out double metres);
            m_Metres[key] = metres + length;

            if (length < 0.01f) Report("zero-length", AuditSeverity.Error, id, mid.X, mid.Y, mid.Z, Describe(s));
            else if (length < ShortSegment) Report("short-segment", AuditSeverity.Warning, id, mid.X, mid.Y, mid.Z, F(length) + " m; " + Describe(s));
            else if (length < RoadSpec.MinSegmentLength) Report("segment-under-8m", AuditSeverity.Info, id, mid.X, mid.Y, mid.Z, F(length) + " m; " + Describe(s));

            if (Math.Abs(length - seg.Length) > Math.Max(1f, 0.05f * length))
            {
                Report("length-stale", AuditSeverity.Info, id, mid.X, mid.Y, mid.Z, "kept " + F(seg.Length) + " m, curve " + F(length) + " m");
            }

            if (a >= 0 && AuditGeometry.Distance(curve.A, V(m_NodePos[a])) > 0.5f)
            {
                Report("segment-end-off-node", AuditSeverity.Error, id, curve.A.X, curve.A.Y, curve.A.Z, "start " + F(AuditGeometry.Distance(curve.A, V(m_NodePos[a]))) + " m from its node");
            }

            if (b >= 0 && AuditGeometry.Distance(curve.D, V(m_NodePos[b])) > 0.5f)
            {
                Report("segment-end-off-node", AuditSeverity.Error, id, curve.D.X, curve.D.Y, curve.D.Z, "end " + F(AuditGeometry.Distance(curve.D, V(m_NodePos[b]))) + " m from its node");
            }

            if (length >= 0.01f && AuditGeometry.SelfOverlaps(curve))
            {
                Report("self-overlap", AuditSeverity.Error, id, mid.X, mid.Y, mid.Z, "the curve crosses or folds back on itself; " + Describe(s));
            }

            if (!hasInfo || laneCount == 0)
            {
                Report("segment-no-lanes", AuditSeverity.Error, id, mid.X, mid.Y, mid.Z, hasInfo ? "no strips; " + Describe(s) : "no cross-section");
            }

            // Curve radius against the class's or the railway's least.
            if (length >= ShortSegment)
            {
                float radius = AuditGeometry.MinRadius(curve);
                if (rail != null)
                {
                    // Too tight is under what the track may curve to at its speed (the kind's least radius, or a slow
                    // track's service radius); under what its line speed needs, trains only slow for it (issue #1116).
                    int gauge = rail.IsDualGauge ? TrackGauges.Unset : rail.GaugeMm;
                    float least = ImportCurves.RailLeastRadius(RailRules.Current, rail.Kind, info.SpeedLimit, gauge);
                    float needs = RailRules.Current.MinCurveRadius(rail.Kind, info.SpeedLimit, gauge);
                    if (radius < least * 0.98f)
                    {
                        Report("rail-curve-too-tight", AuditSeverity.Warning, id, mid.X, mid.Y, mid.Z,
                            $"radius {F(radius)} m under {F(least)} m for {rail.Kind} at {F(info.SpeedLimit * 3.6f)} km/h");
                    }
                    else if (radius < needs * 0.98f)
                    {
                        Report("rail-curve-slows", AuditSeverity.Info, id, mid.X, mid.Y, mid.Z,
                            $"radius {F(radius)} m under {F(needs)} m: trains slow to {F(RailRules.Current.CurveSpeed(rail.Kind, radius) * 3.6f)} km/h from {F(info.SpeedLimit * 3.6f)} km/h");
                    }
                }
                else if (net == TrackNetwork.Road && info.Class != RoadClass.Footway && hasInfo)
                {
                    // As the city import reads a road's radius and limit (#1240, ImportCurves): over 40 m of road, not at
                    // its tightest point, and a slip road for its own speed.
                    float kmh = info.SpeedLimit * 3.6f;
                    bool ramp = info.Link || SegmentIsLink(s) == true;
                    float read = AuditGeometry.ImportRadius(curve);
                    float least = ImportCurves.LeastRadius(info.Class, kmh, ramp);
                    if (read < least * 0.98f)
                    {
                        bool strict = RoadCurves.Strict(info.Class);
                        Report(strict ? "curve-too-tight" : "curve-under-design-radius", strict ? AuditSeverity.Warning : AuditSeverity.Info, id, mid.X, mid.Y, mid.Z,
                            $"radius {F(read)} m over {F(ImportCurves.Window)} m of road (tightest point {F(radius)} m) under {F(least)} m for {info.Class}{(ramp ? " slip road" : string.Empty)} at {F(kmh)} km/h");
                    }
                }
            }

            // Structures it has. A landmark's deck stands on the landmark's own piers and towers.
            bool shared = m_Em.HasComponent<SharedStructure>(e);
            bool landmarkDeck = m_Em.HasComponent<LandmarkDeck>(e);
            spans.Clear();
            if (m_Em.HasBuffer<RoadBridgeSpan>(e))
            {
                DynamicBuffer<RoadBridgeSpan> buffer = m_Em.GetBuffer<RoadBridgeSpan>(e, isReadOnly: true);
                for (int i = 0; i < buffer.Length; i++) spans.Add(new float2(math.min(buffer[i].T0, buffer[i].T1), math.max(buffer[i].T0, buffer[i].T1)));
            }

            if (shared)
            {
                SharedStructure share = m_Em.GetComponentData<SharedStructure>(e);
                if (!m_Em.Exists(share.Host) || !m_Em.HasComponent<RoadSegment>(share.Host))
                {
                    Report("deck-host-gone", AuditSeverity.Info, id, mid.X, mid.Y, mid.Z, "a deck whose carrying structure no longer exists; " + Describe(s));
                }
            }

            bool hasTunnel = m_Em.HasComponent<RoadTunnel>(e);
            if (hasTunnel)
            {
                RoadTunnel tunnel = m_Em.GetComponentData<RoadTunnel>(e);
                if (tunnel.UnderConstruction) Report("tunnel-under-construction", AuditSeverity.Info, id, mid.X, mid.Y, mid.Z, tunnel.WorksDays + " days of works");
                if (tunnel.ClosedByFire) Report("tunnel-closed-by-fire", AuditSeverity.Info, id, mid.X, mid.Y, mid.Z, tunnel.Fire.ToString());
            }

            if (m_Em.HasComponent<RoadWorks>(e))
            {
                RoadWorks works = m_Em.GetComponentData<RoadWorks>(e);
                Report("road-works", AuditSeverity.Info, id, mid.X, mid.Y, mid.Z, works.Kind + ", " + works.Days + " days" + (works.Phased ? ", phased" : string.Empty));
            }

            // Along it: the ground, the water, what carries it.
            points.Clear();
            surface.Clear();
            carried.Clear();
            AuditGeometry.Sample(curve, length, SampleStep, 3, 24, points);
            float tunnelFrom = UndergroundTunnels.TunnelFrom(m_Em, e);
            m_GroundWatch.Start();
            float above = 0f, below = 0f, drift = 0f;
            int aboveAt = -1, belowAt = -1, wetAt = -1, bareAt = -1, driftAt = -1;
            // A road on the ground is drawn on it, whatever its curve's heights (#1205): only a deck's heights can be off it.
            bool ownHeights = seg.Vertical.Elevates();
            bool inTunnel = false;
            for (int k = 0; k < points.Count; k++)
            {
                float t = (float)k / (points.Count - 1);
                AuditVec p = points[k];
                var xz = new float2(p.X, p.Z);
                float ground = m_Map.HeightAt(xz);
                bool inSpan = false;
                for (int i = 0; i < spans.Count && !inSpan; i++) inSpan = t >= spans[i].x - 1e-3f && t <= spans[i].y + 1e-3f;
                bool high = seg.OnStructureAt(t, ground);
                bool deep = seg.InTunnelAt(t, ground, tunnelFrom);
                inTunnel |= deep;
                bool isCarried = inSpan || high || deep || shared || landmarkDeck;
                carried.Add(isCarried);
                surface.Add(new AuditVec(p.X, seg.Vertical == RoadVerticalMode.FollowTerrain && !isCarried ? ground : p.Y, p.Z));
                if (high && !inSpan && !shared && !landmarkDeck && seg.Vertical.Elevates() && bareAt < 0) bareAt = k;
                if (isCarried) continue;

                float offset = RoadGroundContact.DrawnOffset(ownHeights, p.Y, ground);
                if (!ownHeights && math.abs(p.Y - ground) > drift)
                {
                    drift = math.abs(p.Y - ground);
                    driftAt = k;
                }

                if (offset > above)
                {
                    above = offset;
                    aboveAt = k;
                }

                if (-offset > below)
                {
                    below = -offset;
                    belowAt = k;
                }

                float water = m_Map.WaterSurfaceAt(xz);
                if (wetAt < 0 && !float.IsNaN(water) && water > math.max(ground, p.Y) + 0.3f) wetAt = k;
            }

            m_GroundWatch.Stop();
            string mode = seg.Vertical.ToString();
            if (above > GroundTolerance)
            {
                AuditVec p = points[aboveAt];
                Report("floating-above-ground", AuditSeverity.Warning, id, p.X, p.Y, p.Z, $"{F(above)} m above the ground off any structure; {mode}; {Describe(s)}");
                NoteHeights(s, "floating-above-ground");
            }

            if (below > GroundTolerance)
            {
                AuditVec p = points[belowAt];
                Report("buried-below-ground", AuditSeverity.Warning, id, p.X, p.Y, p.Z, $"{F(below)} m below the ground off any tunnel; {mode}; {Describe(s)}");
                NoteHeights(s, "buried-below-ground");
            }

            if (drift > GroundTolerance)
            {
                // Drawn on the ground all the same; its curve's heights (what its nodes were built at) are off it now.
                AuditVec p = points[driftAt];
                Report("heights-off-ground", AuditSeverity.Info, id, p.X, p.Y, p.Z, $"{F(drift)} m between its curve's height and the ground it is drawn on; {mode}; {Describe(s)}");
                NoteHeights(s, "heights-off-ground");
            }

            if (wetAt >= 0)
            {
                AuditVec p = points[wetAt];
                Report("under-water", AuditSeverity.Error, id, p.X, p.Y, p.Z, $"on the ground under water, no bridge; water at {F(m_Map.WaterSurfaceAt(new float2(p.X, p.Z)))} m; {mode}; {Describe(s)}");
            }

            if (bareAt >= 0)
            {
                AuditVec p = points[bareAt];
                Report("viaduct-without-spans", AuditSeverity.Warning, id, p.X, p.Y, p.Z, $"{RoadEngineering.ViaductFrom} m or more above the ground with no bridge span (no piers); {Describe(s)}");
            }

            if (seg.Vertical.Elevates() && !seg.Vertical.Tunnels() && !landmarkDeck && GroundOverDeck(seg, length, out float covers, out float3 covered))
            {
                Report("deck-under-ground", AuditSeverity.Warning, id, covered.x, covered.y, covered.z, $"the ground lies {F(covers)} m over the road near the end of its bridge; {Describe(s)}");
            }

            if (inTunnel && !hasTunnel)
            {
                Report("tunnel-without-record", AuditSeverity.Info, id, mid.X, mid.Y, mid.Z, "runs in a tunnel with no RoadTunnel (drawn and checked as recommended); " + Describe(s));
            }

            // Grade, of the running surface.
            float grade = AuditGeometry.SteepestGrade(surface, GradeWindow);
            float limit = rail != null ? RailRules.Current.MaxGradeOf(rail)
                : net == TrackNetwork.Tram ? RailRules.Current.Kind(RailKind.LightRail).MaxGrade
                : RoadEngineering.MaxGrade(info.Class, info.Link);
            if (grade > limit + 0.005f && landmarkDeck)
            {
                // A landmark's deck is the real structure's, as surveyed (#1110): its grade is the structure's own, not a build error.
                Report("landmark-deck-grade", AuditSeverity.Info, id, mid.X, mid.Y, mid.Z,
                    $"grade {F(grade * 100f)} % over the {F(limit * 100f)} % built elsewhere: the landmark's own deck; {mode}; {Describe(s)}");
            }
            else if (grade > limit + 0.005f)
            {
                string kind = net != TrackNetwork.Road ? "rail-grade-over-limit" : seg.Vertical == RoadVerticalMode.FollowTerrain ? "grade-over-limit-terrain" : "grade-over-limit";
                Report(kind, kind == "grade-over-limit-terrain" ? AuditSeverity.Info : AuditSeverity.Warning, id, mid.X, mid.Y, mid.Z,
                    $"grade {F(grade * 100f)} % over {F(limit * 100f)} %; {mode}; {Describe(s)}");
            }

            m_Lines.Add(surface, carried, m_SegStart[s], m_SegEnd[s]);
        }

        /// <summary>How far from a bridge's ends the ground over it is looked for, and how often, metres.</summary>
        const float DeckEndReach = 10f, DeckEndStep = 0.5f;

        /// <summary>The ground over a bridge's first or last metres (#1238), where it hides the road: the most it covers it by, and where.</summary>
        bool GroundOverDeck(in RoadSegment seg, float length, out float covers, out float3 at)
        {
            covers = 0f;
            at = default;
            for (float d = DeckEndStep; d <= math.min(DeckEndReach, length * 0.5f); d += DeckEndStep)
            {
                for (int end = 0; end < 2; end++)
                {
                    float t = d / math.max(length, 0.1f);
                    float3 p = seg.Curve.Position(end == 0 ? t : 1f - t);
                    float over = m_Map.HeightAt(p.xz) - p.y - RoadMeshBuilder.AsphaltY;
                    if (over <= covers) continue;
                    covers = over;
                    at = p;
                }
            }

            return covers > 0f;
        }

        // ---------- Nodes ----------

        IEnumerator CheckNodes()
        {
            BuildOsmEnds();
            m_RoadEnds = new FacingEnds();
            var dx = new List<float>(8);
            var dz = new List<float>(8);
            var arms = new List<int>(8);
            var degrees = new int[ManyArms + 2];
            int deadEnds = 0;
            for (int n = 0; n < m_NodeCount; n++)
            {
                if (OutOfTime()) yield return null;
                CheckNode(n, dx, dz, arms, ref deadEnds);
                degrees[Math.Min(m_NodeDegree[n], ManyArms + 1)]++;
            }

            ReportCutRoads();
            CheckTolls();
            m_RoadEnds = null;
            m_OsmEnds = null;
            m_FalseJoins = null;
            m_RefusedEnds = null;
            if (CityImport.Last != null && !JunctionPassWanted) CityImport.Last.OsmPieces = null; // let the pieces go (the junction pass lets them go after its sample, #1188)
            var histogram = new List<string>();
            for (int d = 0; d < degrees.Length; d++) histogram.Add((d == ManyArms + 1 ? ">" + ManyArms : d.ToString(CultureInfo.InvariantCulture)) + ": " + degrees[d]);
            Line("Nodes by arms: " + string.Join(", ", histogram) + $"; dead ends {deadEnds}");
            Line("Acute arms: {0} gores (one-way arms, one in and two out or two in and one out) left alone", m_GoresSkipped);
        }

        /// <summary>
        /// The tolls (#1369): the game's toll barriers and electronic tolls counted against OSM's toll booths and
        /// gantries in the map, as the import kept them (<see cref="CityImportRecord.OsmTolls"/>). Each OSM toll on a
        /// motorway or trunk road with no toll of the game's at its place is a <c>toll-not-imported</c> warning, each
        /// the import left out (a car park's booth on a service road) a <c>toll-left-out</c> note.
        /// </summary>
        void CheckTolls()
        {
            int barriers = 0, gantries = 0;
            for (int n = 0; n < m_NodeCount; n++)
            {
                JunctionSettings s = JunctionEditor.Get(m_Em, m_NodeEntity[n]);
                if (!s.IsToll) continue;
                if (s.Control == IntersectionControl.TollBarrier) barriers++;
                else gantries++;
            }

            IReadOnlyList<OsmToll> tolls = CityImport.Last?.OsmTolls;
            int missing = 0;
            if (tolls != null)
            {
                foreach (OsmToll toll in tolls)
                {
                    if (toll.LeftOut != null)
                    {
                        Report("toll-left-out", AuditSeverity.Info, -1, toll.At.X, 0f, toll.At.Y,
                            $"OSM {AuditTolls.Name(toll.Kind)} (node {toll.Node.ToString(CultureInfo.InvariantCulture)}) {toll.LeftOut}");
                        continue;
                    }

                    // The game's node nearest the toll's place, across the ground.
                    int best = -1;
                    float bestDistance = AuditTolls.Reach;
                    for (int n = 0; n < m_NodeCount; n++)
                    {
                        float d = math.distance(m_NodePos[n].xz, new float2(toll.At.X, toll.At.Y));
                        if (d <= bestDistance)
                        {
                            bestDistance = d;
                            best = n;
                        }
                    }

                    var there = new AuditTolls.There();
                    if (best >= 0)
                    {
                        JunctionSettings s = JunctionEditor.Get(m_Em, m_NodeEntity[best]);
                        there = new AuditTolls.There
                        {
                            Node = true, VehicleArms = Commands.JunctionArms.VehicleArms(m_Em, m_NodeEntity[best]), Override = s.Override, Control = s.Control,
                        };
                    }

                    string why = AuditTolls.Missing(toll, there);
                    if (why == null) continue;
                    missing++;
                    float y = best >= 0 ? m_NodePos[best].y : 0f;
                    Report("toll-not-imported", AuditSeverity.Warning, best >= 0 ? m_NodeEntity[best].Index : -1, toll.At.X, y, toll.At.Y, why);
                }
            }

            Line(tolls != null
                ? AuditTolls.Summary(tolls, barriers, gantries, missing)
                : string.Format(CultureInfo.InvariantCulture, "Tolls (#1369): the game has {0} toll barriers and {1} electronic tolls; OSM's not known (no import this session)", barriers, gantries));
        }

        /// <summary>Whether a node's arms make a gore (#1240): three one-way car roads, one in and two out, or two in and one out.</summary>
        bool IsGore(Entity node, List<int> arms)
        {
            var shape = new JunctionArm[arms.Count];
            for (int i = 0; i < arms.Count; i++)
            {
                int s = arms[i];
                if (m_SegNet[s] != TrackNetwork.Road) continue;
                bool endsHere = m_Seg[s].End == node;
                shape[i] = new JunctionArm(endsHere ? m_SegLanesAhead[s] : m_SegLanesBack[s], endsHere ? m_SegLanesBack[s] : m_SegLanesAhead[s]);
            }

            return JunctionCoverage.IsGore(shape);
        }

        /// <summary>The OSM pieces' places, a few points each, and which are slip roads (#1240).</summary>
        void BuildOsmLinks()
        {
            IReadOnlyList<OsmStreetPiece> pieces = CityImport.Last?.OsmPieces;
            if (pieces == null) return;
            m_OsmLinks = new AuditPointGrid(20f);
            m_OsmPieceLink = new bool[pieces.Count];
            for (int i = 0; i < pieces.Count; i++)
            {
                OsmStreetPiece p = pieces[i];
                if (p.Profile == null || p.Profile.Rail != null) continue;
                m_OsmPieceLink[i] = IsMotorwayLink(p.Profile.Highway);
                for (int k = 1; k <= 4; k++)
                {
                    PieceAt(p, k / 5f, true, out float x, out float z, out float hx, out float hz);
                    m_OsmLinks.Add(x, z, hx, hz, i);
                }
            }
        }

        /// <summary>
        /// Whether a segment is a motorway or trunk road's slip road, by the OSM piece nearest its middle (its <c>highway</c>
        /// tag ends in <c>_link</c>); null when no OSM piece is near or none are known.
        /// </summary>
        bool? SegmentIsLink(int s)
        {
            if (m_OsmLinks == null || float.IsNaN(m_MidX[s])) return null;
            int piece = m_OsmLinks.Nearest(m_MidX[s], m_MidZ[s], OsmLinkReach);
            return piece < 0 ? (bool?)null : m_OsmPieceLink[piece];
        }

        void BuildOsmEnds()
        {
            IReadOnlyList<OsmStreetPiece> pieces = CityImport.Last?.OsmPieces;
            if (pieces == null) return;
            m_OsmEnds = new AuditEnds<bool>();
            m_FalseJoins = new FalseJoins();
            foreach (OsmStreetPiece piece in pieces)
            {
                m_FalseJoins.Add(piece);
                m_OsmEnds.Add(piece.A.X, piece.A.Y, true);
                m_OsmEnds.Add(piece.D.X, piece.D.Y, true);
            }

            m_RefusedEnds = new AuditEnds<string>();
            foreach (Commands.StreetRefusal r in CityImport.Last.Refusals)
            {
                string reason = r.First != RoadPlan.Problem.None ? r.First.ToString() : r.Last.ToString();
                m_RefusedEnds.Add(r.AX, r.AZ, reason);
                m_RefusedEnds.Add(r.DX, r.DZ, reason);
            }
        }

        /// <summary>How many OSM piece ends lie within about a metre and a half of a point; -1 when the pieces are not known.</summary>
        int OsmEndsNear(float x, float z) => m_OsmEnds == null ? -1 : m_OsmEnds.CountNear(x, z);

        void CheckNode(int n, List<float> dx, List<float> dz, List<int> arms, ref int deadEnds)
        {
            Entity e = m_NodeEntity[n];
            float3 p = m_NodePos[n];
            int id = e.Index;
            arms.Clear();
            dx.Clear();
            dz.Clear();
            if (m_Em.HasBuffer<NodeSegment>(e))
            {
                DynamicBuffer<NodeSegment> buffer = m_Em.GetBuffer<NodeSegment>(e, isReadOnly: true);
                for (int i = 0; i < buffer.Length; i++)
                {
                    int s = SegmentOf(buffer[i].Segment);
                    if (s < 0 || (m_Seg[s].Start != e && m_Seg[s].End != e))
                    {
                        Report("node-lists-foreign-segment", AuditSeverity.Error, id, p.x, p.y, p.z, "arm " + buffer[i].Segment + " does not end here");
                        continue;
                    }

                    arms.Add(s);
                    AuditCurve c = Curve(m_Seg[s].Curve);
                    float x, z;
                    if (m_Seg[s].Start == e) c.StartDirectionXZ(out x, out z);
                    else c.EndDirectionXZ(out x, out z);
                    dx.Add(x);
                    dz.Add(z);
                }
            }

            int degree = arms.Count;
            m_NodeDegree[n] = degree;
            if (m_NodeRefs[n] != degree)
            {
                Report("node-arms-mismatch", AuditSeverity.Error, id, p.x, p.y, p.z, $"{m_NodeRefs[n]} segment ends name it, its list has {degree}");
            }

            if (degree == 0)
            {
                Report("orphan-node", AuditSeverity.Warning, id, p.x, p.y, p.z, "no segments");
                return;
            }

            if (degree == 1)
            {
                deadEnds++;
                DeadEnd(n, arms[0], dx[0], dz[0]);
                return;
            }

            if (degree > ManyArms)
            {
                Report("many-arms", AuditSeverity.Warning, id, p.x, p.y, p.z, degree + " arms");
            }

            if (m_FalseJoins != null && m_FalseJoins.At(p.x, p.z, dx, dz, out long upper))
            {
                Report("joined-not-in-osm", AuditSeverity.Warning, id, p.x, p.y, p.z, $"{degree} arms join two streets OSM has cross on two levels, way {upper} on top; {Describe(arms[0])}");
            }

            float least = AuditGeometry.MinArmAngle(dx, dz);
            if (least < AcuteArms && IsGore(e, arms))
            {
                m_GoresSkipped++; // a diverge or merge: its arms meet at a sharp angle by design (#1240)
            }
            else if (least < AcuteArms)
            {
                Report("acute-arms", AuditSeverity.Warning, id, p.x, p.y, p.z, $"{F(least)} degrees between two of its {degree} arms");
            }

            if (degree == 2)
            {
                float turn = AuditGeometry.Deflection(dx[0], dz[0], dx[1], dz[1]);
                bool rails = m_SegNet[arms[0]] == TrackNetwork.Rail && m_SegNet[arms[1]] == TrackNetwork.Rail;
                bool roads = m_SegNet[arms[0]] == TrackNetwork.Road && m_SegNet[arms[1]] == TrackNetwork.Road;
                if (rails && turn > RailKink) Report("rail-kink", AuditSeverity.Warning, id, p.x, p.y, p.z, $"the track turns {F(turn)} degrees at a node; {Describe(arms[0])}");
                else if (roads && turn > RoadKink) Report("road-kink", AuditSeverity.Info, id, p.x, p.y, p.z, $"the road turns {F(turn)} degrees at a node; {Describe(arms[0])}");
            }

            CheckRailNode(n, arms);
        }

        /// <summary>Roads cut in two (#1238, <see cref="FacingEnds"/>): the gap between two ends that point at each other.</summary>
        void ReportCutRoads()
        {
            foreach ((FacingEnds.End a, FacingEnds.End b, float gap) in m_RoadEnds.Pairs())
            {
                int other = m_NodeEntity[b.Id].Index;
                bool osm = OsmEndsNear(a.X, a.Z) == 1 && OsmEndsNear(b.X, b.Z) == 1;
                Report("road-cut-in-two", AuditSeverity.Warning, m_NodeEntity[a.Id].Index, (a.X + b.X) * 0.5f, m_NodePos[a.Id].y, (a.Z + b.Z) * 0.5f,
                    $"two road ends point at each other {F(gap)} m apart, nodes {m_NodeEntity[a.Id].Index} and {other}" +
                    (osm ? "; OSM's pieces end there too: look for a road between them of a class the import left out" : string.Empty));
            }
        }

        void DeadEnd(int n, int arm, float intoX, float intoZ)
        {
            float3 p = m_NodePos[n];
            int id = m_NodeEntity[n].Index;
            float2 min = m_Map.Definition.Min, max = m_Map.Definition.Max;
            string what = Describe(arm);
            bool edge = p.x - min.x < MapEdge || max.x - p.x < MapEdge || p.z - min.y < MapEdge || max.y - p.z < MapEdge;
            if (!edge && m_SegNet[arm] == TrackNetwork.Road)
            {
                CrossSection section = SegmentCrossSection.Read(m_Em, m_SegEntity[arm]);
                int forward = section.Count(LaneType.Driving, LaneDirection.Forward), backward = section.Count(LaneType.Driving, LaneDirection.Backward);
                bool starts = m_Seg[arm].Start == m_NodeEntity[n];
                m_RoadEnds.Add(new FacingEnds.End
                {
                    Id = n, X = p.x, Z = p.z, OnX = -intoX, OnZ = -intoZ, Arrives = (starts ? backward : forward) > 0, Leaves = (starts ? forward : backward) > 0,
                });
            }

            int osm = edge ? 0 : OsmEndsNear(p.x, p.z);
            string refused = null;
            int refusedEnds = edge || m_RefusedEnds == null || !m_RefusedEnds.TryNear(p.x, p.z, out refused) ? 0 : m_RefusedEnds.CountNear(p.x, p.z);
            switch (AuditDeadEnds.Classify(edge, osm, refusedEnds))
            {
                case DeadEndKind.MapEdge:
                    Report("dead-end-map-edge", AuditSeverity.Info, id, p.x, p.y, p.z, what);
                    break;
                case DeadEndKind.Refused:
                    // The import refused the piece that goes on (#1211): its own import-refused-* warning says why.
                    Report("dead-end-refused", AuditSeverity.Warning, id, p.x, p.y, p.z, $"OSM has {osm} piece ends here; the piece on was refused ({refused}); {what}");
                    break;
                case DeadEndKind.LostJoin:
                    Report("dead-end-lost-join", AuditSeverity.Warning, id, p.x, p.y, p.z, $"OSM has {osm} piece ends here, the game one arm; {what}");
                    break;
                default:
                    Report(m_SegNet[arm] == TrackNetwork.Rail ? "dead-end-rail" : "dead-end", AuditSeverity.Info, id, p.x, p.y, p.z,
                        AuditDeadEnds.OsmNote(osm, Core.Terrain.Import.RealMapHighways.Current?.Kinds) + what);
                    break;
            }
        }

        /// <summary>Railways meeting at a node: gauges that cannot run on, electrification and power changes, and level crossings their kind forbids.</summary>
        void CheckRailNode(int n, List<int> arms)
        {
            float3 p = m_NodePos[n];
            int id = m_NodeEntity[n].Index;
            bool gauge = false, electric = false, power = false, kind = false, forbidden = false, roadArm = false;
            RailCrossSection noCrossing = null;
            for (int i = 0; i < arms.Count; i++)
            {
                int a = arms[i];
                if (m_SegNet[a] != TrackNetwork.Rail)
                {
                    roadArm = true;
                    continue;
                }

                RailCrossSection ra = m_SegRail[a];
                if (ra != null && !ra.AllowsLevelCrossings) noCrossing = ra;
                for (int j = i + 1; j < arms.Count; j++)
                {
                    int b = arms[j];
                    if (m_SegNet[b] != TrackNetwork.Rail) continue;
                    RailCrossSection rb = m_SegRail[b];
                    if (ra == null || rb == null) continue; // a gauge changer joins two gauges by design
                    gauge |= !ra.SharesGauge(rb);
                    electric |= ra.Electrification != rb.Electrification;
                    power |= ra.Electrification != Electrification.None && rb.Electrification != Electrification.None && !ra.Power.Equals(rb.Power);
                    kind |= ra.Kind != rb.Kind;
                }
            }

            forbidden = noCrossing != null && roadArm;
            string list = string.Empty;
            if (gauge || electric || power || kind || forbidden)
            {
                var names = new List<string>();
                foreach (int a in arms) names.Add(Describe(a) + (m_SegRail[a] != null ? $" ({m_SegRail[a].GaugeMm} mm, {m_SegRail[a].Electrification}, {m_SegRail[a].Power})" : string.Empty));
                list = string.Join(" | ", names);
            }

            if (gauge) Report("rail-gauge-mismatch", AuditSeverity.Warning, id, p.x, p.y, p.z, list);
            if (electric) Report("rail-electrification-change", AuditSeverity.Info, id, p.x, p.y, p.z, list);
            if (power) Report("rail-power-change", AuditSeverity.Info, id, p.x, p.y, p.z, list);
            if (kind) Report("rail-kind-change", AuditSeverity.Info, id, p.x, p.y, p.z, list);
            if (forbidden) Report("level-crossing-forbidden", AuditSeverity.Warning, id, p.x, p.y, p.z, $"a {noCrossing.Kind} line ({noCrossing.Electrification}) meets a road on the level; {list}");
        }

        // ---------- Duplicates and crossings ----------

        void CheckDuplicates()
        {
            foreach ((int a, int b) in DuplicateSegments.Find(m_SegStart, m_SegEnd, m_MidX, m_MidZ, 2f))
            {
                RoadSegment seg = m_Seg[a];
                float3 mid = seg.Curve.Position(0.5f);
                Report("duplicate-segment", AuditSeverity.Error, m_SegEntity[a].Index, mid.x, mid.y, mid.z,
                    $"runs along segment {m_SegEntity[b].Index} between the same nodes; {Describe(a)} / {Describe(b)}");
            }
        }

        IEnumerator CheckCrossings()
        {
            var finder = new CrossingFinder(m_Lines, CrossingCell);
            Debug.Log(LogPrefix + $"crossings: {finder.CellCount} squares of {CrossingCell} m, {m_Lines.PointCount} points");
            var found = new List<AuditCrossing>();
            int level = 0, tight = 0;
            int nextLog = 0;
            while (true)
            {
                bool done = finder.Step(500, found);
                foreach (AuditCrossing c in found)
                {
                    int lower = c.YA <= c.YB ? c.A : c.B;
                    CrossingVerdict verdict = CrossingFinder.Judge(c, LevelGap, m_SegClearance[lower] + RoadEngineering.DeckDepth);
                    if (verdict == CrossingVerdict.Fine) continue;
                    string detail = $"segments {m_SegEntity[c.A].Index} ({Describe(c.A)}{(c.CarriedA ? ", carried" : string.Empty)}) at {F(c.YA)} m and " +
                                    $"{m_SegEntity[c.B].Index} ({Describe(c.B)}{(c.CarriedB ? ", carried" : string.Empty)}) at {F(c.YB)} m";
                    float y = math.max(c.YA, c.YB);
                    if (verdict == CrossingVerdict.Level)
                    {
                        level++;
                        bool path = (m_SegNet[c.A] == TrackNetwork.Road && m_SegClass[c.A] == RoadClass.Footway) ||
                                    (m_SegNet[c.B] == TrackNetwork.Road && m_SegClass[c.B] == RoadClass.Footway);
                        Report(path ? "crossing-no-node-path" : "crossing-no-node", path ? AuditSeverity.Warning : AuditSeverity.Error,
                            m_SegEntity[c.A].Index, c.X, y, c.Z, "cross on the level with no junction: " + detail);
                    }
                    else
                    {
                        tight++;
                        Report("crossing-too-close", AuditSeverity.Warning, m_SegEntity[c.A].Index, c.X, y, c.Z,
                            $"{F(c.Gap)} m apart, the lower needs {F(m_SegClearance[lower] + RoadEngineering.DeckDepth)} m: " + detail);
                    }
                }

                found.Clear();
                if (done) break;
                if (finder.CellsDone >= nextLog)
                {
                    nextLog = finder.CellsDone + finder.CellCount / 10 + 1;
                    Debug.Log(LogPrefix + $"crossings: {finder.CellsDone} of {finder.CellCount} squares, {finder.PairsTested} pairs, {level + tight} found");
                }

                if (OutOfTime()) yield return null;
            }

            Line("Crossings without a node: {0} on the level, {1} too close to pass ({2} pairs compared)", level, tight, finder.PairsTested);
            m_Lines = null; // let the points go
        }

        // ---------- What the import refused ----------

        void CheckRefusals()
        {
            CityImportRecord record = CityImport.Last;
            if (record == null)
            {
                Line("Import: none ran in this game");
                return;
            }

            Line("Import: {0}; {1:0.0} min; {2} OSM pieces from {3} ways ({4} ways left out, {5} junctions merged)",
                record.Done ? "done" : "NOT DONE", ((record.Done ? record.FinishedAt : Time.realtimeSinceStartup) - record.StartedAt) / 60f,
                record.Pieces, record.Ways, record.SkippedWays, record.MergedJunctions);
            Line("  {0} pieces built ({1} segments), {2} refused, {3} rail system links; landmark decks: {4} ways left out, {5} cut, {6} joined",
                record.StreetsBuilt, record.Segments, record.StreetsRefused, record.SystemLinks, record.DecksDropped, record.DecksCut, record.DecksJoined);
            Line("  {0} buildings; {1} transport lines opened, {2} could not run", record.Buildings, record.LinesOpened, record.LinesRefused);
            foreach (Core.Transit.LeftOutLine left in record.LinesLeftOut) Line("  line {0} could not run: {1}", Core.Transit.RealLines.NameOf(left.Line), left.Reason); // #1327
            foreach (string problem in record.Problems) Line("  problem: " + problem);

            foreach (Commands.StreetRefusal r in record.Refusals)
            {
                float x = (r.AX + r.DX) * 0.5f, z = (r.AZ + r.DZ) * 0.5f;
                float y = m_Map.HeightAt(new float2(x, z));
                string reason = r.First != RoadPlan.Problem.None ? r.First.ToString() : r.Last.ToString();
                Report("import-refused-" + reason.ToLowerInvariant(), AuditSeverity.Warning, -1, x, y, z,
                    string.Format(CultureInfo.InvariantCulture, "way {0} ({1}{2}{3}), {4:0} m from ({5:0},{6:0}) to ({7:0},{8:0}); first: {9}{10}; last: {11}{12}",
                        r.WayId, r.What, r.Bridge ? ", bridge" : string.Empty, r.Tunnel ? ", tunnel" : string.Empty, r.Length, r.AX, r.AZ, r.DX, r.DZ,
                        r.First, r.FirstDetail != null ? " (" + r.FirstDetail + ")" : string.Empty, r.Last, r.LastDetail != null ? " (" + r.LastDetail + ")" : string.Empty));
            }

            // Built as mapped over a limit (#1245, #1238): a warning, the piece stands.
            foreach (Commands.StreetRefusal r in record.OverLimit)
            {
                float x = (r.AX + r.DX) * 0.5f, z = (r.AZ + r.DZ) * 0.5f;
                Report("import-built-over-limit", AuditSeverity.Warning, -1, x, m_Map.HeightAt(new float2(x, z)), z,
                    string.Format(CultureInfo.InvariantCulture, "way {0} ({1}{2}{3}), {4:0} m from ({5:0},{6:0}) to ({7:0},{8:0}); {9} ({10})",
                        r.WayId, r.What, r.Bridge ? ", bridge" : string.Empty, r.Tunnel ? ", tunnel" : string.Empty, r.Length, r.AX, r.AZ, r.DX, r.DZ,
                        r.First, r.FirstDetail ?? "?"));
            }

            // A node a refused piece left with car arms on one side only (#1245), at the node.
            foreach (Commands.StreetRefusal r in record.Gaps)
            {
                Report("import-gap", AuditSeverity.Warning, -1, r.AX, m_Map.HeightAt(new float2(r.AX, r.AZ)), r.AZ,
                    string.Format(CultureInfo.InvariantCulture, "way {0} ({1}), {2:0} m from ({3:0},{4:0}) to ({5:0},{6:0}) refused; {7}",
                        r.WayId, r.What, r.Length, r.AX, r.AZ, r.DX, r.DZ, r.FirstDetail ?? "?"));
            }

            if (record.Refusals.Count < record.StreetsRefused)
            {
                Line("  {0} refusals have no details (refused before the audit kept them)", record.StreetsRefused - record.Refusals.Count);
            }
        }

        void NetworkSummary()
        {
            var nets = new int[3];
            for (int s = 0; s < m_SegmentCount; s++) nets[(int)m_SegNet[s]]++;
            Line("Network: {0} nodes, {1} segments ({2} road, {3} tram track, {4} railway)", m_NodeCount, m_SegmentCount, nets[0], nets[1], nets[2]);
            double total = 0;
            foreach (KeyValuePair<string, double> k in m_Metres) total += k.Value;
            Line("Length: {0:0.0} km in all", total / 1000.0);
            foreach (KeyValuePair<string, double> k in m_Metres) Line("  {0,-24} {1,10:0.0} km", k.Key, k.Value / 1000.0);
        }
    }
}
