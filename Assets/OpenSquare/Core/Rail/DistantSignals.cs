using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// Where a distant signal stands (#1148): a braking distance before a home signal, found by walking back
    /// along the single way into the home signal's lane. Unity-free, so the walk is tested without the game;
    /// <c>RailSignalPresenter</c> only lists the lanes and draws the result.
    /// </summary>
    public static class DistantSignals
    {
        /// <summary>One lane of the approach, nearest the home signal first.</summary>
        public struct Step
        {
            public float Length;

            /// <summary>The lane has a main signal, standing <see cref="MainSignalAt"/> metres in.</summary>
            public bool HasMainSignal;
        }

        /// <summary>How far into its lane a main signal stands, metres (the presenter's inset).</summary>
        public const float MainSignalAt = 6f;

        /// <summary>The nearest a distant signal may stand to a main signal's post, metres: it is moved back clear of it.</summary>
        public const float ClearOfMain = 12f;

        /// <summary>A distant signal's place: index into the steps (0 is the home signal's own lane) and metres along that lane.</summary>
        public struct Place
        {
            public int Step;
            public float Along;
            public bool Found;
        }

        /// <summary>
        /// Metres from the home signal back to the nearest main signal on the approach, infinity when there is none within the steps.
        /// <paramref name="homeAlong"/> is how far along the home lane the home signal stands.
        /// </summary>
        public static float MetresToMainSignal(IReadOnlyList<Step> approach, float homeAlong)
        {
            float back = 0f;
            for (int i = 0; i < approach.Count; i++)
            {
                float top = i == 0 ? homeAlong : approach[i].Length;
                if (approach[i].HasMainSignal && top >= MainSignalAt) return back + (top - MainSignalAt);
                back += top;
            }

            return float.PositiveInfinity;
        }

        /// <summary>
        /// The place <paramref name="distance"/> metres back from the home signal. When the way back ends first (a junction behind,
        /// or the end of the track) it stands as far back as the approach goes, <see cref="Place.Found"/> false. A spot within
        /// <see cref="ClearOfMain"/> of a main signal's post on its lane is moved back to just before it (or, on a lane too short for that, to the lane's start).
        /// </summary>
        public static Place Locate(IReadOnlyList<Step> approach, float homeAlong, float distance)
        {
            float remaining = Math.Max(0f, distance);
            for (int i = 0; i < approach.Count; i++)
            {
                float top = i == 0 ? homeAlong : approach[i].Length;
                if (remaining <= top || i == approach.Count - 1)
                {
                    float along = Math.Max(0f, top - remaining);
                    if (approach[i].HasMainSignal && Math.Abs(along - MainSignalAt) < ClearOfMain)
                    {
                        along = Math.Max(0f, MainSignalAt - ClearOfMain);
                    }

                    return new Place { Step = i, Along = along, Found = remaining <= top };
                }

                remaining -= top;
            }

            return new Place { Step = 0, Along = 0f, Found = false };
        }
    }
}
