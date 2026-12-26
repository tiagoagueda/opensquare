using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Blueprints
{
    /// <summary>
    /// The <c>landmark</c> block of a blueprint (#1590, format 3): which real thing it is. The keys mean what they mean in
    /// an asset's <c>[landmark]</c> and <c>[location]</c>. Today the game acts on the platforms of <see cref="Exempt"/> alone; the others
    /// are read and written back, for the rest of format 3.
    /// </summary>
    public sealed class LandmarkInfo
    {
        public string RealName = string.Empty;

        /// <summary>One in a city at most.</summary>
        public bool Unique;

        /// <summary>
        /// The named sets of limits it is free of (decision 40). The game knows <see cref="PlatformLimits"/>: its platforms
        /// are free of the region's limits (X1), and the track under them may not change (X2). It honours it only for a
        /// blueprint a package ships, never one in the player's own content. Other names are kept.
        /// </summary>
        public readonly List<string> Exempt = new List<string>();

        /// <summary>The name in <see cref="Exempt"/> of the platform limits.</summary>
        public const string PlatformLimits = "platforms";

        public bool ExemptPlatforms => Exempt.Contains(PlatformLimits);

        /// <summary>Where it stands, degrees; null for no location.</summary>
        public double? Latitude, Longitude;

        /// <summary>The ground there, metres above the sea; null when not said.</summary>
        public double? ElevationM;

        /// <summary>Its OpenStreetMap object (<c>way/1</c>); empty for none.</summary>
        public string Osm = string.Empty;

        public readonly List<string> StandsInFor = new List<string>();
        public string HoldFromRelease = string.Empty;

        /// <summary>From when until when it stands (decision 24), as an asset's dates (<c>"1998"</c>, <c>"1998-03"</c>); null for no bound.</summary>
        public AssetDate? Since, Until;

        /// <summary>The visitor data of the whole (decision 42), as the file's JSON object; empty for none.</summary>
        public string Attraction = string.Empty;

        /// <summary>
        /// What building it costs, euros (#1665): what the city pays when the player proposes it. A new game on a real
        /// map places it free. Null when the file does not say; then it cannot be proposed.
        /// </summary>
        public double? BuildPriceEur;

        /// <summary>What rebuilding the whole after damage costs, euros (#1665, for the repair of #1663); null when the file does not say.</summary>
        public double? RebuildPriceEur;

        /// <summary>
        /// What turning the standing landmark it stands in for into this one costs, euros (#1677): a package's own
        /// version of a bridge that adds a railway to it is built as an upgrade of the one that stands, for this sum.
        /// Null when the file does not say; then the upgrade costs the whole build price.
        /// </summary>
        public double? UpgradePriceEur;

        /// <summary>
        /// A state the real thing came to by a loss, a fire or a war (#1667): Notre-Dame without its roof from 2019 to
        /// 2024. A new game dated then has it; nobody proposes it, so a city whose landmark was spared is not offered it.
        /// </summary>
        public bool Loss;

        /// <summary>Whether it stands on a day by its own <see cref="Since"/> and <see cref="Until"/>: built, and not destroyed.</summary>
        public bool StandsOn(AssetDate day)
        {
            if (Since is AssetDate since && AssetDate.CompareShared(day, since) < 0) return false;
            if (Until is AssetDate until && AssetDate.CompareShared(day, until) >= 0) return false;
            return true;
        }

        /// <summary>The most a price may be, euros.</summary>
        public const double MaxPriceEur = 1e12;
    }

    public sealed partial class Blueprint
    {
        /// <summary>The name of the landmark block in a file's <c>requires</c>. The features this game knows: <see cref="KnowsFeature"/>.</summary>
        public const string LandmarkFeature = "landmark";

        /// <summary>Entries <c>exempt</c>, <c>stands_in_for</c> and <c>former_ids</c> list at most, each.</summary>
        public const int MaxLandmarkIds = 256;

        /// <summary>Characters of JSON a landmark's <c>attraction</c> holds at most.</summary>
        public const int MaxAttraction = 16 * 1024;

        /// <summary>Which real thing it is; null for none.</summary>
        public LandmarkInfo Landmark;

        /// <summary>The ids it was shipped under before (#1590): read and written back, for the record of placed blueprints.</summary>
        public readonly List<string> FormerIds = new List<string>();

        /// <summary>Why this game cannot read a file: a feature it <c>requires</c> is unknown here. Null when it can.</summary>
        static string Lacking(Dictionary<string, object> top)
        {
            if (!top.TryGetValue("requires", out object value) || value == null) return null;
            if (!(value is List<object> list)) return "requires is not a list of features";
            var unknown = new List<string>();
            foreach (object f in list)
            {
                if (!(f is string name)) return "requires is not a list of features";
                name = Trim(name);
                if (!KnowsFeature(name) && !unknown.Contains(name) && unknown.Count < 8) unknown.Add(name);
            }

            return unknown.Count == 0 ? null : $"the file needs what this game does not have: {string.Join(", ", unknown)}";
        }

        static string WriteLandmark(LandmarkInfo l)
        {
            var fields = new List<string>();
            if (l.RealName.Length > 0) fields.Add("\"real_name\": " + Quote(l.RealName));
            if (l.Unique) fields.Add("\"unique\": true");
            if (l.Exempt.Count > 0) fields.Add("\"exempt\": " + Texts(l.Exempt));
            if (l.Latitude is double lat && l.Longitude is double lon)
            {
                var at = new StringBuilder("\"location\": {\"latitude\": ").Append(Degrees(lat)).Append(", \"longitude\": ").Append(Degrees(lon));
                if (l.ElevationM is double up) at.Append(", \"elevation_m\": ").Append(Degrees(up));
                if (l.Osm.Length > 0) at.Append(", \"osm\": ").Append(Quote(l.Osm));
                fields.Add(at.Append('}').ToString());
            }

            if (l.StandsInFor.Count > 0) fields.Add("\"stands_in_for\": " + Texts(l.StandsInFor));
            if (l.HoldFromRelease.Length > 0) fields.Add("\"hold_from_release\": " + Quote(l.HoldFromRelease));
            if (l.Since is AssetDate since) fields.Add("\"since\": " + Quote(since.ToString()));
            if (l.Until is AssetDate until) fields.Add("\"until\": " + Quote(until.ToString()));
            if (l.Loss) fields.Add("\"loss\": true");
            if (l.Attraction.Length > 0) fields.Add("\"attraction\": " + l.Attraction);
            if (l.BuildPriceEur is double build) fields.Add("\"build_price_eur\": " + build.ToString("0.##", CultureInfo.InvariantCulture));
            if (l.RebuildPriceEur is double rebuild) fields.Add("\"rebuild_price_eur\": " + rebuild.ToString("0.##", CultureInfo.InvariantCulture));
            if (l.UpgradePriceEur is double upgrade) fields.Add("\"upgrade_price_eur\": " + upgrade.ToString("0.##", CultureInfo.InvariantCulture));
            return "{" + string.Join(", ", fields) + "}";
        }

        void ReadLandmark(Dictionary<string, object> top, List<string> problems)
        {
            ReadIds(top, "former_ids", FormerIds);
            if (!top.TryGetValue("landmark", out object value) || value == null) return;
            if (!(value is Dictionary<string, object> o))
            {
                problems.Add("landmark is not an object");
                return;
            }

            var l = new LandmarkInfo
            {
                RealName = Text(o, "real_name"),
                Unique = o.TryGetValue("unique", out object u) && u is bool unique && unique,
                Loss = o.TryGetValue("loss", out object w) && w is bool loss && loss,
                HoldFromRelease = Text(o, "hold_from_release"),
                Since = Date(o, "since", problems),
                Until = Date(o, "until", problems),
                BuildPriceEur = Price(o, "build_price_eur", problems),
                RebuildPriceEur = Price(o, "rebuild_price_eur", problems),
                UpgradePriceEur = Price(o, "upgrade_price_eur", problems),
            };
            if (JsonLite.Obj(o, "location") is Dictionary<string, object> at)
            {
                double? lat = JsonLite.Num(at, "latitude"), lon = JsonLite.Num(at, "longitude"), up = JsonLite.Num(at, "elevation_m");
                if (lat is double la && lon is double lo && Finite(la) && Finite(lo) && Math.Abs(la) <= 90 && Math.Abs(lo) <= 180)
                {
                    l.Latitude = la;
                    l.Longitude = lo;
                    if (up is double e && Finite(e) && Math.Abs(e) <= 10_000) l.ElevationM = e;
                    l.Osm = Text(at, "osm");
                }
                else
                {
                    problems.Add("landmark: its location is left out: it has no latitude and longitude in degrees");
                }
            }

            if (o.TryGetValue("exempt", out object x) && x is bool all && all) l.Exempt.Add(LandmarkInfo.PlatformLimits); // as format 2's flag
            else ReadIds(o, "exempt", l.Exempt);
            ReadIds(o, "stands_in_for", l.StandsInFor);
            if (JsonLite.Obj(o, "attraction") is Dictionary<string, object> visitors)
            {
                var json = new StringBuilder();
                WriteValue(json, visitors);
                if (json.Length <= MaxAttraction) l.Attraction = json.ToString();
                else problems.Add($"landmark: attraction is left out: it is longer than {MaxAttraction} characters");
            }

            Landmark = l;
        }

        /// <summary>
        /// What a real landmark with units must hold and does not (#1665): its build price, the date it was built
        /// (<c>since</c>) and its rebuild price. The date it was destroyed (<c>until</c>) is for one that no longer
        /// stands, so it is not asked of every file. The state a loss left (<see cref="LandmarkInfo.Loss"/>) is not
        /// built by anyone, so it needs no build price. Empty for a blueprint that is not such a landmark.
        /// </summary>
        public List<string> LandmarkGaps()
        {
            var gaps = new List<string>();
            if (!StandsOnRealMaps) return gaps;
            if (Landmark.BuildPriceEur == null && !Landmark.Loss) gaps.Add("build_price_eur");
            if (Landmark.Since == null) gaps.Add("since");
            if (Landmark.RebuildPriceEur == null) gaps.Add("rebuild_price_eur");
            return gaps;
        }

        static double? Price(Dictionary<string, object> o, string key, List<string> problems)
        {
            if (!o.TryGetValue(key, out object value) || value == null) return null;
            if (value is double eur && Finite(eur) && eur >= 0 && eur <= LandmarkInfo.MaxPriceEur) return Math.Round(eur, 2);
            problems.Add($"landmark: {key} is left out: it is not a sum of euros from 0 to {LandmarkInfo.MaxPriceEur:0}");
            return null;
        }

        static AssetDate? Date(Dictionary<string, object> o, string key, List<string> problems)
        {
            if (!o.TryGetValue(key, out object value) || value == null || value is string none && none.Trim().Length == 0) return null;
            if (value is string s && AssetDate.TryParse(s, out AssetDate date)) return date;
            if (value is double y && y == Math.Floor(y) && y >= AssetDate.MinYear && y <= AssetDate.MaxYear) return new AssetDate((int)y);
            problems.Add($"landmark: {key} is left out: it is not a date such as 1998 or 1998-03");
            return null;
        }

        static void ReadIds(Dictionary<string, object> o, string key, List<string> into)
        {
            if (!(JsonLite.Arr(o, key) is List<object> list)) return;
            foreach (object i in list)
            {
                if (into.Count >= MaxLandmarkIds) return;
                if (i is string id && id.Length > 0 && id.Length <= MaxText && !into.Contains(id)) into.Add(id);
            }
        }

        static string Texts(List<string> items)
        {
            var s = new StringBuilder("[");
            for (int i = 0; i < items.Count; i++) s.Append(i == 0 ? string.Empty : ", ").Append(Quote(items[i]));
            return s.Append(']').ToString();
        }

        /// <summary>A value <see cref="JsonLite"/> read, written back as JSON on one line.</summary>
        static void WriteValue(StringBuilder s, object value)
        {
            switch (value)
            {
                case null: s.Append("null"); break;
                case bool b: s.Append(b ? "true" : "false"); break;
                case double d: s.Append(Finite(d) ? d.ToString("R", CultureInfo.InvariantCulture) : "null"); break;
                case string t: s.Append(Quote(t)); break;
                case List<object> list:
                    s.Append('[');
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (i > 0) s.Append(", ");
                        WriteValue(s, list[i]);
                    }

                    s.Append(']');
                    break;
                case Dictionary<string, object> o:
                    s.Append('{');
                    bool first = true;
                    foreach (KeyValuePair<string, object> p in o)
                    {
                        s.Append(first ? string.Empty : ", ").Append(Quote(p.Key)).Append(": ");
                        WriteValue(s, p.Value);
                        first = false;
                    }

                    s.Append('}');
                    break;
            }
        }

        /// <summary>A number to seven decimals: a centimetre, in degrees.</summary>
        static string Degrees(double v)
        {
            double r = Math.Round(v, 7);
            if (r == 0) r = 0; // no "-0"
            return r.ToString("0.#######", CultureInfo.InvariantCulture);
        }
    }
}
