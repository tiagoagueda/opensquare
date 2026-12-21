using System;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// What an imported toll charges until there is a toll policy (#1369): the ruleset's default for the road's
    /// class (<c>toll</c> and <c>toll_stop</c> of its road classes, by <c>game_class</c>), or nothing to pay where
    /// it names none. The player changes any toll with the junction tool. Unity-free.
    /// </summary>
    public static class TollDefaults
    {
        static readonly int[] s_Cents = new int[16];
        static readonly int[] s_StopMs = new int[16];

        /// <summary>
        /// Sets the defaults from the ruleset in force: <paramref name="of"/> gives a class's toll in cents and the
        /// stop at a barrier in milliseconds (0 for <see cref="JunctionSettings.DefaultTollServiceMs"/>), or null where
        /// the ruleset names none. Null clears them all.
        /// </summary>
        public static void Set(Func<RoadClass, (int cents, int stopMs)?> of)
        {
            for (int i = 0; i < s_Cents.Length; i++)
            {
                (int cents, int stopMs)? d = of?.Invoke((RoadClass)i);
                s_Cents[i] = d is { } v ? Math.Max(0, v.cents) : 0;
                s_StopMs[i] = d is { } w ? Math.Max(0, w.stopMs) : 0;
            }
        }

        /// <summary>The toll a vehicle pays on a road of this class, cents; 0 where the ruleset names none.</summary>
        public static int CentsFor(RoadClass roadClass) => (int)roadClass < s_Cents.Length ? s_Cents[(int)roadClass] : 0;

        /// <summary>How long a vehicle stops at a toll barrier of this class, milliseconds; 0 for the game's own.</summary>
        public static int StopMsFor(RoadClass roadClass) => (int)roadClass < s_StopMs.Length ? s_StopMs[(int)roadClass] : 0;

        /// <summary>
        /// The junction settings of an OSM toll (#1369) on a road of this class: a toll barrier for a booth, an
        /// electronic toll for a gantry, charging the class's default; null when the control holds no toll.
        /// </summary>
        public static JunctionSettings? Imported(OsmStreetControl control, RoadClass roadClass)
        {
            if ((control & OsmStreetControl.Toll) == 0) return null;
            bool booth = (control & OsmStreetControl.TollBooth) != 0;
            JunctionSettings s = JunctionSettings.Of(booth ? IntersectionControl.TollBarrier : IntersectionControl.TollGantry);
            s.TollCents = CentsFor(roadClass);
            if (booth) s.TollServiceMs = StopMsFor(roadClass);
            return s.Clamped();
        }
    }
}
