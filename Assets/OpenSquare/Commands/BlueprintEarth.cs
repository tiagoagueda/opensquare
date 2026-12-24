using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The ground a blueprint levels or shapes as it is put down (#1656, docs/design/BLUEPRINTS.md section 7.2), done
    /// before its pieces stand. Inside a command only: what stands and how the ground lies are read as they are at that
    /// moment, the same on every machine.
    /// <para>A level pad gives way: the ground under water and under roads, tracks, buildings and facilities stays as it
    /// is, and a pad on a site too steep for one (<see cref="GroundField.MaxLevelChange"/>) is not made, so the
    /// landmark still stands. Shaped ground is the landmark's own, so it refuses the whole where it meets either.</para>
    /// </summary>
    internal sealed class BlueprintEarth
    {
        /// <summary>Metres between the points where a patch is looked over before it is made.</summary>
        const float LookStep = 4f;

        /// <summary>Points looked at along each side of a patch, at most.</summary>
        const int MaxLook = 256;

        /// <summary>Metres kept clear round a point: what stands within them keeps its ground.</summary>
        const float Clear = 2f;

        readonly EntityManager m_Em;
        readonly TerrainMap m_Map;
        readonly List<(GroundPatch Patch, GroundFrame Frame, PropObstacles Standing)> m_Patches = new List<(GroundPatch, GroundFrame, PropObstacles)>();

        /// <param name="em">The world.</param>
        /// <param name="blueprint">The blueprint whose ground it is.</param>
        /// <param name="frame">Where a patch lies on the open map; null when it lies nowhere.</param>
        public BlueprintEarth(EntityManager em, Blueprint blueprint, Func<GroundPatch, GroundFrame?> frame)
        {
            m_Em = em;
            m_Map = MapSession.Current;
            foreach (GroundPatch patch in blueprint.Ground)
            {
                if (!(frame(patch) is GroundFrame at)) continue;
                var field = new GroundField(patch, at, GroundAt);
                if (!field.Valid) continue; // all water, or off the map
                PropObstacles standing = PropSiting.Obstacles(em, Bounds(field) + new float4(-Clear, -Clear, Clear, Clear));
                m_Patches.Add((patch, at, standing.Count > 0 ? standing : null));
            }
        }

        /// <summary>The ground a patch goes by: none under water or off the map.</summary>
        double GroundAt(double x, double z)
        {
            var p = new float2((float)x, (float)z);
            return math.any(p < m_Map.Definition.Min) || math.any(p > m_Map.Definition.Max) || m_Map.IsWater(p) ? double.NaN : m_Map.HeightAt(p);
        }

        static float4 Bounds(GroundField f) => new float4((float)f.MinX, (float)f.MinZ, (float)f.MaxX, (float)f.MaxZ);

        bool Kept(GroundPatch patch, PropObstacles standing, float2 p) =>
            !patch.Reclaim && m_Map.IsWater(p) || standing != null && standing.Blocking(p.x, p.y, 0f, Clear, Clear) != PropBlock.None;

        /// <summary>Looks a patch over: the most it would fill, and what it meets.</summary>
        (double Fill, bool Water, bool Standing) Look(GroundPatch patch, GroundField field, PropObstacles standing)
        {
            float4 b = Bounds(field);
            int nx = math.clamp((int)math.ceil((b.z - b.x) / LookStep), 2, MaxLook), nz = math.clamp((int)math.ceil((b.w - b.y) / LookStep), 2, MaxLook);
            double most = 0;
            bool water = false, stands = false;
            for (int j = 0; j <= nz; j++)
            {
                for (int i = 0; i <= nx; i++)
                {
                    var p = new float2(math.lerp(b.x, b.z, i / (float)nx), math.lerp(b.y, b.w, j / (float)nz));
                    float ground = m_Map.HeightAt(p);
                    double change = field.At(p.x, p.y, ground) - ground;
                    if (math.abs(change) < 0.01) continue;
                    if (Kept(patch, standing, p))
                    {
                        if (!patch.Reclaim && m_Map.IsWater(p)) water = true;
                        else stands = true;
                        continue;
                    }

                    most = math.max(most, change);
                }
            }

            return (most, water, stands);
        }

        TerraformResult Grade(GroundPatch patch, GroundFrame frame, PropObstacles standing, TerraformContext context, bool apply)
        {
            var field = new GroundField(patch, frame, GroundAt);
            if (!field.Valid) return default;
            if (patch.Mode == GroundMode.Level && math.max(field.OutlineCut, Look(patch, field, standing).Fill) > GroundField.MaxLevelChange)
            {
                if (apply) UnityEngine.Debug.LogWarning($"OpenSquare: blueprint pad '{patch.Id}' is not made: the site is too steep for a flat pad");
                return default;
            }

            return Terraformer.GradeArea(m_Map, Bounds(field), (p, ground) => Kept(patch, standing, p) ? ground : (float)field.At(p.x, p.y, ground), context, apply: apply);
        }

        /// <summary>Why the ground cannot be made (translated), or null: shaped ground that meets water or what stands, or a price the city cannot pay.</summary>
        public string Refusal(TerraformContext context)
        {
            if (m_Patches.Count == 0) return null;
            double cost = 0;
            foreach ((GroundPatch patch, GroundFrame frame, PropObstacles standing) in m_Patches)
            {
                if (patch.Mode != GroundMode.Level)
                {
                    (double _, bool water, bool stands) = Look(patch, new GroundField(patch, frame, GroundAt), standing);
                    if (water) return Translations.T("Its ground would reach into water.");
                    if (stands) return Translations.T("Something stands on the ground it needs.");
                }

                if (context == TerraformContext.Game) cost += Grade(patch, frame, standing, context, apply: false).Cost;
            }

            MunicipalBudget budget = context == TerraformContext.Game ? EconomySession.Current?.Budget : null;
            long cents = (long)math.round(cost * 100.0);
            if (budget == null || cents <= 0) return null;
            long pending = m_Em.World?.GetExistingSystemManaged<Simulation.Economy.EconomySystem>()?.UnchargedConstructionCents ?? 0;
            return budget.CanAfford(cents + pending) ? null : Translations.T("The city cannot afford it.");
        }

        /// <summary>Moves the earth, patch by patch in the file's order, each from the ground the one before it left.</summary>
        public TerraformResult Move(TerraformContext context)
        {
            var all = new TerraformResult();
            foreach ((GroundPatch patch, GroundFrame frame, PropObstacles standing) in m_Patches)
            {
                TerraformResult moved = Grade(patch, frame, standing, context, apply: true);
                if (!moved.Applied) continue;
                all.Applied = true;
                all.Volume += moved.Volume;
                all.Cost += moved.Cost;
                all.Cut += moved.Cut;
                all.Fill += moved.Fill;
            }

            if (all.Applied) GameSession.TerraformSpent += all.Cost;
            return all;
        }
    }
}
