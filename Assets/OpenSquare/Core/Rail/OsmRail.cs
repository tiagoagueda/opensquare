using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// Reads an OpenStreetMap railway way's tags into a railway preset, so a
    /// map made from a real place can lay its lines with their real kind,
    /// gauge and power: <c>railway</c>, <c>usage</c>, <c>highspeed</c>,
    /// <c>railway:traffic_mode</c>, <c>tracks</c>, <c>electrified</c>,
    /// <c>voltage</c>, <c>frequency</c>, <c>gauge</c> (one gauge, or two for
    /// dual gauge, "1435;1668"; #1151), <c>maxspeed</c> and <c>rubber_tires</c>
    /// (#1189: metro track equipped for rubber-tyred trains, as Paris's).
    /// OSM usually draws each track as its own way, so <c>tracks</c> is 1
    /// unless tagged; the importer merges parallel ways.
    /// </summary>
    public static class OsmRail
    {
        /// <summary>
        /// The railway section for a way, or null when the way is not a railway
        /// this game builds as rail (trams are road lanes; disused, abandoned,
        /// funiculars and miniature railways are left out).
        /// </summary>
        public static RailCrossSection Section(IReadOnlyDictionary<string, string> tags, RailRules rules)
        {
            if (!TryKind(tags, out RailKind kind))
            {
                return null;
            }

            int tracks = 1;
            if (tags.TryGetValue("tracks", out string t) && int.TryParse(First(t), NumberStyles.None, CultureInfo.InvariantCulture, out int n))
            {
                tracks = Math.Max(1, Math.Min(4, n));
            }

            Electrification e = Electrification.None;
            if (tags.TryGetValue("electrified", out string el))
            {
                e = First(el) switch
                {
                    "contact_line" or "yes" => Electrification.Overhead,
                    "rail" or "4th_rail" => Electrification.ThirdRail,
                    _ => Electrification.None,
                };
            }

            // Rubber-tyred metro (#1189, OSM's de facto rubber_tires=yes): its guide bars carry the
            // current, so it is third-rail track whatever electrified says (often left out on it).
            bool rubber = kind == RailKind.Metro && tags.TryGetValue("rubber_tires", out string rt) && First(rt) == "yes";
            if (rubber) e = Electrification.ThirdRail;

            PowerSystem power = default;
            if (e != Electrification.None)
            {
                power = rules.PowerOf(kind, e);
                if (tags.TryGetValue("voltage", out string v) && int.TryParse(First(v), NumberStyles.None, CultureInfo.InvariantCulture, out int volts) && volts > 0 && volts <= 50_000)
                {
                    int centiHz = volts >= 10_000 ? (volts == 15_000 ? 1670 : 5000) : 0;
                    if (tags.TryGetValue("frequency", out string f) &&
                        double.TryParse(First(f), NumberStyles.Float, CultureInfo.InvariantCulture, out double hz) && hz >= 0 && hz <= 100)
                    {
                        centiHz = (int)Math.Round(hz * 100);
                    }

                    power = new PowerSystem(volts, centiHz);
                }
            }

            (int gauge, int second) = TaggedGauges(tags);
            (gauge, second) = Gauges(kind, gauge, second, rules);

            RailCrossSection section = RailPresets.Compose(kind, tracks, e, rules, gauge, second, power, rubberTyred: rubber);
            if (tags.TryGetValue("maxspeed", out string ms) && TryMaxSpeed(ms, out float speed))
            {
                section.SpeedLimit = e == Electrification.ThirdRail ? Math.Min(speed, rules.ThirdRailMaxSpeed) : speed;
            }

            return section;
        }

        /// <summary>The gauge and second gauge a way's <c>gauge</c> tag gives, millimetres (600 to 1700); <see cref="TrackGauges.Unset"/> and 0 for none.</summary>
        static (int gauge, int second) TaggedGauges(IReadOnlyDictionary<string, string> tags)
        {
            if (!tags.TryGetValue("gauge", out string g) || g == null) return (TrackGauges.Unset, 0);
            string[] parts = g.Split(';');
            if (!TryGauge(parts[0], out int first)) return (TrackGauges.Unset, 0);
            return parts.Length > 1 && TryGauge(parts[1], out int second) && second != first ? (first, second) : (first, 0);
        }

        static bool TryGauge(string text, out int mm) =>
            int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out mm) && mm >= 600 && mm <= 1700;

        /// <summary>
        /// The gauge of the tram track a way's own <c>gauge</c> tag gives (issue #1275), as the rules lay it
        /// (<see cref="RailRules.ImportGauge"/>); the first where it gives two, as track in a street has one.
        /// <see cref="TrackGauges.Unset"/> where the way gives none.
        /// </summary>
        public static int TaggedTramGauge(IReadOnlyDictionary<string, string> tags, RailRules rules) =>
            Gauges(RailKind.LightRail, TaggedGauges(tags).gauge, 0, rules).gauge;

        /// <summary>
        /// The gauges a way is laid to from its <c>gauge</c> tag (#1151), as the rules name them so its
        /// preset is found: a gauge the rules do not name as a gauge of its family they do (Madrid's
        /// 1445 mm metro as standard gauge, <see cref="RailRules.ImportGauge"/>); a dual pair in the
        /// rules' order ("1435;1668" as iberian+standard). None given (<see cref="TrackGauges.Unset"/>) keeps the kind's own.
        /// </summary>
        public static (int gauge, int second) Gauges(RailKind kind, int gauge, int second, RailRules rules)
        {
            if (gauge <= 0) return (TrackGauges.Unset, 0);
            gauge = rules.ImportGauge(kind, gauge);
            if (second <= 0) return (gauge, 0);
            second = rules.ImportGauge(kind, second);
            if (second == gauge) return (gauge, 0);
            List<(int first, int second)> pairs = rules.AllDualGauges();
            if (!pairs.Contains((gauge, second)) && pairs.Contains((second, gauge)))
            {
                (gauge, second) = (second, gauge);
            }

            return (gauge, second);
        }

        static bool TryKind(IReadOnlyDictionary<string, string> tags, out RailKind kind)
        {
            kind = RailKind.Heavy;
            if (!tags.TryGetValue("railway", out string railway))
            {
                return false;
            }

            switch (railway)
            {
                case "light_rail":
                    kind = RailKind.LightRail;
                    return true;
                case "subway":
                    kind = RailKind.Metro;
                    return true;
                case "rail":
                case "narrow_gauge":
                    break;
                default:
                    return false;
            }

            bool highSpeed = tags.TryGetValue("highspeed", out string hs) && hs == "yes";
            if (!highSpeed && tags.TryGetValue("maxspeed", out string ms) && TryMaxSpeed(ms, out float speed))
            {
                highSpeed = speed >= 250f / 3.6f - 0.01f;
            }

            if (highSpeed)
            {
                kind = RailKind.HighSpeed;
            }
            else if (tags.TryGetValue("railway:traffic_mode", out string mode) && mode == "passenger" &&
                     !(tags.TryGetValue("usage", out string usage) && usage == "main"))
            {
                kind = RailKind.Commuter;
            }
            else
            {
                kind = RailKind.Heavy;
            }

            return true;
        }

        /// <summary>OSM maxspeed: "120" (km/h), "75 mph", "80 knots" is not rail. Returns metres per second.</summary>
        public static bool TryMaxSpeed(string text, out float speed)
        {
            speed = 0f;
            string s = First(text);
            float factor = 1f / 3.6f;
            if (s.EndsWith("mph", StringComparison.Ordinal))
            {
                factor = 0.44704f;
                s = s.Substring(0, s.Length - 3).Trim();
            }
            else if (s.EndsWith("km/h", StringComparison.Ordinal))
            {
                s = s.Substring(0, s.Length - 4).Trim();
            }

            if (!float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) || value <= 0f || value > 700f)
            {
                return false;
            }

            speed = value * factor;
            return true;
        }

        static string First(string value) => (value ?? string.Empty).Split(';')[0].Trim();
    }
}
