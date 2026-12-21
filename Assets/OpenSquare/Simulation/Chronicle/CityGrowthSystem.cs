using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Chronicle;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Chronicle
{
    /// <summary>The running game's timelapse of the city (#712). Nothing in the simulation reads it.</summary>
    public static class CityGrowthSession
    {
        public static readonly CityGrowth Current = new CityGrowth();

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Current.Clear();
    }

    /// <summary>
    /// Takes the snapshot of the city's growth at the start of each calendar
    /// month (<see cref="CityGrowth.Observe"/>): where the finished buildings
    /// stand. One pass over the buildings a month; it only reads, in the
    /// game's own world.
    /// </summary>
    [UpdateInGroup(typeof(SimulationTickGroup), OrderLast = true)]
    public partial class CityGrowthSystem : SystemBase
    {
        EntityQuery m_Buildings;

        protected override void OnCreate()
        {
            RequireForUpdate<SimClock>();
            m_Buildings = GetEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Building>() },
                None = new[] { ComponentType.ReadOnly<UnderConstruction>(), ComponentType.ReadOnly<UnderDemolition>() },
            });
            if (World == World.DefaultGameObjectInjectionWorld)
            {
                CityGrowthSession.Current.Clear();
            }
        }

        protected override void OnUpdate()
        {
            if (World != World.DefaultGameObjectInjectionWorld) return;
            SimClock clock = SystemAPI.GetSingleton<SimClock>();
            if (!clock.StartedNewMonth) return;
            using NativeArray<Building> buildings = m_Buildings.ToComponentDataArray<Building>(Allocator.Temp);
            var xs = new float[buildings.Length];
            var zs = new float[buildings.Length];
            for (int i = 0; i < buildings.Length; i++)
            {
                xs[i] = buildings[i].Footprint.Centre.x;
                zs[i] = buildings[i].Footprint.Centre.y;
            }

            // The squares cover the map as it is (#1348: a fixed 4 km piled a bigger map's buildings on the edge squares).
            Core.Terrain.TerrainMap map = Core.Terrain.MapSession.Current;
            float width = map != null ? map.Definition.Width : SimConstants.MapSizeMetres;
            float length = map != null ? map.Definition.Length : SimConstants.MapSizeMetres;
            CityGrowthSession.Current.Observe((int)GameCalendar.MonthNumber(clock.CalendarMs), xs, zs, buildings.Length, width, length);
        }
    }

    /// <summary>
    /// Saves <see cref="CityGrowthSession"/>. One machine's own record, so a
    /// multiplayer game never hashes it (<c>DesyncHashPlan.LocalOnly</c>). A
    /// save from before starts with none: the timelapse begins at the next month.
    /// </summary>
    [SaveSection]
    public sealed class CityGrowthSaveSection : SaveSection
    {
        public const string SectionId = "statistics.growth";

        public override string Id => SectionId;
        public override int Version => CityGrowth.Version;

        public override void Write(SaveWriter w) => CityGrowthSession.Current.Write(w.Out);

        public override void Read(SaveReader r) => CityGrowthSession.Current.Read(r.In);

        public override void ReadMissing(SaveReader reader) => CityGrowthSession.Current.Clear();
    }
}
