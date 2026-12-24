using OpenSquare.Core.Disasters;
using OpenSquare.Simulation.Disasters;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The share of each month's taxes the city puts into its disaster relief
    /// fund (issue #768), 0 to <see cref="ReliefFund.MaxRatePercent"/> per cent.
    /// </summary>
    public sealed class SetReliefFundCommand : ISimCommand, IValidatedCommand
    {
        public readonly int Percent;

        public SetReliefFundCommand(int percent) => Percent = percent;

        public string Validate() => CommandLimits.Range("Percent", (long)Percent, 0L, ReliefFund.MaxRatePercent);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (Validate() == null) ReliefFundSession.Current.SetRate(Percent);
        }
    }
}
