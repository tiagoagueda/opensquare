using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads
{
    /// <summary>One arm of a node, as <see cref="ImportGores.Sides"/> reads it: whether it carries cars, one way only, and towards the node.</summary>
    public struct GoreArm
    {
        /// <summary>It carries cars (driving or bus lanes).</summary>
        public bool Vehicles;

        /// <summary>Its cars run one way only.</summary>
        public bool OneWay;

        /// <summary>For a one-way arm: its cars run towards the node (it arrives there), else away from it (it leaves).</summary>
        public bool Arriving;

        public GoreArm(bool vehicles, bool oneWay, bool arriving)
        {
            Vehicles = vehicles;
            OneWay = oneWay;
            Arriving = arriving;
        }
    }

    /// <summary>Which way the car arms of a node run (#1245).</summary>
    public enum GoreSides
    {
        /// <summary>Cars can come in and go on, or the node has fewer than two car arms (an end, or no road for cars).</summary>
        Through,

        /// <summary>Two or more car arms, all one way and all arriving: a merge whose road on was not built.</summary>
        OnlyArriving,

        /// <summary>Two or more car arms, all one way and all leaving: a diverge whose road in was not built.</summary>
        OnlyLeaving,
    }

    /// <summary>
    /// The city import's rules at a gore (#1245, also #1212 and #1232), free of Unity. The first piece built on an edge
    /// fixes the heights at its joined ends, and a later piece may find its ends at heights it cannot join within its
    /// grade. Refused, it left the gore with arms on one side only, and cars stopped there. Now a piece refused for an
    /// engineering reason (too steep, a curve too tight) is tried again with its free end re-planned from its joined
    /// end (<see cref="FreeEndHeight"/>); still refused, it is built as mapped and the audit warns
    /// (<c>import-built-over-limit</c>). Only a real clash (a pier, a road already there) leaves a gap, and a gore
    /// left one-sided by it is reported (<c>import-gap</c>, <see cref="Sides"/>).
    /// </summary>
    public static class ImportGores
    {
        /// <summary>A little slack on the grade limit, as the road editor allows for rounding.</summary>
        public const float GradeSlack = 0.0005f;

        /// <summary>
        /// The height a piece's free end is re-planned to (#1245): its <paramref name="planned"/> height when the straight grade
        /// from the joined end's <paramref name="joinedHeight"/> over <paramref name="length"/> (metres along the ground) is within
        /// <paramref name="maxGrade"/> at <paramref name="margin"/> of it, else the closest to it that grade reaches.
        /// </summary>
        public static float FreeEndHeight(float joinedHeight, float planned, float length, float maxGrade, float margin)
        {
            float reach = Math.Max(0f, maxGrade * margin * length);
            return Math.Min(Math.Max(planned, joinedHeight - reach), joinedHeight + reach);
        }

        /// <summary>Whether the straight grade between two heights <paramref name="length"/> metres apart is within <paramref name="maxGrade"/>.</summary>
        public static bool WithinGrade(float startHeight, float endHeight, float length, float maxGrade)
        {
            if (length <= 0f) return false;
            return Math.Abs(endHeight - startHeight) / length <= maxGrade + GradeSlack;
        }

        /// <summary>
        /// Which way a node's car arms run (#1245): <see cref="GoreSides.OnlyArriving"/> or <see cref="GoreSides.OnlyLeaving"/>
        /// when it has two or more, all one way and all the same way (a gore left with one side), else
        /// <see cref="GoreSides.Through"/>. Arms without cars (a footpath) do not count.
        /// </summary>
        public static GoreSides Sides(IReadOnlyList<GoreArm> arms)
        {
            int count = 0, arriving = 0, leaving = 0;
            for (int i = 0; i < arms.Count; i++)
            {
                GoreArm arm = arms[i];
                if (!arm.Vehicles) continue;
                count++;
                if (!arm.OneWay) return GoreSides.Through;
                if (arm.Arriving) arriving++;
                else leaving++;
            }

            if (count < 2) return GoreSides.Through;
            if (arriving == count) return GoreSides.OnlyArriving;
            return leaving == count ? GoreSides.OnlyLeaving : GoreSides.Through;
        }
    }
}
