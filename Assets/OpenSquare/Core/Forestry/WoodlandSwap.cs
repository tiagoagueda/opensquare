using System.Collections.Generic;
using OpenSquare.Core.Roads;

namespace OpenSquare.Core.Forestry
{
    /// <summary>
    /// Swapping natural woodland between broadleaf and conifer inside a
    /// rectangle (issue #692; docs/ROADS.md, "Replacing in an area"). It takes
    /// the stands <see cref="WoodlandClearing.Find"/> takes, so protected land's
    /// woods stay, under the same permit and fee; but the wood stays a wood:
    /// a stand keeps its age and how fully it is stocked, and leaves no bare
    /// ground for the neighbours to mind. Pure, so it is tested in .NET.
    /// </summary>
    public static class WoodlandSwap
    {
        /// <summary>The stands in the area that would become <paramref name="to"/>; <paramref name="reserve"/> counts protected stands that stay.</summary>
        public static List<WoodlandClearing.Cell> Find(ForestStands forest, in AreaSelection area, TreeKind to, out int reserve)
        {
            List<WoodlandClearing.Cell> cells = WoodlandClearing.Find(forest, area, out reserve);
            cells.RemoveAll(c => !forest.TryGet(c.I, c.J, out Stand s) || s.Kind == to);
            return cells;
        }

        /// <summary>The replanting fee, by the hectares that still stand, as clearing them costs.</summary>
        public static long FeeCents(ForestStands forest, in AreaSelection area, TreeKind to, long centsPerHectare) =>
            forest == null ? 0 : WoodlandFelling.FeeCents(WoodlandClearing.Hectares(forest, Find(forest, area, to, out _)), centsPerHectare);

        /// <summary>Swaps them; returns the stands swapped, by <see cref="ForestStands.IndexAt"/>, for <see cref="Restore"/>.</summary>
        public static int[] Swap(ForestStands forest, in AreaSelection area, TreeKind to)
        {
            var swapped = new List<int>();
            foreach (WoodlandClearing.Cell c in Find(forest, area, to, out _))
            {
                if (forest.Convert(c.I, c.J, to)) swapped.Add(c.J * forest.CellsX + c.I);
            }

            if (swapped.Count > 0) forest.CanopyChanged();
            return swapped.ToArray();
        }

        /// <summary>
        /// Gives the stands their kind back (undo): one felled, cleared or
        /// swapped since, or no longer woodland, is left as it is. Returns how
        /// many went back.
        /// </summary>
        public static int Restore(ForestStands forest, IReadOnlyList<int> stands, TreeKind kind)
        {
            if (forest == null || stands == null) return 0;
            int back = 0;
            foreach (int k in stands)
            {
                if (k < 0) continue;
                int i = k % forest.CellsX, j = k / forest.CellsX;
                if (!forest.TryGet(i, j, out Stand s) || !(s.VolumePerHa > 0f)) continue;
                if (forest.Convert(i, j, kind)) back++;
            }

            if (back > 0) forest.CanopyChanged();
            return back;
        }
    }
}
