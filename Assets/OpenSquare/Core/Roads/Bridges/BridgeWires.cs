using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// Where the wires over a road or track hang inside trusses joined overhead (#1765): from the struts at the trusses'
    /// joints, since no mast can stand between them.
    /// </summary>
    public static class BridgeWires
    {
        /// <summary>One span with struts over the road, along a line of wires: where it starts and ends, and its bays; struts are at the joints between them.</summary>
        public readonly struct Truss
        {
            public readonly float From, To;
            public readonly int Bays;

            /// <summary>No truss but the underside of another deck: the wires can hang anywhere under it, and no mast can stand anywhere under it.</summary>
            public readonly bool Ceiling;

            public Truss(float from, float to, int bays, bool ceiling = false)
            {
                Ceiling = ceiling;
                From = from;
                To = to;
                Bays = Math.Max(2, bays);
            }

            /// <summary>The joint nearest to a place along the line; never one at the span's ends.</summary>
            public int JointAt(float along) => Math.Max(1, Math.Min(Bays - 1, (int)Math.Round((along - From) / Math.Max(1e-3f, To - From) * Bays)));

            public float Along(int joint) => From + (To - From) * joint / Bays;
        }

        /// <summary>
        /// The supports of a line of wires (<paramref name="stations"/>, metres along it, in order) with those inside
        /// <paramref name="trusses"/> moved to their struts: at the first and the last joint of each and evenly at joints
        /// between them, at most <paramref name="most"/> apart where the bays allow it. An open line keeps its two ends.
        /// </summary>
        public static List<float> Stations(IReadOnlyList<float> stations, IReadOnlyList<Truss> trusses, float most, float length, bool closed)
        {
            var result = new List<float>(stations.Count);
            foreach (float s in stations)
            {
                bool inside = false;
                foreach (Truss t in trusses) inside |= s > t.From - 0.5f && s < t.To + 0.5f;
                if (!inside || (!closed && (s <= 0f || s >= length))) result.Add(s);
            }

            foreach (Truss t in trusses)
            {
                int inner = t.Bays - 2, step = Math.Max(1, inner);
                float bay = (t.To - t.From) / t.Bays;

                // The longest even step from the first joint to the last that is not too long.
                while (step > 1 && (inner % step != 0 || step * bay > most)) step--;
                for (int k = 1; k <= t.Bays - 1; k += step) result.Add(t.Along(k));
            }

            result.Sort();
            for (int i = result.Count - 1; i > 0; i--)
            {
                if (result[i] - result[i - 1] < 0.5f) result.RemoveAt(i);
            }

            return result;
        }

        /// <summary>Which of the trusses a place along the line is in, -1 for none; the sloping posts at a span's ends count as outside.</summary>
        public static int TrussAt(IReadOnlyList<Truss> trusses, float along)
        {
            for (int i = 0; i < trusses.Count; i++)
            {
                if (trusses[i].Ceiling ? along > trusses[i].From - 0.01f && along < trusses[i].To + 0.01f : along > trusses[i].Along(1) - 0.3f && along < trusses[i].Along(trusses[i].Bays - 1) + 0.3f) return i;
            }

            return -1;
        }

        /// <summary>Whether a place along the line is at the foot of a truss's end post, where a mast would stand in it: a line that ends there is held by the first strut.</summary>
        public static bool AtEndPost(IReadOnlyList<Truss> trusses, float along)
        {
            foreach (Truss t in trusses)
            {
                if (!t.Ceiling && (Math.Abs(along - t.From) < 0.5f || Math.Abs(along - t.To) < 0.5f)) return true;
            }

            return false;
        }
    }
}
