using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transit
{
    /// <summary>What of the network diagram is under the pointer (issue #675). In the diagram's cells throughout.</summary>
    public static class DiagramPicking
    {
        /// <summary>The station nearest a point, within reach; -1 for none.</summary>
        public static int Station(NetworkDiagram diagram, float x, float y, float reach)
        {
            int found = -1;
            float best = reach * reach;
            for (int i = 0; i < (diagram?.Stations.Count ?? 0); i++)
            {
                DiagramStation s = diagram.Stations[i];
                float dx = s.X - x, dy = s.Y - y, d = dx * dx + dy * dy;
                if (d > best || found >= 0 && d == best) continue;
                best = d;
                found = i;
            }

            return found;
        }

        /// <summary>The line whose strokes (<see cref="NetworkDiagram.Strokes"/>) come nearest a point, within reach; -1 for none. Of two as near, the lower id.</summary>
        public static int Line(IReadOnlyDictionary<int, List<List<(float x, float y)>>> strokes, float x, float y, float reach)
        {
            int found = -1;
            float best = reach;
            if (strokes == null) return found;
            foreach (KeyValuePair<int, List<List<(float x, float y)>>> line in strokes)
            {
                foreach (List<(float x, float y)> way in line.Value)
                {
                    for (int i = 1; i < way.Count; i++)
                    {
                        float d = Distance(x, y, way[i - 1], way[i]);
                        if (d > best || found >= 0 && d == best && line.Key >= found) continue;
                        best = d;
                        found = line.Key;
                    }
                }
            }

            return found;
        }

        static float Distance(float x, float y, (float x, float y) a, (float x, float y) b)
        {
            float dx = b.x - a.x, dy = b.y - a.y, square = dx * dx + dy * dy;
            float t = square > 0f ? Math.Max(0f, Math.Min(1f, ((x - a.x) * dx + (y - a.y) * dy) / square)) : 0f;
            float ex = a.x + dx * t - x, ey = a.y + dy * t - y;
            return (float)Math.Sqrt(ex * ex + ey * ey);
        }
    }
}
