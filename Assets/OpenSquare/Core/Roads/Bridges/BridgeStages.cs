using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Roads.Bridges
{
    /// <summary>
    /// What stands of a bridge that is not whole (#1765), for drawing it only: one being built, its piers rising over the
    /// first half of the works and its spans laid from both ends inwards over the rest, or one that fell, its longest span
    /// lying under it. Plain arithmetic; nothing in the simulation reads it.
    /// </summary>
    public readonly struct BridgeStages
    {
        /// <summary>Steps the piers rise in, so that the drawing changes now and then and not all the time.</summary>
        public const int PierSteps = 10;

        /// <summary>How many tenths of their height the piers stand.</summary>
        public readonly int Piers;

        /// <summary>How many spans are laid, from both ends inwards.</summary>
        public readonly int Laid;

        /// <summary>The span that fell, or -1.</summary>
        public readonly int Fallen;

        public readonly int Spans;

        BridgeStages(int spans, int piers, int laid, int fallen)
        {
            Spans = spans;
            Piers = piers;
            Laid = laid;
            Fallen = fallen;
        }

        /// <summary>A whole bridge.</summary>
        public static BridgeStages Whole(int spans) => new BridgeStages(spans, PierSteps, spans, -1);

        /// <summary>A bridge being built, <paramref name="done"/> of its works over (0 to 1).</summary>
        public static BridgeStages Building(int spans, double done)
        {
            done = Math.Max(0.0, Math.Min(1.0, done));
            return new BridgeStages(spans, (int)Math.Min(PierSteps, Math.Floor(done * 2.0 * PierSteps + 1e-9)), (int)Math.Floor(Math.Max(0.0, done * 2.0 - 1.0) * spans + 1e-9), -1);
        }

        /// <summary>A bridge whose longest span fell; the first of those as long as each other.</summary>
        public static BridgeStages FallenOf(IReadOnlyList<float> lengths)
        {
            int fallen = -1;
            for (int i = 0; i < lengths.Count; i++)
            {
                if (fallen < 0 || lengths[i] > lengths[fallen] + 0.01f) fallen = i;
            }

            return new BridgeStages(lengths.Count, PierSteps, lengths.Count, fallen);
        }

        public bool IsWhole => Piers >= PierSteps && Laid >= Spans && Fallen < 0;

        /// <summary>Whether span <paramref name="i"/> is up.</summary>
        public bool Stands(int i)
        {
            if (i == Fallen) return false;
            int fromStart = i, fromEnd = Spans - 1 - i;
            return (fromStart <= fromEnd ? fromStart * 2 : fromEnd * 2 + 1) < Laid;
        }

        /// <summary>Tells one look from another; 0 for a whole bridge.</summary>
        public int Stamp => IsWhole ? 0 : 1 + Piers + 11 * (Laid + (Spans + 1) * (Fallen + 1));
    }
}
