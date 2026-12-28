using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// Where a pier's legs can stand across a deck that runs along or slanting over streets and tracks (#1765): never on
    /// what vehicles, bicycles or trains use, on a median wide enough for a column, or outside the kerbs. Unity-free.
    /// </summary>
    public static class PierRoom
    {
        /// <summary>A stretch of a road's width that keeps the middle of a column out, metres right of its centre line, the room kept beside it counted.</summary>
        public readonly struct Strip
        {
            public readonly float From, To;

            public Strip(float from, float to)
            {
                From = from;
                To = to;
            }
        }

        /// <summary>How far off the deck's middle a single column may carry it: within the middle half of the deck.</summary>
        public const float ColumnOffset = 0.5f;

        /// <summary>
        /// How deep the beam of a portal hangs under the deck at least, metres: as the beam across the columns of a wide pier is
        /// drawn. A long one is deeper (<see cref="BridgeRules.PortalBeamDepth"/>).
        /// </summary>
        public const float BeamDepth = 1.6f;

        /// <summary>How deep a placed pier hangs under the deck: a portal's beam, or the head of a column.</summary>
        public static float Beam(PierForm form, float left, float right, BridgeRules rules) => form == PierForm.Portal ? rules.PortalBeamDepth(right - left) : BeamDepth * 0.5f;

        static bool Used(LaneType type) => type switch
        {
            LaneType.Sidewalk or LaneType.Planting or LaneType.Median or LaneType.Buffer => false,
            _ => true,
        };

        /// <summary>
        /// The strips of a road or railway no column may stand in. All of a railway, and of a path with no carriageway; of
        /// a street from kerb to kerb, but for medians a column fits in. <paramref name="margin"/> is kept from a kerb to the
        /// column's middle (<see cref="BridgeRules.PierMargin"/>); in a median the column fills what there is.
        /// </summary>
        public static void Strips(CrossSection section, float margin, List<Strip> into)
        {
            float half = section.HalfWidth;
            int first = -1, last = -1;
            for (int i = 0; i < section.Lanes.Count; i++)
            {
                if (!Used(section.Lanes[i].Type)) continue;
                if (first < 0) first = i;
                last = i;
            }

            if (first < 0 || section.Network == TrackNetwork.Rail)
            {
                into.Add(new Strip(-half - margin, half + margin));
                return;
            }

            float from = section.LaneOffset(first) - section.Lanes[first].Width * 0.5f - margin, at = from + margin, free = 0f;
            for (int i = first; i <= last; i++)
            {
                float width = section.Lanes[i].Width;
                if (!Used(section.Lanes[i].Type))
                {
                    free += width;
                }
                else
                {
                    if (free >= 2f * PlacedPier.HalfAcross - 1e-3f)
                    {
                        into.Add(new Strip(from, at - free + PlacedPier.HalfAcross));
                        from = at - PlacedPier.HalfAcross;
                    }

                    free = 0f;
                }

                at += width;
            }

            into.Add(new Strip(from, at + margin));
        }

        /// <summary>
        /// Finds the legs of a pier across a deck <paramref name="deckHalf"/> metres wide each side: a column as near
        /// its middle as there is room, else a portal, its legs as near each other as they go, no more than
        /// the rules' <see cref="BridgeRules.PortalClear"/> apart. <paramref name="strips"/> are in metres right of the deck's
        /// middle; <paramref name="stands"/> says whether a leg can stand at a place for anything else (water, a building), and
        /// <paramref name="room"/> how deep a beam from one leg to another may hang under the deck, metres (null: no portal);
        /// <paramref name="head"/> the same for the head of a column, from it to itself (null: not asked).
        /// </summary>
        public static bool Find(List<Strip> strips, float deckHalf, BridgeRules rules, Func<float, float, float> room, Func<float, bool> stands, out PierForm form, out float left, out float right,
            Func<float, float, float> head = null)
        {
            form = PierForm.Ordinary;
            left = right = 0f;
            float reach = rules.PortalClear + 2f * PlacedPier.HalfAcross;
            var places = new List<float> { 0f };
            foreach (Strip s in strips)
            {
                places.Add(s.From);
                places.Add(s.To);
            }

            places.RemoveAll(x => Math.Abs(x) > reach || !Free(strips, x));
            places.Sort((x, y) => Math.Abs(x) != Math.Abs(y) ? Math.Abs(x).CompareTo(Math.Abs(y)) : x.CompareTo(y));
            foreach (float x in places)
            {
                if (Math.Abs(x) > deckHalf * ColumnOffset) break;
                if (!stands(x) || (head != null && Beam(PierForm.Column, x, x, rules) > head(x, x) + 1e-3f)) continue;
                form = PierForm.Column;
                left = right = x;
                return true;
            }

            if (room == null) return false;
            float best = float.MaxValue;
            foreach (float a in places)
            {
                if (a >= 0f) continue;
                foreach (float b in places)
                {
                    if (b <= 0f || b - a >= best || b - a > reach + 1e-3f || rules.PortalBeamDepth(b - a) > room(a, b) + 1e-3f || !stands(a) || !stands(b)) continue;
                    best = b - a;
                    left = a;
                    right = b;
                }
            }

            if (best == float.MaxValue) return false;
            form = PierForm.Portal;
            return true;
        }

        static bool Free(List<Strip> strips, float x)
        {
            foreach (Strip s in strips)
            {
                if (x > s.From + 1e-3f && x < s.To - 1e-3f) return false;
            }

            return true;
        }
    }
}
