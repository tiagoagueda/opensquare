using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Terrain
{
    /// <summary>The ground a grading changed, noted and put back (#1536).</summary>
    public sealed partial class TerrainMap : IRecordedGround
    {
        /// <summary>While set, a corridor's grading notes in it every sample it writes (<see cref="Terraformer.GradeCorridor"/>).</summary>
        public GroundRecord Recording { get; set; }

        /// <summary>Puts back what <paramref name="record"/> noted (<see cref="GroundRecord.PutBack"/>) and tells the views; false when nothing was.</summary>
        public bool PutBack(GroundRecord record)
        {
            if (record == null || !record.PutBack(this)) return false;
            CommitDeltas(AreaOf(record.Samples));
            return true;
        }

        /// <summary>The rectangle recorded samples lie in (min.xy, max.xy).</summary>
        float4 AreaOf(IReadOnlyList<GroundSample> samples)
        {
            float2 min = new float2(float.MaxValue), max = new float2(float.MinValue);
            foreach (GroundSample s in samples)
            {
                float2 p = s.Grid == 0 ? Definition.Min + new float2(s.X, s.Z) * Definition.CellSize : DetailSamplePosition(s.Grid, s.X, s.Z);
                min = math.min(min, p);
                max = math.max(max, p);
            }

            return new float4(min, max);
        }

        float IRecordedGround.CoarseAt(int i, int j) => Delta(i, j);

        void IRecordedGround.SetCoarse(int i, int j, float delta) => SetDelta(i, j, delta);

        float IRecordedGround.FineAt(int grid, int sx, int sz) => HeightAt(DetailSamplePosition(grid, sx, sz));

        void IRecordedGround.SetFine(int grid, int sx, int sz, float height) => SetDetailHeight(grid, sx, sz, height);

        int IRecordedGround.SpacingAt(int grid, int sx, int sz)
        {
            float2 p = DetailSamplePosition(grid, sx, sz);
            const float beside = TerrainDetail.FinestSpacing * 0.25f;
            int coarsest = 0;
            for (int n = 0; n < 4; n++)
            {
                int spacing = Detail.SpacingAt(p.x + ((n & 1) == 0 ? -beside : beside), p.y + ((n & 2) == 0 ? -beside : beside));
                coarsest = math.max(coarsest, spacing == 0 ? TerrainDetail.CoarsestSpacing : spacing);
            }

            return coarsest;
        }

        List<(int grid, int sx, int sz)> IRecordedGround.FineOver(IReadOnlyList<GroundSample> samples)
        {
            var found = new List<(int grid, int sx, int sz)>();
            if (Detail.TileCount == 0 || samples.Count == 0) return found;
            float4 area = AreaOf(samples);
            float cell = Definition.CellSize;   // the map's own ground slopes to the next sample
            Detail.Plan(area.x - cell, area.y - cell, area.z + cell, area.w + cell, TerrainDetail.CoarsestSpacing, p =>
            {
                float2 at = DetailSamplePosition(p.Grid, p.Sx, p.Sz);
                if (Detail.SpacingAt(at.x, at.y) != 0) found.Add((p.Grid, p.Sx, p.Sz));
            });
            found.Sort((a, b) => a.grid != b.grid ? b.grid.CompareTo(a.grid) : a.sz != b.sz ? a.sz.CompareTo(b.sz) : a.sx.CompareTo(b.sx));
            return found;
        }
    }
}
