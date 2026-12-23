using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// The through traffic over the crossing the car shuttles serve (issue #1414, <see cref="CrossingDemand.Write"/>): its
    /// sides, the vehicles that do not make up a place on a train yet, whether the ferry is stopped, and this month's and
    /// last month's counts. The vehicles on their way are car-shuttle journeys (<see cref="CarShuttleSaveSection"/>). A save
    /// without it opens with none counted, and the traffic starts from then.
    /// </summary>
    [SaveSection]
    public sealed class CrossingSaveSection : SaveSection
    {
        public override string Id => "transport.crossings";
        public override int Version => 1;
        public override int Order => 518;

        public override void Write(SaveWriter w) =>
            (CarShuttleSystem.Of(w.EntityManager.World)?.Crossings ?? new CrossingDemand()).Write(w.Out);

        public override void Read(SaveReader r) =>
            (CarShuttleSystem.Of(r.EntityManager.World)?.Crossings ?? new CrossingDemand()).Read(r.In);

        public override void ReadMissing(SaveReader r) => CarShuttleSystem.Of(r.EntityManager.World)?.Crossings.Clear();
    }
}
