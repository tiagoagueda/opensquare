using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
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

        /// <summary>Bits of <see cref="Platform.IslandMade"/>: the face's track was moved apart for the island.</summary>
        public const byte Moved = 1;

        /// <summary>Bits of <see cref="Platform.IslandMade"/>: the face's track was split from a double track for the island.</summary>
        public const byte Split = 2;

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
                p.IslandMade = 0;
                em.SetComponentData(e, p);
            }
        }
    }

    /// <summary>
    /// Where a spread is checked (#1397): the segments the moving track is now (<see cref="Chain"/>: one, or the pieces
    /// an earlier move laid), what the obstacles leave out (<see cref="Skip"/>: the island's other track), the island's
    /// own faces (<see cref="Own"/>, when it is resized) and the line the spread is measured along (<see cref="Base"/>).
    /// </summary>
    public sealed class SpreadSite
    {
        public readonly List<Entity> Chain = new List<Entity>();
        public readonly HashSet<Entity> Skip = new HashSet<Entity>();
        public readonly HashSet<Entity> Own = new HashSet<Entity>();
        public Bezier3 Base;

        /// <summary>A built segment's own track, the island's other track <paramref name="other"/> left out.</summary>
        public static SpreadSite Of(EntityManager em, Entity segment, Entity other)
        {
            var site = new SpreadSite();
            if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return site;
            site.Chain.Add(segment);
            if (other != Entity.Null) site.Skip.Add(other);
            site.Base = em.GetComponentData<RoadSegment>(segment).Curve;
            return site;
        }
    }

    /// <summary>
    /// A built island as its tracks stood before the island moved them (#1397), for resizing it: each face's track as it
    /// lies when it was not moved, else the line its moved pieces (the curve out, the stretch along, the curve back) left
    /// and come back to, between their outer ends; for an island split from a double track, the double track's line.
    /// </summary>
    public sealed class IslandBase
    {
        /// <summary>The near face (the one held; on a split island the right-hand track's) and the far face.</summary>
        public Entity Near, Far;
        public bool Split;
        /// <summary>The tracks before the island: the near face's (the double track on a split island) and the far face's (null when split).</summary>
        public PlatformTrack NearTrack, FarTrack;
        /// <summary>The segments laid again when the island is resized: the pieces of the earlier move; empty where the track was not moved.</summary>
        public readonly List<Entity> NearChain = new List<Entity>(), FarChain = new List<Entity>();
        public RoadVerticalMode NearMode, FarMode;
        /// <summary>The near face's stretch along <see cref="NearTrack"/>, m, and its side there.</summary>
        public float From, To;
        public int Side;
        /// <summary>Why the island cannot be resized (English, marked), or null.</summary>
        public string Refusal;

        /// <summary>Whether resizing lays track again (an earlier move is undone first).</summary>
        public bool Relays => NearChain.Count > 0 || FarChain.Count > 0;

        public static readonly string NotAnIsland = Translations.Mark("This is not an island platform.");
    }

    /// <summary>
    /// What the island tool and its commands (#1397) ask of built track: the track across from a press (the far track),
    /// the island's check with what the Core cannot see of moving track apart (<see cref="CheckSite(EntityManager, SpreadSite, TrackSpread)"/>:
    /// bridges and tunnels under it, platforms beside it, other track, roads, platforms and buildings in the way), the
    /// moves themselves (<see cref="Spread"/>, <see cref="Split"/>: the old stretch cut out and the new tracks laid), and
    /// a built island's tracks as they stood before it (<see cref="BaseOf"/>, <see cref="Restore"/>) for resizing it.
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

        /// <summary>
        /// Whether a press at <paramref name="point"/> beside <paramref name="track"/> lies between the two tracks of a
        /// double track laid as one segment: the island goes there, the segment split (#1397).
        /// </summary>
        public static bool BetweenItsTracks(PlatformTrack track, float3 point)
        {
            float2? offsets = TrackSplit.TrackOffsets(track?.Section);
            if (offsets == null) return false;
            float t = track.Curve.ClosestT(point, 64);
            float3 d = point - track.Curve.Position(t);
            float across = math.dot(new float2(d.x, d.z), track.Curve.Right(t).xz);
            return across > offsets.Value.x && across < offsets.Value.y;
        }

        /// <summary>
        /// The island's check (the tool's preview and the command call it): <see cref="IslandPlan.Check"/> with the site's
        /// own refusals; with <paramref name="far"/> the same segment as <paramref name="near"/>, an island between the two
        /// tracks of that double track (<see cref="CheckSplit"/>).
        /// </summary>
        public static IslandPlan Check(EntityManager em, Entity near, Entity far, float from, float to, int side, float width, in PlatformOptions options = default)
        {
            if (near != Entity.Null && near == far) return CheckSplit(em, near, from, to, width, options);
            PlatformTrack nearTrack = StationQueries.Track(em, near), farTrack = StationQueries.Track(em, far);
            if (nearTrack == null || farTrack == null) return IslandPlan.Check(nearTrack, from, to, side, farTrack, width, options);
            return IslandPlan.Check(nearTrack, from, to, side, farTrack, width, options, null,
                (spread, isNear) => CheckSite(em, SpreadSite.Of(em, isNear ? near : far, isNear ? far : near), spread));
        }

        /// <summary>An island between the two tracks of <paramref name="segment"/>, a double track split for it (#1397, <see cref="IslandPlan.CheckSplit"/>).</summary>
        public static IslandPlan CheckSplit(EntityManager em, Entity segment, float from, float to, float width, in PlatformOptions options = default)
        {
            PlatformTrack track = StationQueries.Track(em, segment);
            if (track == null) return IslandPlan.CheckSplit(null, from, to, width, options);
            return IslandPlan.CheckSplit(track, from, to, width, options, null, (spread, right) => CheckSite(em, SpreadSite.Of(em, segment, Entity.Null), spread));
        }

        /// <summary>The check for one built segment and the island's other track: <see cref="CheckSite(EntityManager, SpreadSite, TrackSpread)"/>.</summary>
        public static void CheckSite(EntityManager em, Entity segment, Entity other, TrackSpread spread) => CheckSite(em, SpreadSite.Of(em, segment, other), spread);

        /// <summary>
        /// What the Core cannot see of moving the track at <paramref name="site"/> as <paramref name="spread"/> does: on a
        /// bridge, a viaduct or in a tunnel there (not moved); a platform beside the stretch that moves (not the island's
        /// own); other track, roads, platforms and buildings in the way of the new line.
        /// </summary>
        public static void CheckSite(EntityManager em, SpreadSite site, TrackSpread spread)
        {
            if (!spread.Fits || site == null || site.Chain.Count == 0) return;
            foreach (Entity e in site.Chain)
            {
                if (!em.Exists(e) || !em.HasComponent<RoadSegment>(e)) return;
                if (float.IsNegativeInfinity(UndergroundTunnels.TunnelFrom(em, e)))
                {
                    spread.Refuse(TrackSpread.OnStructure);
                    return;
                }
            }

            // Bridges, viaducts and tunnels stay as built: sampled along the line, on the nearest piece of the track.
            var arc = new ArcLength(site.Base);
            int samples = math.max(2, (int)math.ceil((spread.MoveTo - spread.MoveFrom) / 5f) + 1);
            for (int i = 0; i < samples; i++)
            {
                float along = math.clamp(math.lerp(spread.MoveFrom, spread.MoveTo, i / (float)(samples - 1)), 0f, arc.Length);
                float3 p = site.Base.Position(arc.TAt(along));
                Entity nearest = Entity.Null;
                float best = float.PositiveInfinity;
                foreach (Entity e in site.Chain)
                {
                    float d = em.GetComponentData<RoadSegment>(e).Curve.DistanceXZ(p);
                    if (d < best)
                    {
                        best = d;
                        nearest = e;
                    }
                }

                RoadSegment road = em.GetComponentData<RoadSegment>(nearest);
                float t = road.Curve.ClosestT(p);
                float3 on = road.Curve.Position(t);
                float ground = MapSession.HasMap ? MapSession.GroundHeight(on.x, on.z) : on.y;
                if (KeptBridges.OnStructure(em, nearest, road, t, ground) || road.InTunnelAt(t, ground, UndergroundTunnels.TunnelFrom(em, nearest)))
                {
                    spread.Refuse(TrackSpread.OnStructure);
                    return;
                }
            }

            // A platform beside the stretch that moves goes first (A8); the island's own faces move with it.
            foreach (Entity e in site.Chain)
            {
                Bezier3 curve = em.GetComponentData<RoadSegment>(e).Curve;
                var own = new ArcLength(curve);
                foreach (Entity p in StationQueries.PlatformsOn(em, e))
                {
                    if (site.Own.Contains(p)) continue;
                    Platform data = em.GetComponentData<Platform>(p);
                    float3 middle = curve.Position(own.TAt((data.From + data.To) * 0.5f));
                    float along = arc.DistanceAt(site.Base.ClosestT(middle));
                    float half = (data.To - data.From) * 0.5f;
                    if (along + half > spread.MoveFrom && along - half < spread.MoveTo)
                    {
                        spread.Refuse(TrackSpread.PlatformOnTrack);
                        return;
                    }
                }

                // Nor a loading place (#1363): it stays where it is, beside the track it loads.
                var places = new List<Entity>();
                Freight.FreightQueries.PlacesOn(em, e, places);
                foreach (Entity p in places)
                {
                    Freight.LoadingPlace data = em.GetComponentData<Freight.LoadingPlace>(p);
                    float along = arc.DistanceAt(site.Base.ClosestT(curve.Position(own.TAt((data.From + data.To) * 0.5f))));
                    float half = (data.To - data.From) * 0.5f;
                    if (along + half > spread.MoveFrom && along - half < spread.MoveTo)
                    {
                        spread.Refuse(Freight.FreightGuard.PlaceOnTrack);
                        return;
                    }
                }
            }

            spread.CheckObstacles(Obstacles(em, site, spread));
        }

        /// <summary>Half the span of a section's tracks: from its centre line to its outermost track's centre, m.</summary>
        static float TrackHalfSpan(CrossSection section)
        {
            float most = 0f;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                LaneType type = section.Lanes[i].Type;
                if (type != LaneType.Rail && type != LaneType.LightRail) continue;
                most = math.max(most, math.abs(section.LaneOffset(i)));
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
        /// What lies near the new line: the centre lines of other segments on the ground (not the moving track's, not those
        /// left out, nor those joining the moving track at its nodes, nor what crosses the old line over or under it), the
        /// outlines of platforms beside other track, and buildings' footprints. The new line is one track (a spread's, or
        /// one of a split's), so its own half span is none.
        /// </summary>
        static List<SpreadObstacle> Obstacles(EntityManager em, SpreadSite site, TrackSpread spread)
        {
            var list = new List<SpreadObstacle>();
            CrossSection mine = SegmentCrossSection.Read(em, site.Chain[0]);
            float myHalfSpan = TrackSpread.TracksOf(mine) == 2 ? 0f : TrackHalfSpan(mine), myHalfWidth = mine.HalfWidth, spacing = Spacing(mine);
            float4 box = LineBox(spread.Line, 60f);

            var near = new List<Entity>();
            if (!RoadNetworkEditor.NearSegments(em, box, near))
            {
                using EntityQuery all = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>());
                using NativeArray<Entity> segments = all.ToEntityArray(Allocator.Temp);
                foreach (Entity e in segments) near.Add(e);
            }

            var nodes = new HashSet<Entity>();
            var mineSet = new HashSet<Entity>(site.Chain);
            foreach (Entity e in site.Chain)
            {
                RoadSegment r = em.GetComponentData<RoadSegment>(e);
                nodes.Add(r.Start);
                nodes.Add(r.End);
            }

            var arc = new ArcLength(site.Base);
            Bezier3 old = site.Base.Sub(arc.TAt(math.clamp(spread.MoveFrom, 0f, arc.Length)), arc.TAt(math.clamp(spread.MoveTo, 0f, arc.Length)));
            List<float2> corridor = Corridor(old, 0.5f);
            foreach (Entity e in near)
            {
                if (mineSet.Contains(e) || site.Skip.Contains(e) || !em.HasComponent<RoadSegment>(e)) continue;
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                if (nodes.Contains(s.Start) || nodes.Contains(s.End)) continue;
                if (PlatformGeometry.Gap(box, s.Curve.BoundsXZ()) > 0f) continue;
                float3 middle = s.Curve.Position(0.5f);
                float ground = MapSession.HasMap ? MapSession.GroundHeight(middle.x, middle.z) : middle.y;
                if (KeptBridges.OnStructure(em, e, s, 0.5f, ground) || s.InTunnelAt(0.5f, ground, UndergroundTunnels.TunnelFrom(em, e))) continue;
                if (PlatformGeometry.FirstCrossing(s.Curve, corridor, 2f) >= 0f) continue;   // over or under the line already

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
                if (site.Own.Contains(p) || mineSet.Contains(data.Segment) || site.Skip.Contains(data.Segment)) continue;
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

        /// <summary>What a spread or a split built: the new stretch along the island of each track, and the earthworks.</summary>
        public struct Moved
        {
            /// <summary>The new segment along the island of each track laid, in the order asked (empty when nothing was built).</summary>
            public List<Entity> Alongs;
            public List<Entity> Segments;
            /// <summary>What is left of the old segment before and after the stretch laid again (null where the stretch reached its end).</summary>
            public Entity Before, After;
            public TerraformResult Grading;
            public RoadGrading.StructureResult Structures;
            /// <summary>Why it could not be laid (English, marked for translation), or null.</summary>
            public string Refusal;

            /// <summary>The first track's new stretch along the island, or null.</summary>
            public readonly Entity Along => Alongs != null && Alongs.Count > 0 ? Alongs[0] : Entity.Null;
        }

        /// <summary>
        /// Moves <paramref name="segment"/>'s track as <paramref name="spread"/> says (checked by the caller): cut where the
        /// curves start and end, the old stretch between taken up, the curve out, the stretch along the island and the curve
        /// back laid with the track's own cross-section and vertical mode, the ends joining the cuts. When a piece cannot be
        /// laid the new pieces go and the old stretch is laid again, and <see cref="Moved.Refusal"/> says why.
        /// </summary>
        public static Moved Spread(EntityManager em, Entity segment, TrackSpread spread, TerraformContext context) =>
            Relay(em, segment, new[] { spread }, new[] { SegmentCrossSection.Read(em, segment) }, context);

        /// <summary>
        /// Splits <paramref name="segment"/>, a double track, for an island between its tracks (<see cref="IslandPlan.CheckSplit"/>,
        /// checked by the caller): the stretch between the two points where its tracks part and meet is taken up, and each
        /// track is laid as a single track of the same kind, gauge, power and speed, the right-hand one first. The double
        /// track's two ends stay as they were, junctions and all.
        /// </summary>
        public static Moved Split(EntityManager em, Entity segment, IslandPlan plan, TerraformContext context)
        {
            CrossSection twin = SegmentCrossSection.Read(em, segment);
            CrossSection right = TrackSplit.Half(twin, right: true), left = TrackSplit.Half(twin, right: false);
            if (right == null || left == null || plan?.NearSpread == null || plan.FarSpread == null)
            {
                return new Moved { Alongs = new List<Entity>(), Segments = new List<Entity>(), Refusal = TrackSplit.CannotSplit };
            }

            // Each single track keeps its track's direction (#1397); both are laid along the double track's direction.
            return Relay(em, segment, new[] { plan.NearSpread, plan.FarSpread }, new[] { right, left }, context);
        }

        /// <summary>
        /// Lays each spread's pieces in place of the stretch of <paramref name="segment"/> they replace (all replace the same
        /// stretch). They get what the player set on it (#1545: its speed restriction, name and the rest,
        /// <see cref="TakenTrack"/>) and the drawn stops on it.
        /// </summary>
        static Moved Relay(EntityManager em, Entity segment, IReadOnlyList<TrackSpread> spreads, IReadOnlyList<CrossSection> sections, TerraformContext context)
        {
            var moved = new Moved { Alongs = new List<Entity>(), Segments = new List<Entity>() };
            RoadSegment road = em.GetComponentData<RoadSegment>(segment);
            var arc = new ArcLength(road.Curve);
            TrackSpread first = spreads[0];
            float3 a = road.Curve.Position(arc.TAt(first.MoveFrom)), b = road.Curve.Position(arc.TAt(first.MoveTo));
            Bezier3 oldCurve = road.Curve.Sub(arc.TAt(first.MoveFrom), arc.TAt(first.MoveTo));
            RoadVerticalMode mode = road.Vertical;

            Entity start = RoadNetworkEditor.NodeAt(em, a, CutReach);
            Entity end = RoadNetworkEditor.NodeAt(em, b, CutReach);
            Entity old = start != Entity.Null && end != Entity.Null ? RoadNetworkEditor.SegmentBetween(em, start, end) : Entity.Null;
            if (old == Entity.Null)
            {
                moved.Refusal = TrackSpread.NoRoom;
                return moved;
            }

            if (start != road.Start) moved.Before = RoadNetworkEditor.SegmentBetween(em, road.Start, start);
            if (end != road.End) moved.After = RoadNetworkEditor.SegmentBetween(em, end, road.End);
            RelaidJunctions junctions = RelaidJunctions.Of(em, new[] { old });   // #1653
            Core.Setup.TrafficSides sides = SegmentSides.Of(em, old);   // #1729: laid again for the sides it had
            var taken = new[] { TakenTrack.TakeUp(em, old) };
            for (int k = 0; k < spreads.Count; k++)
            {
                TrackSpread spread = spreads[k];
                CrossSection section = sections[k];
                for (int i = 0; i < spread.Pieces.Count; i++)
                {
                    Bezier3 piece = spread.Pieces[i];
                    if (i == 0) piece = piece.WithEnds(a, piece.D);
                    if (i == spread.Pieces.Count - 1) piece = piece.WithEnds(piece.A, b);
                    var created = new List<Entity>();
                    TerraformResult g = default;
                    RoadGrading.StructureResult s = default;
                    int built = RoadNetworkEditor.WithEndpointSnap(CutReach,
                        () => RoadNetworkEditor.WithSides(sides, () => RoadNetworkEditor.BuildRoad(em, piece, section, mode, context, out g, out s, null, TunnelLayout.Auto, default, created)));
                    if (built == 0 || created.Count == 0)
                    {
                        moved.Refusal = RoadNetworkEditor.LastRefusedPlan != null ? RoadPlanText.Why(RoadNetworkEditor.LastRefusedPlan, section) : TrackSpread.NoRoom;
                        Zoning.WoodlandWorks.TakeBackOpen(em, () => // with the wood they felled (#1823)
                        {
                            foreach (Entity e in moved.Segments)
                            {
                                if (em.Exists(e)) RoadNetworkEditor.Bulldoze(em, e);
                            }
                        });

                        // The old stretch again, joining the cuts.
                        var again = new List<Entity>();
                        RoadNetworkEditor.WithEndpointSnap(CutReach,
                            () => RoadNetworkEditor.WithSides(sides, () => RoadNetworkEditor.AsItStood(() => RoadNetworkEditor.BuildRoad(em, oldCurve, taken[0].Section, mode, context, out _, out _, null, TunnelLayout.Auto, default, again))));
                        TakenTrack.GiveTo(em, taken, again);
                        junctions.Laid(old, again);
                        junctions.GiveBack(em);
                        moved.Segments.Clear();
                        moved.Alongs.Clear();
                        return moved;
                    }

                    moved.Grading = new TerraformResult { Volume = moved.Grading.Volume + g.Volume, Cost = moved.Grading.Cost + g.Cost };
                    moved.Structures.Cost += s.Cost;
                    moved.Segments.AddRange(created);
                    if (i == 1) moved.Alongs.Add(Longest(em, created));
                }
            }

            TakenTrack.GiveTo(em, taken, moved.Segments);
            junctions.Laid(old, moved.Segments);
            junctions.GiveBack(em);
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

        /// <summary>
        /// A face's stretch on <paramref name="along"/>, the new segment laid for <paramref name="piece"/> (the stretch along
        /// the island): the piece's ends seen on the segment, and <paramref name="side"/> turned if the segment runs back.
        /// </summary>
        public static (Entity segment, float from, float to, int side) FaceOn(EntityManager em, Entity along, in Bezier3 piece, int side)
        {
            RoadSegment data = em.GetComponentData<RoadSegment>(along);
            var arc = new ArcLength(data.Curve);
            float a = arc.DistanceAt(data.Curve.ClosestT(piece.A)), b = arc.DistanceAt(data.Curve.ClosestT(piece.D));
            bool same = math.dot(data.Curve.Direction(0.5f), piece.Direction(0.5f)) >= 0f;
            return (along, math.min(a, b), math.max(a, b), same ? side : -side);
        }

        // ---- resizing a built island ---------------------------------------------------------------------------

        /// <summary>
        /// A built island's tracks as they stood before it (#1397), <paramref name="face"/> held. A face whose track was
        /// moved (<see cref="Platform.IslandMade"/>) and whose segment carries on through plain nodes at both ends is taken
        /// with the piece on each side, and its track before is the line from the outer end of one to the outer end of the
        /// other, leaving and arriving as they do; on a split island both faces' pieces part at one node and meet at
        /// another, and the track before is the double track. Otherwise a face's track is taken as it lies.
        /// </summary>
        public static IslandBase BaseOf(EntityManager em, Entity face)
        {
            var b = new IslandBase();
            Entity other = IslandFaces.Other(em, face);
            if (other == Entity.Null)
            {
                b.Refusal = IslandBase.NotAnIsland;
                return b;
            }

            Platform p = em.GetComponentData<Platform>(face), q = em.GetComponentData<Platform>(other);
            if ((p.IslandMade & IslandFaces.Split) != 0 && (q.IslandMade & IslandFaces.Split) != 0 &&
                ChainOf(em, p.Segment, b.NearChain, out Bezier3 line, out Entity startNode, out Entity endNode) &&
                ChainOf(em, q.Segment, b.FarChain, out _, out Entity farStart, out Entity farEnd) &&
                (startNode == farStart && endNode == farEnd || startNode == farEnd && endNode == farStart))
            {
                var both = new List<Entity>(b.NearChain);
                both.AddRange(b.FarChain);
                Entity restA = DoubleAt(em, startNode, both), restB = DoubleAt(em, endNode, both);
                CrossSection twin = restA != Entity.Null ? SegmentCrossSection.Read(em, restA)
                    : restB != Entity.Null ? SegmentCrossSection.Read(em, restB) : null;

                // The rest of the double track the split was cut from, laid again with it.
                float3 a = line.A, inA = math.normalizesafe(line.B - line.A), d = line.D, inD = math.normalizesafe(line.C - line.D);
                if (Plain(em, restA, both, 2))
                {
                    Outer(em.GetComponentData<RoadSegment>(restA), startNode, out a, out inA, out startNode);
                    b.NearChain.Insert(0, restA);
                    both.Insert(0, restA);
                }

                if (Plain(em, restB, both, 2))
                {
                    Outer(em.GetComponentData<RoadSegment>(restB), endNode, out d, out inD, out endNode);
                    b.NearChain.Add(restB);
                    both.Add(restB);
                }

                line = LineBetween(a, inA, d, inD);
                // The near face is the right-hand track's (IslandPlan.CheckSplit).
                bool held = RightOf(em, line, p.Segment);
                // No double track left at either end: made again from the two single tracks, each keeping its direction.
                twin ??= held ? TrackSplit.Twin(SectionAlong(em, line, q.Segment), SectionAlong(em, line, p.Segment))
                    : TrackSplit.Twin(SectionAlong(em, line, p.Segment), SectionAlong(em, line, q.Segment));
                b.Split = true;
                b.NearTrack = TrackOf(em, line, twin, startNode, endNode, both);
                b.NearMode = em.GetComponentData<RoadSegment>(p.Segment).Vertical;
                b.FarMode = b.NearMode;
                b.Near = held ? face : other;
                b.Far = held ? other : face;
                if (!held)
                {
                    var swap = new List<Entity>(b.NearChain);
                    b.NearChain.Clear();
                    b.NearChain.AddRange(b.FarChain);
                    b.FarChain.Clear();
                    b.FarChain.AddRange(swap);
                }

                (b.From, b.To) = Stretch(em, em.GetComponentData<Platform>(b.Near), b.NearTrack);
                b.Side = -1;
                return b;
            }

            b.NearChain.Clear();
            b.FarChain.Clear();
            b.Near = face;
            b.Far = other;
            b.NearTrack = Before(em, p, b.NearChain, out b.NearMode);
            b.FarTrack = Before(em, q, b.FarChain, out b.FarMode);
            if (b.NearTrack == null || b.FarTrack == null)
            {
                b.Refusal = PlatformPlan.NoTrack;
                return b;
            }

            (b.From, b.To) = Stretch(em, p, b.NearTrack);
            RoadSegment s = em.GetComponentData<RoadSegment>(p.Segment);
            float tb = b.NearTrack.Arc.TAt((b.From + b.To) * 0.5f);
            float ts = s.Curve.ClosestT(b.NearTrack.Curve.Position(tb));
            bool same = math.dot(s.Curve.Direction(ts), b.NearTrack.Curve.Direction(tb)) >= 0f;
            b.Side = same ? p.Side : -p.Side;
            return b;
        }

        /// <summary>A single track's cross-section, looking along <paramref name="line"/> (its direction, walls and pipes turned where <paramref name="segment"/> runs the other way).</summary>
        static CrossSection SectionAlong(EntityManager em, Bezier3 line, Entity segment)
        {
            CrossSection section = SegmentCrossSection.Read(em, segment);
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            float3 middle = s.Curve.Position(0.5f);
            bool same = math.dot(s.Curve.Direction(0.5f), line.Direction(line.ClosestT(middle))) >= 0f;
            return same ? section : section.Reversed();
        }

        /// <summary>A face's track before the island: the line its moved pieces replaced, else its segment as it lies.</summary>
        static PlatformTrack Before(EntityManager em, in Platform p, List<Entity> chain, out RoadVerticalMode mode)
        {
            mode = em.Exists(p.Segment) && em.HasComponent<RoadSegment>(p.Segment) ? em.GetComponentData<RoadSegment>(p.Segment).Vertical : default;
            if ((p.IslandMade & IslandFaces.Moved) != 0 && ChainOf(em, p.Segment, chain, out Bezier3 line, out Entity a, out Entity b))
            {
                return TrackOf(em, line, SegmentCrossSection.Read(em, p.Segment), a, b, chain);
            }

            chain.Clear();
            return StationQueries.Track(em, p.Segment);
        }

        /// <summary>
        /// The pieces of a move round <paramref name="segment"/> (the stretch along the island): it and the segment beyond
        /// each of its ends where that end is a plain node (two arms), the curves out and back; beyond those, where the node
        /// is plain again, the rest of the track the move was cut from (when no other platform stands on it), so the track
        /// is laid again whole. <paramref name="line"/> is the line they replace, from the outer end of the first to the
        /// outer end of the last, leaving and arriving in their directions; <paramref name="start"/> and
        /// <paramref name="end"/> its outer nodes.
        /// </summary>
        static bool ChainOf(EntityManager em, Entity segment, List<Entity> chain, out Bezier3 line, out Entity start, out Entity end)
        {
            line = default;
            start = end = Entity.Null;
            chain.Clear();
            if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return false;
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            Entity before = Beyond(em, s.Start, segment), after = Beyond(em, s.End, segment);
            if (before == Entity.Null || after == Entity.Null || before == after) return false;
            Outer(em.GetComponentData<RoadSegment>(before), s.Start, out float3 a, out float3 inA, out start);
            Outer(em.GetComponentData<RoadSegment>(after), s.End, out float3 d, out float3 inD, out end);
            chain.Add(before);
            chain.Add(segment);
            chain.Add(after);

            // The rest of the track the move was cut from, on both sides.
            Entity rest = Beyond(em, start, before);
            if (Plain(em, rest, chain, TrackSpread.TracksOf(SegmentCrossSection.Read(em, segment))))
            {
                Outer(em.GetComponentData<RoadSegment>(rest), start, out a, out inA, out start);
                chain.Insert(0, rest);
            }

            rest = Beyond(em, end, after);
            if (Plain(em, rest, chain, TrackSpread.TracksOf(SegmentCrossSection.Read(em, segment))))
            {
                Outer(em.GetComponentData<RoadSegment>(rest), end, out d, out inD, out end);
                chain.Add(rest);
            }

            line = LineBetween(a, inA, d, inD);
            return true;
        }

        /// <summary>The line from <paramref name="a"/> to <paramref name="d"/>, leaving and arriving along the given inward directions.</summary>
        static Bezier3 LineBetween(float3 a, float3 inA, float3 d, float3 inD)
        {
            float handle = math.distance(a.xz, d.xz) / 3f;
            return new Bezier3(a, a + inA * handle, d + inD * handle, d);
        }

        /// <summary>The far end of <paramref name="r"/> from <paramref name="inner"/>, the way into it from there, and its node there.</summary>
        static void Outer(in RoadSegment r, Entity inner, out float3 p, out float3 inward, out Entity node)
        {
            if (r.End == inner)
            {
                p = r.Curve.A;
                inward = r.Curve.Direction(0f);
                node = r.Start;
            }
            else
            {
                p = r.Curve.D;
                inward = -r.Curve.Direction(1f);
                node = r.End;
            }
        }

        /// <summary>Whether a segment may be laid again with the island's track: not already taken, as many tracks, no platform on it.</summary>
        static bool Plain(EntityManager em, Entity segment, List<Entity> chain, int tracks) =>
            segment != Entity.Null && em.Exists(segment) && em.HasComponent<RoadSegment>(segment) && !chain.Contains(segment) &&
            TrackSpread.TracksOf(SegmentCrossSection.Read(em, segment)) == tracks && StationQueries.PlatformsOn(em, segment).Count == 0;

        /// <summary>The other segment at a plain node (two arms), or null.</summary>
        static Entity Beyond(EntityManager em, Entity node, Entity segment)
        {
            if (StationQueries.Arms(em, node) != 2) return Entity.Null;
            foreach (NodeSegment n in em.GetBuffer<NodeSegment>(node, true))
            {
                if (n.Segment != segment) return n.Segment;
            }

            return Entity.Null;
        }

        /// <summary>The double track meeting <paramref name="node"/> other than <paramref name="chain"/>, or null.</summary>
        static Entity DoubleAt(EntityManager em, Entity node, List<Entity> chain)
        {
            if (node == Entity.Null || !em.HasBuffer<NodeSegment>(node)) return Entity.Null;
            foreach (NodeSegment n in em.GetBuffer<NodeSegment>(node, true))
            {
                if (chain.Contains(n.Segment)) continue;
                if (TrackSpread.TracksOf(SegmentCrossSection.Read(em, n.Segment)) == 2) return n.Segment;
            }

            return Entity.Null;
        }

        /// <summary>Whether <paramref name="segment"/>'s middle lies right of <paramref name="line"/>.</summary>
        static bool RightOf(EntityManager em, in Bezier3 line, Entity segment)
        {
            float3 m = em.GetComponentData<RoadSegment>(segment).Curve.Position(0.5f);
            float t = line.ClosestT(m, 64);
            float3 d = m - line.Position(t);
            return math.dot(d.xz, line.Right(t).xz) > 0f;
        }

        /// <summary>A track as it would stand along <paramref name="line"/>, its ends junctions as they would be once <paramref name="chain"/> is one segment again.</summary>
        static PlatformTrack TrackOf(EntityManager em, in Bezier3 line, CrossSection section, Entity start, Entity end, List<Entity> chain)
        {
            int ArmsAfter(Entity node)
            {
                int arms = StationQueries.Arms(em, node), mine = 0;
                if (node != Entity.Null && em.HasBuffer<NodeSegment>(node))
                {
                    foreach (NodeSegment n in em.GetBuffer<NodeSegment>(node, true))
                    {
                        if (chain.Contains(n.Segment)) mine++;
                    }
                }

                return arms - mine + 1;
            }

            int startArms = ArmsAfter(start), endArms = ArmsAfter(end);
            float clear = PlatformTrack.SwitchClear(section);
            return new PlatformTrack
            {
                Curve = line, Section = section,
                StartJunction = startArms >= 3, EndJunction = endArms >= 3,
                StartClear = clear, EndClear = clear,
                StartDeadEnd = startArms <= 1, EndDeadEnd = endArms <= 1,
            };
        }

        /// <summary>A face's stretch along <paramref name="track"/>: its ends seen on it.</summary>
        static (float from, float to) Stretch(EntityManager em, in Platform p, PlatformTrack track)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(p.Segment);
            var arc = new ArcLength(s.Curve);
            float3 a = s.Curve.Position(arc.TAt(p.From)), b = s.Curve.Position(arc.TAt(p.To));
            float fa = track.Arc.DistanceAt(track.Curve.ClosestT(a, 64)), fb = track.Arc.DistanceAt(track.Curve.ClosestT(b, 64));
            return (math.min(fa, fb), math.max(fa, fb));
        }

        /// <summary>
        /// The check for resizing island <paramref name="b"/> to <paramref name="from"/>–<paramref name="to"/> along its near
        /// track before the island, <paramref name="width"/> wide (the tool's preview and the command call it): as drawing
        /// it there afresh, the island's own faces and pieces left out of what stands in the way.
        /// </summary>
        public static IslandPlan CheckResize(EntityManager em, IslandBase b, float from, float to, float width, in PlatformOptions options = default)
        {
            if (b == null || b.Refusal != null || b.NearTrack == null)
            {
                return IslandPlan.Check(null, from, to, 1, null, width, options);
            }

            Platform near = em.GetComponentData<Platform>(b.Near), far = em.GetComponentData<Platform>(b.Far);
            SpreadSite Site(bool isNear)
            {
                var site = new SpreadSite();
                site.Own.Add(b.Near);
                site.Own.Add(b.Far);
                if (b.Split)
                {
                    site.Chain.AddRange(b.NearChain);
                    site.Chain.AddRange(b.FarChain);
                    site.Base = b.NearTrack.Curve;
                    return site;
                }

                List<Entity> chain = isNear ? b.NearChain : b.FarChain, otherChain = isNear ? b.FarChain : b.NearChain;
                if (chain.Count > 0) site.Chain.AddRange(chain);
                else site.Chain.Add(isNear ? near.Segment : far.Segment);
                foreach (Entity e in otherChain) site.Skip.Add(e);
                site.Skip.Add(isNear ? far.Segment : near.Segment);
                site.Base = (isNear ? b.NearTrack : b.FarTrack).Curve;
                return site;
            }

            if (b.Split)
            {
                SpreadSite both = Site(true);
                return IslandPlan.CheckSplit(b.NearTrack, from, to, width, options, null, (spread, right) => CheckSite(em, both, spread));
            }

            SpreadSite nearSite = Site(true), farSite = Site(false);
            return IslandPlan.Check(b.NearTrack, from, to, b.Side, b.FarTrack, width, options, null,
                (spread, isNear) => CheckSite(em, isNear ? nearSite : farSite, spread));
        }

        /// <summary>
        /// Lays <paramref name="chain"/> (the pieces of an earlier move, checked by the caller) again as one segment along
        /// <paramref name="line"/> with <paramref name="section"/>, joining the chain's outer nodes; the new segment, or null
        /// with <paramref name="refusal"/> (the chain is then laid again as it was). This is the one place the game joins
        /// segments with things on them (#1553; <see cref="RoadNetworkEditor.JoinAgain"/> joins bare ones): the other platforms and the drawn street stops on the pieces go onto the new segment, and so
        /// does what the player set on them (#1545, <see cref="TakenTrack"/>) and at the junctions at the chain's ends (#1653,
        /// <see cref="RelaidJunctions"/>). <paramref name="was"/>, when given, gets the
        /// pieces, to sign each stretch as it was once the track is cut again (<see cref="TakenTrack.SignAgain"/>).
        /// </summary>
        public static Entity Restore(EntityManager em, IReadOnlyList<Entity> chain, in Bezier3 line, CrossSection section, RoadVerticalMode mode,
            TerraformContext context, ref TerraformResult grading, ref RoadGrading.StructureResult structures, out string refusal, List<TakenTrack> was = null)
        {
            refusal = null;
            RelaidJunctions junctions = RelaidJunctions.Of(em, chain);
            var taken = new List<TakenTrack>();
            var pieces = new List<Entity>();
            var sides = new List<Core.Setup.TrafficSides>();   // #1729: laid again for the sides they had
            foreach (Entity e in chain)
            {
                if (!em.Exists(e) || !em.HasComponent<RoadSegment>(e)) continue;
                sides.Add(SegmentSides.Of(em, e));
                taken.Add(TakenTrack.TakeUp(em, e));
                pieces.Add(e);
            }

            var created = new List<Entity>();
            Bezier3 curve = line;
            TerraformResult g = default;
            RoadGrading.StructureResult st = default;
            int built = RoadNetworkEditor.WithEndpointSnap(CutReach,
                () => RoadNetworkEditor.WithSides(sides.Count > 0 ? sides[0] : SegmentSides.OfMap,
                    () => RoadNetworkEditor.BuildRoad(em, curve, section, mode, context, out g, out st, null, TunnelLayout.Auto, default, created)));
            if (built == 0 || created.Count == 0)
            {
                refusal = RoadNetworkEditor.LastRefusedPlan != null ? RoadPlanText.Why(RoadNetworkEditor.LastRefusedPlan, section) : TrackSpread.NoRoom;
                for (int i = 0; i < taken.Count; i++)
                {
                    TakenTrack t = taken[i];
                    Core.Setup.TrafficSides had = sides[i];
                    var again = new List<Entity>();
                    RoadNetworkEditor.WithEndpointSnap(CutReach,
                        () => RoadNetworkEditor.WithSides(had, () => RoadNetworkEditor.AsItStood(() => RoadNetworkEditor.BuildRoad(em, t.Curve, t.Section, t.Mode, context, out _, out _, null, TunnelLayout.Auto, default, again))));
                    TakenTrack.GiveTo(em, new[] { t }, again);
                    junctions.Laid(pieces[i], again);
                }

                junctions.GiveBack(em);
                return Entity.Null;
            }

            TakenTrack.GiveTo(em, taken, created);
            foreach (Entity e in pieces) junctions.Laid(e, created);
            junctions.GiveBack(em);
            was?.AddRange(taken);

            grading = new TerraformResult { Volume = grading.Volume + g.Volume, Cost = grading.Cost + g.Cost };
            structures.Cost += st.Cost;
            return Longest(em, created);
        }
    }
}
