using System;
using System.Collections.Generic;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Disasters;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Shipping
{
    /// <summary>
    /// Canal bridges in the shared damage model (#1765): worth what building them costs, repaired in the share of the days that
    /// took, struck where they stand on the ground and where something reaches their trough, as a road's bridge
    /// (<see cref="BridgeDamage"/>). Out of use, the trough is dry and no boat crosses (<see cref="CanalBridgeLines.Holds"/>);
    /// the canal keeps its water behind the stop gates.
    /// </summary>
    public sealed class CanalBridgeDamage : DamageTargetKind
    {
        public override DamageTarget Target => DamageTarget.CanalBridge;
        public override ComponentType Component => ComponentType.ReadOnly<CanalBridge>();
        public override string BudgetLine => DisasterDamage.NetworksLine;

        public override bool Describe(EntityManager em, Entity e, ref DamageHit hit)
        {
            CanalBridge b = em.GetComponentData<CanalBridge>(e);
            if (b.UnderConstruction || b.ComingDown || CanalBridgeLines.Shape(em, e) is not CanalBridgeShape s) return false;
            float3 middle = s.Path.PositionAt((s.From + s.To) * 0.5f);
            hit.X = middle.x;
            hit.Z = middle.z;
            hit.Size = math.max(1f, s.To - s.From);
            hit.ValueCents = b.ValueCents;
            hit.RebuildDays = b.Days;
            return true;
        }

        public override void Footprint(EntityManager em, Entity e, List<(float x, float z)> into)
        {
            if (CanalBridgeLines.Shape(em, e) is not CanalBridgeShape s) return;
            float3 middle = s.Path.PositionAt((s.From + s.To) * 0.5f);
            into.Add((middle.x, middle.z));
            foreach (BridgeSpan span in s.Spans)
            {
                foreach (float along in new[] { span.From, span.To })
                {
                    float3 p = s.Path.PositionAt(along);
                    into.Add((p.x, p.z));
                }
            }
        }

        public override void Remove(EntityManager em, Entity e)
        {
            if (em.HasComponent<CanalBridge>(e)) CanalBridgeLines.Remove(em, em.GetComponentData<CanalBridge>(e).Number);
        }

        public override void OutOfUse(EntityManager em, Entity e) => CanalBridgeLines.Touch();

        public override void Restored(EntityManager em, Entity e) => CanalBridgeLines.Touch();

        /// <summary>The year it was finished, or 0 where that is not known.</summary>
        internal static int BuiltYear(EntityManager em, Entity e)
        {
            long day = em.GetComponentData<CanalBridge>(e).OpenedDay;
            return day != 0 ? GameCalendar.YearOf(day * GameCalendar.MsPerDay) : 0;
        }

        /// <summary><see cref="BridgeDamage.AtSupports"/> for a canal bridge.</summary>
        internal static int AtSupports(EntityManager em, Entity e, Func<float, float, int> intensityAt, Func<float, float, float> heightAt)
        {
            int worst = 0;
            if (CanalBridgeLines.Shape(em, e) is not CanalBridgeShape s) return worst;
            foreach (BridgeSpan span in s.Spans)
            {
                float under = s.Rules.DepthAt(span.Type, span.Length, span.Form);
                for (int i = 0; i <= 8; i++)
                {
                    float3 p = s.Path.PositionAt(math.lerp(span.From, span.To, i / 8f));
                    bool foot = i == 0 || i == 8;
                    if (foot || (heightAt != null && heightAt(p.x, p.z) >= p.y - under - GroundAt(p))) worst = math.max(worst, intensityAt(p.x, p.z));
                }
            }

            return worst;
        }

        /// <summary>The chance that a tsunami washes its trough away.</summary>
        internal static double WashedAway(EntityManager em, Entity e, Func<float, float, float> depthAt)
        {
            double chance = 0.0;
            if (CanalBridgeLines.Shape(em, e) is not CanalBridgeShape s) return chance;
            foreach (BridgeSpan span in s.Spans)
            {
                float under = s.Rules.DepthAt(span.Type, span.Length, span.Form);
                for (int i = 0; i <= 4; i++)
                {
                    float3 p = s.Path.PositionAt(math.lerp(span.From, span.To, i / 4f));
                    chance = math.max(chance, BridgeUpkeep.WashedAway(depthAt(p.x, p.z), p.y - under - GroundAt(p)));
                }
            }

            return chance;
        }

        static float GroundAt(float3 p) => MapSession.HasMap ? MapSession.Current.HeightAt(p.xz) : 0f;
    }
}
