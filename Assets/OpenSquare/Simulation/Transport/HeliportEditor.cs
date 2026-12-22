using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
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
    public static class HeliportEditor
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

        /// <summary>The ground a heliport takes, as a rectangle: its pads and stands, with the safety areas.</summary>
        public static Rect2 Footprint(AirportPlan plan)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (AirportPart p in plan.Parts)
            {
                if (p.Kind == AirportPartKind.HeliApproach) continue;
                (float w, float d) = AirportPartCatalog.Size(p);
                float r = math.max(w, d) * 0.5f;
                (float x, float z) = p.At;
                x0 = math.min(x0, x - r);
                z0 = math.min(z0, z - r);
                x1 = math.max(x1, x + r);
                z1 = math.max(z1, z + r);
            }

            return new Rect2(new float2((x0 + x1) * 0.5f, (z0 + z1) * 0.5f), new float2(0f, 1f), new float2((x1 - x0) * 0.5f, (z1 - z0) * 0.5f));
        }

        /// <summary>
        /// Why a heliport laid out as <paramref name="plan"/> may not be built (untranslated), or null: the plan's
        /// refusals (<see cref="HeliportReview.Check"/>, with the buildings round it as obstacles; they are
        /// taken as the pad's ground) and the ground's.
        /// </summary>
        public static string Check(EntityManager em, AirportPlan plan, bool editor)
        {
            if (plan.Count(AirportPartKind.HeliPad) == 0) return Translations.Mark("A heliport needs a pad.");
            AirportPart first = plan.First(AirportPartKind.HeliPad);
            (float px, float pz) = first.At;
            // A pad on a roof stands on the building it is a face of: only the ground-level ones see the buildings as obstacles.
            List<(float x, float z, float top, float radius)> obstacles = HeliportDesign.IsElevated(first) ? null : Obstacles(em, px, pz);
            foreach (AirportFinding f in HeliportReview.Check(plan, null, null, obstacles))
            {
                if (f.Level == FindingLevel.Refuse) return f.Args.Length == 0 ? f.Message : f.English;
            }

            Rect2 footprint = Footprint(plan);
            if (MapSession.HasMap)
            {
                TerrainMap map = MapSession.Current;
                foreach (AirportPart p in plan.Parts)
                {
                    (float x, float z) = p.At;
                    if (!map.Definition.Contains(new float2(x, z))) return Translations.Mark("Outside the map.");
                    if (map.IsWater(new float2(x, z))) return Translations.Mark("A heliport cannot stand in the water.");
                }
            }

            // A pad on a roof is a face of a building that stands there: only the ground ones need the ground clear.
            if (!HeliportDesign.IsElevated(first))
            {
                if (TransportEditor.OverlapsRoad(em, footprint)) return Translations.Mark("A road or railway runs through it.");
                if (TransportEditor.OverlapsBuilding(em, footprint)) return Translations.Mark("Buildings are in the way.");
                if (TransportEditor.OverlapsUtility(em, footprint)) return Translations.Mark("Something else stands here.");
            }

            return null;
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
            AirportPlan plan = HeliportPresets.Build(preset, at.x, at.y, headingDeg);
            return Check(em, plan, true) == null ? plan.CostCents : 0;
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
            AirportPlan plan = HeliportPresets.Build(preset, at.x, at.y, headingDeg, editor ? long.MinValue : today);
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
