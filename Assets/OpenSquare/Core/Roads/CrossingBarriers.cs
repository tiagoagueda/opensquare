using System.Collections.Generic;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Where the barriers of a level crossing go across one road arm (#1141): one
    /// for each carriageway (the lanes between kerbed strips: either side of a
    /// median, a separated cycle track), spanning only the lanes that come up to
    /// the crossing, as half barriers do. A divided road gets a barrier on each
    /// side of its median, one on each arm; a two-way street one over its
    /// approaching half on each arm. Where a road crosses tram track of its
    /// own, its signals light while a tram is near (<see cref="TramNear"/>).
    /// Plain maths, tested without Unity.
    /// </summary>
    public static class CrossingBarriers
    {
        /// <summary>One strip across the arm, looking away from the crossing: its edges (offsets to the right), and what it is.</summary>
        public struct Strip
        {
            public float Left, Right;

            /// <summary>Part of a carriageway (a lane, parking, a shoulder, track in the street); false for pavements, verges, medians.</summary>
            public bool Carriageway;

            /// <summary>Traffic moves along it (not parking, nor a shoulder).</summary>
            public bool Moving;

            /// <summary>Its traffic comes towards the crossing (or goes both ways).</summary>
            public bool Approaching;
        }

        /// <summary>The spans a barrier closes, left to right, as offsets to the right looking away from the crossing.</summary>
        public static List<(float Left, float Right)> Spans(IReadOnlyList<Strip> strips)
        {
            var spans = new List<(float, float)>();
            int k = 0;
            while (k < strips.Count)
            {
                if (!strips[k].Carriageway)
                {
                    k++;
                    continue;
                }

                float left = float.MaxValue, right = float.MinValue;
                for (; k < strips.Count && strips[k].Carriageway; k++)
                {
                    Strip s = strips[k];
                    if (!s.Moving || !s.Approaching) continue;
                    if (s.Left < left) left = s.Left;
                    if (s.Right > right) right = s.Right;
                }

                if (right > left)
                {
                    spans.Add((left, right));
                }
            }

            return spans;
        }

        /// <summary>
        /// A road's signals at tram track of its own light up while a tram is
        /// this close to the crossing, metres: about six seconds at a tram's
        /// speed in town, in time for traffic to stop (#1141).
        /// </summary>
        public const float TramWarnMetres = 45f;

        /// <summary>Whether any tram (positions on the ground plane, x and z) is within <see cref="TramWarnMetres"/> of the crossing.</summary>
        public static bool TramNear(IReadOnlyList<System.Numerics.Vector2> trams, System.Numerics.Vector2 crossing)
        {
            for (int i = 0; i < trams.Count; i++)
            {
                if (System.Numerics.Vector2.DistanceSquared(trams[i], crossing) <= TramWarnMetres * TramWarnMetres) return true;
            }

            return false;
        }
    }
}
