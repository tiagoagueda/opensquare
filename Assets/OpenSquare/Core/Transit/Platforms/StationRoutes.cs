using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The ways from a station's platforms to the street through its parts (#1390, #1362 decisions; B3, B11), Unity-free:
    /// a small graph of platforms and parts joined as the parts link them. It answers what the station-open rule and the
    /// removal guard need; the walk graph (P5) builds times and capacities on the same links.
    /// <list type="bullet">
    /// <item>An underground station opens only when every underground platform has a way to the street, and two separate
    /// ones (B3: escape). Separate ways share no stair, escalator, ramp, crossing or street entrance; they may share a
    /// hall (a concourse, the main building). A lift is a way to the street (the step-free one) but not a way out in a
    /// fire.</item>
    /// <item>A removal that cuts the last way from a platform that had one is refused (B11). Platforms on the ground are
    /// reached from the ground; the rule covers raised and sunk platforms.</item>
    /// </list>
    /// </summary>
    public sealed class StationRoutes
    {
        readonly List<StationPartKind> m_Kinds = new List<StationPartKind>();
        readonly List<StationLevel> m_Levels = new List<StationLevel>();
        readonly List<bool> m_IsPlatform = new List<bool>();
        readonly List<List<int>> m_Links = new List<List<int>>();
        readonly List<bool> m_Removed = new List<bool>();
        readonly List<bool> m_AtStreet = new List<bool>();

        public int Count => m_Kinds.Count;

        /// <summary>A platform at <paramref name="level"/>; returns its node.</summary>
        public int AddPlatform(StationLevel level)
        {
            m_Kinds.Add(StationPartKind.None);
            m_Levels.Add(level);
            m_IsPlatform.Add(true);
            m_Links.Add(new List<int>());
            m_Removed.Add(false);
            m_AtStreet.Add(false);
            return m_Kinds.Count - 1;
        }

        /// <summary>A part, at its <paramref name="level"/> (0: the street's); returns its node.</summary>
        public int AddPart(StationPartKind kind, int level = 0)
        {
            m_Kinds.Add(kind);
            m_Levels.Add(StationLevel.Surface);
            m_IsPlatform.Add(false);
            m_Links.Add(new List<int>());
            m_Removed.Add(false);
            m_AtStreet.Add(StationPartChecks.ReachesStreet(kind, level));
            return m_Kinds.Count - 1;
        }

        /// <summary>People walk between two nodes (both ways).</summary>
        public void Link(int a, int b)
        {
            if (a == b || a < 0 || b < 0 || a >= Count || b >= Count) return;
            if (!m_Links[a].Contains(b)) m_Links[a].Add(b);
            if (!m_Links[b].Contains(a)) m_Links[b].Add(a);
        }

        public bool IsPlatform(int node) => m_IsPlatform[node];
        public StationLevel LevelOf(int node) => m_Levels[node];
        public StationPartKind KindOf(int node) => m_Kinds[node];

        /// <summary>The platforms, in the order added.</summary>
        public IEnumerable<int> Platforms()
        {
            for (int i = 0; i < Count; i++)
            {
                if (m_IsPlatform[i] && !m_Removed[i]) yield return i;
            }
        }

        /// <summary>
        /// How many separate ways lead from a platform to the street, at most <paramref name="cap"/>: ways that share no
        /// stair, escalator, lift, ramp, crossing or entrance (halls and platforms may be shared). With
        /// <paramref name="escape"/> lifts do not count (B3); with <paramref name="stepFree"/> only step-free parts do.
        /// </summary>
        public int WaysOut(int platform, bool escape = false, bool stepFree = false, int cap = 2)
        {
            if (platform < 0 || platform >= Count || m_Removed[platform]) return 0;
            // Node-split max flow: node i is in-node 2i and out-node 2i+1; the street is the sink.
            int n = Count, sink = 2 * n;
            var cap2 = new Dictionary<(int, int), int>();
            var adj = new List<int>[2 * n + 1];
            for (int i = 0; i < adj.Length; i++) adj[i] = new List<int>();

            void Edge(int a, int b, int c)
            {
                if (c <= 0) return;
                if (!cap2.ContainsKey((a, b)))
                {
                    adj[a].Add(b);
                    adj[b].Add(a);
                    cap2[(a, b)] = 0;
                    if (!cap2.ContainsKey((b, a))) cap2[(b, a)] = 0;
                }

                cap2[(a, b)] += c;
            }

            const int Many = 1 << 20;
            for (int i = 0; i < n; i++)
            {
                if (m_Removed[i]) continue;
                StationPartKind k = m_Kinds[i];
                bool passable = m_IsPlatform[i] || ((!escape || StationPartChecks.IsEscapeWay(k)) && (!stepFree || StationPartChecks.IsStepFree(k)));
                if (!passable) continue;
                bool shared = m_IsPlatform[i] || StationPartChecks.IsHall(k) || k == StationPartKind.UnitFacade || (k == StationPartKind.None); // a preset's building is a hall too (#1708)
                Edge(2 * i, 2 * i + 1, shared ? Many : 1);
                foreach (int j in m_Links[i])
                {
                    if (!m_Removed[j]) Edge(2 * i + 1, 2 * j, Many);
                }

                if (!m_IsPlatform[i] && m_AtStreet[i]) Edge(2 * i + 1, sink, Many);
            }

            int source = 2 * platform + 1, flow = 0;
            while (flow < cap)
            {
                var from = new int[2 * n + 1];
                for (int i = 0; i < from.Length; i++) from[i] = -1;
                from[source] = source;
                var queue = new Queue<int>();
                queue.Enqueue(source);
                while (queue.Count > 0 && from[sink] < 0)
                {
                    int u = queue.Dequeue();
                    foreach (int v in adj[u])
                    {
                        if (from[v] >= 0 || cap2[(u, v)] <= 0) continue;
                        from[v] = u;
                        queue.Enqueue(v);
                    }
                }

                if (from[sink] < 0) break;
                for (int v = sink; v != source; v = from[v])
                {
                    int u = from[v];
                    cap2[(u, v)] -= 1;
                    cap2[(v, u)] += 1;
                }

                flow++;
            }

            return flow;
        }

        /// <summary>Whether a platform has any way to the street (with <paramref name="stepFree"/>, a step-free one: lifts, ramps).</summary>
        public bool HasWayOut(int platform, bool stepFree = false) => WaysOut(platform, escape: false, stepFree, cap: 1) > 0;

        /// <summary>
        /// Whether the station may open (#1362, B3): every underground platform has a way to the street and two separate
        /// ways out. Refused with the reason, else Ok.
        /// </summary>
        public Judgement Opening()
        {
            Judgement worst = Judgement.Ok;
            foreach (int p in Platforms())
            {
                if (m_Levels[p] != StationLevel.Underground) continue;
                if (!HasWayOut(p)) return new Judgement(LimitVerdict.Refuse, NoWayOut, 0f, 1f);
                int escape = WaysOut(p, escape: true);
                if (escape < 2) worst = Judgement.Worst(worst, new Judgement(LimitVerdict.Refuse, OneWayOut, escape, 2f));
            }

            return worst;
        }

        /// <summary>Which check <see cref="Opening"/> refused on: <see cref="PartCheck.Route"/> or <see cref="PartCheck.Escape"/>.</summary>
        public static PartCheck CheckOf(in Judgement opening) => opening.Reason == NoWayOut ? PartCheck.Route : PartCheck.Escape;

        /// <summary>
        /// Whether removing <paramref name="node"/> would cut the last way out of a raised or sunk platform that has one now
        /// (B11): refused with the reason, else Ok. A platform being removed with it is <paramref name="alsoGoing"/>.
        /// </summary>
        public Judgement Removal(int node, IReadOnlyCollection<int> alsoGoing = null)
        {
            var before = new Dictionary<int, bool>();
            foreach (int p in Platforms())
            {
                if (m_Levels[p] != StationLevel.Surface) before[p] = HasWayOut(p);
            }

            m_Removed[node] = true;
            if (alsoGoing != null) foreach (int g in alsoGoing) m_Removed[g] = true;
            try
            {
                foreach (KeyValuePair<int, bool> b in before)
                {
                    if (!b.Value || m_Removed[b.Key]) continue;
                    if (!HasWayOut(b.Key)) return new Judgement(LimitVerdict.Refuse, CutsLastWay, 0f, 1f);
                }

                return Judgement.Ok;
            }
            finally
            {
                m_Removed[node] = false;
                if (alsoGoing != null) foreach (int g in alsoGoing) m_Removed[g] = false;
            }
        }

        public static readonly string NoWayOut = Translations.Mark("An underground platform has no way to the street: build stairs, escalators or a lift to an entrance.");
        public static readonly string OneWayOut = Translations.Mark("An underground platform needs two separate ways out to the street.");
        public static readonly string CutsLastWay = Translations.Mark("That is the last way to a platform: build another first.");
    }
}
