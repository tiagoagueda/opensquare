using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Heliports and vertiports from parts on the map (issue #1423; docs/AVIATION.md
    /// "Heliports and vertiports"): a preset (<see cref="HeliportPresets"/>) laid out at a
    /// point and heading, checked (<see cref="HeliportReview.Check"/>: its refusals, with the
    /// buildings round it as obstacles; and the ground: inside the map, dry, clear of
    /// roads, buildings and other things) and built part by part. The heliports are
    /// <see cref="HeliShuttleSystem.Heliports"/>, saved by <see cref="HeliportSaveSection"/>.
    /// </summary>
    public static partial class HeliportEditor
    {
        /// <summary>Buildings within this many metres of a pad are obstacles to its surfaces (the surface's length and a little).</summary>
        public const float ObstacleReachM = 1_100f;

        /// <summary>The buildings (x, z, top above the ground, radius) within <see cref="ObstacleReachM"/> of a point.</summary>
        public static List<(float x, float z, float top, float radius)> Obstacles(EntityManager em, float x, float z)
        {
            var list = new List<(float x, float z, float top, float radius)>();
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>());
            using NativeArray<Building> all = query.ToComponentDataArray<Building>(Allocator.Temp);
            foreach (Building b in all)
            {
                float2 c = b.Footprint.Centre;
                float dx = c.x - x, dz = c.y - z;
                if (dx * dx + dz * dz > ObstacleReachM * ObstacleReachM) continue;
                list.Add((c.x, c.y, b.Height, math.max(b.Footprint.HalfSize.x, b.Footprint.HalfSize.y)));
            }

            return list;
        }

        /// <summary>
        /// Why a heliport laid out as <paramref name="plan"/> may not be built (untranslated), or null: the plan's
        /// refusals (<see cref="HeliportReview.Check"/>, with the buildings round it as obstacles; they are
        /// taken as on the pad's ground, so a roof pad's own building is no obstacle at its height) and the ground's.
        /// </summary>
        public static string Check(EntityManager em, AirportPlan plan, bool editor)
        {
            if (plan.Count(AirportPartKind.HeliPad) == 0) return Translations.Mark("A heliport needs a pad.");
            (float px, float pz) = plan.First(AirportPartKind.HeliPad).At;
            return HeliportParts.Refusal(null, plan, Obstacles(em, px, pz)) ?? GroundRefusal(em, plan, plan.Parts, default, editor);
        }

        /// <summary>The calendar day number, or <see cref="long.MinValue"/> before the clock runs.</summary>
        static long Today(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.TryGetSingleton(out SimClock clock) ? clock.DayNumber : long.MinValue;
        }

        /// <summary>What a preset heliport would cost there, cents, or 0 when it cannot be built.</summary>
        public static long PresetCostCents(EntityManager em, AirportPreset preset, float2 at, float headingDeg)
        {
            if (preset == null || preset.Kind != AirportPresetKind.Heliport) return 0;
            AirportPlan plan = PresetPlan(em, preset, at, headingDeg, long.MinValue);
            return Check(em, plan, true) == null ? plan.CostCents + WoodCents(plan.Parts) : 0;
        }

        /// <summary>
        /// Builds a preset heliport or vertiport: each part in its own time, open when the last
        /// is (the scenario editor's at once and free). Null and a reason (untranslated) when it
        /// cannot go there.
        /// </summary>
        public static Heliport PlacePreset(EntityManager em, AirportPreset preset, float2 at, float headingDeg, bool editor, out string reason, out long costCents)
        {
            costCents = 0;
            HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
            if (system == null)
            {
                reason = Translations.Mark("No city is open.");
                return null;
            }

            if (preset == null || preset.Kind != AirportPresetKind.Heliport)
            {
                reason = Translations.Mark("Unknown airport type.");
                return null;
            }

            long today = Today(em);
            AirportPlan plan = PresetPlan(em, preset, at, headingDeg, long.MinValue);
            Schedule(plan.Parts, today, editor);
            reason = Check(em, plan, editor);
            if (reason != null) return null;
            if (editor) foreach (AirportPart p in plan.Parts) p.CostCents = 0;
            costCents = plan.CostCents;
            var heliport = new Heliport { PresetId = preset.Id, CostCents = costCents, OpensDay = plan.LastOpensDay, Plan = plan };
            if (system.Heliports.Add(heliport) == null)
            {
                reason = Translations.Mark("There are as many heliports as a city can run.");
                costCents = 0;
                return null;
            }

            Zoning.WoodlandWorks.FellForCity(Zoning.WoodlandWorks.OfRects(GroundsOf(plan.Parts)), editor); // #1823
            return heliport;
        }

        /// <summary>Removes the heliport whose pad is nearest <paramref name="at"/> within <paramref name="radius"/> metres; whether one went.</summary>
        public static bool Remove(EntityManager em, float2 at, float radius)
        {
            HeliShuttleSystem system = HeliShuttleSystem.Of(em.World);
            if (system == null) return false;
            Heliport nearest = null;
            float best = radius * radius;
            foreach (Heliport h in system.Heliports.All)
            {
                float dx = h.At.x - at.x, dz = h.At.z - at.y, d = dx * dx + dz * dz;
                if (d <= best && (nearest == null || d < best))
                {
                    best = d;
                    nearest = h;
                }
            }

            return nearest != null && system.Heliports.Remove(nearest.Number);
        }
    }
}
