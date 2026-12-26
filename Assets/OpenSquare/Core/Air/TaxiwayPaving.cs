using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>What a flat piece of a taxiway's pavement is: its colour and its height over the ground.</summary>
    public enum PavingKind : byte
    {
        Shoulder = 0,
        Asphalt = 1,

        /// <summary>The yellow lines.</summary>
        Line = 2,
    }

    /// <summary>
    /// The taxiways of an airport as one pavement (issue #1703; docs/AVIATION.md "Taxiways"): the centre lines'
    /// ribbons joined where they meet, a curve at every turn a plane can make, and the paint worked out from the whole.
    /// So the shoulders and the double edge lines stop where another taxiway or a runway begins, and the centre lines
    /// run straight through once, with one curve for each turn. Flat convex polygons on the map, small enough to lie on
    /// the ground each by its own corners' heights. Unity-free, no part of the simulation.
    /// </summary>
    public sealed class TaxiwayPaving
    {
        /// <summary>The edge lines' distances in from the asphalt's edge, and a line's width, metres (as the taxiway model's).</summary>
        public const double EdgeLineM = 0.3, SecondEdgeLineM = 0.6, LineWidthM = 0.15;

        /// <summary>The blue edge lights: how far out from the asphalt's edge and how far apart, metres.</summary>
        public const double LightOutM = 1.0, LightStepM = 25.0;

        /// <summary>The longest piece of pavement or paint, metres, so it follows the ground.</summary>
        public const double PieceM = 12.5;

        /// <summary>A turn sharper than this, or on a smaller radius for want of room, is not one planes make: it gets no curve.</summary>
        public const double MaxTurnDeg = 155, MinRadiusM = 8;

        /// <summary>An arc's steps, degrees.</summary>
        const double ArcStepDeg = 7.5;

        /// <summary>Pieces smaller than this are left out, m² and metres.</summary>
        const double LeastArea = 0.01, LeastLength = 0.05;

        /// <summary>One flat piece: a convex polygon.</summary>
        public readonly struct Piece
        {
            public readonly PavingKind Kind;
            public readonly (double x, double z)[] Points;

            public Piece(PavingKind kind, (double x, double z)[] points)
            {
                Kind = kind;
                Points = points;
            }
        }

        /// <summary>A line's stretch, metres on the map.</summary>
        public readonly struct Stroke
        {
            public readonly double X0, Z0, X1, Z1;

            public Stroke(double x0, double z0, double x1, double z1)
            {
                X0 = x0;
                Z0 = z0;
                X1 = x1;
                Z1 = z1;
            }

            public double Length => Math.Sqrt((X1 - X0) * (X1 - X0) + (Z1 - Z0) * (Z1 - Z0));
        }

        /// <summary>A convex polygon, counter-clockwise, with which of its edges are the pavement's (the others only join it to the next).</summary>
        sealed class Shape
        {
            public readonly (double x, double z)[] P;
            public readonly bool[] Outer;

            /// <summary>Each edge's outward normal and its distance (<see cref="double.MaxValue"/> for an edge of no length, which holds everything).</summary>
            public readonly double[] Nx, Nz, C;

            public readonly double MinX = double.MaxValue, MinZ = double.MaxValue, MaxX = double.MinValue, MaxZ = double.MinValue;

            /// <summary>A straight (<see cref="Ribbon"/>): its first and third edges are its long sides.</summary>
            public bool Leg;

            /// <summary>A slice of a turn's paved corner: its point in the corner and in how many rings round it the whole corner is laid, so slices side by side share their points (0: none).</summary>
            public (double x, double z) Apex;
            public int Rings;

            /// <summary>Which turn the slice is of (0: none), and its curve: the circle's middle and radius, and the ways out from it to the slice's two ends.</summary>
            public int Turn;
            public (double x, double z) Middle, From, To;
            public double Radius;

            public Shape((double x, double z)[] points, bool[] outer)
            {
                double area = 0;
                int n = points.Length;
                for (int i = 0; i < n; i++)
                {
                    (double x, double z) p = points[i], q = points[(i + 1) % n];
                    area += p.x * q.z - q.x * p.z;
                }

                if (area < 0)
                {
                    var turned = new (double x, double z)[n];
                    var flags = new bool[n];
                    for (int i = 0; i < n; i++)
                    {
                        turned[i] = points[n - 1 - i];
                        flags[i] = outer[(2 * n - 2 - i) % n];
                    }

                    points = turned;
                    outer = flags;
                }

                P = points;
                Outer = outer;
                Nx = new double[n];
                Nz = new double[n];
                C = new double[n];
                for (int i = 0; i < n; i++)
                {
                    (double x, double z) p = P[i], q = P[(i + 1) % n];
                    double dx = q.x - p.x, dz = q.z - p.z, l = Math.Sqrt(dx * dx + dz * dz);
                    C[i] = double.MaxValue;
                    if (l > 1e-9)
                    {
                        Nx[i] = dz / l;
                        Nz[i] = -dx / l;
                        C[i] = Nx[i] * p.x + Nz[i] * p.z;
                    }

                    MinX = Math.Min(MinX, p.x);
                    MaxX = Math.Max(MaxX, p.x);
                    MinZ = Math.Min(MinZ, p.z);
                    MaxZ = Math.Max(MaxZ, p.z);
                }
            }

            public bool Near(double x0, double z0, double x1, double z1, double margin) =>
                Math.Min(x0, x1) <= MaxX + margin && Math.Max(x0, x1) >= MinX - margin && Math.Min(z0, z1) <= MaxZ + margin && Math.Max(z0, z1) >= MinZ - margin;

            public bool Holds(double x, double z)
            {
                for (int i = 0; i < P.Length; i++)
                {
                    if (C[i] != double.MaxValue && Nx[i] * x + Nz[i] * z > C[i]) return false;
                }

                return true;
            }

            /// <summary>The part (<paramref name="t0"/> to <paramref name="t1"/>) of a segment inside the shape with its outer edges drawn in by <paramref name="inset"/> and all of them out by <paramref name="slack"/>, edge <paramref name="skip"/> left out; false when none.</summary>
            public bool Clip(double x0, double z0, double x1, double z1, double inset, double slack, int skip, out double t0, out double t1)
            {
                t0 = 0;
                t1 = 1;
                for (int i = 0; i < P.Length; i++)
                {
                    if (i == skip || C[i] == double.MaxValue) continue;
                    double c = C[i] - (Outer[i] ? inset : 0) + slack;
                    double a = Nx[i] * x0 + Nz[i] * z0 - c, b = Nx[i] * x1 + Nz[i] * z1 - c;
                    if (a > 0 && b > 0) return false;
                    if (a > 0) t0 = Math.Max(t0, a / (a - b));
                    else if (b > 0) t1 = Math.Min(t1, a / (a - b));
                }

                return t1 > t0;
            }
        }

        /// <summary>One way out of a junction.</summary>
        struct Way
        {
            public int Edge;
            public double X, Z, Length, Half, Paved;
            public bool Runway;
            public CodeLetter Letter;
        }

        int m_Turns;
        readonly List<Shape> m_Asphalt = new List<Shape>(), m_Paved = new List<Shape>();
        readonly List<(Shape asphalt, Shape paved, AirportRunway geometry)> m_Runways = new List<(Shape asphalt, Shape paved, AirportRunway geometry)>();
        readonly List<Piece> m_Pieces = new List<Piece>();
        readonly List<Stroke> m_Centre = new List<Stroke>(), m_Edge = new List<Stroke>();
        readonly List<(double x, double z)> m_Lights = new List<(double x, double z)>();

        /// <summary>Everything to draw: the shoulders, the asphalt, the lines.</summary>
        public IReadOnlyList<Piece> Pieces => m_Pieces;

        /// <summary>The yellow centre lines with the turns' curves, and the edge lines.</summary>
        public IReadOnlyList<Stroke> CentreLines => m_Centre;
        public IReadOnlyList<Stroke> EdgeLines => m_Edge;

        /// <summary>The blue edge lights.</summary>
        public IReadOnlyList<(double x, double z)> Lights => m_Lights;

        /// <summary>Whether a point is on the taxiways' asphalt.</summary>
        public bool OnAsphalt(double x, double z)
        {
            foreach (Shape s in m_Asphalt)
            {
                if (s.Near(x, z, x, z, 0) && s.Holds(x, z)) return true;
            }

            return false;
        }

        /// <summary>The height of the runway under a point (its shoulders too), where the taxiway's paint and pavement lie on its grade instead of the ground.</summary>
        public bool RunwayHeight(double x, double z, out float height)
        {
            foreach ((Shape _, Shape paved, AirportRunway g) in m_Runways)
            {
                if (!paved.Near(x, z, x, z, 0) || !paved.Holds(x, z)) continue;
                g.ToLocal((float)x, (float)z, out float along, out float _);
                height = g.HeightAt(along);
                return true;
            }

            height = 0f;
            return false;
        }

        /// <summary>
        /// The pavement of the taxiways a layout shows: those of the parts <paramref name="shown"/> takes (null: all),
        /// joined with the runways it takes. An old airport's (no parts) are its parallel taxiway and the links.
        /// </summary>
        public static TaxiwayPaving Of(AirportLayout layout, Func<AirportPart, bool> shown = null)
        {
            var lines = new List<(IReadOnlyList<(float x, float z)> points, CodeLetter letter)>();
            var widths = new List<(double half, double paved)>();
            foreach ((IReadOnlyList<(float x, float z)> points, CodeLetter letter, float width, float pavedWidth, AirportPart part) in Lines(layout))
            {
                if (part != null && shown != null && !shown(part)) continue;
                lines.Add((points, letter));
                widths.Add((width * 0.5, pavedWidth * 0.5));
            }

            var paving = new TaxiwayPaving();
            if (lines.Count == 0) return paving;
            var others = new List<(AirportRunway runway, float holdingM)>();
            for (int i = 0; i < layout.Runways.Count; i++)
            {
                LaidRunway r = layout.Runways[i];
                if (i > 0 && shown != null && r.Part != null && !shown(r.Part)) continue;
                // As the runway models: 45 m of asphalt in 60 m, stretched together to the part's paved width.
                float whole = r.Part != null ? AirportPartCatalog.PavedWidthOf(r.Part, AerodromeCode.NumberOfLength(r.Geometry.LengthM)) : AirportLayout.RunwayHalfM * 2f;
                paving.m_Runways.Add((Strip(r.Geometry, whole * 0.375), Strip(r.Geometry, whole * 0.5), r.Geometry));
                if (i > 0) others.Add((r.Geometry, 0f));
            }

            paving.Build(new TaxiNetwork(layout.Runway, lines, 0f, others), widths);
            return paving;
        }

        /// <summary>A layout's taxiway centre lines with their design letter, asphalt width and width with the shoulders, metres.</summary>
        public static IEnumerable<(IReadOnlyList<(float x, float z)> points, CodeLetter letter, float width, float paved, AirportPart part)> Lines(AirportLayout layout)
        {
            if (layout.Plan != null)
            {
                foreach (AirportPart p in layout.Plan.Of(AirportPartKind.Taxiway))
                {
                    if (p.Points.Count >= 2) yield return (p.Points, p.Letter, AirportPartCatalog.WidthOf(p), AirportPartCatalog.PavedWidthOf(p), p);
                }

                yield break;
            }

            const float asphalt = 23f, paved = AirportLayout.TaxiwayHalfM * 2f;
            float half = layout.Runway.LengthM * 0.5f, across = layout.TaxiwayAcross;
            yield return (new[] { layout.Point(-half, across), layout.Point(half, across) }, CodeLetter.E, asphalt, paved, null);
            yield return (new[] { layout.Point(layout.LinkAlongA, 0f), layout.Point(layout.LinkAlongA, across) }, CodeLetter.E, asphalt, paved, null);
            yield return (new[] { layout.Point(layout.LinkAlongB, 0f), layout.Point(layout.LinkAlongB, across) }, CodeLetter.E, asphalt, paved, null);
        }

        static Shape Strip(AirportRunway g, double half)
        {
            g.ToWorld(-g.LengthM * 0.5f, 0f, out float ax, out float az);
            g.ToWorld(g.LengthM * 0.5f, 0f, out float bx, out float bz);
            return Ribbon(ax, az, bx, bz, half);
        }

        static Shape Ribbon(double ax, double az, double bx, double bz, double half)
        {
            double dx = bx - ax, dz = bz - az, l = Math.Max(1e-6, Math.Sqrt(dx * dx + dz * dz));
            double nx = -dz / l * half, nz = dx / l * half;
            return new Shape(new[] { (ax - nx, az - nz), (bx - nx, bz - nz), (bx + nx, bz + nz), (ax + nx, az + nz) }, new[] { true, false, true, false }) { Leg = true };
        }

        static Shape Disc(double x, double z, double radius)
        {
            const int n = 24;
            var p = new (double x, double z)[n];
            var outer = new bool[n];
            for (int i = 0; i < n; i++)
            {
                double a = 2 * Math.PI * i / n;
                p[i] = (x + radius * Math.Cos(a), z + radius * Math.Sin(a));
                outer[i] = true;
            }

            return new Shape(p, outer);
        }

        // ---------------------------------------------------------------- the pavement

        void Build(TaxiNetwork network, List<(double half, double paved)> widths)
        {
            // How far from each end of an edge its centre line stops, for the curves to take over.
            var trims = new double[network.EdgeCount, 2];
            for (int e = 0; e < network.EdgeCount; e++)
            {
                int w = network.TaxiwayOf(e);
                if (w < 0) continue;
                (int a, int b) = network.EdgeEnds(e);
                (float x, float z) p = network.Nodes[a], q = network.Nodes[b];
                m_Asphalt.Add(Ribbon(p.x, p.z, q.x, q.z, widths[w].half));
                m_Paved.Add(Ribbon(p.x, p.z, q.x, q.z, widths[w].paved));
            }

            for (int n = 0; n < network.Nodes.Count; n++) Join(network, widths, n, trims);

            for (int e = 0; e < network.EdgeCount; e++)
            {
                if (network.TaxiwayOf(e) < 0) continue;
                (int a, int b) = network.EdgeEnds(e);
                (float x, float z) p = network.Nodes[a], q = network.Nodes[b];
                double dx = q.x - p.x, dz = q.z - p.z, l = Math.Sqrt(dx * dx + dz * dz), t0 = trims[e, 0] / l, t1 = 1 - trims[e, 1] / l;
                if ((t1 - t0) * l > LeastLength) m_Centre.Add(new Stroke(p.x + dx * t0, p.z + dz * t0, p.x + dx * t1, p.z + dz * t1));
            }

            foreach (double inset in new[] { EdgeLineM, SecondEdgeLineM })
            {
                foreach ((int _, Stroke s) in Outline(inset)) m_Edge.Add(s);
            }

            PlaceLights();
            Pave();
        }

        /// <summary>A junction or bend: the corner rounded, and a curve with its pavement for each turn.</summary>
        void Join(TaxiNetwork network, List<(double half, double paved)> widths, int node, double[,] trims)
        {
            (float x, float z) c = network.Nodes[node];
            var ways = new List<Way>();
            double wide = 0, second = 0, widePaved = 0, secondPaved = 0;
            foreach (int e in network.EdgesAt(node))
            {
                (int a, int b) = network.EdgeEnds(e);
                (float x, float z) o = network.Nodes[a == node ? b : a];
                double dx = o.x - c.x, dz = o.z - c.z, l = Math.Sqrt(dx * dx + dz * dz);
                if (l < 1e-3) continue;
                int t = network.TaxiwayOf(e);
                var w = new Way { Edge = e, X = dx / l, Z = dz / l, Length = l, Runway = t < 0, Letter = network.LetterOf(e) };
                if (t >= 0)
                {
                    w.Half = widths[t].half;
                    w.Paved = widths[t].paved;
                    second = Math.Max(second, Math.Min(wide, w.Half));
                    wide = Math.Max(wide, w.Half);
                    secondPaved = Math.Max(secondPaved, Math.Min(widePaved, w.Paved));
                    widePaved = Math.Max(widePaved, w.Paved);
                }

                ways.Add(w);
            }

            // As wide as the second widest: it rounds the outside of a bend, and stays inside the taxiway a wider one ends on.
            if (second > 0)
            {
                m_Asphalt.Add(Disc(c.x, c.z, second));
                m_Paved.Add(Disc(c.x, c.z, secondPaved));
            }

            var through = new bool[ways.Count];
            var trim = new double[ways.Count];
            for (int i = 0; i < ways.Count; i++) trim[i] = double.MaxValue;
            for (int i = 0; i < ways.Count; i++)
            {
                for (int j = i + 1; j < ways.Count; j++)
                {
                    if (TurnDeg(ways[i], ways[j]) < TaxiNetwork.FilletMinDeg) through[i] = through[j] = true;
                }
            }

            // A line that runs through is not cut for a curve, so the curve may reach past the next junction on it.
            for (int i = 0; i < ways.Count; i++)
            {
                if (!through[i]) continue;
                Way w = ways[i];
                w.Length = Straight(network, node, w);
                ways[i] = w;
            }

            // Two exits that cross on a runway: planes turn from one to the other nowhere there.
            bool onRunway = false;
            foreach ((Shape asphalt, Shape _, AirportRunway _) in m_Runways) onRunway |= asphalt.Holds(c.x, c.z);
            for (int i = 0; i < ways.Count; i++)
            {
                for (int j = i + 1; j < ways.Count; j++)
                {
                    Way p = ways[i], q = ways[j];
                    if (p.Runway && q.Runway || (onRunway && !p.Runway && !q.Runway)) continue;
                    double turn = TurnDeg(p, q), between = Math.PI - turn * Math.PI / 180;
                    if (turn < TaxiNetwork.FilletMinDeg || turn > MaxTurnDeg) continue;
                    double wanted = AerodromeCode.TurnRadius(p.Runway ? q.Letter : q.Runway ? p.Letter : (CodeLetter)Math.Max((int)p.Letter, (int)q.Letter));
                    double tan = Math.Tan(between / 2), tangent = Math.Min(wanted / tan, Math.Min(p.Length, q.Length) * 0.5), radius = tangent * tan;
                    // Nor onto the short end of a runway behind a link: planes line up the other way.
                    if (radius < MinRadiusM || ((p.Runway || q.Runway) && radius < wanted * 0.6)) continue;
                    double half = p.Runway ? q.Half : q.Runway ? p.Half : Math.Min(p.Half, q.Half);
                    double paved = p.Runway ? q.Paved : q.Runway ? p.Paved : Math.Min(p.Paved, q.Paved);
                    Turn(c, p, q, between, tangent, radius, half, paved);
                    trim[i] = Math.Min(trim[i], tangent);
                    trim[j] = Math.Min(trim[j], tangent);
                }
            }

            for (int i = 0; i < ways.Count; i++)
            {
                if (through[i] || trim[i] == double.MaxValue) continue;
                trims[ways[i].Edge, network.EdgeEnds(ways[i].Edge).a == node ? 0 : 1] = trim[i];
            }
        }

        /// <summary>How far one turns from one way in to the other out, degrees: 0 is straight on.</summary>
        static double TurnDeg(in Way p, in Way q) => 180 - Math.Acos(Math.Max(-1, Math.Min(1, p.X * q.X + p.Z * q.Z))) * 180 / Math.PI;

        /// <summary>How far a way runs on in a straight line, over the junctions on it, metres.</summary>
        static double Straight(TaxiNetwork network, int node, in Way way)
        {
            const double same = 0.99999;   // 0.25 degrees
            double length = way.Length;
            int edge = way.Edge, at = node;
            for (int steps = 0; steps < network.EdgeCount; steps++)
            {
                (int a, int b) = network.EdgeEnds(edge);
                at = a == at ? b : a;
                (float x, float z) c = network.Nodes[at];
                int next = -1;
                foreach (int e in network.EdgesAt(at))
                {
                    if (e == edge || network.TaxiwayOf(e) < 0 != way.Runway) continue;
                    (int i, int j) = network.EdgeEnds(e);
                    (float x, float z) o = network.Nodes[i == at ? j : i];
                    double dx = o.x - c.x, dz = o.z - c.z, l = Math.Sqrt(dx * dx + dz * dz);
                    if (l < 1e-3 || (dx * way.X + dz * way.Z) / l < same) continue;
                    next = e;
                    length += l;
                    break;
                }

                if (next < 0) break;
                edge = next;
            }

            return length;
        }

        void Turn((double x, double z) c, Way p, Way q, double between, double tangent, double radius, double half, double paved)
        {
            // The circle's middle lies on the bisector (b); s points across it, towards the second way.
            double bx = p.X + q.X, bz = p.Z + q.Z, bl = Math.Sqrt(bx * bx + bz * bz);
            bx /= bl;
            bz /= bl;
            double far = radius / Math.Sin(between / 2), ox = c.x + bx * far, oz = c.z + bz * far;
            double sx = q.X - p.X, sz = q.Z - p.Z, sl = Math.Sqrt(sx * sx + sz * sz);
            sx /= sl;
            sz /= sl;
            double sweep = Math.PI - between;
            int steps = Math.Max(2, (int)Math.Ceiling(sweep * 180 / Math.PI / ArcStepDeg));
            (double x, double z) At(double r, int k)
            {
                double phi = sweep * ((double)k / steps - 0.5), cos = Math.Cos(phi), sin = Math.Sin(phi);
                return (ox + r * (-bx * cos + sx * sin), oz + r * (-bz * cos + sz * sin));
            }

            for (int k = 0; k < steps; k++)
            {
                (double x, double z) a = At(radius, k), b = At(radius, k + 1);
                m_Centre.Add(new Stroke(a.x, a.z, b.x, b.z));
            }

            // Paved from the corner to the curve's inner edge: no island of grass between the two ways and the curve.
            m_Turns++;
            void Fan(List<Shape> into, double r)
            {
                if (!(r > 0)) return;
                (double x, double z) end = At(r, 0);
                double longest = Math.Sqrt((end.x - c.x) * (end.x - c.x) + (end.z - c.z) * (end.z - c.z));
                int rings = Math.Max(1, (int)Math.Ceiling(longest / PieceM - 1e-6));
                void Slice((double x, double z) a, (double x, double z) b, bool outer)
                {
                    if (Math.Abs((a.x - c.x) * (b.z - c.z) - (a.z - c.z) * (b.x - c.x)) * 0.5 <= LeastArea) return;
                    into.Add(new Shape(new[] { c, a, b }, new[] { false, outer, false })
                    {
                        Apex = c, Rings = rings, Turn = m_Turns, Middle = (ox, oz), Radius = r,
                        From = ((a.x - ox) / r, (a.z - oz) / r), To = ((b.x - ox) / r, (b.z - oz) / r),
                    });
                }

                // The first and last end square to their ways, so the ways' edge lines stop where the curve's begin.
                Slice((c.x + p.X * tangent, c.z + p.Z * tangent), end, false);
                for (int k = 0; k < steps; k++) Slice(At(r, k), At(r, k + 1), true);
                Slice(At(r, steps), (c.x + q.X * tangent, c.z + q.Z * tangent), false);
            }

            Fan(m_Asphalt, radius - half);
            Fan(m_Paved, radius - paved);
        }

        // ---------------------------------------------------------------- the outline

        /// <summary>
        /// The outline of all the asphalt together, <paramref name="inset"/> metres in from its edge (below 0: out),
        /// without what lies on a runway: each shape's outer edges, less what is inside another shape.
        /// </summary>
        List<(int shape, Stroke line)> Outline(double inset)
        {
            const double tie = 0.001;
            var list = new List<(int shape, Stroke line)>();
            var cuts = new List<(double lo, double hi)>();
            double more = Math.Max(0, -inset), reach = more + 0.01;
            for (int i = 0; i < m_Asphalt.Count; i++)
            {
                Shape s = m_Asphalt[i];
                for (int e = 0; e < s.P.Length; e++)
                {
                    if (!s.Outer[e] || s.C[e] == double.MaxValue) continue;
                    (double x, double z) p = s.P[e], q = s.P[(e + 1) % s.P.Length];
                    // Longer than the edge at first: drawn out, a round shape's edges grow.
                    double ex = -s.Nz[e] * more, ez = s.Nx[e] * more;
                    double x0 = p.x - s.Nx[e] * inset - ex, z0 = p.z - s.Nz[e] * inset - ez, x1 = q.x - s.Nx[e] * inset + ex, z1 = q.z - s.Nz[e] * inset + ez;
                    double t0 = 0, t1 = 1;
                    if (s.Turn > 0)
                    {
                        // A turn's edge is its curve drawn in, whole: its slices are not square to it.
                        double r = s.Radius + inset;
                        if (r <= 0) continue;
                        (x0, z0) = (s.Middle.x + s.From.x * r, s.Middle.z + s.From.z * r);
                        (x1, z1) = (s.Middle.x + s.To.x * r, s.Middle.z + s.To.z * r);
                    }
                    else if (!s.Clip(x0, z0, x1, z1, inset, 0, e, out t0, out t1)) continue;

                    double dx = x1 - x0, dz = z1 - z0, l = Math.Sqrt(dx * dx + dz * dz);
                    cuts.Clear();
                    for (int j = 0; j < m_Asphalt.Count; j++)
                    {
                        // Where two shapes share an edge, the first one's is kept.
                        if (j != i && (s.Turn == 0 || m_Asphalt[j].Turn != s.Turn) && m_Asphalt[j].Near(x0, z0, x1, z1, reach) && m_Asphalt[j].Clip(x0, z0, x1, z1, inset, j < i ? tie : -tie, -1, out double u0, out double u1)) cuts.Add((u0, u1));
                    }

                    foreach ((Shape asphalt, Shape paved, AirportRunway _) in m_Runways)
                    {
                        Shape r = inset < 0 ? paved : asphalt;
                        if (r.Near(x0, z0, x1, z1, 0) && r.Clip(x0, z0, x1, z1, 0, 0, -1, out double u0, out double u1)) cuts.Add((u0, u1));
                    }

                    cuts.Sort((a, b) => a.lo.CompareTo(b.lo));
                    cuts.Add((t1, t1));
                    double at = t0;
                    foreach ((double lo, double hi) in cuts)
                    {
                        double to = Math.Min(lo, t1);
                        if ((to - at) * l > LeastLength) list.Add((i, new Stroke(x0 + dx * at, z0 + dz * at, x0 + dx * to, z0 + dz * to)));
                        at = Math.Max(at, hi);
                    }
                }
            }

            return list;
        }

        void PlaceLights()
        {
            double since = 0;   // along the curves, whose edges are short
            foreach ((int shape, Stroke s) in Outline(-LightOutM))
            {
                if (m_Asphalt[shape].Leg)
                {
                    if (s.Length < 5) continue;
                    int n = Math.Max(1, (int)Math.Round(s.Length / LightStepM));
                    for (int k = 0; k < n; k++) m_Lights.Add((s.X0 + (s.X1 - s.X0) * (k + 0.5) / n, s.Z0 + (s.Z1 - s.Z0) * (k + 0.5) / n));
                    continue;
                }

                since += s.Length;
                if (since < LightStepM * 0.5) continue;
                since = 0;
                m_Lights.Add(((s.X0 + s.X1) * 0.5, (s.Z0 + s.Z1) * 0.5));
            }
        }

        // ---------------------------------------------------------------- the pieces

        void Pave()
        {
            var runwayAsphalt = new List<Shape>();
            var under = new List<Shape>(m_Asphalt);
            foreach ((Shape asphalt, Shape paved, AirportRunway _) in m_Runways)
            {
                runwayAsphalt.Add(asphalt);
                under.Add(paved);
            }

            foreach (Shape s in m_Paved)
            {
                foreach ((double x, double z)[] part in Stretches(s)) Cut(PavingKind.Shoulder, part, under);
            }

            foreach (Shape s in m_Asphalt)
            {
                foreach ((double x, double z)[] part in Stretches(s)) Cut(PavingKind.Asphalt, part, runwayAsphalt);
            }

            foreach (Stroke s in m_Centre) Paint(s);
            foreach (Stroke s in m_Edge) Paint(s);
        }

        void Paint(Stroke s)
        {
            foreach ((double x, double z)[] part in Stretches(Ribbon(s.X0, s.Z0, s.X1, s.Z1, LineWidthM * 0.5))) m_Pieces.Add(new Piece(PavingKind.Line, part));
        }

        /// <summary>
        /// A shape in pieces of at most about <see cref="PieceM"/> both ways, so wide pavement follows the ground as
        /// closely as the lines on it and never covers them: a straight in stretches and strips, another shape halved
        /// across its longest way until it is small.
        /// </summary>
        static IEnumerable<(double x, double z)[]> Stretches(Shape s)
        {
            if (s.Rings > 0)
            {
                int at = Array.IndexOf(s.P, s.Apex);
                (double x, double z) p = s.P[(at + 1) % 3], q = s.P[(at + 2) % 3];
                (double x, double z) Out((double x, double z) to, int ring) =>
                    (s.Apex.x + (to.x - s.Apex.x) * ring / s.Rings, s.Apex.z + (to.z - s.Apex.z) * ring / s.Rings);
                yield return new[] { s.Apex, Out(p, 1), Out(q, 1) };
                for (int k = 1; k < s.Rings; k++) yield return new[] { Out(p, k), Out(p, k + 1), Out(q, k + 1), Out(q, k) };
                yield break;
            }

            if (!s.Leg)
            {
                var halves = new Stack<(double x, double z)[]>();
                halves.Push(s.P);
                while (halves.Count > 0)
                {
                    (double x, double z)[] p = halves.Pop();
                    double most = 0, dx = 0, dz = 0, mx = 0, mz = 0;
                    for (int i = 0; i < p.Length; i++)
                    {
                        for (int k = i + 1; k < p.Length; k++)
                        {
                            double x = p[k].x - p[i].x, z = p[k].z - p[i].z, d = x * x + z * z;
                            if (d <= most) continue;
                            most = d;
                            (dx, dz, mx, mz) = (x, z, (p[i].x + p[k].x) * 0.5, (p[i].z + p[k].z) * 0.5);
                        }
                    }

                    if (most <= 2 * PieceM * PieceM)
                    {
                        yield return p;
                        continue;
                    }

                    double l = Math.Sqrt(most);
                    Split(p, dx / l, dz / l, (dx * mx + dz * mz) / l, out (double x, double z)[] one, out (double x, double z)[] other);
                    if (one != null) halves.Push(one);
                    if (other != null) halves.Push(other);
                }

                yield break;
            }

            (double x, double z) a = s.P[0], b = s.P[1], e = s.P[3];
            int n = PiecesOf(a, b), strips = PiecesOf(a, e);
            (double x, double z) At(double t, double u) => (a.x + (b.x - a.x) * t + (e.x - a.x) * u, a.z + (b.z - a.z) * t + (e.z - a.z) * u);
            for (int k = 0; k < n; k++)
            {
                double t = (double)k / n, t1 = (double)(k + 1) / n;
                for (int i = 0; i < strips; i++)
                {
                    double u = (double)i / strips, u1 = (double)(i + 1) / strips;
                    yield return new[] { At(t, u), At(t1, u), At(t1, u1), At(t, u1) };
                }
            }
        }

        static int PiecesOf((double x, double z) p, (double x, double z) q) =>
            Math.Max(1, (int)Math.Ceiling(Math.Sqrt((q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z)) / PieceM - 1e-6));

        /// <summary>Adds what is left of a convex polygon outside every one of <paramref name="holes"/>, in convex pieces.</summary>
        void Cut(PavingKind kind, (double x, double z)[] polygon, List<Shape> holes)
        {
            double x0 = double.MaxValue, z0 = double.MaxValue, x1 = double.MinValue, z1 = double.MinValue;
            foreach ((double x, double z) in polygon)
            {
                x0 = Math.Min(x0, x);
                x1 = Math.Max(x1, x);
                z0 = Math.Min(z0, z);
                z1 = Math.Max(z1, z);
            }

            var left = new List<(double x, double z)[]> { polygon };
            foreach (Shape h in holes)
            {
                if (left.Count == 0) return;
                if (!h.Near(x0, z0, x1, z1, 0)) continue;
                var next = new List<(double x, double z)[]>();
                foreach ((double x, double z)[] part in left)
                {
                    if (!Overlaps(part, h))
                    {
                        next.Add(part);
                        continue;
                    }

                    // Split off what lies outside each of its edges in turn; what remains is inside it.
                    (double x, double z)[] rest = part;
                    for (int e = 0; e < h.P.Length && rest != null; e++)
                    {
                        if (h.C[e] == double.MaxValue) continue;
                        Split(rest, h.Nx[e], h.Nz[e], h.C[e], out (double x, double z)[] inside, out (double x, double z)[] outside);
                        if (outside != null) next.Add(outside);
                        rest = inside;
                    }
                }

                left = next;
            }

            foreach ((double x, double z)[] part in left) m_Pieces.Add(new Piece(kind, part));
        }

        static bool Overlaps((double x, double z)[] part, Shape h)
        {
            for (int e = 0; e < h.P.Length; e++)
            {
                if (h.C[e] == double.MaxValue) continue;
                bool all = true;
                foreach ((double x, double z) in part) all &= h.Nx[e] * x + h.Nz[e] * z >= h.C[e] - 1e-4;
                if (all) return false;
            }

            return true;
        }

        static void Split((double x, double z)[] p, double nx, double nz, double c, out (double x, double z)[] inside, out (double x, double z)[] outside)
        {
            var a = new List<(double x, double z)>();
            var b = new List<(double x, double z)>();
            for (int i = 0; i < p.Length; i++)
            {
                (double x, double z) v = p[i], w = p[(i + 1) % p.Length];
                double dv = nx * v.x + nz * v.z - c, dw = nx * w.x + nz * w.z - c;
                if (dv <= 0) a.Add(v);
                if (dv >= 0) b.Add(v);
                if (dv * dw >= 0) continue;
                double t = dv / (dv - dw);
                (double x, double z) m = (v.x + (w.x - v.x) * t, v.z + (w.z - v.z) * t);
                a.Add(m);
                b.Add(m);
            }

            inside = Area(a) > LeastArea ? a.ToArray() : null;
            outside = Area(b) > LeastArea ? b.ToArray() : null;
        }

        /// <summary>A polygon's area, m².</summary>
        public static double Area(IReadOnlyList<(double x, double z)> p)
        {
            double a = 0;
            for (int i = 1; i + 1 < p.Count; i++) a += (p[i].x - p[0].x) * (p[i + 1].z - p[0].z) - (p[i].z - p[0].z) * (p[i + 1].x - p[0].x);
            return Math.Abs(a) * 0.5;
        }
    }
}
