using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>
    /// The audit's look at the tolls (#1369): each OSM toll booth or gantry inside the map against the game's node
    /// where the import put it. Unity-free; the audit gives it what it found at that place.
    /// </summary>
    public static class AuditTolls
    {
        /// <summary>A game node this near an OSM toll, metres across the ground, is the one the import made for it.</summary>
        public const float Reach = 3f;

        /// <summary>What the game has at an OSM toll's place: a node or none, its vehicle arms and its control.</summary>
        public struct There
        {
            public bool Node;
            public int VehicleArms;
            public bool Override;
            public IntersectionControl Control;
        }

        /// <summary>OSM's word for a toll's kind.</summary>
        public static string Name(OsmStreetControl kind) => (kind & OsmStreetControl.TollBooth) != 0 ? "toll booth" : "toll gantry";

        /// <summary>The control an OSM toll of this kind becomes.</summary>
        public static IntersectionControl ControlFor(OsmStreetControl kind) =>
            (kind & OsmStreetControl.TollBooth) != 0 ? IntersectionControl.TollBarrier : IntersectionControl.TollGantry;

        /// <summary>
        /// Why an OSM toll the import took (<see cref="OsmToll.LeftOut"/> null) is not a toll of the game's, in plain
        /// words; null when the game's node there has the toll it should.
        /// </summary>
        public static string Missing(OsmToll toll, There there)
        {
            string what = $"OSM {Name(toll.Kind)} (node {toll.Node.ToString(CultureInfo.InvariantCulture)})";
            if (!there.Node) return $"{what} on a motorway or trunk road: no node of the game's within {Reach.ToString("0", CultureInfo.InvariantCulture)} m (its road was refused or moved)";
            IntersectionControl wanted = ControlFor(toll.Kind);
            if (there.Override && there.Control == wanted) return null;
            if (there.Override && (there.Control == IntersectionControl.TollBarrier || there.Control == IntersectionControl.TollGantry))
            {
                return $"{what}: the game's node has a {there.Control}, not a {wanted}";
            }

            if (!JunctionSettings.Allowed(wanted, there.VehicleArms))
            {
                return $"{what}: the game's node joins {there.VehicleArms.ToString(CultureInfo.InvariantCulture)} roads, a toll needs two (a point along one road)";
            }

            return there.Override
                ? $"{what}: the game's node has {there.Control} set"
                : $"{what}: the game's node has no toll";
        }

        /// <summary>
        /// The summary line: OSM's booths and gantries in the map, how many the import left out (not on a motorway or
        /// trunk road), the game's toll barriers and electronic tolls, and how many of OSM's taken are missing.
        /// </summary>
        public static string Summary(IReadOnlyList<OsmToll> osm, int barriers, int gantries, int missing)
        {
            int booths = 0, osmGantries = 0, leftOut = 0;
            if (osm != null)
            {
                foreach (OsmToll t in osm)
                {
                    if ((t.Kind & OsmStreetControl.TollBooth) != 0) booths++;
                    else osmGantries++;
                    if (t.LeftOut != null) leftOut++;
                }
            }

            return string.Format(CultureInfo.InvariantCulture,
                "Tolls (#1369): OSM has {0} toll booths and {1} toll gantries in the map, {2} of them left out (not on a motorway or trunk road); " +
                "the game has {3} toll barriers and {4} electronic tolls; {5} of OSM's on a motorway or trunk road not imported",
                booths, osmGantries, leftOut, barriers, gantries, missing);
        }
    }
}
