using System;
using System.IO;
using System.Threading;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>Where one real map's OpenStreetMap data comes from (issue #1158).</summary>
    public enum OsmSourceKind
    {
        /// <summary>Geofabrik's regional extracts, cut locally.</summary>
        Extract,

        /// <summary>The project's own Overpass server, then the extract when it is busy.</summary>
        OwnOverpass,
    }

    /// <summary>
    /// Chooses the source of a real map's OpenStreetMap data by its size
    /// (issue #1158, docs/MAPS.md "The own Overpass server"): small maps come
    /// from the project's own Overpass server, when the player's settings
    /// name one (<c>OwnOverpassServer</c>, empty by default: no address is
    /// built into the game), and big maps from Geofabrik's extracts. The
    /// public Overpass servers are never a choice made here (issue #1099).
    /// Unity-free, tested in .NET.
    /// </summary>
    public static class MapSourceChoice
    {
        /// <summary>The largest map the own server answers, square kilometres, when the settings do not say.</summary>
        public const int DefaultMaxAreaKm2 = 100;

        /// <summary>The limits the setting is kept within.</summary>
        public const int LeastMaxAreaKm2 = 1, MostMaxAreaKm2 = 2500;

        /// <summary>Hosts (and their sub-domains) of public Overpass servers, never accepted as the own server (issue #1099).</summary>
        static readonly string[] s_PublicHosts =
        {
            "overpass-api.de",
            "kumi.systems",
            "private.coffee",
            "openstreetmap.fr",
            "openstreetmap.ru",
            "overpass.osm.ch",
        };

        /// <summary>The area of a box in degrees, square kilometres (a flat estimate at the box's middle latitude).</summary>
        public static double AreaKm2(double west, double south, double east, double north)
        {
            if (double.IsNaN(west + south + east + north) || double.IsInfinity(west + south + east + north)) return double.MaxValue;
            double height = Math.Abs(north - south) * 110.574;
            double middle = (north + south) * 0.5 * Math.PI / 180.0;
            double width = Math.Abs(east - west) * 111.320 * Math.Cos(middle);
            return height * Math.Abs(width);
        }

        /// <summary>The limit kept within <see cref="LeastMaxAreaKm2"/> and <see cref="MostMaxAreaKm2"/>.</summary>
        public static int ClampMaxArea(int km2) => Math.Max(LeastMaxAreaKm2, Math.Min(MostMaxAreaKm2, km2));

        /// <summary>Whether <paramref name="address"/>'s host is one of the public Overpass servers.</summary>
        public static bool IsPublicOverpass(string address)
        {
            if (string.IsNullOrWhiteSpace(address) || !Uri.TryCreate(address.Trim(), UriKind.Absolute, out Uri uri)) return false;
            string host = uri.Host.ToLowerInvariant();
            foreach (string known in s_PublicHosts)
            {
                if (host == known || host.EndsWith("." + known, StringComparison.Ordinal)) return true;
            }

            foreach (string url in MapServices.DefaultOverpass)
            {
                if (Uri.TryCreate(url, UriKind.Absolute, out Uri d) && string.Equals(d.Host, host, StringComparison.OrdinalIgnoreCase)) return true;
            }

            return false;
        }

        /// <summary>
        /// The own server's address as kept: trimmed, when it is a web address
        /// and not a public Overpass server; else empty (no own server).
        /// </summary>
        public static string CleanOwn(string address)
        {
            if (!MapServices.IsWebAddress(address) || IsPublicOverpass(address)) return string.Empty;
            return address.Trim();
        }

        /// <summary>
        /// The source for a map of <paramref name="areaKm2"/>: the own server
        /// when one is set and the map is no bigger than <paramref name="maxKm2"/>, else the extract.
        /// </summary>
        public static OsmSourceKind Choose(string ownAddress, double areaKm2, int maxKm2)
        {
            if (CleanOwn(ownAddress).Length == 0) return OsmSourceKind.Extract;
            if (double.IsNaN(areaKm2) || areaKm2 > ClampMaxArea(maxKm2)) return OsmSourceKind.Extract;
            return OsmSourceKind.OwnOverpass;
        }
    }

    /// <summary>
    /// A primary source with the extract behind it (issue #1158): when the own
    /// Overpass server is busy or unreachable (<see cref="OverpassUnavailableException"/>),
    /// the rest of the batch is read from the extract; when it answered but
    /// could not run one query, that query alone is. The extract is made
    /// only when it is first needed.
    /// </summary>
    public sealed class FallbackOsmSource : IOsmSource
    {
        readonly IOsmSource m_Primary;
        readonly Func<IOsmSource> m_MakeFallback;
        IOsmSource m_Fallback;
        bool m_Fallen;

        public event Action<string> Status;
        public event Action<int> Waiting;

        public FallbackOsmSource(IOsmSource primary, Func<IOsmSource> fallback)
        {
            m_Primary = primary ?? throw new ArgumentNullException(nameof(primary));
            m_MakeFallback = fallback ?? throw new ArgumentNullException(nameof(fallback));
            m_Primary.Status += m => Status?.Invoke(m);
            m_Primary.Waiting += s => Waiting?.Invoke(s);
        }

        /// <summary>Whether the rest of the batch comes from the extract.</summary>
        public bool UsingFallback => m_Fallen;

        public void BeginBatch()
        {
            m_Fallen = false; // the own server is tried again for the next map
            m_Primary.BeginBatch();
            m_Fallback?.BeginBatch();
        }

        public void Fetch(string query, string path, CancellationToken cancel)
        {
            if (!m_Fallen)
            {
                try
                {
                    m_Primary.Fetch(query, path, cancel);
                    return;
                }
                catch (OverpassUnavailableException e)
                {
                    m_Fallen = true;
                    Status?.Invoke("The project's map server is busy or unreachable, so the regional extract is used instead (" + e.Message + ")");
                }
                catch (IOException e) when (!cancel.IsCancellationRequested)
                {
                    Status?.Invoke("The project's map server could not answer one query, so the regional extract is used for it (" + e.Message + ")");
                }
            }

            if (m_Fallback == null)
            {
                m_Fallback = m_MakeFallback();
                m_Fallback.Status += m => Status?.Invoke(m);
                m_Fallback.Waiting += s => Waiting?.Invoke(s);
                m_Fallback.BeginBatch();
            }

            m_Fallback.Fetch(query, path, cancel);
        }
    }
}
