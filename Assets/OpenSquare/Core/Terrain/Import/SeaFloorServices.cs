using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// One open sea-floor grid a real map can take its depths from (issue
    /// #1266): where it is asked for, what it covers and how it is credited.
    /// </summary>
    public sealed class SeaFloorService
    {
        /// <summary>Short name, used in cache file names ("noaa", "emodnet").</summary>
        public string Id;

        /// <summary>Its name in the log and the map's attribution.</summary>
        public string Name;

        /// <summary>
        /// The address of a GeoTIFF of a box: <c>{west}</c>, <c>{south}</c>,
        /// <c>{east}</c> and <c>{north}</c> in degrees, and optionally
        /// <c>{width}</c> and <c>{height}</c> in pixels.
        /// </summary>
        public string Address;

        /// <summary>The box it covers, degrees.</summary>
        public double West = -180, South = -90, East = 180, North = 90;

        /// <summary>The size of its own cells, arc-seconds.</summary>
        public double ArcSeconds;

        /// <summary>Whether its depths are below a chart datum near the lowest tide rather than mean sea level (<see cref="SeaFloorLayer.ChartDatum"/>).</summary>
        public bool ChartDatum;

        /// <summary>What the map's attribution says when it is used.</summary>
        public string Attribution;

        /// <summary>Its cell size in metres (an arc-second of latitude is about 30.9 m).</summary>
        public float CellMetres => (float)(ArcSeconds * MapServicesGeo.MetresPerArcSecond);

        /// <summary>Whether it covers any of a box (degrees, west to east without wrapping).</summary>
        public bool Overlaps(double west, double south, double east, double north) =>
            west < East && east > West && south < North && north > South;
    }

    /// <summary>The metres in a degree and an arc-second, without the Unity-side projection.</summary>
    static class MapServicesGeo
    {
        public const double MetresPerDegree = 111_320.0;
        public const double MetresPerArcSecond = MetresPerDegree / 3600.0;
    }

    /// <summary>
    /// The sea-floor grids a real map asks for (issue #1266, docs/MAPS.md
    /// "The sea floor"): NOAA's global mosaic everywhere, with ETOPO 2022
    /// under NOAA's finer coastal models; EMODnet's over European seas.
    /// Their addresses can be changed in settings.json (<c>SeaFloorServer</c>,
    /// <c>EuropeanSeaFloorServer</c>), as the elevation server's can.
    /// Unity-free, tested in .NET.
    /// </summary>
    public static class SeaFloorServices
    {
        /// <summary>
        /// NOAA NCEI's DEM global mosaic: ETOPO 2022 (15 arc-seconds) over the
        /// whole world, NOAA's coastal relief models and CUDEM where they are
        /// finer. Public domain. An ArcGIS image service that cuts any box.
        /// </summary>
        public const string DefaultGlobal =
            "https://gis.ngdc.noaa.gov/arcgis/rest/services/DEM_mosaics/DEM_global_mosaic/ImageServer/exportImage" +
            "?bbox={west},{south},{east},{north}&bboxSR=4326&imageSR=4326&size={width},{height}" +
            "&format=tiff&pixelType=F32&interpolation=RSP_BilinearInterpolation&noData=-99999&compression=None&f=image";

        /// <summary>
        /// EMODnet Bathymetry's DTM (1/16 arc-minute) over European seas, by
        /// its WCS. CC BY 4.0. Asked for only where it covers the map.
        /// </summary>
        public const string DefaultEuropean =
            "https://ows.emodnet-bathymetry.eu/wcs?service=WCS&version=2.0.1&request=GetCoverage&coverageId=emodnet__mean" +
            "&format=image/tiff&subset=Lat({south},{north})&subset=Long({west},{east})";

        public const string GlobalAttribution =
            "Sea floor: NOAA National Centers for Environmental Information, DEM global mosaic " +
            "(ETOPO 2022 15 arc-second global relief model, doi:10.25921/fd45-gt74, and NOAA coastal models), public domain.";

        public const string EuropeanAttribution =
            "Sea floor: EMODnet Bathymetry Consortium, EMODnet Digital Bathymetry (DTM), " +
            "https://emodnet.ec.europa.eu/en/bathymetry, CC BY 4.0.";

        /// <summary>What the map's attribution says when no sea-floor data could be had.</summary>
        public const string FlatNote = "Sea floor: flat, 4 m deep (no sea-floor data";

        /// <summary>The finest a file is asked for, metres per pixel, and the most pixels along a side.</summary>
        public const double FinestMetres = 60.0;
        public const int MaxPixels = 2048;

        /// <summary>The biggest sea-floor file kept, bytes (a 2048 x 2048 float grid is 16 MB).</summary>
        public const long MaxBytes = 64L * 1024 * 1024;

        static volatile string s_Global = DefaultGlobal;
        static volatile string s_European = DefaultEuropean;

        /// <summary>The global grid's address in force.</summary>
        public static string Global => s_Global;

        /// <summary>The European grid's address in force.</summary>
        public static string European => s_European;

        /// <summary>Puts the player's addresses in force; one that is not usable (<see cref="CleanAddress"/>) falls back to the default.</summary>
        public static void Use(string global, string european)
        {
            s_Global = CleanAddress(global, DefaultGlobal);
            s_European = CleanAddress(european, DefaultEuropean);
        }

        /// <summary>
        /// The address if it is a web address with <c>{west}</c>, <c>{south}</c>,
        /// <c>{east}</c> and <c>{north}</c> and no other placeholder than those
        /// and <c>{width}</c>, <c>{height}</c>; else the fallback.
        /// </summary>
        public static string CleanAddress(string address, string fallback)
        {
            if (string.IsNullOrWhiteSpace(address)) return fallback;
            string a = address.Trim();
            foreach (string key in new[] { "{west}", "{south}", "{east}", "{north}" })
            {
                if (a.IndexOf(key, StringComparison.Ordinal) < 0) return fallback;
            }

            string sample = Fill(a, -9.25, 38.6, -9.05, 38.75, 16, 16);
            if (sample.IndexOf('{') >= 0 || sample.IndexOf('}') >= 0) return fallback;
            return MapServices.IsWebAddress(sample) ? a : fallback;
        }

        /// <summary>
        /// The services covering a box (degrees: west, south, east, north),
        /// the global one first, finer ones after, as the sea floor layers
        /// them. A box across 180 degrees is split by the caller's tiles; here
        /// only the European grid's box is checked.
        /// </summary>
        public static List<SeaFloorService> Covering(double west, double south, double east, double north)
        {
            var list = new List<SeaFloorService>
            {
                new SeaFloorService
                {
                    Id = "noaa", Name = "NOAA DEM global mosaic (ETOPO 2022)", Address = Global, ArcSeconds = 15,
                    Attribution = GlobalAttribution,
                },
            };

            var europe = new SeaFloorService
            {
                Id = "emodnet", Name = "EMODnet Bathymetry DTM", Address = European, ArcSeconds = 3.75, ChartDatum = true,
                West = -70.5, South = 11, East = 43, North = 90, Attribution = EuropeanAttribution,
            };
            if (europe.Overlaps(west, south, east, north)) list.Add(europe);
            return list;
        }

        /// <summary>
        /// The pixels a box is asked for at: about <see cref="FinestMetres"/>
        /// each, at most <see cref="MaxPixels"/> along a side, at least 8.
        /// </summary>
        public static (int width, int height) Pixels(double west, double south, double east, double north)
        {
            double midLat = (south + north) * 0.5 * Math.PI / 180.0;
            double wide = Math.Max(0.0, east - west) * MapServicesGeo.MetresPerDegree * Math.Max(0.05, Math.Cos(midLat));
            double tall = Math.Max(0.0, north - south) * MapServicesGeo.MetresPerDegree;
            double metres = Math.Max(FinestMetres, Math.Max(wide, tall) / MaxPixels);
            int w = (int)Math.Ceiling(wide / metres), h = (int)Math.Ceiling(tall / metres);
            return (Math.Max(8, Math.Min(MaxPixels, w)), Math.Max(8, Math.Min(MaxPixels, h)));
        }

        /// <summary>A service's address for a box.</summary>
        public static string Url(SeaFloorService service, double west, double south, double east, double north)
        {
            (int w, int h) = Pixels(west, south, east, north);
            return Fill(service.Address, west, south, east, north, w, h);
        }

        static string Fill(string address, double west, double south, double east, double north, int width, int height)
        {
            string D(double v) => v.ToString("0.######", CultureInfo.InvariantCulture);
            return address
                .Replace("{west}", D(west)).Replace("{south}", D(south)).Replace("{east}", D(east)).Replace("{north}", D(north))
                .Replace("{width}", width.ToString(CultureInfo.InvariantCulture))
                .Replace("{height}", height.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// The cache file of a service's grid for a box: its id, the box, and
        /// a short hash of the address, so a changed address is fetched anew.
        /// </summary>
        public static string CacheFileName(SeaFloorService service, double west, double south, double east, double north)
        {
            uint hash = 2166136261;
            foreach (char c in service.Address ?? string.Empty)
            {
                hash = (hash ^ c) * 16777619;
            }

            return string.Format(CultureInfo.InvariantCulture, "{0}_{1:0.0000}_{2:0.0000}_{3:0.0000}_{4:0.0000}_{5:x8}.tif",
                service.Id, west, south, east, north, hash);
        }

        /// <summary>The note in a map's attribution when it has the flat floor, with the reason.</summary>
        public static string FlatAttribution(string reason) =>
            FlatNote + (string.IsNullOrWhiteSpace(reason) ? "" : ": " + reason.Trim().TrimEnd('.')) + ").";
    }

    /// <summary>
    /// The sea-floor grids a build found for a map (issue #1266), coarse
    /// first: the files in the cache and the services they came from, and
    /// why any could not be had.
    /// </summary>
    public sealed class SeaFloorRequest
    {
        public readonly List<(SeaFloorService Service, string Path)> Files = new List<(SeaFloorService, string)>();

        /// <summary>Why a grid could not be had (offline, a service down), or null.</summary>
        public string Problem;
    }
}
