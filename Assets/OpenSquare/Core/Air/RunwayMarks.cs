using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>One painted stroke of a runway's designator (issue #1447): its two ends on the map and its width, metres.</summary>
    public readonly struct RunwayStroke
    {
        /// <summary>The runway it is on, an index into <see cref="AirportLayout.Runways"/>.</summary>
        public readonly int Runway;
        public readonly PlacingLine Line;
        public readonly float WidthM;

        /// <summary>
        /// The height of the runway's piece it is painted on, metres above sea level: the pieces are laid flat,
        /// each at its middle's height, so on a sloping runway the grade itself runs through them.
        /// </summary>
        public readonly float Elevation;

        public RunwayStroke(int runway, in PlacingLine line, float widthM, float elevation)
        {
            Runway = runway;
            Line = line;
            WidthM = widthM;
            Elevation = elevation;
        }
    }

    /// <summary>How well two runways work together, for the colour of the line between them.</summary>
    public enum PairStanding : byte
    {
        /// <summary>Each works on its own (independent, segregated).</summary>
        Free,

        /// <summary>They keep planes apart across the two (dependent, departures only, close, crossing, converging).</summary>
        Held,

        /// <summary>Too close to be laid out so.</summary>
        Refused,
    }

    /// <summary>Two runways of an airport and how they work together, with where to draw it (issue #1447).</summary>
    public readonly struct RunwayPairMark
    {
        /// <summary>The two runways' names, "09L/27R".</summary>
        public readonly string A, B;
        public readonly RunwayPair Pair;

        /// <summary>Between the two centre lines, across them; a point where they cross.</summary>
        public readonly PlacingLine Line;

        public RunwayPairMark(string a, string b, in RunwayPair pair, in PlacingLine line)
        {
            A = a;
            B = b;
            Pair = pair;
            Line = line;
        }

        public PairStanding Standing => RunwayMarks.StandingOf(Pair.Link);
    }

    /// <summary>
    /// What is drawn on an airport's runways (issue #1447; docs/AVIATION.md
    /// "Several runways"): each end's designator with its L, C or R as painted
    /// strokes, read by a landing pilot, and each pair of runways with the class
    /// they work in. Plain geometry from the layout.
    /// </summary>
    public static class RunwayMarks
    {
        /// <summary>The painted numbers' height, width and stroke, and the gap between them, metres. Annex 14 has them 9 m or taller; 15 m reads from the camera's distance [E].</summary>
        public const float HeightM = 15f, WidthM = 5f, StrokeM = 1.3f, GapM = 3f;

        /// <summary>How far in from the threshold the first of them starts, metres: past the threshold's own markings (a 60 m piece).</summary>
        public const float FromThresholdM = 66f;

        /// <summary>The designators of every runway end wide and long enough to hold them.</summary>
        public static List<RunwayStroke> Designators(AirportLayout layout)
        {
            var list = new List<RunwayStroke>();
            if (layout == null) return list;
            foreach (RunwayEnd e in layout.RunwayEnds)
            {
                int index = IndexOf(layout, e.PartId);
                AirportRunway rw = layout.Runways[index].Geometry;
                if (rw.LengthM < 4 * FromThresholdM || rw.WidthM < 2 * WidthM + GapM) continue;
                double h = e.HeadingDeg * Math.PI / 180, fx = Math.Sin(h), fz = Math.Cos(h);
                float x = e.X, z = e.Z;
                string number = e.Designator.Length > 2 ? e.Designator.Substring(0, 2) : e.Designator, letter = e.Designator.Length > 2 ? e.Designator.Substring(2) : string.Empty;
                // The pilot reads the number above its letter: the letter lies nearer the threshold.
                float from = FromThresholdM;
                foreach (string line in new[] { letter, number })
                {
                    if (line.Length == 0) continue;
                    float wide = line.Length * WidthM + (line.Length - 1) * GapM;
                    for (int i = 0; i < line.Length; i++)
                    {
                        float left = -wide * 0.5f + i * (WidthM + GapM);
                        foreach ((float u0, float v0, float u1, float v1) in Strokes(line[i]))
                        {
                            double a0 = left + u0 * WidthM, t0 = from + v0 * HeightM, a1 = left + u1 * WidthM, t1 = from + v1 * HeightM;
                            var stroke = new PlacingLine((float)(x + fx * t0 + fz * a0), (float)(z + fz * t0 - fx * a0),
                                (float)(x + fx * t1 + fz * a1), (float)(z + fz * t1 - fx * a1));
                            list.Add(new RunwayStroke(index, stroke, StrokeM, PieceHeight(layout.Runways[index], stroke)));
                        }
                    }

                    from += HeightM + GapM * 2;
                }
            }

            return list;
        }

        /// <summary>
        /// The height of the runway piece under a stroke's middle, as <see cref="AirportLayout"/> lays them:
        /// whole pieces over a part's length, an old airport's 60 m each from its end A.
        /// </summary>
        static float PieceHeight(LaidRunway runway, in PlacingLine s)
        {
            AirportRunway g = runway.Geometry;
            int n = Math.Max(2, (int)Math.Round(g.LengthM / AirportLayout.RunwayPieceM));
            float piece = runway.Part != null ? g.LengthM / n : AirportLayout.RunwayPieceM, half = g.LengthM * 0.5f;
            g.ToLocal((s.X0 + s.X1) * 0.5f, (s.Z0 + s.Z1) * 0.5f, out float along, out float _);
            int i = Math.Max(0, Math.Min(n - 1, (int)Math.Floor((along + half) / piece)));
            return g.HeightAt(-half + piece * (i + 0.5f));
        }

        /// <summary>A character's strokes in a box of 1 by 1, from the bottom left; none for one it has not.</summary>
        public static IReadOnlyList<(float u0, float v0, float u1, float v1)> Strokes(char c)
        {
            var s = new List<(float, float, float, float)>();
            void Top() => s.Add((0f, 1f, 1f, 1f));
            void Middle() => s.Add((0f, 0.5f, 1f, 0.5f));
            void Bottom() => s.Add((0f, 0f, 1f, 0f));
            void Left() => s.Add((0f, 0f, 0f, 1f));
            void Right() => s.Add((1f, 0f, 1f, 1f));
            void UpperLeft() => s.Add((0f, 0.5f, 0f, 1f));
            void UpperRight() => s.Add((1f, 0.5f, 1f, 1f));
            void LowerLeft() => s.Add((0f, 0f, 0f, 0.5f));
            void LowerRight() => s.Add((1f, 0f, 1f, 0.5f));
            switch (c)
            {
                case '0': Top(); Bottom(); Left(); Right(); break;
                case '1': s.Add((0.5f, 0f, 0.5f, 1f)); s.Add((0.15f, 0.8f, 0.5f, 1f)); break;
                case '2': Top(); Middle(); Bottom(); UpperRight(); LowerLeft(); break;
                case '3': Top(); Middle(); Bottom(); Right(); break;
                case '4': Middle(); UpperLeft(); Right(); break;
                case '5': Top(); Middle(); Bottom(); UpperLeft(); LowerRight(); break;
                case '6': Top(); Middle(); Bottom(); Left(); LowerRight(); break;
                case '7': Top(); s.Add((1f, 1f, 0.35f, 0f)); break;
                case '8': Top(); Middle(); Bottom(); Left(); Right(); break;
                case '9': Top(); Middle(); Bottom(); UpperLeft(); Right(); break;
                case 'L': Left(); Bottom(); break;
                case 'C': Top(); Left(); Bottom(); break;
                case 'R': Left(); Top(); Middle(); UpperRight(); s.Add((0.3f, 0.5f, 1f, 0f)); break;
            }

            return s;
        }

        static int IndexOf(AirportLayout layout, int partId)
        {
            for (int i = 0; i < layout.Runways.Count; i++)
            {
                if (layout.Runways[i].PartId == partId) return i;
            }

            return 0;
        }

        // ---------------------------------------------------------------- the pairs

        /// <summary>A runway's name, "09L/27R", with its letters among the airport's.</summary>
        public static string NameOf(AirportLayout layout, int partId)
        {
            string name = string.Empty;
            foreach (RunwayEnd e in layout.RunwayEnds)
            {
                if (e.PartId == partId) name = name.Length == 0 ? e.Designator : name + "/" + e.Designator;
            }

            return name;
        }

        public static PairStanding StandingOf(RunwayLink link) =>
            link == RunwayLink.Independent || link == RunwayLink.Segregated ? PairStanding.Free
            : link == RunwayLink.TooClose ? PairStanding.Refused : PairStanding.Held;

        /// <summary>Every two runways of an airport, in the order of its runways, and how they work together.</summary>
        public static List<RunwayPairMark> Pairs(AirportLayout layout, RunwayRules rules = null)
        {
            var list = new List<RunwayPairMark>();
            if (layout == null) return list;
            for (int i = 0; i < layout.Runways.Count; i++)
            {
                for (int j = i + 1; j < layout.Runways.Count; j++)
                {
                    Runway a = layout.Runways[i].ToFlightRunway(), b = layout.Runways[j].ToFlightRunway();
                    RunwayPair pair = RunwayLayout.Pair(a, b, true, rules);
                    list.Add(new RunwayPairMark(NameOf(layout, layout.Runways[i].PartId), NameOf(layout, layout.Runways[j].PartId), pair,
                        Across(layout.Runways[i].Geometry, layout.Runways[j].Geometry, pair)));
                }
            }

            return list;
        }

        /// <summary>
        /// Where the pair is drawn: for parallels straight across from one centre line to
        /// the other, at the middle of the stretch they lie side by side (or between their
        /// middles); for the others between their nearest points, the crossing itself when they cross.
        /// </summary>
        static PlacingLine Across(in AirportRunway a, in AirportRunway b, in RunwayPair pair)
        {
            if (pair.Parallel)
            {
                b.End(0, out float bx0, out float bz0, out float _);
                b.End(1, out float bx1, out float bz1, out float _);
                a.ToLocal(bx0, bz0, out float s0, out float _);
                a.ToLocal(bx1, bz1, out float s1, out float _);
                float half = a.LengthM * 0.5f, lo = Math.Max(-half, Math.Min(s0, s1)), hi = Math.Min(half, Math.Max(s0, s1));
                a.ToWorld((lo + hi) * 0.5f, 0f, out float x, out float z);
                b.ToLocal(x, z, out float along, out float _);
                b.ToWorld(along, 0f, out float ox, out float oz);
                return new PlacingLine(x, z, ox, oz);
            }

            // The nearest two points: walk each centre line's own nearest point to the other until they settle.
            float at = 0f, on = 0f;
            float px = 0f, pz = 0f, qx = 0f, qz = 0f;
            if (Meet(a, b, out float mx, out float mz)) return new PlacingLine(mx, mz, mx, mz);
            for (int k = 0; k < 32; k++)
            {
                a.ToWorld(at, 0f, out px, out pz);
                b.ToLocal(px, pz, out on, out float _);
                on = Math.Max(-b.LengthM * 0.5f, Math.Min(b.LengthM * 0.5f, on));
                b.ToWorld(on, 0f, out qx, out qz);
                a.ToLocal(qx, qz, out at, out float _);
                at = Math.Max(-a.LengthM * 0.5f, Math.Min(a.LengthM * 0.5f, at));
            }

            a.ToWorld(at, 0f, out px, out pz);
            return new PlacingLine(px, pz, qx, qz);
        }

        /// <summary>Where two centre lines cross on both runways.</summary>
        static bool Meet(in AirportRunway a, in AirportRunway b, out float x, out float z)
        {
            x = z = 0f;
            double den = a.DirX * (double)b.DirZ - a.DirZ * (double)b.DirX;
            if (Math.Abs(den) < 1e-6) return false;
            double dx = b.CentreX - a.CentreX, dz = b.CentreZ - a.CentreZ;
            double t = (dx * b.DirZ - dz * b.DirX) / den, u = (dx * a.DirZ - dz * a.DirX) / den;
            if (Math.Abs(t) > a.LengthM * 0.5 || Math.Abs(u) > b.LengthM * 0.5) return false;
            a.ToWorld((float)t, 0f, out x, out z);
            return true;
        }
    }
}
