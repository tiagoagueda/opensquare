using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Blueprints
{
    /// <summary>How a station preset meets track (#1381, #1362): fitted onto track already laid, or bringing its own.</summary>
    public enum PresetTracks : byte
    {
        /// <summary>Its platforms snap to the track it is put on (the default; a located preset on a real map, whose track the import laid).</summary>
        Fit,

        /// <summary>It lays the tracks in its <c>roads</c> first, then its platforms beside them. Never a throat (X4): turnouts and signals are drawn and paid apart.</summary>
        Own,
    }

    /// <summary>What makes a blueprint a station preset (#1381): how it meets track, and the old station types it rebuilds. Whether it is a landmark: <see cref="Blueprint.Landmark"/>.</summary>
    public sealed class PresetInfo
    {
        public PresetTracks Tracks = PresetTracks.Fit;

        /// <summary>The transport facility types it rebuilds from parts (<c>rail.station</c>…): an old station of one converts to it.</summary>
        public readonly List<string> Replaces = new List<string>();
    }

    public sealed partial class Blueprint
    {
        /// <summary>Platforms a preset holds at most.</summary>
        public const int MaxPlatforms = 64;

        /// <summary>Station parts and units a preset holds at most.</summary>
        public const int MaxParts = 512;

        /// <summary>Stations a preset names at most.</summary>
        public const int MaxStations = 16;

        /// <summary>Characters a piece's id has at most.</summary>
        public const int MaxPieceId = 60;

        /// <summary>Links one part has at most.</summary>
        public const int MaxLinks = 16;

        /// <summary>A transport facility of a preset (a depot, a bus stop, a car park…), placed as by its own tool.</summary>
        public struct TransportFacility
        {
            public string Type;

            /// <summary>Its place, its height above the ground and its heading, degrees clockwise from north.</summary>
            public float X, Y, Z, Yaw;

            /// <summary>Levels of a car park (0: the type's default).</summary>
            public int Levels;
        }

        /// <summary>
        /// A platform of a preset (#1346): beside the track whose centre line runs from <see cref="Ax"/>, <see cref="Az"/>
        /// to <see cref="Bx"/>, <see cref="Bz"/> (metres east and north of the middle, as every place in the file), on
        /// <see cref="Side"/> of that line looking from A to B (+1 right, −1 left). A width of 0 takes the region's
        /// preferred width for the track's kind and speed, a height of 0 the kind's default (X1: rebuilt and generic
        /// presets keep to the region's rules).
        /// </summary>
        public struct Platform
        {
            /// <summary>Its name in the file, which links may use instead of its index (#1590); empty or null for none.</summary>
            public string Id;

            public float Ax, Az, Bx, Bz;
            public sbyte Side;
            public float Width, EndWidth;
            public int HeightMm;

            /// <summary>The station it belongs to: an index into <see cref="StationNames"/> (0 when there is one).</summary>
            public int Station;

            public float Length => (float)Math.Sqrt((Bx - Ax) * (Bx - Ax) + (Bz - Az) * (Bz - Az));
        }

        /// <summary>
        /// A station part or pre-modelled unit of a preset (#1362). It stands either relative to a platform
        /// (<see cref="Relative"/>: <see cref="Along"/> metres from the platform's A end, <see cref="Out"/> metres beyond its
        /// back edge, negative onto it; <see cref="OnTrack"/>: over the track's centre line instead, for a footbridge,
        /// an underpass or a concourse over the tracks), or at a place of the file (<see cref="X"/>, <see cref="Z"/>,
        /// <see cref="Y"/> above the ground). <see cref="Yaw"/> is degrees: from the platform's outward direction for a
        /// relative part (180 faces the track), clockwise from north otherwise. A part along a platform (a canopy, screen
        /// doors, a mini-high stretch) runs <see cref="From"/> to <see cref="To"/> metres from the platform's A end.
        /// A size of 0 takes the cost table's footprint.
        /// </summary>
        public sealed class Part
        {
            public StationPartKind Kind;

            /// <summary>Its name in the file, which links may use instead of its index (#1590); empty for none.</summary>
            public string Id = string.Empty;

            /// <summary>A unit's asset (full id); empty for a placed part.</summary>
            public string Asset = string.Empty;

            /// <summary>The platform it stands on, along or beside (an index into <see cref="Platforms"/>), or −1.</summary>
            public int Platform = -1;

            public bool Relative;
            public bool OnTrack;
            public float Along, Out;
            public float X, Y, Z;
            public float Yaw;
            public sbyte Level;
            public float Length, Width, Rise;
            public float From, To;

            /// <summary>The platforms it links (indices into <see cref="Platforms"/>).</summary>
            public readonly List<int> LinkPlatforms = new List<int>();

            /// <summary>The parts it links (indices into <see cref="Parts"/>).</summary>
            public readonly List<int> LinkParts = new List<int>();
        }

        /// <summary>What makes it a station preset; null for a plain blueprint.</summary>
        public PresetInfo Preset;

        public readonly List<TransportFacility> Transport = new List<TransportFacility>();

        /// <summary>The names of its stations (each platform names one by index); empty: one station, named by the player.</summary>
        public readonly List<string> StationNames = new List<string>();

        public readonly List<Platform> Platforms = new List<Platform>();
        public readonly List<Part> Parts = new List<Part>();

        /// <summary>Whether it holds platforms, parts or transport facilities.</summary>
        public bool HasStationPieces => Platforms.Count > 0 || Parts.Count > 0 || Transport.Count > 0;

        /// <summary>Whether it is a station preset or holds station pieces: written as format 3.</summary>
        public bool HasStation => Preset != null || HasStationPieces;

        /// <summary>Whether its platforms are exempt from the region's limits (X1): only a landmark's that says so. The game honours it only for a blueprint a package ships (<c>StationPresets.MayBeExempt</c>).</summary>
        public bool Exempt => Landmark != null && Landmark.ExemptPlatforms;

        /// <summary>Why presets never hold a throat (X4), marked for translation.</summary>
        public static readonly string NoThroat = Localization.Translations.Mark("presets never include a throat: turnouts, signals and interlockings are drawn and paid apart");

        // ---------- Writing ----------

        void WriteStation(StringBuilder o)
        {
            var preset = new StringBuilder("{");
            PresetInfo info = Preset ?? new PresetInfo();
            preset.Append("\"tracks\": ").Append(Quote(info.Tracks == PresetTracks.Own ? "own" : "fit"));
            if (info.Replaces.Count > 0)
            {
                preset.Append(", \"replaces\": [");
                for (int i = 0; i < info.Replaces.Count; i++) preset.Append(i == 0 ? string.Empty : ", ").Append(Quote(info.Replaces[i]));
                preset.Append(']');
            }

            Field(o, "preset", preset.Append('}').ToString());
            List(o, "stations", StationNames, n => "{\"name\": " + Quote(n) + "}");
            List(o, "transport", Transport, t => "{\"type\": " + Quote(t.Type) + ", \"x\": " + Num(t.X) + ", \"y\": " + Num(t.Y) + ", \"z\": " + Num(t.Z) +
                                                 ", \"yaw\": " + Num(t.Yaw) + (t.Levels > 0 ? ", \"levels\": " + t.Levels.ToString(CultureInfo.InvariantCulture) : string.Empty) + "}");
            List(o, "platforms", Platforms, p =>
            {
                var s = new StringBuilder("{").Append(string.IsNullOrEmpty(p.Id) ? string.Empty : "\"id\": " + Quote(p.Id) + ", ").Append("\"a\": [").Append(Num(p.Ax)).Append(", ").Append(Num(p.Az)).Append("], \"b\": [").Append(Num(p.Bx)).Append(", ").Append(Num(p.Bz))
                    .Append("], \"side\": ").Append(p.Side < 0 ? "-1" : "1");
                if (p.Width > 0f) s.Append(", \"width\": ").Append(Num(p.Width));
                if (p.EndWidth > 0f) s.Append(", \"end_width\": ").Append(Num(p.EndWidth));
                if (p.HeightMm > 0) s.Append(", \"height_mm\": ").Append(p.HeightMm.ToString(CultureInfo.InvariantCulture));
                if (p.Station > 0) s.Append(", \"station\": ").Append(p.Station.ToString(CultureInfo.InvariantCulture));
                return s.Append('}').ToString();
            });
            List(o, "parts", Parts, WritePart, last: true);
        }

        static string WritePart(Part p)
        {
            var s = new StringBuilder("{").Append(string.IsNullOrEmpty(p.Id) ? string.Empty : "\"id\": " + Quote(p.Id) + ", ").Append("\"kind\": ").Append(Quote(StationPartKinds.Key(p.Kind)));
            if (p.Asset.Length > 0) s.Append(", \"asset\": ").Append(Quote(p.Asset));
            if (p.Platform >= 0) s.Append(", \"platform\": ").Append(p.Platform.ToString(CultureInfo.InvariantCulture));
            if (StationPartKinds.IsAlongPlatform(p.Kind))
            {
                s.Append(", \"from\": ").Append(Num(p.From)).Append(", \"to\": ").Append(Num(p.To));
            }
            else if (p.Relative)
            {
                s.Append(", \"along\": ").Append(Num(p.Along));
                if (p.OnTrack) s.Append(", \"on_track\": true");
                else s.Append(", \"out\": ").Append(Num(p.Out));
            }
            else
            {
                s.Append(", \"x\": ").Append(Num(p.X)).Append(", \"y\": ").Append(Num(p.Y)).Append(", \"z\": ").Append(Num(p.Z));
            }

            if (Math.Abs(p.Yaw) > 1e-4f) s.Append(", \"yaw\": ").Append(Num(p.Yaw));
            if (p.Level != 0) s.Append(", \"level\": ").Append(p.Level.ToString(CultureInfo.InvariantCulture));
            if (p.Length > 0f) s.Append(", \"length\": ").Append(Num(p.Length));
            if (p.Width > 0f) s.Append(", \"width\": ").Append(Num(p.Width));
            if (p.Rise > 0f) s.Append(", \"rise\": ").Append(Num(p.Rise));
            if (p.LinkPlatforms.Count > 0 || p.LinkParts.Count > 0)
            {
                s.Append(", \"links\": [");
                bool first = true;
                foreach (int i in p.LinkPlatforms)
                {
                    s.Append(first ? string.Empty : ", ").Append("{\"platform\": ").Append(i.ToString(CultureInfo.InvariantCulture)).Append('}');
                    first = false;
                }

                foreach (int i in p.LinkParts)
                {
                    s.Append(first ? string.Empty : ", ").Append("{\"part\": ").Append(i.ToString(CultureInfo.InvariantCulture)).Append('}');
                    first = false;
                }

                s.Append(']');
            }

            return s.Append('}').ToString();
        }

        // ---------- Reading ----------

        /// <summary>
        /// Reads the station content of a file of format 2 or 3: what cannot be read is left out and said; a link or platform
        /// left dangling goes with it. A platform or part is named by its index in the file or by its id (#1590).
        /// </summary>
        void ReadStation(Dictionary<string, object> top, HashSet<string> takenIds, List<string> problems)
        {
            if (JsonLite.Obj(top, "preset") is Dictionary<string, object> preset)
            {
                var info = new PresetInfo();
                string tracks = Text(preset, "tracks");
                if (tracks == "own") info.Tracks = PresetTracks.Own;
                else if (tracks.Length > 0 && tracks != "fit") problems.Add($"preset: tracks '{tracks}' is neither 'fit' nor 'own'; it fits onto track laid");
                // Format 2's flag: a landmark whose platforms are exempt, all it ever meant. The landmark block says more and wins.
                if (Landmark == null && preset.TryGetValue("landmark", out object lm) && lm is bool l && l)
                {
                    Landmark = new LandmarkInfo();
                    Landmark.Exempt.Add(LandmarkInfo.PlatformLimits);
                }

                if (JsonLite.Arr(preset, "replaces") is List<object> replaces)
                {
                    foreach (object r in replaces)
                    {
                        if (info.Replaces.Count >= MaxStations) break;
                        if (r is string id && id.Length > 0 && id.Length <= MaxText && !info.Replaces.Contains(id)) info.Replaces.Add(id);
                    }
                }

                Preset = info;
            }

            ReadList(top, "stations", MaxStations, problems, (o, n) =>
            {
                StationNames.Add(Text(o, "name"));
                return null;
            });

            ReadList(top, "transport", MaxPieces, problems, (o, n) =>
            {
                string type = Text(o, "type");
                if (type.Length == 0) return "it names no type";
                if (!Place(o, out float x, out float z, out float yaw)) return "its place or heading is not a number within reach";
                float y = JsonLite.Num(o, "y") is double yy ? (float)yy : 0f;
                if (!Finite(y) || Math.Abs(y) > MaxHeight) return "its height is not within reach";
                int levels = JsonLite.Int(o, "levels", 0);
                if (levels < 0 || levels > 64) return "its levels are not between 0 and 64";
                Transport.Add(new TransportFacility { Type = type, X = x, Y = y, Z = z, Yaw = yaw, Levels = levels });
                return null;
            });

            // The ids first, so a part may link one that comes later in the file.
            HashSet<string> ids = takenIds; // shared with the units, read before (#1587)
            Dictionary<string, int> platformIds = Ids(top, "platforms", MaxPlatforms, ids, problems), partIds = Ids(top, "parts", MaxParts, ids, problems);

            // Platforms, keeping each one's index in the file so the parts' references follow what is kept.
            var platformAt = new Dictionary<int, int>();
            ReadList(top, "platforms", MaxPlatforms, problems, (o, n) =>
            {
                double[] a = JsonLite.Numbers(o, "a", 2), b = JsonLite.Numbers(o, "b", 2);
                if (!Point2(a) || !Point2(b)) return "its ends are not two numbers each within reach";
                var p = new Platform { Ax = (float)a[0], Az = (float)a[1], Bx = (float)b[0], Bz = (float)b[1] };
                if (p.Length < 1f) return "its ends are less than a metre apart";
                double? side = JsonLite.Num(o, "side");
                if (side != 1 && side != -1) return "its side is not 1 (right of a to b) or -1 (left)";
                p.Side = (sbyte)side.Value;
                float width = JsonLite.Num(o, "width") is double w ? (float)w : 0f, end = JsonLite.Num(o, "end_width") is double e ? (float)e : 0f;
                if (!Finite(width) || width < 0f || width > 100f) return "its width is not between 0 and 100 m";
                if (!Finite(end) || end < 0f || end > 100f) return "its end width is not between 0 and 100 m";
                p.Width = width;
                p.EndWidth = end;
                int height = JsonLite.Int(o, "height_mm", 0);
                if (height < 0 || height > 5000) return "its height is not between 0 and 5,000 mm";
                p.HeightMm = height;
                int station = JsonLite.Int(o, "station", 0);
                if (station < 0 || station >= Math.Max(1, StationNames.Count)) return "it names a station the file does not have";
                p.Station = station;
                p.Id = OwnId(o, n, platformIds);
                platformAt[n] = Platforms.Count;
                Platforms.Add(p);
                return null;
            });

            // Parts: read first, then their platform and links remapped to what was kept.
            var read = new List<(int index, Part part, List<int> platforms, List<int> parts)>();
            ReadList(top, "parts", MaxParts, problems, (o, n) =>
            {
                string key = Text(o, "kind");
                if (!StationPartKinds.TryParse(key, out StationPartKind kind))
                {
                    return StationPricing.IsThroatItem(key) ? NoThroat : $"'{key}' is not a station part";
                }

                var part = new Part { Kind = kind, Id = OwnId(o, n, partIds), Asset = Text(o, "asset") };
                bool unit = StationPartKinds.IsUnit(kind);
                if (unit && part.Asset.Length == 0) return "a unit names no asset";
                if (!unit && part.Asset.Length > 0) return "only a unit names an asset";
                if (!Reference(o, "platform", platformIds, out int standsOn)) return $"platform '{Text(o, "platform")}' is not in the file";
                part.Platform = standsOn;
                bool along = StationPartKinds.IsAlongPlatform(kind);
                if (along)
                {
                    if (part.Platform < 0) return "a part along a platform names no platform";
                    double? f = JsonLite.Num(o, "from"), t = JsonLite.Num(o, "to");
                    if (f == null || t == null || !Finite(f.Value) || !Finite(t.Value) || f < 0 || t > MaxReach * 2 || t - f < 0.5) return "its stretch along the platform is not from and to metres, at least half a metre long";
                    part.From = (float)f.Value;
                    part.To = (float)t.Value;
                }
                else if (JsonLite.Num(o, "along") is double at)
                {
                    if (part.Platform < 0) return "a part placed along a platform names no platform";
                    float outward = JsonLite.Num(o, "out") is double ow ? (float)ow : 0f;
                    if (!Finite(at) || at < -MaxReach || at > MaxReach || !Finite(outward) || Math.Abs(outward) > MaxReach) return "its place along the platform is not within reach";
                    part.Relative = true;
                    part.Along = (float)at;
                    part.Out = outward;
                    part.OnTrack = o.TryGetValue("on_track", out object ot) && ot is bool onTrack && onTrack;
                }
                else
                {
                    if (!Place(o, out float x, out float z, out float _)) return "its place is not a number within reach";
                    float y = JsonLite.Num(o, "y") is double yy ? (float)yy : 0f;
                    if (!Finite(y) || Math.Abs(y) > MaxHeight) return "its height is not within reach";
                    part.X = x;
                    part.Y = y;
                    part.Z = z;
                }

                double yaw = JsonLite.Num(o, "yaw") ?? 0;
                if (!Finite(yaw)) return "its heading is not a number";
                yaw %= 360;
                if (yaw < 0) yaw += 360;
                part.Yaw = yaw >= 360 ? 0f : (float)yaw;
                int level = JsonLite.Int(o, "level", 0);
                if (level < -8 || level > 8) return "its level is not between -8 and 8";
                part.Level = (sbyte)level;
                float length = JsonLite.Num(o, "length") is double ln ? (float)ln : 0f, width = JsonLite.Num(o, "width") is double wd ? (float)wd : 0f,
                    rise = JsonLite.Num(o, "rise") is double rs ? (float)rs : 0f;
                if (!Finite(length) || length < 0f || length > 2 * MaxReach || !Finite(width) || width < 0f || width > 2 * MaxReach) return "its size is not within reach";
                if (!Finite(rise) || rise < 0f || rise > MaxHeight) return "its rise is not within reach";
                part.Length = length;
                part.Width = width;
                part.Rise = rise;

                var platforms = new List<int>();
                var parts = new List<int>();
                if (JsonLite.Arr(o, "links") is List<object> links)
                {
                    if (links.Count > MaxLinks) return $"it has more than {MaxLinks} links";
                    foreach (object l in links)
                    {
                        var link = l as Dictionary<string, object>;
                        bool toPlatform = link != null && link.ContainsKey("platform");
                        if (!toPlatform && (link == null || !link.ContainsKey("part"))) return "a link names neither a platform nor a part";
                        string to = toPlatform ? "platform" : "part";
                        if (!Reference(link, to, toPlatform ? platformIds : partIds, out int linked)) problems.Add($"parts {n + 1}: its link to {to} '{Text(link, to)}' is left out: it is not in the file");
                        else if (JsonLite.Str(link, to) == null && JsonLite.Num(link, to) == null) return "a link names neither a platform nor a part";
                        else (toPlatform ? platforms : parts).Add(linked);
                    }
                }

                read.Add((n, part, platforms, parts));
                return null;
            });

            var partAt = new Dictionary<int, int>();
            var kept = new List<(Part part, List<int> parts)>();
            foreach ((int index, Part part, List<int> platforms, List<int> parts) in read)
            {
                if (part.Platform >= 0)
                {
                    if (!platformAt.TryGetValue(part.Platform, out int p))
                    {
                        problems.Add($"parts {index + 1} is left out: platform {part.Platform + 1} is not in the file");
                        continue;
                    }

                    part.Platform = p;
                }

                foreach (int lp in platforms)
                {
                    if (platformAt.TryGetValue(lp, out int p) && !part.LinkPlatforms.Contains(p)) part.LinkPlatforms.Add(p);
                    else if (!platformAt.ContainsKey(lp)) problems.Add($"parts {index + 1}: its link to platform {lp + 1} is left out: no such platform");
                }

                partAt[index] = Parts.Count;
                Parts.Add(part);
                kept.Add((part, parts));
            }

            foreach ((Part part, List<int> parts) in kept)
            {
                foreach (int lq in parts)
                {
                    if (partAt.TryGetValue(lq, out int q) && Parts[q] != part && !part.LinkParts.Contains(q)) part.LinkParts.Add(q);
                    else if (!partAt.ContainsKey(lq)) problems.Add($"a link to part {lq + 1} is left out: no such part");
                }
            }
        }

        /// <summary>
        /// The ids of a list's pieces and their indices in the file. An id is one piece's in the whole file: a second one's
        /// is said and dropped (the piece stays).
        /// </summary>
        static Dictionary<string, int> Ids(Dictionary<string, object> top, string key, int max, HashSet<string> taken, List<string> problems)
        {
            var at = new Dictionary<string, int>(StringComparer.Ordinal);
            if (!(JsonLite.Arr(top, key) is List<object> list)) return at;
            for (int i = 0; i < list.Count && i < max; i++)
            {
                if (!(list[i] is Dictionary<string, object> o)) continue;
                string id = Text(o, "id");
                if (id.Length == 0) continue;
                if (!PieceId(id)) problems.Add($"{key} {i + 1}: its id '{id}' is dropped: an id is letters, digits, - and _, at most {MaxPieceId}");
                else if (taken.Add(id)) at[id] = i;
                else problems.Add($"{key} {i + 1}: its id '{id}' is another piece's already; links to it mean the first");
            }

            return at;
        }

        /// <summary>Whether a text may be a piece's id: letters, digits, dash and underscore (a slash is kept for included blueprints).</summary>
        static bool PieceId(string id)
        {
            if (id.Length > MaxPieceId) return false;
            foreach (char c in id)
            {
                if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_')) return false;
            }

            return true;
        }

        /// <summary>A piece's own id, empty when it has none or the id is another piece's.</summary>
        static string OwnId(Dictionary<string, object> o, int index, Dictionary<string, int> ids)
        {
            string id = Text(o, "id");
            return id.Length > 0 && ids.TryGetValue(id, out int at) && at == index ? id : string.Empty;
        }

        /// <summary>A reference to a piece by index (a number) or id (text), as its index in the file; −1 for none. False when no piece has the id.</summary>
        static bool Reference(Dictionary<string, object> o, string key, Dictionary<string, int> ids, out int index)
        {
            index = JsonLite.Int(o, key, -1);
            return JsonLite.Str(o, key) == null || ids.TryGetValue(Text(o, key), out index);
        }

        static bool Point2(double[] p) => p != null && p.Length == 2 && Finite(p[0]) && Finite(p[1]) && Math.Abs(p[0]) <= MaxReach && Math.Abs(p[1]) <= MaxReach;
    }
}
