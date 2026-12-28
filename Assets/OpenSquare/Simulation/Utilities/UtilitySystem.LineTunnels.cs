using System;
using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// The utility lines through the tunnels of funiculars and monorails (#1763). These lines have no road or track whose
    /// junctions join them to the networks: each end joins the nearest main, cable or sewer of its own kind and rating
    /// within the ruleset's reach (<see cref="BoreLineRules.JoinReach"/>), as a house connection does. Nothing on the ground
    /// over the tunnel taps it.
    /// </summary>
    public partial class UtilitySystem
    {
        /// <summary>Every line an open tunnel carries, with its ends, in persistent-id order.</summary>
        static IEnumerable<(LineType type, float3 a, float3 b, long metres)> TunnelLines(EntityManager em, bool gravity)
        {
            foreach (Entity e in LineTunnels.Lines(em))
            {
                if (!em.HasBuffer<LineTunnelService>(e) || LineTunnels.UnderConstruction(em, e)) continue;
                foreach (LineTunnels.Tunnel tunnel in LineTunnels.TunnelsOf(em, e))
                {
                    foreach (BoreLine line in BoreLines.In(LineTunnels.LinesOf(em, tunnel)))
                    {
                        LineType type = LineTunnels.TypeOf(line);
                        if (type != null && UtilityCatalog.IsGravity(type.Kind) == gravity) yield return (type, tunnel.A, tunnel.B, (long)math.max(1f, tunnel.Length));
                    }
                }
            }
        }

        /// <summary>Power, water, gas, heat and fibre. Call once every drawn line and every line under a road is in the graphs.</summary>
        static void AddTunnelLines(EntityManager em, Func<UtilityKind, Builder> builderOf)
        {
            float reach = TunnelRules.Current.Lines.JoinReach;
            foreach ((LineType type, float3 a, float3 b, long metres) in TunnelLines(em, gravity: false))
            {
                Builder network = builderOf(type.Kind);
                bool high = type.Kind == UtilityKind.Gas && GasPressure.TierOf(type) == GasPressureTier.Transmission;
                bool Joins(Edge e) => !e.Enclosed && (type.Kind == UtilityKind.Power ? e.Rating == type.Rating : type.Kind != UtilityKind.Gas || e.HighPressure == high);
                int na = network.Attach(a, reach, Joins), nb = na < 0 ? -1 : network.Attach(b, reach, Joins);
                if (nb >= 0 && nb != na) network.Graph.AddLine(na, nb, type.Capacity, metres, type.LossMmPerKmAtCapacity);
            }
        }

        /// <summary>Sewers and drains, from the nearest manhole at one end to the nearest at the other.</summary>
        static void AddTunnelDrains(EntityManager em, Func<UtilityKind, DrainBuilder> builderOf)
        {
            float reach = TunnelRules.Current.Lines.JoinReach;
            foreach ((LineType type, float3 a, float3 b, long metres) in TunnelLines(em, gravity: true))
            {
                DrainBuilder network = builderOf(type.Kind);
                int na = Manhole(network, a, reach), nb = Manhole(network, b, reach);
                if (na < 0 || nb < 0 || na == nb) continue;
                if (type.RisingMain) network.Graph.AddRisingMain(na, nb, type.Rating, type.Capacity, metres);
                else network.Graph.AddPipe(na, nb, type.Rating, type.Capacity, metres);
            }
        }

        /// <summary>The nearer end of the nearest pipe within reach, or -1.</summary>
        static int Manhole(DrainBuilder network, float3 at, float reach)
        {
            int best = -1;
            float nearest = reach;
            foreach (DrainEdge e in network.Edges)
            {
                float d = UtilityEditor.DistanceToSegmentXZ(at, e.PosA, e.PosB, out float t);
                if (d >= nearest) continue;
                nearest = d;
                best = math.lerp(e.TA, e.TB, t) < 0.5f ? e.NodeA : e.NodeB;
            }

            return best;
        }
    }
}
