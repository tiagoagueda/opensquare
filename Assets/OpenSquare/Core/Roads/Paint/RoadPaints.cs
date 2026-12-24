using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Markings;
using OpenSquare.Core.Surfaces;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Paint
{
    /// <summary>
    /// The paints road markings are made with (issue #1406), as materials of the surface layer that only the
    /// marking tools offer, and the colours a lane may be laid in.
    /// </summary>
    public static class RoadPaints
    {
        public const string White = "paint.white", Yellow = "paint.yellow", Red = "paint.red", Green = "paint.green", Blue = "paint.blue";

        /// <summary>For a stretch of lane only: bare, whatever colour the region gives such lanes.</summary>
        public const string None = "paint.none";

        /// <summary>The paints of lines, letters and pictures.</summary>
        public static readonly string[] Lines = { White, Yellow };

        /// <summary>What a stretch of lane may be laid in.</summary>
        public static readonly string[] Lanes = { Red, Green, Blue, Yellow, None };

        /// <summary>Red, green, blue and opacity of the coloured surfaces, as the road mesh and the surface layer both draw them.</summary>
        public static readonly float4 RedColour = new float4(0.55f, 0.20f, 0.16f, 1f), GreenColour = new float4(0.20f, 0.42f, 0.26f, 1f), BlueColour = new float4(0.18f, 0.33f, 0.52f, 1f);

        internal static void Register()
        {
            void Add(string key, [Localised] string name, float4 colour, long cents) => SurfaceMaterials.Register(new SurfaceMaterial
            {
                Key = key, Name = name, Icon = "paintbrush", Colour = colour, Gloss = 0.3f, CentsPerSquareMetre = cents, Offered = false,
            });

            // Thermoplastic lines, and coloured surfacing by the square metre.
            // TRANSLATORS: A paint for road markings (#1406). Short text: keep the translation short too
            Add(White, Translations.Mark("White paint"), new float4(0.92f, 0.92f, 0.88f, 1f), 2500);
            // TRANSLATORS: A paint for road markings (#1406). Short text: keep the translation short too
            Add(Yellow, Translations.Mark("Yellow paint"), new float4(0.95f, 0.78f, 0.12f, 1f), 2500);
            // TRANSLATORS: A paint for road markings (#1406). Short text: keep the translation short too
            Add(Red, Translations.Mark("Red surface"), RedColour, 1800);
            // TRANSLATORS: A paint for road markings (#1406). Short text: keep the translation short too
            Add(Green, Translations.Mark("Green surface"), GreenColour, 1800);
            // TRANSLATORS: A paint for road markings (#1406). Short text: keep the translation short too
            Add(Blue, Translations.Mark("Blue surface"), BlueColour, 1800);
            // TRANSLATORS: No colour on a stretch of bus or cycle lane (#1406). Short text: keep the translation short too
            Add(None, Translations.Mark("No colour"), new float4(0f, 0f, 0f, 0f), 400); // scraped off
        }

        /// <summary>The colour of a lane's surface a paint gives.</summary>
        public static LaneTint TintOf(string key) => key switch
        {
            Red => LaneTint.Red,
            Green => LaneTint.Green,
            Blue => LaneTint.Blue,
            Yellow => LaneTint.Yellow,
            _ => LaneTint.None,
        };
    }

    /// <summary>
    /// What a player paints on roads (issue #1406), as kinds of the surface layer: hatched islands, box junctions,
    /// stretches kept clear, coloured lanes, words and pictures. How each is drawn, how large it may be, and what the
    /// traffic reads of it. Pure.
    /// </summary>
    public static class RoadPaint
    {
        public const float MaxAreaSquareMetres = 6_000f, MaxAreaExtent = 250f;
        public const float MinKeepClear = 3f, MaxKeepClear = 60f;
        public const float MinScale = 0.5f, MaxScale = 2f;

        /// <summary>How much of a traffic lane hatching may cover before it is refused, square metres: its rim may touch a lane.</summary>
        const double LaneSlack = 0.75;

        const float LineWidth = 0.15f, HatchWidth = 0.45f, HatchGap = 1.05f, BoxWidth = 0.2f, BoxGap = 2f;

        /// <summary>Whether a kind is road paint: it must lie on a road or junction, and the marking tools own it.</summary>
        public static bool Is(SurfaceKind kind) => kind >= SurfaceKind.Hatching && kind <= SurfaceKind.RoadSymbol;

        internal static void Register()
        {
            SurfaceKinds.Register(new SurfaceKindDef { Kind = SurfaceKind.Hatching, MinPoints = 3, Effects = SurfaceEffects.NoDriving, Build = BuildHatching, Hit = HitArea });
            SurfaceKinds.Register(new SurfaceKindDef { Kind = SurfaceKind.BoxJunction, MinPoints = 3, Effects = SurfaceEffects.KeepClear, Build = BuildBox, Hit = HitArea });
            SurfaceKinds.Register(new SurfaceKindDef
            {
                Kind = SurfaceKind.KeepClear, MinPoints = 2, Line = true, Effects = SurfaceEffects.KeepClear, Build = BuildKeepClear, Reach = Half, Hit = HitLine,
            });
            // Drawn with the road itself, under its lines and arrows (RoadMeshBuilder), so nothing is built here.
            SurfaceKinds.Register(new SurfaceKindDef
            {
                Kind = SurfaceKind.LaneTint, MinPoints = 2, Line = true, Effects = SurfaceEffects.LaneTint, Build = (item, frame, into) => { }, Reach = Half, Hit = HitLine,
            });
            SurfaceKinds.Register(new SurfaceKindDef { Kind = SurfaceKind.RoadText, MinPoints = 1, MaxPoints = 1, Build = BuildText, Reach = ReachMark, Hit = HitMark });
            SurfaceKinds.Register(new SurfaceKindDef { Kind = SurfaceKind.RoadSymbol, MinPoints = 1, MaxPoints = 1, Build = BuildSymbol, Reach = ReachMark, Hit = HitMark });
        }

        /// <summary>What is wrong with the shape of a piece of road paint, or nothing.</summary>
        public static SurfaceProblem Check(SurfaceItem item)
        {
            bool line = item.Material == RoadPaints.White || item.Material == RoadPaints.Yellow;
            switch (item.Kind)
            {
                case SurfaceKind.Hatching:
                case SurfaceKind.BoxJunction:
                    if (!line) return SurfaceProblem.Unknown;
                    if (!SurfaceGeometry.IsSimple(item.Points)) return SurfaceProblem.CrossesItself;
                    double area = SurfaceGeometry.Area(item.Points);
                    if (area < SurfaceRules.MinAreaSquareMetres) return SurfaceProblem.TooSmall;
                    foreach (float2 p in item.Points)
                    {
                        if (math.distance(p, item.Points[0]) > MaxAreaExtent) return SurfaceProblem.TooLarge;
                    }

                    return area > MaxAreaSquareMetres ? SurfaceProblem.TooLarge : SurfaceProblem.None;
                case SurfaceKind.KeepClear:
                    if (!line || item.Width < 1f || item.Width > SurfaceRules.MaxStripWidth) return SurfaceProblem.Unknown;
                    float kept = SurfaceGeometry.Length(item.Points);
                    return kept < MinKeepClear ? SurfaceProblem.TooSmall : kept > MaxKeepClear ? SurfaceProblem.TooLarge : SurfaceProblem.None;
                case SurfaceKind.LaneTint:
                    if (System.Array.IndexOf(RoadPaints.Lanes, item.Material) < 0 || item.Width < 0.5f || item.Width > SurfaceRules.MaxStripWidth) return SurfaceProblem.Unknown;
                    float length = SurfaceGeometry.Length(item.Points);
                    return length < SurfaceRules.MinStripLength ? SurfaceProblem.TooSmall : length > SurfaceRules.MaxStripLength ? SurfaceProblem.TooLarge : SurfaceProblem.None;
                case SurfaceKind.RoadText:
                    return line && RoadLettering.CanPaint(item.Text) && Sized(item) && item.Width >= 0f && item.Width <= SurfaceRules.MaxStripWidth ? SurfaceProblem.None : SurfaceProblem.Unknown;
                case SurfaceKind.RoadSymbol:
                    return line && RoadSymbols.Of(item.Text) != null && Sized(item) ? SurfaceProblem.None : SurfaceProblem.Unknown;
                default:
                    return SurfaceProblem.None;
            }
        }

        static bool Sized(SurfaceItem item) => item.Scale >= MinScale && item.Scale <= MaxScale;

        /// <summary>Square metres of paint it takes.</summary>
        public static double SquareMetres(SurfaceItem item)
        {
            switch (item.Kind)
            {
                case SurfaceKind.Hatching: return SurfaceGeometry.Area(item.Points) * HatchWidth / (HatchWidth + HatchGap);
                case SurfaceKind.BoxJunction: return SurfaceGeometry.Area(item.Points) * 2 * BoxWidth / (BoxWidth + BoxGap);
                case SurfaceKind.KeepClear: return SurfaceGeometry.Length(item.Points) * 0.6;
                case SurfaceKind.LaneTint: return SurfaceGeometry.Length(item.Points) * (double)item.Width;
                case SurfaceKind.RoadText: return RoadLettering.Clean(item.Text).Length * 0.5 * item.Scale * item.Scale;
                case SurfaceKind.RoadSymbol: return item.Scale * item.Scale;
                default: return 0;
            }
        }

        // ------------------------------------------------------------------ what it does to a road

        /// <summary>
        /// The strip of a road a place <paramref name="right"/> metres right of its centre line is on, or -1 beside the road.
        /// </summary>
        public static int StripAt(CrossSection section, float right)
        {
            for (int k = 0; k < section.Lanes.Count; k++)
            {
                float2 edge = section.LaneEdges(k);
                if (right >= edge.x && right < edge.y) return k;
            }

            return -1;
        }

        /// <summary>The stretch of a road and the strip an item along it lies on, from its anchored points: metres from the road's Start. False when it is not along a strip.</summary>
        public static bool Stretch(SurfaceItem item, CrossSection section, out int strip, out float from, out float to)
        {
            strip = -1;
            from = float.MaxValue;
            to = float.MinValue;
            if (item.Anchor.Kind != SurfaceAnchorKind.Segment || item.Points == null || item.Points.Length < 2) return false;
            float across = 0f;
            foreach (float2 p in item.Points)
            {
                from = math.min(from, p.x);
                to = math.max(to, p.x);
                across += p.y / item.Points.Length;
            }

            strip = StripAt(section, across);
            return strip >= 0 && to > from;
        }

        /// <summary>
        /// Whether hatching with these corners (metres along a road, metres right of its centre) covers a lane something
        /// drives, rides or runs along: hatching keeps vehicles off, so on a road it lies beside the lanes.
        /// </summary>
        /// <param name="from">Only the part between these metres along the road counts: past them is the junction.</param>
        public static bool CoversLane(IReadOnlyList<float2> corners, CrossSection section, float from = -1e6f, float to = 1e6f)
        {
            List<int> triangles = SurfaceGeometry.Triangulate(corners);
            var half = new List<float2>();
            var part = new List<float2>();
            for (int k = 0; k < section.Lanes.Count; k++)
            {
                LaneType type = section.Lanes[k].Type;
                if (!type.IsForMovingVehicles() && type != LaneType.SharedLeftTurn) continue;
                float2 edge = section.LaneEdges(k);
                double covered = 0;
                for (int i = 0; i + 2 < triangles.Count; i += 3)
                {
                    var triangle = new List<float2> { corners[triangles[i]], corners[triangles[i + 1]], corners[triangles[i + 2]] };
                    SurfaceGeometry.ClipAxis(triangle, false, edge.x, true, half);
                    SurfaceGeometry.ClipAxis(half, false, edge.y, false, part);
                    SurfaceGeometry.ClipAxis(part, true, from, true, half);
                    SurfaceGeometry.ClipAxis(half, true, to, false, part);
                    if (part.Count >= 3) covered += SurfaceGeometry.Area(part);
                }

                if (covered > LaneSlack) return true;
            }

            return false;
        }

        /// <summary>The convex outline round points, in order; fewer than three points when they lie on a line.</summary>
        public static float2[] Hull(IReadOnlyList<float2> points)
        {
            var sorted = new List<float2>(points);
            sorted.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            var hull = new List<float2>();
            void Half(int first)
            {
                foreach (float2 p in sorted)
                {
                    while (hull.Count >= first + 2 && SurfaceGeometry.Cross(hull[hull.Count - 2], hull[hull.Count - 1], p) <= 1e-6) hull.RemoveAt(hull.Count - 1);
                    hull.Add(p);
                }

                hull.RemoveAt(hull.Count - 1); // the other half starts with it
            }

            if (sorted.Count < 3) return sorted.ToArray();
            Half(0);
            sorted.Reverse();
            Half(hull.Count);
            return hull.ToArray();
        }

        /// <summary>Whether the colour of a lane like this can be chosen: a bus, tram or cycle lane. Any other becomes one in the lane editor.</summary>
        public static bool TakesTint(LaneType type) => type == LaneType.Bus || type == LaneType.LightRail || type == LaneType.Biking;

        /// <summary>Whether a kind lies along a lane, so only its stretches on a road count, not those over a junction.</summary>
        public static bool AlongLane(SurfaceKind kind) => kind == SurfaceKind.KeepClear || kind == SurfaceKind.LaneTint;

        /// <summary>Whether a kind changes how vehicles drive; the others only show.</summary>
        public static bool Guides(SurfaceKind kind) => kind == SurfaceKind.Hatching || kind == SurfaceKind.BoxJunction || kind == SurfaceKind.KeepClear;

        /// <summary>What an item is called, marked for translation.</summary>
        public static string NameOf(SurfaceItem item) => item.Kind switch
        {
            // TRANSLATORS: Something painted on a road (#1406). Short text: keep the translation short too
            SurfaceKind.Hatching => Translations.Mark("Hatched island"),
            // TRANSLATORS: Something painted on a road (#1406): the crossed box vehicles may not stop in. Short text: keep the translation short too
            SurfaceKind.BoxJunction => Translations.Mark("Box junction"),
            // TRANSLATORS: Something painted on a road (#1406): a stretch of lane nobody waits on. Short text: keep the translation short too
            SurfaceKind.KeepClear => Translations.Mark("Keep-clear stretch"),
            // TRANSLATORS: Something painted on a road (#1406). Short text: keep the translation short too
            SurfaceKind.LaneTint => Translations.Mark("Lane colour"),
            // TRANSLATORS: Something painted on a road (#1406): a word. Short text: keep the translation short too
            SurfaceKind.RoadText => Translations.Mark("Painted word"),
            // TRANSLATORS: Something painted on a road (#1406): a picture, such as a bicycle. Short text: keep the translation short too
            _ => RoadSymbols.Of(item.Text)?.Name ?? Translations.Mark("Painted picture"),
        };

        // ------------------------------------------------------------------ how it is drawn

        static float Half(SurfaceItem item) => item.Width * 0.5f;

        static bool HitArea(SurfaceItem item, float2 at, float slack) => SurfaceGeometry.DistanceToArea(item.World, at) <= slack;

        static bool HitLine(SurfaceItem item, float2 at, float slack)
        {
            SurfaceGeometry.NearestOn(item.World, false, at, out float off);
            return off <= item.Width * 0.5f + slack;
        }

        /// <summary>Half the width and length a word or picture takes, metres.</summary>
        static float2 HalfMark(SurfaceItem item)
        {
            if (item.Kind == SurfaceKind.RoadText)
            {
                RoadLettering.HalfSize(item.Text, LaneWidth(item), item.Scale, out float x, out float y);
                return new float2(x, y);
            }

            RoadSymbol symbol = RoadSymbols.Of(item.Text);
            return symbol == null ? new float2(0.5f, 0.5f) : new float2(symbol.Width, symbol.Length) * (0.5f * item.Scale);
        }

        /// <summary>The lane a text was fitted to, metres; a usual one when none was given.</summary>
        static float LaneWidth(SurfaceItem item) => item.Width > 0f ? item.Width : 3.25f;

        static float ReachMark(SurfaceItem item) => math.length(HalfMark(item));

        static void Axes(SurfaceItem item, out float2 right, out float2 forward)
        {
            float turn = math.radians(item.WorldYaw);
            forward = new float2(math.sin(turn), math.cos(turn));
            right = new float2(forward.y, -forward.x);
        }

        static bool HitMark(SurfaceItem item, float2 at, float slack)
        {
            Axes(item, out float2 right, out float2 forward);
            float2 half = HalfMark(item) + slack, off = at - item.World[0];
            return math.abs(math.dot(off, right)) <= half.x && math.abs(math.dot(off, forward)) <= half.y;
        }

        static void BuildText(SurfaceItem item, ISurfaceFrame frame, SurfacePrimitives into)
        {
            var shapes = new List<ShapePoint[]>();
            RoadLettering.Text(item.Text, LaneWidth(item), item.Scale, shapes);
            Lay(item, shapes, into);
        }

        static void BuildSymbol(SurfaceItem item, ISurfaceFrame frame, SurfacePrimitives into)
        {
            var shapes = new List<ShapePoint[]>();
            RoadSymbols.Shapes(item.Text, item.Scale, shapes);
            Lay(item, shapes, into);
        }

        static void Lay(SurfaceItem item, List<ShapePoint[]> shapes, SurfacePrimitives into)
        {
            Axes(item, out float2 right, out float2 forward);
            foreach (ShapePoint[] shape in shapes)
            {
                var ring = new float2[shape.Length];
                for (int i = 0; i < ring.Length; i++) ring[i] = item.World[0] + right * shape[i].X + forward * shape[i].Y;
                into.Polygons.Add(new SurfacePolygon(ring, item.Material, item.WorldYaw));
            }
        }

        static void BuildHatching(SurfaceItem item, ISurfaceFrame frame, SurfacePrimitives into)
        {
            Stripes(item, item.WorldYaw + 45f, HatchWidth, HatchGap, into);
            Rim(item, LineWidth, into);
        }

        static void BuildBox(SurfaceItem item, ISurfaceFrame frame, SurfacePrimitives into)
        {
            Stripes(item, item.WorldYaw + 45f, BoxWidth, BoxGap, into);
            Stripes(item, item.WorldYaw - 45f, BoxWidth, BoxGap, into);
            Rim(item, BoxWidth, into);
        }

        /// <summary>A line along the inside of a polygon's rim.</summary>
        static void Rim(SurfaceItem item, float width, SurfacePrimitives into)
        {
            float2[] ring = item.World;
            float inside = SurfaceGeometry.SignedArea(ring) >= 0 ? 1f : -1f;
            for (int i = 0; i < ring.Length; i++)
            {
                float2 a = ring[i], b = ring[(i + 1) % ring.Length], along = b - a;
                float length = math.length(along);
                if (length < 0.02f) continue;
                along /= length;
                float2 inwards = new float2(-along.y, along.x) * (inside * width);
                into.Polygons.Add(new SurfacePolygon(new[] { a, b, b + inwards, a + inwards }, item.Material, item.WorldYaw));
            }
        }

        /// <summary>Parallel bars across a polygon, cut to it; <paramref name="yaw"/> is which way they run, degrees clockwise from north.</summary>
        static void Stripes(SurfaceItem item, float yaw, float width, float gap, SurfacePrimitives into)
        {
            float turn = math.radians(yaw);
            float2 along = new float2(math.sin(turn), math.cos(turn)), across = new float2(along.y, -along.x), origin = item.World[0];
            List<int> triangles = SurfaceGeometry.Triangulate(item.World);
            var half = new List<float2>();
            var bar = new List<float2>();
            float period = width + gap;
            for (int i = 0; i + 2 < triangles.Count; i += 3)
            {
                var triangle = new List<float2>(3);
                float lo = float.MaxValue, hi = float.MinValue;
                for (int k = 0; k < 3; k++)
                {
                    float2 p = item.World[triangles[i + k]] - origin;
                    var turned = new float2(math.dot(p, across), math.dot(p, along));
                    triangle.Add(turned);
                    lo = math.min(lo, turned.x);
                    hi = math.max(hi, turned.x);
                }

                for (float x = math.floor(lo / period) * period; x < hi; x += period)
                {
                    SurfaceGeometry.ClipAxis(triangle, true, x, true, half);
                    SurfaceGeometry.ClipAxis(half, true, x + width, false, bar);
                    if (bar.Count < 3 || SurfaceGeometry.Area(bar) < 1e-3) continue;
                    var ring = new float2[bar.Count];
                    for (int k = 0; k < ring.Length; k++) ring[k] = origin + across * bar[k].x + along * bar[k].y;
                    into.Polygons.Add(new SurfacePolygon(ring, item.Material, yaw));
                }
            }
        }

        /// <summary>A stretch kept clear: a frame round the lane with crosses in it.</summary>
        static void BuildKeepClear(SurfaceItem item, ISurfaceFrame frame, SurfacePrimitives into)
        {
            List<float2> line = SurfaceKinds.Followed(item, frame);
            float length = SurfaceGeometry.Length(line), half = item.Width * 0.5f - 0.1f;
            if (length < 0.1f || half < 0.2f) return;

            float2 At(float metres, float across)
            {
                float left = math.clamp(metres, 0f, length);
                for (int i = 1; i < line.Count; i++)
                {
                    float2 a = line[i - 1], d = line[i] - a;
                    float piece = math.length(d);
                    if (piece < 1e-4f || left > piece && i < line.Count - 1)
                    {
                        left -= piece;
                        continue;
                    }

                    d /= piece;
                    return a + d * left + new float2(d.y, -d.x) * across;
                }

                return line[line.Count - 1];
            }

            void Bar(float m0, float a0, float m1, float a1, float width)
            {
                int pieces = math.max(1, (int)math.ceil(math.abs(m1 - m0) / 3f));
                for (int i = 0; i < pieces; i++)
                {
                    float2 a = At(math.lerp(m0, m1, i / (float)pieces), math.lerp(a0, a1, i / (float)pieces));
                    float2 b = At(math.lerp(m0, m1, (i + 1) / (float)pieces), math.lerp(a0, a1, (i + 1) / (float)pieces)), d = b - a;
                    if (math.lengthsq(d) < 1e-6f) continue;
                    d = math.normalize(d) * (width * 0.5f);
                    var side = new float2(d.y, -d.x);
                    into.Polygons.Add(new SurfacePolygon(new[] { a - side, b - side, b + side, a + side }, item.Material, item.WorldYaw));
                }
            }

            Bar(0f, -half, length, -half, LineWidth);
            Bar(0f, half, length, half, LineWidth);
            Bar(0.1f, -half, 0.1f, half, BoxWidth);
            Bar(length - 0.1f, -half, length - 0.1f, half, BoxWidth);
            int crosses = math.max(1, (int)math.round(length / math.max(3f, item.Width * 1.5f)));
            for (int i = 0; i < crosses; i++)
            {
                float from = length * i / crosses, to = length * (i + 1) / crosses;
                Bar(from, -half, to, half, LineWidth);
                Bar(from, half, to, -half, LineWidth);
            }
        }
    }
}
