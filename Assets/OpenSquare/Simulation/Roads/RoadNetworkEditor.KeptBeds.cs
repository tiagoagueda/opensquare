using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// What a city import's grading leaves alone (#1205, #1207): while <see cref="WithKeptBeds{T}"/> runs, a piece being built
    /// keeps its cuttings and embankments off the beds of the motorways and trunk roads near it (<see cref="KeptBeds"/>), those
    /// built and those still to come in its batch. Read from the network each time, so every machine keeps the same ones.
    /// The player's roads are graded as they always were.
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

        /// <summary>The beds near a road about to be graded, from the network (not <paramref name="self"/>) and <paramref name="toCome"/>; null for none. <paramref name="all"/>: every road's and railway's, with the slopes beside them (<see cref="GradeDrawnBeds(EntityManager)"/>). The road itself may also be given by its lasting key; <paramref name="read"/> holds the roads read so far, for many beds near each other.</summary>
        public static KeptBeds KeptBeside(EntityManager em, KeptBeds.Strip own, IReadOnlyList<KeptBeds.Strip> toCome, Entity self = default, bool all = false,
            ulong selfKey = 0, Dictionary<Entity, KeptBeds.Strip> read = null)
        {
            float4 box = BoxOf(own, own.HalfWidth + Terraformer.MaxEmbankmentWidth + KeptBeds.Margin);
            var kept = new KeptBeds(own, all ? Terraformer.MaxEmbankmentWidth : 0f);
            foreach ((Entity entity, RoadSegment data) in SegmentsNear(em, box))
            {
                if (entity == self || data.Vertical.Tunnels() || !em.HasComponent<RoadCrossSectionInfo>(entity)) continue;
                RoadCrossSectionInfo info = em.GetComponentData<RoadCrossSectionInfo>(entity);
                if (!all && info.Class != RoadClass.Motorway && info.Class != RoadClass.Trunk) continue;
                float4 bounds = data.Curve.BoundsXZ();
                if (Apart(bounds, box, info.HalfWidth)) continue;
                if (selfKey != 0 && OrderKey(em, entity) == selfKey) continue;
                KeptBeds.Strip strip = null;
                if (read == null) strip = StripOf(em, entity, data, info.HalfWidth);
                else if (!read.TryGetValue(entity, out strip)) read[entity] = strip = StripOf(em, entity, data, info.HalfWidth).Thinned();
                kept.Add(strip);
            }

            if (toCome != null)
            {
                foreach (KeptBeds.Strip strip in toCome)
                {
                    if (strip != own && !Apart(BoxOf(strip, 0f), box, strip.HalfWidth)) kept.Add(strip);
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
