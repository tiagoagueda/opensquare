using System;
using System.Collections.Generic;
using OpenSquare.Core.Underground;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>What stands under a deck where lines are to hang, as it is drawn.</summary>
    public enum BridgeLineBed : byte
    {
        /// <summary>Nothing hangs there: fill, a span that opens, a tube.</summary>
        None,

        /// <summary>Beams under a slab, or one narrow slab: lines between the beams and outside them.</summary>
        Beams,

        /// <summary>A box or girders over a share of the deck's width: lines under the wings.</summary>
        Box,

        /// <summary>The road on top of trusses: lines outside them, under the floor beams.</summary>
        DeckTruss,

        /// <summary>A maglev's beams on their own piers: lines on brackets at the beams' feet.</summary>
        Guideway,
    }

    /// <summary>A cross-section of a deck to hang lines in, metres: x to the right of its middle, y over the road's surface.</summary>
    public struct BridgeLineDeck
    {
        public BridgeLineBed Bed;

        /// <summary>Half the deck's width.</summary>
        public float Half;

        /// <summary>How far down its slab goes, and the underside the span is checked with: nothing hangs lower.</summary>
        public float Slab, Depth;

        /// <summary>For a box: the share of the width it takes.</summary>
        public float Share;

        /// <summary>For trusses: half the thickness of a chord.</summary>
        public float Chord;

        /// <summary>For a guideway: the middles of its beams from left to right, and half the width of each.</summary>
        public IReadOnlyList<float> Beams;
        public float BeamHalf;

        /// <summary>Whether lines may hang beside the deck's edge too: nothing else stands there.</summary>
        public bool Left, Right;
    }

    /// <summary>One pipe or cable under a deck: its middle and how thick it is, metres.</summary>
    public readonly struct BridgeLinePlace
    {
        public readonly BoreLine Line;
        public readonly float X, Y, Size;

        public BridgeLinePlace(BoreLine line, float x, float y, float size)
        {
            Line = line;
            X = x;
            Y = y;
            Size = size;
        }
    }

    /// <summary>
    /// Where the lines of a bridge hang (#1765), for how they are drawn: under the slab, in the free bays between and
    /// beside what carries the deck, pipes first, and what finds no bay beside the deck's edge. Never under the depth the
    /// span is checked with, so the clear height below stays; a line with no place at all is not drawn. The beams and
    /// shares are those of the drawn decks. The sizes are a tunnel's (<see cref="TunnelInsides.DrawnSize"/>).
    /// </summary>
    public static class BridgeLineLayout
    {
        /// <summary>Metres between lines, and between a line and what is beside it.</summary>
        public const float Gap = 0.07f;

        /// <summary>How far beside a deck's edge lines may reach, metres.</summary>
        public const float EdgeReach = 0.6f;

        /// <summary>The same at a maglev's beams, and how far over their undersides, below what of the train goes round them, metres.</summary>
        const float GuidewayReach = 0.9f, GuidewayRise = 0.75f;

        /// <summary>How many beams stand under a slab, side by side over <paramref name="reach"/> metres each way of its middle.</summary>
        public static int BeamCount(float reach, float beamHalf, float spacing) => Math.Max(2, (int)Math.Round(2f * (reach - beamHalf) / spacing) + 1);

        struct Bay
        {
            public float From, To, Low, High;
        }

        /// <summary>
        /// The places of the lines in a cross-section. <paramref name="beamHalf"/> and <paramref name="beamSpacing"/> are
        /// those the deck's beams are drawn with, <paramref name="reach"/> the share of the deck they stand under and
        /// <paramref name="shortSpan"/> true where a short span has one slab over that share instead.
        /// </summary>
        public static List<BridgeLinePlace> Places(BoreLineSet lines, in BridgeLineDeck deck, float beamHalf, float beamSpacing, float reach, bool shortSpan)
        {
            var places = new List<BridgeLinePlace>();
            if (lines == BoreLineSet.None || deck.Bed == BridgeLineBed.None) return places;
            var bays = new List<Bay>();
            float low = -deck.Depth + Gap, high = -deck.Slab - Gap, wing = deck.Half - 0.12f;
            switch (deck.Bed)
            {
                case BridgeLineBed.Beams:
                {
                    float under = reach * deck.Half;
                    if (!shortSpan)
                    {
                        int beams = BeamCount(under, beamHalf, beamSpacing);
                        float step = 2f * (under - beamHalf) / (beams - 1);
                        // The outer bays first: that is where they can be reached.
                        for (int k = 0; k < beams - 1; k++)
                        {
                            int n = k % 2 == 0 ? k / 2 : beams - 2 - k / 2;
                            float at = -(under - beamHalf) + n * step;
                            Add(at + beamHalf, at + step - beamHalf, low, high);
                        }
                    }

                    Add(under, wing, low, high);
                    Add(-wing, -under, low, high);
                    break;
                }

                case BridgeLineBed.Box:
                    Add(deck.Share * deck.Half, wing, low, high);
                    Add(-wing, -deck.Share * deck.Half, low, high);
                    break;
                case BridgeLineBed.DeckTruss:
                    Add(deck.Share * deck.Half + deck.Chord, wing, low, high);
                    Add(-wing, -deck.Share * deck.Half - deck.Chord, low, high);
                    break;
                case BridgeLineBed.Guideway:
                    for (int n = 0; deck.Beams != null && n < deck.Beams.Count; n++)
                    {
                        // On brackets at the beam's foot, on both sides, up to halfway to the next beam.
                        float middle = deck.Beams[n], right = middle + deck.BeamHalf, left = middle - deck.BeamHalf;
                        float next = n + 1 < deck.Beams.Count ? (middle + deck.Beams[n + 1]) * 0.5f : float.MaxValue;
                        float before = n > 0 ? (middle + deck.Beams[n - 1]) * 0.5f : float.MinValue;
                        Add(right, Math.Min(right + GuidewayReach, next), low, -deck.Depth + GuidewayRise);
                        Add(Math.Max(left - GuidewayReach, before), left, low, -deck.Depth + GuidewayRise);
                    }

                    break;
            }

            if (deck.Bed != BridgeLineBed.Guideway)
            {
                if (deck.Right) Add(deck.Half, deck.Half + EdgeReach, low, -0.1f);
                if (deck.Left) Add(-deck.Half - EdgeReach, -deck.Half, low, -0.1f);
            }

            // Each run hangs from the top of the first bay it fits in, beside the last one there or in a row under it.
            var x = new float[bays.Count];
            var top = new float[bays.Count];
            var row = new float[bays.Count];
            for (int i = 0; i < bays.Count; i++) (x[i], top[i]) = (bays[i].From, bays[i].High);
            foreach (BoreLine line in BoreLines.In(lines))
            {
                float size = TunnelInsides.DrawnSize(line);
                for (int run = 0; run < TunnelInsides.Runs(line); run++)
                {
                    for (int i = 0; i < bays.Count; i++)
                    {
                        Bay bay = bays[i];
                        if (size > bay.To - bay.From) continue;
                        bool next = x[i] + size > bay.To; // this row is full
                        float hang = next ? top[i] - row[i] - Gap : top[i];
                        if (hang - size < bay.Low) continue;
                        if (next) (x[i], top[i], row[i]) = (bay.From, hang, 0f);
                        places.Add(new BridgeLinePlace(line, x[i] + size * 0.5f, hang - size * 0.5f, size));
                        x[i] += size + Gap;
                        row[i] = Math.Max(row[i], size);
                        break;
                    }
                }
            }

            return places;

            void Add(float from, float to, float bottom, float upper)
            {
                if (to - from > 2f * Gap && upper > bottom) bays.Add(new Bay { From = from + Gap, To = to - Gap, Low = bottom, High = upper });
            }
        }
    }
}
