using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>Where a built platform is (#1388): its stretch of track and its edge, in the world.</summary>
    public struct PlatformExtent
    {
        public Entity Segment;
        /// <summary>The ends' curve parameters on the segment.</summary>
        public float T0, T1;
        public float Length;
        /// <summary>The ends on the track's centre line, and the middle of the platform there.</summary>
        public float3 Start, End, Middle;
        /// <summary>The ends of the platform edge, at the platform's top.</summary>
        public float3 EdgeStart, EdgeEnd;
        /// <summary>Metres from the segment's centre line to the edge, towards the platform's side.</summary>
        public float EdgeOffset;
    }

    /// <summary>
    /// What the other lanes ask about platforms, stations and parts (#1388): the platforms of a station or on a segment,
    /// a platform's station and extent, the track a platform would stand beside (<see cref="Track"/>, the Unity-free
    /// <see cref="PlatformTrack"/>), the one check every tool calls (<see cref="Check"/> → <see cref="PlatformPlan"/>), and
    /// the width at another speed (A8). Reads only; <see cref="StationEditor"/> changes things.
    /// </summary>
    public static class StationQueries
    {
        /// <summary>Whether any platform exists (the track editor's guard costs nothing in a city without).</summary>
        public static bool Any(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Platform>());
            return !q.IsEmptyIgnoreFilter;
        }

        /// <summary>Every platform, in persistent-id order (the same on every machine).</summary>
        public static List<Entity> Platforms(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Platform>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            return ById(em, all);
        }

        /// <summary>Entities sorted by persistent id (Entity.Index differs from one machine to the next).</summary>
        static List<Entity> ById(EntityManager em, NativeArray<Entity> entities)
        {
            var order = new List<(ulong id, Entity e)>(entities.Length);
            foreach (Entity e in entities) order.Add((PersistentIds.Of(em, e), e));
            order.Sort((a, b) => a.id.CompareTo(b.id));
            return order.ConvertAll(o => o.e);
        }

        /// <summary>Every station, by number.</summary>
        public static List<Entity> Stations(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Station>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            using NativeArray<Station> data = q.ToComponentDataArray<Station>(Allocator.Temp);
            var order = new List<(int number, ulong id, Entity e)>(all.Length);
            for (int i = 0; i < all.Length; i++) order.Add((data[i].Number, PersistentIds.Of(em, all[i]), all[i]));
            order.Sort((a, b) => a.number != b.number ? a.number.CompareTo(b.number) : a.id.CompareTo(b.id));
            return order.ConvertAll(o => o.e);
        }

        /// <summary>The platforms beside a segment, in order along it.</summary>
        public static List<Entity> PlatformsOn(EntityManager em, Entity segment)
        {
            var list = new List<(float from, ulong id, Entity e)>();
            if (segment == Entity.Null) return new List<Entity>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Platform>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            using NativeArray<Platform> data = q.ToComponentDataArray<Platform>(Allocator.Temp);
            for (int i = 0; i < all.Length; i++)
            {
                if (data[i].Segment == segment) list.Add((data[i].From, PersistentIds.Of(em, all[i]), all[i]));
            }

            list.Sort((a, b) => a.from != b.from ? a.from.CompareTo(b.from) : a.id.CompareTo(b.id));
            return list.ConvertAll(x => x.e);
        }

        /// <summary>A station's platforms, in persistent-id order.</summary>
        public static List<Entity> PlatformsOf(EntityManager em, Entity station)
        {
            var list = new List<Entity>();
            if (station == Entity.Null) return list;
            foreach (Entity p in Platforms(em))
            {
                if (em.GetComponentData<Platform>(p).Station == station) list.Add(p);
            }

            return list;
        }

        /// <summary>A station's parts, in persistent-id order.</summary>
        public static List<Entity> PartsOf(EntityManager em, Entity station)
        {
            if (station == Entity.Null) return new List<Entity>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            using NativeArray<StationPart> data = q.ToComponentDataArray<StationPart>(Allocator.Temp);
            using var mine = new NativeList<Entity>(Allocator.Temp);
            for (int i = 0; i < all.Length; i++)
            {
                if (data[i].Station == station) mine.Add(all[i]);
            }

            return ById(em, mine.AsArray());
        }

        /// <summary>The station a platform (or a part) belongs to; null when it is neither.</summary>
        public static Entity StationOf(EntityManager em, Entity platformOrPart)
        {
            if (platformOrPart == Entity.Null || !em.Exists(platformOrPart)) return Entity.Null;
            if (em.HasComponent<Platform>(platformOrPart)) return em.GetComponentData<Platform>(platformOrPart).Station;
            if (em.HasComponent<StationPart>(platformOrPart)) return em.GetComponentData<StationPart>(platformOrPart).Station;
            return Entity.Null;
        }

        /// <summary>
        /// The track a platform would stand beside, for <see cref="PlatformPlan.Check(PlatformTrack, float, float, int, float, in PlatformOptions, PlatformRules)"/>:
        /// the segment's curve and cross-section, and at each end whether it is a junction (three or more arms: a switch,
        /// a diamond, a junction; a platform keeps the line's switch length and the junction's own trim off it, A7) or a
        /// dead end. Null when the entity is no segment.
        /// </summary>
        public static PlatformTrack Track(EntityManager em, Entity segment)
        {
            if (MonorailStations.IsBeam(em, segment)) return MonorailStations.Track(em, segment);   // #1400: a monorail station's beam
            if (segment == Entity.Null || !em.Exists(segment) || !em.HasComponent<RoadSegment>(segment)) return null;
            RoadSegment data = em.GetComponentData<RoadSegment>(segment);
            CrossSection section = SegmentCrossSection.Read(em, segment);
            int startArms = Arms(em, data.Start), endArms = Arms(em, data.End);
            float clear = PlatformTrack.SwitchClear(section);
            return new PlatformTrack
            {
                Curve = data.Curve,
                Section = section,
                StartJunction = startArms >= 3,
                EndJunction = endArms >= 3,
                StartClear = math.max(clear, data.StartTrim),
                EndClear = math.max(clear, data.EndTrim),
                StartDeadEnd = startArms <= 1,
                EndDeadEnd = endArms <= 1,
            };
        }

        /// <summary>
        /// The curve a platform stands beside and how far its edge is from it on <paramref name="side"/> (#1400): a track
        /// segment's, or a monorail station's stretch of beam. False for neither (gone); the edge is then the default.
        /// </summary>
        public static bool CurveOf(EntityManager em, Entity segment, int side, out Bezier3 curve, out float edge)
        {
            curve = default;
            edge = PlatformGeometry.TrackToEdge;
            if (segment == Entity.Null || !em.Exists(segment)) return false;
            if (em.HasComponent<MonorailStationBeam>(segment))
            {
                MonorailStationBeam b = em.GetComponentData<MonorailStationBeam>(segment);
                curve = b.Curve;
                edge = b.EdgeOffset;
                return true;
            }

            if (!em.HasComponent<RoadSegment>(segment)) return false;
            curve = em.GetComponentData<RoadSegment>(segment).Curve;
            float e = PlatformGeometry.EdgeOffset(SegmentCrossSection.Read(em, segment), side);
            if (!float.IsNaN(e)) edge = e;
            return true;
        }

        /// <summary>How many segments meet at a node.</summary>
        public static int Arms(EntityManager em, Entity node) =>
            node != Entity.Null && em.Exists(node) && em.HasBuffer<NodeSegment>(node) ? em.GetBuffer<NodeSegment>(node, true).Length : 0;

        /// <summary>
        /// The one check (#1387): a platform from <paramref name="from"/> to <paramref name="to"/> metres along
        /// <paramref name="segment"/>, on <paramref name="side"/>, <paramref name="width"/> wide, as its track's kind at the
        /// track's speed limit. The platform tool's preview and its command, the line tool and presets all call this.
        /// </summary>
        public static PlatformPlan Check(EntityManager em, Entity segment, float from, float to, int side, float width,
            in PlatformOptions options = default, PlatformRules rules = null)
        {
            PlatformTrack track = Track(em, segment);
            return PlatformPlan.Check(track ?? new PlatformTrack(), from, to, side, width, options, rules);
        }

        /// <summary>As <see cref="Check"/>, for another kind or speed (a line of another kind calling, A6; a line's speed, A8).</summary>
        public static PlatformPlan Check(EntityManager em, Entity segment, float from, float to, int side, float width, PlatformKind kind, float speedKmh,
            in PlatformOptions options = default, PlatformRules rules = null)
        {
            PlatformTrack track = Track(em, segment);
            return PlatformPlan.Check(track ?? new PlatformTrack(), from, to, side, width, kind, speedKmh, options, rules);
        }

        /// <summary>The options a built platform is checked with (its flags, height and taper).</summary>
        public static PlatformOptions OptionsOf(in Platform p) => new PlatformOptions
        {
            Exempt = p.Exempt,
            Legacy = p.Legacy,
            HeightMm = p.HeightMm,
            EndWidth = p.EndWidth,
            Island = p.IsIsland,   // #1397: a face of an island is judged with the island's widths
        };

        /// <summary>A built platform checked again as it stands (its geometry: edge, back, outline; and what it breaks now).</summary>
        public static PlatformPlan Plan(EntityManager em, Entity platform, PlatformRules rules = null)
        {
            Platform p = em.GetComponentData<Platform>(platform);
            return Check(em, p.Segment, p.From, p.To, p.Side, p.Width, p.Kind, Track(em, p.Segment)?.SpeedKmh ?? 0f, OptionsOf(p), rules);
        }

        /// <summary>A built platform's stretch of track and edge in the world, without judging it.</summary>
        public static PlatformExtent Extent(EntityManager em, Entity platform)
        {
            Platform p = em.GetComponentData<Platform>(platform);
            var extent = new PlatformExtent { Segment = p.Segment, Length = p.Length };
            if (!CurveOf(em, p.Segment, p.Side, out Bezier3 curve, out float edge)) return extent;   // #1400: or a monorail beam
            var arc = new ArcLength(curve);
            float rise = p.HeightMm / 1000f;
            extent.T0 = arc.TAt(p.From);
            extent.T1 = arc.TAt(p.To);
            extent.EdgeOffset = edge;
            extent.Start = curve.Position(extent.T0);
            extent.End = curve.Position(extent.T1);
            extent.Middle = curve.Position(arc.TAt((p.From + p.To) * 0.5f));
            extent.EdgeStart = PlatformGeometry.Beside(curve, extent.T0, p.Side * edge, rise);
            extent.EdgeEnd = PlatformGeometry.Beside(curve, extent.T1, p.Side * edge, rise);
            return extent;
        }

        /// <summary>A built platform's outline on the ground (closed, edge then back).</summary>
        public static List<float2> Outline(EntityManager em, Entity platform)
        {
            Platform p = em.GetComponentData<Platform>(platform);
            var outline = new List<float2>();
            if (!CurveOf(em, p.Segment, p.Side, out Bezier3 curve, out float edge)) return outline;   // #1400: or a monorail beam
            PlatformGeometry.Lines(curve, new ArcLength(curve), p.From, p.To, p.Side, edge, p.Width, p.EndWidth, 0f, null, null, outline);
            return outline;
        }

        /// <summary>
        /// The platform's width judged at another speed (A8: a line's top speed or the track's limit raised), as the kind of
        /// line that would pass. The lines lane refuses a raise the platform does not allow.
        /// </summary>
        public static Judgement WidthAtSpeed(EntityManager em, Entity platform, float speedKmh, PlatformKind? kind = null, bool mixedTraffic = false) =>
            WidthAtSpeed(em.GetComponentData<Platform>(platform), speedKmh, kind, mixedTraffic);

        public static Judgement WidthAtSpeed(in Platform p, float speedKmh, PlatformKind? kind = null, bool mixedTraffic = false)
        {
            Judgement j = PlatformPlan.WidthAtSpeed(kind ?? p.Kind, p.Width, speedKmh, mixedTraffic, p.IsIsland);
            return p.Exempt && j.IsRefused ? new Judgement(LimitVerdict.Warn, j.Reason, j.Value, j.Bound) : j;
        }

        /// <summary>The platforms beside a segment too narrow for trains passing at <paramref name="speedKmh"/> (refused, A8).</summary>
        public static List<Entity> TooNarrowAt(EntityManager em, Entity segment, float speedKmh, bool mixedTraffic = false)
        {
            var list = new List<Entity>();
            foreach (Entity p in PlatformsOn(em, segment))
            {
                if (em.GetComponentData<Platform>(p).Legacy) continue; // an old station's platform never refused a faster train (#1396)
                if (WidthAtSpeed(em, p, speedKmh, null, mixedTraffic).IsRefused) list.Add(p);
            }

            return list;
        }

        /// <summary>
        /// The platform at a point on the map: the one whose outline holds it, else the nearest within
        /// <paramref name="radius"/>; null for none.
        /// </summary>
        public static Entity PlatformAt(EntityManager em, float3 point, float radius) => PlatformAt(em, point, radius, out _);

        /// <summary>As above; <paramref name="away"/> is how far the point is from its outline, 0 inside it.</summary>
        public static Entity PlatformAt(EntityManager em, float3 point, float radius, out float away)
        {
            Entity best = Entity.Null;
            float bestDistance = radius;
            away = 0f;
            var at = new float4(point.xz, point.xz);
            foreach (Entity p in Platforms(em))
            {
                // Far from its track: no outline worked out (the area bulldozer asks for each platform inside).
                Platform d0 = em.GetComponentData<Platform>(p);
                if (d0.Segment != Entity.Null && em.Exists(d0.Segment) && em.HasComponent<RoadSegment>(d0.Segment) &&
                    PlatformGeometry.Gap(at, em.GetComponentData<RoadSegment>(d0.Segment).Curve.BoundsXZ()) > d0.Width + 30f + radius) continue;
                List<float2> outline = Outline(em, p);
                if (outline.Count < 3) continue;
                if (PlatformGeometry.Inside(outline, point.xz)) return p;
                float d = float.PositiveInfinity;
                for (int i = 0; i < outline.Count; i++) d = math.min(d, PlatformGeometry.PointSegment(point.xz, outline[i], outline[(i + 1) % outline.Count]));
                if (d <= bestDistance)
                {
                    bestDistance = d;
                    best = p;
                }
            }

            away = best == Entity.Null ? float.PositiveInfinity : bestDistance;
            return best;
        }

        /// <summary>The platform whose track's middle (<see cref="PlatformExtent.Middle"/>) is within <paramref name="within"/> of a point on the map, the nearest in height; null for none.</summary>
        public static Entity PlatformNamed(EntityManager em, float3 point, float within)
        {
            Entity best = Entity.Null;
            float bestHeight = float.PositiveInfinity;
            var at = new float4(point.xz, point.xz);
            foreach (Entity p in Platforms(em))
            {
                Entity segment = em.GetComponentData<Platform>(p).Segment;
                if (segment == Entity.Null || !em.Exists(segment)) continue;
                if (em.HasComponent<RoadSegment>(segment) && PlatformGeometry.Gap(at, em.GetComponentData<RoadSegment>(segment).Curve.BoundsXZ()) > within) continue;
                float3 middle = Extent(em, p).Middle;
                float height = math.abs(middle.y - point.y);
                if (math.distance(middle.xz, point.xz) > within || height >= bestHeight) continue;
                bestHeight = height;
                best = p;
            }

            return best;
        }

        /// <summary>
        /// The stations with a platform within <paramref name="distance"/> of an outline (A2: drawn within the merge
        /// distance, it joins them), by number; <paramref name="except"/> left out.
        /// </summary>
        public static List<Entity> StationsNear(EntityManager em, IReadOnlyList<float2> outline, float distance, Entity except = default)
        {
            var found = new List<Entity>();
            if (outline == null || outline.Count < 3) return found;
            float4 box = PlatformGeometry.Bounds(outline);
            foreach (Entity p in Platforms(em))
            {
                if (p == except) continue;
                Platform data = em.GetComponentData<Platform>(p);
                if (data.Station == Entity.Null || found.Contains(data.Station)) continue;
                List<float2> other = Outline(em, p);
                if (other.Count < 3 || PlatformGeometry.Gap(box, PlatformGeometry.Bounds(other)) > distance) continue;
                if (PlatformGeometry.Distance(outline, other) <= distance) found.Add(data.Station);
            }

            found.Sort((a, b) => em.GetComponentData<Station>(a).Number.CompareTo(em.GetComponentData<Station>(b).Number));
            return found;
        }
    }
}
