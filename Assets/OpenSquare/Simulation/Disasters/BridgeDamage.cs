using System;
using System.Collections.Generic;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Shipping;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Disasters
{
    /// <summary>
    /// Roads on bridges in the shared damage model (#1765): priced and timed as the structure they stand on, paid by whoever
    /// owns them, judged where they stand on the ground and how high their deck is, and kept in the bridge's own state.
    /// </summary>
    public static class BridgeDamage
    {
        /// <summary>A road as the damage model sees it: its paving, its bridge as it stands, and who pays.</summary>
        public static void Describe(EntityManager em, Entity segment, ref DamageHit hit)
        {
            CrossSection section = SegmentCrossSection.Read(em, segment);
            hit.ValueCents = DamageRules.ValueCents(DamageTarget.Road, hit.Size);
            hit.CityPays = section == null || RoadCosts.OwnerOf(section) == TransportOwner.Municipal;
            if (!BridgeOperations.IsBridged(em, segment)) return;
            BridgeQuantities q = RoadNetworkEditor.StructureOf(em, segment, out double cost);
            hit.ValueCents += (long)math.round(cost * 100.0);
            hit.RebuildDays = (int)math.ceil(RoadWorksRules.Current.StructureDays(q));
        }

        /// <summary>
        /// How hard something on the ground hits a bridge (a road's or a canal's), thousandths: the worst of it where the bridge stands on the ground,
        /// and what reaches up to its deck (<paramref name="heightAt"/>, metres over the ground; null for nothing).
        /// </summary>
        public static int AtSupports(EntityManager em, Entity segment, Func<float, float, int> intensityAt, Func<float, float, float> heightAt = null)
        {
            if (em.HasComponent<CanalBridge>(segment)) return CanalBridgeDamage.AtSupports(em, segment, intensityAt, heightAt);
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            int worst = 0;
            foreach (RoadBridgeSpan span in em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true))
            {
                float3 a = s.Curve.Position(span.T0), b = s.Curve.Position(span.T1);
                worst = math.max(worst, math.max(intensityAt(a.x, a.z), intensityAt(b.x, b.z)));
                if (heightAt == null) continue;
                float under = BridgeRules.Current.DepthAt(span.Type, (span.T1 - span.T0) * s.Length, span.Form);
                for (int i = 1; i < 8; i++)
                {
                    float3 p = s.Curve.Position(math.lerp(span.T0, span.T1, i / 8f));
                    if (heightAt(p.x, p.z) >= p.y - under - GroundAt(p)) worst = math.max(worst, intensityAt(p.x, p.z));
                }
            }

            return worst;
        }

        static readonly List<(float x, float z)> s_Points = new List<(float x, float z)>();

        /// <summary>Whether any of a bridge's spans (a road's or a canal's) may lie in a box on the ground: the box round them all meets it.</summary>
        internal static bool Meets(EntityManager em, Entity bridge, float minX, float minZ, float maxX, float maxZ)
        {
            s_Points.Clear();
            if (em.HasComponent<CanalBridge>(bridge))
            {
                DamageTargetKind.Owning(em, bridge)?.Footprint(em, bridge, s_Points);
            }
            else
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(bridge);
                foreach (RoadBridgeSpan span in em.GetBuffer<RoadBridgeSpan>(bridge, isReadOnly: true))
                {
                    for (int i = 0; i <= 4; i++)
                    {
                        float3 p = s.Curve.Position(math.lerp(span.T0, span.T1, i / 4f));
                        s_Points.Add((p.x, p.z));
                    }
                }
            }

            float2 min = float.PositiveInfinity, max = float.NegativeInfinity;
            foreach ((float x, float z) in s_Points)
            {
                min = math.min(min, new float2(x, z));
                max = math.max(max, new float2(x, z));
            }

            return min.x <= maxX && max.x >= minX && min.y <= maxZ && max.y >= minZ;
        }

        /// <summary>
        /// What a tsunami standing at <paramref name="level"/> does to a bridge, thousandths: it takes the deck, or leaves it
        /// (<see cref="BridgeUpkeep.WashedAway"/>), by the span its water stands highest at against the girders.
        /// </summary>
        public static int Tsunami(EntityManager em, Entity segment, Func<float, float, float> depthAt, uint seed, int disasterId)
        {
            double chance = em.HasComponent<CanalBridge>(segment) ? CanalBridgeDamage.WashedAway(em, segment, depthAt) : WashedAway(em, segment, depthAt);
            if (chance <= 0.0) return 0;
            DisasterRandom random = DisasterRandom.For(seed, TsunamiStream, disasterId, Core.Saving.PersistentIds.Of(em, segment));
            return random.NextDouble() < chance ? 1000 : 0;
        }

        /// <summary>The chance that this water washes a road bridge's deck away.</summary>
        static double WashedAway(EntityManager em, Entity segment, Func<float, float, float> depthAt)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            double chance = 0.0;
            foreach (RoadBridgeSpan span in em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true))
            {
                float under = BridgeRules.Current.DepthAt(span.Type, (span.T1 - span.T0) * s.Length, span.Form);
                for (int i = 0; i <= 4; i++)
                {
                    float3 p = s.Curve.Position(math.lerp(span.T0, span.T1, i / 4f));
                    chance = math.max(chance, BridgeUpkeep.WashedAway(depthAt(p.x, p.z), p.y - under - GroundAt(p)));
                }
            }

            return chance;
        }

        const uint TsunamiStream = 0x7B21u;

        static float GroundAt(float3 p) => MapSession.HasMap ? MapSession.Current.HeightAt(p.xz) : 0f;

        /// <summary>Puts a blow into the bridge's state: decay for good if nothing is done, and an inspection when it is mended.</summary>
        public static void Hurt(EntityManager em, Entity segment, DamageRecord r)
        {
            if (!BridgeOperations.IsBridged(em, segment)) return;
            if (!BridgeUpkeepSession.TryGet(segment, out BridgeCell c)) c = BridgeCell.New(BridgeOperations.Today(em));
            if (r.Before < 0) r.Before = (int)math.round(math.saturate(BridgeUpkeep.Condition(c)) * 1000f);
            c.Decay = math.saturate(1f - r.Before / 1000f + BridgeUpkeep.DecayOf(r.SeverityPermille));
            BridgeUpkeepSession.Put(segment, c);
        }

        /// <summary>A bridge mended: new when all of it was rebuilt from nothing, else as it was before, its rebuilt spans new (#1818), with an inspection due. The road network is committed.</summary>
        public static void Mended(EntityManager em, Entity segment, DamageRecord r)
        {
            if (!BridgeOperations.IsBridged(em, segment)) return;
            long day = BridgeOperations.Today(em);
            if (!BridgeUpkeepSession.TryGet(segment, out BridgeCell c)) c = BridgeCell.New(day);
            bool rebuilt = r.PeakPermille >= DamageRules.DestroyedFrom;
            float share = r.Reached?.Covered ?? 1f;
            if (rebuilt && share > 0.999f)
            {
                c.Works = BridgeWorksKind.Replacement;
                BridgeOperations.WorksDone(ref c, day, BridgeUpkeep.Current);
            }
            else
            {
                if (r.Before >= 0) c.Decay = math.saturate((1f - r.Before / 1000f) * (rebuilt ? 1f - share : 1f));
                if (!c.AsBefore) c.InspectedDay = math.min(c.InspectedDay, day - BridgeUpkeep.Current.InspectionYearsHere * (long)BridgeUpkeep.DaysPerYear);
            }

            BridgeUpkeepSession.Put(segment, c);
            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(segment).Start); // it is drawn whole again
        }
    }
}
