using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Net;

namespace OpenSquare.Core.Multiplayer
{
    /// <summary>A desync worked out: who differs at which turn, and in which sections.</summary>
    public sealed class DesyncFinding
    {
        public DesyncVerdict Verdict;
        public long Turn => Verdict.Turn;
        public int Coordinator;
        public int LocalPlayer;

        /// <summary>Diverged players not reported before (the ones this finding is about), ascending.</summary>
        public readonly List<int> NewlyDiverged = new List<int>();

        /// <summary>Every machine's section hashes heard for the turn, by player.</summary>
        public readonly SortedDictionary<int, IReadOnlyList<NetSectionHash>> Sections = new SortedDictionary<int, IReadOnlyList<NetSectionHash>>();

        /// <summary>The reference player whose sections the others were compared with; -1000 when none came.</summary>
        public int SectionReference = NoSections;

        /// <summary>For each newly diverged player, the sections that differ from the reference; missing when their sections never came.</summary>
        public readonly SortedDictionary<int, List<string>> DifferingByPlayer = new SortedDictionary<int, List<string>>();

        /// <summary>Players among the newly diverged who went out of sync too often (<see cref="DesyncStrikes"/>), ascending.</summary>
        public readonly List<int> Broken = new List<int>();

        /// <summary>How many times each newly diverged player went out of sync within the strike window.</summary>
        public readonly SortedDictionary<int, int> StrikeCounts = new SortedDictionary<int, int>();

        public const int NoSections = -1000;

        /// <summary>
        /// Sections that differ but are not named (#1069 F41, #1078): ids this
        /// machine does not hash itself, or not made like the game's own ids.
        /// Only their number is told.
        /// </summary>
        public int UnnamedDiffering;

        public bool LocalDiverged => NewlyDiverged.Contains(LocalPlayer);

        /// <summary>Every section that differs for anyone, in id order.</summary>
        public List<string> AllDiffering()
        {
            var all = new SortedSet<string>(StringComparer.Ordinal);
            foreach (List<string> l in DifferingByPlayer.Values)
            {
                all.UnionWith(l);
            }

            return all.ToList();
        }

        /// <summary>
        /// The differing sections to show: at most <see cref="DesyncSections.MaxNamed"/>
        /// ids, in id order; <paramref name="more"/> is how many more differ
        /// (the rest of the named ones and the unnamed).
        /// </summary>
        public List<string> ShownDiffering(out int more)
        {
            List<string> all = AllDiffering();
            List<string> shown = all.Take(DesyncSections.MaxNamed).ToList();
            more = all.Count - shown.Count + UnnamedDiffering;
            return shown;
        }
    }

    /// <summary>
    /// Which section ids a desync notice, report or log may name (#1069 F41,
    /// #1078). The ids come from other machines, so only those this machine
    /// hashes itself, and made like the game's own ids (letters, digits and
    /// <c>. _ - : /</c>, at most <see cref="MaxIdChars"/>), are named; and
    /// at most <see cref="MaxNamed"/> of them.
    /// </summary>
    public static class DesyncSections
    {
        /// <summary>Ids named in a notice, the report's header or the log, at most.</summary>
        public const int MaxNamed = 12;

        /// <summary>The longest id named (the wire allows <see cref="SectionHashesMessage.MaxIdBytes"/> bytes).</summary>
        public const int MaxIdChars = 64;

        /// <summary>Made like the game's own section ids: no spaces, no line breaks, nothing but ASCII letters, digits and <c>. _ - : /</c>.</summary>
        public static bool IsWellFormed(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > MaxIdChars)
            {
                return false;
            }

            foreach (char c in id)
            {
                bool ok = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-' || c == ':' || c == '/';
                if (!ok)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// Collects everyone's hashes per hash turn and works desyncs out (#372),
    /// with no Unity in it, so it is tested in .NET. Feed it this machine's
    /// hashes (<see cref="OwnHash"/>), the others' (<see cref="PeerHash"/>,
    /// <see cref="PeerSections"/>), and call <see cref="Update"/> after each.
    ///
    /// <para>A turn is judged once everyone playing has reported it, or
    /// <see cref="DecideAfterMs"/> after this machine's own hash for it (never
    /// sooner because a peer sent one early, #1056). Only the hashes of
    /// players who play now count (<see cref="Members"/>). A star game waits
    /// for the server's hash, however long. A mesh decides before everyone
    /// reported only when a strict majority of the members agree; once all
    /// reported, the largest group wins as <see cref="DesyncJudge"/> says.
    /// When it is out of
    /// sync, this machine shares its section hashes for the turn
    /// (<see cref="ShareSections"/>, once) and waits for the diverged players'
    /// and a reference player's, up to <see cref="SectionsWaitMs"/>; then
    /// <see cref="Found"/>. A player is reported once until a later turn finds
    /// them back in sync (after their reload). Bounded:
    /// <see cref="KeptTurns"/> turns, those nearest this machine's own
    /// latest hash turn (the newest before it has one), and
    /// <see cref="NetLimits.MaxPlayers"/> + 2 hashes a turn.</para>
    /// </summary>
    public sealed class DesyncTracker
    {
        public const int KeptTurns = 64;

        sealed class TurnState
        {
            public readonly long Turn;
            public readonly Dictionary<int, ulong> Hashes = new Dictionary<int, ulong>();
            public readonly Dictionary<int, IReadOnlyList<NetSectionHash>> Sections = new Dictionary<int, IReadOnlyList<NetSectionHash>>();
            public long FirstMs;

            /// <summary>When this machine's own hash for the turn came: the decide timer starts here (#1056).</summary>
            public long OwnMs;
            public bool HaveOwn;
            public bool Dirty = true;
            public bool Shared;
            public DesyncVerdict Waiting;
            public long WaitingSinceMs;
            public List<int> WaitingNew;

            public TurnState(long turn) => Turn = turn;
        }

        readonly SortedDictionary<long, TurnState> m_Turns = new SortedDictionary<long, TurnState>();
        readonly HashSet<int> m_Reported = new HashSet<int>();
        readonly Func<long> m_Clock;
        readonly DesyncStrikes m_Strikes;
        long m_OwnLatest;
        bool m_HaveOwn;

        public DesyncTracker(Func<long> clock, DesyncStrikes strikes = null)
        {
            m_Clock = clock ?? throw new ArgumentNullException(nameof(clock));
            m_Strikes = strikes ?? new DesyncStrikes();
        }

        public int LocalPlayer = LockstepSession.NoPlayer;
        public int Coordinator = LockstepSession.NoPlayer;

        /// <summary>A star game: the server's hash is the reference.</summary>
        public bool CoordinatorDecides;

        /// <summary>Who plays now (their hashes are awaited), the local machine included. Null: decide on the timeout alone.</summary>
        public Func<IEnumerable<int>> Members;

        public long DecideAfterMs = 5000;
        public long SectionsWaitMs = 5000;

        public DesyncStrikes Strikes => m_Strikes;

        /// <summary>Players reported diverged and not yet seen back in sync.</summary>
        public IReadOnlyCollection<int> Reported => m_Reported;

        /// <summary>Send this machine's section hashes for the turn to everyone.</summary>
        public event Action<long, IReadOnlyList<NetSectionHash>> ShareSections;

        public event Action<DesyncFinding> Found;

        public void OwnHash(SectionHashSet set)
        {
            if (set == null)
            {
                return;
            }

            if (!m_HaveOwn || set.Turn > m_OwnLatest)
            {
                m_OwnLatest = set.Turn;
                m_HaveOwn = true;
            }

            TurnState t = Get(set.Turn);
            if (t == null)
            {
                return;
            }

            t.Hashes[LocalPlayer] = set.Combined;
            t.Sections[LocalPlayer] = set.Sections;
            if (!t.HaveOwn)
            {
                t.OwnMs = m_Clock();
            }

            t.HaveOwn = true;
            t.Dirty = true;
        }

        public void PeerHash(int player, long turn, ulong hash)
        {
            if (player == LocalPlayer)
            {
                return;
            }

            TurnState t = Get(turn);
            if (t == null || (t.Hashes.Count >= NetLimits.MaxPlayers + 2 && !t.Hashes.ContainsKey(player)))
            {
                return;
            }

            if (!t.Hashes.TryGetValue(player, out ulong old) || old != hash)
            {
                t.Hashes[player] = hash;
                t.Dirty = true;
            }
        }

        public void PeerSections(int player, long turn, IReadOnlyList<NetSectionHash> sections)
        {
            if (player == LocalPlayer || sections == null)
            {
                return;
            }

            TurnState t = Get(turn);
            if (t == null || (t.Sections.Count >= NetLimits.MaxPlayers + 2 && !t.Sections.ContainsKey(player)))
            {
                return;
            }

            t.Sections[player] = sections.Take(SectionHashesMessage.MaxSections).ToList();
        }

        /// <summary>Judges what can be judged; raises <see cref="ShareSections"/> and <see cref="Found"/>.</summary>
        public void Update()
        {
            long now = m_Clock();
            HashSet<int> members = Members == null ? null : new HashSet<int>(Members());
            foreach (TurnState t in m_Turns.Values.ToList())
            {
                if (t.Waiting != null)
                {
                    if (SectionsComplete(t) || now - t.WaitingSinceMs >= SectionsWaitMs)
                    {
                        Report(t, now);
                    }

                    continue;
                }

                if (!t.HaveOwn || !t.Dirty)
                {
                    continue;
                }

                // A mesh: only the players who play now have a say (#1056); this machine always. A star
                // client may not know every other client, and the server passes on only its playing
                // clients' hashes: the server's hash decides there anyway.
                Dictionary<int, ulong> hashes = t.Hashes;
                if (members != null && !CoordinatorDecides)
                {
                    members.Add(LocalPlayer);
                    hashes = t.Hashes.Where(kv => members.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
                }

                bool complete = members != null && members.All(p => hashes.ContainsKey(p));
                if (!complete && now - t.OwnMs < DecideAfterMs)
                {
                    continue;
                }

                // A star game: only the server decides; without its hash there is nothing to judge yet (#1056).
                if (CoordinatorDecides && !hashes.ContainsKey(Coordinator))
                {
                    continue;
                }

                DesyncVerdict v = DesyncJudge.Judge(t.Turn, hashes, Coordinator, CoordinatorDecides);

                // A mesh, before everyone reported: only a strict majority of the members is taken as right (#1056).
                if (!CoordinatorDecides && members != null && !complete && v.ReferencePlayers.Count * 2 <= members.Count)
                {
                    continue;
                }

                t.Dirty = false;
                foreach (int p in v.ReferencePlayers)
                {
                    m_Reported.Remove(p); // back in sync (reloaded)
                }

                if (v.InSync)
                {
                    continue;
                }

                List<int> fresh = v.Diverged.Where(p => !m_Reported.Contains(p)).ToList();
                if (fresh.Count == 0)
                {
                    continue;
                }

                t.Waiting = v;
                t.WaitingNew = fresh;
                t.WaitingSinceMs = now;
                if (!t.Shared && t.Sections.TryGetValue(LocalPlayer, out IReadOnlyList<NetSectionHash> mine))
                {
                    t.Shared = true;
                    ShareSections?.Invoke(t.Turn, mine);
                }

                if (SectionsComplete(t))
                {
                    Report(t, now);
                }
            }
        }

        bool SectionsComplete(TurnState t) =>
            t.WaitingNew.All(p => t.Sections.ContainsKey(p)) && t.Waiting.ReferencePlayers.Any(p => t.Sections.ContainsKey(p));

        void Report(TurnState t, long now)
        {
            DesyncVerdict v = t.Waiting;
            var f = new DesyncFinding { Verdict = v, Coordinator = Coordinator, LocalPlayer = LocalPlayer };
            f.NewlyDiverged.AddRange(t.WaitingNew);

            // Only ids this machine hashes itself, made like the game's own, are named (#1069 F41, #1078):
            // the others came from a peer and could say anything. Without its own sections, the well-formed.
            HashSet<string> known = t.Sections.TryGetValue(LocalPlayer, out IReadOnlyList<NetSectionHash> own)
                ? new HashSet<string>(own.Select(s => s.Id), StringComparer.Ordinal)
                : null;
            bool Nameable(string id) => DesyncSections.IsWellFormed(id) && (known == null || known.Contains(id));
            foreach (KeyValuePair<int, IReadOnlyList<NetSectionHash>> kv in t.Sections)
            {
                f.Sections[kv.Key] = kv.Value.Where(s => Nameable(s.Id)).ToList();
            }

            var unnamed = new HashSet<string>(StringComparer.Ordinal);

            // The reference machine to compare with: the coordinator, else this one, else the lowest.
            IEnumerable<int> candidates = v.ReferencePlayers.OrderBy(p => p == Coordinator ? 0 : p == LocalPlayer ? 1 : 2).ThenBy(p => p);
            foreach (int p in candidates)
            {
                if (t.Sections.ContainsKey(p))
                {
                    f.SectionReference = p;
                    break;
                }
            }

            foreach (int p in f.NewlyDiverged)
            {
                if (f.SectionReference != DesyncFinding.NoSections && t.Sections.TryGetValue(p, out IReadOnlyList<NetSectionHash> theirs))
                {
                    List<string> differing = DesyncJudge.DifferingSections(t.Sections[f.SectionReference], theirs);
                    f.DifferingByPlayer[p] = differing.Where(Nameable).ToList();
                    unnamed.UnionWith(differing.Where(id => !Nameable(id)));
                }

                m_Reported.Add(p);
                int strikes = m_Strikes.Record(p, now);
                f.StrikeCounts[p] = strikes;
                if (strikes >= m_Strikes.Limit)
                {
                    f.Broken.Add(p);
                }
            }

            f.UnnamedDiffering = unnamed.Count;
            t.Waiting = null;
            t.WaitingNew = null;
            Found?.Invoke(f);
        }

        TurnState Get(long turn)
        {
            if (m_Turns.TryGetValue(turn, out TurnState t))
            {
                return t;
            }

            if (m_Turns.Count >= KeptTurns)
            {
                if (m_HaveOwn)
                {
                    // Full: let go of the turn farthest from this machine's own
                    // (the oldest on a tie), so hashes a peer sends for far
                    // turns cannot push out the ones being judged (#497).
                    TurnState worst = null;
                    long worstDistance = -1;
                    foreach (TurnState k in m_Turns.Values)
                    {
                        long d = Distance(k.Turn, m_OwnLatest);
                        if (d > worstDistance)
                        {
                            worst = k;
                            worstDistance = d;
                        }
                    }

                    if (Distance(turn, m_OwnLatest) >= worstDistance)
                    {
                        return null;
                    }

                    m_Turns.Remove(worst.Turn);
                }
                else
                {
                    long oldest = m_Turns.Keys.First();
                    if (turn < oldest)
                    {
                        return null;
                    }

                    m_Turns.Remove(oldest);
                }
            }

            t = new TurnState(turn) { FirstMs = m_Clock() };
            m_Turns[turn] = t;
            return t;
        }

        static long Distance(long a, long b)
        {
            long d = a - b;
            return d == long.MinValue ? long.MaxValue : Math.Abs(d);
        }
    }
}
