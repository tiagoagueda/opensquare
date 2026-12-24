using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Politics.Policies
{
    /// <summary>
    /// What a low-traffic neighbourhood's filters do to the ways through and into it (issue
    /// #735), before anything is built: worked out from the streets alone, so a tool can show
    /// it while the area is drawn. Plain data in, plain data out: the same streets always give
    /// the same effect.
    /// <para>
    /// The ways in are the nodes where an inner street meets another road, as in
    /// <see cref="LowTrafficPlan"/>. A through route is a pair of ways in that a car can drive
    /// between on inner streets alone. The detour is what residents pay: from each way in to the
    /// middle of each inner street, by any road and the right way along one-way ones, how much
    /// further it is once the filters stand.
    /// </para>
    /// </summary>
    public struct LowTrafficEffect
    {
        /// <summary>Inner streets, and their length together, metres.</summary>
        public int Streets;
        public float Metres;

        /// <summary>The ways in.</summary>
        public int Entries;

        /// <summary>Pairs of ways in joined by inner streets before the filters, and still joined after.</summary>
        public int ThroughBefore;
        public int ThroughAfter;

        /// <summary>How much further residents drive to their street, metres: on average over the ways in, and at most.</summary>
        public float MeanDetour;
        public float LongestDetour;

        /// <summary>Inner streets on a through route the filters leave open that are one-way, so no filter can stand on them.</summary>
        public int OneWayLeft;

        /// <summary>Inner streets a car could reach before and cannot after; the plan makes none, filters already there may. By the ways in measured (<see cref="MostMeasured"/>).</summary>
        public int CutOff;

        /// <summary>No route further than this from a way in is looked for, metres: a detour is not worth more, and the rest of the city is left alone.</summary>
        public const float SearchMetres = 6000f;

        /// <summary>The most ways in the detours are measured from, evenly picked among them: a neighbourhood has fewer, and a whole town drawn round would take minutes.</summary>
        public const int MostMeasured = 32;

        /// <summary>
        /// The effect of <paramref name="added"/> filters on <paramref name="streets"/> (the inner
        /// ones and the roads round them) where <paramref name="standing"/> ones stand already.
        /// </summary>
        public static LowTrafficEffect Of(IReadOnlyList<LowTrafficPlan.Street> streets, IReadOnlyCollection<PolicyFilter> added,
            IReadOnlyCollection<PolicyFilter> standing = null)
        {
            var sorted = new List<LowTrafficPlan.Street>(streets);
            sorted.Sort((a, b) => a.Key.CompareTo(b.Key));
            var before = new HashSet<PolicyFilter>(standing ?? Array.Empty<PolicyFilter>());
            var after = new HashSet<PolicyFilter>(before);
            after.UnionWith(added);

            var effect = new LowTrafficEffect();
            var innerNodes = new HashSet<int>();
            foreach (LowTrafficPlan.Street s in sorted)
            {
                if (!s.Inner) continue;
                effect.Streets++;
                effect.Metres += s.Length;
                innerNodes.Add(s.Start);
                innerNodes.Add(s.End);
            }

            var entries = new SortedSet<int>();
            var at = new Dictionary<int, List<int>>();
            for (int i = 0; i < sorted.Count; i++)
            {
                LowTrafficPlan.Street s = sorted[i];
                Add(at, s.Start, i);
                if (s.End != s.Start) Add(at, s.End, i);
                if (s.Inner) continue;
                if (innerNodes.Contains(s.Start)) entries.Add(s.Start);
                if (innerNodes.Contains(s.End)) entries.Add(s.End);
            }

            effect.Entries = entries.Count;
            effect.ThroughBefore = Joined(sorted, entries, before, out _);
            effect.ThroughAfter = Joined(sorted, entries, after, out Dictionary<int, int> groups);

            // One-way streets on what is left of the through routes: those in a group two ways in share.
            var waysIn = new Dictionary<int, int>();
            foreach (int e in entries)
            {
                waysIn.TryGetValue(groups[e], out int n);
                waysIn[groups[e]] = n + 1;
            }

            foreach (LowTrafficPlan.Street s in sorted)
            {
                if (s.Inner && !s.Filterable && s.Start != s.End && waysIn.TryGetValue(groups[s.Start], out int n) && n > 1) effect.OneWayLeft++;
            }

            // Detours: from each way in to each inner street, before and after.
            double detours = 0.0;
            int counted = 0;
            var reachedBefore = new HashSet<int>();
            var reachedAfter = new HashSet<int>();
            int step = (entries.Count + MostMeasured - 1) / MostMeasured, nth = 0;
            foreach (int entry in entries)
            {
                if (nth++ % step != 0) continue;
                Dictionary<int, float> was = Distances(sorted, at, before, entry, innerNodes);
                Dictionary<int, float> now = Distances(sorted, at, after, entry, innerNodes);
                for (int i = 0; i < sorted.Count; i++)
                {
                    LowTrafficPlan.Street s = sorted[i];
                    if (!s.Inner) continue;
                    float a = ToStreet(s, was, before), b = ToStreet(s, now, after);
                    if (!float.IsPositiveInfinity(a)) reachedBefore.Add(i);
                    if (!float.IsPositiveInfinity(b)) reachedAfter.Add(i);
                    if (float.IsPositiveInfinity(a) || float.IsPositiveInfinity(b)) continue;
                    float detour = Math.Max(0f, b - a);
                    detours += detour;
                    counted++;
                    effect.LongestDetour = Math.Max(effect.LongestDetour, detour);
                }
            }

            effect.MeanDetour = counted > 0 ? (float)(detours / counted) : 0f;
            foreach (int i in reachedBefore)
            {
                if (!reachedAfter.Contains(i)) effect.CutOff++;
            }

            return effect;
        }

        /// <summary>Whether a street can be driven from end to end past the filters.</summary>
        static bool Passes(in LowTrafficPlan.Street s, HashSet<PolicyFilter> filters) =>
            !filters.Contains(new PolicyFilter(s.Key, true)) && !filters.Contains(new PolicyFilter(s.Key, false));

        /// <summary>How many pairs of ways in inner streets join, and each inner node's group.</summary>
        static int Joined(List<LowTrafficPlan.Street> streets, SortedSet<int> entries, HashSet<PolicyFilter> filters, out Dictionary<int, int> groups)
        {
            var parent = new Dictionary<int, int>();
            int Find(int n)
            {
                if (!parent.TryGetValue(n, out int p)) return parent[n] = n;
                while (p != parent[p]) p = parent[p] = parent[parent[p]];
                return parent[n] = p;
            }

            foreach (LowTrafficPlan.Street s in streets)
            {
                if (!s.Inner) continue;
                int a = Find(s.Start), b = Find(s.End);
                if (Passes(s, filters)) parent[Math.Max(a, b)] = Math.Min(a, b);
            }

            groups = new Dictionary<int, int>();
            foreach (int n in new List<int>(parent.Keys)) groups[n] = Find(n);
            var size = new SortedDictionary<int, int>();
            foreach (int e in entries)
            {
                size.TryGetValue(groups[e], out int n);
                size[groups[e]] = n + 1;
            }

            int pairs = 0;
            foreach (int n in size.Values) pairs += n * (n - 1) / 2;
            return pairs;
        }

        /// <summary>Metres from a node to the middle of a street, by whichever end is open and lets traffic in.</summary>
        static float ToStreet(in LowTrafficPlan.Street s, Dictionary<int, float> to, HashSet<PolicyFilter> filters)
        {
            float best = float.PositiveInfinity;
            if (s.OneWay >= 0 && !filters.Contains(new PolicyFilter(s.Key, true)) && to.TryGetValue(s.Start, out float a)) best = Math.Min(best, a);
            if (s.OneWay <= 0 && !filters.Contains(new PolicyFilter(s.Key, false)) && to.TryGetValue(s.End, out float b)) best = Math.Min(best, b);
            return best + s.Length * 0.5f;
        }

        /// <summary>The shortest drive from a node to every node within reach, stopping once the wanted ones are all settled.</summary>
        static Dictionary<int, float> Distances(List<LowTrafficPlan.Street> streets, Dictionary<int, List<int>> at, HashSet<PolicyFilter> filters,
            int from, HashSet<int> wanted)
        {
            var settled = new Dictionary<int, float>();
            var best = new Dictionary<int, float> { [from] = 0f };
            var open = new SortedSet<(float metres, int node)> { (0f, from) };
            int left = wanted.Count;
            while (open.Count > 0 && left > 0)
            {
                (float metres, int node) = open.Min;
                open.Remove((metres, node));
                if (metres > SearchMetres) break;
                settled[node] = metres;
                if (wanted.Contains(node)) left--;
                if (!at.TryGetValue(node, out List<int> here)) continue;
                foreach (int i in here)
                {
                    LowTrafficPlan.Street s = streets[i];
                    bool fromStart = s.Start == node;
                    if (s.Start == s.End || (fromStart ? s.OneWay < 0 : s.OneWay > 0) || !Passes(s, filters)) continue;
                    int next = fromStart ? s.End : s.Start;
                    float m = metres + s.Length;
                    if (settled.ContainsKey(next) || best.TryGetValue(next, out float known) && known <= m) continue;
                    if (best.TryGetValue(next, out float old)) open.Remove((old, next));
                    best[next] = m;
                    open.Add((m, next));
                }
            }

            return settled;
        }

        static void Add(Dictionary<int, List<int>> at, int node, int street)
        {
            if (!at.TryGetValue(node, out List<int> list)) at[node] = list = new List<int>();
            list.Add(street);
        }
    }
}
