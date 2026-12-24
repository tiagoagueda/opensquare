using System;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Blueprints
{
    /// <summary>How a ground patch says what the ground is to be (#1656, docs/design/BLUEPRINTS.md section 7.2).</summary>
    public enum GroundMode : byte
    {
        /// <summary>A flat pad at the height of the ground round its outline: no heights in the file, any map.</summary>
        Level,

        /// <summary>The heights the ground must have.</summary>
        Shape,

        /// <summary>Heights added to the ground that is there.</summary>
        Offset,
    }

    /// <summary>One patch of ground a blueprint levels or shapes before its pieces stand (#1656).</summary>
    public sealed class GroundPatch
    {
        /// <summary>Its name in the file (letters, digits, - and _), or empty.</summary>
        public string Id = string.Empty;

        public GroundMode Mode;

        /// <summary>The corners of the ground it touches, metres east and north of the blueprint's origin: x, z, x, z, …</summary>
        public double[] Outline = Array.Empty<double>();

        /// <summary>The band inside the outline, metres, over which the patch fades into the ground around it.</summary>
        public double Blend;

        /// <summary>What a <see cref="GroundMode.Shape"/> patch's heights are measured from: the sea or the ground at the origin.</summary>
        public BlueprintDatum Datum = BlueprintDatum.Sea;

        /// <summary>Its grid's south-west corner, metres from the origin, and the grid's turn about it, degrees clockwise.</summary>
        public double X, Z, Yaw;

        /// <summary>Metres between two heights of the grid.</summary>
        public double Spacing;

        /// <summary>The grid's size: columns run west to east, rows south to north.</summary>
        public int Columns, Rows;

        /// <summary>The file beside the blueprint that holds the heights; empty when they are in the JSON.</summary>
        public string File = string.Empty;

        /// <summary>The heights, row by row, metres; NaN leaves the ground alone. Null for a pad, and until the side file is read.</summary>
        public float[] Heights;

        /// <summary>Whether a shape keeps its heights as they are, not moved up or down to meet the ground round its outline.</summary>
        public bool Absolute;

        /// <summary>Whether it may move ground that lies under water.</summary>
        public bool Reclaim;

        /// <summary>One height for the whole patch (<c>height_m</c>), in place of a grid of them; null for none.</summary>
        public double? Flat;

        public bool HasGrid => Mode != GroundMode.Level && Flat == null;

        /// <summary>
        /// Heights from the bytes of a file: 32-bit floats, little-endian. Null, with the reason, when the size is not
        /// exactly <paramref name="count"/> heights or one is further from zero than <paramref name="limit"/>.
        /// </summary>
        public static float[] Decode(byte[] bytes, int count, double limit, out string why)
        {
            why = null;
            if (bytes == null || bytes.Length != (long)count * 4)
            {
                why = $"its heights are {bytes?.Length ?? 0} bytes, not {(long)count * 4}";
                return null;
            }

            var heights = new float[count];
            for (int i = 0; i < count; i++)
            {
                int bits = bytes[i * 4] | bytes[i * 4 + 1] << 8 | bytes[i * 4 + 2] << 16 | bytes[i * 4 + 3] << 24;
                float h = BitConverter.Int32BitsToSingle(bits);
                if (!float.IsNaN(h) && !(Math.Abs(h) <= limit))
                {
                    why = $"height {i + 1} is not within reach";
                    return null;
                }

                heights[i] = h;
            }

            return heights;
        }

        /// <summary>The bytes of heights, as <see cref="Decode"/> reads them.</summary>
        public static byte[] Encode(float[] heights)
        {
            var bytes = new byte[heights.Length * 4];
            for (int i = 0; i < heights.Length; i++)
            {
                int bits = BitConverter.SingleToInt32Bits(heights[i]);
                bytes[i * 4] = (byte)bits;
                bytes[i * 4 + 1] = (byte)(bits >> 8);
                bytes[i * 4 + 2] = (byte)(bits >> 16);
                bytes[i * 4 + 3] = (byte)(bits >> 24);
            }

            return bytes;
        }
    }

    public sealed partial class Blueprint
    {
        /// <summary>The name of the ground section in a file's <c>requires</c>.</summary>
        public const string GroundFeature = "ground";

        /// <summary>The ending of a file that holds a patch's heights.</summary>
        public const string GroundExtension = ".ground.bin";

        /// <summary>Ground patches a blueprint holds at most.</summary>
        public const int MaxGroundPatches = 64;

        /// <summary>Corners an outline has at most.</summary>
        public const int MaxOutlinePoints = 512;

        /// <summary>Heights written in the JSON itself, all patches together, at most.</summary>
        public const int MaxInlineSamples = 4096;

        /// <summary>Heights one patch holds at most, and all patches of a blueprint together.</summary>
        public const int MaxPatchSamples = 4_194_304, MaxGroundSamples = 16_777_216;

        /// <summary>The widest a patch may be, metres.</summary>
        public const double MaxPatchSize = 4000;

        /// <summary>The widest band over which a patch fades into the ground, metres.</summary>
        public const double MaxBlend = 500;

        /// <summary>The band of a patch that names none, metres.</summary>
        public const double DefaultBlend = 6;

        /// <summary>The ground it levels or shapes before its pieces stand, in the order it is done.</summary>
        public readonly List<GroundPatch> Ground = new List<GroundPatch>();

        void WriteGround(StringBuilder o)
        {
            if (Ground.Count == 0) return;
            List(o, "ground", Ground, g =>
            {
                var s = new StringBuilder("{");
                if (g.Id.Length > 0) s.Append("\"id\": ").Append(Quote(g.Id)).Append(", ");
                s.Append("\"mode\": ").Append(Quote(g.Mode == GroundMode.Level ? "level" : g.Mode == GroundMode.Shape ? "shape" : "offset"));
                if (g.Mode == GroundMode.Shape) s.Append(", \"datum\": ").Append(Quote(DatumName(g.Datum)));
                if (g.Flat is double flat) s.Append(", \"height_m\": ").Append(Num((float)flat));
                if (g.HasGrid)
                {
                    if (g.File.Length > 0) s.Append(", \"file\": ").Append(Quote(g.File));
                    s.Append(", \"x\": ").Append(Num((float)g.X)).Append(", \"z\": ").Append(Num((float)g.Z)).Append(", \"yaw\": ").Append(Num((float)g.Yaw))
                        .Append(", \"spacing_m\": ").Append(Num((float)g.Spacing)).Append(", \"columns\": ").Append(g.Columns).Append(", \"rows\": ").Append(g.Rows);
                }

                s.Append(", \"outline\": [");
                for (int i = 0; i + 1 < g.Outline.Length; i += 2)
                {
                    s.Append(i == 0 ? "[" : ", [").Append(Num((float)g.Outline[i])).Append(", ").Append(Num((float)g.Outline[i + 1])).Append(']');
                }

                s.Append("], \"blend_m\": ").Append(Num((float)g.Blend));
                if (g.Absolute) s.Append(", \"absolute\": true");
                if (g.Reclaim) s.Append(", \"reclaim\": true");
                if (g.HasGrid && g.File.Length == 0 && g.Heights != null) s.Append(", \"heights\": ").Append(Quote(Convert.ToBase64String(GroundPatch.Encode(g.Heights))));
                return s.Append('}').ToString();
            });
        }

        /// <summary>
        /// Reads the ground patches. They come only in a package's file for now: a copy does not carry ground yet, and
        /// a patch that would not be put down must not be passed over in silence.
        /// </summary>
        void ReadGround(Dictionary<string, object> top, bool fromPackage, HashSet<string> takenIds, List<string> problems)
        {
            if (!top.ContainsKey("ground")) return;
            if (!fromPackage)
            {
                problems.Add("ground is left out: it comes only in a package's blueprint, not in pasted text");
                return;
            }

            Dictionary<string, int> ids = Ids(top, "ground", MaxGroundPatches, takenIds, problems);
            int inline = 0;
            long all = 0;
            ReadList(top, "ground", MaxGroundPatches, problems, (o, n) =>
            {
                string mode = Text(o, "mode");
                var g = new GroundPatch { Id = OwnId(o, n, ids), Absolute = True(o, "absolute"), Reclaim = True(o, "reclaim") };
                switch (mode)
                {
                    case "level": g.Mode = GroundMode.Level; break;
                    case "shape": g.Mode = GroundMode.Shape; break;
                    case "offset": g.Mode = GroundMode.Offset; break;
                    default: return $"its mode '{mode}' is not level, shape or offset";
                }

                double blend = JsonLite.Num(o, "blend_m") ?? DefaultBlend;
                if (!Finite(blend) || blend < 0 || blend > MaxBlend) return $"its blend_m is not between 0 and {MaxBlend:0}";
                g.Blend = blend;

                if (g.Mode == GroundMode.Level)
                {
                    if (blend < 1) return "a level patch needs a blend_m of 1 or more";
                    foreach (string key in new[] { "datum", "file", "heights", "height_m", "absolute" })
                    {
                        if (o.ContainsKey(key)) return $"a level patch takes its height from the ground around it and has no {key}";
                    }
                }
                else
                {
                    string why = ReadGrid(o, g);
                    if (why != null) return why;
                }

                string bad = ReadOutline(o, g);
                if (bad != null) return bad;

                if (g.HasGrid)
                {
                    int count = g.Columns * g.Rows;
                    if (all + count > MaxGroundSamples) return $"the patches hold more than {MaxGroundSamples} heights";
                    if (g.File.Length == 0)
                    {
                        if (inline + count > MaxInlineSamples) return $"more than {MaxInlineSamples} heights in the file itself; put them in a file beside it";
                        byte[] bytes;
                        try
                        {
                            bytes = Convert.FromBase64String(JsonLite.Str(o, "heights") ?? string.Empty);
                        }
                        catch (FormatException)
                        {
                            return "its heights are not base64";
                        }

                        g.Heights = GroundPatch.Decode(bytes, count, HeightLimit(g), out string wrong);
                        if (g.Heights == null) return wrong;
                        inline += count;
                    }

                    all += count;
                }

                Ground.Add(g);
                return null;
            });
        }

        /// <summary>The largest height, either way, a patch's grid may hold.</summary>
        public static double HeightLimit(GroundPatch g) => g.Mode == GroundMode.Shape && g.Datum == BlueprintDatum.Sea ? MaxSeaHeight : MaxHeight;

        static bool True(Dictionary<string, object> o, string key) => o.TryGetValue(key, out object v) && v is bool b && b;

        string ReadGrid(Dictionary<string, object> o, GroundPatch g)
        {
            string datum = Text(o, "datum");
            if (g.Mode == GroundMode.Shape)
            {
                if (datum == "sea") g.Datum = BlueprintDatum.Sea;
                else if (datum == "origin") g.Datum = BlueprintDatum.Origin;
                else if (datum.Length == 0 && Datum != BlueprintDatum.Ground) g.Datum = Datum; // the blueprint's
                else return "a shape's datum is sea or origin";
            }
            else
            {
                if (datum.Length > 0) return "an offset is added to the ground and has no datum";
                if (g.Absolute) return "an offset is added to the ground and cannot be absolute";
            }

            if (o.ContainsKey("height_m"))
            {
                if (o.ContainsKey("file") || o.ContainsKey("heights")) return "it needs one of a file, heights or height_m";
                double? flat = JsonLite.Num(o, "height_m");
                if (!(flat is double h && Finite(h) && Math.Abs(h) <= HeightLimit(g))) return $"its height_m is not a height within {HeightLimit(g):0} m";
                g.Flat = h;
                return null;
            }

            double? x = JsonLite.Num(o, "x"), z = JsonLite.Num(o, "z"), spacing = JsonLite.Num(o, "spacing_m"), columns = JsonLite.Num(o, "columns"), rows = JsonLite.Num(o, "rows");
            double yaw = JsonLite.Num(o, "yaw") ?? 0;
            if (x == null || z == null || !Finite(x.Value) || !Finite(z.Value) || !Finite(yaw) || Math.Abs(x.Value) > MaxPackageReach || Math.Abs(z.Value) > MaxPackageReach) return "its place is not within reach";
            if (!(spacing is double s && (s == 0.5 || s == 1 || s == 2 || s == 4))) return "its spacing_m is not 0.5, 1, 2 or 4";
            if (!(columns is double c && rows is double r && c >= 2 && r >= 2 && c == Math.Floor(c) && r == Math.Floor(r) && c * r <= MaxPatchSamples)) return $"its columns and rows are not whole numbers from 2, {MaxPatchSamples} heights at most";
            g.X = x.Value;
            g.Z = z.Value;
            g.Yaw = yaw % 360;
            g.Spacing = s;
            g.Columns = (int)c;
            g.Rows = (int)r;
            g.File = Text(o, "file");
            bool inline = o.ContainsKey("heights");
            if (g.File.Length > 0 == inline) return "it needs either a file or heights";
            if (g.File.Length > 0 && !(SafeFileName(g.File) && g.File.EndsWith(GroundExtension, StringComparison.Ordinal))) return $"'{g.File}' is not the name of a {GroundExtension} file beside the blueprint";
            return null;
        }

        static string ReadOutline(Dictionary<string, object> o, GroundPatch g)
        {
            if (!(JsonLite.Arr(o, "outline") is List<object> list))
            {
                if (!g.HasGrid) return "it has no outline";
                // A grid without one is taken whole.
                double w = (g.Columns - 1) * g.Spacing, l = (g.Rows - 1) * g.Spacing;
                (double sin, double cos) = SinCos(g.Yaw);
                var corners = new double[8];
                double[] along = { 0, w, w, 0 }, up = { 0, 0, l, l };
                for (int i = 0; i < 4; i++)
                {
                    corners[2 * i] = g.X + along[i] * cos + up[i] * sin;
                    corners[2 * i + 1] = g.Z - along[i] * sin + up[i] * cos;
                }

                g.Outline = corners;
                return Fits(corners);
            }

            if (list.Count < 3 || list.Count > MaxOutlinePoints) return $"its outline does not have 3 to {MaxOutlinePoints} corners";
            var points = new double[list.Count * 2];
            for (int i = 0; i < list.Count; i++)
            {
                if (!(list[i] is List<object> p && p.Count == 2 && p[0] is double x && p[1] is double z && Finite(x) && Finite(z)
                      && Math.Abs(x) <= MaxPackageReach && Math.Abs(z) <= MaxPackageReach)) return "a corner of its outline is not two numbers within reach";
                points[2 * i] = x;
                points[2 * i + 1] = z;
            }

            g.Outline = points;
            return Fits(points);
        }

        static string Fits(double[] outline)
        {
            double minX = double.MaxValue, minZ = double.MaxValue, maxX = double.MinValue, maxZ = double.MinValue, twice = 0;
            double ox = outline[0], oz = outline[1]; // near the outline, so the area is exact far from the origin
            for (int i = 0, j = outline.Length - 2; i < outline.Length; j = i, i += 2)
            {
                minX = Math.Min(minX, outline[i]);
                maxX = Math.Max(maxX, outline[i]);
                minZ = Math.Min(minZ, outline[i + 1]);
                maxZ = Math.Max(maxZ, outline[i + 1]);
                twice += (outline[j] - ox) * (outline[i + 1] - oz) - (outline[i] - ox) * (outline[j + 1] - oz);
            }

            if (maxX - minX > MaxPatchSize || maxZ - minZ > MaxPatchSize) return $"it is wider than {MaxPatchSize:0} m";
            return Math.Abs(twice) < 2 ? "its outline holds no ground" : null;
        }

        /// <summary>The sine and cosine of a turn in degrees.</summary>
        internal static (double Sin, double Cos) SinCos(double degrees) => (Math.Sin(degrees * Math.PI / 180.0), Math.Cos(degrees * Math.PI / 180.0));

        /// <summary>
        /// The patch's frame on a real map centred on (<paramref name="centreLatitude"/>, <paramref name="centreLongitude"/>):
        /// the units' projection (<see cref="LocationOf"/>) at the patch's middle, so the ground lies where the units do.
        /// Null when the blueprint has no location.
        /// </summary>
        public GroundFrame? FrameOnMap(GroundPatch patch, double centreLatitude, double centreLongitude)
        {
            double cx = 0, cz = 0;
            int n = patch.Outline.Length / 2;
            for (int i = 0; i < n; i++)
            {
                cx += patch.Outline[2 * i] / n;
                cz += patch.Outline[2 * i + 1] / n;
            }

            (double X, double Z)? At(double x, double z) => LocationOf(new Unit { X = (float)x, Z = (float)z })?.ToMap(centreLatitude, centreLongitude);
            const double Arm = 100;
            // Whole metres: a unit's place is a float.
            cx = Math.Round(cx);
            cz = Math.Round(cz);
            if (!(At(cx, cz) is (double ox, double oz) && At(cx + Arm, cz) is (double ex, double ez) && At(cx, cz + Arm) is (double nx, double nz))) return null;
            double xx = (ex - ox) / Arm, xz = (ez - oz) / Arm, zx = (nx - ox) / Arm, zz = (nz - oz) / Arm;
            return new GroundFrame(ox - cx * xx - cz * zx, oz - cx * xz - cz * zz, xx, xz, zx, zz);
        }

        /// <summary>Whether it stands only at its real place (decision 49 of #1590): it is a landmark with shaped ground.</summary>
        public bool TiedToItsPlace => IsLocated && Ground.Exists(g => g.Mode == GroundMode.Shape);

        /// <summary>The frame of a blueprint in one piece put down by hand: its unit at a point of the map, turned to <paramref name="yaw"/>.</summary>
        public GroundFrame FrameOfUnit(Unit unit, double x, double z, double yaw)
        {
            if (!LocalOf(unit, out double ux, out double uz, out double uyaw)) ux = uz = 0;
            GroundFrame turned = GroundFrame.At(0, 0, yaw - uyaw);
            (double dx, double dz) = turned.ToMap(ux, uz);
            return GroundFrame.At(x - dx, z - dz, yaw - uyaw);
        }

        /// <summary>
        /// Where the units' footprints and the ground disagree (section 11): a unit that stands partly on the flat of a
        /// level pad and partly off it. A unit with its own base or with decks, or one wholly off every pad, is left
        /// alone. Empty when all is well.
        /// </summary>
        public List<string> GroundProblems(AssetCatalog assets)
        {
            var problems = new List<string>();
            foreach (GroundPatch g in Ground)
            {
                if (g.Mode != GroundMode.Level) continue;
                foreach (Unit u in Units)
                {
                    AssetDefinition d = assets?.Find(u.Asset)?.Definition;
                    if (d == null || u.OwnBase || d.Decks.Count > 0 || !LocalOf(u, out double x, out double z, out double yaw)) continue;
                    (double sin, double cos) = SinCos(yaw);
                    int on = 0, off = 0;
                    double worst = double.MaxValue;
                    for (int i = -2; i <= 2; i++)
                    {
                        for (int j = -2; j <= 2; j++)
                        {
                            double a = i * d.WidthMetres / 4, b = j * d.DepthMetres / 4;
                            double inside = GroundField.Inside(g.Outline, x + a * cos + b * sin, z - a * sin + b * cos);
                            worst = Math.Min(worst, inside);
                            if (inside >= g.Blend - 0.01) on++;
                            else off++;
                        }
                    }

                    string name = string.IsNullOrEmpty(u.Id) ? u.Asset : u.Id;
                    if (on > 0 && off > 0) problems.Add(FormattableString.Invariant($"{name} stands {g.Blend - worst:0.0} m past the flat of the pad '{g.Id}'"));
                }
            }

            return problems;
        }
    }
}
