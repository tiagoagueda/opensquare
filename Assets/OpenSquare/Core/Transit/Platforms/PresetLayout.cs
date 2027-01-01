using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// Where a station preset is put down (#1381): its middle on the map, its heading (degrees clockwise from north: the
    /// file's north turned this far) and whether it is mirrored across its north–south line first, as a copy is. A
    /// preset that fits onto track (<see cref="OnTrack"/>) takes the track's heading under the cursor, so the file's
    /// north–south line, where its platforms' track runs, lies along the track. Unity-free.
    /// </summary>
    public readonly struct PresetPose
    {
        public readonly float X, Z;
        public readonly float Heading;
        public readonly bool Mirrored;

        public PresetPose(float x, float z, float heading, bool mirrored)
        {
            X = x;
            Z = z;
            Heading = Wrap(heading);
            Mirrored = mirrored;
        }

        /// <summary>A point of the file (metres east and north of its middle) on the map.</summary>
        public float2 Apply(float lx, float lz)
        {
            if (Mirrored) lx = -lx;
            double t = Heading * Math.PI / 180.0;
            float cos = (float)Math.Cos(t), sin = (float)Math.Sin(t);
            return new float2(X + lx * cos + lz * sin, Z - lx * sin + lz * cos);
        }

        /// <summary>A heading of the file, degrees clockwise from north, on the map.</summary>
        public float Yaw(float localDegrees) => Wrap((Mirrored ? -localDegrees : localDegrees) + Heading);

        /// <summary>A point of the map in the file's frame: <see cref="Apply"/> the other way round (#1523).</summary>
        public float2 Local(float2 map)
        {
            double t = Heading * Math.PI / 180.0;
            float cos = (float)Math.Cos(t), sin = (float)Math.Sin(t);
            float dx = map.x - X, dz = map.y - Z;
            float lx = dx * cos - dz * sin;
            return new float2(Mirrored ? -lx : lx, dx * sin + dz * cos);
        }

        /// <summary>A heading of the map in the file's frame: <see cref="Yaw"/> the other way round.</summary>
        public float LocalYaw(float mapDegrees) => Wrap((Mirrored ? -1f : 1f) * (mapDegrees - Heading));

        /// <summary>A side of the file's (+1 right, −1 left of a line's direction) on the map: mirroring swaps them.</summary>
        public int Side(int side) => (Mirrored ? -1 : 1) * (side < 0 ? -1 : 1);

        /// <summary>
        /// The pose of a preset fitted onto <paramref name="curve"/> near <paramref name="cursor"/>: on the curve's nearest
        /// point, along its direction, the way nearer <paramref name="wantedHeading"/> (the player's turn: a half turn
        /// puts the preset the other way along the track).
        /// </summary>
        public static PresetPose OnTrack(in Bezier3 curve, float3 cursor, float wantedHeading, bool mirrored)
        {
            float t = curve.ClosestT(cursor);
            float3 p = curve.Position(t);
            float3 d = curve.Direction(t);
            float heading = math.lengthsq(d.xz) > 1e-8f ? math.degrees(math.atan2(d.x, d.z)) : wantedHeading;
            if (math.abs(Difference(heading, wantedHeading)) > 90f) heading += 180f;
            return new PresetPose(p.x, p.z, heading, mirrored);
        }

        /// <summary>Signed difference b − a of two headings, degrees, in (−180, 180].</summary>
        public static float Difference(float a, float b)
        {
            float d = Wrap(b - a);
            return d > 180f ? d - 360f : d;
        }

        public static float Wrap(float degrees)
        {
            float d = degrees % 360f;
            if (d < 0f) d += 360f;
            return d >= 360f ? 0f : d;
        }
    }

    /// <summary>
    /// How a preset's platforms and parts meet the track they are fitted to (#1381): the stretch along the segment and
    /// the side, and where a part placed relative to a platform stands. Unity-free, tested in .NET (<c>StationPresetTests</c>).
    /// </summary>
    public static class PresetFit
    {
        /// <summary>How far from a platform's track line a segment may lie and still take it, metres.</summary>
        public const float SnapRadius = 8f;

        /// <summary>
        /// A platform whose ends lie <paramref name="metresA"/> and <paramref name="metresB"/> along its segment, on
        /// <paramref name="side"/> of the line from A to B: its stretch (from &lt; to) and its side of the segment's own
        /// direction; <paramref name="reversed"/> when A to B runs against the segment.
        /// </summary>
        public static void Span(float metresA, float metresB, int side, out float from, out float to, out int segmentSide, out bool reversed)
        {
            reversed = metresB < metresA;
            from = math.min(metresA, metresB);
            to = math.max(metresA, metresB);
            segmentSide = (reversed ? -1 : 1) * (side < 0 ? -1 : 1);
        }

        /// <summary>Metres along a platform from its A end (<paramref name="fromA"/>) as metres along its segment.</summary>
        public static float OnSegment(float fromA, float from, float to, bool reversed) =>
            math.clamp(reversed ? to - fromA : from + fromA, from, to);

        /// <summary>The point <paramref name="distance"/> metres along a polyline (clamped to its ends) and its direction across the ground.</summary>
        public static bool OnLine(IReadOnlyList<float3> line, float distance, out float3 point, out float2 direction)
        {
            point = float3.zero;
            direction = new float2(0f, 1f);
            if (line == null || line.Count == 0) return false;
            if (line.Count == 1)
            {
                point = line[0];
                return true;
            }

            float left = math.max(0f, distance);
            for (int i = 0; i + 1 < line.Count; i++)
            {
                float3 a = line[i], b = line[i + 1];
                float step = math.distance(a.xz, b.xz);
                if (step < 1e-5f) continue;
                direction = (b.xz - a.xz) / step;
                if (left <= step || i + 2 == line.Count)
                {
                    point = math.lerp(a, b, math.saturate(left / step));
                    return true;
                }

                left -= step;
            }

            point = line[line.Count - 1];
            return true;
        }

        /// <summary>
        /// Where a point stands beside a polyline (#1523), <see cref="OnLine"/> and <see cref="Beside"/> the other way round: the
        /// metres along it of its nearest point, and how far beyond it to <paramref name="side"/> (+1 right, −1 left). False for no line.
        /// </summary>
        public static bool Project(IReadOnlyList<float3> line, int side, float3 point, out float along, out float outward)
        {
            along = outward = 0f;
            float best = float.MaxValue, before = 0f;
            for (int i = 0; line != null && i + 1 < line.Count; i++)
            {
                float2 a = line[i].xz, ab = line[i + 1].xz - a;
                float step = math.length(ab);
                if (step < 1e-5f) continue;
                float2 direction = ab / step;
                float s = math.clamp(math.dot(point.xz - a, direction), 0f, step);
                float2 off = point.xz - (a + direction * s);
                float gap = math.length(off);
                if (gap < best - 1e-4f)
                {
                    best = gap;
                    along = before + s;
                    outward = math.dot(off, Right(direction)) * (side < 0 ? -1 : 1);
                }

                before += step;
            }

            return best < float.MaxValue;
        }

        /// <summary>Right of a direction across the ground (x east, z north).</summary>
        public static float2 Right(float2 direction) => new float2(direction.y, -direction.x);

        /// <summary>Heading of a direction across the ground, radians clockwise from north (as a facility's or a part's yaw).</summary>
        public static float Yaw(float2 direction) => math.atan2(direction.x, direction.y);

        /// <summary>
        /// Where a part placed relative to a platform stands: <paramref name="outward"/> metres beyond the point
        /// <paramref name="back"/> on the platform's back edge (the edge away from the track), across the ground away from
        /// the track (<paramref name="away"/>, a unit vector); its yaw, radians, is the outward direction turned
        /// <paramref name="yawDegrees"/> clockwise.
        /// </summary>
        public static (float3 position, float yaw) Beside(float3 back, float2 away, float outward, float yawDegrees) =>
            (new float3(back.x + away.x * outward, back.y, back.z + away.y * outward), Yaw(away) + math.radians(yawDegrees));

        /// <summary>Whether a part of this kind stands on the ground, not at the platform's level: buildings, street entrances, units, a vacuum plant.</summary>
        public static bool StandsOnGround(StationPartKind kind) =>
            StationPartKinds.IsUnit(kind) || kind == StationPartKind.Building || kind == StationPartKind.StreetEntrance || kind == StationPartKind.StreetEntranceStairs
            || kind == StationPartKind.VacuumPlant;

        /// <summary>The width a platform of a preset is built at: its own, or for 0 the region's preferred width for the track's kind and speed (X1).</summary>
        public static float Width(float requested, PlatformKind kind, float speedKmh, PlatformRules rules = null)
        {
            if (requested > 0f) return requested;
            Limit limit = (rules ?? PlatformRules.Current).WidthLimit(kind, island: false, speedKmh);
            float w = math.max(limit.Preferred, limit.Hard);
            return float.IsInfinity(w) || float.IsNaN(w) || w <= 0f ? 3.5f : (float)Math.Ceiling(w * 4f) / 4f;
        }
    }

    /// <summary>
    /// The ways a preset gets between its building at the street and platforms that are not on the ground (#1513, #1708).
    /// On the ground the vacuum-tube station's hall and the station building of the ordinary, main and high-speed stations
    /// open straight onto their platform; with the track in a tunnel (for the building, on a viaduct too) the same preset
    /// gets two escalators, which are its two separate ways out (B3), and a lift (B2) instead, priced as parts (X3). The
    /// platforms beyond the tracks are reached by the preset's own crossing, moved to the level the track asks for: a
    /// concourse over the platforms in the station box, or one over the tracks of a viaduct. One preset for the player
    /// everywhere. Unity-free.
    /// </summary>
    public static class PresetHallWays
    {
        /// <summary>The least width of a moved crossing, m: the lift stands at its middle, the stairs end at its two edges.</summary>
        public const float CrossingWidth = 12f;

        /// <summary>What of a preset's part this needs: its kind, level, platform (−1: none), whether it is placed by its platform, and links. <see cref="For"/> changes them.</summary>
        public sealed class Part
        {
            public StationPartKind Kind;
            public int Level;
            public int Platform = -1;
            public bool Relative;
            public List<int> LinkPlatforms = new List<int>();
            public List<int> LinkParts = new List<int>();

            /// <summary>A crossing moved to the level its track asks for: <see cref="Kind"/> and <see cref="Level"/> are its new ones.</summary>
            public bool Moved;

            /// <summary>For a way up or down to a moved crossing: which part that is (−1: none), and which way it leads, as <see cref="Way.Toward"/>.</summary>
            public int Crossing = -1;
            public int Toward;
        }

        /// <summary>One way added: from <see cref="Platform"/> to part <see cref="Hall"/>, the building or a moved crossing.</summary>
        public readonly struct Way
        {
            public readonly StationPartKind Kind;
            public readonly int Platform, Hall;

            /// <summary>Which way along the platform it leads from its foot: +1 from the A end to the B end, −1 back, 0 for a lift.</summary>
            public readonly int Toward;

            public Way(StationPartKind kind, int platform, int hall, int toward)
            {
                Kind = kind;
                Platform = platform;
                Hall = hall;
                Toward = toward;
            }
        }

        /// <summary>
        /// The ways to add with each platform at its <paramref name="level"/>: for each platform off the ground that people
        /// reached by walking straight in from a building at the street (linked to it, or through an airlock or another
        /// part that is no way up), those links are taken off and the ways returned instead. A platform that has a way of
        /// its own to the building keeps it and gets none. A crossing at such a platform is moved, and every platform it
        /// joins gets a lift to it and the escape ways it lacks.
        /// </summary>
        public static List<Way> For(IReadOnlyList<Part> parts, Func<int, StationLevel> level, int platforms)
        {
            var ways = new List<Way>();
            var served = new HashSet<int>();
            for (int h = 0; h < parts.Count; h++)
            {
                Part hall = parts[h];
                if (hall.Level != 0 || (hall.Kind != StationPartKind.UnitConcourseHall && hall.Kind != StationPartKind.UnitFacade)) continue;
                for (int p = 0; p < platforms; p++)
                {
                    StationLevel at = level(p);
                    if (at == StationLevel.Surface || (hall.Kind == StationPartKind.UnitConcourseHall && at != StationLevel.Underground)) continue;
                    bool straight = hall.LinkPlatforms.Remove(p), way = false;
                    for (int i = 0; i < parts.Count; i++)
                    {
                        Part part = parts[i];
                        if (i == h || !(part.LinkParts.Contains(h) || hall.LinkParts.Contains(i))) continue;
                        if (part.Platform != p && !part.LinkPlatforms.Contains(p)) continue;
                        if (StationPartChecks.IsVertical(part.Kind))
                        {
                            way = true;
                            continue;
                        }

                        straight = true;
                        part.LinkParts.Remove(h);
                        hall.LinkParts.Remove(i);
                    }

                    if (!straight || way) continue;
                    served.Add(p);
                    ways.Add(new Way(StationPartKind.Escalator, p, h, 1));
                    ways.Add(new Way(StationPartKind.Escalator, p, h, -1));
                    ways.Add(new Way(StationPartKind.Lift, p, h, 0));
                }
            }

            for (int c = 0; c < parts.Count; c++)
            {
                Part crossing = parts[c];
                bool across = crossing.Kind == StationPartKind.Underpass || crossing.Kind == StationPartKind.Footbridge || crossing.Kind == StationPartKind.ConcourseOverTracks;
                if (!across || !crossing.Relative || crossing.Platform < 0 || crossing.Platform >= platforms) continue;
                if (served.Contains(crossing.Platform) || crossing.LinkPlatforms.Exists(served.Contains)) Move(parts, c, level(crossing.Platform) == StationLevel.Underground, platforms, ways);
            }

            return ways;
        }

        /// <summary>Moves crossing <paramref name="c"/> over the tracks, inside the station box in a tunnel, and gives each platform it joins the ways to it that it lacks: a hall has no stairs of its own, as an underpass drawn by hand does.</summary>
        static void Move(IReadOnlyList<Part> parts, int c, bool tunnel, int platforms, List<Way> ways)
        {
            Part crossing = parts[c];
            crossing.Moved = true;
            crossing.Kind = tunnel ? StationPartKind.Concourse : StationPartKind.ConcourseOverTracks;
            crossing.Level = tunnel ? -1 : 1;
            for (int p = 0; p < platforms; p++)
            {
                bool joined = crossing.LinkPlatforms.Remove(p) || crossing.Platform == p, lift = false;
                int climbs = 0;
                StationPartKind kind = StationPartKind.Escalator;
                for (int i = 0; i < parts.Count; i++)
                {
                    Part part = parts[i];
                    if (!StationPartChecks.IsVertical(part.Kind) || !(part.LinkParts.Contains(c) || crossing.LinkParts.Contains(i))) continue;
                    if (part.Platform != p && !part.LinkPlatforms.Contains(p)) continue;
                    joined = true;
                    part.Crossing = c;
                    if (part.Kind == StationPartKind.Lift)
                    {
                        lift = true;
                        continue;
                    }

                    kind = part.Kind;
                    part.Toward = climbs++ % 2 == 0 ? 1 : -1;
                }

                if (!joined) continue;
                // Two in a tunnel: the platform beyond the tracks has no other way out in a fire (B3).
                for (; climbs < (tunnel ? 2 : 1); climbs++) ways.Add(new Way(kind, p, c, climbs % 2 == 0 ? 1 : -1));
                if (!lift) ways.Add(new Way(StationPartKind.Lift, p, c, 0));
            }
        }

        /// <summary>
        /// Where a way of <paramref name="length"/> m between a platform and its building stands, lying along the platform:
        /// its middle, m from the platform's A end (<paramref name="along"/>), and m behind the back edge
        /// (<paramref name="behind"/>). The building's middle is <paramref name="hallAt"/> m along and it takes
        /// <paramref name="hallWidth"/> m of the platform's length. From a tunnel the two escalators come up side by side at
        /// the building's middle or, deep down, as far as its other end; from a viaduct they come down to its two ends, or
        /// further in when they are long, clear of the lift. False when one is too long for that: it cannot have its one end
        /// at the platform and its other in the building.
        /// </summary>
        public static bool AtBuilding(int toward, bool tunnel, float length, float hallAt, float hallWidth, float platformLength, out float along, out float behind)
        {
            behind = !tunnel ? 1.1f : toward > 0 ? 2f : toward < 0 ? 5f : 8f;
            along = hallAt;
            if (toward == 0) return true;
            // Measured from the platform's end that its foot is nearer: the building's middle, and how near and far it may end.
            float middle = toward > 0 ? hallAt : platformLength - hallAt;
            float half = hallWidth * 0.5f, lift = StationPartChecks.Footprint(StationPartKind.Lift, 0f).length * 0.5f + 0.5f;
            float near = tunnel ? middle : middle - half;
            float far = tunnel ? middle + half : math.max(near, middle - lift);
            float at = math.clamp(length, near, far) - length * 0.5f;
            along = toward > 0 ? at : platformLength - at;
            return length <= far + 0.01f;
        }

        /// <summary>Where a way of <paramref name="length"/> m to a moved crossing stands, m from the platform's A end to its middle: it ends at the crossing's edge, a lift stands at the crossing's middle; kept on the platform.</summary>
        public static float AtCrossing(int toward, float length, float crossingAt, float crossingWidth, float platformLength)
        {
            float half = math.min(length, platformLength) * 0.5f;
            return math.clamp(crossingAt - toward * (crossingWidth + length) * 0.5f, half, platformLength - half);
        }

        /// <summary>The yaw of a part lying along its platform and leading <paramref name="toward"/>, degrees from the platform's outward direction, for a platform on <paramref name="side"/> of its line from A to B.</summary>
        public static float YawAlong(int toward, int side) => (side < 0 ? 90f : -90f) * (toward < 0 ? -1f : 1f);

        public static readonly string OutOfReach = Translations.Mark("The track is too far below or above the street here for this station's escalators.");
    }

    /// <summary>
    /// What a preset costs (#1381, X3): the sum of its parts, priced as the station tool prices each, so putting one down
    /// and drawing the same platforms and parts cost the same, and an old station converted to one takes this value.
    /// Never a throat (X4). Unity-free.
    /// </summary>
    public static class PresetPricing
    {
        /// <summary>The cost key a pre-modelled unit is priced under per m² of its footprint: a hall as a concourse, a shed or canopy as a canopy, the rest as a building.</summary>
        public static string UnitCostKey(StationPartKind kind) => kind switch
        {
            StationPartKind.UnitConcourseHall => StationPartKeys.Concourse,
            StationPartKind.UnitTrainShed => StationPartKeys.Canopy,
            StationPartKind.UnitCanopy => StationPartKeys.Canopy,
            _ => StationPartKeys.Building,
        };

        /// <summary>
        /// A part's price, cents: its cost key with its length, footprint area and rise (each table row uses the measures it
        /// has: stairs their rise, a canopy its area, an underpass its length). A size of 0 takes the table's footprint.
        /// A unit is priced by its footprint (<see cref="UnitCostKey"/>).
        /// </summary>
        public static long PartCents(StationPartKind kind, float length, float width, float rise, PriceFactors factors = null, StationPartCosts costs = null)
        {
            costs ??= StationPartCosts.Current;
            string key = StationPartKinds.CostKey(kind) ?? (StationPartKinds.IsUnit(kind) ? UnitCostKey(kind) : null);
            if (key == null || !costs.Has(key)) return 0;
            PartCost c = costs.Part(key);
            float l = length > 0f ? length : c.Length, w = width > 0f ? width : c.Width;
            return StationPricing.PartCents(key, new PartMeasure(length: l, area: l * w, rise: rise), 0, factors, costs);
        }

        /// <summary>A platform of <paramref name="kind"/>'s edge and deck, cents, by its height (<see cref="StationPricing.PlatformCents(PlatformKind, float, float, int, StationLevel, PriceFactors, StationPartCosts, PlatformRules)"/> on the ground); what carries it is its offer's (<see cref="ShareStructures"/>).</summary>
        public static long PlatformCents(PlatformKind kind, float length, float width, int heightMm, PriceFactors factors = null, StationPartCosts costs = null, PlatformRules rules = null) =>
            StationPricing.PlatformCents(kind, length, width, heightMm, StationLevel.Surface, factors, costs, rules);

        /// <summary>
        /// Shares what a preset's offers (#1537, <see cref="PlatformOffers.For"/>) have in common: platforms of one stretch
        /// of track (<c>group</c>) that each bring a box, or each a cavern, get one between them, as long as the longest and
        /// as wide as they are together, with one set of systems (X6). Its price, upkeep and ground dug are split over them
        /// by what each would have cost alone, so the platforms' prices still add up to the preset's (X3). A widened deck
        /// and a cutting are each platform's own.
        /// </summary>
        public static void ShareStructures(IReadOnlyList<(long group, PlatformPlan plan, PlatformOffer offer)> platforms,
            PriceFactors factors = null, StationPartCosts costs = null, PlatformRules rules = null)
        {
            costs ??= StationPartCosts.Current;
            var done = new HashSet<int>();
            for (int i = 0; i < platforms.Count; i++)
            {
                PlatformCarrier carrier = platforms[i].offer.Carrier;
                if (PlatformOffers.LevelOf(carrier) != StationLevel.Underground || !done.Add(i)) continue;
                var sharing = new List<int> { i };
                for (int j = i + 1; j < platforms.Count; j++)
                {
                    if (platforms[j].group == platforms[i].group && platforms[j].offer.Carrier == carrier && done.Add(j)) sharing.Add(j);
                }

                if (sharing.Count < 2) continue;
                float length = 0f, width = 0f;
                long alone = 0;
                foreach (int k in sharing)
                {
                    PlatformPlan p = platforms[k].plan;
                    length = math.max(length, p.Length);
                    width += PlatformDrawing.MeanWidth(p.Length, p.Width, p.EndWidth);
                    alone += platforms[k].offer.StructureCents;
                }

                float volume = StationBox.For(platforms[i].plan.Kind, length, width, rules).VolumeM3;
                PartCost dug = costs.Part(carrier == PlatformCarrier.Cavern ? StationPartKeys.Cavern : StationPartKeys.StationBox), systems = costs.Part(StationPartKeys.StationSystems);
                long digging = dug.PriceCents(new PartMeasure(volume: volume), factors), fitting = systems.PriceCents(new PartMeasure(length: length), factors);
                long cents = digging + fitting, upkeep = dug.UpkeepCentsPerYear(digging, factors) + systems.UpkeepCentsPerYear(fitting, factors);
                long centsLeft = cents, upkeepLeft = upkeep;
                for (int n = 0; n < sharing.Count; n++)
                {
                    PlatformOffer offer = platforms[sharing[n]].offer;
                    bool last = n == sharing.Count - 1;
                    double share = alone > 0 ? offer.StructureCents / (double)alone : 1.0 / sharing.Count;
                    offer.StructureCents = last ? centsLeft : (long)Math.Round(cents * share);
                    offer.StructureUpkeepCentsPerYear = last ? upkeepLeft : (long)Math.Round(upkeep * share);
                    offer.VolumeM3 = (float)(volume * share);
                    centsLeft -= offer.StructureCents;
                    upkeepLeft -= offer.StructureUpkeepCentsPerYear;
                }
            }
        }
    }

    /// <summary>
    /// The shipped presets of today's prebuilt stations (#1381, L5, L6): the five rebuilt types in <c>core.stations</c>
    /// and the old facility type each rebuilds, for "convert to preset" (A4, X3).
    /// </summary>
    public static class StationPresetIds
    {
        public const string Package = "core.stations";

        public const string Ordinary = Package + "/presets/ordinary";
        public const string Main = Package + "/presets/main";
        public const string HighSpeed = Package + "/presets/high-speed";
        public const string Underground = Package + "/presets/underground";
        public const string Tube = Package + "/presets/tube";

        /// <summary>The five, in the order the menu shows them.</summary>
        public static readonly string[] Rebuilt = { Ordinary, Main, HighSpeed, Underground, Tube };

        /// <summary>The preset an old station of facility type <paramref name="typeId"/> converts to, or null when none does.</summary>
        public static string ForFacilityType(string typeId) => typeId switch
        {
            "rail.station" => Ordinary,
            "rail.station.main" => Main,
            "rail.station.highspeed" => HighSpeed,
            "rail.station.underground" => Underground,
            "tube.station" => Tube,
            _ => null,
        };
    }
}
