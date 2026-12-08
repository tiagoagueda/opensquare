using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;

namespace OpenSquare.Core.Forestry
{
    /// <summary>
    /// Clearing the natural woodland inside a rectangle (M13 wave 2, the woodland
    /// permit of an area bulldoze; docs/ROADS.md, "Clearing an area"). Natural
    /// woodland is the forest stands on natural land (<see cref="ForestStands"/>):
    /// a stand whose centre is inside the rectangle and that still holds timber is
    /// cleared. Protected land's woods (a reserve) are never cleared. A cleared
    /// stand starts again from bare ground, as one that is felled does. Pure, so
    /// it is tested in .NET.
    /// </summary>
    public static class WoodlandClearing
    {
        /// <summary>One stand to clear: its cell and its centre on the map.</summary>
        public readonly struct Cell
        {
            public readonly int I, J;
            public readonly float X, Z;

            public Cell(int i, int j, float x, float z)
            {
                I = i;
                J = j;
                X = x;
                Z = z;
            }
        }

        /// <summary>
        /// The stands of natural woodland with their centre in <paramref name="area"/> and timber on them;
        /// <paramref name="reserve"/> counts the protected stands inside that stay.
        /// </summary>
        public static List<Cell> Find(ForestStands forest, in AreaSelection area, out int reserve)
        {
            reserve = 0;
            var cells = new List<Cell>();
            if (forest == null) return cells;

            int i0 = Math.Max(0, (int)Math.Floor((area.MinX - forest.OriginX) / ForestStands.CellMetres));
            int i1 = Math.Min(forest.CellsX - 1, (int)Math.Floor((area.MaxX - forest.OriginX) / ForestStands.CellMetres));
            int j0 = Math.Max(0, (int)Math.Floor((area.MinZ - forest.OriginZ) / ForestStands.CellMetres));
            int j1 = Math.Min(forest.CellsZ - 1, (int)Math.Floor((area.MaxZ - forest.OriginZ) / ForestStands.CellMetres));
            for (int j = j0; j <= j1; j++)
            {
                float z = forest.CentreZ(j);
                for (int i = i0; i <= i1; i++)
                {
                    float x = forest.CentreX(i);
                    if (!area.Contains(x, z) || !forest.TryGet(i, j, out Stand stand)) continue;
                    if (stand.Use == StandUse.Reserve)
                    {
                        reserve++;
                        continue;
                    }

                    if (stand.VolumePerHa > 0f) cells.Add(new Cell(i, j, x, z));
                }
            }

            return cells;
        }

        /// <summary>
        /// Clears them: the timber is lost (not felled, so it is not counted as logs) and the stands regrow from bare
        /// ground. Returns how many stands were cleared.
        /// </summary>
        public static int Clear(ForestStands forest, in AreaSelection area)
        {
            List<Cell> cells = Find(forest, area, out _);
            int cleared = 0;
            foreach (Cell c in cells)
            {
                if (forest.BurnAt(c.X, c.Z, 1.0) > 0) cleared++;
            }

            if (cleared > 0) forest.CanopyChanged();
            return cleared;
        }
    }
}
