using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>What a pier over a street or track looks like where an ordinary one, under the whole deck, would stand on it (#1765).</summary>
    public enum PierForm : byte
    {
        /// <summary>The bridge's ordinary pier.</summary>
        Ordinary,

        /// <summary>One column with a head under the deck: in the median of the street below, or beside its carriageway.</summary>
        Column,

        /// <summary>A beam under the deck on two legs, one each side of the carriageway or tracks below.</summary>
        Portal,
    }

    /// <summary>A pier placed for what is below it: metres along the road, its form, and where its legs stand, metres right of the deck's centre line (the same for a column).</summary>
    public struct PlacedPier
    {
        public float Along;
        public PierForm Form;
        public float Left;
        public float Right;

        public PlacedPier(float along, PierForm form, float left, float right)
        {
            Along = along;
            Form = form;
            Left = left;
            Right = right;
            DeckRoom = 0f;
        }

        /// <summary>Half a column's or a leg's width across the deck, and along it, metres (as the two columns of a wide pier are drawn).</summary>
        public const float HalfAcross = 1.25f, HalfAlong = 0.8f;

        /// <summary>How far under the deck a pier's beam or head reaches at least, as a share of the deck's half width.</summary>
        public const float HeadShare = 0.8f;

        /// <summary>For a portal: how deep the deck over it may be before its beam hangs into the room over the street, metres; 0: not known.</summary>
        public float DeckRoom;
    }

    /// <summary>Answers where a pier can stand among the streets and tracks a bridge runs over.</summary>
    public interface IPierSites
    {
        /// <summary>Whether a column or a portal can stand <paramref name="along"/> metres along the road, and which.</summary>
        bool At(float along, out PlacedPier pier);
    }

    /// <summary>What stands at an end of the piece of road being designed.</summary>
    public enum BridgeEnd : byte
    {
        /// <summary>Nothing yet: a deck that ends there in the air gets a pier, which this piece pays for.</summary>
        New,

        /// <summary>A new pier that the piece it meets there pays for: checked, not priced.</summary>
        Shared,

        /// <summary>A pier that stands already: neither checked nor priced.</summary>
        Standing,
    }

    /// <summary>What stands at the two ends of the piece of road being designed.</summary>
    public struct BridgeEnds
    {
        public BridgeEnd Start;
        public BridgeEnd End;

        public BridgeEnds(BridgeEnd start, BridgeEnd end)
        {
            Start = start;
            End = end;
        }

        /// <summary>Nothing to check or price at either end.</summary>
        public static BridgeEnds BothStanding => new BridgeEnds(BridgeEnd.Standing, BridgeEnd.Standing);
    }

    /// <summary>
    /// A viaduct along or slanting over a street (#1765): a stretch no ordinary pier may stand in, longer than a
    /// plain span, gets piers that fit the street, a column in its median or beside it, else a portal over it
    /// (<see cref="IPierSites"/>), as near the usual spacing as they go; where there is no room the span grows, and where no
    /// type spans that far either the road is refused. Unity-free.
    /// </summary>
    public static class PierGaps
    {
        /// <summary>How finely a place for a pier is looked for, metres.</summary>
        const float Look = 1f;

        /// <summary>Adds to <paramref name="into"/> the piers of a stretch from <paramref name="from"/> to <paramref name="to"/>, spans up to <paramref name="limit"/> metres where they can be.</summary>
        public static void Fill(float from, float to, float spacing, float limit, float least, IPierSites sites, List<PlacedPier> into)
        {
            float x = from;
            while (to - x > limit + 1e-3f)
            {
                float lo = x + least, hi = Math.Min(x + limit, to - least), want = Math.Max(lo, Math.Min(hi, x + Math.Min(spacing, limit)));
                bool found = false;
                PlacedPier pier = default;
                for (float d = 0f; !found && (want - d >= lo || want + d <= hi); d += Look)
                {
                    found = (want - d >= lo && sites.At(want - d, out pier)) || (d > 0f && want + d <= hi && sites.At(want + d, out pier));
                }

                // No room within a plain span: the next place there is, over a longer one.
                for (float at = hi + Look; !found && at <= to - least; at += Look) found = sites.At(at, out pier);
                if (!found) return;
                into.Add(pier);
                x = pier.Along;
            }
        }
    }
}
