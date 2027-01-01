using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Transport;

namespace OpenSquare.Core.Shipping
{
    /// <summary>The water at the ports as a ship on its way to a berth finds it (#2127): what other facilities stand on is none.</summary>
    public static class PortWaters
    {
        /// <summary>Facilities further than this from the middle of a line are in no one's way to it, metres: the last lengths of the longest ships and a long quay.</summary>
        const float NearMetres = 2_500f;

        // Cranes stand on quays and tank farms on land.
        static bool OnWater(PortFacility f) => f.Kind != PortKind.Crane && f.Kind != PortKind.TankFarm;

        /// <summary>Whether there is water for a ship bound for <paramref name="line"/>: <paramref name="water"/>, without the decks of the other lines. Its own front edge the ship minds itself (<see cref="ShipPlace"/>).</summary>
        public static Func<Vector2, bool> For(PortFacilities ports, PortLine line, Func<Vector2, bool> water)
        {
            var others = new List<(PortFacility facility, Vector2 at, float reach)>();
            foreach (PortFacility f in ports.All)
            {
                var at = new Vector2(f.X, f.Z);
                if (f.LineId == line.Id || !OnWater(f) || Vector2.Distance(at, new Vector2(line.X, line.Z)) > NearMetres) continue;
                float reach = new Vector2(f.WidthMetres, f.DepthMetres).Length() * 0.5f;
                others.Add((f, at, reach * reach));
            }

            return p =>
            {
                foreach ((PortFacility facility, Vector2 at, float reach) in others)
                {
                    if (Vector2.DistanceSquared(p, at) <= reach && facility.Covers(p.X, p.Y)) return false;
                }

                return water(p);
            };
        }

        /// <summary>
        /// Brings <paramref name="seen"/> up to the berths and decks there are: whether they changed since. The facilities are worked
        /// out again for every placed thing and every change of ground or water (<see cref="PortFacilities.FacilitiesRevision"/>),
        /// mostly with the same berths.
        /// </summary>
        public static bool Changed(PortFacilities ports, List<float> seen)
        {
            int n = 0;
            bool changed = false;
            void See(float v)
            {
                if (n == seen.Count) seen.Add(v);
                else if (seen[n] == v)
                {
                    n++;
                    return;
                }
                else seen[n] = v;
                n++;
                changed = true;
            }

            if (ports != null)
            {
                foreach (PortFacility f in ports.All)
                {
                    if (!OnWater(f)) continue;
                    See(f.Id);
                    See(f.LineId);
                    See(f.X);
                    See(f.Z);
                    See(f.Yaw);
                    See(f.WidthMetres);
                    See(f.DepthMetres);
                    See(f.Berths.Count);
                    foreach (PortBerth b in f.Berths)
                    {
                        See(b.X);
                        See(b.Z);
                        See(b.LengthMetres);
                        See((int)b.Side);
                        See(b.Usable ? 1f : 0f);
                    }
                }
            }

            if (n == seen.Count) return changed;
            seen.RemoveRange(n, seen.Count - n);
            return true;
        }
    }
}
