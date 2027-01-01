using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>
    /// The ground that follows a road when the ground under it moves (issue
    /// #1808): its bed levelled across at the road's new height, and the
    /// cutting or embankment beside it. One shape for the check beforehand
    /// (<see cref="GroundStanding.Judge"/>) and for the grading afterwards
    /// (<c>StandingOnGround.Follow</c>), so what is judged is what moves. Pure.
    /// </summary>
    public static class RoadBed
    {
        /// <summary>How uneven a road's bed may lie before it is levelled again, metres.</summary>
        public const float UnevenM = 0.05f;

        /// <summary>How far beside the bed a cutting or embankment is graded, metres.</summary>
        public const float BesideM = 12f;

        /// <summary>Points of the road graded together, so a long road costs its strip and not its whole box.</summary>
        const int Stretch = 8;

        /// <summary>A stretch of road from point First to point Last, and the area its ground may move in.</summary>
        public readonly struct Piece
        {
            public readonly int First, Last;
            public readonly float MinX, MinZ, MaxX, MaxZ;

            public Piece(int first, int last, float minX, float minZ, float maxX, float maxZ)
            {
                First = first;
                Last = last;
                MinX = minX;
                MinZ = minZ;
                MaxX = maxX;
                MaxZ = maxZ;
            }
        }

        /// <summary>Whether the ground under a point of the road moves, across its width, or the road itself does.</summary>
        public static bool Moved(RoadOnGround r, int k, MovedGround moved)
        {
            (float sx, float sz) = Side(r, k);
            float x = r.Xs[k], z = r.Zs[k];
            return Math.Abs(moved.At(x, z)) > GroundStanding.MovesM || Math.Abs(moved.At(x + sx, z + sz)) > GroundStanding.MovesM ||
                   Math.Abs(moved.At(x - sx, z - sz)) > GroundStanding.MovesM || Math.Abs(GroundStanding.RoadMove(r, k, moved)) > GroundStanding.MovesM;
        }

        /// <summary>From the centre line to the left kerb at a point.</summary>
        public static (float x, float z) Side(RoadOnGround r, int k)
        {
            int p = Math.Max(0, k - 1), q = Math.Min(r.Xs.Length - 1, k + 1);
            float dx = r.Xs[q] - r.Xs[p], dz = r.Zs[q] - r.Zs[p], len = (float)Math.Sqrt(dx * dx + dz * dz);
            return len > 0f ? (-dz / len * r.HalfWidth, dx / len * r.HalfWidth) : (0f, 0f);
        }

        /// <summary>The stretches whose ground follows, with <paramref name="reach"/> metres either side of the centre line.</summary>
        public static IEnumerable<Piece> Pieces(RoadOnGround r, MovedGround moved, float reach)
        {
            int last = r.Xs.Length - 1;
            for (int from = 0; from < last; from += Stretch)
            {
                int to = Math.Min(last, from + Stretch);
                bool any = false;
                float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
                for (int k = from; k <= to; k++)
                {
                    any |= Moved(r, k, moved);
                    minX = Math.Min(minX, r.Xs[k]);
                    minZ = Math.Min(minZ, r.Zs[k]);
                    maxX = Math.Max(maxX, r.Xs[k]);
                    maxZ = Math.Max(maxZ, r.Zs[k]);
                }

                if (any) yield return new Piece(from, to, minX - reach, minZ - reach, maxX + reach, maxZ + reach);
            }
        }

        /// <summary>
        /// The ground's height at a point once it follows the road, whose heights
        /// at its points will be <paramref name="ys"/>; <paramref name="ground"/>
        /// itself where it stays.
        /// </summary>
        public static float Height(RoadOnGround r, float[] ys, in Piece piece, float x, float z, float ground, float reach)
        {
            float best = float.MaxValue, level = 0f, past = 0f;
            for (int k = piece.First + 1; k <= piece.Last; k++)
            {
                float d = CorridorShape.Locate(x, z, r.Xs[k - 1], r.Zs[k - 1], r.Xs[k], r.Zs[k], k == 1, k == r.Xs.Length - 1, out float t, out float beyond, out _);
                if (d >= best) continue;
                best = d;
                past = beyond;
                level = ys[k - 1] + (ys[k] - ys[k - 1]) * t;
            }

            if (best > reach || past > 0f) return ground;
            float slack = CorridorShape.Slack(best, best, 0f, r.HalfWidth);
            return Math.Abs(ground - level) <= slack + UnevenM ? ground : CorridorShape.Height(ground, level, slack, false, 0f);
        }
    }
}
