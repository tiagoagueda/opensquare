using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Goals
{
    /// <summary>A modifier in force: what the game needs of it, kept with the game so it holds even if its plugin is gone.</summary>
    public sealed class ActiveModifier
    {
        public string Id = string.Empty;
        public int BonusPercent;
        public string[] Locks = Array.Empty<string>();
    }

    /// <summary>A plugin's goal that is settled (issue #811).</summary>
    public readonly struct SettledGoal
    {
        public readonly bool Met;

        /// <summary>The calendar month it was settled in (<c>GameCalendar.MonthNumber</c>).</summary>
        public readonly int Month;

        public SettledGoal(bool met, int month)
        {
            Met = met;
            Month = month;
        }
    }

    /// <summary>
    /// The goals of one game (issues #654, #658 and #811, docs/design/GOALS.md):
    /// the modifiers it was started with, the challenge code that starts the
    /// same city, the date the score is taken, the scores so far, and the
    /// plugins' goals already settled. Unity-free; saved in <c>goals.run</c>.
    /// </summary>
    public sealed class GoalRun
    {
        /// <summary>Yearly scores kept.</summary>
        public const int MaxYears = 400;

        /// <summary>Plugin goals settled at most; more are not judged.</summary>
        public const int MaxSettled = 1024;

        /// <summary>The longest challenge code kept (<see cref="ChallengeCode.MaxLength"/>).</summary>
        public const int MaxCodeLength = 4096;

        readonly List<ActiveModifier> m_Modifiers = new List<ActiveModifier>();
        readonly SortedDictionary<int, int> m_Yearly = new SortedDictionary<int, int>();
        readonly SortedDictionary<string, SettledGoal> m_Settled = new SortedDictionary<string, SettledGoal>(StringComparer.Ordinal);

        /// <summary>The modifiers of the game, in the order they were offered.</summary>
        public IReadOnlyList<ActiveModifier> Modifiers => m_Modifiers;

        /// <summary>The code that starts the same city (<see cref="ChallengeCode"/>); empty for a game on a real or drawn map, or an older save.</summary>
        public string Code { get; private set; } = string.Empty;

        /// <summary>A month that is not set (0 is January 1970).</summary>
        public const int NoMonth = int.MinValue;

        /// <summary>The calendar month the game started in; <see cref="NoMonth"/> for a save from before goals.</summary>
        public int StartMonth { get; private set; } = NoMonth;

        /// <summary>The month whose first day the score is taken on; <see cref="NoMonth"/> for none.</summary>
        public int EndMonth { get; private set; } = NoMonth;

        public bool HasEnd => EndMonth != NoMonth;

        /// <summary>The score of the latest month.</summary>
        public int Score { get; private set; }

        /// <summary>The score taken at <see cref="EndMonth"/>; meaningful once <see cref="Finished"/>.</summary>
        public int FinalScore { get; private set; }

        public bool Finished { get; private set; }

        /// <summary>Cheats were on when the score was taken.</summary>
        public bool FinalCheated { get; private set; }

        /// <summary>The score at the first of each January, by year.</summary>
        public IReadOnlyDictionary<int, int> Yearly => m_Yearly;

        /// <summary>The plugins' goals met or missed.</summary>
        public IReadOnlyDictionary<string, SettledGoal> Settled => m_Settled;

        /// <summary>Not worked out yet: before a game's first tick, and in a save from before playing styles were measured.</summary>
        public const int UnknownStyle = -1;

        /// <summary>The month's <c>walkability</c> and <c>green_space</c> (issue #659, <see cref="StyleShares"/>), basis points; <see cref="UnknownStyle"/> before they are worked out.</summary>
        public int WalkabilityBp { get; private set; } = UnknownStyle;

        public int GreenSpaceBp { get; private set; } = UnknownStyle;

        public bool StyleKnown => WalkabilityBp >= 0 && GreenSpaceBp >= 0;

        /// <summary>Keeps the month's style shares, so a loaded game reads what the game that saved it did.</summary>
        public void RememberStyle(int walkabilityBp, int greenSpaceBp)
        {
            WalkabilityBp = Math.Max(0, Math.Min(10_000, walkabilityBp));
            GreenSpaceBp = Math.Max(0, Math.Min(10_000, greenSpaceBp));
        }

        /// <summary>Changes with every change, for views.</summary>
        public int Revision { get; private set; }

        /// <summary>What the modifiers add to the score, in percent.</summary>
        public int BonusPercent
        {
            get
            {
                int sum = 0;
                foreach (ActiveModifier m in m_Modifiers) sum += m.BonusPercent;
                return sum;
            }
        }

        /// <summary>The goals of a new game.</summary>
        public static GoalRun Start(IReadOnlyList<GoalModifier> modifiers, string code, int startMonth, int years)
        {
            var run = new GoalRun
            {
                Code = code != null && code.Length <= MaxCodeLength ? code : string.Empty,
                StartMonth = startMonth,
                EndMonth = years > 0 ? startMonth + 12 * years : NoMonth,
            };
            foreach (GoalModifier m in modifiers ?? Array.Empty<GoalModifier>())
            {
                if (run.m_Modifiers.Count >= GoalModifiers.MaxModifiers) break;
                if (m == null || run.Has(m.Id)) continue;
                run.m_Modifiers.Add(new ActiveModifier { Id = m.Id, BonusPercent = Bonus(m.BonusPercent), Locks = Copy(m.Locks) });
            }

            return run;
        }

        static int Bonus(int percent) => Math.Max(0, Math.Min(GoalModifiers.MaxBonusPercent, percent));

        static string[] Copy(IReadOnlyList<string> locks)
        {
            var copy = new string[Math.Min(GoalModifiers.MaxLocks, locks?.Count ?? 0)];
            for (int i = 0; i < copy.Length; i++) copy[i] = locks[i] ?? string.Empty;
            return copy;
        }

        public bool Has(string modifierId)
        {
            foreach (ActiveModifier m in m_Modifiers)
            {
                if (m.Id == modifierId) return true;
            }

            return false;
        }

        /// <summary>The modifier that keeps a feature locked for the whole game, or null.</summary>
        public ActiveModifier LockedBy(string featureId)
        {
            if (string.IsNullOrEmpty(featureId)) return null;
            foreach (ActiveModifier m in m_Modifiers)
            {
                if (Array.IndexOf(m.Locks, featureId) >= 0) return m;
            }

            return null;
        }

        /// <summary>
        /// Books the month's score. The first of January also goes to the yearly
        /// list; from the end month on the first score taken is the final one.
        /// True when that happened now.
        /// </summary>
        public bool Record(int month, int score, bool cheated)
        {
            Score = Math.Max(0, score);
            Revision++;
            if (month % 12 == 0)
            {
                m_Yearly[1970 + month / 12] = Score;
                while (m_Yearly.Count > MaxYears)
                {
                    int first = 0;
                    foreach (int year in m_Yearly.Keys) { first = year; break; }
                    m_Yearly.Remove(first);
                }
            }

            if (Finished || !HasEnd || month < EndMonth) return false;
            Finished = true;
            FinalScore = Score;
            FinalCheated = cheated;
            return true;
        }

        /// <summary>Settles a plugin's goal once; false when it was already.</summary>
        public bool Settle(string goalId, bool met, int month)
        {
            if (string.IsNullOrEmpty(goalId) || goalId.Length > ChallengeRule.MaxIdLength || m_Settled.ContainsKey(goalId) || m_Settled.Count >= MaxSettled) return false;
            m_Settled[goalId] = new SettledGoal(met, month);
            Revision++;
            return true;
        }

        // ---------- Saves (goals.run) ----------

        public void Write(BinaryWriter o)
        {
            o.Write(m_Modifiers.Count);
            foreach (ActiveModifier m in m_Modifiers)
            {
                o.Write(m.Id);
                o.Write(m.BonusPercent);
                o.Write(m.Locks.Length);
                foreach (string feature in m.Locks) o.Write(feature);
            }

            o.Write(Code);
            o.Write(StartMonth);
            o.Write(EndMonth);
            o.Write(Score);
            o.Write(Finished);
            o.Write(FinalScore);
            o.Write(FinalCheated);
            o.Write(WalkabilityBp);
            o.Write(GreenSpaceBp);
            o.Write(m_Yearly.Count);
            foreach (KeyValuePair<int, int> y in m_Yearly)
            {
                o.Write(y.Key);
                o.Write(y.Value);
            }

            o.Write(m_Settled.Count);
            foreach (KeyValuePair<string, SettledGoal> g in m_Settled)
            {
                o.Write(g.Key);
                o.Write(g.Value.Met);
                o.Write(g.Value.Month);
            }
        }

        /// <summary>Reads <see cref="Write"/>; throws <see cref="InvalidDataException"/> on a damaged list.</summary>
        public static GoalRun Read(BinaryReader i)
        {
            var run = new GoalRun();
            int modifiers = Count(i, GoalModifiers.MaxModifiers, "goal modifiers");
            for (int k = 0; k < modifiers; k++)
            {
                var m = new ActiveModifier { Id = Text(i, GoalModifiers.MaxIdLength), BonusPercent = Bonus(i.ReadInt32()) };
                m.Locks = new string[Count(i, GoalModifiers.MaxLocks, "locked features")];
                for (int l = 0; l < m.Locks.Length; l++) m.Locks[l] = Text(i, GoalModifiers.MaxIdLength);
                run.m_Modifiers.Add(m);
            }

            run.Code = Text(i, MaxCodeLength);
            run.StartMonth = i.ReadInt32();
            run.EndMonth = i.ReadInt32();
            run.Score = Math.Max(0, i.ReadInt32());
            run.Finished = i.ReadBoolean();
            run.FinalScore = Math.Max(0, i.ReadInt32());
            run.FinalCheated = i.ReadBoolean();
            int walkability = i.ReadInt32(), green = i.ReadInt32();
            if (walkability >= 0 && green >= 0) run.RememberStyle(walkability, green);
            int years = Count(i, MaxYears, "yearly scores");
            for (int k = 0; k < years; k++)
            {
                int year = i.ReadInt32();
                run.m_Yearly[year] = Math.Max(0, i.ReadInt32());
            }

            int settled = Count(i, MaxSettled, "settled goals");
            for (int k = 0; k < settled; k++)
            {
                string id = Text(i, ChallengeRule.MaxIdLength);
                bool met = i.ReadBoolean();
                run.m_Settled[id] = new SettledGoal(met, i.ReadInt32());
            }

            return run;
        }

        static int Count(BinaryReader i, int most, string what)
        {
            int n = i.ReadInt32();
            if (n < 0 || n > most) throw new InvalidDataException($"{n} {what} is not from 0 to {most}");
            return n;
        }

        static string Text(BinaryReader i, int most)
        {
            string text = i.ReadString();
            if (text.Length > most) throw new InvalidDataException("a text of the goals is too long");
            return text;
        }
    }

    /// <summary>The goals of the running game; empty (nothing locked, no end) in the scenario editor and in saves from before them.</summary>
    public static class GoalRunSession
    {
        static GoalRun s_Current = new GoalRun();

        /// <summary>Never null.</summary>
        public static GoalRun Current
        {
            get => s_Current;
            set => s_Current = value ?? new GoalRun();
        }

        /// <summary>Whether a modifier is in force.</summary>
        public static bool Has(string modifierId) => s_Current.Has(modifierId);

        [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset() => s_Current = new GoalRun();
    }
}
