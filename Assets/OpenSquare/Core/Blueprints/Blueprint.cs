using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Core.Assets;

namespace OpenSquare.Core.Blueprints
{
    /// <summary>
    /// A saved blueprint (issue #688; docs/MODDING.md, "Blueprint files"): what a copy
    /// holds, written as a JSON file that a package lists under <c>blueprints</c>, so the
    /// player's own package shares it by git and any package can ship one (#708), and a
    /// repository can show it with its picture (#809). Positions are metres east (x) and
    /// north (z) of the copy's middle; heights are above the ground under each point, so a
    /// blueprint follows the ground where it is put down. Headings are degrees clockwise
    /// from north. A road keeps its cross-section as preset text (<c>RoadPresetFile</c>,
    /// laid out for right-hand traffic) and the id of the preset it came from.
    ///
    /// Unity-free and strict: <see cref="Parse"/> reads a file someone else wrote with
    /// limits on its size and on every count, number and string, skips a piece it cannot
    /// read (saying why) and refuses a file of a newer format. Unknown keys are ignored,
    /// so later formats may add to it. Tested in .NET (<c>BlueprintFileTests</c>).
    ///
    /// Format 3 (#1590) adds station presets (#1381, <c>BlueprintStations.cs</c>: transport facilities, stations,
    /// platforms, station parts and pre-modelled units, and how the preset meets track), the <c>landmark</c> block
    /// (<c>BlueprintLandmark.cs</c>), a landmark's <c>units</c> with the datum of its heights (#1587,
    /// <c>BlueprintUnits.cs</c>), the <c>ground</c> it levels or shapes (#1656, <c>BlueprintGround.cs</c>), and <c>requires</c>: features a file cannot do without, so a game that lacks one
    /// refuses the file instead of leaving its content out unsaid. Formats 1 and 2 (the station content before the
    /// landmark block, never released) still load; a blueprint with neither is written as format 1, so older games read it.
    /// </summary>
    public sealed partial class Blueprint
    {
        /// <summary>The newest format this game reads (and writes, for a blueprint that holds a station or is a landmark: <see cref="Format"/>).</summary>
        public const int CurrentFormat = 3;

        /// <summary>The format the file of this blueprint is written in: 3 when it holds station content (#1381), a landmark block, former ids, units, a datum or a real-map rule (#1590), else 1.</summary>
        public int Format => HasStation || Landmark != null || FormerIds.Count > 0 || HasUnitContent ? 3 : 1;

        /// <summary>The largest file read, characters.</summary>
        public const int MaxChars = 4 * 1024 * 1024;

        /// <summary>Props, trees and placed buildings a blueprint holds at most (as a copy).</summary>
        public const int MaxProps = PlacedGroup.MaxItems;

        /// <summary>Roads, utility lines, utility facilities and service buildings a blueprint holds at most, together (as a copy).</summary>
        public const int MaxPieces = PlacedGroup.MaxPieces;

        /// <summary>How far from its middle anything may lie, metres.</summary>
        public const float MaxReach = 2000f;

        /// <summary>How far above or below the ground anything may lie, metres.</summary>
        public const float MaxHeight = 1000f;

        /// <summary>The longest name, description, id or type, characters.</summary>
        public const int MaxText = 400;

        /// <summary>The longest road cross-section text, characters.</summary>
        public const int MaxSectionChars = 32 * 1024;

        /// <summary>The longest picture file, bytes.</summary>
        public const int MaxPictureBytes = 2 * 1024 * 1024;

        /// <summary>The file's extension.</summary>
        public const string Extension = ".json";

        public struct Prop
        {
            /// <summary>The asset's full id (<c>core.europe-city/hedge</c>).</summary>
            public string AssetId;
            public float X, Z, Yaw;

            /// <summary>Its size against its model's (a painted tree's); 1 for the model's own.</summary>
            public float Size;
        }

        public sealed class Road
        {
            /// <summary>Twelve numbers: x, height above the ground, z of each control point A, B, C, D.</summary>
            public float[] Points = new float[12];

            /// <summary>How it meets the ground: the name of a <c>RoadVerticalMode</c> (<c>FollowTerrain</c>).</summary>
            public string Vertical = string.Empty;

            /// <summary>The id of the preset it was drawn with, or empty.</summary>
            public string Preset = string.Empty;

            /// <summary>Its cross-section as preset text (one road of a <c>RoadPresetFile</c>), or empty for the preset as it is.</summary>
            public string Section = string.Empty;
        }

        public struct Line
        {
            public string Type;

            /// <summary>Its two ends: x, height above the ground, z.</summary>
            public float Ax, Ay, Az, Bx, By, Bz;
        }

        public struct Facility
        {
            public string Type;

            /// <summary>Its place, its height above the ground (y) and its heading.</summary>
            public float X, Y, Z, Yaw;
        }

        public struct Service
        {
            /// <summary>The asset the building shows (its full id), or its service type.</summary>
            public string Id;
            public float X, Z, Yaw;
        }

        public string Name = string.Empty;
        public string Author = string.Empty;
        public string Description = string.Empty;

        /// <summary>The day it was saved, yyyy-mm-dd, real time; empty when not known.</summary>
        public string Created = string.Empty;

        /// <summary>Its picture's file, beside this one in the package (<c>corner-cafe.png</c>), or empty for none.</summary>
        public string Picture = string.Empty;

        /// <summary>Whether it gets a tile of its own in the menu; not when it is only a part of others, or stands behind the tile of the landmark it holds (#1656).</summary>
        public bool Offered = true;

        /// <summary>The side road traffic kept to where it was made: "right" or "left". Roads are laid out for the city they are put down in.</summary>
        public string Traffic = "right";

        /// <summary>Its size east to west and north to south, metres, as it was saved.</summary>
        public float Width, Depth;

        /// <summary>The packages its pieces come from, with the version each was made with, so a repository can offer them (#809).</summary>
        public readonly SortedDictionary<string, string> Packages = new SortedDictionary<string, string>(StringComparer.Ordinal);

        public readonly List<Prop> Props = new List<Prop>();
        public readonly List<Road> Roads = new List<Road>();
        public readonly List<Line> Lines = new List<Line>();
        public readonly List<Facility> Facilities = new List<Facility>();
        public readonly List<Service> Services = new List<Service>();

        /// <summary>Roads, lines, facilities and service buildings held.</summary>
        public int PieceCount => Roads.Count + Lines.Count + Facilities.Count + Services.Count;

        /// <summary>Whether it holds nothing at all (no station content, #1381, and no units, #1587, either).</summary>
        public bool IsEmpty => Props.Count == 0 && PieceCount == 0 && !HasStationPieces && Units.Count == 0;

        // ---------- From and to a copy ----------

        /// <summary>
        /// The blueprint of a copy as it is held (turned and mirrored as it is now).
        /// <paramref name="section"/> gives a road's preset id and cross-section text from the
        /// object the copy holds; <paramref name="vertical"/> the name of its vertical mode.
        /// </summary>
        public static Blueprint Of(PlacedGroup group, string name, Func<object, (string preset, string text)> section, Func<int, string> vertical)
        {
            if (group == null) throw new ArgumentNullException(nameof(group));
            var b = new Blueprint { Name = Trim(name) };
            float minX = 0f, maxX = 0f, minZ = 0f, maxZ = 0f;
            bool any = false;
            void Grow(float x, float z)
            {
                if (!any)
                {
                    minX = maxX = x;
                    minZ = maxZ = z;
                    any = true;
                    return;
                }

                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minZ = Math.Min(minZ, z);
                maxZ = Math.Max(maxZ, z);
            }

            foreach (PlacedGroup.Item it in group.Items)
            {
                b.Props.Add(new Prop { AssetId = it.AssetId, X = it.Dx, Z = it.Dz, Yaw = it.Yaw, Size = it.Size });
                Grow(it.Dx, it.Dz);
            }

            foreach (PlacedGroup.Road r in group.Roads)
            {
                (string preset, string text) = section != null ? section(r.Section) : (string.Empty, string.Empty);
                b.Roads.Add(new Road
                {
                    Points = (float[])r.Points.Clone(),
                    Vertical = vertical != null ? vertical(r.Vertical) ?? string.Empty : r.Vertical.ToString(CultureInfo.InvariantCulture),
                    Preset = preset ?? string.Empty,
                    Section = text ?? string.Empty,
                });
                Grow(r.Points[0], r.Points[2]);
                Grow(r.Points[9], r.Points[11]);
            }

            foreach (PlacedGroup.Wire w in group.Wires)
            {
                b.Lines.Add(new Line { Type = w.Type, Ax = w.Ax, Ay = w.Ay, Az = w.Az, Bx = w.Bx, By = w.By, Bz = w.Bz });
                Grow(w.Ax, w.Az);
                Grow(w.Bx, w.Bz);
            }

            foreach (PlacedGroup.Facility f in group.Facilities)
            {
                b.Facilities.Add(new Facility { Type = f.Type, X = f.Dx, Y = f.Dy, Z = f.Dz, Yaw = f.Yaw });
                Grow(f.Dx, f.Dz);
            }

            foreach (PlacedGroup.Service s in group.Services)
            {
                b.Services.Add(new Service { Id = s.Id, X = s.Dx, Z = s.Dz, Yaw = s.Yaw });
                Grow(s.Dx, s.Dz);
            }

            b.Width = any ? maxX - minX : 0f;
            b.Depth = any ? maxZ - minZ : 0f;
            foreach (string package in b.PackagesUsed()) b.Packages[package] = string.Empty;
            return b;
        }

        /// <summary>
        /// The copy to put down: its pieces, about the blueprint's middle. <paramref name="section"/>
        /// makes the cross-section object a road is built with from its preset id and text (null when
        /// neither gives a road this game builds: that road is left out, said in <paramref name="problems"/>);
        /// <paramref name="vertical"/> the vertical mode from its name (-1 for an unknown one: the
        /// road follows the ground).
        /// </summary>
        public PlacedGroup ToGroup(Func<string, string, object> section, Func<string, int> vertical, List<string> problems)
        {
            var props = new List<(string assetId, float x, float z, float yaw, float size)>(Props.Count);
            foreach (Prop p in Props) props.Add((p.AssetId, p.X, p.Z, p.Yaw, p.Size));
            var roads = new List<(float[] points, int vertical, object section)>(Roads.Count);
            foreach (Road r in Roads)
            {
                object made = section?.Invoke(r.Preset, r.Section);
                if (made == null)
                {
                    problems?.Add($"a road ({(r.Preset.Length > 0 ? r.Preset : "no preset")}) is not one this game builds");
                    continue;
                }

                int mode = vertical?.Invoke(r.Vertical) ?? 0;
                roads.Add(((float[])r.Points.Clone(), mode < 0 ? 0 : mode, made));
            }

            var wires = new List<(string type, float ax, float ay, float az, float bx, float by, float bz)>(Lines.Count);
            foreach (Line l in Lines) wires.Add((l.Type, l.Ax, l.Ay, l.Az, l.Bx, l.By, l.Bz));
            var services = new List<(string id, float x, float z, float yaw)>(Services.Count);
            foreach (Service s in Services) services.Add((s.Id, s.X, s.Z, s.Yaw));
            var facilities = new List<(string type, float x, float y, float z, float yaw)>(Facilities.Count);
            foreach (Facility f in Facilities) facilities.Add((f.Type, f.X, f.Y, f.Z, f.Yaw));
            return PlacedGroup.Of(props, roads, wires, services, facilities);
        }

        /// <summary>The packages its props and service buildings come from (the part of each full id before the slash), and its roads' presets (before the last dot), sorted.</summary>
        public SortedSet<string> PackagesUsed()
        {
            var used = new SortedSet<string>(StringComparer.Ordinal);
            foreach (Prop p in Props) AddPackage(used, p.AssetId);
            foreach (Service s in Services) AddPackage(used, s.Id);
            foreach (Part p in Parts) AddPackage(used, p.Asset); // pre-modelled units (#1381)
            foreach (Unit u in Units) AddPackage(used, u.Asset); // a landmark's units (#1587)
            return used;
        }

        static void AddPackage(SortedSet<string> used, string fullId)
        {
            int slash = fullId?.IndexOf('/') ?? -1;
            if (slash > 0) used.Add(fullId.Substring(0, slash));
        }

        /// <summary>The packages it names that <paramref name="loaded"/> says are not loaded, sorted.</summary>
        public List<string> Missing(Func<string, bool> loaded)
        {
            var missing = new List<string>();
            foreach (string id in Packages.Keys)
            {
                if (loaded == null || !loaded(id)) missing.Add(id);
            }

            return missing;
        }

        /// <summary>The file name a blueprint called <paramref name="name"/> is saved under, without the extension: its slug, or "blueprint".</summary>
        public static string FileStem(string name)
        {
            string slug = Modding.ScenarioPackage.Slug(name);
            return slug.Length > 0 ? slug : "blueprint";
        }

        // ---------- Writing ----------

        /// <summary>The file's text: JSON, two spaces of indent, numbers to the millimetre.</summary>
        public string ToJson()
        {
            var o = new StringBuilder();
            o.Append("{\n");
            Field(o, "format", Format.ToString(CultureInfo.InvariantCulture));
            List<string> requires = Requires();
            if (requires.Count > 0) Field(o, "requires", Texts(requires));
            Field(o, "name", Quote(Name));
            if (Author.Length > 0) Field(o, "author", Quote(Author));
            if (Description.Length > 0) Field(o, "description", Quote(Description));
            if (Created.Length > 0) Field(o, "created", Quote(Created));
            if (Picture.Length > 0) Field(o, "picture", Quote(Picture));
            if (!Offered) Field(o, "offered", "false");
            Field(o, "traffic", Quote(Traffic == "left" ? "left" : "right"));
            Field(o, "size", "[" + Num(Width) + ", " + Num(Depth) + "]");
            var packages = new StringBuilder("{");
            bool first = true;
            foreach (KeyValuePair<string, string> p in Packages)
            {
                packages.Append(first ? string.Empty : ", ").Append(Quote(p.Key)).Append(": ").Append(Quote(p.Value ?? string.Empty));
                first = false;
            }

            Field(o, "packages", packages.Append('}').ToString());
            if (FormerIds.Count > 0) Field(o, "former_ids", Texts(FormerIds));
            if (Landmark != null) Field(o, "landmark", WriteLandmark(Landmark));
            WriteUnits(o); // the datum, the real-map rule and the units (#1587)
            WriteGround(o); // the ground under them (#1656)
            List(o, "props", Props, p => "{\"asset\": " + Quote(p.AssetId) + ", \"x\": " + Num(p.X) + ", \"z\": " + Num(p.Z) + ", \"yaw\": " + Num(p.Yaw) +
                (Math.Abs(p.Size - 1f) > 1e-4f ? ", \"size\": " + Num(p.Size) : string.Empty) + "}");
            List(o, "roads", Roads, r =>
            {
                var points = new StringBuilder("[");
                for (int k = 0; k < 12; k++) points.Append(k == 0 ? string.Empty : ", ").Append(Num(r.Points[k]));
                return "{\"points\": " + points.Append(']') + ", \"vertical\": " + Quote(r.Vertical) + ", \"preset\": " + Quote(r.Preset) +
                       ", \"section\": " + Quote(r.Section) + "}";
            });
            List(o, "lines", Lines, l => "{\"type\": " + Quote(l.Type) + ", \"a\": [" + Num(l.Ax) + ", " + Num(l.Ay) + ", " + Num(l.Az) + "], \"b\": [" +
                                         Num(l.Bx) + ", " + Num(l.By) + ", " + Num(l.Bz) + "]}");
            List(o, "facilities", Facilities, f => "{\"type\": " + Quote(f.Type) + ", \"x\": " + Num(f.X) + ", \"y\": " + Num(f.Y) + ", \"z\": " + Num(f.Z) +
                                                   ", \"yaw\": " + Num(f.Yaw) + "}");
            List(o, "services", Services, s => "{\"asset\": " + Quote(s.Id) + ", \"x\": " + Num(s.X) + ", \"z\": " + Num(s.Z) + ", \"yaw\": " + Num(s.Yaw) + "}", last: !HasStation);
            if (HasStation) WriteStation(o); // #1381
            o.Append("}\n");
            return o.ToString();
        }

        static void Field(StringBuilder o, string key, string value) => o.Append("  \"").Append(key).Append("\": ").Append(value).Append(",\n");

        static void List<T>(StringBuilder o, string key, List<T> items, Func<T, string> write, bool last = false)
        {
            o.Append("  \"").Append(key).Append("\": [");
            for (int i = 0; i < items.Count; i++)
            {
                o.Append(i == 0 ? "\n    " : ",\n    ").Append(write(items[i]));
            }

            o.Append(items.Count > 0 ? "\n  ]" : "]").Append(last ? "\n" : ",\n");
        }

        static string Num(float v)
        {
            double r = Math.Round(v, 3);
            if (r == 0) r = 0; // no "-0"
            return r.ToString("0.###", CultureInfo.InvariantCulture);
        }

        /// <summary>A JSON string literal.</summary>
        public static string Quote(string s)
        {
            var o = new StringBuilder("\"");
            foreach (char c in s ?? string.Empty)
            {
                switch (c)
                {
                    case '"': o.Append("\\\""); break;
                    case '\\': o.Append("\\\\"); break;
                    case '\n': o.Append("\\n"); break;
                    case '\r': o.Append("\\r"); break;
                    case '\t': o.Append("\\t"); break;
                    default:
                        if (c < 0x20) o.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else o.Append(c);
                        break;
                }
            }

            return o.Append('"').ToString();
        }

        // ---------- Reading ----------

        /// <summary>
        /// Reads a blueprint file, perhaps someone else's. Null, with the reason in
        /// <paramref name="problems"/>, when the file cannot be read at all: not JSON, too
        /// big, a newer format, nothing in it. A piece it cannot read is left out and said.
        /// </summary>
        public static Blueprint Parse(string text, List<string> problems) => Parse(text, problems, fromPackage: false);

        /// <summary>
        /// As <see cref="Parse(string, List{string})"/>, saying where the text comes from: a package's file
        /// (<paramref name="fromPackage"/>, the player's own included) may hold units and reach further (#1590, section 12);
        /// pasted text keeps a copy's limits.
        /// </summary>
        public static Blueprint Parse(string text, List<string> problems, bool fromPackage)
        {
            if (problems == null) throw new ArgumentNullException(nameof(problems));
            if (string.IsNullOrWhiteSpace(text))
            {
                problems.Add("the file is empty");
                return null;
            }

            if (text.Length > MaxChars)
            {
                problems.Add($"the file is larger than {MaxChars / (1024 * 1024)} MB");
                return null;
            }

            object root;
            try
            {
                root = JsonLite.Parse(text);
            }
            catch (JsonLite.ParseException e)
            {
                problems.Add(e.Message);
                return null;
            }

            if (!(root is Dictionary<string, object> top))
            {
                problems.Add("the file is not a JSON object");
                return null;
            }

            double? format = JsonLite.Num(top, "format");
            if (format == null || format < 1 || format != Math.Floor(format.Value))
            {
                problems.Add("the file has no format number: it is not a blueprint");
                return null;
            }

            if (format > CurrentFormat)
            {
                problems.Add($"the file is of format {format}, made by a newer game; this one reads up to {CurrentFormat}");
                return null;
            }

            string lacks = Lacking(top);
            if (lacks != null)
            {
                problems.Add(lacks);
                return null;
            }

            var b = new Blueprint
            {
                Name = Text(top, "name"),
                Author = Text(top, "author"),
                Description = Text(top, "description"),
                Created = Text(top, "created"),
                Picture = Text(top, "picture"),
                Offered = !(top.TryGetValue("offered", out object offered) && offered is bool shown && !shown),
                Traffic = Text(top, "traffic") == "left" ? "left" : "right",
            };
            if (b.Picture.Length > 0 && !SafeFileName(b.Picture))
            {
                problems.Add($"the picture '{b.Picture}' is not a file name beside the blueprint");
                b.Picture = string.Empty;
            }

            double[] size = JsonLite.Numbers(top, "size", 2);
            if (size != null && size.Length == 2 && Finite(size[0]) && Finite(size[1]))
            {
                b.Width = (float)Math.Max(0, Math.Min(2 * MaxReach, size[0]));
                b.Depth = (float)Math.Max(0, Math.Min(2 * MaxReach, size[1]));
            }

            if (JsonLite.Obj(top, "packages") is Dictionary<string, object> packages)
            {
                foreach (KeyValuePair<string, object> p in packages)
                {
                    if (b.Packages.Count >= 256) break;
                    if (p.Key.Length == 0 || p.Key.Length > MaxText) continue;
                    b.Packages[p.Key] = p.Value is string v && v.Length <= MaxText ? v : string.Empty;
                }
            }

            int pieces = 0;
            ReadList(top, "props", MaxProps, problems, (o, n) =>
            {
                string asset = Text(o, "asset");
                if (asset.Length == 0) return "it names no asset";
                if (!Place(o, out float x, out float z, out float yaw)) return "its place or heading is not a number within reach";
                float s = JsonLite.Num(o, "size") is double sz ? (float)sz : 1f;
                if (!Finite(s) || s <= 0f || s > 10f) return "its size is not between 0 and 10";
                b.Props.Add(new Prop { AssetId = asset, X = x, Z = z, Yaw = yaw, Size = s });
                return null;
            });
            ReadList(top, "roads", MaxPieces, problems, (o, n) =>
            {
                if (pieces >= MaxPieces) return $"more than {MaxPieces} roads, lines and buildings";
                double[] p = JsonLite.Numbers(o, "points", 12);
                if (p == null || p.Length != 12) return "it does not have twelve numbers for its curve";
                var road = new Road();
                for (int k = 0; k < 12; k++)
                {
                    bool height = k % 3 == 1;
                    if (!Finite(p[k]) || Math.Abs(p[k]) > (height ? MaxHeight : MaxReach)) return "its curve is not within reach";
                    road.Points[k] = (float)p[k];
                }

                road.Vertical = Text(o, "vertical");
                road.Preset = Text(o, "preset");
                road.Section = JsonLite.Str(o, "section") ?? string.Empty;
                if (road.Section.Length > MaxSectionChars) return "its cross-section is too long";
                if (road.Preset.Length == 0 && road.Section.Length == 0) return "it has neither a preset nor a cross-section";
                b.Roads.Add(road);
                pieces++;
                return null;
            });
            ReadList(top, "lines", MaxPieces, problems, (o, n) =>
            {
                if (pieces >= MaxPieces) return $"more than {MaxPieces} roads, lines and buildings";
                string type = Text(o, "type");
                if (type.Length == 0) return "it names no type";
                double[] a = JsonLite.Numbers(o, "a", 3), e = JsonLite.Numbers(o, "b", 3);
                if (!Point(a) || !Point(e)) return "its ends are not three numbers within reach";
                b.Lines.Add(new Line { Type = type, Ax = (float)a[0], Ay = (float)a[1], Az = (float)a[2], Bx = (float)e[0], By = (float)e[1], Bz = (float)e[2] });
                pieces++;
                return null;
            });
            ReadList(top, "facilities", MaxPieces, problems, (o, n) =>
            {
                if (pieces >= MaxPieces) return $"more than {MaxPieces} roads, lines and buildings";
                string type = Text(o, "type");
                if (type.Length == 0) return "it names no type";
                if (!Place(o, out float x, out float z, out float yaw)) return "its place or heading is not a number within reach";
                float y = JsonLite.Num(o, "y") is double yy ? (float)yy : 0f;
                if (!Finite(y) || Math.Abs(y) > MaxHeight) return "its height is not within reach";
                b.Facilities.Add(new Facility { Type = type, X = x, Y = y, Z = z, Yaw = yaw });
                pieces++;
                return null;
            });
            ReadList(top, "services", MaxPieces, problems, (o, n) =>
            {
                if (pieces >= MaxPieces) return $"more than {MaxPieces} roads, lines and buildings";
                string id = Text(o, "asset");
                if (id.Length == 0) return "it names no building";
                if (!Place(o, out float x, out float z, out float yaw)) return "its place or heading is not a number within reach";
                b.Services.Add(new Service { Id = id, X = x, Z = z, Yaw = yaw });
                pieces++;
                return null;
            });

            var takenIds = new HashSet<string>(StringComparer.Ordinal); // an id is one piece's in the whole file
            if (format >= 3) b.ReadLandmark(top, problems); // before the preset, whose old landmark flag gives way to it
            if (format >= 3) b.ReadUnits(top, fromPackage, takenIds, problems); // after the landmark, whose location a unit's latitude and longitude need
            if (format >= 3) b.ReadGround(top, fromPackage, takenIds, problems); // #1656
            if (format >= 2) b.ReadStation(top, takenIds, problems); // station presets (#1381)

            if (b.IsEmpty)
            {
                problems.Add("the blueprint holds nothing that can be built");
                return null;
            }

            return b;
        }

        static void ReadList(Dictionary<string, object> top, string key, int max, List<string> problems, Func<Dictionary<string, object>, int, string> read)
        {
            if (!top.TryGetValue(key, out object value) || value == null) return;
            if (!(value is List<object> list))
            {
                problems.Add($"{key} is not a list");
                return;
            }

            if (list.Count > max)
            {
                problems.Add($"{key}: {list.Count} is more than {max}; the rest are left out");
            }

            for (int i = 0; i < list.Count && i < max; i++)
            {
                string why = list[i] is Dictionary<string, object> o ? read(o, i) : "it is not an object";
                if (why != null) problems.Add($"{key} {i + 1} is left out: {why}");
            }
        }

        static bool Place(Dictionary<string, object> o, out float x, out float z, out float yaw)
        {
            x = z = yaw = 0f;
            double? px = JsonLite.Num(o, "x"), pz = JsonLite.Num(o, "z"), py = JsonLite.Num(o, "yaw");
            if (px == null || pz == null || !Finite(px.Value) || !Finite(pz.Value)) return false;
            if (Math.Abs(px.Value) > MaxReach || Math.Abs(pz.Value) > MaxReach) return false;
            double heading = py ?? 0;
            if (!Finite(heading)) return false;
            heading %= 360;
            if (heading < 0) heading += 360;
            x = (float)px.Value;
            z = (float)pz.Value;
            yaw = heading >= 360 ? 0f : (float)heading;
            return true;
        }

        static bool Point(double[] p) =>
            p != null && p.Length == 3 && Finite(p[0]) && Finite(p[1]) && Finite(p[2])
            && Math.Abs(p[0]) <= MaxReach && Math.Abs(p[2]) <= MaxReach && Math.Abs(p[1]) <= MaxHeight;

        static bool Finite(double v) => !double.IsNaN(v) && !double.IsInfinity(v);

        static string Text(Dictionary<string, object> o, string key)
        {
            string s = JsonLite.Str(o, key);
            return s == null ? string.Empty : Trim(s);
        }

        static string Trim(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            s = s.Trim();
            return s.Length > MaxText ? s.Substring(0, MaxText) : s;
        }

        /// <summary>A plain file name: letters, digits, dot, dash and underscore, no folder, not starting with a dot.</summary>
        public static bool SafeFileName(string name)
        {
            if (string.IsNullOrEmpty(name) || name.Length > 128 || name[0] == '.' || name.Contains("..")) return false;
            foreach (char c in name)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '-' || c == '_';
                if (!ok) return false;
            }

            return true;
        }
    }
}
