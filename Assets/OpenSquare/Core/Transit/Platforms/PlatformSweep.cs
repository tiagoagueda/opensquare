using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// A drawn platform as a swept solid (#1389, plan P3), Unity-free: its deck along the edge and back lines at the
    /// platform's top (<see cref="PlatformPlan.EdgePoints"/>, <see cref="PlatformPlan.BackPoints"/>), the edge face down
    /// to below the rails, the back face, the two end faces, and a light coping strip along the edge. New platforms
    /// are drawn this way instead of the old stations' 20 m model sections, which old stations keep. The triangles go
    /// into buckets (a material each): the deck by the verdict of its stretch while previewing, or concrete and
    /// coping when built. Faces are wound for Unity (clockwise seen from the front), whichever side the platform is on.
    /// </summary>
    public sealed class PlatformSweep
    {
        /// <summary>Buckets of a built platform: concrete, and the light coping strip along its edge.</summary>
        public const int Concrete = 0, Coping = 1;

        /// <summary>The coping strip's width along the edge, m.</summary>
        public const float CopingWidth = 0.3f;

        public readonly List<float3> Vertices = new List<float3>();
        public readonly List<float3> Normals = new List<float3>();
        public readonly List<int>[] Triangles;

        public PlatformSweep(int buckets = 2)
        {
            Triangles = new List<int>[Math.Max(1, buckets)];
            for (int i = 0; i < Triangles.Length; i++) Triangles[i] = new List<int>();
        }

        public int Buckets => Triangles.Length;

        public void Clear()
        {
            Vertices.Clear();
            Normals.Clear();
            foreach (List<int> t in Triangles) t.Clear();
        }

        /// <summary>
        /// Adds one platform: the deck between <paramref name="edge"/> and <paramref name="back"/> (one point each per
        /// sample, at the top), its sides <paramref name="depth"/> m deep. <paramref name="bucketOf"/> gives the deck
        /// stretch from sample i to i+1 its bucket (null: <see cref="Concrete"/>, with the coping strip in
        /// <see cref="Coping"/> when there are two buckets or more); the sides take the stretch's bucket too.
        /// </summary>
        public void Add(IReadOnlyList<float3> edge, IReadOnlyList<float3> back, float depth, Func<int, int> bucketOf = null)
        {
            if (edge == null || back == null) return;
            int n = Math.Min(edge.Count, back.Count);
            if (n < 2) return;
            depth = math.max(0.05f, depth);
            var down = new float3(0f, -depth, 0f);
            bool coping = bucketOf == null && Buckets > Coping;
            for (int i = 0; i < n - 1; i++)
            {
                int bucket = Bucket(bucketOf, i);
                float3 e0 = edge[i], e1 = edge[i + 1], b0 = back[i], b1 = back[i + 1];
                float3 across0 = Across(e0, b0), across1 = Across(e1, b1);
                if (coping)
                {
                    float3 c0 = e0 + across0 * math.min(CopingWidth, math.distance(e0.xz, b0.xz)), c1 = e1 + across1 * math.min(CopingWidth, math.distance(e1.xz, b1.xz));
                    Quad(Coping, e0, e1, c1, c0, Up);
                    Quad(bucket, c0, c1, b1, b0, Up);
                }
                else
                {
                    Quad(bucket, e0, e1, b1, b0, Up);
                }

                // The edge face looks at the track (against the across direction), the back face away from it.
                float3 towardsTrack = -math.normalizesafe(across0 + across1);
                Quad(bucket, e0, e1, e1 + down, e0 + down, towardsTrack);
                Quad(bucket, b0, b1, b1 + down, b0 + down, -towardsTrack);
            }

            // The two ends.
            float3 first = math.normalizesafe(edge[0] - edge[1]);
            first.y = 0f;
            Quad(Bucket(bucketOf, 0), edge[0], back[0], back[0] + down, edge[0] + down, math.normalizesafe(first));
            float3 last = math.normalizesafe(edge[n - 1] - edge[n - 2]);
            last.y = 0f;
            Quad(Bucket(bucketOf, n - 2), edge[n - 1], back[n - 1], back[n - 1] + down, edge[n - 1] + down, math.normalizesafe(last));
        }

        /// <summary>A footing goes this far into the ground, m, so no gap shows on a slope between two samples.</summary>
        public const float FootingInGround = 0.3f;

        /// <summary>
        /// The fill under a platform whose sides end above the ground (#1538: its back over an embankment's slope): walls
        /// all round it from the sides' lowest line, <paramref name="depth"/> m under the deck, down into the ground
        /// (<paramref name="ground"/> gives its height at a point) wherever that lies lower. In <see cref="Concrete"/>.
        /// </summary>
        public void AddFooting(IReadOnlyList<float3> edge, IReadOnlyList<float3> back, float depth, Func<float3, float> ground)
        {
            if (edge == null || back == null || ground == null) return;
            int n = Math.Min(edge.Count, back.Count);
            if (n < 2) return;
            depth = math.max(0.05f, depth);
            for (int i = 0; i < n - 1; i++)
            {
                float3 towardsTrack = -math.normalizesafe(Across(edge[i], back[i]) + Across(edge[i + 1], back[i + 1]));
                Footing(edge[i], edge[i + 1], depth, ground, towardsTrack);
                Footing(back[i], back[i + 1], depth, ground, -towardsTrack);
            }

            Footing(edge[0], back[0], depth, ground, math.normalizesafe(Flat(edge[0] - edge[1])));
            Footing(edge[n - 1], back[n - 1], depth, ground, math.normalizesafe(Flat(edge[n - 1] - edge[n - 2])));
        }

        void Footing(float3 a, float3 b, float depth, Func<float3, float> ground, float3 facing)
        {
            float3 topA = a - new float3(0f, depth, 0f), topB = b - new float3(0f, depth, 0f);
            float groundA = ground(a), groundB = ground(b);
            if (groundA >= topA.y && groundB >= topB.y) return;
            Quad(Concrete, topA, topB, new float3(b.x, math.min(topB.y, groundB - FootingInGround), b.z), new float3(a.x, math.min(topA.y, groundA - FootingInGround), a.z), facing);
        }

        static float3 Flat(float3 v) => new float3(v.x, 0f, v.z);

        static readonly float3 Up = new float3(0f, 1f, 0f);

        int Bucket(Func<int, int> bucketOf, int i) => bucketOf == null ? Concrete : math.clamp(bucketOf(i), 0, Buckets - 1);

        static float3 Across(float3 edge, float3 back)
        {
            float3 d = back - edge;
            d.y = 0f;
            return math.normalizesafe(d);
        }

        /// <summary>A quad a-b-c-d facing <paramref name="facing"/>: wound so that its front is towards it (Unity: clockwise seen from the front).</summary>
        void Quad(int bucket, float3 a, float3 b, float3 c, float3 d, float3 facing)
        {
            // Unity's front faces are clockwise from the front: in its left-handed space cross(b - a, c - a) then points to the viewer.
            float3 n = math.cross(b - a, c - a);
            if (math.lengthsq(n) < 1e-12f) n = math.cross(c - a, d - a);
            bool flip = math.dot(n, facing) < 0f;
            int start = Vertices.Count;
            Vertices.Add(a);
            Vertices.Add(b);
            Vertices.Add(c);
            Vertices.Add(d);
            for (int i = 0; i < 4; i++) Normals.Add(facing);
            List<int> t = Triangles[math.clamp(bucket, 0, Buckets - 1)];
            if (!flip)
            {
                t.Add(start); t.Add(start + 1); t.Add(start + 2);
                t.Add(start); t.Add(start + 2); t.Add(start + 3);
            }
            else
            {
                t.Add(start); t.Add(start + 2); t.Add(start + 1);
                t.Add(start); t.Add(start + 3); t.Add(start + 2);
            }
        }

        /// <summary>Whether a triangle (three indices) faces <paramref name="facing"/> by Unity's winding: for tests.</summary>
        public bool Faces(int a, int b, int c, float3 facing) => math.dot(math.cross(Vertices[b] - Vertices[a], Vertices[c] - Vertices[a]), facing) > 0f;
    }
}
