using System;
using System.Collections.Generic;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Disasters
{
    /// <summary>
    /// Roads, tracks and lines in a disaster (#1818): hit by the strongest blow along them (<see cref="LengthHit"/>), not by
    /// the one at their middle, and not at all where they lie too deep for what happens at the surface
    /// (<see cref="GroundReach"/>). Main thread, the same on every machine.
    /// </summary>
    public static class AlongLength
    {
        /// <summary>Hazards of the surface, which do not go down to a tunnel or a buried pipe. Shaking does, and water runs in.</summary>
        static bool OfTheSurface(DisasterHazard cause) => (cause & (DisasterHazard.Shaking | DisasterHazard.Water)) == 0;

        /// <summary>
        /// How high the roof of a road's or track's tunnel is over its running surface, metres; NaN when it has no tunnel.
        /// </summary>
        public static float RoofAbove(EntityManager em, Entity segment) => UndergroundTunnels.IsTunnel(em, segment)
            ? UndergroundTunnels.TunnelFrom(SegmentCrossSection.Read(em, segment)) - RoadEngineering.TunnelMinCover
            : float.NaN;

        /// <summary>Whether the surface at this point of a road or track is out of its reach, deep in a tunnel.</summary>
        static bool Deep(TerrainMap map, float3 p, float roofAbove) =>
            map != null && !float.IsNaN(roofAbove) && GroundReach.Spares(map.HeightAt(p.xz) - p.y - roofAbove, 0f);

        /// <summary>On a viaduct, or a floating tunnel clear of the bed: not on the ground, which is at <paramref name="ground"/> there.</summary>
        static bool ClearOfGround(in RoadSegment s, float y, float ground, bool stretch) =>
            (stretch && y - RoadEngineering.DeckDepth > ground) || (s.Vertical.Elevates() && y - ground >= RoadEngineering.ViaductFrom);

        /// <summary>How deep the deck, girder or arch reaches below the road there, metres, by its own design (#1765).</summary>
        static float DeckAt(EntityManager em, Entity e, in RoadSegment s, float t) =>
            KeptBridges.DepthAt(KeptBridges.Of(em, e), s.Length, t, Core.Roads.Bridges.BridgeRules.Current);

        /// <summary>Whether a segment's bridge spans the point at <paramref name="t"/>, give or take <paramref name="half"/>, and whether it is an end of the span, its support.</summary>
        static bool InSpan(EntityManager em, Entity e, float t, float half, out bool support)
        {
            support = false;
            if (!em.HasBuffer<RoadBridgeSpan>(e)) return false;
            foreach (RoadBridgeSpan span in em.GetBuffer<RoadBridgeSpan>(e, true))
            {
                if (t < span.T0 - half || t > span.T1 + half) continue;
                support = math.abs(t - span.T0) <= half || math.abs(t - span.T1) <= half;
                return true;
            }

            return false;
        }

        /// <summary>
        /// The blow along a segment, thousandths by <paramref name="at"/> (x, z); nothing where it is deep, unless
        /// <paramref name="reachesDeep"/>. With <paramref name="onGround"/> (debris, lava, ground that slides) nothing where it
        /// is on a deck over the ground either: whether the ground takes its supports, or comes up to it, is
        /// <see cref="GroundSettling"/>'s to say once it has moved.
        /// </summary>
        public static LengthHit OnSegment(EntityManager em, Entity e, in RoadSegment s, Func<float, float, int> at, int from = 1, bool reachesDeep = false, bool onGround = false)
        {
            TerrainMap map = MapSession.Current;
            RoadSegment segment = s;
            Bezier3 curve = s.Curve;
            float half = 0.5f / LengthHit.Steps(s.Length);
            bool stretch = onGround && UndergroundTunnels.IsStretch(em, e);
            float roof = float.NaN;
            bool asked = reachesDeep || !s.Vertical.Tunnels();
            return LengthHit.Along(s.Length, t =>
            {
                float3 p = curve.Position(t);
                int blow = at(p.x, p.z);
                if (blow <= 0) return 0;
                if (onGround && map != null)
                {
                    float ground = map.HeightAt(p.xz);
                    if (ClearOfGround(segment, p.y, ground, stretch) || (InSpan(em, e, t, half, out _) && p.y - DeckAt(em, e, segment, t) > ground)) return 0;
                }

                if (!asked)
                {
                    roof = RoofAbove(em, e);
                    asked = true;
                }

                return Deep(map, p, roof) ? 0 : blow;
            }, from);
        }

        /// <summary>The mean of a value along a segment (the trees over it), 0 where it is deep in a tunnel.</summary>
        public static float MeanOnSegment(EntityManager em, Entity e, in RoadSegment s, Func<float, float, float> at)
        {
            TerrainMap map = MapSession.Current;
            float roof = RoofAbove(em, e);
            int steps = LengthHit.Steps(s.Length);
            float sum = 0f;
            for (int k = 0; k <= steps; k++)
            {
                float3 p = s.Curve.Position(k / (float)steps);
                if (!Deep(map, p, roof)) sum += at(p.x, p.z);
            }

            return sum / (steps + 1);
        }

        /// <summary>The mean of a value along a straight line between two points.</summary>
        public static float MeanBetween(float3 a, float3 b, Func<float, float, float> at)
        {
            int steps = LengthHit.Steps(math.distance(a.xz, b.xz));
            float sum = 0f;
            for (int k = 0; k <= steps; k++)
            {
                float3 p = math.lerp(a, b, k / (float)steps);
                sum += at(p.x, p.z);
            }

            return sum / (steps + 1);
        }

        /// <summary>A line's two ends; false when one is gone.</summary>
        public static bool Ends(EntityManager em, in UtilityLine l, out float3 a, out float3 b)
        {
            a = b = default;
            if (!em.Exists(l.A) || !em.Exists(l.B) || !em.HasComponent<UtilityPoint>(l.A) || !em.HasComponent<UtilityPoint>(l.B)) return false;
            a = em.GetComponentData<UtilityPoint>(l.A).Position;
            b = em.GetComponentData<UtilityPoint>(l.B).Position;
            return true;
        }

        /// <summary>How deep the trench of a buried line is, metres; 0 for an overhead one, or one of a type no longer known.</summary>
        public static float TrenchOf(in UtilityLine l) => Trenches.Depth(UtilityCatalog.Line(l.Type.ToString()));

        /// <summary>The blow along a line.</summary>
        public static LengthHit OnLine(float3 a, float3 b, float lengthM, Func<float, float, int> at, int from = 1) => LengthHit.Along(lengthM, t =>
        {
            float3 p = math.lerp(a, b, t);
            return at(p.x, p.z);
        }, from);

        /// <summary>
        /// Moves the place of a road, a track or a line to where <paramref name="intensityAt"/> hits it hardest, within the box,
        /// and marks the stretches hit; an underground station's to the stair head hit hardest. False when nothing
        /// reaches it. Anything else is left as it is.
        /// </summary>
        internal static bool Narrow(EntityManager em, Entity e, ref DamageHit hit, Func<float, float, int> intensityAt, DisasterHazard cause,
            float minX, float minZ, float maxX, float maxZ)
        {
            if (hit.Target == DamageTarget.Transport && em.HasBuffer<StationEntrance>(e)) return AtStairs(em, e, ref hit, intensityAt, cause);
            if (hit.Target != DamageTarget.Road && hit.Target != DamageTarget.Line) return true;
            int At(float x, float z) => x < minX || x > maxX || z < minZ || z > maxZ ? 0 : intensityAt(x, z);
            int vulnerability = Math.Max(1, DamageRules.VulnerabilityPermille(hit.Target, cause));
            int from = (int)Math.Ceiling(DamageRules.DamagedFrom * 1000.0 / vulnerability); // the length that is damaged, not only touched
            LengthHit along;
            float3 place;
            if (hit.Target == DamageTarget.Road)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                float4 box = Box(s.Curve);
                if (box.x > maxX || box.z < minX || box.y > maxZ || box.w < minZ) return false;
                along = OnSegment(em, e, s, At, from, reachesDeep: !OfTheSurface(cause), onGround: (cause & DisasterHazard.Ground) != 0);
                place = s.Curve.Position(along.At);
            }
            else
            {
                UtilityLine l = em.GetComponentData<UtilityLine>(e);
                if (!Ends(em, l, out float3 a, out float3 b)) return true;
                if (OfTheSurface(cause) && TrenchOf(l) > 0f) return false;
                along = OnLine(a, b, l.Length, At, from);
                place = math.lerp(a, b, along.At);
            }

            if (along.None) return false;
            hit.X = place.x;
            hit.Z = place.z;
            hit.Reached = along.Reached;
            return true;
        }

        /// <summary>An underground station in a blow at the surface: by its stair heads, unless its box lies shallow.</summary>
        static bool AtStairs(EntityManager em, Entity e, ref DamageHit hit, Func<float, float, int> intensityAt, DisasterHazard cause)
        {
            if (!OfTheSurface(cause) || !StationSpared(em, e, 0f)) return true;
            int worst = 0;
            foreach (StationEntrance way in em.GetBuffer<StationEntrance>(e, true))
            {
                int blow = intensityAt(way.Position.x, way.Position.z);
                if (blow <= worst) continue;
                worst = blow;
                hit.X = way.Position.x;
                hit.Z = way.Position.z;
            }

            return worst > 0;
        }

        /// <summary>Whether an underground station's box is left in place when the ground over it changes by so much. <paramref name="changeM"/> has not reached its stored height yet.</summary>
        public static bool StationSpared(EntityManager em, Entity e, float changeM)
        {
            if (!em.HasComponent<UndergroundStation>(e) || !em.HasComponent<Transport.TransportFacility>(e)) return false;
            float ground = em.GetComponentData<Transport.TransportFacility>(e).Position.y;
            float top = Core.Underground.UndergroundStations.BoxTop(em.GetComponentData<UndergroundStation>(e).RailLevel, ground);
            return GroundReach.Spares(ground - top, changeM);
        }

        /// <summary>The box round a curve on the map: min x, min z, max x, max z.</summary>
        public static float4 Box(in Bezier3 c)
        {
            float2 lo = math.min(math.min(c.A.xz, c.B.xz), math.min(c.C.xz, c.D.xz)), hi = math.max(math.max(c.A.xz, c.B.xz), math.max(c.C.xz, c.D.xz));
            return new float4(lo, hi);
        }

        /// <summary>
        /// The points of a segment on ground that has just moved, at fixed steps and both ends: on the ground, in a tunnel, or
        /// on a deck (over a bridge's span, its ends its supports; on a viaduct, a pier every <see cref="RoadEngineering.PierSpacing"/>).
        /// </summary>
        public static List<GroundPoint> Points(EntityManager em, Entity e, in RoadSegment s, GroundChange change)
        {
            TerrainMap map = MapSession.Current;
            int steps = LengthHit.Steps(s.Length);
            var points = new List<GroundPoint>(steps + 1);
            float roof = RoofAbove(em, e);
            bool stretch = UndergroundTunnels.IsStretch(em, e);
            float nextPier = 0f;
            for (int k = 0; k <= steps; k++)
            {
                float t = k / (float)steps;
                float3 p = s.Curve.Position(t);
                float c = change.At(p.x, p.z);
                if (map == null)
                {
                    points.Add(GroundPoint.OnGround(c));
                    continue;
                }

                float ground = map.HeightAt(p.xz) - c; // as it was before
                float under = p.y - DeckAt(em, e, s, t) - ground;
                if (!float.IsNaN(roof) && ground > p.y)
                {
                    points.Add(GroundPoint.InTunnel(c, ground - p.y - roof));
                    continue;
                }

                bool deck = ClearOfGround(s, p.y, ground, stretch), support = false;
                if (deck && !stretch && t * s.Length >= nextPier - 1e-3f)
                {
                    support = true;
                    nextPier = t * s.Length + RoadEngineering.PierSpacing;
                }

                if (InSpan(em, e, t, 0.5f / steps, out bool end))
                {
                    deck = true;
                    support = end;
                }

                points.Add(deck ? GroundPoint.OnDeck(c, math.max(0f, under), support) : GroundPoint.OnGround(c));
            }

            return points;
        }
    }
}
