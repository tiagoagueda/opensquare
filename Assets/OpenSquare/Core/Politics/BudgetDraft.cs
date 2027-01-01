using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// The budget shares being edited, before they are proposed (issue #1791):
    /// they start from what is already asked, else from what is in force, so a
    /// second change adds to the first instead of undoing it. Basis points in
    /// <see cref="Departments.All"/> order.
    /// </summary>
    public static class BudgetDraft
    {
        /// <summary>The shares to edit from: the open proposal's (null: none), else the ones in force; null when neither says any.</summary>
        public static int[] Start(IReadOnlyList<int> inForce, Proposal pending) =>
            (pending != null ? Departments.Parse(pending.Effect.Target) : null) ?? inForce?.ToArray();

        /// <summary>Whether a first share-out is still to be asked for: none is in force and none is proposed.</summary>
        public static bool NothingAsked(IReadOnlyList<int> inForce, Proposal pending) => inForce == null && pending == null;

        /// <summary>The shares with one changed by <paramref name="deltaBp"/>, kept within 0 and what the others leave.</summary>
        public static int[] Shifted(IReadOnlyList<int> shares, int index, int deltaBp)
        {
            int[] next = shares.ToArray();
            int others = next.Sum() - next[index];
            next[index] = Math.Max(0, Math.Min(10_000 - others, next[index] + deltaBp));
            return next;
        }

        public static bool Same(IReadOnlyList<int> a, IReadOnlyList<int> b) => a == b || (a != null && b != null && a.SequenceEqual(b));
    }
}
