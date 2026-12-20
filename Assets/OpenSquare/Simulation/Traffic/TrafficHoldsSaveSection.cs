using OpenSquare.Core.Saving;
using OpenSquare.Simulation.Transport;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// The holds on the traffic in saved games (#1289): the lanes whose traffic waits behind a tram
    /// at its stop, and where, and the railway turns at danger (<see cref="TrafficSim.WriteHolds"/>).
    /// The trams' and trains' service works them out after each traffic step for the next one, so
    /// without them the first step after a load, or after joining a game, would run with nobody held.
    /// For a save without it, or whose roads came back different, the service works them out from the
    /// loaded vehicles at once (<see cref="BusService.KeepHolds"/>).
    /// </summary>
    [SaveSection]
    public sealed class TrafficHoldsSaveSection : SaveSection
    {
        public override string Id => "traffic.holds";

        /// <summary>1: the first.</summary>
        public override int Version => 1;

        /// <summary>After the traffic (520) and the vehicles of the lines (530), whose service sets the holds.</summary>
        public override int Order => 532;

        public override void Write(SaveWriter w)
        {
            TrafficSim sim = w.EntityManager.World?.GetExistingSystemManaged<TrafficSystem>()?.Sim;
            w.Out.Write(sim != null);
            sim?.WriteHolds(w.Out);
        }

        public override void Read(SaveReader r)
        {
            TrafficSim sim = r.EntityManager.World?.GetExistingSystemManaged<TrafficSystem>()?.Sim;
            if (!r.In.ReadBoolean() || sim == null)
            {
                return;
            }

            if (!sim.ReadHolds(r.In))
            {
                ReadMissing(r);
            }
        }

        public override void ReadMissing(SaveReader r)
        {
            TrafficSim sim = r.EntityManager.World?.GetExistingSystemManaged<TrafficSystem>()?.Sim;
            if (sim != null) TransportSystem.Of(r.EntityManager.World)?.Buses.KeepHolds(sim.Tick);
        }
    }
}
