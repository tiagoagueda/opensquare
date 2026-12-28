using System.Collections.Generic;

namespace OpenSquare.Core.Rendering
{
    /// <summary>
    /// Which triangles of a mesh are drawn near and which far off (#1178), where some runs of them are for one of the two only.
    /// The runs of a submesh come in the order they were built, none over another, so they are walked once and not asked
    /// about for every triangle: a road on a truss bridge has hundreds of them (#1765).
    /// </summary>
    public static class LevelOfDetailRuns
    {
        /// <summary>
        /// The ranges of a submesh's indices drawn at the level asked, first and one past the last, into <paramref name="into"/>:
        /// all of its <paramref name="count"/> indices but the runs that are for the other level.
        /// </summary>
        public static void Drawn(IReadOnlyList<(int SubMesh, int Start, int End, bool Far)> runs, int subMesh, int count, bool far, List<(int Start, int End)> into)
        {
            into.Clear();
            int from = 0;
            for (int i = 0; i < runs.Count; i++)
            {
                (int s, int start, int end, bool runFar) = runs[i];
                if (s != subMesh || runFar == far) continue;
                if (start > from) into.Add((from, start));
                if (end > from) from = end;
            }

            if (count > from) into.Add((from, count));
        }
    }
}
