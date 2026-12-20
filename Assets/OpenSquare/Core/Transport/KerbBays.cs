// Where a parking lane's bays go round stretches where nobody may park (#1291). OpenSquare's own (MIT). Free of Unity.

using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Transport
{
    /// <summary>A stretch of a parking lane, metres from its start.</summary>
    public readonly struct KerbStretch
    {
        public readonly float From, To;

        public KerbStretch(float from, float to)
        {
            From = from;
            To = to;
        }
    }

    /// <summary>Bays of one use next to each other along a parking lane.</summary>
    public readonly struct KerbBlock
    {
        public readonly BayUse Use;

        /// <summary>Where the first bay starts, metres from the lane's start.</summary>
        public readonly float Start;

        public readonly int Bays;

        /// <summary>Kerb each bay takes, metres.</summary>
        public readonly float BayMetres;

        public KerbBlock(BayUse use, float start, int bays, float bayMetres)
        {
            Use = use;
            Start = start;
            Bays = bays;
            BayMetres = bayMetres;
        }
    }

    /// <summary>Lays a parking lane's bays out along its kerb.</summary>
    public static class KerbBays
    {
        /// <summary>The same slack as <see cref="KerbParking.Split"/> gives: bays that just fit do.</summary>
        const float Slack = 1e-4f;

        /// <summary>
        /// The blocks of bays along a parking lane <paramref name="length"/> metres long, none on the
        /// <paramref name="closed"/> stretches (in order, null for none). The reserved uses first, each in one
        /// block on the first free stretch with room for it, or the one with the most room; then ordinary
        /// bays, a block on every stretch left. With no stretch closed, the bays of <see cref="KerbParking.Split"/>.
        /// </summary>
        public static List<KerbBlock> Plan(in KerbParking kerb, float length, IReadOnlyList<KerbStretch> closed)
        {
            var starts = new List<float>();
            var ends = new List<float>();
            float at = 0f, open = 0f;
            int stretches = closed?.Count ?? 0;
            for (int i = 0; i <= stretches; i++)
            {
                float to = i < stretches ? Math.Min(closed[i].From, length) : length;
                if (to > at)
                {
                    starts.Add(at);
                    ends.Add(to);
                    open += to - at;
                }

                if (i < stretches) at = Math.Max(at, closed[i].To);
            }

            var blocks = new List<KerbBlock>();
            int[] split = kerb.Split(open);
            foreach (BayUse use in KerbParking.Reserved)
            {
                int wanted = split[(int)use];
                if (wanted == 0) continue;
                float metres = kerb.BayLength(use);
                int best = -1, most = 0;
                for (int i = 0; i < starts.Count && most < wanted; i++)
                {
                    int fit = Math.Min(wanted, Fit(ends[i] - starts[i], metres));
                    if (fit <= most) continue;
                    most = fit;
                    best = i;
                }

                if (best < 0) continue;
                blocks.Add(new KerbBlock(use, starts[best], most, metres));
                starts[best] += most * metres;
            }

            float bay = kerb.BayLength(BayUse.General);
            for (int i = 0; i < starts.Count; i++)
            {
                int bays = Fit(ends[i] - starts[i], bay);
                if (bays > 0) blocks.Add(new KerbBlock(BayUse.General, starts[i], bays, bay));
            }

            return blocks;
        }

        /// <summary>The bays of one use that <see cref="Plan"/> lays along a parking lane: how many the street really has.</summary>
        public static int CountOf(in KerbParking kerb, float length, IReadOnlyList<KerbStretch> closed, BayUse use)
        {
            int bays = 0;
            foreach (KerbBlock block in Plan(kerb, length, closed))
            {
                if (block.Use == use) bays += block.Bays;
            }

            return bays;
        }

        static int Fit(float room, float bay) => Math.Max(0, (int)Math.Floor(room / bay + Slack));
    }
}
