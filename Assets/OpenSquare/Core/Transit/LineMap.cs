using System;
using System.Collections.Generic;
using System.Globalization;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Line colours, 0xRRGGBB, as on a network map. A line keeps the colour
    /// the player chose; 0 means none chosen, and the line takes the palette
    /// colour of its number (line 1 red, line 2 blue...), so lines from
    /// older saves keep the colours they always had.
    /// </summary>
    public static class LineColours
    {
        /// <summary>The colours a line is given and the player steps through, in order.</summary>
        public static readonly int[] Palette =
        {
            0xE64D40, 0x408CE6, 0x4DB873, 0xF2B333,
            0x9966CC, 0x26B3BF, 0xE680B3, 0x8C7359,
            0x2E7D32, 0x1A3D8C, 0xB33A1A, 0x6B6B73,
        };

        /// <summary>The first eight are the colours lines had by number before they could choose one.</summary>
        public const int ByNumberCount = 8;

        /// <summary>The colour a line with no colour of its own has, by its number.</summary>
        public static int ByNumber(int number)
        {
            int n = ((number - 1) % ByNumberCount + ByNumberCount) % ByNumberCount;
            return Palette[n];
        }

        /// <summary>A line's colour: the one chosen, or its number's.</summary>
        public static int Of(int chosen, int number) => chosen != 0 ? chosen & 0xFFFFFF : ByNumber(number);

        /// <summary>
        /// The next colour in the palette after the line's colour now (the
        /// first one when its colour is not in the palette). Never 0, so it
        /// always counts as chosen.
        /// </summary>
        public static int Next(int chosen, int number)
        {
            int now = Of(chosen, number);
            int i = Array.IndexOf(Palette, now);
            return Palette[(i + 1) % Palette.Length];
        }

        /// <summary>A colour as people write it: #RRGGBB.</summary>
        public static string Hex(int colour) => "#" + (colour & 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);

        /// <summary>
        /// Reads a colour the player typed: six hexadecimal digits (or three,
        /// each doubled), with or without #. Black comes out as 000001, since 0
        /// means no colour chosen. False for anything else.
        /// </summary>
        public static bool TryParse(string text, out int colour)
        {
            colour = 0;
            string s = text?.Trim() ?? string.Empty;
            if (s.StartsWith("#", StringComparison.Ordinal)) s = s.Substring(1);
            if (s.Length == 3) s = new string(new[] { s[0], s[0], s[1], s[1], s[2], s[2] });
            if (s.Length != 6) return false;
            foreach (char c in s)
            {
                if (!Uri.IsHexDigit(c)) return false;
            }

            colour = Math.Max(1, int.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
            return true;
        }

        /// <summary>Red, green and blue from 0 to 1.</summary>
        public static (float r, float g, float b) Rgb(int colour) =>
            (((colour >> 16) & 0xFF) / 255f, ((colour >> 8) & 0xFF) / 255f, (colour & 0xFF) / 255f);

        /// <summary>Black or white, whichever reads better on the colour (numbers on a line badge).</summary>
        public static bool Dark(int colour)
        {
            (float r, float g, float b) = Rgb(colour);
            return 0.299f * r + 0.587f * g + 0.114f * b > 0.6f;
        }
    }

    /// <summary>The lines whose names the player chooses (those the lines panel lists).</summary>
    public enum NamedLineKind : byte
    {
        /// <summary>Bus, trolleybus, coach, tram, metro and train lines.</summary>
        Transit,
        Monorail,
        // Append only: commands send these numbers.
        Ferry,
        CableCar,
        Funicular,
        Helicopter,
        /// <summary>Seaplane lines between two water aerodromes (issue #1437).</summary>
        Seaplane,
    }

    /// <summary>
    /// A line as it is written on stops, the map and its card: its badge (the
    /// number, "M2" for a monorail) and the name the player gave it, if any.
    /// The name is cleaned like a street's (<see cref="Roads.StreetNames.Clean"/>).
    /// </summary>
    public static class LineLabels
    {
        public static string Of(string badge, string name) => string.IsNullOrEmpty(name) ? badge : badge + " " + name;
    }

    /// <summary>
    /// Picking a line drawn on the map: the line whose path passes nearest a
    /// point on the ground, within reach. Paths are on the ground plane, as
    /// x and z pairs. Ties go to the lower line number, so the same click
    /// always picks the same line.
    /// </summary>
    public static class LinePicking
    {
        /// <summary>Distance from a point to the segment a-b, on the ground.</summary>
        public static float DistanceToSegment(float px, float pz, float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            float length2 = dx * dx + dz * dz;
            float t = length2 <= 1e-9f ? 0f : Math.Clamp(((px - ax) * dx + (pz - az) * dz) / length2, 0f, 1f);
            float cx = ax + t * dx - px, cz = az + t * dz - pz;
            return MathF.Sqrt(cx * cx + cz * cz);
        }

        /// <summary>Distance from a point to a path (points as x, z pairs); infinity for an empty path.</summary>
        public static float DistanceToPath(float px, float pz, IReadOnlyList<(float x, float z)> path)
        {
            if (path == null || path.Count == 0)
            {
                return float.PositiveInfinity;
            }

            if (path.Count == 1)
            {
                return DistanceToSegment(px, pz, path[0].x, path[0].z, path[0].x, path[0].z);
            }

            float best = float.PositiveInfinity;
            for (int i = 0; i + 1 < path.Count; i++)
            {
                best = MathF.Min(best, DistanceToSegment(px, pz, path[i].x, path[i].z, path[i + 1].x, path[i + 1].z));
            }

            return best;
        }

        /// <summary>The number of the line nearest the point within <paramref name="reach"/> metres, or 0 for none.</summary>
        public static int Nearest(IEnumerable<(int number, IReadOnlyList<(float x, float z)> path)> lines, float px, float pz, float reach)
        {
            int found = 0;
            float best = reach;
            foreach ((int number, IReadOnlyList<(float x, float z)> path) in lines)
            {
                float d = DistanceToPath(px, pz, path);
                if (d <= reach && (found == 0 || d < best || (d == best && number < found)))
                {
                    best = d;
                    found = number;
                }
            }

            return found;
        }
    }

    /// <summary>
    /// A line of the kinds that have no road or rail route (ferry, cable car,
    /// funicular, monorail, helicopter shuttle) as the lines overlay draws it
    /// (issue #829): the points it passes, in order, and the ones that are
    /// stops.
    /// </summary>
    public sealed class MapShape
    {
        /// <summary>Where the line goes, x, y and z.</summary>
        public readonly List<(float x, float y, float z)> Path = new List<(float, float, float)>();

        /// <summary>Its stations, piers or pads, in order.</summary>
        public readonly List<(float x, float y, float z)> Stops = new List<(float, float, float)>();
    }

    /// <summary>
    /// The shapes the lines overlay draws for ferries, cable cars, funiculars,
    /// monorails and helicopter shuttles (issue #829), from the points each
    /// keeps. Pure.
    /// </summary>
    public static class LineMapShapes
    {
        /// <summary>
        /// A line through points of which some are stops (a ferry's route
        /// with its piers, a cable car's towers and stations, a monorail's
        /// beam). Points on top of the one before are left out.
        /// </summary>
        public static MapShape Chain(IReadOnlyList<(float x, float y, float z, bool stop)> points)
        {
            var shape = new MapShape();
            if (points == null)
            {
                return shape;
            }

            foreach ((float x, float y, float z, bool stop) in points)
            {
                if (shape.Path.Count > 0)
                {
                    (float lx, float ly, float lz) = shape.Path[shape.Path.Count - 1];
                    if (Math.Abs(lx - x) < 0.01f && Math.Abs(lz - z) < 0.01f)
                    {
                        // The same place again: it can still be a stop.
                        if (stop && (shape.Stops.Count == 0 || shape.Stops[shape.Stops.Count - 1] != (lx, ly, lz)))
                        {
                            shape.Stops.Add((lx, ly, lz));
                        }

                        continue;
                    }
                }

                shape.Path.Add((x, y, z));
                if (stop)
                {
                    shape.Stops.Add((x, y, z));
                }
            }

            return shape;
        }

        /// <summary>A line of two stops joined straight (a funicular's stations, a helicopter shuttle's pads).</summary>
        public static MapShape Between((float x, float y, float z) from, (float x, float y, float z) to)
        {
            var shape = new MapShape();
            shape.Path.Add(from);
            shape.Path.Add(to);
            shape.Stops.Add(from);
            shape.Stops.Add(to);
            return shape;
        }

        /// <summary>The line's points as x and z pairs, for picking it by a click.</summary>
        public static List<(float x, float z)> Ground(MapShape shape)
        {
            var list = new List<(float x, float z)>();
            if (shape != null)
            {
                foreach (var p in shape.Path) list.Add((p.x, p.z));
            }

            return list;
        }

        /// <summary>
        /// The line nearest a point among several kinds' (kind, number, path),
        /// within reach; ties go to the lower kind, then the lower number.
        /// Found is false when none is near.
        /// </summary>
        public static bool Nearest(IEnumerable<(NamedLineKind kind, int number, IReadOnlyList<(float x, float z)> path)> lines, float px, float pz, float reach,
            out NamedLineKind kind, out int number)
        {
            kind = NamedLineKind.Transit;
            number = 0;
            float best = reach;
            bool found = false;
            foreach ((NamedLineKind k, int n, IReadOnlyList<(float x, float z)> path) in lines)
            {
                float d = LinePicking.DistanceToPath(px, pz, path);
                if (d > reach)
                {
                    continue;
                }

                bool better = !found || d < best || (d == best && (k < kind || (k == kind && n < number)));
                if (better)
                {
                    best = d;
                    kind = k;
                    number = n;
                    found = true;
                }
            }

            return found;
        }
    }
    /// <summary>
    /// One leg of a line as the ridership map shows it (#674): riders a day (real
    /// trips), the calls that ran it, those that left above comfort load, those
    /// left behind because it was full, and the highest load against the comfort
    /// places it was measured against.
    /// </summary>
    public readonly struct LegRidership
    {
        public readonly long Riders;
        public readonly int Calls;
        public readonly int Crowded;
        public readonly long LeftBehind;
        public readonly int PeakLoad;
        public readonly int PeakComfort;

        public LegRidership(long riders, int calls, int crowded, long leftBehind, int peakLoad, int peakComfort)
        {
            Riders = riders;
            Calls = calls;
            Crowded = crowded;
            LeftBehind = leftBehind;
            PeakLoad = peakLoad;
            PeakComfort = peakComfort;
        }

        /// <summary>How crowded, 0 to 2 (<see cref="Ridership.Crowding"/>).</summary>
        public float Crowding => Ridership.Crowding(Calls, Crowded, Riders, LeftBehind);
    }

    /// <summary>
    /// The ridership map's arithmetic (#674), pure: a leg's riders a day, how
    /// wide it is drawn and how crowded it was.
    /// </summary>
    public static class Ridership
    {
        /// <summary>Half the calls above comfort load paints a leg fully amber.</summary>
        public const float AmberShare = 0.5f;

        /// <summary>One rider in twenty left behind paints a leg fully red.</summary>
        public const float RedShare = 0.05f;

        /// <summary>The colour steps a leg is drawn in: the line's own, half way to amber, amber, half way to red, red.</summary>
        public const int Steps = 5;

        /// <summary>
        /// The legs of a line's day as real trips, or null when the day's legs were counted
        /// over other stops than the line has now (<paramref name="layout"/>) or not at all.
        /// </summary>
        public static LegRidership[] Legs(LineDayStats day, int layout, int tripsPerRider)
        {
            if (day == null || day.LegCount == 0 || day.LegLayout != layout)
            {
                return null;
            }

            int k = Math.Max(1, tripsPerRider);
            var legs = new LegRidership[day.LegCount];
            for (int i = 0; i < legs.Length; i++)
            {
                legs[i] = new LegRidership((long)day.LegRiders[i] * k, day.LegCalls[i], day.LegCrowded[i], (long)day.LegLeftBehind[i] * k,
                    day.LegPeakLoad[i], day.LegPeakComfort[i]);
            }

            return legs;
        }

        /// <summary>
        /// How crowded a leg ran, 0 to 2: up to 1 as more calls left above comfort load
        /// (<see cref="AmberShare"/> of them is 1), then up to 2 as riders were left behind
        /// (<see cref="RedShare"/> of the riders is 2). Any left behind counts as at least 1.
        /// </summary>
        public static float Crowding(int calls, int crowded, long riders, long leftBehind)
        {
            float amber = calls <= 0 ? 0f : Math.Min(1f, crowded / (float)calls / AmberShare);
            if (leftBehind <= 0)
            {
                return amber;
            }

            float red = Math.Min(1f, leftBehind / (float)Math.Max(1L, riders + leftBehind) / RedShare);
            return 1f + red;
        }

        /// <summary>The colour step of a crowding (0 the line's own colour, <see cref="Steps"/> - 1 red).</summary>
        public static int Step(float crowding)
        {
            int step = (int)Math.Round(Math.Clamp(crowding, 0f, 2f) * 2f, MidpointRounding.AwayFromZero);
            return Math.Clamp(step, 0, Steps - 1);
        }

        /// <summary>
        /// A leg's colour at a step, 0xRRGGBB: from the line's own colour through amber to red.
        /// </summary>
        public static int Colour(int lineColour, int step, int amber, int red)
        {
            switch (Math.Clamp(step, 0, Steps - 1))
            {
                case 0: return lineColour & 0xFFFFFF;
                case 1: return Mix(lineColour, amber, 0.5f);
                case 2: return amber & 0xFFFFFF;
                case 3: return Mix(amber, red, 0.5f);
                default: return red & 0xFFFFFF;
            }
        }

        static int Mix(int a, int b, float t)
        {
            int Channel(int shift) => (int)Math.Round(((a >> shift) & 0xFF) * (1f - t) + ((b >> shift) & 0xFF) * t);
            return (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
        }

        /// <summary>
        /// Half the width a leg is drawn at, metres: <paramref name="thinnest"/> for a leg nobody rode,
        /// growing with its riders a day to <paramref name="widest"/> for the busiest leg on the map
        /// (<paramref name="busiest"/>), by the square root, so quiet legs still read.
        /// </summary>
        public static float HalfWidth(long riders, long busiest, float thinnest, float widest)
        {
            if (riders <= 0 || busiest <= 0)
            {
                return thinnest;
            }

            float t = (float)Math.Sqrt(Math.Min(1.0, riders / (double)busiest));
            return thinnest + (widest - thinnest) * t;
        }
    }

    /// <summary>
    /// Lines sharing a street drawn side by side (#674), not on top of each other:
    /// each piece of a line's path is matched with other lines' pieces on the same
    /// stretch (the same few metres, the same heading either way), and the lines
    /// there are spread across it in number order, each as wide as it is drawn.
    /// Pure.
    /// </summary>
    public static class SharedStreets
    {
        /// <summary>Pieces whose middles fall in the same square of this size, metres, share a stretch.</summary>
        public const float Cell = 8f;

        /// <summary>Headings are matched in steps of this many degrees, either way along the street.</summary>
        public const int HeadingStep = 15;

        /// <summary>Gap between lines side by side, metres.</summary>
        public const float Gap = 0.4f;

        /// <summary>
        /// For each line (its paths as x, z points, and per piece the half width it is drawn at),
        /// the offset of each piece across the street, as an x, z shift. A piece no other line
        /// shares is not shifted. Lines are taken in the order given; give them in number order.
        /// </summary>
        public static List<(float dx, float dz)[]> Offsets(IReadOnlyList<(IReadOnlyList<(float x, float z)> path, IReadOnlyList<float> halfWidths)> lines)
        {
            var result = new List<(float dx, float dz)[]>(lines?.Count ?? 0);
            if (lines == null)
            {
                return result;
            }

            // Who is on each stretch, in line order, and how wide each is there.
            var stretches = new Dictionary<(int, int, int), List<(int line, float half)>>();
            var keys = new List<(int, int, int)[]>(lines.Count);
            for (int l = 0; l < lines.Count; l++)
            {
                IReadOnlyList<(float x, float z)> path = lines[l].path;
                int pieces = Math.Max(0, (path?.Count ?? 0) - 1);
                var lineKeys = new (int, int, int)[pieces];
                for (int k = 0; k < pieces; k++)
                {
                    if (!TryKey(path[k], path[k + 1], out lineKeys[k]))
                    {
                        lineKeys[k] = (int.MinValue, 0, 0);
                        continue;
                    }

                    float half = HalfAt(lines[l].halfWidths, k);
                    if (!stretches.TryGetValue(lineKeys[k], out List<(int line, float half)> there))
                    {
                        stretches[lineKeys[k]] = there = new List<(int, float)>();
                    }

                    int at = there.FindIndex(e => e.line == l);
                    if (at < 0) there.Add((l, half));
                    else if (half > there[at].half) there[at] = (l, half);
                }

                keys.Add(lineKeys);
            }

            for (int l = 0; l < lines.Count; l++)
            {
                IReadOnlyList<(float x, float z)> path = lines[l].path;
                var offsets = new (float dx, float dz)[keys[l].Length];
                for (int k = 0; k < offsets.Length; k++)
                {
                    if (keys[l][k].Item1 == int.MinValue || !stretches.TryGetValue(keys[l][k], out List<(int line, float half)> there) || there.Count < 2)
                    {
                        continue;
                    }

                    float total = Gap * (there.Count - 1), before = 0f, mine = 0f;
                    foreach ((int line, float half) e in there) total += 2f * e.half;
                    foreach ((int line, float half) e in there)
                    {
                        if (e.line == l)
                        {
                            mine = e.half;
                            break;
                        }

                        before += 2f * e.half + Gap;
                    }

                    float across = -total * 0.5f + before + mine;

                    // Across the piece, to the left of the street's heading taken one way (the same whichever way the piece runs).
                    float ux = path[k + 1].x - path[k].x, uz = path[k + 1].z - path[k].z;
                    float length = (float)Math.Sqrt(ux * ux + uz * uz);
                    ux /= length;
                    uz /= length;
                    if (uz < 0f || (uz == 0f && ux < 0f))
                    {
                        ux = -ux;
                        uz = -uz;
                    }

                    offsets[k] = (-uz * across, ux * across);
                }

                result.Add(offsets);
            }

            return result;
        }

        static float HalfAt(IReadOnlyList<float> halfWidths, int piece)
        {
            if (halfWidths == null || halfWidths.Count == 0) return 1f;
            return halfWidths[Math.Min(piece, halfWidths.Count - 1)];
        }

        /// <summary>The stretch a piece lies on: the square its middle is in and its heading, either way; false for a piece of no length.</summary>
        static bool TryKey((float x, float z) a, (float x, float z) b, out (int, int, int) key)
        {
            key = default;
            float dx = b.x - a.x, dz = b.z - a.z;
            if (dx * dx + dz * dz < 0.01f)
            {
                return false;
            }

            double degrees = Math.Atan2(dz, dx) * 180.0 / Math.PI;
            if (degrees < 0) degrees += 180.0;
            if (degrees >= 180.0) degrees -= 180.0;
            int bucket = Math.Min(180 / HeadingStep - 1, (int)(degrees / HeadingStep));
            key = ((int)Math.Floor((a.x + b.x) * 0.5f / Cell), (int)Math.Floor((a.z + b.z) * 0.5f / Cell), bucket);
            return true;
        }
    }
}
