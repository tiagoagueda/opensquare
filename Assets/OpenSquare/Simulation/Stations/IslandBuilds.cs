using System;
using System.Collections.Generic;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// The two faces of island platforms (#1397): each face is a <see cref="Platform"/> beside its own track, naming the
    /// other (<see cref="Platform.Island"/>). Lines, stops, walking and track edits treat each face as a platform of its
    /// own; the station tool, removal and parts treat the two as one island.
    /// </summary>
    public static class IslandFaces
    {
        /// <summary>The other face of an island, or null: for a side platform, and for a face whose other face is gone or does not name it back.</summary>
        public static Entity Other(EntityManager em, Entity platform)
        {
            if (platform == Entity.Null || !em.Exists(platform) || !em.HasComponent<Platform>(platform)) return Entity.Null;
            Entity other = em.GetComponentData<Platform>(platform).Island;
            if (other == Entity.Null || other == platform || !em.Exists(other) || !em.HasComponent<Platform>(other)) return Entity.Null;
            return em.GetComponentData<Platform>(other).Island == platform ? other : Entity.Null;
        }

        /// <summary>Makes two platforms the faces of one island.</summary>
        public static void Link(EntityManager em, Entity a, Entity b)
        {
            Platform pa = em.GetComponentData<Platform>(a), pb = em.GetComponentData<Platform>(b);
            pa.Island = b;
            pb.Island = a;
            em.SetComponentData(a, pa);
            em.SetComponentData(b, pb);
        }

        /// <summary>A face whose other face is gone, or does not name it back, becomes a side platform (after a load).</summary>
        public static void Settle(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Platform>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in all)
            {
                Platform p = em.GetComponentData<Platform>(e);
                if (p.Island == Entity.Null || Other(em, e) != Entity.Null) continue;
                p.Island = Entity.Null;
                em.SetComponentData(e, p);
            }
        }
    }

    /// <summary>
    /// What the island tool and its command (#1397) ask of built track: the track across from a press (the far track),
    /// the island's check with what the Core cannot see of moving track apart (<see cref="CheckSite"/>: bridges and
    /// tunnels under it, platforms beside it, other track, roads, platforms and buildings in the way), and the move
    /// itself (<see cref="Spread"/>: the old stretch cut out and the new one laid with the track's own cross-section).
    /// </summary>
    public static class IslandBuilds
    {
        /// <summary>How far across from the near track's platform edge the far track is looked for, m.</summary>
        public const float FarReach = 30f;

        /// <summary>
        /// The track across from <paramref name="near"/> at <paramref name="along"/> metres along it, on <paramref name="side"/>:
        /// the first other railway or tram track met going square across from its platform edge; null for none.
        /// </summary>
        public static Entity FarTrack(EntityManager em, Entity near, PlatformTrack track, float along, int side)
        {
            if (track?.Section == null) return Entity.Null;
            float edge = PlatformGeometry.EdgeOffset(track.Section, side);
            if (float.IsNaN(edge)) return Entity.Null;
            float t = track.Arc.TAt(along);
            int s = side < 0 ? -1 : 1;
            for (float d = 0.5f; d <= FarReach; d += 0.5f)
            {
                float3 p = PlatformGeometry.Beside(track.Curve, t, s * (edge + d));
                Entity found = RoadNetworkEditor.FindSegment(em, p, 0.6f, out _, TrackNetwork.Rail);
                if (found == Entity.Null) found = RoadNetworkEditor.FindSegment(em, p, 0.6f, out _, TrackNetwork.Tram);
                if (found != Entity.Null && found != near) return found;
            }

            return Entity.Null;
        }

        /// <summary>The island's check (the tool's preview and the command call it): <see cref="IslandPlan.Check"/> with the site's own refusals.</summary>
        public static IslandPlan Check(EntityManager em, Entity near, Entity far, float from, float to, int side, float width, in PlatformOptions options = default)
        {
            PlatformTrack nearTrack = StationQueries.Track(em, near), farTrack = StationQueries.Track(em, far);
            if (nearTrack == null || farTrack == null) return IslandPlan.Check(nearTrack, from, to, side, farTrack, width, options);
            return IslandPlan.Check(nearTrack, from, to, side, farTrack, width, options, null,
                (spread, isNear) => CheckSite(em, isNear ? near : far, isNear ? far : near, spread));
        }

        /// <summary>
        /// What the Core cannot see of moving <paramref name="segment"/>'s track as <paramref name="spread"/> does: on a bridge,
        /// a viaduct or in a tunnel there (not moved); a platform beside the stretch that moves; other track, roads,
        /// platforms and buildings in the way of the new line. <paramref name="other"/> is the island's other track (left out).
        /// </summary>
        public static void CheckSite(EntityManager em, Entity segment, Entity other, TrackSpread spread)
        {
            if (!spread.Fits || segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return;
            RoadSegment road = em.GetComponentData<RoadSegment>(segment);
            var arc = new ArcLength(road.Curve);

            // Bridges, viaducts and tunnels stay as built.
            float tunnelFrom = UndergroundTunnels.TunnelFrom(em, segment);
            if (float.IsNegativeInfinity(tunnelFrom))
            {
                spread.Refuse(TrackSpread.OnStructure);
                return;
            }

            int samples = math.max(2, (int)math.ceil((spread.MoveTo - spread.MoveFrom) / 5f) + 1);
            for (int i = 0; i < samples; i++)
            {
                float t = arc.TAt(math.lerp(spread.MoveFrom, spread.MoveTo, i / (float)(samples - 1)));
                float3 p = road.Curve.Position(t);
                float ground = MapSession.HasMap ? MapSession.GroundHeight(p.x, p.z) : p.y;
                if (road.OnStructureAt(t, ground) || road.InTunnelAt(t, ground, tunnelFrom))
                {
                    spread.Refuse(TrackSpread.OnStructure);
                    return;
                }
            }

            // A platform beside the stretch that moves goes first (A8).
            foreach (Entity p in StationQueries.PlatformsOn(em, segment))
            {
                Platform data = em.GetComponentData<Platform>(p);
                if (data.From < spread.MoveTo && data.To > spread.MoveFrom)
                {
                    spread.Refuse(TrackSpread.PlatformOnTrack);
                    return;
                }
            }

            spread.CheckObstacles(Obstacles(em, segment, other, spread));
        }

        /// <summary>Half the span of a section's tracks: from its centre line to its outermost track's centre, m.</summary>
        static float TrackHalfSpan(CrossSection section)
        {
            float most = 0f;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneType type = section.Lanes[i].Type;
                if (type != LaneType.Rail && type != LaneType.LightRail) continue;
                float2 edges = section.LaneEdges(i);
                most = math.max(most, math.abs((edges.x + edges.y) * 0.5f));
            }

            return most;
        }

        /// <summary>The track spacing a section's kind keeps between neighbouring tracks, m.</summary>
        static float Spacing(CrossSection section)
        {
            RailCrossSection rail = RailSections.RailOf(section);
            return RailRules.Current.Kind(rail?.Kind ?? RailKind.LightRail).TrackSpacing;
        }

        /// <summary>
        /// What lies near the new line: the centre lines of other segments on the ground (not the moved one, the island's
        /// other track, the segments joining the moved one at its ends, nor what crosses the old line over or under it),
        /// the outlines of platforms beside other track, and buildings' footprints.
        /// </summary>
        static List<SpreadObstacle> Obstacles(EntityManager em, Entity segment, Entity other, TrackSpread spread)
        {
            var list = new List<SpreadObstacle>();
            RoadSegment road = em.GetComponentData<RoadSegment>(segment);
            CrossSection mine = SegmentCrossSection.Read(em, segment);
            float myHalfSpan = TrackHalfSpan(mine), myHalfWidth = mine.HalfWidth, spacing = Spacing(mine);
            float4 box = LineBox(spread.Line, 60f);

            var near = new List<Entity>();
            if (!RoadNetworkEditor.NearSegments(em, box, near))
            {
                using EntityQuery all = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
                using NativeArray<Entity> segments = all.ToEntityArray(Allocator.Temp);
                foreach (Entity e in segments) near.Add(e);
            }

            var arc = new ArcLength(road.Curve);
            Bezier3 old = road.Curve.Sub(arc.TAt(spread.MoveFrom), arc.TAt(spread.MoveTo));
            foreach (Entity e in near)
            {
                if (e == segment || e == other || !em.HasComponent<RoadSegment>(e)) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                if (s.Start == road.Start || s.Start == road.End || s.End == road.Start || s.End == road.End) continue;
                if (PlatformGeometry.Gap(box, s.Curve.BoundsXZ()) > 0f) continue;
                float3 middle = s.Curve.Position(0.5f);
                float ground = MapSession.HasMap ? MapSession.GroundHeight(middle.x, middle.z) : middle.y;
                if (s.OnStructureAt(0.5f, ground) || s.InTunnelAt(0.5f, ground, UndergroundTunnels.TunnelFrom(em, e))) continue;
                if (PlatformGeometry.FirstCrossing(s.Curve, Corridor(old, 0.5f), 2f) >= 0f) continue;   // over or under the line already

                CrossSection section = SegmentCrossSection.Read(em, e);
                bool track = section != null && section.Network != TrackNetwork.Road;
                var points = new List<float2>();
                int n = math.clamp((int)math.ceil(s.Length / 4f), 2, 400);
                for (int i = 0; i <= n; i++) points.Add(s.Curve.Position(i / (float)n).xz);
                list.Add(new SpreadObstacle
                {
                    Kind = track ? SpreadObstacleKind.Track : SpreadObstacleKind.Road,
                    Points = points,
                    Clear = track ? myHalfSpan + TrackHalfSpan(section) + spacing : myHalfWidth + (section?.HalfWidth ?? 0f),
                });
            }

            foreach (Entity p in StationQueries.Platforms(em))
            {
                Platform data = em.GetComponentData<Platform>(p);
                if (data.Segment == segment || data.Segment == other) continue;
                List<float2> outline = StationQueries.Outline(em, p);
                if (outline.Count < 3 || PlatformGeometry.Gap(box, PlatformGeometry.Bounds(outline)) > 0f) continue;
                list.Add(new SpreadObstacle { Kind = SpreadObstacleKind.Platform, Points = outline, Area = true, Clear = myHalfSpan + PlatformGeometry.TrackToEdge });
            }

            foreach (Rect2 footprint in BuildingsIn(em, box))
            {
                var corners = new float2[4];
                footprint.Corners(corners);
                list.Add(new SpreadObstacle { Kind = SpreadObstacleKind.Structure, Points = new List<float2>(corners), Area = true, Clear = myHalfWidth });
            }

            return list;
        }

        /// <summary>The box round a line, padded.</summary>
        static float4 LineBox(IReadOnlyList<float3> line, float pad)
        {
            var b = new float4(float.PositiveInfinity, float.PositiveInfinity, float.NegativeInfinity, float.NegativeInfinity);
            foreach (float3 p in line)
            {
                b.x = math.min(b.x, p.x);
                b.y = math.min(b.y, p.z);
                b.z = math.max(b.z, p.x);
                b.w = math.max(b.w, p.z);
            }

            return b + new float4(-pad, -pad, pad, pad);
        }

        /// <summary>A thin outline round a curve, <paramref name="half"/> m to each side.</summary>
        static List<float2> Corridor(in Bezier3 curve, float half)
        {
            var left = new List<float2>();
            var right = new List<float2>();
            int n = math.clamp((int)math.ceil(curve.Length() / 2f), 2, 400);
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                float3 p = curve.Position(t), r = curve.Right(t);
                right.Add((p + r * half).xz);
                left.Add((p - r * half).xz);
            }

            left.Reverse();
            right.AddRange(left);
            return right;
        }

        // Buildings are looked through once per box (the tool asks again only as the drag moves).
        static float4 s_BuildingBox = new float4(float.NaN);
        static int s_BuildingCount = -1;
        static readonly List<Rect2> s_Buildings = new List<Rect2>();

        /// <summary>The footprints of buildings meeting a box.</summary>
        static List<Rect2> BuildingsIn(EntityManager em, float4 box)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Building>());
            int count = q.CalculateEntityCount();
            if (count == s_BuildingCount && math.all(box == s_BuildingBox)) return s_Buildings;
            s_BuildingBox = box;
            s_BuildingCount = count;
            s_Buildings.Clear();
            if (count == 0) return s_Buildings;
            using NativeArray<Building> all = q.ToComponentDataArray<Building>(Allocator.Temp);
            foreach (Building b in all)
            {
                if (PlatformGeometry.Gap(box, b.Footprint.Bounds()) <= 0f) s_Buildings.Add(b.Footprint);
            }

            return s_Buildings;
        }

        // ---- moving track apart ------------------------------------------------------------------------------

        /// <summary>What a spread built: the new stretch along the island, and the earthworks.</summary>
        public struct Moved
        {
            /// <summary>The new segment along the island (null when nothing was built).</summary>
            public Entity Along;
            public List<Entity> Segments;
            public TerraformResult Grading;
            public RoadGrading.StructureResult Structures;
            /// <summary>Why it could not be laid (English, marked for translation), or null.</summary>
            public string Refusal;
        }

        /// <summary>
        /// Moves <paramref name="segment"/>'s track as <paramref name="spread"/> says (checked by the caller): cut where the
        /// curves start and end, the old stretch between taken up, the curve out, the stretch along the island and the curve
        /// back laid with the track's own cross-section and vertical mode, the ends joining the cuts. When a piece cannot be
        /// laid the new pieces go and the old stretch is laid again, and <see cref="Moved.Refusal"/> says why.
        /// </summary>
        public static Moved Spread(EntityManager em, Entity segment, TrackSpread spread, TerraformContext context)
        {
            var moved = new Moved { Segments = new List<Entity>() };
            RoadSegment road = em.GetComponentData<RoadSegment>(segment);
            CrossSection section = SegmentCrossSection.Read(em, segment);
            var arc = new ArcLength(road.Curve);
            float3 a = road.Curve.Position(arc.TAt(spread.MoveFrom)), b = road.Curve.Position(arc.TAt(spread.MoveTo));
            Bezier3 oldCurve = road.Curve.Sub(arc.TAt(spread.MoveFrom), arc.TAt(spread.MoveTo));
            RoadVerticalMode mode = road.Vertical;

            Entity start = RoadNetworkEditor.NodeAt(em, a, CutReach);
            Entity end = RoadNetworkEditor.NodeAt(em, b, CutReach);
            Entity old = start != Entity.Null && end != Entity.Null ? RoadNetworkEditor.SegmentBetween(em, start, end) : Entity.Null;
            if (old == Entity.Null)
            {
                moved.Refusal = TrackSpread.NoRoom;
                return moved;
            }

            RoadNetworkEditor.Bulldoze(em, old);
            for (int i = 0; i < spread.Pieces.Count; i++)
            {
                Bezier3 piece = spread.Pieces[i];
                if (i == 0) piece = piece.WithEnds(a, piece.D);
                if (i == spread.Pieces.Count - 1) piece = piece.WithEnds(piece.A, b);
                var created = new List<Entity>();
                TerraformResult g = default;
                RoadGrading.StructureResult s = default;
                int built = RoadNetworkEditor.WithEndpointSnap(CutReach,
                    () => RoadNetworkEditor.BuildRoad(em, piece, section, mode, context, out g, out s, null, TunnelLayout.Auto, default, created));
                if (built == 0 || created.Count == 0)
                {
                    moved.Refusal = RoadNetworkEditor.LastRefusedPlan != null ? RoadPlanText.Why(RoadNetworkEditor.LastRefusedPlan, section) : TrackSpread.NoRoom;
                    foreach (Entity e in moved.Segments)
                    {
                        if (em.Exists(e)) RoadNetworkEditor.Bulldoze(em, e);
                    }

                    // The old stretch again, joining the cuts.
                    RoadNetworkEditor.WithEndpointSnap(CutReach, () => RoadNetworkEditor.BuildRoad(em, oldCurve, section, mode, context, out _, out _));
                    moved.Segments.Clear();
                    moved.Along = Entity.Null;
                    return moved;
                }

                moved.Grading = new TerraformResult { Volume = moved.Grading.Volume + g.Volume, Cost = moved.Grading.Cost + g.Cost };
                moved.Structures.Cost += s.Cost;
                moved.Segments.AddRange(created);
                if (i == 1) moved.Along = Longest(em, created);
            }

            return moved;
        }

        /// <summary>How near a cut must be to the old track, m (the new pieces' ends join only the cuts and each other).</summary>
        const float CutReach = 0.25f;

        static Entity Longest(EntityManager em, List<Entity> segments)
        {
            Entity best = Entity.Null;
            float length = -1f;
            foreach (Entity e in segments)
            {
                if (!em.Exists(e) || !em.HasComponent<RoadSegment>(e)) continue;
                float l = em.GetComponentData<RoadSegment>(e).Length;
                if (l > length)
                {
                    length = l;
                    best = e;
                }
            }

            return best;
        }
    }
}
