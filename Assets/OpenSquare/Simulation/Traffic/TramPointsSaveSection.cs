using OpenSquare.Core.Saving;
using OpenSquare.Core.Traffic;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// Tram points in saved games (#1295): the branch each set of facing points lies for, whether it is
    /// still moving and which tram it is locked for (<see cref="TramPoints.Write"/>, after its own layout
    /// version). Trams are held by them, so a loaded game must find them as they were to run on the same.
    /// Read after the traffic (<see cref="TrafficSaveSection"/>, 520) on the traffic it loaded; points that
    /// traffic no longer has are dropped. A save without it has points that lie no known way: they are
    /// laid for the trams on them and the first tram coming to each, with no wait.
    /// </summary>
    [SaveSection]
    public sealed class TramPointsSaveSection : SaveSection
    {
        public override string Id => "traffic.tram-points";

        /// <summary>1: the first.</summary>
        public override int Version => 1;

        /// <summary>After the traffic (520) and its single-track blocks (524).</summary>
        public override int Order => 525;

        public override void Write(SaveWriter w)
        {
            TrafficSim sim = w.EntityManager.World?.GetExistingSystemManaged<TrafficSystem>()?.Sim;
            w.Out.Write(sim != null);
            if (sim == null)
            {
                return;
            }

            w.Out.Write(TramPoints.SaveVersion);
            sim.TramPoints.Write(w.Out);
        }

        public override void Read(SaveReader r)
        {
            if (!r.In.ReadBoolean())
            {
                return;
            }

            int layout = r.In.ReadInt32();
            TrafficSim sim = r.EntityManager.World?.GetExistingSystemManaged<TrafficSystem>()?.Sim;
            if (sim != null)
            {
                sim.ReadTramPoints(r.In, layout);
            }
            else
            {
                new TramPoints().Read(r.In, layout); // no traffic: read past it
            }
        }
    }
}
