using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Blueprints
{
    /// <summary>What a blueprint's heights are measured from (#1590, docs/design/BLUEPRINTS.md section 3).</summary>
    public enum BlueprintDatum : byte
    {
        /// <summary>Above the ground under each point (the default: the blueprint follows the ground).</summary>
        Ground,

        /// <summary>Above the ground at the blueprint's origin.</summary>
        Origin,

        /// <summary>Above the map's zero, not the tide.</summary>
        Sea,
    }

    /// <summary>What a located blueprint does at the edge of a real map (#1590, section 4.3).</summary>
    public enum BlueprintOffMap : byte
    {
        /// <summary>It is placed only when all of it is on the map (the default).</summary>
        Refuse,

        /// <summary>What is off the map is left out; the rest is placed.</summary>
        Clip,
    }

    public sealed partial class Blueprint
    {
        /// <summary>The name of the units section in a file's <c>requires</c>.</summary>
        public const string UnitsFeature = "units";

        /// <summary>Units a blueprint holds at most.</summary>
        public const int MaxUnits = 256;

        /// <summary>How far from its origin a unit of a package's blueprint may lie, metres. A copy keeps <see cref="MaxReach"/>.</summary>
        public const float MaxPackageReach = 50_000f;

        /// <summary>The lowest and highest height by the sea datum, metres: the map's own range.</summary>
        public const float MinSeaHeight = -500f, MaxSeaHeight = 6050f;

        /// <summary>
        /// A pre-modelled asset that belongs to the blueprint and stays whole (#1587): a bridge span, a façade, a palace
        /// wing. The asset stays an ordinary asset with its own <c>asset.toml</c>; its decks, clearance and lights come
        /// from there. Nobody removes or moves a unit alone.
        /// </summary>
        public struct Unit
        {
            /// <summary>Its name in the file (letters, digits, - and _), or empty.</summary>
            public string Id;

            /// <summary>The asset's full id (<c>core.landmarks-portugal/ponte-vasco-da-gama-ponte-principal</c>).</summary>
            public string Asset;

            /// <summary>Its place, metres east and north of the origin, and its heading, degrees clockwise from north. Not used when <see cref="Geographic"/>.</summary>
            public float X, Z, Yaw;

            /// <summary>Its height by the blueprint's datum, metres.</summary>
            public float Y;

            /// <summary>Whether the file gives its place as latitude and longitude (<c>at</c>) in place of x, z and yaw.</summary>
            public bool Geographic;

            /// <summary>Its place in degrees and its heading from true north, when <see cref="Geographic"/>.</summary>
            public double Latitude, Longitude, HeadingDeg;

            /// <summary>Whether the model carries its own rock or plinth, so the ground under it need not be level.</summary>
            public bool OwnBase;
        }

        /// <summary>What its heights are measured from.</summary>
        public BlueprintDatum Datum = BlueprintDatum.Ground;

        /// <summary>What it does at the edge of a real map.</summary>
        public BlueprintOffMap OffMap = BlueprintOffMap.Refuse;

        public readonly List<Unit> Units = new List<Unit>();

        /// <summary>Whether it holds what only format 3's later sections write: units, ground, a datum or a real-map rule.</summary>
        public bool HasUnitContent => Units.Count > 0 || Ground.Count > 0 || Datum != BlueprintDatum.Ground || OffMap != BlueprintOffMap.Refuse;

        /// <summary>The features a file of this blueprint requires, in the order they are written.</summary>
        public List<string> Requires()
        {
            var features = new List<string>();
            if (Landmark != null) features.Add(LandmarkFeature);
            if (Units.Count > 0) features.Add(UnitsFeature);
            if (Ground.Count > 0) features.Add(GroundFeature);
            return features;
        }

        /// <summary>Whether this game knows a feature a file names in <c>requires</c>.</summary>
        static bool KnowsFeature(string name) => name == LandmarkFeature || name == UnitsFeature || name == GroundFeature;

        /// <summary>
        /// Where a unit stands in the world: its own latitude and longitude, or its x and z turned into them at the
        /// landmark's location (section 3: latitude = lat0 + z / 111,320; longitude = lon0 + x / (111,320 × cos(lat0))).
        /// Null when the blueprint has no location.
        /// </summary>
        public AssetLocation LocationOf(Unit unit)
        {
            if (Landmark?.Latitude == null || Landmark.Longitude == null) return null;
            if (unit.Geographic) return new AssetLocation { Latitude = unit.Latitude, Longitude = unit.Longitude, HeadingDegrees = unit.HeadingDeg };
            double lat0 = Landmark.Latitude.Value, lon0 = Landmark.Longitude.Value;
            double cos = Math.Cos(lat0 * Math.PI / 180.0);
            if (Math.Abs(cos) < 1e-6) return null; // at a pole east has no meaning
            return new AssetLocation
            {
                Latitude = lat0 + unit.Z / AssetLocation.MetresPerDegree,
                Longitude = lon0 + unit.X / (AssetLocation.MetresPerDegree * cos),
                HeadingDegrees = unit.Yaw,
            };
        }

        /// <summary>
        /// Where a unit stands in the blueprint's own frame, metres east and north of the origin and its heading: its x, z
        /// and yaw, or its latitude and longitude turned into them at the landmark's location (the inverse of
        /// <see cref="LocationOf"/>). False for a geographic unit of a blueprint with no location.
        /// </summary>
        public bool LocalOf(Unit unit, out double x, out double z, out double yaw)
        {
            x = unit.X;
            z = unit.Z;
            yaw = unit.Yaw;
            if (!unit.Geographic) return true;
            if (Landmark?.Latitude == null || Landmark.Longitude == null) return false;
            double lat0 = Landmark.Latitude.Value, lon0 = Landmark.Longitude.Value;
            z = (unit.Latitude - lat0) * AssetLocation.MetresPerDegree;
            x = (unit.Longitude - lon0) * AssetLocation.MetresPerDegree * Math.Cos(lat0 * Math.PI / 180.0);
            yaw = unit.HeadingDeg;
            return true;
        }

        // ---------- Writing ----------

        static string DatumName(BlueprintDatum d) => d == BlueprintDatum.Sea ? "sea" : d == BlueprintDatum.Origin ? "origin" : "ground";

        /// <summary>The head fields and the units, before the format 1 sections.</summary>
        void WriteUnits(StringBuilder o)
        {
            if (Datum != BlueprintDatum.Ground) Field(o, "datum", Quote(DatumName(Datum)));
            if (OffMap != BlueprintOffMap.Refuse) Field(o, "real_map", "{\"off_map\": \"clip\"}");
            if (Units.Count == 0) return;
            List(o, "units", Units, u =>
            {
                var s = new StringBuilder("{");
                if (!string.IsNullOrEmpty(u.Id)) s.Append("\"id\": ").Append(Quote(u.Id)).Append(", ");
                s.Append("\"asset\": ").Append(Quote(u.Asset));
                if (u.Geographic)
                {
                    s.Append(", \"at\": {\"latitude\": ").Append(Degrees(u.Latitude)).Append(", \"longitude\": ").Append(Degrees(u.Longitude))
                        .Append(", \"heading_deg\": ").Append(Angle(u.HeadingDeg)).Append('}');
                }
                else
                {
                    s.Append(", \"x\": ").Append(Num(u.X)).Append(", \"z\": ").Append(Num(u.Z)).Append(", \"yaw\": ").Append(Num(u.Yaw));
                }

                if (u.Y != 0f) s.Append(", \"y\": ").Append(Num(u.Y));
                if (u.OwnBase) s.Append(", \"own_base\": true");
                return s.Append('}').ToString();
            });
        }

        /// <summary>A heading to four decimals: under a centimetre at the end of a 10 km piece.</summary>
        static string Angle(double v)
        {
            double r = Math.Round(v, 4);
            if (r == 0) r = 0; // no "-0"
            return r.ToString("0.####", CultureInfo.InvariantCulture);
        }

        // ---------- Reading ----------

        /// <summary>
        /// Reads the datum, the real-map rule and the units. Units come only in a package's file
        /// (<paramref name="fromPackage"/>): pasted text holds none. A unit with <c>at</c> needs the landmark's location.
        /// </summary>
        void ReadUnits(Dictionary<string, object> top, bool fromPackage, HashSet<string> takenIds, List<string> problems)
        {
            string datum = Text(top, "datum");
            if (datum == "sea") Datum = BlueprintDatum.Sea;
            else if (datum == "origin") Datum = BlueprintDatum.Origin;
            else if (datum.Length > 0 && datum != "ground") problems.Add($"datum '{datum}' is not ground, origin or sea; heights are above the ground");

            if (JsonLite.Obj(top, "real_map") is Dictionary<string, object> map)
            {
                string off = Text(map, "off_map");
                if (off == "clip") OffMap = BlueprintOffMap.Clip;
                else if (off.Length > 0 && off != "refuse") problems.Add($"real_map: off_map '{off}' is neither 'refuse' nor 'clip'; it is placed only when all of it is on the map");
            }

            if (!top.ContainsKey("units")) return;
            if (!fromPackage)
            {
                problems.Add("units are left out: they come only in a package's blueprint, not in pasted text");
                return;
            }

            bool located = Landmark?.Latitude != null && Landmark.Longitude != null;
            Dictionary<string, int> ids = Ids(top, "units", MaxUnits, takenIds, problems);
            ReadList(top, "units", MaxUnits, problems, (o, n) =>
            {
                string asset = Text(o, "asset");
                if (asset.Length == 0) return "it names no asset";
                if (asset.IndexOf('/') <= 0) return $"its asset '{asset}' is not a full id (package/asset)";
                var unit = new Unit { Id = OwnId(o, n, ids), Asset = asset, OwnBase = o.TryGetValue("own_base", out object ob) && ob is bool own && own };
                if (JsonLite.Obj(o, "at") is Dictionary<string, object> at)
                {
                    if (!located) return "it has a latitude and longitude, but the blueprint's landmark has no location";
                    double? lat = JsonLite.Num(at, "latitude"), lon = JsonLite.Num(at, "longitude"), heading = JsonLite.Num(at, "heading_deg");
                    if (!(lat is double la && lon is double lo && Finite(la) && Finite(lo) && Math.Abs(la) <= 90 && Math.Abs(lo) <= 180)) return "its latitude and longitude are not degrees";
                    double h = heading ?? 0;
                    if (!Finite(h)) return "its heading is not a number";
                    h %= 360;
                    if (h < 0) h += 360;
                    unit.Geographic = true;
                    unit.Latitude = la;
                    unit.Longitude = lo;
                    unit.HeadingDeg = h;
                    // Within reach of the landmark, as a unit given in metres is.
                    double north = (la - Landmark.Latitude.Value) * AssetLocation.MetresPerDegree;
                    double east = (lo - Landmark.Longitude.Value) * AssetLocation.MetresPerDegree * Math.Cos(Landmark.Latitude.Value * Math.PI / 180.0);
                    if (Math.Abs(north) > MaxPackageReach || Math.Abs(east) > MaxPackageReach) return $"it is more than {MaxPackageReach / 1000f:0} km from the landmark's location";
                }
                else
                {
                    double? px = JsonLite.Num(o, "x"), pz = JsonLite.Num(o, "z"), py = JsonLite.Num(o, "yaw");
                    if (px == null || pz == null || !Finite(px.Value) || !Finite(pz.Value)) return "it has no place: neither x and z nor at";
                    if (Math.Abs(px.Value) > MaxPackageReach || Math.Abs(pz.Value) > MaxPackageReach) return $"it is more than {MaxPackageReach / 1000f:0} km from the origin";
                    double h = py ?? 0;
                    if (!Finite(h)) return "its heading is not a number";
                    h %= 360;
                    if (h < 0) h += 360;
                    unit.X = (float)px.Value;
                    unit.Z = (float)pz.Value;
                    unit.Yaw = h >= 360 ? 0f : (float)h;
                }

                double y = JsonLite.Num(o, "y") ?? 0;
                bool sea = Datum == BlueprintDatum.Sea;
                if (!Finite(y) || (sea ? y < MinSeaHeight || y > MaxSeaHeight : Math.Abs(y) > MaxHeight)) return "its height is not within reach";
                unit.Y = (float)y;
                Units.Add(unit);
                return null;
            });
        }
    }
}
