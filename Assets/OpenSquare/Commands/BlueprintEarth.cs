using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The ground a blueprint levels or shapes as it is put down (#1656, docs/design/BLUEPRINTS.md section 7.2), done
    /// before its pieces stand. Inside a command only: what stands and how the ground lies are read as they are at that
    /// moment, the same on every machine.
    /// <para>A level pad gives way: the ground under water and under roads, tracks, buildings and facilities stays as it
    /// is, the pad fading to it, and a pad on a site too steep for one (<see cref="GroundField.TooSteep"/>) is not made,
    /// so the landmark still stands. Shaped ground is the landmark's own, so it refuses the whole where it meets either.</para>
    /// </summary>
    internal sealed class BlueprintEarth
    {
        /// <summary>Metres between the points where shaped ground is looked over before it is made.</summary>
        const float LookStep = 4f;

        /// <summary>Points looked at along each side of a patch, at most.</summary>
        const int MaxLook = 256;

        /// <summary>Metres kept clear round what stands: ground that near is its own.</summary>
        const float Clear = 2f;

        /// <summary>Metres round a landmark's hill that are its rock too: the slope at a point is read half a landslide cell either side.</summary>
        const float RockMargin = LandslideRisk.CellMetres;

        readonly EntityManager m_Em;
        readonly TerrainMap m_Map;
        readonly List<(GroundPatch Patch, GroundField Field, PropObstacles Standing)> m_Patches = new List<(GroundPatch, GroundField, PropObstacles)>();

        /// <summary>Whether a pad of it is not made because the site is too steep.</summary>
        public bool TooSteep { get; private set; }

        /// <summary>What its ground would cost, in currency units.</summary>
        public double Cost(TerraformContext context)
        {
            double cost = 0;
            foreach ((GroundPatch patch, GroundField field, PropObstacles standing) in m_Patches) cost += Grade(patch, field, standing, context, apply: false).Cost;
            return cost;
        }

        /// <param name="em">The world.</param>
        /// <param name="blueprint">The blueprint whose ground it is.</param>
        /// <param name="frame">Where a patch lies on the open map; null when it lies nowhere.</param>
        /// <param name="exceptPlacedId">A placed asset being moved, which does not stand in its own way.</param>
        /// <param name="quiet">Whether a pad that is not made goes unsaid in the log (a tool's preview, each frame).</param>
        public BlueprintEarth(EntityManager em, Blueprint blueprint, Func<GroundPatch, GroundFrame?> frame, int exceptPlacedId = 0, bool quiet = false)
        {
            m_Em = em;
            m_Map = MapSession.Current;
            foreach (GroundPatch patch in blueprint.Ground)
            {
                if (!(frame(patch) is GroundFrame at)) continue;
                var field = new GroundField(patch, at, GroundAt);
                if (!field.Valid || field.IsMade(GroundAt)) continue; // all water or off the map, or the ground lies so already
                if (field.TooSteep)
                {
                    TooSteep = true;
                    if (quiet) continue;
                    UnityEngine.Debug.LogWarning($"OpenSquare: {blueprint.Name}: the pad '{patch.Id}' is not made: the site is too steep for a flat pad");
                    continue;
                }

                float reach = Clear + (float)patch.Blend;
                PropObstacles standing = PropSiting.Obstacles(em, Bounds(field) + new float4(-reach, -reach, reach, reach), exceptPlacedId, terminals: true);
                m_Patches.Add((patch, field, standing.Count > 0 ? standing : null));
            }
        }

        /// <summary>The ground a patch goes by: none under water or off the map.</summary>
        double GroundAt(double x, double z)
        {
            var p = new float2((float)x, (float)z);
            return math.any(p < m_Map.Definition.Min) || math.any(p > m_Map.Definition.Max) || m_Map.IsWater(p) ? double.NaN : m_Map.HeightAt(p);
        }

        static float4 Bounds(GroundField f) => new float4((float)f.MinX, (float)f.MinZ, (float)f.MaxX, (float)f.MaxZ);

        bool UnderWater(GroundPatch patch, float2 p) => !patch.Reclaim && m_Map.IsWater(p);

        /// <summary>What the ground is to be at a point: as it is under water and beside what stands, the patch's elsewhere.</summary>
        float Target(GroundPatch patch, GroundField field, PropObstacles standing, float2 p, float ground)
        {
            double target = field.At(p.x, p.y, ground);
            if (target == ground || UnderWater(patch, p)) return ground;
            if (standing == null || patch.Mode != GroundMode.Level) return (float)target;
            float most = Clear + (float)patch.Blend;
            return (float)field.At(p.x, p.y, ground, standing.Distance(p.x, p.y, most) - Clear);
        }

        /// <summary>What shaped ground would move under water or under what stands.</summary>
        (bool Water, bool Standing) Meets(GroundPatch patch, GroundField field, PropObstacles standing)
        {
            float4 b = Bounds(field);
            int nx = math.clamp((int)math.ceil((b.z - b.x) / LookStep), 2, MaxLook), nz = math.clamp((int)math.ceil((b.w - b.y) / LookStep), 2, MaxLook);
            bool water = false, stands = false;
            for (int j = 0; j <= nz; j++)
            {
                for (int i = 0; i <= nx; i++)
                {
                    var p = new float2(math.lerp(b.x, b.z, i / (float)nx), math.lerp(b.y, b.w, j / (float)nz));
                    float ground = m_Map.HeightAt(p);
                    if (math.abs(field.At(p.x, p.y, ground) - ground) < 0.01) continue;
                    water |= UnderWater(patch, p);
                    stands |= standing != null && standing.Distance(p.x, p.y, Clear) < Clear;
                }
            }

            return (water, stands);
        }

        /// <summary>How high the ground will lie at a point once it is moved, for what is dug under it (#1688).</summary>
        public double HeightAfter(double x, double z)
        {
            var p = new float2((float)x, (float)z);
            float height = MapSession.GroundHeight(p.x, p.y);
            foreach ((GroundPatch patch, GroundField field, PropObstacles standing) in m_Patches)
            {
                float4 b = Bounds(field);
                if (p.x >= b.x && p.y >= b.y && p.x <= b.z && p.y <= b.w) height = Target(patch, field, standing, p, height);
            }

            return height;
        }

        TerraformResult Grade(GroundPatch patch, GroundField field, PropObstacles standing, TerraformContext context, bool apply) =>
            Terraformer.GradeArea(m_Map, Bounds(field), (p, ground) => Target(patch, field, standing, p, ground), context, apply: apply);

        /// <summary>Why the ground cannot be made (translated), or null: shaped ground that meets water or what stands, or a price the city cannot pay.</summary>
        public string Refusal(TerraformContext context)
        {
            if (m_Patches.Count == 0) return null;
            foreach ((GroundPatch patch, GroundField field, PropObstacles standing) in m_Patches)
            {
                if (patch.Mode == GroundMode.Level) continue;
                (bool water, bool stands) = Meets(patch, field, standing);
                if (water) return Translations.T("Its ground would reach into water.");
                if (stands) return Translations.T("Something stands on the ground it needs.");
            }

            MunicipalBudget budget = context == TerraformContext.Game ? EconomySession.Current?.Budget : null;
            long cents = budget == null ? 0 : (long)math.round(Cost(context) * 100.0);
            if (budget == null || cents <= 0) return null;
            long pending = m_Em.World?.GetExistingSystemManaged<Simulation.Economy.EconomySystem>()?.UnchargedConstructionCents ?? 0;
            return budget.CanAfford(cents + pending) ? null : Translations.T("The city cannot afford it.");
        }

        /// <summary>Whether a patch is the real hill a landmark stands on, at its real height: rock, not loose fill that a landslide takes away.</summary>
        static bool IsHill(GroundPatch patch) => patch.Mode == GroundMode.Shape && patch.Absolute && patch.Datum == BlueprintDatum.Sea;

        /// <summary>Moves the earth, patch by patch in the file's order: their heights are read already, so a later one lies over an earlier one.</summary>
        public TerraformResult Move(TerraformContext context)
        {
            var all = new TerraformResult();
            CategoryLayer rocks = m_Map.Layer(GeologyOverrides.RockLayerName);
            int rock = 0;
            foreach ((GroundPatch patch, GroundField field, PropObstacles standing) in m_Patches)
            {
                TerraformResult moved = Grade(patch, field, standing, context, apply: true);
                if (!moved.Applied) continue;
                all.Applied = true;
                all.Volume += moved.Volume;
                all.Cost += moved.Cost;
                all.Cut += moved.Cut;
                all.Fill += moved.Fill;
                if (IsHill(patch)) rock += GeologyPainting.PaintArea(rocks, Bounds(field) + new float4(-RockMargin, -RockMargin, RockMargin, RockMargin), GeologyOverrides.Rock);
            }

            // The groundwater follows the ground, as after the geology brush.
            if (rock > 0) GroundwaterSession.GeologyChanged();

            if (all.Applied) GameSession.TerraformSpent += all.Cost;
            return all;
        }
    }
}
