using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// The surface of motorways and trunk roads (#1250). Maps cut a carriageway into many ways, and one of them often lacks the
    /// others' <c>surface</c> or has another: a few dozen metres of asphalt in a concrete road stand out as a dark patch across
    /// all its lanes. A short stretch between two of one same surface takes theirs.
    /// </summary>
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>A stretch of another surface shorter than this is laid like the road before and after it, metres.</summary>
        public const float SurfacePatch = 100f;

        /// <summary>Ways given the surface of the road before and after them.</summary>
        public int EvenedSurfaces;

        /// <summary>Gives each short stretch of a carriageway the surface of the road on both sides of it; bridges and tunnels keep their own.</summary>
        void EvenSurfaces(List<Way> ways, Dictionary<long, Vector2> positions)
        {
            var starts = new Dictionary<long, Way>();
            var ends = new Dictionary<long, Way>();
            var twice = new HashSet<long>();   // nodes where more than one carriageway begins or ends
            var roads = new List<Way>();
            foreach (Way way in ways)
            {
                OsmStreetProfile p = way.Profile;
                if (!OneWay(p, out bool onward) || way.Nodes.Count < 2 || SurfaceOfLanes(p) == null) continue;
                long first = way.Nodes[onward ? 0 : way.Nodes.Count - 1], last = way.Nodes[onward ? way.Nodes.Count - 1 : 0];
                if (first == last) continue;
                roads.Add(way);
                if (!starts.TryAdd(first, way)) twice.Add(first);
                if (!ends.TryAdd(last, way)) twice.Add(last);
            }

            // Found from the surfaces the map gives, changed afterwards: the order of the ways does not matter.
            var changed = new List<(Way Way, Surface Surface)>();
            var stretch = new List<Way>();
            foreach (Way way in roads)
            {
                Surface own = SurfaceOfLanes(way.Profile).Value;
                Way before = Beside(way, ends, false);
                if (before == null || SurfaceOfLanes(before.Profile) == own) continue;
                Surface around = SurfaceOfLanes(before.Profile).Value;
                stretch.Clear();
                float length = 0f;
                Way at = way;
                while (at != null && SurfaceOfLanes(at.Profile) == own && length < SurfacePatch)
                {
                    stretch.Add(at);
                    length += at.Profile.Bridge || at.Profile.Tunnel ? SurfacePatch : LengthOf(at, positions);
                    at = Beside(at, starts, true);
                }

                if (at == null || length >= SurfacePatch || SurfaceOfLanes(at.Profile) != around) continue;
                foreach (Way w in stretch) changed.Add((w, around));
            }

            foreach ((Way way, Surface surface) in changed)
            {
                OsmStreetProfile p = Copy(way.Profile);
                p.LaneControl = way.Profile.LaneControl;
                p.Lit = way.Profile.Lit;
                Surface own = SurfaceOfLanes(p).Value;
                for (int i = 0; i < p.Lanes.Count; i++)
                {
                    OsmLane lane = p.Lanes[i];
                    if (lane.Surface != own || !lane.Type.IsForMovingVehicles() && lane.Type != LaneType.Shoulder) continue;
                    lane.Surface = surface;
                    p.Lanes[i] = lane;
                }

                way.Profile = p;
                EvenedSurfaces++;
            }

            Way Beside(Way way, Dictionary<long, Way> index, bool after)
            {
                OneWay(way.Profile, out bool onward);
                long n = way.Nodes[onward == after ? way.Nodes.Count - 1 : 0];
                return !twice.Contains(n) && index.TryGetValue(n, out Way other) && other != way ? other : null;
            }
        }

        /// <summary>The surface all driving lanes share; null where they differ or there are none.</summary>
        static Surface? SurfaceOfLanes(OsmStreetProfile p)
        {
            Surface? shared = null;
            foreach (OsmLane lane in p.Lanes)
            {
                if (lane.Type != LaneType.Driving) continue;
                if (shared.HasValue && shared.Value != lane.Surface) return null;
                shared = lane.Surface;
            }

            return shared;
        }

        static float LengthOf(Way way, Dictionary<long, Vector2> positions)
        {
            float length = 0f;
            for (int i = 1; i < way.Nodes.Count; i++)
            {
                if (positions.TryGetValue(way.Nodes[i - 1], out Vector2 a) && positions.TryGetValue(way.Nodes[i], out Vector2 b)) length += Vector2.Distance(a, b);
            }

            return length;
        }
    }
}
