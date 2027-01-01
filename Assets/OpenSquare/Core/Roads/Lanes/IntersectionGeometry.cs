// Ported from osm2streets (https://github.com/a-b-street/osm2streets),
// src/geometry/mod.rs and src/geometry/general_case.rs, Copyright the A/B Street
// contributors, licensed under the Apache License, Version 2.0 (see
// Assets/ThirdParty/ABStreet/LICENSE.txt). Changed: translated from Rust to C#;
// works on sampled road curves on the XZ plane, takes the left and right
// half-widths of each road separately, keeps a minimum junction box for
// crossings, and merges the terminus, degenerate and general cases into one.

using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Roads.Lanes
{
    /// <summary>
    /// Junction shapes from the real widths of the roads that meet, after
    /// osm2streets: each road is a centre line with a left and a right edge;
    /// where the edges of neighbouring roads collide, both roads are trimmed
    /// back to that point, and the junction polygon joins the trimmed road ends
    /// and the corners where their kerbs meet.
    /// </summary>
    public static partial class IntersectionGeometry
    {
        /// <summary>One road leaving the junction.</summary>
        public struct Arm
        {
            /// <summary>Centre line on XZ, starting at the junction and pointing away, untrimmed.</summary>
            public float2[] Centre;

            /// <summary>Distance from the centre line to the road's left and right edges, looking away from the junction.</summary>
            public float LeftHalfWidth;
            public float RightHalfWidth;

            /// <summary>A railway's least curve radius, metres, so its curves get room (<see cref="TrackJunctionRoom"/>, #1154); 0 for a road.</summary>
            public float TrackRadius;

            /// <summary>A railway's switch radius for its speed (<see cref="TrackJunctionRoom.SwitchRadiusOf(CrossSection)"/>, #1147): a branch gets room to leave along it; 0 for none.</summary>
            public float SwitchRadius;

            /// <summary>How far a crossover's diagonal through the node needs the arm cut back, metres (#1116, <see cref="TrackJunctionRoom.Raise"/>); 0 for none.</summary>
            public float CrossoverRoom;

            /// <summary>Tram track on the arm (#1258): the tightest curve its gauge is laid to in a street, metres (<see cref="WithTram"/>); 0 for none.</summary>
            public float TramRadius;

            /// <summary>The curve its tracks take where single track opens into double, metres (#1279; railways too, #1324, <see cref="WithTram"/>); 0 for an arm without such track.</summary>
            public float LoopRadius;

            /// <summary>Where the arm's tram or railway tracks lie across it (#1258): the leftmost and the rightmost, metres right of its centre line looking away from the junction.</summary>
            public float2 TramTracks;

            /// <summary>Whether cars can use the tram tracks' bed (setts, asphalt), not grass or ballast (#1325, <see cref="WithTram"/>).</summary>
            public bool TramBedDrivable;

            /// <summary>The arm's kerbs (#1258): its carriageway's left and right edges, metres right of its centre line looking away from the junction (<see cref="WithTram"/>); both 0 when not known. The half-widths reach past them, to the far edges of the pavements.</summary>
            public float2 Carriageway;

            /// <summary>The side traffic keeps to on a road with traffic both ways (#1729, <see cref="WithSide"/>), and its cross-section seen looking away from the junction; null for any other arm.</summary>
            public OpenSquare.Core.Setup.TrafficSide Keeps;
            public CrossSection Road;

            /// <summary>Metres of the arm kept for the cut at its far end (#1290, <see cref="FarRoom"/>), so a tram corner here never meets it; 0 when there is none to speak of.</summary>
            public float FarRoom;

            /// <summary>Where trains run towards the junction and away from it (#1729, <see cref="WithRunning"/>): the leftmost and the rightmost track of each, metres right of the centre line looking away. Only with <see cref="HasRunning"/>.</summary>
            public float2 TracksIn, TracksOut;

            /// <summary>Whether <see cref="TracksIn"/> and <see cref="TracksOut"/> are given.</summary>
            public bool HasRunning;

            public readonly float Angle
            {
                get
                {
                    float2 d = Direction;
                    return math.atan2(d.y, d.x);
                }
            }

            public readonly float2 Direction => FirstDirection(Centre);

            public readonly float Length => PolylineLength(Centre);
        }

        public sealed class Result
        {
            /// <summary>How far back each arm is cut from the junction, in metres along its centre line, in input order.</summary>
            public float[] Trims;

            /// <summary>Outline of the junction on XZ, counter-clockwise.</summary>
            public readonly List<float2> Polygon = new List<float2>();
        }

        /// <summary>Extra room past the colliding kerbs, so kerbs in sharp corners do not touch.</summary>
        public const float CornerMargin = 0.5f;

        /// <summary>No arm is trimmed by more than this share of its length, so short roads keep some road.</summary>
        public const float MaxTrimShare = 0.45f;

        public static Result Compute(IReadOnlyList<Arm> arms) => Compute(arms, trams: true);

        /// <param name="trams">Whether tram corners cut their arms back (#1258); false for the junction as its roads and railways alone shape it.</param>
        static Result Compute(IReadOnlyList<Arm> arms, bool trams)
        {
            int count = arms.Count;
            var result = new Result { Trims = new float[count] };
            if (count == 0)
            {
                return result;
            }

            Kerbs(arms, out int[] order, out float2[][] left, out float2[][] right);
            // Where only two roads meet, one road runs on (#837): no margin, so a
            // bend is cut back only as far as its inner kerbs cross, and a curve
            // whose kerbs touch only at the node is not cut back at all.
            float margin = count >= 3 ? CornerMargin : 0f;

            // Corner where each arm's left kerb meets the next arm's right kerb (counter-clockwise).
            var corners = new float2?[count];
            if (count >= 2)
            {
                for (int k = 0; k < count; k++)
                {
                    int a = order[k];
                    int b = order[(k + 1) % count];
                    if (!FirstIntersection(left[a], right[b], out float2 hit))
                    {
                        continue;
                    }

                    corners[k] = hit;
                    foreach (int side in new[] { a, b })
                    {
                        float trim = DistanceAlong(arms[side].Centre, hit) + margin;
                        result.Trims[side] = math.max(result.Trims[side], trim);
                    }
                }
            }

            for (int i = 0; i < count; i++)
            {
                float minimum = count >= 3 ? math.max(arms[i].LeftHalfWidth, arms[i].RightHalfWidth) : 0f;
                float trim = math.max(result.Trims[i], minimum);
                result.Trims[i] = math.min(trim, arms[i].Length * MaxTrimShare);
            }

            TrackJunctionRoom.Raise(arms, result.Trims); // railway curves (#1154)
            if (trams) RaiseForTrams(arms, result.Trims, order, left, right); // tram corners sized by radius (#1258, IntersectionGeometry.Trams.cs)
            RaiseForTramLoops(arms, result.Trims); // single track into double (#1279, #1324, IntersectionGeometry.TramLoops.cs); always, so a corner at the far end leaves it its room
            RaiseForSideChange(arms, result.Trims); // a road changing the side traffic keeps to (#1729, IntersectionGeometry.Sides.cs)
            RaiseForChangeOvers(arms, result.Trims); // tracks that change sides (#1729, IntersectionGeometry.ChangeOver.cs)

            // Where a tram's curve would cross a pavement's corner, it is rounded off (#1325, IntersectionGeometry.TramKerbs.cs).
            List<List<System.Numerics.Vector2>> tramCurves = trams ? TramCurvesThrough(arms, result.Trims) : null;

            // Polygon: for each arm counter-clockwise, its right then left corner at the trimmed end, then the kerb corner.
            for (int k = 0; k < count; k++)
            {
                int a = order[k];
                float2 p = PointAt(arms[a].Centre, result.Trims[a], out float2 d);
                float2 rightOf = new float2(d.y, -d.x);
                AddPoint(result.Polygon, p + rightOf * arms[a].RightHalfWidth);
                AddPoint(result.Polygon, p - rightOf * arms[a].LeftHalfWidth);
                if (count >= 2 && corners[k].HasValue)
                {
                    List<float2> rounded = trams ? RoundedCorner(arms, result.Trims, a, order[(k + 1) % count], corners[k].Value, tramCurves) : null;
                    if (rounded == null) AddPoint(result.Polygon, corners[k].Value);
                    else foreach (float2 r in rounded) AddPoint(result.Polygon, r);
                }
                else if (count == 2)
                {
                    // The outside of a bend: the kerbs run on to where they meet, so
                    // the joint has no notch cut across its outer corner (#837).
                    int b = order[(k + 1) % count];
                    float2 q = PointAt(arms[b].Centre, result.Trims[b], out float2 e);
                    float2 nextRight = new float2(e.y, -e.x);
                    float limit = MitreReach * math.max(math.max(arms[a].LeftHalfWidth, arms[a].RightHalfWidth), math.max(arms[b].LeftHalfWidth, arms[b].RightHalfWidth));
                    if (Mitre(p - rightOf * arms[a].LeftHalfWidth, d, q + nextRight * arms[b].RightHalfWidth, e, limit, out float2 mitre))
                    {
                        AddPoint(result.Polygon, mitre);
                    }
                }
            }

            if (count == 1)
            {
                // A dead end: a thin cap at the end of the road.
                float2 p = arms[0].Centre[0];
                float2 d = arms[0].Direction;
                float2 rightOf = new float2(d.y, -d.x);
                AddPoint(result.Polygon, p - d * 0.5f - rightOf * arms[0].LeftHalfWidth);
                AddPoint(result.Polygon, p - d * 0.5f + rightOf * arms[0].RightHalfWidth);
            }

            if (result.Polygon.Count > 1 && math.distancesq(result.Polygon[0], result.Polygon[result.Polygon.Count - 1]) < 1e-4f)
            {
                result.Polygon.RemoveAt(result.Polygon.Count - 1);
            }

            if (SignedArea(result.Polygon) < 0f)
            {
                result.Polygon.Reverse();
            }

            return result;
        }

        /// <summary>The arms' order counter-clockwise (ties by input index, so it is deterministic), and each arm's left and right kerb.</summary>
        static void Kerbs(IReadOnlyList<Arm> arms, out int[] order, out float2[][] left, out float2[][] right)
        {
            int count = arms.Count;
            order = new int[count];
            for (int i = 0; i < count; i++)
            {
                order[i] = i;
            }

            Array.Sort(order, (x, y) =>
            {
                int byAngle = arms[x].Angle.CompareTo(arms[y].Angle);
                return byAngle != 0 ? byAngle : x.CompareTo(y);
            });

            left = new float2[count][];
            right = new float2[count][];
            for (int i = 0; i < count; i++)
            {
                left[i] = OffsetPolyline(arms[i].Centre, -arms[i].LeftHalfWidth);
                right[i] = OffsetPolyline(arms[i].Centre, arms[i].RightHalfWidth);
            }
        }

        /// <summary>How far behind the trimmed ends, in road half-widths, the outer kerbs of a bend may still be run on to meet.</summary>
        public const float MitreReach = 4f;

        /// <summary>
        /// Where two kerbs, each running out from a trimmed road end
        /// (<paramref name="p1"/>, <paramref name="p2"/>) along its road
        /// (<paramref name="d1"/>, <paramref name="d2"/>, pointing away from the
        /// junction), meet when both are run back towards the junction: the
        /// outer corner of a bend. False where they meet ahead of either end (the
        /// inside of a bend), not at all (a straight road), or further back than
        /// <paramref name="limit"/> (a hairpin).
        /// </summary>
        public static bool Mitre(float2 p1, float2 d1, float2 p2, float2 d2, float limit, out float2 mitre)
        {
            mitre = default;
            float denominator = d2.x * d1.y - d2.y * d1.x; // cross(d1, -d2)
            if (math.abs(denominator) < 1e-4f)
            {
                return false;
            }

            float2 q = p2 - p1;
            float s = (q.y * d2.x - q.x * d2.y) / denominator; // cross(q, -d2)
            float t = (d1.x * q.y - d1.y * q.x) / denominator; // cross(d1, q)
            if (s > 1e-3f || t > 1e-3f || s < -limit || t < -limit || (s > -1e-3f && t > -1e-3f))
            {
                return false;
            }

            mitre = p1 + d1 * s;
            return true;
        }

        static void AddPoint(List<float2> points, float2 p)
        {
            if (points.Count == 0 || math.distancesq(points[points.Count - 1], p) > 1e-4f)
            {
                points.Add(p);
            }
        }

        // ------------------------------------------------------------ polylines

        /// <summary>Samples a curve into a polyline on XZ, about every <paramref name="spacing"/> metres.</summary>
        public static float2[] Sample(in Bezier3 curve, bool fromEnd, float spacing = 2f)
        {
            float length = curve.Length();
            int steps = math.clamp((int)math.ceil(length / spacing), 1, 256);
            var points = new float2[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                points[i] = curve.Position(fromEnd ? 1f - t : t).xz;
            }

            return points;
        }

        public static float PolylineLength(float2[] points)
        {
            float length = 0f;
            for (int i = 1; i < points.Length; i++)
            {
                length += math.distance(points[i - 1], points[i]);
            }

            return length;
        }

        static float2 FirstDirection(float2[] points)
        {
            for (int i = 1; i < points.Length; i++)
            {
                float2 d = points[i] - points[0];
                if (math.lengthsq(d) > 1e-8f)
                {
                    return math.normalize(d);
                }
            }

            return new float2(1f, 0f);
        }

        /// <summary>The polyline moved sideways; positive moves to the right of travel.</summary>
        public static float2[] OffsetPolyline(float2[] points, float offset)
        {
            int n = points.Length;
            var result = new float2[n];
            for (int i = 0; i < n; i++)
            {
                float2 before = i > 0 ? points[i] - points[i - 1] : float2.zero;
                float2 after = i < n - 1 ? points[i + 1] - points[i] : float2.zero;
                float2 d = math.normalizesafe(math.normalizesafe(before) + math.normalizesafe(after), new float2(1f, 0f));
                float2 rightOf = new float2(d.y, -d.x);

                // Keep the offset distance at corners (mitre), within reason.
                float scale = 1f;
                if (i > 0 && i < n - 1)
                {
                    float2 nb = math.normalizesafe(before);
                    float cos = math.dot(new float2(nb.y, -nb.x), rightOf);
                    scale = 1f / math.max(cos, 0.5f);
                }

                result[i] = points[i] + rightOf * offset * scale;
            }

            return result;
        }

        /// <summary>The first place, going along <paramref name="a"/>, where it crosses <paramref name="b"/>.</summary>
        public static bool FirstIntersection(float2[] a, float2[] b, out float2 hit)
        {
            hit = default;
            for (int i = 1; i < a.Length; i++)
            {
                float bestU = float.MaxValue;
                for (int j = 1; j < b.Length; j++)
                {
                    if (RoadGeometry.SegmentsIntersect(a[i - 1], a[i], b[j - 1], b[j], out float u, out _) && u < bestU)
                    {
                        bestU = u;
                    }
                }

                if (bestU != float.MaxValue)
                {
                    hit = math.lerp(a[i - 1], a[i], bestU);
                    return true;
                }
            }

            return false;
        }

        /// <summary>Distance along the polyline to the point on it closest to p.</summary>
        public static float DistanceAlong(float2[] points, float2 p)
        {
            float best = float.MaxValue;
            float bestAlong = 0f;
            float along = 0f;
            for (int i = 1; i < points.Length; i++)
            {
                float2 a = points[i - 1];
                float2 ab = points[i] - a;
                float lengthSq = math.lengthsq(ab);
                float t = lengthSq > 0f ? math.saturate(math.dot(p - a, ab) / lengthSq) : 0f;
                float d = math.distancesq(a + ab * t, p);
                float segment = math.sqrt(lengthSq);
                if (d < best)
                {
                    best = d;
                    bestAlong = along + segment * t;
                }

                along += segment;
            }

            return bestAlong;
        }

        /// <summary>The point at a distance along the polyline, and the direction there.</summary>
        public static float2 PointAt(float2[] points, float distance, out float2 direction)
        {
            float along = 0f;
            for (int i = 1; i < points.Length; i++)
            {
                float segment = math.distance(points[i - 1], points[i]);
                if (segment <= 0f)
                {
                    continue;
                }

                direction = (points[i] - points[i - 1]) / segment;
                if (along + segment >= distance || i == points.Length - 1)
                {
                    return points[i - 1] + direction * math.min(distance - along, segment);
                }

                along += segment;
            }

            direction = FirstDirection(points);
            return points[0];
        }

        public static float SignedArea(List<float2> polygon)
        {
            float area = 0f;
            for (int i = 0; i < polygon.Count; i++)
            {
                float2 p = polygon[i];
                float2 q = polygon[(i + 1) % polygon.Count];
                area += p.x * q.y - q.x * p.y;
            }

            return area * 0.5f;
        }

        /// <summary>Whether p lies inside the polygon on XZ (even-odd rule).</summary>
        public static bool Contains(List<float2> polygon, float2 p)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                float2 a = polygon[i];
                float2 b = polygon[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                {
                    inside = !inside;
                }
            }

            return inside;
        }
    }
}
