using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Rendering;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The conductor rail of third-rail track (#1150, <see cref="OverheadWires.ThirdRail"/>):
    /// a rail beside one running rail of each track on insulators, with a cover
    /// board over its outer side, on the side away from the next track. It
    /// stops short of every junction (the shoe would foul the switch blades and
    /// the frog), the rail bent down into a ramp at each end of the gap so the
    /// shoe lifts on and off smoothly. Track with a return rail (four-rail
    /// systems) has a fourth rail midway between its running rails, gapped the
    /// same way. Track for rubber-tyred trains (#1189) has instead a rolling
    /// track for the tyres outside each running rail and a guide bar on
    /// insulators outside that, both broken at junctions the same way. Where the layout lies is
    /// <see cref="ThirdRailLayout"/>; this only draws it. Display only; rebuilt
    /// when the roads or the ground change.
    /// </summary>
    public sealed class ThirdRailPresenter : MonoBehaviour
    {
        /// <summary>Top of the running rails above the strip they lie on, as the track is drawn (<c>RoadMeshBuilder</c>), metres.</summary>
        const float RunningRailTop = 0.16f;

        /// <summary>Distance between the boxes a rail is drawn in along its length, metres; shorter along a ramp.</summary>
        const float Step = 2f, RampStep = 0.3f;

        const int Rail = 0, Insulator = 1, Cover = 2, Jumper = 3, Fence = 4, Buckets = 5;

        readonly UtilityMeshBuilder m_Builder = new UtilityMeshBuilder(Buckets);
        readonly Material[] m_Materials = new Material[Buckets];
        Mesh m_Mesh;
        uint m_BuiltVersion = uint.MaxValue;
        int m_BuiltOpenings; // the movable spans that were open (#1765)
        readonly GroundWatch m_Ground = new GroundWatch();
        LaneNetwork m_BuiltLanes;

        /// <summary>The platforms the rail was laid beside (#1177: the away-from-platform side), as <see cref="OpenSquare.Presentation.Transport.TransportView.PlatformVersion"/> counts them.</summary>
        int m_BuiltPlatforms = -1;

        /// <summary>Waits for the lanes to follow a road edit before the rail is laid again (issue #1124).</summary>
        readonly LaneLag m_LaneLag = new LaneLag();

        void Awake()
        {
            m_Mesh = new Mesh { name = "Third rail" };
            m_Mesh.MarkDynamic();
            m_Materials[Rail] = CityMaterials.Lit(new Color(0.46f, 0.40f, 0.36f));
            m_Materials[Insulator] = CityMaterials.Lit(new Color(0.78f, 0.77f, 0.72f));
            m_Materials[Cover] = CityMaterials.Lit(new Color(0.20f, 0.16f, 0.12f));
            m_Materials[Jumper] = CityMaterials.Lit(new Color(0.08f, 0.08f, 0.09f));
            m_Materials[Fence] = CityMaterials.Lit(new Color(0.42f, 0.44f, 0.46f));
        }

        void OnDestroy() => Destroy(m_Mesh);

        void LateUpdate()
        {
            using var timing = DrawTimings.Measure(DrawTimings.ThirdRail);
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated || !MapSession.HasMap)
            {
                return;
            }

            EntityManager em = world.EntityManager;
            uint version = RoadNetworkEditor.GetVersion(em);
            TerrainMap map = MapSession.Current;
            // The gaps follow the lanes' switches, which lag a road edit by a tick (#1150).
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            // A road edit builds once, when its lanes have followed it, not again a tick later (issue #1124).
            bool build = m_LaneLag.ShouldBuild(version != m_BuiltVersion, lanes?.Network != m_BuiltLanes,
                lanes?.Network != null && lanes.Network.RoadVersion != version, Time.frameCount) || m_Ground.Moved(map) // the ground, where it was read (issue #1028)
                || m_BuiltOpenings != MovableOpenings.Stamp
                || m_BuiltPlatforms != OpenSquare.Presentation.Transport.TransportView.PlatformVersion; // a station's platforms, which a rail may keep away from (#1177)
            // Every road at once: that waits for a city import's last batch of streets (issue #1100).
            if (build && !OpenSquare.Simulation.Roads.RoadImport.Holding(em))
            {
                m_BuiltVersion = version;
                m_BuiltOpenings = MovableOpenings.Stamp;
                m_Builder.LeaveOut = MovableOpenings.Any ? MovableOpenings.Covers : null;
                m_BuiltLanes = lanes?.Network;
                m_BuiltPlatforms = OpenSquare.Presentation.Transport.TransportView.PlatformVersion;
                using (m_Ground.Watching(map)) Rebuild(em, lanes);
            }

            if (m_Mesh.subMeshCount < Buckets) return;
            for (int b = 0; b < Buckets; b++)
            {
                if (m_Mesh.GetSubMesh(b).indexCount > 0) Graphics.RenderMesh(new RenderParams(m_Materials[b]), m_Mesh, b, Matrix4x4.identity);
            }
        }

        void Rebuild(EntityManager em, LaneNetworkSingleton lanes)
        {
            m_Builder.Clear();
            Dictionary<Entity, float> switches = SwitchLengths(lanes);
            using EntityQuery query = em.CreateEntityQuery(typeof(RoadSegment));
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<RoadSegment> segments = query.ToComponentDataArray<RoadSegment>(Allocator.Temp);
            var sections = new CrossSection[entities.Length];
            var powered = new HashSet<Entity>();
            var nodes = new Nodes { Railway = new HashSet<Entity>(), Footways = new HashSet<Entity>() };
            for (int i = 0; i < entities.Length; i++)
            {
                CrossSection s = SegmentCrossSection.Read(em, entities[i]);
                if (s == null) continue;
                if (s.Network == TrackNetwork.Rail) nodes.Railway.Add(entities[i]);
                else if (RailSections.IsFootway(s)) nodes.Footways.Add(entities[i]); // a path across the track gaps the rail only a little (#1150)
                if (s.Network == TrackNetwork.Rail && (s.Overhead & OverheadWires.ThirdRail) != 0)
                {
                    sections[i] = s;
                    powered.Add(entities[i]);
                }
            }

            for (int i = 0; i < entities.Length; i++)
            {
                if (sections[i] == null) continue;
                float gapStart = HalfGap(em, segments[i].Start, entities[i], powered, switches, nodes);
                float gapEnd = HalfGap(em, segments[i].End, entities[i], powered, switches, nodes);
                AddSegment(sections[i], segments[i].TrimmedCurve, gapStart, gapEnd);
                AddFence(sections[i], segments[i], KeptBridges.Of(em, entities[i]), UndergroundTunnels.TunnelFrom(em, entities[i]), gapStart, gapEnd);
            }

            m_Builder.ToMesh(m_Mesh);
        }

        /// <summary>The length of the longest switch at each node, toe to frog end, metres (#1150): from the lane network's track turns.</summary>
        static Dictionary<Entity, float> SwitchLengths(LaneNetworkSingleton lanes)
        {
            var longest = new Dictionary<Entity, float>();
            if (lanes?.Network == null || lanes.Nodes == null) return longest;
            NetJunction[] junctions = lanes.Network.Junctions;
            foreach (NetTurn turn in lanes.Network.Turns)
            {
                SwitchSize? size = RailSwitches.Of(turn.SwitchSize);
                if (size == null || turn.Junction < 0 || turn.Junction >= junctions.Length) continue;
                int node = junctions[turn.Junction].Node;
                if (node < 0 || node >= lanes.Nodes.Length) continue;
                longest.TryGetValue(lanes.Nodes[node], out float current);
                if (size.Value.Length > current) longest[lanes.Nodes[node]] = size.Value.Length;
            }

            return longest;
        }

        /// <summary>Whether the conductor rail of <paramref name="segment"/> lies on another side, or has another contact, than that of <paramref name="next"/>, which meets it at <paramref name="node"/> (#1177).</summary>
        static bool RailChanges(EntityManager em, Entity segment, Entity next, Entity node)
        {
            CrossSection a = SegmentCrossSection.Read(em, segment), b = SegmentCrossSection.Read(em, next);
            if (a == null || b == null) return false;
            RoadSegment sa = em.GetComponentData<RoadSegment>(segment), sb = em.GetComponentData<RoadSegment>(next);
            // Drawn the same way when one ends where the other starts.
            bool sameWay = (sa.End == node) == (sb.Start == node);
            return ThirdRailChoices.ChangesAt(ThirdRailChoices.DrawnSide(a), ThirdRailChoices.Contact(a), ThirdRailChoices.DrawnSide(b), ThirdRailChoices.Contact(b), sameWay);
        }

        /// <summary>Which segments are railway and which footpaths, for telling a junction from a foot crossing (#1150).</summary>
        struct Nodes
        {
            public HashSet<Entity> Railway, Footways;
        }

        /// <summary>
        /// The gap at one end of a segment: none where the track runs straight on into other third-rail track, or ends;
        /// a short one where only footpaths cross it there (#1150); the switch's size where it has one.
        /// </summary>
        static float HalfGap(EntityManager em, Entity node, Entity segment, HashSet<Entity> powered, Dictionary<Entity, float> switches, in Nodes kinds)
        {
            if (node == Entity.Null || !em.HasBuffer<NodeSegment>(node)) return 0f;
            DynamicBuffer<NodeSegment> at = em.GetBuffer<NodeSegment>(node, isReadOnly: true);
            int railway = 0, others = 0;
            bool footways = true;
            Entity next = Entity.Null;
            for (int k = 0; k < at.Length; k++)
            {
                Entity s = at[k].Segment;
                if (kinds.Railway.Contains(s))
                {
                    railway++;
                    if (s != segment) next = s;
                    continue;
                }

                others++;
                footways &= kinds.Footways.Contains(s);
            }

            bool runsOn = railway == 2 && next != Entity.Null && powered.Contains(next);
            // Where the line runs straight on but its conductor rail moves to another side or contact (#1177), a short ramped gap.
            if (runsOn && others == 0 && RailChanges(em, segment, next, node)) return ThirdRailLayout.SideChangeHalfGap;
            switches.TryGetValue(node, out float switchLength);
            return ThirdRailLayout.HalfGapAt(railway, others, runsOn, footways, switchLength);
        }

        /// <summary>
        /// The platforms beside one track of a segment (#1177), from the platform sections laid now: metres along the segment
        /// where each lies, and its side of the track (-1 left, +1 right). A platform counts for the track nearest it on its
        /// side, no other track between them, within <see cref="OpenSquare.Core.Assets.ModelMotion"/>'s reach of a platform.
        /// </summary>
        static List<(float from, float to, int side)> PlatformsBeside(in Bezier3 curve, float length, float centre, List<float> tracks)
        {
            var result = new List<(float, float, int)>();
            IReadOnlyList<(float x, float z)> middles = OpenSquare.Presentation.Transport.TransportView.PlatformMiddles;
            for (int i = 0; i < middles.Count; i++)
            {
                var p = new float3(middles[i].x, 0f, middles[i].z);
                float t = curve.ClosestT(p);
                float3 at = curve.Position(t);
                float3 offset = p - at;
                offset.y = 0f;
                float across = math.dot(offset, curve.Right(t));
                // Beyond either end of the segment: another segment's platform.
                if (math.lengthsq(offset) > across * across + 4f) continue;
                float d = across - centre;
                float away = math.abs(d);
                if (away < OpenSquare.Core.Assets.ModelMotion.PlatformNearMetres || away > OpenSquare.Core.Assets.ModelMotion.PlatformFarMetres) continue;
                bool between = false;
                foreach (float other in tracks)
                {
                    if (other != centre && (other - centre) * (other - across) < 0f) between = true;
                }

                if (between) continue;
                float along = t * length;
                float half = (float)OpenSquare.Core.Transport.StationPlatforms.SectionMetres * 0.5f;
                result.Add((along - half, along + half, d > 0f ? 1 : -1));
            }

            return result;
        }

        void AddSegment(CrossSection section, in Bezier3 curve, float gapStart, float gapEnd)
        {
            float length = curve.Length();
            List<ThirdRailPiece> pieces = ThirdRailLayout.Pieces(length, gapStart, gapEnd);
            if (pieces.Count == 0) return;

            // A single or middle track has its rail on the same side of the line wherever the segment is stored: the right of the way
            // the line runs east (then north), so a through line does not change sides at each node.
            float3 chord = curve.D - curve.A;
            int fallback = chord.x > 0f || (chord.x == 0f && chord.z >= 0f) ? 1 : -1;
            RailCrossSection kind = RailSections.RailOf(section);
            bool rubberTyred = kind != null && kind.RubberTyred;
            // Which side of the track the conductor rail lies and how the shoes touch it (#1177): the stretch's own choice, else
            // its kind's rule; the inner side only where the tracks leave room for it.
            ThirdRailContact contact = ThirdRailChoices.Contact(section);
            ThirdRailPlacement placement = ThirdRailChoices.DrawnSide(section);
            float railOffset = ThirdRailLayout.RailOffset(section.TrackGaugeMm, contact);
            List<float> tracks = placement == ThirdRailPlacement.AwayFromPlatform ? ThirdRailChoices.TrackOffsets(section) : null;
            for (int lane = 0; lane < section.Lanes.Count; lane++)
            {
                if (section.Lanes[lane].Type != LaneType.Rail) continue;
                float centre = section.LaneOffset(lane);
                if (rubberTyred)
                {
                    // Rubber-tyred track (#1189): pistes and guide bars both sides; the guide bars carry the current, so no conductor rail.
                    foreach (ThirdRailPiece piece in ThirdRailLayout.RubberTyredPieces(length, gapStart, gapEnd))
                    {
                        for (int s = -1; s <= 1; s += 2) AddRubberTyred(curve, length, piece, centre, s);
                    }

                    int barSide = ThirdRailLayout.Side(centre, fallback);
                    foreach ((float from, float to) span in ThirdRailLayout.JumperSpans(length, gapStart, gapEnd)) AddJumper(curve, length, span, centre + barSide * ThirdRailLayout.GuideBarOffset);
                    continue;
                }

                int side = ThirdRailLayout.Side(centre, fallback, placement);
                if (placement == ThirdRailPlacement.AwayFromPlatform)
                {
                    // Along a platform the rail moves to the side away from it, through a ramped gap at each change (#1177).
                    side = ThirdRailLayout.Side(centre, fallback);
                    List<ThirdRailLayout.SidedPiece> sided = ThirdRailLayout.AwayFromPlatforms(pieces, side, PlatformsBeside(curve, length, centre, tracks));
                    foreach (ThirdRailLayout.SidedPiece p in sided) AddPiece(curve, length, p.Piece, centre + p.Side * railOffset, p.Side, contact);
                    // The jumpers at the junction gaps run from the rail's side at each end.
                    int first = sided.Count > 0 ? sided[0].Side : side, last = sided.Count > 0 ? sided[sided.Count - 1].Side : side;
                    foreach ((float from, float to) span in ThirdRailLayout.JumperSpans(length, gapStart, gapEnd))
                    {
                        int at = span.from <= 0f ? first : last;
                        AddJumper(curve, length, span, centre + at * railOffset);
                    }
                }
                else
                {
                    foreach (ThirdRailPiece piece in pieces) AddPiece(curve, length, piece, centre + side * railOffset, side, contact);
                    foreach ((float from, float to) span in ThirdRailLayout.JumperSpans(length, gapStart, gapEnd)) AddJumper(curve, length, span, centre + side * railOffset);
                }

                if (!section.HasReturnRail) continue;
                // A four-rail system (#1150): the return rail midway between the running rails, gapped and ramped as the conductor rail is.
                foreach (ThirdRailPiece piece in ThirdRailLayout.ReturnRailPieces(length, gapStart, gapEnd)) AddReturnRail(curve, length, piece, centre + ThirdRailLayout.ReturnRailOffset);
            }
        }

        /// <summary>
        /// The fourth rail along one piece (#1150): a bare rail on insulators midway between the running rails, a little
        /// lower than the conductor rail and with no cover board, bent down into a ramp at each gap like the conductor rail.
        /// </summary>
        void AddReturnRail(in Bezier3 curve, float length, in ThirdRailPiece piece, float across)
        {
            float top = RunningRailTop + ThirdRailLayout.ReturnRailTopAboveRunningRail;
            float at = piece.From;
            while (at < piece.To - 1e-3f)
            {
                bool ramp = ThirdRailLayout.Drop(piece, at) > 0f || ThirdRailLayout.Drop(piece, math.min(at + Step, piece.To)) > 0f;
                float next = math.min(at + (ramp ? RampStep : Step), piece.To);
                float mid = (at + next) * 0.5f;
                float3 p0 = Point(curve, at / length, across), p1 = Point(curve, next / length, across), pm = Point(curve, mid / length, across);
                float3 d = p1 - p0;
                float run = math.length(d.xz);
                if (run > 1e-3f)
                {
                    float baseY = pm.y + top - ThirdRailLayout.ConductorHeight - ThirdRailLayout.Drop(piece, mid);
                    m_Builder.AddBoxAt(Rail, pm, baseY, math.atan2(d.x, d.z), new float3(ThirdRailLayout.ConductorWidth, ThirdRailLayout.ConductorHeight, run + 0.02f));
                }

                at = next;
            }

            foreach (float d in ThirdRailLayout.Insulators(piece))
            {
                float t = d / length;
                float3 p = Point(curve, t, across);
                float yaw = math.atan2(curve.Direction(t).x, curve.Direction(t).z);
                float railBottom = p.y + top - ThirdRailLayout.ConductorHeight;
                float height = math.max(0.02f, math.min(ThirdRailLayout.InsulatorHeight, railBottom - p.y));
                m_Builder.AddBoxAt(Insulator, p, railBottom - height, yaw,
                    new float3(ThirdRailLayout.InsulatorHalfWidth * 2f, height, ThirdRailLayout.InsulatorHalfWidth * 2f));
            }
        }

        /// <summary>
        /// One side of rubber-tyred track along one piece (#1189): the piste, a flat steel beam on the sleepers
        /// with its top level with the rails', and the guide bar beyond it on insulators. Short boxes, as the
        /// conductor rail's, but none ramped: the guide wheels leave the bar at its end.
        /// </summary>
        void AddRubberTyred(in Bezier3 curve, float length, in ThirdRailPiece piece, float centre, int side)
        {
            float piste = centre + side * ThirdRailLayout.PisteOffset, bar = centre + side * ThirdRailLayout.GuideBarOffset;
            float barBottom = RunningRailTop + ThirdRailLayout.GuideBarCentreAboveRunningRail - ThirdRailLayout.GuideBarHeight * 0.5f;
            float at = piece.From;
            while (at < piece.To - 1e-3f)
            {
                float next = math.min(at + Step, piece.To);
                float tm = (at + next) * 0.5f / length;
                float3 p0 = Point(curve, at / length, piste), p1 = Point(curve, next / length, piste), pm = Point(curve, tm, piste);
                float3 d = p1 - p0;
                float run = math.length(d.xz);
                if (run > 1e-3f)
                {
                    float yaw = math.atan2(d.x, d.z);
                    m_Builder.AddBoxAt(Rail, pm, pm.y + RunningRailTop - ThirdRailLayout.PisteDepth, yaw, new float3(ThirdRailLayout.PisteWidth, ThirdRailLayout.PisteDepth, run + 0.02f));
                    float3 b0 = Point(curve, at / length, bar), b1 = Point(curve, next / length, bar), bm = Point(curve, tm, bar);
                    float3 bd = b1 - b0;
                    m_Builder.AddBoxAt(Rail, bm, bm.y + barBottom, math.atan2(bd.x, bd.z),
                        new float3(ThirdRailLayout.GuideBarWidth, ThirdRailLayout.GuideBarHeight, math.length(bd.xz) + 0.02f));
                }

                at = next;
            }

            foreach (float d in ThirdRailLayout.Insulators(piece))
            {
                float t = d / length;
                float3 p = Point(curve, t, bar);
                float yaw = math.atan2(curve.Direction(t).x, curve.Direction(t).z);
                m_Builder.AddBoxAt(Insulator, p, p.y, yaw, new float3(ThirdRailLayout.InsulatorHalfWidth * 2f, barBottom, ThirdRailLayout.InsulatorHalfWidth * 2f));
            }
        }

        /// <summary>
        /// The jumper cable across a gap (#1150): a cable on the ballast from the rail's ramped end to the node,
        /// under the track where the switch lies, where the shoe cannot reach it; the next rail's jumper takes it on.
        /// </summary>
        void AddJumper(in Bezier3 curve, float length, (float from, float to) span, float across)
        {
            float at = span.from;
            while (at < span.to - 1e-3f)
            {
                float next = math.min(at + Step, span.to);
                float t0 = at / length, t1 = next / length, tm = (at + next) * 0.5f / length;
                float3 p0 = Point(curve, t0, across), p1 = Point(curve, t1, across), pm = Point(curve, tm, across);
                float3 d = p1 - p0;
                if (math.length(d.xz) > 1e-3f)
                {
                    m_Builder.AddBoxAt(Jumper, pm, pm.y + ThirdRailLayout.JumperAboveBallast, math.atan2(d.x, d.z),
                        new float3(ThirdRailLayout.JumperHalfWidth * 2f, ThirdRailLayout.JumperHeight, math.length(d.xz) + 0.02f));
                }

                at = next;
            }
        }

        /// <summary>
        /// Fences along open third-rail track (#1150): a post and two rails each side, just inside the section's edge,
        /// stopping short of junction nodes. None in a tunnel (its walls fence it) or on a viaduct (its parapets do).
        /// </summary>
        void AddFence(CrossSection section, in RoadSegment segment, DynamicBuffer<RoadBridgeSpan> spans, float tunnelFrom, float gapStart, float gapEnd)
        {
            Bezier3 curve = segment.TrimmedCurve;
            float length = curve.Length();
            (float from, float to)? span = ThirdRailLayout.FenceSpan(length, gapStart, gapEnd);
            if (span == null) return;
            float offset = ThirdRailLayout.FenceOffset(section.HalfWidth);
            if (offset <= 0f) return;
            for (int side = -1; side <= 1; side += 2)
            {
                float3 previous = default;
                bool havePrevious = false;
                foreach (float d in ThirdRailLayout.FencePosts(span.Value))
                {
                    float t = d / length;
                    float3 p = Point(curve, t, side * offset);
                    float ground = MapSession.GroundHeight(p.x, p.z);
                    bool covered = (segment.Vertical.Tunnels() && ground - p.y >= tunnelFrom)
                        || KeptBridges.OnStructure(segment, spans, segment.StartT + t * (segment.EndT - segment.StartT), ground);
                    if (covered)
                    {
                        havePrevious = false;
                        continue;
                    }

                    float3 dir = curve.Direction(math.clamp(t, 0f, 1f));
                    m_Builder.AddBoxAt(Fence, p, p.y, math.atan2(dir.x, dir.z), new float3(0.06f, ThirdRailLayout.FenceHeight, 0.06f));
                    if (havePrevious)
                    {
                        float3 mid = (previous + p) * 0.5f, run = p - previous;
                        float yaw = math.atan2(run.x, run.z), len = math.length(run.xz);
                        // Two rails (a top bar and a middle one) between the posts.
                        m_Builder.AddBoxAt(Fence, mid, mid.y + ThirdRailLayout.FenceHeight - 0.08f, yaw, new float3(0.04f, 0.04f, len));
                        m_Builder.AddBoxAt(Fence, mid, mid.y + ThirdRailLayout.FenceHeight * 0.5f, yaw, new float3(0.03f, 0.03f, len));
                    }

                    previous = p;
                    havePrevious = true;
                }
            }
        }

        /// <summary>
        /// One length of conductor rail (#1150) and its cover as its contact has it (#1177): top contact a board held over the
        /// rail on brackets, reaching past its outer side; side contact a board lying on the rail; bottom contact a hood over
        /// its top and down its outer side, the rail hung higher from brackets on that side.
        /// </summary>
        void AddPiece(in Bezier3 curve, float length, in ThirdRailPiece piece, float across, int side, ThirdRailContact contact)
        {
            float top = RunningRailTop + ThirdRailLayout.TopAbove(contact);
            ThirdRailLayout.CoverShape cover = ThirdRailLayout.CoverFor(contact);
            float coverCentre = across + side * cover.Outward;
            float skirtAt = across + side * (ThirdRailLayout.ConductorWidth * 0.5f + 0.03f);

            // The rail and its cover, in short boxes that follow the curve; shorter along a ramp, where the rail's height changes.
            float at = piece.From;
            while (at < piece.To - 1e-3f)
            {
                bool ramp = ThirdRailLayout.Drop(piece, at) > 0f || ThirdRailLayout.Drop(piece, math.min(at + Step, piece.To)) > 0f;
                float next = math.min(at + (ramp ? RampStep : Step), piece.To);
                float mid = (at + next) * 0.5f;
                float t0 = at / length, t1 = next / length, tm = mid / length;
                float3 p0 = Point(curve, t0, across), p1 = Point(curve, t1, across), pm = Point(curve, tm, across);
                float3 d = p1 - p0;
                float run = math.length(d.xz);
                if (run > 1e-3f)
                {
                    float yaw = math.atan2(d.x, d.z);
                    float drop = ThirdRailLayout.Drop(piece, mid);
                    float baseY = pm.y + top - ThirdRailLayout.ConductorHeight - drop;
                    m_Builder.AddBoxAt(Rail, pm, baseY, yaw, new float3(ThirdRailLayout.ConductorWidth, ThirdRailLayout.ConductorHeight, run + 0.02f));
                    // The cover stops where the rail ramps down: the shoe comes up onto a bare rail end.
                    if (drop <= 0f)
                    {
                        float3 c = Point(curve, tm, coverCentre);
                        float coverBase = pm.y + top + cover.Above;
                        m_Builder.AddBoxAt(Cover, c, coverBase, yaw, new float3(cover.Width, cover.Thickness, run + 0.02f));
                        if (cover.Skirt > 0f)
                        {
                            float3 k = Point(curve, tm, skirtAt);
                            m_Builder.AddBoxAt(Cover, k, coverBase - cover.Skirt, yaw, new float3(0.025f, cover.Skirt, run + 0.02f));
                        }
                    }
                }

                at = next;
            }

            // Insulators under the rail (beside it, on its outer side, for a hooded rail hung from above), each with a bracket to the cover.
            foreach (float d in ThirdRailLayout.Insulators(piece))
            {
                float t = d / length;
                float3 p = Point(curve, t, across);
                float yaw = math.atan2(curve.Direction(t).x, curve.Direction(t).z);
                float railBottom = p.y + top - ThirdRailLayout.ConductorHeight;
                if (contact == ThirdRailContact.Bottom)
                {
                    // A bracket outside the hood, from the sleepers up to the hood's top: the shoe needs the rail's underside clear.
                    float3 b = Point(curve, t, across + side * (ThirdRailLayout.ConductorWidth * 0.5f + 0.09f));
                    m_Builder.AddBoxAt(Insulator, b, p.y + RunningRailTop - 0.05f, yaw, new float3(0.06f, top - RunningRailTop + cover.Above + 0.08f, 0.08f));
                    continue;
                }

                m_Builder.AddBoxAt(Insulator, p, railBottom - ThirdRailLayout.InsulatorHeight, yaw,
                    new float3(ThirdRailLayout.InsulatorHalfWidth * 2f, ThirdRailLayout.InsulatorHeight, ThirdRailLayout.InsulatorHalfWidth * 2f));
                if (contact == ThirdRailContact.Top && ThirdRailLayout.Drop(piece, d) <= 0f)
                {
                    float3 b = Point(curve, t, across + side * (ThirdRailLayout.ConductorWidth * 0.5f + 0.02f));
                    m_Builder.AddBoxAt(Insulator, b, p.y + top, yaw, new float3(0.03f, ThirdRailLayout.CoverAbove, 0.05f));
                }
            }
        }

        /// <summary>The point on the curve at <paramref name="t"/>, <paramref name="across"/> metres to its right.</summary>
        static float3 Point(in Bezier3 curve, float t, float across) => curve.Position(math.clamp(t, 0f, 1f)) + curve.Right(math.clamp(t, 0f, 1f)) * across;
    }
}
