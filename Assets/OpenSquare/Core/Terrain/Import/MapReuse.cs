using System;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>The real place a new game asks for: the box drawn on the picker, the grid and the layers.</summary>
    public struct RealPlaceRequest
    {
        public double Latitude, Longitude;
        public float Width, Length, CellSize;
        public RealMapLayers Layers;

        /// <summary>A request from the new-game screen: every layer but the two it lets the player turn off.</summary>
        public static RealPlaceRequest FromMenu(double latitude, double longitude, float width, float length, float cellSize,
            bool water, bool landUse)
        {
            RealMapLayers layers = RealMapLayers.All;
            layers.Water = water;
            layers.LandUse = landUse;
            return new RealPlaceRequest
            {
                Latitude = latitude, Longitude = longitude, Width = width, Length = length, CellSize = cellSize, Layers = layers,
            };
        }
    }

    /// <summary>
    /// What a finished map folder's <c>map.json</c> says about the place it
    /// was built from. <see cref="Layers"/> is null for a map built before it
    /// was recorded (issue #1222): its layers are not compared.
    /// </summary>
    public sealed class RecordedPlace
    {
        /// <summary>False for a map that is not of a real place (invented, flat) or whose <c>map.json</c> cannot be read.</summary>
        public bool IsRealPlace;
        public double Latitude, Longitude;
        public float Width, Length, CellSize;

        /// <summary>The layers it was built with, as <see cref="RealMapLayers.ToString"/> names them; null when not recorded.</summary>
        public string Layers;

        /// <summary>A map folder holding something other than a real place.</summary>
        public static RecordedPlace NotARealPlace => new RecordedPlace { IsRealPlace = false };
    }

    /// <summary>How a finished map differs from the place asked for; <see cref="None"/> when it is the same place.</summary>
    public enum PlaceDifference
    {
        None,

        /// <summary>The map is not of a real place, or its <c>map.json</c> cannot be read.</summary>
        NotARealPlace,
        Centre,
        Size,
        Grid,
        Layers,
    }

    /// <summary>What starting a real place under a name does.</summary>
    public enum MapReuseVerdict
    {
        /// <summary>No finished map has the name: the place is built under it.</summary>
        Build,

        /// <summary>The name's map is this place: it opens at once.</summary>
        Reuse,

        /// <summary>The name's map is of another place: neither reused nor replaced; <see cref="MapReuseCheck.FreeName"/> is offered.</summary>
        OtherPlace,
    }

    /// <summary>The verdict for a name, why, and the name to offer instead.</summary>
    public sealed class MapReuseCheck
    {
        public MapReuseVerdict Verdict;
        public PlaceDifference Difference;

        /// <summary>The name asked for.</summary>
        public string Name;

        /// <summary>
        /// With <see cref="MapReuseVerdict.OtherPlace"/>, the name with the
        /// lowest number (from 2) whose folder is free or holds this very place;
        /// otherwise <see cref="Name"/>.
        /// </summary>
        public string FreeName;
    }

    /// <summary>
    /// Whether a real place may open the map already built under its name
    /// (issue #1222). A map folder is picked by the name alone, so a new box
    /// drawn under the last game's name used to open the old place. Now the
    /// finished map is reused only when its centre, size, grid and layers
    /// match the request; otherwise it is left alone and a numbered name is
    /// offered ("Lisboa 2"). Unity-free; the caller reads the folders.
    /// </summary>
    public static class MapReuse
    {
        /// <summary>The same as <c>MapDefinition.MaxSide</c> (which is not Unity-free).</summary>
        const float MaxSide = 200_000f;

        /// <summary>Metres in a degree of latitude, as near as the comparison needs.</summary>
        const double MetresPerDegree = 111_320.0;

        /// <summary>Highest number tried for a free name.</summary>
        public const int MaxNumber = 999;

        /// <summary>
        /// How a finished map differs from the request. Centres within one grid
        /// cell and sides within one cell (after the rounding a map's sides get)
        /// count as the same: rounding, not a new box. A map without recorded
        /// layers is compared on the rest.
        /// </summary>
        public static PlaceDifference Compare(RecordedPlace map, in RealPlaceRequest request)
        {
            if (map == null || !map.IsRealPlace || double.IsNaN(map.Latitude) || double.IsNaN(map.Longitude) || map.CellSize <= 0f)
            {
                return PlaceDifference.NotARealPlace;
            }

            if (Math.Abs(map.CellSize - request.CellSize) > 1e-3f) return PlaceDifference.Grid;

            float cell = request.CellSize;
            if (Math.Abs(map.Width - Side(request.Width, cell)) > cell * 1.01f || Math.Abs(map.Length - Side(request.Length, cell)) > cell * 1.01f)
            {
                return PlaceDifference.Size;
            }

            if (CentreMetres(map.Latitude, map.Longitude, request.Latitude, request.Longitude) > cell)
            {
                return PlaceDifference.Centre;
            }

            if (map.Layers != null && !SameLayers(map.Layers, request.Layers)) return PlaceDifference.Layers;
            return PlaceDifference.None;
        }

        /// <summary>
        /// The verdict for building <paramref name="request"/> under
        /// <paramref name="name"/> (already a safe folder name).
        /// <paramref name="lookup"/> gives the finished map in a map folder
        /// (by folder name), or null when the folder has none.
        /// </summary>
        public static MapReuseCheck Check(string name, in RealPlaceRequest request, Func<string, RecordedPlace> lookup)
        {
            if (lookup == null) throw new ArgumentNullException(nameof(lookup));
            RecordedPlace map = lookup(GridSpacing.FolderName(name, request.CellSize));
            if (map == null)
            {
                return new MapReuseCheck { Verdict = MapReuseVerdict.Build, Name = name, FreeName = name };
            }

            PlaceDifference difference = Compare(map, request);
            if (difference == PlaceDifference.None)
            {
                return new MapReuseCheck { Verdict = MapReuseVerdict.Reuse, Name = name, FreeName = name };
            }

            return new MapReuseCheck
            {
                Verdict = MapReuseVerdict.OtherPlace, Difference = difference, Name = name, FreeName = FreeName(name, request, lookup),
            };
        }

        /// <summary>
        /// The name to suggest for a box: <paramref name="placeName"/> when it
        /// is free or already this place, else the numbered name.
        /// </summary>
        public static string Suggest(string placeName, in RealPlaceRequest request, Func<string, RecordedPlace> lookup) =>
            Check(placeName, request, lookup).FreeName;

        /// <summary>
        /// "Name 2", "Name 3"... the first whose folder holds no finished map
        /// or this very place. A name that ends in a number already counts on
        /// from its stem ("Lisboa 2" gives "Lisboa 3"), never "Lisboa 2 2".
        /// </summary>
        public static string FreeName(string name, in RealPlaceRequest request, Func<string, RecordedPlace> lookup)
        {
            string stem = Stem(name, out int first);
            // Room for " 999" within the longest folder name.
            int room = GridSpacing.MaxPlaceNameLength - 4;
            if (stem.Length > room) stem = stem.Substring(0, room).TrimEnd(' ', '.');
            for (int n = Math.Max(2, first + 1); n <= MaxNumber; n++)
            {
                string candidate = stem + " " + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
                RecordedPlace map = lookup(GridSpacing.FolderName(candidate, request.CellSize));
                if (map == null || Compare(map, request) == PlaceDifference.None) return candidate;
            }

            return stem + " " + (MaxNumber + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // "Lisboa 2" is stem "Lisboa" and number 2; "Lisboa" is itself and 1.
        static string Stem(string name, out int number)
        {
            number = 1;
            name = (name ?? string.Empty).Trim();
            int space = name.LastIndexOf(' ');
            if (space > 0 && space < name.Length - 1)
            {
                string tail = name.Substring(space + 1);
                bool digits = tail.Length <= 3;
                foreach (char c in tail) digits &= c >= '0' && c <= '9';
                if (digits && int.TryParse(tail, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) && n >= 2)
                {
                    number = n;
                    return name.Substring(0, space).TrimEnd();
                }
            }

            return name;
        }

        // A side as MapDefinition.Create makes it: clamped, then whole cells.
        static float Side(float side, float cell)
        {
            side = Math.Min(Math.Max(side, cell * 2f), MaxSide);
            return (float)Math.Round(side / cell) * cell;
        }

        /// <summary>Roughly how far apart two centres are, in metres (good to a fraction of a percent at map scale).</summary>
        public static double CentreMetres(double latitudeA, double longitudeA, double latitudeB, double longitudeB)
        {
            double north = (latitudeB - latitudeA) * MetresPerDegree;
            double east = Longitudes.Difference(longitudeA, longitudeB) * MetresPerDegree *
                          Math.Cos((latitudeA + latitudeB) * 0.5 * Math.PI / 180.0);
            return Math.Sqrt(north * north + east * east);
        }

        static bool SameLayers(string recorded, RealMapLayers wanted)
        {
            if (!RealMapLayers.TryParse(recorded, out RealMapLayers built, out _)) return false;
            return built.ToString() == wanted.ToString();
        }
    }
}
