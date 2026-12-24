using OpenSquare.Core;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Economy;
using Unity.Entities;

namespace OpenSquare.Simulation.Disasters
{
    /// <summary>The open game's disaster relief fund (issue #768). Reset with a new map. Main thread only.</summary>
    public static class ReliefFundSession
    {
        static ReliefFund s_Fund = new ReliefFund();
        static TerrainMap s_Map;

        public static ReliefFund Current
        {
            get
            {
                TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
                if (map != s_Map) Reset();
                return s_Fund;
            }
        }

        public static void Reset() => Set(new ReliefFund());

        public static void Set(ReliefFund fund)
        {
            s_Fund = fund;
            s_Map = MapSession.HasMap ? MapSession.Current : null;
        }

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Reset();
    }

    /// <summary>Puts the month's share aside once the economy has closed the month (<see cref="ReliefFund.MonthClosed"/>).</summary>
    [UpdateInGroup(typeof(SimulationTickGroup))]
    [UpdateAfter(typeof(EconomySystem))]
    public sealed partial class ReliefFundSystem : SystemBase
    {
        protected override void OnCreate() => RequireForUpdate<SimClock>();

        protected override void OnUpdate()
        {
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget != null) ReliefFundSession.Current.MonthClosed(budget);
        }
    }

    /// <summary>The relief fund in saved games. A save without it has an empty fund that is off.</summary>
    [SaveSection]
    public sealed class ReliefFundSaveSection : SaveSection
    {
        public override string Id => "disasters.relief";
        public override int Version => ReliefFund.SaveVersion;
        public override int Order => 611;

        public override void Write(SaveWriter w) => ReliefFundSession.Current.Write(w.Out);
        public override void Read(SaveReader r) => ReliefFundSession.Set(ReliefFund.Read(r.In, r.Version));
        public override void ReadMissing(SaveReader r) => ReliefFundSession.Reset();
    }
}
