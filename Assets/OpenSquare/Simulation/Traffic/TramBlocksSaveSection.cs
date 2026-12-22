using OpenSquare.Core.Saving;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Single-track tram blocks in saved games (#1259, #1263): which tram holds each single-track
    /// section, whether it has passed its signal, and which wait at its signals and since when
    /// (<see cref="SingleTrackBlocks.Write"/>, after its own layout version). Read after the traffic
    /// (<see cref="TrafficSaveSection"/>, 520) on the traffic it loaded; blocks of sections that
    /// traffic no longer has are dropped. A save without it held no tram apart: trams standing or
    /// running on single track take hold of it at the first tick.
    /// </summary>
    [SaveSection]
    public sealed class TramBlocksSaveSection : SaveSection
    {
        public override string Id => "traffic.tram-blocks";

        /// <summary>1: the first.</summary>
        public override int Version => 1;

        /// <summary>After the traffic (520) and its incidents (523).</summary>
        public override int Order => 524;

        public override void Write(SaveWriter w)
        {
            TrafficSim sim = w.EntityManager.World?.GetExistingSystemManaged<TrafficSystem>()?.Sim;
            w.Out.Write(sim != null);
            if (sim == null)
            {
                return;
            }

            w.Out.Write(SingleTrackBlocks.SaveVersion);
            sim.TramBlocks.Write(w.Out);
        }

        public override void Read(SaveReader r)
        {
            if (!r.In.ReadBoolean())
            {
                return;
            }

            int layout = r.In.ReadInt32();
            TrafficSim sim = r.EntityManager.World?.GetExistingSystemManaged<TrafficSystem>()?.Sim;
            SingleTrackBlocks blocks = sim?.TramBlocks ?? new SingleTrackBlocks(); // no traffic: read past it
            blocks.Read(r.In, layout);
            sim?.CheckTramBlocks();
        }

        public override void ReadMissing(SaveReader r) =>
            r.EntityManager.World?.GetExistingSystemManaged<TrafficSystem>()?.Sim?.CheckTramBlocks();
    }
}
