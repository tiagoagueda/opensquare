using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// What a proposal is about, for the wait after a refusal (issue #1789): the same matter waits, another one, or
    /// the opposite one, does not. Requests whose kind, title, place and effect do not say it name it here, next to
    /// their kind. Saved with the proposal; never shown. A request with none is told by those four
    /// (<see cref="PoliticsWorld.RetryDay(ProposalRequest)"/>).
    /// </summary>
    public struct ProposalMatter
    {
        /// <summary>The name of what it is about, the same whatever the exact figure; null when the request does not say.</summary>
        public string Id;

        /// <summary>What is weighed besides the name: a line's stops (x, z...) or what a budget moves in each department; null for none.</summary>
        public int[] Figures;

        const string LineId = "line", BudgetId = "budget";

        /// <summary>How near a stop has to be to one of the line turned down to count as the same, metres.</summary>
        public const int SameStopM = 200;

        /// <summary>Raising a figure or cutting it: opposite matters.</summary>
        public static ProposalMatter Change(string what, long now, long next) =>
            new ProposalMatter { Id = what + (next > now ? ":up" : next < now ? ":down" : string.Empty) };

        /// <summary>What is done (<paramref name="what"/>) to the one building at <paramref name="at"/>.</summary>
        public static ProposalMatter Building(string what, MapPoint at) => new ProposalMatter { Id = FormattableString.Invariant($"{what}@{at.X},{at.Z}") };

        /// <summary>A transit line by its stops; with none known, by the depot and title as any request.</summary>
        public static ProposalMatter Line(IReadOnlyList<MapPoint> stops) =>
            stops == null || stops.Count == 0 ? default : new ProposalMatter { Id = LineId, Figures = stops.SelectMany(s => new[] { s.X, s.Z }).ToArray() };

        /// <summary>A budget by what it moves in each department.</summary>
        public static ProposalMatter Budget(IReadOnlyList<int> nowShares, IReadOnlyList<int> shares) =>
            new ProposalMatter { Id = BudgetId, Figures = shares.Select((s, d) => s - (nowShares != null && d < nowShares.Count ? nowShares[d] : 0)).ToArray() };

        /// <summary>A person for an office, with what is delegated to them.</summary>
        public static ProposalMatter Office(string office, int territory, int person, IEnumerable<string> delegated = null) =>
            new ProposalMatter { Id = OfficePrefix(office, territory, person) + string.Join(",", (delegated ?? Array.Empty<string>()).OrderBy(x => x, StringComparer.Ordinal)) };

        /// <summary>How the matter of any proposal about a person in an office begins, whatever is delegated to them.</summary>
        internal static string OfficePrefix(string office, int territory, int person) => FormattableString.Invariant($"office:{office}@{territory}:{person}:");

        /// <summary>
        /// This matter is the one that was turned down, for two proposals of one kind: the same name and, for a line or
        /// a budget, at least three quarters of what was turned down still in it.
        /// </summary>
        public bool SameAs(in ProposalMatter refused)
        {
            if (Id != refused.Id) return false;
            int[] now = Figures ?? Array.Empty<int>(), old = refused.Figures ?? Array.Empty<int>();
            if (Id == LineId) return StopsKept(now, old) * 4 >= old.Length / 2 * 3;
            return Id != BudgetId || MovesKept(now, old, out long all) * 4 >= all * 3;
        }

        static int StopsKept(int[] now, int[] old)
        {
            int kept = 0;
            for (int k = 0; k + 1 < old.Length; k += 2)
            {
                var stop = new MapPoint(old[k], old[k + 1]);
                for (int n = 0; n + 1 < now.Length; n += 2)
                {
                    if (stop.DistanceTo(new MapPoint(now[n], now[n + 1])) > SameStopM) continue;
                    kept++;
                    break;
                }
            }

            return kept;
        }

        static long MovesKept(int[] now, int[] old, out long all)
        {
            long kept = 0;
            all = 0;
            for (int d = 0; d < old.Length; d++)
            {
                all += Math.Abs((long)old[d]);
                if (d < now.Length && Math.Sign(now[d]) == Math.Sign(old[d])) kept += Math.Min(Math.Abs((long)now[d]), Math.Abs((long)old[d]));
            }

            return kept;
        }
    }
}
