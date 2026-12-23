using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// What the town contracted for on a line a private company runs (issue
    /// #1412): the timetable and the vehicles the line had when the company's
    /// player first changed them, or that the town set since. The company
    /// runs the line within the operator's margin of it
    /// (<see cref="Allows"/>).
    /// </summary>
    public sealed class LineTerms
    {
        /// <summary>The operator it was agreed with: a line in other hands has no terms.</summary>
        public string OperatorId;

        public Timetable Timetable;

        /// <summary>The vehicles the line had.</summary>
        public int Buses;

        /// <summary>The shortest and longest headway, seconds, a margin allows round a contract's (0: no service, and none may be added).</summary>
        public static (int shortest, int longest) Range(int contractSeconds, int marginBp)
        {
            if (contractSeconds <= 0) return (0, 0);
            long margin = Math.Max(0, Math.Min(10_000, marginBp));
            long shortest = (contractSeconds * (10_000 - margin) + 9_999) / 10_000;
            return ((int)Math.Max(60, shortest), (int)(contractSeconds * (10_000 + margin) / 10_000));
        }

        /// <summary>The fewest vehicles a margin allows.</summary>
        public static int FewestBuses(int contractBuses, int marginBp)
        {
            long margin = Math.Max(0, Math.Min(10_000, marginBp));
            return (int)Math.Max(1, (contractBuses * (10_000 - margin) + 9_999) / 10_000);
        }

        /// <summary>
        /// Whether <paramref name="asked"/> keeps to the contract: on every
        /// kind of day, it runs at the hours the contract runs and at no
        /// others, at headways within the margin.
        /// </summary>
        public bool Allows(Timetable asked, int marginBp)
        {
            if (asked == null || Timetable == null) return asked == Timetable;
            for (int d = 0; d < 3; d++)
            {
                var day = (ServiceDay)d;
                // The headways change only where a period of either starts or ends.
                var edges = new SortedSet<int>();
                foreach (ServicePeriod p in Timetable.Periods(day))
                {
                    edges.Add(p.StartMinute);
                    edges.Add(p.EndMinute);
                }

                foreach (ServicePeriod p in asked.Periods(day))
                {
                    edges.Add(p.StartMinute);
                    edges.Add(p.EndMinute);
                }

                foreach (int minute in edges)
                {
                    (int shortest, int longest) = Range(Timetable.HeadwayAt(day, minute), marginBp);
                    int headway = asked.HeadwayAt(day, minute);
                    if (headway < shortest || headway > longest) return false;
                }
            }

            return true;
        }
    }

    /// <summary>What a company asks for when it bids to build and run one facility (issue #1412): the term and the margin on the building price.</summary>
    public struct ProjectBidTerms
    {
        public const int MaxYears = 99;
        public const int MaxMarginBp = 100_000;

        public int TermYears;
        public int MarginBp;

        public readonly bool IsValid => TermYears >= 1 && TermYears <= MaxYears && MarginBp >= 0 && MarginBp <= MaxMarginBp;
    }

    /// <summary>
    /// What played companies agreed and decided (issue #1412), beside their
    /// books (<see cref="CompanyAccounts"/>): the town's terms for the lines
    /// they run, what replaces their worn vehicles, and the bids they stand
    /// ready to make for utility projects. Empty while no company was ever
    /// played, so a game without them runs as before. Saved in a section of
    /// its own (<c>politics.company-terms</c>), in sorted order.
    /// </summary>
    public sealed class CompanyTerms
    {
        /// <summary>The layout <see cref="Write"/> writes.</summary>
        public const int Layout = 1;

        const int MaxEntries = 100_000;

        readonly SortedDictionary<int, LineTerms> m_Lines = new SortedDictionary<int, LineTerms>();
        readonly SortedDictionary<string, SortedDictionary<string, string>> m_Renewals = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
        readonly SortedDictionary<string, ProjectBidTerms> m_Bids = new SortedDictionary<string, ProjectBidTerms>(StringComparer.Ordinal);

        /// <summary>The running game's.</summary>
        public static CompanyTerms Current { get; set; } = new CompanyTerms();

        /// <summary>A new game: nothing agreed.</summary>
        public static void Reset() => Current = new CompanyTerms();

        /// <summary>Bumped on every change, for panels.</summary>
        public int Revision { get; private set; }

        // ---- lines

        /// <summary>The terms of line <paramref name="number"/> with <paramref name="operatorId"/>, or null when none were agreed with it.</summary>
        public LineTerms Line(int number, string operatorId) =>
            m_Lines.TryGetValue(number, out LineTerms t) && t.OperatorId == operatorId ? t : null;

        public void SetLine(int number, string operatorId, Timetable timetable, int buses)
        {
            if (string.IsNullOrEmpty(operatorId) || timetable == null) return;
            m_Lines[number] = new LineTerms { OperatorId = operatorId, Timetable = timetable.Clone(), Buses = Math.Max(1, buses) };
            Revision++;
        }

        /// <summary>Forgets a line's terms: the town changed it itself, handed it on or closed it.</summary>
        public void ForgetLine(int number)
        {
            if (m_Lines.Remove(number)) Revision++;
        }

        // ---- fleets

        static readonly SortedDictionary<string, string> s_NoRules = new SortedDictionary<string, string>(StringComparer.Ordinal);

        /// <summary>The operators with rules for their worn vehicles, sorted.</summary>
        public IEnumerable<string> RenewingOperators => m_Renewals.Keys;

        /// <summary>What replaces an operator's worn vehicles, by type; empty when it keeps them all.</summary>
        public IReadOnlyDictionary<string, string> RenewalsOf(string operatorId) =>
            operatorId != null && m_Renewals.TryGetValue(operatorId, out SortedDictionary<string, string> rules) ? rules : s_NoRules;

        /// <summary>Sets what replaces an operator's worn vehicles of a type; a null or empty <paramref name="to"/> keeps them.</summary>
        public void SetRenewal(string operatorId, string from, string to)
        {
            if (string.IsNullOrEmpty(operatorId) || string.IsNullOrEmpty(from)) return;
            m_Renewals.TryGetValue(operatorId, out SortedDictionary<string, string> rules);
            if (string.IsNullOrEmpty(to))
            {
                if (rules == null || !rules.Remove(from)) return;
                if (rules.Count == 0) m_Renewals.Remove(operatorId);
            }
            else
            {
                if (rules == null) m_Renewals[operatorId] = rules = new SortedDictionary<string, string>(StringComparer.Ordinal);
                rules[from] = to;
            }

            Revision++;
        }

        // ---- bids

        /// <summary>The bid the company stands ready to make on utility layer <paramref name="layerKey"/> (snake_case), or null.</summary>
        public ProjectBidTerms? BidOn(string layerKey) => layerKey != null && m_Bids.TryGetValue(layerKey, out ProjectBidTerms b) ? b : (ProjectBidTerms?)null;

        /// <summary>Sets the bid on a layer, or withdraws it (null).</summary>
        public void SetBid(string layerKey, ProjectBidTerms? bid)
        {
            if (string.IsNullOrEmpty(layerKey)) return;
            if (bid is ProjectBidTerms b)
            {
                if (!b.IsValid) return;
                m_Bids[layerKey] = b;
            }
            else if (!m_Bids.Remove(layerKey))
            {
                return;
            }

            Revision++;
        }

        // ---- saving

        public void Write(BinaryWriter o)
        {
            o.Write((byte)Layout);
            o.Write(m_Lines.Count);
            foreach (KeyValuePair<int, LineTerms> l in m_Lines)
            {
                o.Write(l.Key);
                o.Write(l.Value.OperatorId);
                o.Write(l.Value.Buses);
                o.Write((byte)l.Value.Timetable.Kind);
                for (int d = 0; d < 3; d++)
                {
                    IReadOnlyList<ServicePeriod> periods = l.Value.Timetable.Periods((ServiceDay)d);
                    o.Write(periods.Count);
                    foreach (ServicePeriod p in periods)
                    {
                        o.Write(p.StartMinute);
                        o.Write(p.EndMinute);
                        o.Write(p.HeadwaySeconds);
                    }
                }
            }

            o.Write(m_Renewals.Count);
            foreach (KeyValuePair<string, SortedDictionary<string, string>> op in m_Renewals)
            {
                o.Write(op.Key);
                o.Write(op.Value.Count);
                foreach (KeyValuePair<string, string> rule in op.Value)
                {
                    o.Write(rule.Key);
                    o.Write(rule.Value);
                }
            }

            o.Write(m_Bids.Count);
            foreach (KeyValuePair<string, ProjectBidTerms> b in m_Bids)
            {
                o.Write(b.Key);
                o.Write(b.Value.TermYears);
                o.Write(b.Value.MarginBp);
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote; refuses a layout newer than this build's and figures no game could have.</summary>
        public static CompanyTerms Read(BinaryReader i)
        {
            int layout = i.ReadByte();
            if (layout < 1 || layout > Layout) throw new InvalidDataException($"company terms have layout {layout}; this game reads up to {Layout}");
            var terms = new CompanyTerms();
            int lines = Count(i, "lines");
            for (int n = 0; n < lines; n++)
            {
                int number = i.ReadInt32();
                var line = new LineTerms { OperatorId = i.ReadString(), Buses = i.ReadInt32() };
                byte kind = i.ReadByte();
                if (string.IsNullOrEmpty(line.OperatorId) || line.Buses < 1 || kind > (byte)TimetableKind.ClockFace)
                {
                    throw new InvalidDataException($"company terms have a bad line {number}");
                }

                line.Timetable = new Timetable { Kind = (TimetableKind)kind };
                for (int d = 0; d < 3; d++)
                {
                    int count = Count(i, "periods");
                    var periods = new List<ServicePeriod>();
                    for (int p = 0; p < count; p++) periods.Add(new ServicePeriod(i.ReadInt32(), i.ReadInt32(), i.ReadInt32()));
                    try
                    {
                        line.Timetable.SetPeriods((ServiceDay)d, periods);
                    }
                    catch (ArgumentException e)
                    {
                        throw new InvalidDataException($"company terms have a bad timetable for line {number}: {e.Message}");
                    }
                }

                terms.m_Lines[number] = line;
            }

            int operators = Count(i, "operators");
            for (int n = 0; n < operators; n++)
            {
                string op = i.ReadString();
                int rules = Count(i, "rules");
                for (int k = 0; k < rules; k++) terms.SetRenewal(op, i.ReadString(), i.ReadString());
            }

            int bids = Count(i, "bids");
            for (int n = 0; n < bids; n++)
            {
                string layer = i.ReadString();
                var bid = new ProjectBidTerms { TermYears = i.ReadInt32(), MarginBp = i.ReadInt32() };
                if (string.IsNullOrEmpty(layer) || !bid.IsValid) throw new InvalidDataException($"company terms have a bad bid on '{layer}'");
                terms.m_Bids[layer] = bid;
            }

            return terms;
        }

        static int Count(BinaryReader i, string what)
        {
            int count = i.ReadInt32();
            if (count < 0 || count > MaxEntries) throw new InvalidDataException($"company terms have {count} {what}");
            return count;
        }
    }
}
