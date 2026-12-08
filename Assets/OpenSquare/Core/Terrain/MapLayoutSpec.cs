using System;
using System.Globalization;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The layout of an invented map, as it is remembered by the New game page and as it can be given on the
    /// command line (<c>-osnewmap</c>, issue #892). Unity-free and tested in .NET (<c>MapLayoutSpecTests</c>).
    /// </summary>
    public static class MapLayoutSpec
    {
        /// <summary>The letters that name a side's kind, in the order of <see cref="SideKind"/>: land, sea, river, mountains.</summary>
        const string KindLetters = "lsrm";

        /// <summary>
        /// Brings remembered ground settings within what the page offers: a layout, side or middle that is not
        /// known goes back to the default, and the water level, hills and mountains keep to their ranges. The seed is kept.
        /// </summary>
        public static ProceduralSettings Clean(ProceduralSettings s)
        {
            ProceduralSettings fresh = ProceduralSettings.Default(s.Seed);
            if (!Enum.IsDefined(typeof(MapLayout), s.Layout)) s.Layout = MapLayout.Any;
            if (!Enum.IsDefined(typeof(MiddleKind), s.Middle)) s.Middle = MiddleKind.Land;
            if (!Enum.IsDefined(typeof(SideKind), s.North)) s.North = SideKind.Land;
            if (!Enum.IsDefined(typeof(SideKind), s.East)) s.East = SideKind.Land;
            if (!Enum.IsDefined(typeof(SideKind), s.South)) s.South = SideKind.Land;
            if (!Enum.IsDefined(typeof(SideKind), s.West)) s.West = SideKind.Land;
            s.SeaShare = Finite(s.SeaShare, 0f, 1f, fresh.SeaShare);
            s.HillHeight = Finite(s.HillHeight, 0f, ProceduralSettings.MaxHillHeight, fresh.HillHeight);
            s.MountainHeight = Finite(s.MountainHeight, 0f, ProceduralSettings.MaxMountainHeight, fresh.MountainHeight);
            if (!(s.FeatureSize > 0f)) s.FeatureSize = fresh.FeatureSize;
            return s;
        }

        static float Finite(float v, float lo, float hi, float otherwise) =>
            float.IsNaN(v) || float.IsInfinity(v) ? otherwise : v < lo ? lo : v > hi ? hi : v;

        /// <summary>
        /// Reads a layout from the parts of <c>-osnewmap</c> after the seed:
        /// <c>sides[,middle[,water[,hills[,mountains]]]]</c>. <c>sides</c> is four letters for north, east, south and west,
        /// each <c>l</c> (land), <c>s</c> (sea), <c>r</c> (river) or <c>m</c> (mountains), or <c>any</c> for land and sea
        /// wherever the seed puts them. <c>middle</c> is <c>land</c> or <c>lake</c>; <c>water</c> is 0 to 1; hills and
        /// mountains are heights in metres. Anything left out keeps the default in <paramref name="settings"/>.
        /// Returns false, with <paramref name="error"/> saying why, when a part cannot be read.
        /// </summary>
        public static bool TryParse(string[] parts, int first, ref ProceduralSettings settings, out string error)
        {
            error = null;
            ProceduralSettings s = settings;
            int n = parts == null ? 0 : parts.Length - first;
            if (n >= 1 && parts[first].Trim().Length > 0)
            {
                string sides = parts[first].Trim().ToLowerInvariant();
                if (sides == "any") s.Layout = MapLayout.Any;
                else if (sides.Length == 4)
                {
                    s.Layout = MapLayout.Sides;
                    MapSides[] order = { MapSides.North, MapSides.East, MapSides.South, MapSides.West };
                    for (int i = 0; i < 4; i++)
                    {
                        int kind = KindLetters.IndexOf(sides[i]);
                        if (kind < 0)
                        {
                            error = "sides '" + sides + "': use four letters of l, s, r, m for north, east, south, west";
                            return false;
                        }

                        s.SetSide(order[i], (SideKind)kind);
                    }
                }
                else
                {
                    error = "sides '" + sides + "': use four letters of l, s, r, m for north, east, south, west, or any";
                    return false;
                }
            }

            if (n >= 2 && parts[first + 1].Trim().Length > 0)
            {
                string middle = parts[first + 1].Trim().ToLowerInvariant();
                if (middle == "lake") s.Middle = MiddleKind.Lake;
                else if (middle == "land") s.Middle = MiddleKind.Land;
                else
                {
                    error = "middle '" + middle + "': use land or lake";
                    return false;
                }
            }

            if (!Number(parts, first + 2, n > 2, "water", ref s.SeaShare, out error)) return false;
            if (!Number(parts, first + 3, n > 3, "hills", ref s.HillHeight, out error)) return false;
            if (!Number(parts, first + 4, n > 4, "mountains", ref s.MountainHeight, out error)) return false;
            settings = Clean(s);
            return true;
        }

        static bool Number(string[] parts, int at, bool present, string name, ref float value, out string error)
        {
            error = null;
            if (!present || parts[at].Trim().Length == 0) return true;
            if (!float.TryParse(parts[at], NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
            {
                error = name + " '" + parts[at] + "' is not a number";
                return false;
            }

            value = v;
            return true;
        }
    }
}
