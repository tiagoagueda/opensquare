using System;
using System.Collections.Generic;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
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
        static IEnumerable<(int tunnel, LineType type, float3 a, float3 b, long metres)> TunnelLines(EntityManager em, bool gravity)
        {
            int number = 0;
            foreach (Entity e in LineTunnels.Lines(em))
            {
                if (!em.HasBuffer<LineTunnelService>(e) || LineTunnels.UnderConstruction(em, e)) continue;
                foreach (LineTunnels.Tunnel tunnel in LineTunnels.TunnelsOf(em, e))
                {
                    number++;
                    foreach (BoreLine line in BoreLines.In(LineTunnels.LinesOf(em, tunnel)))
                    {
                        LineType type = LineTunnels.TypeOf(line);
                        if (type != null && UtilityCatalog.IsGravity(type.Kind) == gravity) yield return (number, type, tunnel.A, tunnel.B, (long)math.max(1f, tunnel.Length));
                    }
                }
            }
        }

        /// <summary>Power, water, gas, heat and fibre. Call once every drawn line and every line under a road is in the graphs.</summary>
        static void AddTunnelLines(EntityManager em, Func<UtilityKind, Builder> builderOf)
        {
            float reach = TunnelRules.Current.Lines.JoinReach;
            int direct = 0;   // the tunnel whose direct-current cables these are, and what each of them joined at either mouth
            var joinedA = new List<Edge>();
            var joinedB = new List<Edge>();
            foreach ((int tunnel, LineType type, float3 a, float3 b, long metres) in TunnelLines(em, gravity: false))
            {
                Builder network = builderOf(type.Kind);
                bool high = type.Kind == UtilityKind.Gas && GasPressure.TierOf(type) == GasPressureTier.Transmission;
                bool Joins(Edge e) => !e.Enclosed && (type.Kind == UtilityKind.Power ? e.Rating == type.Rating : type.Kind != UtilityKind.Gas || e.HighPressure == high);
                if (type.DirectCurrent)
                {
                    if (direct != tunnel)
                    {
                        joinedA.Clear();
                        joinedB.Clear();
                        direct = tunnel;
                    }

                    int da = AttachDirect(network, a, reach, Joins, joinedA), db = da < 0 ? -1 : AttachDirect(network, b, reach, Joins, joinedB);
                    if (db >= 0 && db != da) network.Graph.SetCrossing(network.Graph.AddLine(da, db, type.Capacity, metres, type.LossMmPerKmAtCapacity));
                    continue;
                }

                int na = network.Attach(a, reach, Joins), nb = na < 0 ? -1 : network.Attach(b, reach, Joins);
                if (nb >= 0 && nb != na) network.Graph.AddLine(na, nb, type.Capacity, metres, type.LossMmPerKmAtCapacity);
            }
        }

        /// <summary>
        /// Joins one end of a direct-current cable through a tunnel (issue #1756) and notes what it joined. Each link has a
        /// cable of its own all the way, so the second cable of a tunnel joins the nearest cable at the mouth that is not
        /// connected to the first's; else another piece than the first took; else the nearest, a joint both share.
        /// </summary>
        static int AttachDirect(Builder network, float3 mouth, float reach, Func<Edge, bool> joins, List<Edge> joined)
        {
            int node = -1;
            Edge edge = default;
            if (joined.Count > 0)
            {
                int[] side = DirectCurrent.Sides(network.Graph);
                node = network.AttachTo(mouth, reach, e => joins(e) && !joined.Exists(j => side[j.NodeA] == side[e.NodeA]), out edge);
                if (node < 0) node = network.AttachTo(mouth, reach, e => joins(e) && !joined.Exists(j => j.NodeA == e.NodeA && j.NodeB == e.NodeB), out edge);
            }

            if (node < 0) node = network.AttachTo(mouth, reach, joins, out edge);
            if (node >= 0) joined.Add(edge);
            return node;
        }

        const float WaterStepM = 25f;

        /// <summary>Whether a straight way passes over or under water, looked at every <see cref="WaterStepM"/>.</summary>
        static bool OverWater(float3 a, float3 b)
        {
            if (!MapSession.HasMap) return false;
            int steps = math.max(1, (int)math.ceil(math.distance(a.xz, b.xz) / WaterStepM));
            for (int i = 0; i <= steps; i++)
            {
                if (MapSession.Current.IsWater(math.lerp(a.xz, b.xz, (float)i / steps))) return true;
            }

            return false;
        }

        /// <summary>The same for a road or track, along its curve: one on a bridge too.</summary>
        static bool OverWater(in RoadSegment segment)
        {
            if (!MapSession.HasMap) return false;
            int steps = math.max(1, (int)math.ceil(segment.Length / WaterStepM));
            for (int i = 0; i <= steps; i++)
            {
                if (MapSession.Current.IsWater(segment.Curve.Position((float)i / steps).xz)) return true;
            }

            return false;
        }

        /// <summary>Sewers and drains, from the nearest manhole at one end to the nearest at the other.</summary>
        static void AddTunnelDrains(EntityManager em, Func<UtilityKind, DrainBuilder> builderOf)
        {
            float reach = TunnelRules.Current.Lines.JoinReach;
            foreach ((int _, LineType type, float3 a, float3 b, long metres) in TunnelLines(em, gravity: true))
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
