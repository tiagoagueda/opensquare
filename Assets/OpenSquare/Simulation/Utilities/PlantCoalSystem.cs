using System;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Utilities;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// Once a day the coal-fired power plants buy the coal they burn at the
    /// output of their last solve (issue #1812, <see cref="EconomyWorld.BuyPlantFuel"/>),
    /// from the town's coal mines first. Keeps no state of its own.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(UtilitySystem))]
    public partial class PlantCoalSystem : SystemBase
    {
        protected override void OnCreate() => RequireForUpdate<SimClock>();

        protected override void OnUpdate()
        {
            EconomyWorld economy = EconomySession.Current;
            if (economy == null || !SystemAPI.GetSingleton<SimClock>().StartedNewDay) return;
            GoodDef coal = economy.Catalog.Good(PowerPlants.CoalGood);
            if (coal == null || coal.MassKgPerUnit <= 0) return;
            using EntityQuery query = EntityManager.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>(), ComponentType.ReadOnly<PowerPlantState>());
            using NativeArray<Entity> plants = query.ToEntityArray(Allocator.Temp);
            long kg = 0;
            foreach (Entity e in plants)
            {
                FacilityType type = UtilityCatalog.Facility(EntityManager.GetComponentData<UtilityFacility>(e).Type.ToString());
                if (type != null) kg += PowerPlants.CoalKgPerDay(type, EntityManager.GetComponentData<PowerPlantState>(e).OutputW);
            }

            economy.BuyPlantFuel(coal.Id, kg * EconomyMath.MilliPerUnit / coal.MassKgPerUnit, (long)Math.Round(PowerPlants.CoalCentsPerTonne * coal.MassKgPerUnit / 1000.0));
        }
    }
}
