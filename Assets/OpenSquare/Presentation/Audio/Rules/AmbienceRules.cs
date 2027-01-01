using System;

namespace OpenSquare.Presentation.Audio
{
    /// <summary>
    /// The numbers behind the background sounds (#1932): where they are
    /// listened for, how loud the surf and a works are. Unity-free so it can be
    /// tested. Presentation only.
    /// </summary>
    public static class AmbienceRules
    {
        /// <summary>How far from the camera the place listened at may lie, metres, with the camera this high above the ground.</summary>
        public static float ListenReach(float height) => height <= 0f ? 0f : height * height * 0.1f;

        /// <summary>
        /// Where to listen between the place under the camera (0) and the place
        /// it looks at (1), <paramref name="distance"/> metres off. Low down,
        /// near the camera; from 20 m up, in any usual view, where it looks.
        /// </summary>
        public static float ListenShare(float height, float distance) => distance <= 1f ? 1f : Math.Min(1f, ListenReach(height) / distance);

        /// <summary>
        /// The <paramref name="k"/>th of <paramref name="n"/> rows of the listening square, from the middle
        /// outwards: a coast is judged only a few squares at a time, and the middle ones count most.
        /// </summary>
        public static int MiddleFirst(int k, int n) => (n - 1) / 2 + ((k & 1) == 1 ? (k + 1) / 2 : -(k / 2));

        // ------------------------------------------------------------------ nature

        /// <summary>Birds sing by the light of the sky (0 night, 1 day); what nature is left sounds at night.</summary>
        public static float Birds(float nature, float daylight) => nature * Math.Clamp(daylight, 0f, 1f);

        public static float Insects(float nature, float daylight) => nature * (1f - Math.Clamp(daylight, 0f, 1f));

        // ------------------------------------------------------------------ surf

        /// <summary>Where the surf is listened for beyond the listening square when the camera is low: these distances, in this many directions.</summary>
        public static readonly float[] SurfRings = { 60f, 120f, 240f, 400f };
        public const int SurfDirections = 12;

        /// <summary>Camera heights between which the surf from further off fades out: higher up the listening square is wide enough.</summary>
        public const float SurfLow = 60f, SurfHigh = 200f;

        /// <summary>How loud the surf is from this far along the ground, 0 to 1.</summary>
        public static float SurfFrom(float metres) => metres >= 600f ? 0f : 60f / (60f + Math.Max(0f, metres)) * (1f - metres / 600f);

        /// <summary>How strong the surf is in this wind, m/s: half in a calm, full from a strong breeze. NaN (no weather) is a light breeze.</summary>
        public static float SurfInWind(float wind) => 0.5f + 0.5f * Math.Clamp((float.IsNaN(wind) ? 4f : wind) / 12f, 0f, 1f);

        // ------------------------------------------------------------------ works

        /// <summary>A works shut for the night still has its fans and boilers on.</summary>
        public const float ShutShare = 0.3f;

        /// <summary>Floor area from which a works is as loud as its kind gets, m².</summary>
        public const float LargeWorks = 1500f;

        /// <summary>A works is heard this far outside its plot, metres.</summary>
        public const float WorksReach = 60f;

        /// <summary>
        /// How loud a works with power and people in it is, 0 to 1.
        /// </summary>
        /// <param name="pollution">Its industry's pollution class: 0 none to 3 heavy.</param>
        /// <param name="area">Floor area for industry in the building, m².</param>
        /// <param name="open">Whether it works at this hour (<see cref="Open"/>).</param>
        /// <param name="work">Share of its usual work it does today, 0 to 1.</param>
        public static float Works(int pollution, float area, bool open, float work)
        {
            if (area <= 0f || work <= 0f) return 0f;
            float kind = pollution switch { <= 0 => 0.25f, 1 => 0.45f, 2 => 0.7f, _ => 1f };
            float size = Math.Clamp(MathF.Sqrt(area / LargeWorks), 0.2f, 1f);
            return kind * size * (open ? 1f : ShutShare) * Math.Min(1f, work);
        }

        /// <summary>
        /// Whether hours from one minute of the day to another (past midnight
        /// when the second is not later) hold an hour of the day, 0 to 24. The
        /// day of the week is left out: the sky's day is not the calendar's.
        /// </summary>
        public static bool Open(int openMinute, int closeMinute, float hour)
        {
            float minute = hour * 60f;
            return closeMinute > openMinute ? minute >= openMinute && minute < closeMinute : minute >= openMinute || minute < closeMinute;
        }

        /// <summary>A works' sound <paramref name="metres"/> outside its plot, 0 to 1.</summary>
        public static float WorksFrom(float metres) => Math.Clamp(1f - metres / WorksReach, 0f, 1f);
    }
}
