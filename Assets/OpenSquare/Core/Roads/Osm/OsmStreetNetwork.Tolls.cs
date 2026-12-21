using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// An OSM toll booth or gantry the import read (#1369), and what became of it: on a motorway or trunk road (or
    /// their slip roads) it is a node of the game's road with a toll barrier or an electronic toll; anywhere else
    /// (a car park's booth on a service road) it is left out, with why. The audit counts them against the game's tolls.
    /// </summary>
    public sealed class OsmToll
    {
        /// <summary>The OSM node.</summary>
        public long Node;

        /// <summary>Where it is, map metres: where the import put its node once the streets were moved and merged.</summary>
        public Vector2 At;

        /// <summary><see cref="OsmStreetControl.TollBooth"/> or <see cref="OsmStreetControl.TollGantry"/>.</summary>
        public OsmStreetControl Kind;

        /// <summary>Why the import left it out, in plain words; null when it is taken onto a road.</summary>
        public string LeftOut;
    }

    public sealed partial class OsmStreetNetwork
    {
        /// <summary>The toll booths and gantries OSM has inside the map (#1369), in node id order.</summary>
        public readonly List<OsmToll> Tolls = new List<OsmToll>();

        /// <summary>Whether a way's tolls are imported (#1369): motorways and trunk roads, their slip roads with them; never a railway.</summary>
        public static bool TakesTolls(OsmStreetProfile profile) =>
            profile != null && profile.Rail == null && (profile.Class == RoadClass.Motorway || profile.Class == RoadClass.Trunk);

        /// <summary>
        /// Sorts OSM's toll nodes (#1369): one inside the map on a way that takes tolls (<see cref="TakesTolls"/>)
        /// is kept in <paramref name="controls"/>, where the streets are split at it as at a crossing in mid-street;
        /// the rest lose their toll there and are recorded as left out. Every one inside the map goes into
        /// <see cref="Tolls"/>, in node id order.
        /// </summary>
        void SortTolls(List<Way> ways, Dictionary<long, Vector2> positions, Dictionary<long, OsmStreetControl> controls, Vector2 min, Vector2 max)
        {
            Tolls.Clear();
            var tolls = new List<long>();
            foreach (KeyValuePair<long, OsmStreetControl> c in controls)
            {
                if ((c.Value & OsmStreetControl.Toll) != 0) tolls.Add(c.Key);
            }

            if (tolls.Count == 0) return;
            tolls.Sort();
            var wanted = new HashSet<long>(tolls);
            // The class of road each toll lies on: whether any way through it takes tolls, else the first way's highway.
            var takes = new HashSet<long>();
            var on = new Dictionary<long, string>();
            foreach (Way way in ways)
            {
                foreach (long n in way.Nodes)
                {
                    if (!wanted.Contains(n)) continue;
                    if (TakesTolls(way.Profile)) takes.Add(n);
                    if (!on.ContainsKey(n) || string.CompareOrdinal(way.Profile.Highway ?? string.Empty, on[n]) < 0) on[n] = way.Profile.Highway ?? string.Empty;
                }
            }

            foreach (long n in tolls)
            {
                OsmStreetControl kind = (controls[n] & OsmStreetControl.TollBooth) != 0 ? OsmStreetControl.TollBooth : OsmStreetControl.TollGantry;
                string leftOut = null;
                if (!takes.Contains(n))
                {
                    leftOut = on.TryGetValue(n, out string highway)
                        ? $"on a {(highway.Length > 0 ? highway : "street")} way, not a motorway or trunk road"
                        : "on no road the import read";
                    controls[n] &= ~OsmStreetControl.Toll;
                    if (controls[n] == OsmStreetControl.None) controls.Remove(n);
                }

                if (!positions.TryGetValue(n, out Vector2 p) || p.X < min.X || p.Y < min.Y || p.X > max.X || p.Y > max.Y) continue;
                Tolls.Add(new OsmToll { Node = n, At = p, Kind = kind, LeftOut = leftOut });
            }
        }

        /// <summary>
        /// The tolls kept by the junction their node is now (<paramref name="root"/>, after close junctions were merged):
        /// a toll's node a few metres from a junction is merged into it, and the road that ended at the toll's node then
        /// ends at the junction's, where OSM's node tags say nothing (#1369, the Ponte 25 de Abril's booth).
        /// </summary>
        static Dictionary<long, OsmStreetControl> TollsByJunction(Dictionary<long, OsmStreetControl> controls, Dictionary<long, Vector2> positions,
            Func<long, long> root)
        {
            var tollAt = new Dictionary<long, OsmStreetControl>();
            foreach (KeyValuePair<long, OsmStreetControl> c in controls)
            {
                OsmStreetControl toll = c.Value & OsmStreetControl.Toll;
                if (toll == OsmStreetControl.None || !positions.ContainsKey(c.Key)) continue;
                long at = root(c.Key);
                tollAt.TryGetValue(at, out OsmStreetControl had);
                tollAt[at] = had | toll;   // or-ed: the same whatever the order
            }

            return tollAt;
        }

        /// <summary>Puts each toll kept where its node went when close junctions were merged.</summary>
        void PlaceTolls(Dictionary<long, Vector2> merged, Func<long, long> root)
        {
            foreach (OsmToll toll in Tolls)
            {
                if (toll.LeftOut == null && merged.TryGetValue(root(toll.Node), out Vector2 p)) toll.At = p;
            }
        }
    }
}
