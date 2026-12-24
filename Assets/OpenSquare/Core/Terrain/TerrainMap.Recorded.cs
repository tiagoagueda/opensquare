using System.Collections.Generic;
using Unity.Mathematics;

namespace OpenSquare.Core.Terrain
{
    /// <summary>The ground a grading changed, noted and put back (#1536).</summary>
    public sealed partial class TerrainMap : IRecordedGround
    {
        /// <summary>While set, a corridor's grading notes in it every sample it writes (<see cref="Terraformer.GradeCorridor"/>).</summary>
        public GroundRecord Recording { get; set; }

        /// <summary>
        /// Puts back what <paramref name="record"/> noted (<see cref="GroundRecord.PutBack"/>), hands it on to the other
        /// gradings that can still be undone (<paramref name="later"/> and <paramref name="earlier"/> than it, each oldest first, #1645) and tells the views; false when nothing was put back.
        /// </summary>
        public bool PutBack(GroundRecord record, IReadOnlyList<GroundRecord> later = null, IReadOnlyList<GroundRecord> earlier = null)
        {
            if (record == null || record.Samples.Count == 0) return false;
            bool any = record.PutBack(this, later, earlier);
            CommitDeltas(AreaOf(record.Samples));   // the detail's spacing may have changed though no ground moved
            return any;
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

        bool IRecordedGround.Follows(int grid, int sx, int sz)
        {
            float2 p = DetailSamplePosition(grid, sx, sz);
            const float beside = TerrainDetail.FinestSpacing * 0.25f;
            for (int n = 0; n < 4; n++)
            {
                // No detail there (0): nothing to follow.
                if (Detail.SpacingAt(p.x + ((n & 1) == 0 ? -beside : beside), p.y + ((n & 2) == 0 ? -beside : beside)) > grid) return true;
            }

            return false;
        }

        int IRecordedGround.CellSpacing(int hx, int hz)
        {
            const float middle = TerrainDetail.CellHalves * 0.25f;
            int spacing = Detail.SpacingAt(Detail.MinX + hx * 0.5f + middle, Detail.MinZ + hz * 0.5f + middle);
            return spacing == 0 ? TerrainDetail.CoarsestSpacing : spacing;
        }

        void IRecordedGround.SetCellSpacing(int hx, int hz, int spacing) => Detail.SetCellSpacing(hx, hz, spacing);

        /// <summary>Has the record look at the ground over an area (min.xy, max.xy) and a little beyond, before a grading writes there.</summary>
        internal void LookBefore(GroundRecord record, float4 area)
        {
            const int cell = TerrainDetail.CellHalves;
            int lastX = Detail.SamplesX(TerrainDetail.HalfMetre) - 1, lastZ = Detail.SamplesZ(TerrainDetail.HalfMetre) - 1;
            float beyond = 3f * Definition.CellSize;   // the detail is written a little past the map's own samples
            int From(float at, float min) => math.max(0, (int)math.floor((at - beyond - min) * 2f / cell) * cell);
            int To(float at, float min, int last) => math.min(last, (int)math.ceil((at + beyond - min) * 2f / cell) * cell);
            record.Look(this, From(area.x, Detail.MinX), From(area.y, Detail.MinZ), To(area.z, Detail.MinX, lastX), To(area.w, Detail.MinZ, lastZ));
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
