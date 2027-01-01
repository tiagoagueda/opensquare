using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using Unity.Mathematics;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>Real elevation, before any water is carved into it.</summary>
    public interface IElevation
    {
        float HeightAt(in MapDefinition map, float2 xz);
    }

    /// <summary>A river, canal, stream or ditch: a centre line with a real width, flowing from its first point to its last.</summary>
    public sealed class WaterLine
    {
        /// <summary>The kind of a river bed that is dry but for storms (issue #961): carved as a river's, with no water of its own.</summary>
        public const string WadiKind = "wadi";

        public string Kind;

        /// <summary>True for a bed with no water of its own (<see cref="WadiKind"/>): nothing to draw, sail or pump from.</summary>
        public bool IsDry => Kind == WadiKind;

        /// <summary>Makes it a bed with no water of its own, shallower than a river's; its name and width stay.</summary>
        public void DryOut()
        {
            Kind = WadiKind;
            Depth = math.min(Depth, 1.6f);
        }

        public float2[] Points;
        public float Width;
        public float Depth;

        /// <summary>Water surface height at each point; never rises downstream.</summary>
        public float[] Surface;

        public float4 Bounds;

        /// <summary>Its name in OpenStreetMap, or null (issue #581).</summary>
        public string Name;

        /// <summary>Its mean flow as tagged in OpenStreetMap (<see cref="RiverMap.MeanFromTags"/>), m³/s; NaN when untagged.</summary>
        public double MeanFlowM3s = double.NaN;
    }

    /// <summary>A lake, reservoir, pond or river area: rings filled even-odd, so islands are holes.</summary>
    public sealed class WaterArea
    {
        public string Kind;
        public List<float2[]> Rings = new List<float2[]>();
        public bool Flowing;

        /// <summary>
        /// Tagged as a lake, a reservoir or the like. Untagged water (natural=water alone) is not: rivers are still
        /// drawn so in places.
        /// </summary>
        public bool Lake;
        public float Surface;
        public float4 Bounds;

        /// <summary>Its <c>ele</c> tag, metres above the sea, or NaN.</summary>
        public float Ele = float.NaN;
    }

    /// <summary>
    /// Water from OpenStreetMap, in map coordinates, with water levels worked
    /// out from the elevation data. Everything keeps its real size: a river
    /// tagged 30 m wide is carved 30 m wide.
    /// </summary>
    public sealed class WaterFeatures
    {
        public const string Attribution = "Water: (c) OpenStreetMap contributors, ODbL 1.0.";

        public readonly List<WaterLine> Lines = new List<WaterLine>();
        public readonly List<WaterArea> Areas = new List<WaterArea>();

        /// <summary>
        /// OSM coastlines: the high-water line, land on the left of each way's
        /// direction, sea on the right. Used to sharpen the shore that the
        /// elevation data only knows to about 30 m.
        /// </summary>
        public readonly List<float2[]> Coastlines = new List<float2[]>();

        /// <summary>The inland sea beside the map's coastlines (the Caspian, issue #1820), or null; found by <see cref="ComputeLevels(WaterGround, in MapDefinition)"/>.</summary>
        public InlandSea InlandSea;

        /// <summary>Mean sea level and the highest tide above it, set before filling tiles.</summary>
        public float SeaLevel;
        public float TideRise = -1f;

        /// <summary>How far either side of a coastline it reshapes the ground, in metres.</summary>
        public const float CoastReach = 40f;

        /// <summary>
        /// Lines narrower than this are drawn as ribbons at their true width
        /// rather than as wet samples, because a 3 m stream falls between the
        /// samples of an 8 m grid.
        /// </summary>
        public static float RibbonBelowWidth(float cellSize) => cellSize * 2f;

        /// <summary>How far from its centre line a line can change the ground (carving plus bank), for cells up to 10 m.</summary>
        static float Reach(WaterLine line) => math.max(line.Width * 0.5f, 7.5f) + BankWidth;

        /// <summary>
        /// Shared rule for one line at one sample, given the distance to its
        /// centre and the water level there. Narrow lines are carved at least a
        /// little wider than a cell so the ground dips under their ribbon.
        /// </summary>
        static void ApplyLine(WaterLine line, float distance, float level, float cellSize,
            ref float ground, ref float surface, ref float nearestWet)
        {
            float half = line.Width * 0.5f;
            float carve = math.max(half, cellSize * 0.75f);
            if (distance > carve + BankWidth)
            {
                return;
            }

            if (distance <= carve)
            {
                // U-shaped bed, deepest in the middle.
                float u = distance / carve;
                ground = math.min(ground, level - line.Depth * (1f - u * u) - 0.1f);
            }
            else
            {
                // Bank: never higher than a gentle slope up from the water.
                ground = math.min(ground, level + 0.3f + (distance - carve) * BankSlope);
            }

            if (distance <= half && !line.IsDry && line.Width >= RibbonBelowWidth(cellSize) && distance < nearestWet)
            {
                nearestWet = distance;
                surface = level;
            }
        }

        /// <summary>Width of a bank sloping down to the water on each side of a line, in metres.</summary>
        public const float BankWidth = 10f;
        const float BankSlope = 0.35f;
        const float AreaDepth = 2f;

        // Defaults where OSM gives no width: typical real widths in metres.
        static readonly Dictionary<string, (float width, float depth)> s_LineDefaults = new Dictionary<string, (float, float)>
        {
            { "river", (25f, 3f) },
            { "canal", (8f, 2f) },
            { "stream", (3f, 0.6f) },
            { "ditch", (1.5f, 0.4f) },
            { "drain", (1.5f, 0.4f) },
        };

        // Water that belongs to buildings and parks, not to the land.
        static readonly HashSet<string> s_SkippedWater = new HashSet<string> { "fountain", "reflecting_pool", "swimming_pool" };

        // ------------------------------------------------------------------ OSM

        // Whether the place's rivers and lakes that are not there all year are dry (issue #1819, SeasonalWater).
        bool m_DryLand;

        /// <summary>Lakes and river beds that are dry ground here, with what covers each: on dry land only.</summary>
        public readonly List<(WaterArea Area, LandCoverKind Cover)> DryAreas = new List<(WaterArea, LandCoverKind)>();

        /// <summary>
        /// OpenStreetMap tags a river's surface and its centre line apart, and the two may disagree on whether it is
        /// there all year. The line decides, as it carries the flow: a river area most of whose lines are dry beds is dry
        /// ground, any other keeps its water. An area without a line, and a lake, goes by its own tags.
        /// </summary>
        void LetLinesDecide()
        {
            bool? DryByLine(WaterArea area)
            {
                if (area.Lake) return null;
                double dry = 0, wet = 0;
                foreach (WaterLine line in Lines)
                {
                    if (line.Kind != "river" && line.Kind != "stream" && !line.IsDry) continue;
                    if (line.Bounds.x > area.Bounds.z || line.Bounds.z < area.Bounds.x || line.Bounds.y > area.Bounds.w || line.Bounds.w < area.Bounds.y) continue;
                    for (int i = 1; i < line.Points.Length; i++)
                    {
                        float2 a = line.Points[i - 1], b = line.Points[i];
                        if (!Inside(area, (a + b) * 0.5f)) continue;
                        if (line.IsDry) dry += math.distance(a, b);
                        else wet += math.distance(a, b);
                    }
                }

                return dry + wet > 0 ? dry > wet : (bool?)null;
            }

            var toDry = new List<WaterArea>();
            foreach (WaterArea area in Areas)
                if (DryByLine(area) == true) toDry.Add(area);
            var toWet = new List<WaterArea>();
            foreach ((WaterArea area, _) in DryAreas)
                if (DryByLine(area) == false) toWet.Add(area);
            foreach (WaterArea area in toDry)
            {
                Areas.Remove(area);
                DryAreas.Add((area, LandCoverKind.Sand));
            }

            foreach (WaterArea area in toWet)
            {
                DryAreas.RemoveAll(d => d.Area == area);
                Areas.Add(area);
            }
        }

        /// <summary>
        /// Reads an OSM XML file with geometry (Overpass "out geom"). On <paramref name="dryLand"/>
        /// what holds water only for a season is dry (<see cref="SeasonalWater"/>).
        /// </summary>
        public static WaterFeatures LoadOsm(string path, in MapDefinition map, bool dryLand = false)
        {
            var features = new WaterFeatures { m_DryLand = dryLand };
            using var stream = File.OpenRead(path);
            using XmlReader xml = XmlReader.Create(stream, new XmlReaderSettings { IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Ignore });

            var tags = new Dictionary<string, string>();
            var current = new List<double2>();
            var members = new List<List<double2>>();
            string element = null;

            while (xml.Read())
            {
                if (xml.NodeType == XmlNodeType.Element)
                {
                    switch (xml.Name)
                    {
                        case "way" when element == null:
                        case "relation" when element == null:
                            element = xml.Name;
                            tags.Clear();
                            current.Clear();
                            members.Clear();
                            if (xml.IsEmptyElement) element = null;
                            break;
                        case "member":
                            current = new List<double2>();
                            if (xml.GetAttribute("type") == "way") members.Add(current);
                            break;
                        case "nd":
                            string lat = xml.GetAttribute("lat"), lon = xml.GetAttribute("lon");
                            // A node that is not a place on Earth is dropped, not trusted (issue #1073): far-off coordinates once hung the sampling and sized the densifying.
                            if (lat != null && lon != null && TryCoordinate(lon, lat, out double2 lonLat))
                            {
                                current.Add(lonLat);
                            }

                            break;
                        case "tag":
                            tags[xml.GetAttribute("k")] = xml.GetAttribute("v");
                            break;
                    }
                }
                else if (xml.NodeType == XmlNodeType.EndElement && xml.Name == element)
                {
                    if (element == "way")
                    {
                        features.AddWay(map, tags, current);
                    }
                    else
                    {
                        features.AddRelation(map, tags, members);
                    }

                    element = null;
                    current = new List<double2>();
                }
            }

            if (dryLand) features.LetLinesDecide();
            return features;
        }

        /// <summary>
        /// Reads a longitude and latitude: finite, longitude within -180..180
        /// and latitude within -90..90 (issue #1073). False for anything else.
        /// </summary>
        public static bool TryCoordinate(string lon, string lat, out double2 lonLat)
        {
            lonLat = default;
            if (!double.TryParse(lon, NumberStyles.Float, CultureInfo.InvariantCulture, out double x) ||
                !double.TryParse(lat, NumberStyles.Float, CultureInfo.InvariantCulture, out double y))
            {
                return false;
            }

            if (double.IsNaN(x) || double.IsNaN(y) || x < -180.0 || x > 180.0 || y < -90.0 || y > 90.0) return false;
            lonLat = new double2(x, y);
            return true;
        }

        static float2 Project(in MapDefinition map, double2 lonLat)
        {
            double z = (lonLat.y - map.CentreLatitude) * GeoElevationSource.MetresPerDegree;
            double x = (lonLat.x - map.CentreLongitude) * GeoElevationSource.MetresPerDegree * Math.Cos(lonLat.y * Math.PI / 180.0);
            return new float2((float)x, (float)z);
        }

        static bool Underground(Dictionary<string, string> tags) =>
            (tags.TryGetValue("tunnel", out string tunnel) && tunnel != "no") ||
            (tags.TryGetValue("covered", out string covered) && covered == "yes") ||
            (tags.TryGetValue("location", out string location) && location == "underground");

        static bool IsAreaTag(Dictionary<string, string> tags, out bool flowing)
        {
            tags.TryGetValue("water", out string water);
            flowing = water == "river" || water == "canal" || water == "stream" ||
                      (tags.TryGetValue("waterway", out string ww) && ww == "riverbank");
            if (water != null && s_SkippedWater.Contains(water))
            {
                return false;
            }

            return (tags.TryGetValue("natural", out string natural) && natural == "water") ||
                   (tags.TryGetValue("waterway", out string waterway) && waterway == "riverbank") ||
                   (tags.TryGetValue("landuse", out string landuse) && (landuse == "reservoir" || landuse == "basin"));
        }

        /// <summary>The water=* values of still water, beside landuse=reservoir and basin.</summary>
        static readonly HashSet<string> s_LakeWater = new HashSet<string> { "lake", "reservoir", "basin", "pond", "lagoon", "oxbow" };

        static bool IsLakeTag(Dictionary<string, string> tags) => tags.TryGetValue("water", out string water)
            ? s_LakeWater.Contains(water)
            : tags.TryGetValue("landuse", out string landuse) && (landuse == "reservoir" || landuse == "basin");

        void AddWay(in MapDefinition map, Dictionary<string, string> tags, List<double2> nodes)
        {
            if (nodes.Count < 2 || Underground(tags))
            {
                return;
            }

            bool closed = nodes.Count > 3 && nodes[0].Equals(nodes[nodes.Count - 1]);
            if (closed && IsAreaTag(tags, out bool flowing))
            {
                var area = new WaterArea { Kind = tags.TryGetValue("water", out string w) ? w : "water", Flowing = flowing, Lake = IsLakeTag(tags), Ele = Elevation(tags) };
                area.Rings.Add(ProjectAll(map, nodes));
                AddArea(area, map, tags);
                return;
            }

            if (tags.TryGetValue("natural", out string coast) && coast == "coastline")
            {
                Coastlines.Add(ProjectAll(map, nodes));
                return;
            }

            if (tags.TryGetValue("waterway", out string kind) && s_LineDefaults.TryGetValue(kind, out var defaults))
            {
                float width = ParseWidth(tags) ?? defaults.width;
                var line = new WaterLine
                {
                    Kind = kind,
                    Points = ProjectAll(map, nodes),
                    Width = math.max(width, 0.5f),
                    Depth = defaults.depth * math.clamp(width / defaults.width, 0.5f, 2f),
                    Name = tags.TryGetValue("name", out string name) ? name : null,
                    MeanFlowM3s = RiverMap.MeanFromTags(tags),   // a real mean flow where it is tagged (#581)
                };
                if (m_DryLand && SeasonalWater.IsDryBed(tags)) line.DryOut();
                line.Bounds = BoundsOf(line.Points, Reach(line));
                if (Overlaps(line.Bounds, map))
                {
                    Lines.Add(line);
                }
            }
        }

        void AddRelation(in MapDefinition map, Dictionary<string, string> tags, List<List<double2>> members)
        {
            if (Underground(tags) || !IsAreaTag(tags, out bool flowing))
            {
                return;
            }

            var area = new WaterArea { Kind = tags.TryGetValue("water", out string w) ? w : "water", Flowing = flowing, Lake = IsLakeTag(tags), Ele = Elevation(tags) };
            foreach (List<double2> ring in JoinRings(members))
            {
                area.Rings.Add(ProjectAll(map, ring));
            }

            if (area.Rings.Count > 0)
            {
                AddArea(area, map, tags);
            }
        }

        static float Elevation(Dictionary<string, string> tags) => tags.TryGetValue("ele", out string ele) ? WaterLevels.ParseElevation(ele) : float.NaN;

        void AddArea(WaterArea area, in MapDefinition map, Dictionary<string, string> tags)
        {
            var points = new List<float2>();
            foreach (float2[] ring in area.Rings) points.AddRange(ring);
            area.Bounds = BoundsOf(points.ToArray(), 0f);
            // Water that is nowhere near the map is of no use, and costs time to sample (issue #1073).
            if (!Overlaps(area.Bounds, map)) return;
            if (m_DryLand && SeasonalWater.CoverOf(tags) is LandCoverKind cover) DryAreas.Add((area, cover)); // its ground is in the land cover
            else Areas.Add(area);
        }

        /// <summary>Joins multipolygon member ways that share end points into closed rings.</summary>
        internal static List<List<double2>> JoinRingsPublic(List<List<double2>> ways) => JoinRings(ways);

        static List<List<double2>> JoinRings(List<List<double2>> ways)
        {
            var open = new List<List<double2>>();
            foreach (List<double2> way in ways)
            {
                if (way.Count >= 2) open.Add(new List<double2>(way));
            }

            var rings = new List<List<double2>>();
            while (open.Count > 0)
            {
                List<double2> ring = open[open.Count - 1];
                open.RemoveAt(open.Count - 1);
                bool grew = true;
                while (!ring[0].Equals(ring[ring.Count - 1]) && grew)
                {
                    grew = false;
                    for (int i = 0; i < open.Count; i++)
                    {
                        List<double2> next = open[i];
                        if (next[0].Equals(ring[ring.Count - 1])) { ring.AddRange(next.GetRange(1, next.Count - 1)); }
                        else if (next[next.Count - 1].Equals(ring[ring.Count - 1])) { next.Reverse(); ring.AddRange(next.GetRange(1, next.Count - 1)); }
                        else continue;
                        open.RemoveAt(i);
                        grew = true;
                        break;
                    }
                }

                if (ring.Count >= 3) rings.Add(ring); // an unclosed ring is closed implicitly by the fill rule
            }

            return rings;
        }

        static float2[] ProjectAll(in MapDefinition map, List<double2> nodes)
        {
            var points = new float2[nodes.Count];
            for (int i = 0; i < nodes.Count; i++) points[i] = Project(map, nodes[i]);
            return points;
        }

        static float? ParseWidth(Dictionary<string, string> tags)
        {
            if (!tags.TryGetValue("width", out string text)) return null;
            text = text.Replace("m", "").Replace(",", ".").Trim();
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float w) && w > 0f && w < 2000f ? w : (float?)null;
        }

        static float4 BoundsOf(float2[] points, float margin)
        {
            float2 min = new float2(float.MaxValue), max = new float2(float.MinValue);
            foreach (float2 p in points) { min = math.min(min, p); max = math.max(max, p); }
            return new float4(min - margin, max + margin);
        }

        static bool Overlaps(float4 b, in MapDefinition map) =>
            b.x <= map.Max.x && b.z >= map.Min.x && b.y <= map.Max.y && b.w >= map.Min.y;

        // ------------------------------------------------------------------ water levels

        /// <summary>
        /// Works out water levels from the elevation: each line's surface follows
        /// the lowest ground along it and never rises downstream; each area sits
        /// at a low percentile of the ground inside it, or follows a river through it.
        /// </summary>
        public void ComputeLevels(IElevation elevation, in MapDefinition map) => ComputeLevels(new WaterGround(elevation, map), map);

        /// <summary>
        /// The same, over ground that knows where the sea reaches: inland water below sea level keeps its level (issue
        /// #1820, <see cref="WaterLevels"/>), and coastlines that are an inland sea's leave <see cref="Coastlines"/>.
        /// </summary>
        public void ComputeLevels(WaterGround land, in MapDefinition map)
        {
            foreach (WaterLine line in new List<WaterLine>(Lines))
            {
                Densify(line, 12f, map);
                int n = line.Points.Length;
                var ground = new float[n];
                var reached = new bool[n];
                for (int i = 0; i < n; i++)
                {
                    ground[i] = land.At(line.Points[i].x, line.Points[i].y);
                    reached[i] = land.Reached(line.Points[i].x, line.Points[i].y);
                }

                line.Surface = new float[n];
                WaterLevels.Flowing(ground, reached, line.Depth * 0.25f, map.SeaLevel, line.Surface);
                ClipToMap(line, map);
            }

            foreach (WaterArea area in Areas)
            {
                // A pond on a hillside is level at its lowest rim, so it never stands above the ground below it (#1117);
                // a big lake keeps the low percentile, which ignores a few pits and the odd tree in a surface model.
                area.Surface = new StillWaterSurvey
                {
                    MinX = area.Bounds.x, MinZ = area.Bounds.y, MaxX = area.Bounds.z, MaxZ = area.Bounds.w,
                    Contains = (x, z) => Inside(area, new float2(x, z)), Shore = ShoreOf(area),
                    Ground = land.At, Reached = land.KnowsSea ? land.Reached : null,
                    CellSize = map.CellSize, SeaLevel = map.SeaLevel, HalfWidth = map.HalfWidth, HalfLength = map.HalfLength,
                    Ele = area.Ele, LowestRim = IsPond(area),
                }.Level();
            }

            if (land.KnowsSea) FindInlandSea(land, map);
        }

        /// <summary>
        /// Adds the outlines of all water surfaces, and the coastlines, to the hash of what a map was built from (issue
        /// #1819), as they reach the map. Call it before <see cref="ComputeLevels(WaterGround, in MapDefinition)"/>.
        /// </summary>
        public void AddOutlines(BuiltData data, in MapDefinition map)
        {
            static float[] Pairs(float2[] line)
            {
                var pairs = new float[line.Length * 2];
                for (int i = 0; i < line.Length; i++) (pairs[2 * i], pairs[2 * i + 1]) = (line[i].x, line[i].y);
                return pairs;
            }

            float2 min = map.Min - CoastReach, max = map.Max + CoastReach;
            var surfaces = new List<(IReadOnlyList<float[]>, bool, bool, float, bool)>();
            foreach (WaterArea area in Areas)
                surfaces.Add((area.Rings.ConvertAll(Pairs), area.Flowing, area.Lake, area.Ele, Inside(area, (min + max) * 0.5f)));
            data.Add(surfaces, min.x, min.y, max.x, max.y);
            data.AddLines(Coastlines.ConvertAll(Pairs), min.x, min.y, max.x, max.y);
        }

        static IEnumerable<(float x, float z)> ShoreOf(WaterArea area)
        {
            foreach (float2[] ring in area.Rings)
                foreach (float2 p in ring) yield return (p.x, p.y);
        }

        /// <summary>Takes the coastlines of an inland sea far below sea level out of <see cref="Coastlines"/>, and finds the water beside them.</summary>
        void FindInlandSea(WaterGround land, in MapDefinition map)
        {
            float2 boxMin = map.Min - CoastReach, boxMax = map.Max + CoastReach;
            var found = new List<(float x, float z, float ground)>();
            var kept = new List<float2[]>();
            foreach (float2[] coast in Coastlines)
            {
                var run = new List<float2>();
                for (int k = 1; k < coast.Length; k++)
                {
                    float2 a = coast[k - 1], b = coast[k];
                    bool inland = ClipToBox(a, b, boxMin, boxMax, out float t0, out float t1);
                    if (inland)
                    {
                        float2 from = math.lerp(a, b, t0), to = math.lerp(a, b, t1);
                        inland = InlandSea.Beside(from.x, from.y, to.x, to.y, land.At, land.Reached, map.SeaLevel, found);
                    }

                    if (!inland)
                    {
                        if (run.Count == 0) run.Add(a);
                        run.Add(b);
                        continue;
                    }

                    if (run.Count > 1) kept.Add(run.ToArray());
                    run.Clear();
                }

                if (run.Count > 1) kept.Add(run.ToArray());
            }

            Coastlines.Clear();
            Coastlines.AddRange(kept);
            InlandSea = InlandSea.Fill(found, map.Width, map.Length, land.At);
        }

        /// <summary>An area no wider than this, metres, is a pond: level at its lowest rim.</summary>
        public const float SmallAreaExtent = WaterPonds.MaxExtent;

        /// <summary>True for a water area that is a pond: still, and no wider than <see cref="SmallAreaExtent"/>.</summary>
        public static bool IsPond(WaterArea area) =>
            !area.Flowing && math.max(area.Bounds.z - area.Bounds.x, area.Bounds.w - area.Bounds.y) < SmallAreaExtent;

        /// <summary>
        /// The ponds with their outlines and levels (call after <see cref="ComputeLevels"/>), to be kept with the map
        /// and drawn to their outline instead of as squares of the water grid (issue #1117).
        /// </summary>
        public List<WaterPond> Ponds() => Outlines(IsPond);

        /// <summary>The outlines of the lakes and reservoirs wider than a pond (issue #1814), which a river's line runs through but not its current.</summary>
        public List<WaterPond> Lakes() => Outlines(area => area.Lake && !area.Flowing && !IsPond(area));

        List<WaterPond> Outlines(Func<WaterArea, bool> which)
        {
            var ponds = new List<WaterPond>();
            foreach (WaterArea area in Areas)
            {
                if (!which(area)) continue;
                var pond = new WaterPond { Surface = area.Surface };
                foreach (float2[] ring in area.Rings)
                {
                    var xz = new float[ring.Length * 2];
                    for (int i = 0; i < ring.Length; i++)
                    {
                        xz[2 * i] = ring[i].x;
                        xz[2 * i + 1] = ring[i].y;
                    }

                    pond.Rings.Add(xz);
                }

                pond.UpdateBounds();
                ponds.Add(pond);
            }

            return ponds;
        }

        /// <summary>
        /// Cuts a line at the edge of the map so that no ribbon runs out into the void (#1109): what is left is
        /// the part inside the map and a little beyond it for the ground's carving. A line that leaves the map
        /// and comes back is split in two, so nothing is drawn across the part outside. The cuts share the line's
        /// width, depth and name; their levels are those of the whole line.
        /// </summary>
        internal void ClipToMap(WaterLine line, in MapDefinition map)
        {
            float2 boxMin = map.Min - EdgeMargin, boxMax = map.Max + EdgeMargin;
            var runs = new List<(List<float2> points, List<float> surface)>();
            List<float2> points = null;
            List<float> surface = null;
            for (int i = 1; i < line.Points.Length; i++)
            {
                float2 a = line.Points[i - 1], b = line.Points[i];
                if (!ClipToBox(a, b, boxMin, boxMax, out float t0, out float t1) || t1 <= t0)
                {
                    points = null;
                    continue;
                }

                if (points == null || t0 > 0f)
                {
                    points = new List<float2>();
                    surface = new List<float>();
                    runs.Add((points, surface));
                    points.Add(math.lerp(a, b, t0));
                    surface.Add(math.lerp(line.Surface[i - 1], line.Surface[i], t0));
                }

                points.Add(math.lerp(a, b, t1));
                surface.Add(math.lerp(line.Surface[i - 1], line.Surface[i], t1));
                if (t1 < 1f) points = null;
            }

            runs.RemoveAll(run => run.points.Count < 2);
            int at = Lines.IndexOf(line);
            if (runs.Count == 0)
            {
                // Nothing of it reaches the map.
                Lines.Remove(line);
                return;
            }

            for (int r = 0; r < runs.Count; r++)
            {
                WaterLine piece = r == 0 ? line : new WaterLine
                {
                    Kind = line.Kind, Width = line.Width, Depth = line.Depth, Name = line.Name, MeanFlowM3s = line.MeanFlowM3s,
                };
                piece.Points = runs[r].points.ToArray();
                piece.Surface = runs[r].surface.ToArray();
                piece.Bounds = BoundsOf(piece.Points, Reach(piece));
                if (r > 0 && at >= 0) Lines.Insert(++at, piece);
            }
        }

        /// <summary>How far past the map's edge a line is kept, metres: its ribbon must not run out into the void.</summary>
        const float EdgeMargin = 1f;

        /// <summary>The most pieces one segment of a line is cut into (issue #1073).</summary>
        public const int MaxPiecesPerSegment = 2048;

        /// <summary>The most points one line is densified to; past it the remaining nodes are kept as they are.</summary>
        public const int MaxLinePoints = 100000;

        /// <summary>
        /// Adds a point every <paramref name="step"/> metres along a line, but
        /// only where it runs within reach of the map: a segment that crosses
        /// the map from far away is cut where it enters and leaves, so what
        /// an answer's coordinates say cannot size the work (issue #1073).
        /// The line's shape is unchanged: the skipped points lie on it.
        /// </summary>
        internal static void Densify(WaterLine line, float step, in MapDefinition map)
        {
            const float margin = 200f;
            float2 boxMin = map.Min - margin, boxMax = map.Max + margin;
            var points = new List<float2> { line.Points[0] };
            for (int i = 1; i < line.Points.Length; i++)
            {
                float2 a = line.Points[i - 1], b = line.Points[i];
                if (points.Count < MaxLinePoints && ClipToBox(a, b, boxMin, boxMax, out float t0, out float t1))
                {
                    float2 from = math.lerp(a, b, t0), to = math.lerp(a, b, t1);
                    if (t0 > 0f) points.Add(from);
                    int pieces = (int)math.clamp(math.ceil(math.distance(from, to) / step), 1f, MaxPiecesPerSegment);
                    for (int k = 1; k < pieces; k++) points.Add(math.lerp(from, to, k / (float)pieces));
                    if (t1 < 1f) points.Add(to);
                }

                points.Add(b);
            }

            line.Points = points.ToArray();
        }

        /// <summary>The part of segment a-b inside the box, as the fractions t0..t1 along it; false when it misses the box (Liang-Barsky).</summary>
        static bool ClipToBox(float2 a, float2 b, float2 min, float2 max, out float t0, out float t1)
        {
            t0 = 0f;
            t1 = 1f;
            float2 d = b - a;
            for (int axis = 0; axis < 2; axis++)
            {
                float da = axis == 0 ? d.x : d.y, pa = axis == 0 ? a.x : a.y;
                float lo = axis == 0 ? min.x : min.y, hi = axis == 0 ? max.x : max.y;
                if (da == 0f)
                {
                    if (pa < lo || pa > hi) return false;
                    continue;
                }

                float u0 = (lo - pa) / da, u1 = (hi - pa) / da;
                if (u0 > u1) (u0, u1) = (u1, u0);
                t0 = math.max(t0, u0);
                t1 = math.min(t1, u1);
                if (t0 > t1) return false;
            }

            return true;
        }

        /// <summary>How many samples a step apart fit in a span, from the first at its start; 1 when the span or step is no use, never more than 1000.</summary>
        internal static int SampleCount(float span, float step)
        {
            if (!(span > 0f) || !(step > 0f) || float.IsInfinity(span) || float.IsInfinity(step)) return 1;
            return (int)math.clamp(math.floor(span / step) + 1f, 1f, 1000f);
        }

        public static bool Inside(WaterArea area, float2 p)
        {
            if (p.x < area.Bounds.x || p.x > area.Bounds.z || p.y < area.Bounds.y || p.y > area.Bounds.w) return false;
            bool inside = false;
            foreach (float2[] ring in area.Rings)
            {
                for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
                {
                    float2 a = ring[i], c = ring[j];
                    if ((a.y > p.y) != (c.y > p.y) && p.x < (c.x - a.x) * (p.y - a.y) / (c.y - a.y) + a.x)
                    {
                        inside = !inside;
                    }
                }
            }

            return inside;
        }

        // ------------------------------------------------------------------ per sample

        /// <summary>The features that can touch a rectangle, for evaluating one tile quickly.</summary>
        public void Gather(float4 rect, List<WaterLine> lines, List<WaterArea> areas)
        {
            lines.Clear();
            areas.Clear();
            foreach (WaterLine line in Lines)
                if (line.Bounds.x <= rect.z && line.Bounds.z >= rect.x && line.Bounds.y <= rect.w && line.Bounds.w >= rect.y) lines.Add(line);
            foreach (WaterArea area in Areas)
                if (area.Bounds.x <= rect.z && area.Bounds.z >= rect.x && area.Bounds.y <= rect.w && area.Bounds.w >= rect.y) areas.Add(area);
        }

        /// <summary>
        /// Carves the ground at a point and says where the water surface is (NaN
        /// for dry). Ground is only ever lowered: river beds, banks and lake beds.
        /// </summary>
        public static void Evaluate(float2 p, ref float ground, out float surface, List<WaterLine> lines, List<WaterArea> areas, float cellSize = 8f)
        {
            surface = float.NaN;
            float nearestWet = float.MaxValue;

            foreach (WaterLine line in lines)
            {
                if (p.x < line.Bounds.x || p.x > line.Bounds.z || p.y < line.Bounds.y || p.y > line.Bounds.w) continue;

                float best = float.MaxValue, level = 0f;
                for (int i = 1; i < line.Points.Length; i++)
                {
                    float2 a = line.Points[i - 1], b = line.Points[i];
                    float2 ab = b - a;
                    float t = math.saturate(math.dot(p - a, ab) / math.max(math.dot(ab, ab), 1e-6f));
                    float d = math.distance(p, a + ab * t);
                    if (d < best)
                    {
                        best = d;
                        level = math.lerp(line.Surface[i - 1], line.Surface[i], t);
                    }
                }

                ApplyLine(line, best, level, cellSize, ref ground, ref surface, ref nearestWet);
            }

            foreach (WaterArea area in areas)
            {
                if (!Inside(area, p)) continue;
                float level = area.Surface;
                if (area.Flowing && !float.IsNaN(surface)) level = surface; // a river through its own area keeps its slope
                ground = math.min(ground, level - AreaDepth);
                if (float.IsNaN(surface) || level > surface) surface = level;
            }
        }

        // ------------------------------------------------------------------ per tile

        /// <summary>
        /// Fills a whole tile of samples at once: the same result as calling
        /// <see cref="Evaluate"/> for every sample, but with river segments
        /// binned across the tile and water areas filled row by row, so large
        /// maps with thousands of streams import in minutes, not hours.
        /// </summary>
        public void FillTile(float2 origin, float spacing, int size, float[] ground, float[] surface, Func<int, int, float2> position, float cellSize)
        {
            float extent = spacing * size;
            var rect = new float4(origin, origin + extent);
            var lines = new List<WaterLine>();
            var areas = new List<WaterArea>();
            Gather(rect, lines, areas);

            for (int k = 0; k < surface.Length; k++) surface[k] = float.NaN;
            var nearestWet = new float[surface.Length];
            for (int k = 0; k < nearestWet.Length; k++) nearestWet[k] = float.MaxValue;

            // Lines: bin segments into 16x16 bins over the tile.
            const int Bins = 16;
            float binSize = extent / Bins;
            var bins = new List<int>[Bins * Bins];
            var segA = new List<float2>();
            var segB = new List<float2>();
            var segLevel = new List<float2>();
            var segLine = new List<int>();
            for (int l = 0; l < lines.Count; l++)
            {
                WaterLine line = lines[l];
                float reach = Reach(line);
                for (int k = 1; k < line.Points.Length; k++)
                {
                    float2 a = line.Points[k - 1], b = line.Points[k];
                    float2 min = math.min(a, b) - reach, max = math.max(a, b) + reach;
                    if (max.x < rect.x || min.x > rect.z || max.y < rect.y || min.y > rect.w) continue;
                    int index = segA.Count;
                    segA.Add(a); segB.Add(b); segLine.Add(l);
                    segLevel.Add(new float2(line.Surface[k - 1], line.Surface[k]));
                    int2 b0 = math.clamp((int2)math.floor((min - origin) / binSize), 0, Bins - 1);
                    int2 b1 = math.clamp((int2)math.floor((max - origin) / binSize), 0, Bins - 1);
                    for (int bz = b0.y; bz <= b1.y; bz++)
                    for (int bx = b0.x; bx <= b1.x; bx++)
                        (bins[bz * Bins + bx] ??= new List<int>()).Add(index);
                }
            }

            var bestD = new float[lines.Count];
            var bestLevel = new float[lines.Count];
            var touched = new List<int>();
            for (int j = 0; j < size; j++)
            {
                for (int i = 0; i < size; i++)
                {
                    float2 p = position(i, j);
                    int2 bin = math.clamp((int2)math.floor((p - origin) / binSize), 0, Bins - 1);
                    List<int> list = bins[bin.y * Bins + bin.x];
                    if (list == null) continue;

                    touched.Clear();
                    foreach (int sIndex in list)
                    {
                        int l = segLine[sIndex];
                        float2 a = segA[sIndex], ab = segB[sIndex] - a;
                        float t = math.saturate(math.dot(p - a, ab) / math.max(math.dot(ab, ab), 1e-6f));
                        float d = math.distance(p, a + ab * t);
                        if (!touched.Contains(l)) { touched.Add(l); bestD[l] = float.MaxValue; }
                        if (d < bestD[l]) { bestD[l] = d; bestLevel[l] = math.lerp(segLevel[sIndex].x, segLevel[sIndex].y, t); }
                    }

                    int cell = (j * size) + i;
                    foreach (int l in touched)
                    {
                        float wetSurface = surface[cell], wetDistance = nearestWet[cell];
                        ApplyLine(lines[l], bestD[l], bestLevel[l], cellSize, ref ground[cell], ref wetSurface, ref wetDistance);
                        surface[cell] = wetSurface;
                        nearestWet[cell] = wetDistance;
                    }
                }
            }

            // Coastlines: the sea side may be no higher than just under high
            // water, the land side no lower than just above it, so the shore lies
            // where OSM draws it rather than on the elevation data's 30 m steps.
            if (Coastlines.Count > 0 && TideRise >= 0f)
            {
                float high = SeaLevel + TideRise;
                var coastSegments = new List<(float2 a, float2 b)>();
                foreach (float2[] coast in Coastlines)
                {
                    for (int k = 1; k < coast.Length; k++)
                    {
                        float2 a = coast[k - 1], b = coast[k];
                        float2 min = math.min(a, b) - CoastReach, max = math.max(a, b) + CoastReach;
                        if (max.x < rect.x || min.x > rect.z || max.y < rect.y || min.y > rect.w) continue;
                        coastSegments.Add((a, b));
                    }
                }

                if (coastSegments.Count > 0)
                {
                    var coastBins = new List<int>[Bins * Bins];
                    for (int c = 0; c < coastSegments.Count; c++)
                    {
                        (float2 a, float2 b) = coastSegments[c];
                        int2 b0 = math.clamp((int2)math.floor((math.min(a, b) - CoastReach - origin) / binSize), 0, Bins - 1);
                        int2 b1 = math.clamp((int2)math.floor((math.max(a, b) + CoastReach - origin) / binSize), 0, Bins - 1);
                        for (int bz = b0.y; bz <= b1.y; bz++)
                        for (int bx = b0.x; bx <= b1.x; bx++)
                            (coastBins[bz * Bins + bx] ??= new List<int>()).Add(c);
                    }

                    for (int j = 0; j < size; j++)
                    {
                        for (int i = 0; i < size; i++)
                        {
                            float2 p = position(i, j);
                            int2 bin = math.clamp((int2)math.floor((p - origin) / binSize), 0, Bins - 1);
                            List<int> list = coastBins[bin.y * Bins + bin.x];
                            if (list == null) continue;
                            float best = float.MaxValue, side = 0f;
                            foreach (int c in list)
                            {
                                (float2 a, float2 b) = coastSegments[c];
                                float2 ab = b - a;
                                float t = math.saturate(math.dot(p - a, ab) / math.max(math.dot(ab, ab), 1e-6f));
                                float d = math.distance(p, a + ab * t);
                                if (d < best)
                                {
                                    best = d;
                                    side = ab.x * (p.y - a.y) - ab.y * (p.x - a.x); // > 0: left, land
                                }
                            }

                            if (best > CoastReach) continue;
                            int cell = j * size + i;
                            if (side < 0f)
                            {
                                ground[cell] = math.min(ground[cell], high - 0.3f - best * 0.05f);
                            }
                            else if (ground[cell] < high + 0.3f)
                            {
                                ground[cell] = high + 0.3f + best * 0.02f;
                            }
                        }
                    }
                }
            }

            // An inland sea with a coastline and no outline of its own (the Caspian, #1820): the flat water beside it.
            if (InlandSea != null)
            {
                for (int j = 0; j < size; j++)
                {
                    for (int i = 0; i < size; i++)
                    {
                        float2 p = position(i, j);
                        int cell = j * size + i;
                        if (!InlandSea.Covers(p.x, p.y, ground[cell])) continue;
                        ground[cell] = math.min(ground[cell], InlandSea.Level - AreaDepth);
                        surface[cell] = InlandSea.Level;
                    }
                }
            }

            // Areas: even-odd fill, one row of samples at a time.
            var crossings = new List<float>();
            foreach (WaterArea area in areas)
            {
                for (int j = 0; j < size; j++)
                {
                    float z = position(0, j).y;
                    if (z < area.Bounds.y || z > area.Bounds.w) continue;
                    crossings.Clear();
                    foreach (float2[] ring in area.Rings)
                    {
                        for (int a = 0, c = ring.Length - 1; a < ring.Length; c = a++)
                        {
                            float2 p0 = ring[a], p1 = ring[c];
                            if ((p0.y > z) != (p1.y > z)) crossings.Add((p1.x - p0.x) * (z - p0.y) / (p1.y - p0.y) + p0.x);
                        }
                    }

                    if (crossings.Count < 2) continue;
                    crossings.Sort();
                    for (int k = 0; k + 1 < crossings.Count; k += 2)
                    {
                        // Samples strictly inside the span, as the point test counts them.
                        for (int i = 0; i < size; i++)
                        {
                            float x = position(i, j).x;
                            if (x <= crossings[k] || x >= crossings[k + 1]) continue;
                            int cell = j * size + i;
                            float level = area.Surface;
                            if (area.Flowing && !float.IsNaN(surface[cell])) level = surface[cell];
                            ground[cell] = math.min(ground[cell], level - AreaDepth);
                            if (float.IsNaN(surface[cell]) || level > surface[cell]) surface[cell] = level;
                        }
                    }
                }
            }
        }
    }
}
