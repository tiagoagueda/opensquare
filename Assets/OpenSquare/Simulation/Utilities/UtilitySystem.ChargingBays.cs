using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Roads;
using Unity.Entities;

namespace OpenSquare.Simulation.Utilities
{
    // Charging bays as the kerb really has them (#1324): along the parking lane between its junctions, none where a
    // tram's body sweeps over it (#1291), as the parking supply lays them (ParkingTraffic.Build).
    public partial class UtilitySystem
    {
        /// <summary>The lane network <see cref="m_Kerbs"/> was read from: lane networks are replaced, never changed.</summary>
        LaneNetwork m_KerbsOf;

        /// <summary>By lane key, each parking lane's length and the stretches of it closed to parking (null for none).</summary>
        readonly Dictionary<ulong, (float length, KerbStretch[] closed)> m_Kerbs = new Dictionary<ulong, (float, KerbStretch[])>();

        void ReadKerbs(EntityManager em)
        {
            LaneNetwork network = LaneNetworkSystem.Get(em)?.Network;
            if (ReferenceEquals(network, m_KerbsOf)) return;
            m_KerbsOf = network;
            m_Kerbs.Clear();
            if (network == null) return;
            Dictionary<int, KerbStretch[]> closed = OpenSquare.Core.Transit.StreetStopParking.With(network, TramSweep.NoParking(network)); // and drawn stops' (#1403)
            for (int i = 0; i < network.Lanes.Length; i++)
            {
                NetLane lane = network.Lanes[i];
                if (lane.Type != LaneType.Parking) continue;
                KerbStretch[] stretches = null;
                closed?.TryGetValue(i, out stretches);
                m_Kerbs[lane.Key] = (lane.Length, stretches);
            }
        }

        /// <summary>The charging bays of a parking strip; along <paramref name="metres"/> of road while its lane is not in the network (a road just built, or under works).</summary>
        int ChargingBays(in KerbParking kerb, ulong laneKey, float metres) =>
            m_Kerbs.TryGetValue(laneKey, out (float length, KerbStretch[] closed) lane)
                ? KerbBays.CountOf(kerb, lane.length, lane.closed, BayUse.EvCharging)
                : KerbBays.CountOf(kerb, metres, null, BayUse.EvCharging);
    }
}
