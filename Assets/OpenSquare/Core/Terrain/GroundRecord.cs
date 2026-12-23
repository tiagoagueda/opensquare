using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain
{
    /// <summary>The ground a <see cref="GroundRecord"/> is put back on: the map's own samples and its detail's.</summary>
    public interface IRecordedGround
    {
        /// <summary>What has been added to the map's own ground at sample (i, j), m.</summary>
        float CoarseAt(int i, int j);

        void SetCoarse(int i, int j, float delta);

        /// <summary>The ground at a detail sample, m.</summary>
        float FineAt(int grid, int sx, int sz);

        void SetFine(int grid, int sx, int sz, float height);

        /// <summary>The detail's spacing at a detail sample, half-metres: the coarsest of the blocks that meet there; the coarsest there is where there is no detail.</summary>
        int SpacingAt(int grid, int sx, int sz);

        /// <summary>Every detail sample there is where <paramref name="samples"/> lie, coarse grids first.</summary>
        List<(int grid, int sx, int sz)> FineOver(IReadOnlyList<GroundSample> samples);
    }

    /// <summary>One sample of the ground as it was before a grading and after it (#1536).</summary>
    public struct GroundSample
    {
        /// <summary>0 for one of the map's own samples (heights are then what was added to the map's ground); else the detail grid it is on, half-metres.</summary>
        public int Grid;

        /// <summary>A detail sample's spacing after the grading, half-metres; 0 for the map's own.</summary>
        public int Spacing;

        public int X, Z;
        public float Before, After;
    }

    /// <summary>
    /// What a grading changed (#1536), sample by sample, so an undo puts the ground back as it was: noted while
    /// <see cref="TerrainMap.Recording"/> is set, and put back by <see cref="PutBack"/>. Ground somebody has moved since
    /// stays as it is now. Plain data: tested without the game.
    /// </summary>
    public sealed class GroundRecord
    {
        /// <summary>How near a sample must be to where the grading left it to be put back, m.</summary>
        public const float Same = 0.002f;

        public readonly List<GroundSample> Samples;

        public GroundRecord(List<GroundSample> samples = null) => Samples = samples ?? new List<GroundSample>();

        public void NoteCoarse(int i, int j, float before, float after) => Samples.Add(new GroundSample { X = i, Z = j, Before = before, After = after });

        public void NoteFine(int grid, int sx, int sz, float before, float after) =>
            Samples.Add(new GroundSample { Grid = grid, X = sx, Z = sz, Before = before, After = after });

        /// <summary>Notes how fine the detail is once the grading is written: worked finer than that later, it is not put back.</summary>
        public void NoteSpacings(IRecordedGround ground)
        {
            for (int n = 0; n < Samples.Count; n++)
            {
                GroundSample s = Samples[n];
                if (s.Grid == 0) continue;
                s.Spacing = ground.SpacingAt(s.Grid, s.X, s.Z);
                Samples[n] = s;
            }
        }

        /// <summary>
        /// Puts back every sample that still stands as the grading left it. Where the ground was moved since, or worked
        /// finer than the grading left it, it keeps the height it has now, while the map's own ground goes back under it.
        /// Returns whether anything was put back.
        /// </summary>
        public bool PutBack(IRecordedGround ground)
        {
            if (Samples.Count == 0) return false;

            // What every detail sample there is to stand at, read before anything moves.
            var fine = new List<(int grid, int sx, int sz, float height)>();
            var recorded = new HashSet<(int, int, int)>();
            bool any = false;
            foreach (GroundSample s in Samples)
            {
                if (s.Grid == 0) continue;
                recorded.Add((s.Grid, s.X, s.Z));
                float now = ground.FineAt(s.Grid, s.X, s.Z);
                bool back = Math.Abs(now - s.After) <= Same && ground.SpacingAt(s.Grid, s.X, s.Z) >= s.Spacing;
                any |= back;
                fine.Add((s.Grid, s.X, s.Z, back ? s.Before : now));
            }

            foreach ((int grid, int sx, int sz) in ground.FineOver(Samples))
            {
                if (!recorded.Contains((grid, sx, sz))) fine.Add((grid, sx, sz, ground.FineAt(grid, sx, sz)));
            }

            // The map's own ground first: a detail sample is kept as what it stands over it.
            foreach (GroundSample s in Samples)
            {
                if (s.Grid != 0 || Math.Abs(ground.CoarseAt(s.X, s.Z) - s.After) > Same) continue;
                ground.SetCoarse(s.X, s.Z, s.Before);
                any = true;
            }

            foreach ((int grid, int sx, int sz, float height) in fine)
            {
                if (Math.Abs(ground.FineAt(grid, sx, sz) - height) > 1e-5f) ground.SetFine(grid, sx, sz, height);
            }

            return any;
        }
    }
}
