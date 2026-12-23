using System;
using System.Collections.Generic;
using OpenSquare.Core.Transit;
using Unity.Mathematics;

namespace OpenSquare.Core.Freight
{
    /// <summary>A stretch of a loading place on one piece of a cut track, and its share of the whole place.</summary>
    public readonly struct PlaceSpan
    {
        /// <summary>On the piece from the old start to the cut; else on the piece from the cut on.</summary>
        public readonly bool OnLeft;

        /// <summary>Metres along that piece.</summary>
        public readonly float From, To;

        /// <summary>Its part of the place's length, 0 to 1.</summary>
        public readonly double Share;

        public PlaceSpan(bool onLeft, float from, float to, double share)
        {
            OnLeft = onLeft;
            From = from;
            To = to;
            Share = share;
        }
    }

    /// <summary>
    /// Loading places kept through track edits (#1363), as platforms are (<see cref="PlatformSpans"/>) but for a cut through
    /// the middle of one: it becomes a place on each side, together as long as before.
    /// </summary>
    public static class FreightSpans
    {
        /// <summary>A piece of a place shorter than this goes to the other side of the cut, metres.</summary>
        public const float Sliver = 0.5f;

        /// <summary>Metres are kept to the centimetre, so every machine stores the same number.</summary>
        public static float Round(float metres) => (float)(Math.Round((double)metres * 100.0) / 100.0);

        /// <summary>
        /// A place from <paramref name="from"/> to <paramref name="to"/> on a track <paramref name="oldLength"/> long cut
        /// <paramref name="at"/> metres along it, on pieces <paramref name="leftLength"/> and <paramref name="rightLength"/>
        /// long: one stretch, or one on each piece. Their shares add up to 1.
        /// </summary>
        public static List<PlaceSpan> Split(float from, float to, float at, float oldLength, float leftLength, float rightLength)
        {
            var spans = new List<PlaceSpan>(2);
            float lo = math.min(from, to), hi = math.max(from, to);
            at = math.clamp(at, 0f, oldLength);
            if (at - lo < Sliver || hi - at < Sliver)
            {
                SplitSpan s = PlatformSpans.Split(lo, hi, at, oldLength, leftLength, rightLength);
                spans.Add(new PlaceSpan(s.OnLeft, Round(s.From), Round(s.To), 1.0));
                return spans;
            }

            double share = (at - lo) / (double)(hi - lo);
            float left = at > 0f ? leftLength / at : 1f, right = oldLength > at ? rightLength / (oldLength - at) : 1f;
            spans.Add(new PlaceSpan(true, Round(lo * left), Round(leftLength), share));
            spans.Add(new PlaceSpan(false, 0f, Round((hi - at) * right), 1.0 - share));
            return spans;
        }

        /// <summary>A sum shared between the two sides of a cut, adding up to it again.</summary>
        public static (long left, long right) Share(long cents, double leftShare)
        {
            long left = Math.Max(0, Math.Min(cents, (long)Math.Round(cents * leftShare)));
            return (left, cents - left);
        }

        /// <summary>Positions given by hand, shared between the two sides, at least one on each of two or more. A single one stays whole on the longer side, and the other has none; 0 stays 0: from the length.</summary>
        public static (int left, int right) SharePositions(int positions, double leftShare)
        {
            if (positions <= 0) return (0, 0);
            if (positions == 1) return leftShare >= 0.5 ? (1, 0) : (0, 1);
            int left = Math.Max(1, Math.Min(positions - 1, (int)Math.Round(positions * leftShare)));
            return (left, positions - left);
        }

        /// <summary>Whether two stretches of one track are in each other's way: they overlap, and lie on the same side or one takes both (side 0).</summary>
        public static bool Clash(int sideA, float fromA, float toA, int sideB, float fromB, float toB) =>
            (sideA == 0 || sideB == 0 || Math.Sign(sideA) == Math.Sign(sideB)) && fromA < toB - 0.01f && toA > fromB + 0.01f;

        /// <summary>Whether a new junction <paramref name="along"/> metres along a track falls on a place there or within a switch's length (<paramref name="clear"/>) of it.</summary>
        public static bool TooNear(float along, float from, float to, float clear) => along > from - clear && along < to + clear;

        /// <summary>The role of the track two are joined into: what both had, else none.</summary>
        public static FreightTrackRole Join(FreightTrackRole first, FreightTrackRole second) => first == second ? first : FreightTrackRole.None;
    }
}
