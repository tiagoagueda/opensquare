using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using OpenSquare.Core.Terrain.Import;
using UnityEngine;
using UnityEngine.Networking;
using OpenSquare.Core.Localization;

namespace OpenSquare.UI
{
    /// <summary>
    /// Finds places by name with a Nominatim server (OpenStreetMap's own by
    /// default). Searches only when the player presses Enter or the button:
    /// the public server allows one request a second and no search-as-you-type.
    /// Answers are kept, as its usage policy asks (issue #1010): for the
    /// session in memory, and on disk for <see cref="MapServices.SearchCacheLifetime"/>,
    /// so the same words ask the server once.
    /// </summary>
    public static class PlaceSearch
    {
        public sealed class Result
        {
            public string Name;
            public double Latitude;
            public double Longitude;

            /// <summary>South, north, west, east in degrees, or null.</summary>
            public double[] Bounds;

            /// <summary>The ISO 3166 code of its country, upper case, or null when the server did not say.</summary>
            public string Country;
        }

        [Serializable]
        class Item
        {
            public string display_name;
            public string lat;
            public string lon;
            public string[] boundingbox;
            public Address address;
        }

        [Serializable]
        class Address
        {
            public string country_code;
        }

        [Serializable]
        class Wrapper
        {
            public Item[] items;
        }

        static float s_LastRequest = -10f;

        /// <summary>This session's answers, by server and words (<see cref="MapServices.SearchCacheFileName"/>).</summary>
        static readonly Dictionary<string, List<Result>> s_Session = new Dictionary<string, List<Result>>();

        /// <summary>The disk cache of answers (raw JSON, one file per search).</summary>
        static string CacheFolder => Path.Combine(Application.persistentDataPath, "Cache", "place-search");

        public static void Search(string query, Action<List<Result>, string> done)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                done(new List<Result>(), null);
                return;
            }

            string server = UserSettings.Current.SearchServer;
            string key = MapServices.SearchCacheFileName(server, query);
            if (s_Session.TryGetValue(key, out List<Result> known) || (known = ReadCached(key)) != null)
            {
                s_Session[key] = known;
                done(new List<Result>(known), null);
                return;
            }

            if (Time.realtimeSinceStartup - s_LastRequest < 1.1f)
            {
                done(null, Translations.Mark("Wait a second between searches."));
                return;
            }

            string url = server + "?format=json&addressdetails=1&limit=6&q=" + UnityWebRequest.EscapeURL(query.Trim());
            if (OfflineMode.TryRefuse("the place search " + url, out string refusal))
            {
                Debug.Log("OpenSquare: " + refusal); // -osoffline (#1239)
                done(new List<Result>(), null); // a developer switch: the reason is in the log, not in the interface
                return;
            }

            s_LastRequest = Time.realtimeSinceStartup;
            UnityWebRequest request = UnityWebRequest.Get(url);
            request.SetRequestHeader("User-Agent", PlacePicker.UserAgent);
            request.timeout = 20;
            request.SendWebRequest().completed += _ =>
            {
                try
                {
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        done(null, request.error);
                        return;
                    }

                    List<Result> results;
                    string text = request.downloadHandler.text;
                    try
                    {
                        results = Parse(text);
                    }
                    catch (Exception)
                    {
                        // JsonUtility throws on anything that is not JSON (a proxy's error page, a cut-off answer);
                        // without this, done is never called and "Searching..." stays up.
                        done(null, Translations.Mark("The search server's answer could not be read."));
                        return;
                    }

                    s_Session[key] = results;
                    WriteCached(key, text);
                    done(new List<Result>(results), null);
                }
                finally
                {
                    request.Dispose();
                }
            };
        }

        /// <summary>A cached answer still fresh, or null.</summary>
        static List<Result> ReadCached(string key)
        {
            try
            {
                string path = Path.Combine(CacheFolder, key);
                if (!File.Exists(path)) return null;
                if (!MapServices.SearchIsFresh(File.GetLastWriteTimeUtc(path), DateTime.UtcNow) || new FileInfo(path).Length > 256 * 1024)
                {
                    File.Delete(path);
                    return null;
                }

                return Parse(File.ReadAllText(path));
            }
            catch (Exception)
            {
                return null; // unreadable or not JSON: ask the server again
            }
        }

        static void WriteCached(string key, string json)
        {
            try
            {
                if (string.IsNullOrEmpty(json) || json.Length > 256 * 1024) return;
                Directory.CreateDirectory(CacheFolder);
                File.WriteAllText(Path.Combine(CacheFolder, key), json);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // Only the cache is lost.
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_Session.Clear();

        /// <summary>The longest place name shown (#1078): a server's name is cut here, so one cannot fill the list.</summary>
        public const int MaxNameLength = 160;

        /// <summary>The name cut to <see cref="MaxNameLength"/> characters, with "..." when it was cut; null stays null.</summary>
        static string Bounded(string name)
        {
            if (name == null || name.Length <= MaxNameLength) return name;
            return name.Substring(0, MaxNameLength - 3) + "...";
        }

        /// <summary>A two-letter country code in upper case, else null.</summary>
        static string CountryCode(string code) =>
            code != null && code.Length == 2 && char.IsLetter(code[0]) && char.IsLetter(code[1]) ? code.ToUpperInvariant() : null;

        /// <summary>Reads Nominatim's JSON array of places.</summary>
        public static List<Result> Parse(string json)
        {
            var results = new List<Result>();
            Wrapper wrapper = JsonUtility.FromJson<Wrapper>("{\"items\":" + json + "}");
            if (wrapper?.items == null)
            {
                return results;
            }

            foreach (Item item in wrapper.items)
            {
                if (!double.TryParse(item.lat, NumberStyles.Float, CultureInfo.InvariantCulture, out double lat) ||
                    !double.TryParse(item.lon, NumberStyles.Float, CultureInfo.InvariantCulture, out double lon))
                {
                    continue;
                }

                double[] bounds = null;
                if (item.boundingbox != null && item.boundingbox.Length == 4)
                {
                    bounds = new double[4];
                    for (int i = 0; i < 4; i++)
                    {
                        double.TryParse(item.boundingbox[i], NumberStyles.Float, CultureInfo.InvariantCulture, out bounds[i]);
                    }
                }

                results.Add(new Result { Name = Bounded(item.display_name), Latitude = lat, Longitude = lon, Bounds = bounds, Country = CountryCode(item.address?.country_code) });
            }

            return results;
        }
    }
}
