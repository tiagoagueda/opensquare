using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NUnit.Framework;
using OpenSquare.Core.Rail;

namespace OpenSquare.Tests
{
    /// <summary>
    /// Where railway sleepers lie (#1176), without Unity: one size, height and
    /// spacing along segments and through junctions, their length following the
    /// gauge, and long switch timbers square to the straight road under both
    /// roads of a switch.
    /// </summary>
    public class SleeperLayoutTests
    {
        const float Standard = 1.435f, Metre = 1.0f, Broad = 1.668f;

        static List<Vector3> Straight(float length, float x = 0f)
        {
            var path = new List<Vector3>();
            for (float d = 0f; d <= length + 1e-3f; d += 1f) path.Add(new Vector3(x, 0f, d));
            return path;
        }

        /// <summary>A diverging road leaving the straight one north from the origin to the east, as a switch's curve does (x = d² / 2R).</summary>
        static List<Vector3> Diverging(float radius, float length)
        {
            var path = new List<Vector3>();
            for (float d = 0f; d <= length + 1e-3f; d += 1f) path.Add(new Vector3(d * d / (2f * radius), 0f, d));
            return path;
        }

        static SleeperTrack Track(List<Vector3> path, bool diverging = false, float gauge = Standard) =>
            new SleeperTrack { Path = path, Diverging = diverging, GaugeMetres = gauge };

        [Test]
        public void SleeperLengthFollowsTheGauge()
        {
            Assert.That(SleeperLayout.LengthFor(Standard), Is.EqualTo(SleeperLayout.StandardLength).Within(1e-4f));
            Assert.That(SleeperLayout.LengthFor(Metre), Is.LessThan(SleeperLayout.StandardLength - 0.3f), "metre gauge: shorter");
            Assert.That(SleeperLayout.LengthFor(Broad), Is.GreaterThan(SleeperLayout.StandardLength), "broad gauge: longer");
            Assert.That(SleeperLayout.LengthFor(0f), Is.EqualTo(SleeperLayout.StandardLength).Within(1e-4f), "no gauge given: standard");
        }

        [Test]
        public void SleepersLieEvenlyHalfAStepInFromEachEnd()
        {
            foreach (float run in new[] { 0.5f, 3.2f, 37.3f, 120f })
            {
                int n = SleeperLayout.Count(run);
                float step = SleeperLayout.Step(run);
                Assert.That(n, Is.GreaterThan(0), $"{run} m");
                Assert.That(step * n, Is.EqualTo(run).Within(1e-3f), $"{run} m: they fill it");
                Assert.That(SleeperLayout.Along(0, run), Is.EqualTo(step * 0.5f).Within(1e-4f));
                Assert.That(run - SleeperLayout.Along(n - 1, run), Is.EqualTo(step * 0.5f).Within(1e-3f));
                if (run > 3f) Assert.That(step, Is.EqualTo(SleeperLayout.Spacing).Within(SleeperLayout.Spacing * 0.15f), $"{run} m: about the spacing");
            }

            Assert.That(SleeperLayout.Count(0.1f), Is.Zero, "too short for one");
        }

        [Test]
        public void TheSpacingRunsOnFromSegmentToJunctionWithNoJump()
        {
            // The last sleeper of a segment and the first of the junction's track beyond it.
            foreach ((float segment, float junction) in new[] { (37.3f, 12.1f), (100f, 3.3f), (9.9f, 41f) })
            {
                float gap = (segment - SleeperLayout.Along(SleeperLayout.Count(segment) - 1, segment)) + SleeperLayout.Along(0, junction);
                Assert.That(gap, Is.EqualTo(SleeperLayout.Spacing).Within(SleeperLayout.Spacing * 0.15f), $"{segment} m then {junction} m");
            }
        }

        [Test]
        public void AJunctionsPlainTrackHasTheSegmentsSleepers()
        {
            foreach (float gauge in new[] { Standard, Metre, Broad })
            {
                List<Vector3> path = Straight(12f);
                List<Sleeper> sleepers = SleeperLayout.Through(new[] { Track(path, gauge: gauge) });
                Assert.That(sleepers.Count, Is.EqualTo(SleeperLayout.Count(12f)), "as many as a segment as long");
                for (int i = 0; i < sleepers.Count; i++)
                {
                    Assert.That(sleepers[i].Centre.Z, Is.EqualTo(SleeperLayout.Along(i, 12f)).Within(1e-3f), "where a segment's lie");
                    Assert.That(sleepers[i].Length, Is.EqualTo(SleeperLayout.LengthFor(gauge)).Within(1e-4f), "as long as a segment's on that gauge");
                    Assert.That(sleepers[i].Hi, Is.EqualTo(-sleepers[i].Lo).Within(1e-4f), "centred on the track");
                }
            }
        }

        [Test]
        public void ATrackDrawnBothWaysHasItsSleepersOnce()
        {
            List<Vector3> path = Straight(20f);
            List<Vector3> back = Enumerable.Reverse(path).ToList();
            Assert.That(SleeperLayout.Distinct(new[] { Track(path), Track(back) }), Is.EqualTo(new[] { 0 }));
            Assert.That(SleeperLayout.Through(new[] { Track(path), Track(back) }).Count, Is.EqualTo(SleeperLayout.Through(new[] { Track(path) }).Count));
        }

        [Test]
        public void ASwitchHasLongTimbersSquareToTheStraightRoadUnderBothTracks()
        {
            const float radius = 190f, length = 60f;
            List<Vector3> straight = Straight(length), diverging = Diverging(radius, length);
            // Given diverging first: the straight road is laid first all the same.
            List<Sleeper> sleepers = SleeperLayout.Through(new[] { Track(diverging, diverging: true), Track(straight) });
            float plain = SleeperLayout.LengthFor(Standard);

            List<Sleeper> timbers = sleepers.Where(s => s.Length > plain + 0.05f).ToList();
            Assert.That(timbers, Is.Not.Empty, "long switch timbers");
            foreach (Sleeper t in timbers)
            {
                Assert.That(Math.Abs(t.Yaw), Is.LessThan(1e-3f), "square to the straight road, not to the diverging one");
                Assert.That(t.Centre.X, Is.EqualTo(0f).Within(1e-4f), "laid from the straight road");
            }

            // Every rail of both roads rests on a sleeper about every spacing, the whole way.
            foreach (List<Vector3> road in new[] { straight, diverging })
            {
                float run = SwitchParts.Length(road);
                for (float at = 1f; at < run - 1f; at += 0.5f)
                {
                    foreach (float side in new[] { -Standard / 2f, Standard / 2f })
                    {
                        Vector3 rail = SwitchParts.At(road, at, side, out _);
                        Assert.That(sleepers.Any(s => Under(s, rail, SleeperLayout.Spacing * 0.8f)), Is.True,
                            $"a rail of the {(road == straight ? "straight" : "diverging")} road {at} m along rests on a sleeper");
                    }
                }
            }

            // No two sets of sleepers crossing: where the tracks run close, the diverging road has none of its own.
            foreach (Sleeper s in sleepers.Where(s => Math.Abs(s.Yaw) > 1e-3f))
            {
                Assert.That(s.Centre.X, Is.GreaterThanOrEqualTo(plain - 0.05f), "the diverging road's own sleepers only once it is a sleeper's length away");
            }

            for (int i = 0; i < sleepers.Count; i++)
            {
                for (int j = i + 1; j < sleepers.Count; j++)
                {
                    Assert.That(Overlap(sleepers[i], sleepers[j]), Is.False, $"sleepers {i} and {j} overlap");
                }
            }
        }

        [Test]
        public void TimbersOfAMetreGaugeSwitchAreShorter()
        {
            List<Vector3> straight = Straight(40f), diverging = Diverging(100f, 40f);
            float Longest(float gauge) => SleeperLayout.Through(new[] { Track(straight, gauge: gauge), Track(diverging, true, gauge) }).Max(s => s.Length);
            Assert.That(Longest(Metre), Is.LessThan(Longest(Standard)));
        }

        [Test]
        public void ATrackCrossingAnotherStopsItsSleepersAtTheOthers()
        {
            List<Vector3> north = Straight(20f);
            var east = new List<Vector3>();
            for (float d = -10f; d <= 10f + 1e-3f; d += 1f) east.Add(new Vector3(d, 0f, 10f));
            List<Sleeper> sleepers = SleeperLayout.Through(new[] { Track(north), Track(east) });
            float half = SleeperLayout.LengthFor(Standard) * 0.5f;
            foreach (Sleeper s in sleepers.Where(s => Math.Abs(Math.Abs(s.Yaw) - (float)Math.PI / 2f) < 1e-3f))
            {
                Assert.That(Math.Abs(s.Centre.X), Is.GreaterThanOrEqualTo(half), "the crossing track's sleepers stop at the other's");
                Assert.That(s.Length, Is.EqualTo(half * 2f).Within(1e-4f), "a crossing at a wide angle gets no timbers");
            }

            Assert.That(sleepers.Count(s => Math.Abs(s.Yaw) < 1e-3f), Is.EqualTo(SleeperLayout.Count(20f)), "the first track keeps all its own");
        }

        /// <summary>Whether a point lies under a sleeper's span across, within <paramref name="along"/> of it along its track.</summary>
        static bool Under(in Sleeper s, Vector3 p, float along)
        {
            Vector3 d = p - s.Centre;
            float across = d.X * s.Right.X + d.Z * s.Right.Z;
            float ahead = d.X * s.Along.X + d.Z * s.Along.Z;
            return across >= s.Lo - 1e-3f && across <= s.Hi + 1e-3f && Math.Abs(ahead) <= along;
        }

        /// <summary>Whether two sleepers overlap on the ground (separating axes of the two rectangles).</summary>
        static bool Overlap(in Sleeper a, in Sleeper b)
        {
            Vector2[] Corners(in Sleeper s)
            {
                s.Corners(out Vector3 p, out Vector3 q, out Vector3 r, out Vector3 t);
                return new[] { new Vector2(p.X, p.Z), new Vector2(q.X, q.Z), new Vector2(r.X, r.Z), new Vector2(t.X, t.Z) };
            }

            Vector2[] ca = Corners(a), cb = Corners(b);
            foreach (Vector2[] poly in new[] { ca, cb })
            {
                for (int i = 0; i < 4; i++)
                {
                    Vector2 edge = poly[(i + 1) % 4] - poly[i];
                    var axis = new Vector2(-edge.Y, edge.X);
                    float aMin = ca.Min(p => Vector2.Dot(p, axis)), aMax = ca.Max(p => Vector2.Dot(p, axis));
                    float bMin = cb.Min(p => Vector2.Dot(p, axis)), bMax = cb.Max(p => Vector2.Dot(p, axis));
                    // A touch is not an overlap.
                    float slack = 1e-3f * axis.Length();
                    if (aMax <= bMin + slack || bMax <= aMin + slack) return false;
                }
            }

            return true;
        }
    }
}
