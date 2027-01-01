using OpenSquare.Core;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>Opens stops and rescue platforms in tunnels when their works are done, and takes them away with their tunnel (#1679, <see cref="TunnelHallEditor.Update"/>).</summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(SimTickBeginGroup))]
    [UpdateBefore(typeof(OpenSquare.Simulation.Roads.LaneNetworkSystem))]
    public partial class TunnelHallSystem : SystemBase
    {
        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            RequireForUpdate(GetEntityQuery(ComponentType.ReadOnly<TunnelHall>()));
        }

        protected override void OnUpdate()
        {
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewDay && clock.Tick % SimConstants.TicksPerSecond != 0) return;
            CompleteDependency();
            TunnelHallEditor.Update(EntityManager, clock.CalendarMs);
        }
    }
}
