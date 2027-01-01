using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Geology;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Utilities;
using Unity.Entities;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// Geothermal plants in the utility solve (issue #1812, <see cref="GeothermalWells"/>):
    /// each gives as much as the heat left in its reach allows, and what it
    /// drew comes out of the map's deposits. Their running state is that of a
    /// gas well (<see cref="GasWellState"/>), in MWh.
    /// </summary>
    public partial class UtilitySystem
    {
        static long GeothermalCapacity(EntityManager em, in FacilityRef f)
        {
            if (UnlimitedGas) return f.Type.Capacity;
            GasWellState s = em.HasComponent<GasWellState>(f.Entity) ? em.GetComponentData<GasWellState>(f.Entity) : default;
            double remaining = s.Measured ? s.RemainingTonnes
                : GeothermalWells.Mwh(Economy.ResourceSurveySession.Deposits, f.Type, GasWells.PointAt(f.Data.Position.x, f.Data.Position.z), ResourceView.True);
            return GeothermalWells.Capacity(f.Type, remaining);
        }

        /// <summary>Run last in the solve: it may add the component.</summary>
        static void KeepGeothermal(EntityManager em, List<FacilityRef> facilities, Dictionary<Entity, int> powerSource, PowerResult pr,
            Dictionary<Entity, (UtilityKind kind, int source)> flowSource, PowerResult heatResult, long elapsedMs)
        {
            if (UnlimitedGas) return;
            foreach (FacilityRef f in facilities)
            {
                if (!GeothermalWells.IsWell(f.Type)) continue;
                long output = 0;
                if (f.Type.Kind == UtilityKind.Power) output = powerSource.TryGetValue(f.Entity, out int ps) ? pr.SourceOutput[ps] : 0;
                else if (flowSource.TryGetValue(f.Entity, out (UtilityKind kind, int source) fs) && fs.kind == UtilityKind.Heating) output = heatResult.SourceOutput[fs.source];
                bool has = em.HasComponent<GasWellState>(f.Entity);
                GasWellState s = has ? em.GetComponentData<GasWellState>(f.Entity) : default;
                MapPoint at = GasWells.PointAt(f.Data.Position.x, f.Data.Position.z);
                GeothermalWells.Step(Economy.ResourceSurveySession.Deposits, f.Type, at, output, elapsedMs, ref s.PendingTonnes, ref s.RemainingTonnes, !s.Measured);
                s.Measured = true;
                if (has) em.SetComponentData(f.Entity, s);
                else em.AddComponentData(f.Entity, s);
            }
        }
    }
}
