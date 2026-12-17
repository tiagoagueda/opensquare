using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Rail
{
    /// <summary>One track through a junction, for <see cref="SleeperLayout.Through"/>: its centre line and whether it takes a switch's diverging road.</summary>
    public struct SleeperTrack
    {
        /// <summary>The track's centre line, points along it (x and z on the ground, y its height).</summary>
        public IReadOnlyList<Vector3> Path;

        /// <summary>The diverging road of a switch: its sleepers give way to the straight road's long timbers.</summary>
        public bool Diverging;

        /// <summary>The track's gauge, metres.</summary>
        public float GaugeMetres;
    }

    /// <summary>
    /// One sleeper (or switch timber) laid through a junction: square to the
    /// track it belongs to at <see cref="Centre"/>, reaching from
    /// <see cref="Lo"/> to <see cref="Hi"/> metres to the right of that track's
    /// centre line (negative: to its left).
    /// </summary>
    public struct Sleeper
    {
        /// <summary>On the centre line of the track it lies under.</summary>
        public Vector3 Centre;

        /// <summary>The track's heading there, radians, as <c>atan2(dx, dz)</c>.</summary>
        public float Yaw;

        /// <summary>Its ends, metres to the right of the track's centre line: -half and +half its length, or further where it is a switch timber under two tracks.</summary>
        public float Lo, Hi;

        /// <summary>Length across, metres.</summary>
        public float Length => Hi - Lo;

        /// <summary>A unit step along the track (x, z).</summary>
        public Vector3 Along => new Vector3((float)Math.Sin(Yaw), 0f, (float)Math.Cos(Yaw));

        /// <summary>A unit step to the right of the track (x, z).</summary>
        public Vector3 Right => new Vector3((float)Math.Cos(Yaw), 0f, -(float)Math.Sin(Yaw));

        /// <summary>Its four corners at <see cref="Centre"/>'s height: back left, back right, front right, front left.</summary>
        public void Corners(out Vector3 a, out Vector3 b, out Vector3 c, out Vector3 d)
        {
            Vector3 along = Along * (SleeperLayout.Depth * 0.5f), right = Right;
            a = Centre + right * Lo - along;
            b = Centre + right * Hi - along;
            c = Centre + right * Hi + along;
            d = Centre + right * Lo + along;
        }
    }

    /// <summary>
    /// Where railway sleepers lie (#1176), one source for the track along its
    /// segments, through its junctions and switches, and up to a buffer stop:
    /// the same size, height and spacing everywhere, their length following
    /// the gauge. Along a stretch of track they are spaced evenly about
    /// <see cref="Spacing"/> apart, half a step in from each end, so where a
    /// segment meets its junction the spacing carries on with no jump. Through
    /// a junction, where a switch's diverging road runs close beside the
    /// straight one, the straight road's sleepers become long switch timbers
    /// under both, square to the straight road, until the two tracks are a
    /// sleeper's length apart; then the diverging road has its own again.
    /// Unity-free: the road mesh only draws what this lays out.
    /// </summary>
    public static class SleeperLayout
    {
        /// <summary>Sleepers every this many metres, about (fitted to each stretch of track).</summary>
        public const float Spacing = 0.65f;

        /// <summary>A sleeper's width along the track, metres.</summary>
        public const float Depth = 0.26f;

        /// <summary>A sleeper's length across standard-gauge track, metres.</summary>
        public const float StandardLength = 2.6f;

        /// <summary>How far a sleeper reaches beyond the rails on standard gauge, both ends together, metres.</summary>
        const float BeyondGauge = StandardLength - 1.435f;

        /// <summary>The top of a sleeper above the track's bed, metres (the rails stand on it).</summary>
        public const float Top = 0.06f;

        /// <summary>A switch timber is laid under both roads while their tracks are within this angle of each other, radians (30°).</summary>
        const float TimberAngle = 0.5236f;

        /// <summary>Track lines this close (metres, at both ends and the middle) are the same track drawn twice: one lane each way.</summary>
        const float SameTrack = 0.3f;

        /// <summary>A sleeper's length on track of this gauge (metres): 2.6 m on standard gauge, shorter on metre gauge, longer on broad.</summary>
        public static float LengthFor(float gaugeMetres) => (gaugeMetres > 0f ? gaugeMetres : 1.435f) + BeyondGauge;

        /// <summary>How many sleepers lie along a stretch of track this long, metres.</summary>
        public static int Count(float run) => run < Depth ? 0 : Math.Max(1, (int)Math.Round(run / Spacing));

        /// <summary>The spacing of sleepers along a stretch of track this long: <see cref="Spacing"/> fitted so they lie evenly.</summary>
        public static float Step(float run)
        {
            int n = Count(run);
            return n > 0 ? run / n : Spacing;
        }

        /// <summary>How far along a stretch of track this long the middle of sleeper <paramref name="i"/> lies, metres: half a step in from the start.</summary>
        public static float Along(int i, float run) => (i + 0.5f) * Step(run);

        /// <summary>
        /// The tracks of <paramref name="tracks"/> to draw, by index: one of each
        /// track drawn twice (a lane each way on the same line); the straight
        /// roads first, then the diverging ones, each in the order given.
        /// </summary>
        public static List<int> Distinct(IReadOnlyList<SleeperTrack> tracks)
        {
            var kept = new List<int>();
            foreach (bool diverging in new[] { false, true })
            {
                for (int i = 0; i < tracks.Count; i++)
                {
                    if (tracks[i].Diverging != diverging || tracks[i].Path == null || tracks[i].Path.Count < 2) continue;
                    bool twice = false;
                    foreach (int j in kept)
                    {
                        if (Same(tracks[i].Path, tracks[j].Path))
                        {
                            twice = true;
                            break;
                        }
                    }

                    if (!twice) kept.Add(i);
                }
            }

            return kept;
        }

        /// <summary>
        /// The sleepers and switch timbers through a junction, from its tracks'
        /// centre lines. Each straight road has its own, evenly spaced along it;
        /// a road that runs close beside one laid before it (a switch's diverging
        /// road, a crossover) widens that road's sleepers into timbers under both,
        /// and has its own only where it has left it a sleeper's length behind;
        /// a track crossing another at a wider angle stops its sleepers at the
        /// other's.
        /// </summary>
        public static List<Sleeper> Through(IReadOnlyList<SleeperTrack> tracks)
        {
            var sleepers = new List<Sleeper>();
            var laid = new List<(SleeperTrack Track, int First, int Count, float Half)>();
            foreach (int index in Distinct(tracks))
            {
                SleeperTrack track = tracks[index];
                IReadOnlyList<Vector3> path = track.Path;
                float half = LengthFor(track.GaugeMetres) * 0.5f;
                float run = SwitchParts.Length(path);
                int n = Count(run);
                float step = Step(run);

                // Timbers: the sleepers laid before, under the track nearest them, reach across to this one while it runs close beside.
                var covered = new List<float>();
                foreach (var earlier in laid)
                {
                    for (int k = earlier.First; k < earlier.First + earlier.Count; k++)
                    {
                        Sleeper s = sleepers[k];
                        if (!Crosses(s, path, earlier.Half + half, out float u, out float at)) continue;
                        Vector3 p = SwitchParts.At(path, at, 0f, out _);
                        if (NearerOther(laid, earlier.Track.Path, p, Math.Abs(u))) continue;
                        s.Lo = Math.Min(s.Lo, u - half);
                        s.Hi = Math.Max(s.Hi, u + half);
                        sleepers[k] = s;
                        covered.Add(at);
                    }
                }

                int first = sleepers.Count;
                for (int i = 0; i < n; i++)
                {
                    float at = (i + 0.5f) * step;
                    if (Near(covered, at, step * 0.75f)) continue;
                    Vector3 p = SwitchParts.At(path, at, 0f, out float yaw);
                    // Where it crosses another track, the other's sleepers run on under it.
                    bool under = false;
                    foreach (var earlier in laid)
                    {
                        if (Distance(earlier.Track.Path, p) < earlier.Half + Depth * 0.5f)
                        {
                            under = true;
                            break;
                        }
                    }

                    if (under) continue;
                    sleepers.Add(new Sleeper { Centre = p, Yaw = yaw, Lo = -half, Hi = half });
                }

                laid.Add((track, first, sleepers.Count - first, half));
            }

            return sleepers;
        }

        /// <summary>
        /// Where a sleeper's line (square to its track) meets a path running within
        /// <see cref="TimberAngle"/> of its track: <paramref name="u"/> metres to the
        /// sleeper's right, <paramref name="at"/> metres along the path; the
        /// nearest such point within <paramref name="reach"/>.
        /// </summary>
        static bool Crosses(in Sleeper s, IReadOnlyList<Vector3> path, float reach, out float u, out float at)
        {
            u = 0f;
            at = 0f;
            bool found = false;
            Vector2 c = Flat(s.Centre), r = Flat(s.Right), along = Flat(s.Along);
            float cosLimit = (float)Math.Cos(TimberAngle);
            float before = 0f;
            for (int i = 1; i < path.Count; i++)
            {
                Vector2 p0 = Flat(path[i - 1]), d = Flat(path[i]) - p0;
                float length = d.Length();
                if (length < 1e-5f) continue;
                float start = before;
                before += length;
                if (Math.Abs(Vector2.Dot(d, along)) < cosLimit * length) continue;
                float det = d.X * r.Y - r.X * d.Y;
                if (Math.Abs(det) < 1e-6f) continue;
                Vector2 w = p0 - c;
                float uu = (d.X * w.Y - w.X * d.Y) / det;
                float v = (r.X * w.Y - r.Y * w.X) / det;
                if (v < 0f || v > 1f || Math.Abs(uu) >= reach) continue;
                if (found && Math.Abs(uu) >= Math.Abs(u)) continue;
                found = true;
                u = uu;
                at = start + v * length;
            }

            return found;
        }

        /// <summary>Whether another track laid before lies nearer <paramref name="p"/> than <paramref name="distance"/>: its own sleepers widen to reach it instead.</summary>
        static bool NearerOther(List<(SleeperTrack Track, int First, int Count, float Half)> laid, IReadOnlyList<Vector3> own, Vector3 p, float distance)
        {
            foreach (var other in laid)
            {
                if (ReferenceEquals(other.Track.Path, own)) continue;
                if (Distance(other.Track.Path, p) < distance - 1e-3f) return true;
            }

            return false;
        }

        static bool Near(List<float> values, float x, float within)
        {
            foreach (float v in values)
            {
                if (Math.Abs(v - x) < within) return true;
            }

            return false;
        }

        /// <summary>How far a point lies from a path across the ground, metres.</summary>
        public static float Distance(IReadOnlyList<Vector3> path, Vector3 point)
        {
            Vector2 q = Flat(point);
            float best = float.MaxValue;
            for (int i = 1; i < path.Count; i++)
            {
                Vector2 a = Flat(path[i - 1]), d = Flat(path[i]) - a;
                float lengthSq = d.LengthSquared();
                float t = lengthSq > 1e-10f ? Math.Max(0f, Math.Min(1f, Vector2.Dot(q - a, d) / lengthSq)) : 0f;
                best = Math.Min(best, Vector2.Distance(q, a + d * t));
            }

            return best;
        }

        /// <summary>Whether two paths are the same track: their ends together (either way round) and their middles too.</summary>
        static bool Same(IReadOnlyList<Vector3> a, IReadOnlyList<Vector3> b)
        {
            Vector2 a0 = Flat(a[0]), a1 = Flat(a[a.Count - 1]), b0 = Flat(b[0]), b1 = Flat(b[b.Count - 1]);
            bool ends = (Vector2.Distance(a0, b0) < SameTrack && Vector2.Distance(a1, b1) < SameTrack) ||
                        (Vector2.Distance(a0, b1) < SameTrack && Vector2.Distance(a1, b0) < SameTrack);
            if (!ends) return false;
            Vector3 middle = SwitchParts.At(a, SwitchParts.Length(a) * 0.5f, 0f, out _);
            return Distance(b, middle) < SameTrack;
        }

        static Vector2 Flat(Vector3 v) => new Vector2(v.X, v.Z);
    }
}
