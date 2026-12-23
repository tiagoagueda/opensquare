using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// What a city import's grading leaves alone (#1205, #1207): while <see cref="WithKeptBeds{T}"/> runs, a piece being built
    /// keeps its cuttings and embankments off the beds of the motorways and trunk roads near it (<see cref="KeptBeds"/>), those
    /// built and those still to come in its batch. Read from the network each time, so every machine keeps the same ones.
    /// The player's roads are graded as they always were. The bed planned for the road being built is its own (#1238).
    /// </summary>
    public static partial class RoadNetworkEditor
    {
        /// <summary>A bed's points are this far apart, metres.</summary>
        const float KeptStep = 6f;

        static IReadOnlyList<KeptBeds.Strip> s_KeptToCome;

        /// <summary>Runs <paramref name="build"/> with the beds beside each road kept; <paramref name="toCome"/> are the batch's own.</summary>
        public static T WithKeptBeds<T>(IReadOnlyList<KeptBeds.Strip> toCome, System.Func<T> build)
        {
            IReadOnlyList<KeptBeds.Strip> before = s_KeptToCome;
            s_KeptToCome = toCome ?? System.Array.Empty<KeptBeds.Strip>();
            try
            {
                return build();
            }
            finally
            {
                s_KeptToCome = before;
            }
        }

        static KeptBeds KeptBy(EntityManager em, Entity segment, in RoadSegment data, float halfWidth) =>
            s_KeptToCome == null ? null : KeptBeside(em, StripOf(em, segment, data, halfWidth), s_KeptToCome, segment);

        /// <summary>The beds near a road about to be graded, from the network (not <paramref name="self"/>) and <paramref name="toCome"/>; null for none. <paramref name="all"/>: every road's and railway's, with the slopes beside them (<see cref="GradeDrawnBeds(EntityManager)"/>). The road itself may also be given by its lasting key; <paramref name="read"/> holds the roads read so far, for many beds near each other. <paramref name="ownToCome"/>: one of <paramref name="toCome"/> may be the bed planned for this very road, which is no other road's where it lies along it (<see cref="KeptBeds.NotAlong"/>, #1238).</summary>
        public static KeptBeds KeptBeside(EntityManager em, KeptBeds.Strip own, IReadOnlyList<KeptBeds.Strip> toCome, Entity self = default, bool all = false,
            ulong selfKey = 0, Dictionary<Entity, List<KeptBeds.Strip>> read = null, bool ownToCome = false)
        {
            float4 box = BoxOf(own, own.HalfWidth + Terraformer.MaxEmbankmentWidth + KeptBeds.Margin);
            var kept = new KeptBeds(own, all ? Terraformer.MaxEmbankmentWidth : 0f);
            foreach ((Entity entity, RoadSegment data) in SegmentsNear(em, box))
            {
                if (entity == self || !em.HasComponent<RoadCrossSectionInfo>(entity)) continue;
                RoadCrossSectionInfo info = em.GetComponentData<RoadCrossSectionInfo>(entity);
                if (!all && info.Class != RoadClass.Motorway && info.Class != RoadClass.Trunk) continue;
                float4 bounds = data.Curve.BoundsXZ();
                if (Apart(bounds, box, info.HalfWidth)) continue;
                if (selfKey != 0 && OrderKey(em, entity) == selfKey) continue;
                List<KeptBeds.Strip> strips = null;
                if (read == null) strips = StripsOf(em, entity, data, info.HalfWidth);
                else if (!read.TryGetValue(entity, out strips))
                {
                    strips = StripsOf(em, entity, data, info.HalfWidth);
                    for (int i = 0; i < strips.Count; i++) strips[i] = strips[i].Thinned();
                    read[entity] = strips;
                }

                foreach (KeptBeds.Strip strip in strips) kept.Add(strip);
            }

            if (toCome != null)
            {
                // A road built by an import has a planned bed of its own among them (#1238): a new strip is made of the road
                // each time, so that bed was never the same object, and was kept beside the road like another road's.
                float4 line = ownToCome ? BoxOf(own, KeptBeds.OwnLine) : default;
                foreach (KeptBeds.Strip strip in toCome)
                {
                    if (strip == own) continue;
                    float4 bounds = BoxOf(strip, 0f);
                    if (Apart(bounds, box, strip.HalfWidth)) continue;
                    if (!ownToCome || Apart(bounds, line, 0f))
                    {
                        kept.Add(strip);
                        continue;
                    }

                    foreach (KeptBeds.Strip part in KeptBeds.NotAlong(strip, own)) kept.Add(part);
                }
            }

            return kept.Count > 0 || all ? kept : null;
        }

        static bool Apart(float4 a, float4 b, float reach) =>
            a.x - reach > b.z || a.z + reach < b.x || a.y - reach > b.w || a.w + reach < b.y;

        static float4 BoxOf(KeptBeds.Strip strip, float reach)
        {
            float4 box = new float4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            for (int k = 0; k < strip.X.Length; k++)
            {
                var p = new float2(strip.X[k], strip.Z[k]);
                box = new float4(math.min(box.xy, p), math.max(box.zw, p));
            }

            return new float4(box.xy - reach, box.zw + reach);
        }

        static KeptBeds.Strip StripOf(EntityManager em, Entity segment, in RoadSegment data, float halfWidth)
        {
            int n = math.max(2, (int)math.ceil(data.Curve.Length() / KeptStep) + 1);
            var strip = new KeptBeds.Strip
            {
                X = new float[n], Y = new float[n], Z = new float[n], HalfWidth = halfWidth, Deck = data.Vertical.Elevates(),
                Link = em.HasComponent<RoadCrossSectionInfo>(segment) && em.GetComponentData<RoadCrossSectionInfo>(segment).Link,
                StructureAtStart = StructureAt(em, data.Start, segment), StructureAtEnd = StructureAt(em, data.End, segment),
                FollowsGround = data.Vertical == RoadVerticalMode.FollowTerrain,
            };
            for (int k = 0; k < n; k++)
            {
                float3 p = data.Curve.Position(k / (float)(n - 1));
                strip.X[k] = p.x;
                strip.Y[k] = p.y;
                strip.Z[k] = p.z;
            }

            return strip;
        }

        /// <summary>
        /// The beds an import's grading keeps of every road whose bounds meet <paramref name="box"/> (min x, min z, max x, max z),
        /// with the segment each is of, as <see cref="KeptBeside"/> reads them: for the network audit's heights.tsv (#1238).
        /// </summary>
        public static List<(Entity Segment, KeptBeds.Strip Strip)> KeptNear(EntityManager em, float4 box)
        {
            var list = new List<(Entity, KeptBeds.Strip)>();
            foreach ((Entity entity, RoadSegment data) in SegmentsNear(em, box))
            {
                if (!em.HasComponent<RoadCrossSectionInfo>(entity)) continue;
                float half = em.GetComponentData<RoadCrossSectionInfo>(entity).HalfWidth;
                if (Apart(data.Curve.BoundsXZ(), box, half)) continue;
                foreach (KeptBeds.Strip strip in StripsOf(em, entity, data, half)) list.Add((entity, strip));
            }

            return list;
        }

        enum Kept : byte { Ground, Deck, Tunnel }

        /// <summary>
        /// A road's beds as the grading beside it keeps them (#1238): a road on the ground, one strip. A road that rises or sinks
        /// at an even grade, one strip for each stretch: on its embankment or in its cutting (a bed like any other: none was
        /// kept for a tunnelled road, and an elevated one was kept as a deck all along, so the roads beside them cut its
        /// embankment away or filled its cutting in, and it stood in the air or under the ground), on its bridge's spans (a deck)
        /// or in its tunnel (nothing: the hill over it is no road's bed). A deck all along, as before, where something else carries
        /// it (a landmark's deck, a shared structure: no spans of its own) or it stands <see cref="RoadEngineering.ViaductFrom"/> or
        /// more above the ground: kept as a bed, the deck of a bridge held the ground under it at its own height, and the roads
        /// passing under it were refused for want of clearance.
        /// </summary>
        static List<KeptBeds.Strip> StripsOf(EntityManager em, Entity segment, in RoadSegment data, float halfWidth)
        {
            var strips = new List<KeptBeds.Strip>(1);
            if (!data.Vertical.Elevates() || !MapSession.HasMap || em.HasComponent<LandmarkDeck>(segment) || em.HasComponent<SharedStructure>(segment))
            {
                strips.Add(StripOf(em, segment, data, halfWidth));
                return strips;
            }

            TerrainMap map = MapSession.Current;
            int n = math.max(2, (int)math.ceil(data.Curve.Length() / KeptStep) + 1);
            var ts = new List<float>(n + 4);
            for (int k = 0; k < n; k++) ts.Add(k / (float)(n - 1));
            var spans = new List<float2>();
            if (em.HasBuffer<RoadBridgeSpan>(segment))
            {
                foreach (RoadBridgeSpan span in em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true))
                {
                    var t = new float2(math.saturate(math.min(span.T0, span.T1)), math.saturate(math.max(span.T0, span.T1)));
                    spans.Add(t);
                    ts.Add(t.x);
                    ts.Add(t.y);
                }
            }

            ts.Sort();
            var points = new List<float3>(ts.Count);
            var at = new List<float>(ts.Count);
            foreach (float t in ts)
            {
                if (at.Count > 0 && t - at[at.Count - 1] <= 1e-6f) continue;
                at.Add(t);
                points.Add(data.Curve.Position(t));
            }

            // A piece's kind is that of its middle: a span's ends belong to the stretches on both sides.
            float tunnelFrom = data.Vertical.Tunnels() ? UndergroundTunnels.TunnelFrom(em, segment) : float.PositiveInfinity;
            var kinds = new Kept[points.Count - 1];
            for (int i = 0; i < kinds.Length; i++)
            {
                float mid = (at[i] + at[i + 1]) * 0.5f;
                float3 m = data.Curve.Position(mid);
                float ground = map.HeightAt(m.xz);
                kinds[i] = InSpan(spans, mid) || m.y - ground >= RoadEngineering.ViaductFrom ? Kept.Deck
                    : ground - m.y >= tunnelFrom ? Kept.Tunnel : Kept.Ground;
            }

            bool link = em.HasComponent<RoadCrossSectionInfo>(segment) && em.GetComponentData<RoadCrossSectionInfo>(segment).Link;
            bool atStart = StructureAt(em, data.Start, segment), atEnd = StructureAt(em, data.End, segment);
            for (int from = 0, i = 1; i <= kinds.Length; i++)
            {
                if (i < kinds.Length && kinds[i] == kinds[from]) continue;
                if (kinds[from] != Kept.Tunnel)
                {
                    // Points from..i; a structure goes on wherever the stretch meets another.
                    var strip = new KeptBeds.Strip
                    {
                        X = new float[i - from + 1], Y = new float[i - from + 1], Z = new float[i - from + 1], HalfWidth = halfWidth,
                        Deck = kinds[from] == Kept.Deck, Link = link,
                        StructureAtStart = from > 0 || atStart, StructureAtEnd = i < kinds.Length || atEnd,
                    };
                    for (int k = from; k <= i; k++)
                    {
                        strip.X[k - from] = points[k].x;
                        strip.Y[k - from] = points[k].y;
                        strip.Z[k - from] = points[k].z;
                    }

                    strips.Add(strip);
                }

                from = i;
            }

            return strips;
        }

        static bool InSpan(List<float2> spans, float t)
        {
            foreach (float2 span in spans)
            {
                if (t >= span.x && t <= span.y) return true;
            }

            return false;
        }

        /// <summary>Whether a bridge, viaduct or tunnel meets a node, other than <paramref name="self"/>.</summary>
        static bool StructureAt(EntityManager em, Entity node, Entity self)
        {
            if (!em.HasBuffer<NodeSegment>(node)) return false;
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true))
            {
                if (s.Segment == self || !em.Exists(s.Segment) || !em.HasComponent<RoadSegment>(s.Segment)) continue;
                RoadVerticalMode mode = em.GetComponentData<RoadSegment>(s.Segment).Vertical;
                if (mode.Elevates() || mode.Tunnels()) return true;
            }

            return false;
        }
    }
}
