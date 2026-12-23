using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;

namespace OpenSquare.Tests
{
    /// <summary>
    /// The airspace book is built with shortcuts (issue #1529: pieces of one
    /// airport skipped together, a level tried against what the earlier ones
    /// left). Here it is built the plain way as well, as it was first written:
    /// every pair of pieces, every level worked out again. Both must agree to
    /// the last bit, on several layouts.
    /// </summary>
    public class AirspaceBuildTests
    {
        struct Level
        {
            public double R0, R1, Height;
            public bool Above;
        }

        sealed class Crossing
        {
            public int P, Q;
            public double X, Z, RP, RQ;
            public bool Timed;
        }

        /// <summary>The plain way: from the book's unlevelled paths to its crossings and levels.</summary>
        sealed class Plain
        {
            readonly IReadOnlyList<AirspacePath> m_Paths;
            readonly List<Level>[] m_Levels;
            public readonly List<Crossing> Crossings = new List<Crossing>();

            public Plain(IReadOnlyList<AirspacePath> paths)
            {
                m_Paths = paths;
                m_Levels = paths.Select(_ => new List<Level>()).ToArray();
                FindCrossings();
                Separate();
            }

            void FindCrossings()
            {
                var found = new List<Crossing>();
                for (int p = 0; p < m_Paths.Count; p++)
                {
                    for (int q = p + 1; q < m_Paths.Count; q++)
                    {
                        if (m_Paths[p].Key.AirfieldId == m_Paths[q].Key.AirfieldId) continue;
                        FlightPath fp = m_Paths[p].Raw, fq = m_Paths[q].Raw;
                        for (int kp = 0; kp + 1 < fp.Count; kp++)
                        {
                            for (int kq = 0; kq + 1 < fq.Count; kq++)
                            {
                                if (!Intersect(fp[kp], fp[kp + 1], fq[kq], fq[kq + 1], out double t, out double u)) continue;
                                double sp = fp.DistanceAt(kp) + (fp.DistanceAt(kp + 1) - fp.DistanceAt(kp)) * t;
                                double sq = fq.DistanceAt(kq) + (fq.DistanceAt(kq + 1) - fq.DistanceAt(kq)) * u;
                                found.Add(new Crossing
                                {
                                    P = p, Q = q, X = fp[kp].X + (fp[kp + 1].X - fp[kp].X) * t, Z = fp[kp].Z + (fp[kp + 1].Z - fp[kp].Z) * t,
                                    RP = m_Paths[p].RAt(sp, fp.Length, m_Paths[p].RLift), RQ = m_Paths[q].RAt(sq, fq.Length, m_Paths[q].RLift),
                                });
                            }
                        }
                    }
                }

                Crossing last = null;
                foreach (Crossing c in found.OrderBy(c => c.P).ThenBy(c => c.Q).ThenBy(c => c.RP).ThenBy(c => c.RQ))
                {
                    if (last != null && last.P == c.P && last.Q == c.Q && Math.Abs(c.RP - last.RP) < AirspaceBook.SeparationM) continue;
                    Crossings.Add(c);
                    last = c;
                }
            }

            static bool Intersect(FlightPoint a0, FlightPoint a1, FlightPoint b0, FlightPoint b1, out double t, out double u)
            {
                t = u = 0;
                double rx = a1.X - a0.X, rz = a1.Z - a0.Z, sx = b1.X - b0.X, sz = b1.Z - b0.Z;
                double den = rx * sz - rz * sx;
                if (Math.Abs(den) < 1e-9) return false;
                double qx = b0.X - a0.X, qz = b0.Z - a0.Z;
                t = (qx * sz - qz * sx) / den;
                u = (qx * rz - qz * rx) / den;
                return t >= 0 && t <= 1 && u >= 0 && u <= 1;
            }

            bool LevelAt(int path, double r, double y, out double levelled)
            {
                AirspacePath p = m_Paths[path];
                double low = double.NegativeInfinity, high = double.PositiveInfinity;
                foreach (Level l in m_Levels[path])
                {
                    double d = r < l.R0 ? l.R0 - r : r > l.R1 ? r - l.R1 : 0;
                    if (l.Above) low = Math.Max(low, l.Height - AirspaceBook.LevelGradient * d);
                    else high = Math.Min(high, l.Height + AirspaceBook.LevelGradient * d);
                }

                levelled = y;
                if (low > high + 1e-9) return false;
                bool isFixed = p.Departure ? y < p.Elevation + AirspaceBook.MinLevelM - 1e-9 : r <= p.RFix + 1e-9;
                if (isFixed) return !(y < low - 1e-6) && !(y > high + 1e-6);
                if (levelled < low) levelled = low;
                if (levelled > high) levelled = high;
                return true;
            }

            public double HeightAt(int path, double r)
            {
                AirspacePath p = m_Paths[path];
                LevelAt(path, r, p.Raw.PointAt(p.Departure ? r - p.RLift : p.Raw.Length - r).Y, out double y);
                return y;
            }

            /// <summary>The levelled path's points: those of the unlevelled one and more, at most 100 m apart.</summary>
            public List<FlightPoint> Levelled(int path, out bool flyable)
            {
                AirspacePath p = m_Paths[path];
                FlightPath raw = p.Raw;
                var points = new List<FlightPoint>();
                double ceiling = p.Elevation + FlightPlans.RouteHeightM + AirspaceBook.MaxRaiseM + 1e-6;
                flyable = true;
                for (int i = 0; i < raw.Count; i++)
                {
                    bool last = i + 1 == raw.Count;
                    double piece = last ? 0 : raw.DistanceAt(i + 1) - raw.DistanceAt(i);
                    int pieces = Math.Max(1, (int)Math.Ceiling(piece / AirspaceBook.PieceM));
                    for (int k = 0; k < pieces; k++)
                    {
                        double t = k / (double)pieces;
                        FlightPoint pt = last ? raw[i] : FlightPoint.Lerp(raw[i], raw[i + 1], t);
                        if (!LevelAt(path, p.RAt(raw.DistanceAt(i) + piece * t, raw.Length, p.RLift), pt.Y, out double y) || y > ceiling) flyable = false;
                        points.Add(pt.WithY(y));
                    }
                }

                return points;
            }

            bool Apart(Crossing c) => Math.Abs(HeightAt(c.P, c.RP) - HeightAt(c.Q, c.RQ)) >= AirspaceBook.LevelStepM - 1e-6;

            void Separate()
            {
                var apart = new bool[Crossings.Count];
                for (int i = 0; i < Crossings.Count; i++)
                {
                    Crossing c = Crossings[i];
                    if (apart[i] = Apart(c)) continue;
                    c.Timed = true;
                    double hp = HeightAt(c.P, c.RP), hq = HeightAt(c.Q, c.RQ);
                    // A climb under the other path, an approach over it, an approach under it, a climb over it; each for either path.
                    for (int option = 0; option < 8 && c.Timed; option++)
                    {
                        bool first = option % 2 == 0, departure = option < 2 || option > 5, above = option / 2 % 2 == 1;
                        int index = first ? c.P : c.Q;
                        AirspacePath x = m_Paths[index];
                        if (x.Departure != departure) continue;
                        double rx = first ? c.RP : c.RQ, other = first ? hq : hp;
                        double height = above ? other + AirspaceBook.LevelStepM : other - AirspaceBook.LevelStepM;
                        if (!above && height < x.Elevation + AirspaceBook.MinLevelM) continue;
                        if (above && height > x.Elevation + FlightPlans.RouteHeightM + AirspaceBook.MaxRaiseM) continue;
                        m_Levels[index].Add(new Level { R0 = rx - AirspaceBook.SeparationM, R1 = rx + AirspaceBook.SeparationM, Height = height, Above = above });
                        Levelled(index, out bool flyable);
                        if (flyable && Apart(c) && !Crossings.Where((o, k) => apart[k] && (o.P == index || o.Q == index) && !Apart(o)).Any())
                        {
                            c.Timed = false;
                            apart[i] = true;
                        }
                        else m_Levels[index].RemoveAt(m_Levels[index].Count - 1);
                    }
                }

                foreach (Crossing c in Crossings) c.Timed = c.Timed && !Apart(c);
            }

            public int LevelCount(int path) => m_Levels[path].Count;
        }

        /// <summary>An airport of <paramref name="runways"/> parallel or crossing runways round a point.</summary>
        static Airfield Field(long id, double x, double z, double angle, int runways, bool crossing, int routes, double turn, double elevation)
        {
            var f = new Airfield(id);
            for (int i = 0; i < runways; i++)
            {
                double a = angle + (crossing ? i * 1.1 : 0), off = crossing ? 0 : i * 500, ux = Math.Cos(a), uz = Math.Sin(a);
                double cx = x - Math.Sin(angle) * off, cz = z + Math.Cos(angle) * off;
                f.Runways.Add(new Runway(cx - ux * 1400, cz - uz * 1400, cx + ux * 1400, cz + uz * 1400, elevation));
            }

            for (int b = 0; b < routes; b++) f.RouteBearings.Add((b * 360.0 / routes + turn) % 360);
            return f;
        }

        static IEnumerable<TestCaseData> Layouts()
        {
            var small = new FlightBounds(-5000, -5000, 5000, 5000);
            var wide = new FlightBounds(-9000, -7000, 9000, 7000);
            yield return new TestCaseData(new[] { Field(1, -2500, -2500, 0, 1, false, 4, 0, 10), Field(2, 2500, 0, Math.PI / 2, 1, false, 4, 0, 30) }, small)
                .SetName("TheBookIsAsBuiltThePlainWay: two airports at right angles");
            yield return new TestCaseData(new[] { Field(7, -2500, 0, 0, 2, false, 3, 15, 0), Field(3, 2500, 0, 0, 2, false, 3, 15, 0) }, small)
                .SetName("TheBookIsAsBuiltThePlainWay: runways in line with each other");
            yield return new TestCaseData(new[] { Field(1, -5000, -3000, 0.3, 2, true, 3, 5, 0), Field(2, 0, 3000, 1.2, 1, false, 4, 40, 55), Field(3, 5000, -2500, 2.5, 2, false, 3, 77, 120) }, wide)
                .SetName("TheBookIsAsBuiltThePlainWay: three airports, several runways");
            yield return new TestCaseData(new[] { Field(4, -4000, 0, 0.7, 1, false, 0, 0, 5), Field(5, 0, 0, 1.4, 1, false, 0, 0, 5), Field(6, 4000, 0, 2.1, 1, false, 0, 0, 5) }, small)
                .SetName("TheBookIsAsBuiltThePlainWay: no air routes");
            yield return new TestCaseData(new[] { Field(1, 0, 0, 0, 2, true, 4, 0, 0) }, small).SetName("TheBookIsAsBuiltThePlainWay: one airport alone");
        }

        [TestCaseSource(nameof(Layouts))]
        public void TheBookIsAsBuiltThePlainWay(Airfield[] fields, FlightBounds bounds)
        {
            var book = new AirspaceBook();
            book.Update(fields, bounds);
            var plain = new Plain(book.Paths);

            string Of(int p, int q, double x, double z, double rp, double rq, bool timed, double hp, double hq) => $"{p} {q} {x:R} {z:R} {rp:R} {rq:R} {timed} {hp:R} {hq:R}";
            Assert.That(book.Crossings.Select(c => Of(c.P, c.Q, c.X, c.Z, c.RP, c.RQ, c.Separation == AirspaceSeparation.Timed, c.HeightP, c.HeightQ)),
                Is.EqualTo(plain.Crossings.Select(c => Of(c.P, c.Q, c.X, c.Z, c.RP, c.RQ, c.Timed, plain.HeightAt(c.P, c.RP), plain.HeightAt(c.Q, c.RQ)))));
            TestContext.Out.WriteLine($"{book.Paths.Count} paths, {book.Crossings.Count} crossings, {book.Crossings.Count(c => c.Separation == AirspaceSeparation.Timed)} timed, " +
                                      $"{book.Paths.Sum(p => p.LevelCount)} levels");
            for (int i = 0; i < book.Paths.Count; i++)
            {
                AirspacePath p = book.Paths[i];
                Assert.That(p.LevelCount, Is.EqualTo(plain.LevelCount(i)), p.ToString());
                Assert.That(p.Timed, Is.EqualTo(Enumerable.Range(0, book.Crossings.Count)
                    .Where(k => book.Crossings[k].Separation == AirspaceSeparation.Timed && (book.Crossings[k].P == i || book.Crossings[k].Q == i))
                    .OrderBy(k => book.Crossings[k].P == i ? book.Crossings[k].RP : book.Crossings[k].RQ).ThenBy(k => k)), p.ToString());
                FlightPath expected = p.LevelCount == 0 ? p.Raw : new FlightPath(plain.Levelled(i, out _));
                Assert.That(p.Path.Count, Is.EqualTo(expected.Count), p.ToString());
                for (int k = 0; k < expected.Count; k++) Assert.That(p.Path[k], Is.EqualTo(expected[k]), p.ToString());
            }
        }
    }
}
