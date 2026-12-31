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
        /// known goes back to the default, and the water level, hills, mountains, terrain scale and base elevation keep
        /// to their ranges (issue #960); a coast or river width not known goes back to a beach and the water level's.
        /// A generator not known (<see cref="ProceduralSettings.Shape"/>) becomes the current one. The seed is kept.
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
            s.FeatureSize = Finite(s.FeatureSize, ProceduralSettings.MinFeatureSize, ProceduralSettings.MaxFeatureSize, fresh.FeatureSize);
            s.BaseElevation = Finite(s.BaseElevation, 0f, ProceduralSettings.MaxBaseElevation, 0f);
            if (!Enum.IsDefined(typeof(CoastKind), s.Coast)) s.Coast = CoastKind.Beach;
            if (!Enum.IsDefined(typeof(RiverSize), s.Rivers)) s.Rivers = RiverSize.WithWater;
            if (!Enum.IsDefined(typeof(WoodsAmount), s.Woods)) s.Woods = WoodsAmount.Some;
            if (!Enum.IsDefined(typeof(ReserveAmount), s.Reserves)) s.Reserves = ReserveAmount.AFew;
            if (!Enum.IsDefined(typeof(LandformsChoice), s.Landforms)) s.Landforms = LandformsChoice.On;
            if (s.Shape < 0 || s.Shape > ProceduralSettings.CurrentShape) s.Shape = ProceduralSettings.CurrentShape;
            return s;
        }

        static float Finite(float v, float lo, float hi, float otherwise) =>
            float.IsNaN(v) || float.IsInfinity(v) ? otherwise : v < lo ? lo : v > hi ? hi : v;

        /// <summary>
        /// Reads a layout from the parts of <c>-osnewmap</c> after the seed:
        /// <c>sides[,middle[,water[,hills[,mountains]]]]</c>. <c>sides</c> is four letters for north, east, south and west,
        /// each <c>l</c> (land), <c>s</c> (sea), <c>r</c> (river) or <c>m</c> (mountains), or <c>any</c> for land and sea
        /// wherever the seed puts them. <c>middle</c> is <c>land</c> or <c>lake</c>; <c>water</c> is 0 to 1; hills and
        /// mountains are heights in metres. Then (issue #960) <c>scale</c>, the terrain scale in metres;
        /// <c>base</c>, the base elevation in metres; <c>coast</c>, one of <c>beach</c>, <c>cliffs</c>, <c>rocky</c>,
        /// <c>inlets</c>; and <c>rivers</c>, one of <c>water</c> (from the water level), <c>narrow</c>, <c>medium</c>,
        /// <c>wide</c>; and (issue #956) <c>woods</c>, one of <c>bare</c>, <c>some</c>, <c>much</c>, and <c>reserves</c>, one of
        /// <c>none</c>, <c>few</c>, <c>many</c>; and (issue #961) <c>landforms</c>, <c>off</c> or <c>on</c>, then
        /// <c>climate</c>, a climate type (<see cref="TryParseClimate"/>).
        /// Anything left out keeps the default in <paramref name="settings"/>.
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
            if (!Number(parts, first + 5, n > 5, "scale", ref s.FeatureSize, out error)) return false;
            if (!Number(parts, first + 6, n > 6, "base", ref s.BaseElevation, out error)) return false;
            if (!Word(parts, first + 7, n > 7, "coast", CoastWords, ref s.Coast, out error)) return false;
            if (!Word(parts, first + 8, n > 8, "rivers", RiverWords, ref s.Rivers, out error)) return false;
            if (!Word(parts, first + 9, n > 9, "woods", WoodsWords, ref s.Woods, out error)) return false;
            if (!Word(parts, first + 10, n > 10, "reserves", ReserveWords, ref s.Reserves, out error)) return false; // #956
            if (!Word(parts, first + 11, n > 11, "landforms", LandformWords, ref s.Landforms, out error)) return false; // #961
            if (!TryParseClimate(parts, first, out _, out error)) return false;
            settings = Clean(s);
            return true;
        }

        /// <summary>
        /// The climate part of <c>-osnewmap</c>, after the landforms (issue #961): the id of a climate type
        /// (<see cref="Sky.ClimateCatalog.Types"/>), or null when it is left out.
        /// </summary>
        public static bool TryParseClimate(string[] parts, int first, out string climate, out string error)
        {
            climate = null;
            error = null;
            int at = first + 12;
            if (parts == null || parts.Length <= at || parts[at].Trim().Length == 0) return true;
            string id = parts[at].Trim().ToLowerInvariant();
            if (Sky.ClimateCatalog.Type(id) == null)
            {
                var ids = new System.Collections.Generic.List<string>();
                foreach (Sky.ClimateCatalog.ClimateType type in Sky.ClimateCatalog.Types) ids.Add(type.Id);
                error = "climate '" + id + "': use " + string.Join(", ", ids);
                return false;
            }

            climate = id;
            return true;
        }

        /// <summary>The terrain grids an invented map is offered with, metres between height samples.</summary>
        public static readonly float[] CellSizes = { 4f, 8f, 16f, 32f };

        /// <summary>
        /// The terrain grid part of <c>-osnewmap</c>, after the climate (issue #1822): one of <see cref="CellSizes"/>,
        /// in metres; <paramref name="cell"/> is kept when it is left out.
        /// </summary>
        public static bool TryParseCell(string[] parts, int first, ref float cell, out string error)
        {
            float v = cell;
            int at = first + 13;
            if (!Number(parts, at, parts != null && parts.Length > at, "grid", ref v, out error)) return false;
            if (v != cell && Array.IndexOf(CellSizes, v) < 0)
            {
                error = "grid '" + parts[at] + "': use 4, 8, 16 or 32";
                return false;
            }

            cell = v;
            return true;
        }

        /// <summary>
        /// The last part of a map's code (<see cref="MapCode"/>) after <c>-osnewmap</c>, behind the grid (issue #1822):
        /// the generator that makes the map, 0 to <see cref="ProceduralSettings.CurrentShape"/>; <paramref name="shape"/>
        /// is kept when it is left out.
        /// </summary>
        public static bool TryParseShape(string[] parts, int first, ref int shape, out string error)
        {
            error = null;
            int at = first + 14;
            if (parts == null || parts.Length <= at || parts[at].Trim().Length == 0) return true;
            if (!int.TryParse(parts[at].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int v) || v > ProceduralSettings.CurrentShape)
            {
                error = "generator '" + parts[at] + "': this game makes maps of 0 to " + ProceduralSettings.CurrentShape.ToString(CultureInfo.InvariantCulture);
                return false;
            }

            shape = v;
            return true;
        }

        /// <summary>
        /// The natural hazards part of <c>-osnewmap</c>, last, after the grid and a map code's generator (issue #1819):
        /// the id of a kind (<see cref="Disasters.PlaceHazards.Types"/>), or null when it is left out.
        /// </summary>
        public static bool TryParseHazards(string[] parts, int first, out string hazards, out string error)
        {
            hazards = null;
            error = null;
            int at = first + 15;
            if (parts == null || parts.Length <= at || parts[at].Trim().Length == 0) return true;
            hazards = Disasters.PlaceHazards.Type(parts[at].Trim())?.Id;
            if (hazards != null) return true;
            var ids = new System.Collections.Generic.List<string>();
            foreach (Disasters.PlaceHazards.HazardType type in Disasters.PlaceHazards.Types) ids.Add(type.Id);
            error = "hazards '" + parts[at].Trim() + "': use " + string.Join(", ", ids);
            return false;
        }

        /// <summary>The words for <see cref="CoastKind"/> and <see cref="RiverSize"/>, in the order of their numbers.</summary>
        static readonly string[] CoastWords = { "beach", "cliffs", "rocky", "inlets" }, RiverWords = { "water", "narrow", "medium", "wide" },
            WoodsWords = { "bare", "some", "much" }, ReserveWords = { "none", "few", "many" }, LandformWords = { "off", "on" };

        /// <summary>
        /// The text <see cref="TryParse"/> reads back into the same ground, for challenge codes (issue #658): a part
        /// that is <see cref="ProceduralSettings.Default"/>'s is left empty, and empty parts at the end are left out.
        /// A text without the landforms part (a code shared before issue #1822) means none, as it always has.
        /// The seed and the <see cref="ProceduralSettings.Shape"/> are not in it. A part added to
        /// <see cref="TryParse"/> is added here too.
        /// </summary>
        public static string Format(ProceduralSettings settings)
        {
            ProceduralSettings s = Clean(settings), d = ProceduralSettings.Default(settings.Seed);
            string Part(float v, float usual) => v == usual ? string.Empty : v.ToString("R", CultureInfo.InvariantCulture);
            string sides = s.Layout != MapLayout.Sides ? "any"
                : string.Concat(KindLetters[(int)s.North], KindLetters[(int)s.East], KindLetters[(int)s.South], KindLetters[(int)s.West]);
            string[] parts =
            {
                sides,
                s.Middle == MiddleKind.Lake ? "lake" : string.Empty,
                Part(s.SeaShare, d.SeaShare), Part(s.HillHeight, d.HillHeight), Part(s.MountainHeight, d.MountainHeight),
                Part(s.FeatureSize, d.FeatureSize), Part(s.BaseElevation, d.BaseElevation),
                s.Coast == d.Coast ? string.Empty : CoastWords[(int)s.Coast],
                s.Rivers == d.Rivers ? string.Empty : RiverWords[(int)s.Rivers],
                s.Woods == d.Woods ? string.Empty : WoodsWords[(int)s.Woods],
                s.Reserves == d.Reserves ? string.Empty : ReserveWords[(int)s.Reserves],
                s.Landforms == d.Landforms ? string.Empty : LandformWords[(int)s.Landforms],
            };
            return string.Join(",", parts).TrimEnd(',');
        }

        /// <summary>The woods, reserves and landforms parts, written out (<see cref="Format"/> leaves the usual ones empty).</summary>
        internal static string[] NatureWords(in ProceduralSettings s) => new[] { WoodsWords[(int)s.Woods], ReserveWords[(int)s.Reserves], LandformWords[(int)s.Landforms] };

        static bool Word<T>(string[] parts, int at, bool present, string name, string[] words, ref T value, out string error) where T : Enum
        {
            error = null;
            if (!present || parts[at].Trim().Length == 0) return true;
            string word = parts[at].Trim().ToLowerInvariant();
            int index = Array.IndexOf(words, word);
            if (index < 0)
            {
                error = name + " '" + word + "': use " + string.Join(", ", words);
                return false;
            }

            value = (T)Enum.ToObject(typeof(T), index);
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
