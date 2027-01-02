using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenSquare.Core.Politics
{
    /// <summary>What a company's money came from or went on, in one month of its books (issue #1411).</summary>
    public enum CompanyMoney : byte
    {
        // ---- in
        /// <summary>Fares the company keeps: a net-cost concession's (the town keeps a gross-cost one's, and its own company's).</summary>
        Fares,
        /// <summary>What the town pays it under contract: a concession's price per vehicle-km, a project's monthly fee.</summary>
        Contract,
        /// <summary>A utility concessionaire's bills to its customers.</summary>
        Billing,
        /// <summary>Vehicles it sold.</summary>
        Sales,
        /// <summary>A company the town owns: what the town paid to cover the month's loss.</summary>
        Compensation,
        /// <summary>Capital put in by its owners: a new start after insolvency (or an overdraft covered, for a book its owners cover).</summary>
        Capital,

        // ---- out
        /// <summary>Crews and their overheads (per hour in service).</summary>
        Staff,
        /// <summary>Energy and wear on the way (per vehicle-km).</summary>
        Energy,
        /// <summary>The fleet's maintenance and insurance, a twelfth of the year's each month.</summary>
        Fleet,
        /// <summary>Vehicles bought.</summary>
        Vehicles,
        /// <summary>Repairs after breakdowns.</summary>
        Repairs,
        /// <summary>What the railway's infrastructure manager charges per train-km on its main lines.</summary>
        TrackAccess,
        /// <summary>A utility concession's rent and penalties to the town.</summary>
        Rent,
        /// <summary>Networks it built on its conceded layers, and works in a railway company's own tunnels (issue #1414).</summary>
        Works,
        /// <summary>Running and keeping up its networks (staff, energy, bulk supply, upkeep), and a railway company's terminals and tunnels (issue #1414).</summary>
        Upkeep,
        /// <summary>A company the town owns: its month's surplus, handed to the town.</summary>
        TownShare,

        // ---- in, added later: a save keeps money by place in this list, so a new kind goes last (CompanyMonth.IsIncome)
        /// <summary>Track access other operators' trains pay in its own tunnels (issue #1414).</summary>
        TunnelAccess,
    }

    /// <summary>Where a company stands with its money.</summary>
    public enum CompanyStanding : byte
    {
        /// <summary>Cash in hand at the last month's end.</summary>
        Sound,

        /// <summary>Overdrawn at the end of one or more months in a row; after <see cref="CompanyAccounts.GraceMonths"/>, or past its debt limit, it is insolvent.</summary>
        Overdrawn,
    }

    /// <summary>Who covers a company's loss when its month is settled.</summary>
    public enum CompanyCover : byte
    {
        /// <summary>Its owners put in what it is overdrawn by: a book with no organisation behind it. Private companies are not covered (<see cref="None"/>).</summary>
        Owners,

        /// <summary>A company the town owns: the town pays its loss and takes its surplus, so its cash stays where it was.</summary>
        Town,

        /// <summary>A private company, played or not: nobody covers it; still overdrawn after three months, or overdrawn past its debt limit, it is insolvent.</summary>
        None,
    }

    /// <summary>What settling a company's month did.</summary>
    public enum CompanyEvent : byte
    {
        /// <summary>Nothing worth telling.</summary>
        None,
        /// <summary>Overdrawn at the month's end for the first time in a row.</summary>
        Overdrawn,
        /// <summary>Still overdrawn: one month nearer insolvency.</summary>
        StillOverdrawn,
        /// <summary>Back in credit after being overdrawn.</summary>
        Recovered,
        /// <summary>Insolvent: what it ran goes back to the town, its debts are written off and it is out of business for <see cref="CompanyAccounts.YearsOut"/> years.</summary>
        Insolvent,
        /// <summary>Its years out are over (issue #1786): its owners start it again with its capital, and it asks more than before.</summary>
        Returned,
    }

    /// <summary>One company's month as settled.</summary>
    public readonly struct CompanySettlement
    {
        public readonly string Organisation;
        public readonly int Month;
        public readonly CompanyEvent Event;

        /// <summary>The cash at the month's end before anyone covered it, cents.</summary>
        public readonly long CashCents;

        /// <summary>Overdrawn months in a row, this one included (0 when in credit).</summary>
        public readonly int OverdrawnMonths;

        /// <summary>How deep its overdraft may go, cents: past it, it is insolvent at once.</summary>
        public readonly long DebtLimitCents;

        /// <summary>For <see cref="CompanyEvent.Insolvent"/>: overdrawn past its debt limit, not only too long.</summary>
        public readonly bool PastDebtLimit;

        public CompanySettlement(string organisation, int month, CompanyEvent e, long cashCents, int overdrawnMonths, long debtLimitCents = 0, bool pastDebtLimit = false)
        {
            Organisation = organisation;
            Month = month;
            Event = e;
            CashCents = cashCents;
            OverdrawnMonths = overdrawnMonths;
            DebtLimitCents = debtLimitCents;
            PastDebtLimit = pastDebtLimit;
        }
    }

    /// <summary>One calendar month of a company's books: money by <see cref="CompanyMoney"/>, and how its lines did.</summary>
    public sealed class CompanyMonth
    {
        public static readonly int MoneyKinds = Enum.GetValues(typeof(CompanyMoney)).Length;

        /// <summary>Months from January 1970 (<see cref="Calendar.GameCalendar.MonthNumber"/>).</summary>
        public int Month;

        public readonly long[] Money = new long[MoneyKinds];

        /// <summary>Riders who boarded its lines (riders as simulated).</summary>
        public long Boardings;

        /// <summary>The seconds its boarders waited, and what they would have waited had every vehicle kept its headway (half of it each).</summary>
        public long WaitSeconds, ScheduledWaitSeconds;

        /// <summary>Riders who boarded any line in town over the same days, for its share.</summary>
        public long TownBoardings;

        public long this[CompanyMoney m] => Money[(int)m];

        /// <summary>Whether a kind of money comes in; else it goes out.</summary>
        public static bool IsIncome(CompanyMoney money) => money <= CompanyMoney.Capital || money == CompanyMoney.TunnelAccess;

        public long IncomeCents
        {
            get
            {
                long sum = 0;
                for (int i = 0; i < MoneyKinds; i++) sum += IsIncome((CompanyMoney)i) ? Money[i] : 0;
                return sum;
            }
        }

        public long CostCents
        {
            get
            {
                long sum = 0;
                for (int i = 0; i < MoneyKinds; i++) sum += IsIncome((CompanyMoney)i) ? 0 : Money[i];
                return sum;
            }
        }

        /// <summary>What it earned less what it spent before anyone covered it: compensation, capital and the town's share left out.</summary>
        public long OperatingCents => IncomeCents - this[CompanyMoney.Compensation] - this[CompanyMoney.Capital] - (CostCents - this[CompanyMoney.TownShare]);

        /// <summary>
        /// How well its vehicles kept their headways, basis points: the wait
        /// riders would have had over the wait they had (10 000: nobody waited
        /// longer than the timetable says); -1 when nobody boarded.
        /// </summary>
        public int PunctualityBp => WaitSeconds <= 0 || ScheduledWaitSeconds <= 0 ? -1 : (int)Math.Min(10_000, ScheduledWaitSeconds * 10_000 / WaitSeconds);

        /// <summary>Its share of the riders boarding the town's lines, basis points; -1 when nobody rode any.</summary>
        public int ShareBp => TownBoardings <= 0 ? -1 : (int)Math.Min(10_000, Boardings * 10_000 / TownBoardings);
    }

    /// <summary>One company's books: its cash, where it stands, and its last <see cref="CompanyAccounts.KeptMonths"/> months.</summary>
    public sealed class CompanyBook
    {
        readonly List<CompanyMonth> m_Months = new List<CompanyMonth>();

        public string Organisation { get; internal set; }

        /// <summary>Cash in hand, cents; below zero it is overdrawn.</summary>
        public long CashCents { get; internal set; }

        /// <summary>What its owners start it with, and again after an insolvency, cents.</summary>
        public long CapitalCents { get; internal set; }

        public CompanyStanding Standing { get; internal set; }

        /// <summary>Months in a row it ended overdrawn while nobody covered it.</summary>
        public int OverdrawnMonths { get; internal set; }

        /// <summary>How many times it went insolvent, and the month it last did (-1: never).</summary>
        public int Insolvencies { get; internal set; }
        public int LastInsolventMonth { get; internal set; } = -1;

        /// <summary>The month it may work again after an insolvency (issue #1786); -1 while it is in business.</summary>
        public int OutUntilMonth { get; internal set; } = -1;

        /// <summary>Whether it is out of business after an insolvency: it takes no line, no concession and no order.</summary>
        public bool IsOut => OutUntilMonth >= 0;

        /// <summary>
        /// What it asks for its contracts against the rules' prices, basis points: a tenth more for each insolvency
        /// (issue #1786), as lenders and insurers ask more of it, up to half as much again.
        /// </summary>
        public int PriceBp => 10_000 + Math.Min(CompanyAccounts.MostPremiumBp, Insolvencies * CompanyAccounts.PremiumBp);

        /// <summary>The last month settled.</summary>
        public int SettledMonth { get; internal set; }

        /// <summary>Its months, oldest first.</summary>
        public IReadOnlyList<CompanyMonth> Months => m_Months;

        /// <summary>Months it may stay overdrawn before it is insolvent, after this one: 0 when it is not overdrawn.</summary>
        public int MonthsToInsolvency => OverdrawnMonths <= 0 ? 0 : Math.Max(0, CompanyAccounts.GraceMonths - OverdrawnMonths);

        /// <summary>Month <paramref name="month"/>'s figures, or null when nothing was booked in it.</summary>
        public CompanyMonth Of(int month)
        {
            int i = Find(month, out bool found);
            return found ? m_Months[i] : null;
        }

        /// <summary>Month <paramref name="month"/>, made when missing.</summary>
        internal CompanyMonth At(int month)
        {
            int i = Find(month, out bool found);
            if (found) return m_Months[i];
            var m = new CompanyMonth { Month = month };
            m_Months.Insert(i, m);
            int oldest = m_Months[m_Months.Count - 1].Month - CompanyAccounts.KeptMonths + 1;
            int drop = 0;
            while (drop < m_Months.Count && m_Months[drop].Month < oldest) drop++;
            if (drop > 0) m_Months.RemoveRange(0, drop);
            return m;
        }

        /// <summary>The sum of the months of the calendar year <paramref name="year"/>.</summary>
        public CompanyMonth Year(int year)
        {
            var total = new CompanyMonth { Month = (year - 1970) * 12 };
            foreach (CompanyMonth m in m_Months)
            {
                if (m.Month < 0 || 1970 + m.Month / 12 != year) continue;
                for (int k = 0; k < CompanyMonth.MoneyKinds; k++) total.Money[k] += m.Money[k];
                total.Boardings += m.Boardings;
                total.WaitSeconds += m.WaitSeconds;
                total.ScheduledWaitSeconds += m.ScheduledWaitSeconds;
                total.TownBoardings += m.TownBoardings;
            }

            return total;
        }

        int Find(int month, out bool found)
        {
            int lo = 0, hi = m_Months.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                int c = m_Months[mid].Month.CompareTo(month);
                if (c == 0)
                {
                    found = true;
                    return mid;
                }

                if (c < 0) lo = mid + 1;
                else hi = mid;
            }

            found = false;
            return lo;
        }

        internal void Clear() => m_Months.Clear();
        internal void Add(CompanyMonth m) => m_Months.Add(m);
    }

    /// <summary>
    /// Companies' own accounts (issue #1411, docs/ECONOMY.md "Company
    /// accounts"): beside the municipal budget, each organisation of the
    /// governance file that owns something keeps a cash balance and monthly
    /// books — fares and contract income against staff, energy, the fleet and
    /// track access for a transit operator; bills against rent, works and
    /// upkeep for a utility concessionaire. Money is booked as it is earned
    /// and spent, and the cash moves with it. Each month is settled once it
    /// is over (<see cref="Settle"/>): the town covers its own company's loss
    /// and takes its surplus; a private company, played or not, is covered by
    /// nobody, and after <see cref="GraceMonths"/> months overdrawn in a row,
    /// or overdrawn past its debt limit, it is insolvent. Integer cents, books in id order:
    /// every machine books the same. Saved in its own section
    /// (<c>politics.company-accounts</c>), not with politics.
    /// </summary>
    public sealed class CompanyAccounts
    {
        /// <summary>Months each company's books keep, the newest last: three years.</summary>
        public const int KeptMonths = 36;

        /// <summary>Months in a row a private company may end overdrawn; at the end of the next it is insolvent.</summary>
        public const int GraceMonths = 3;

        /// <summary>Years a company is out of business after an insolvency (issue #1786).</summary>
        public const int YearsOut = 3;

        /// <summary>What each insolvency adds to what it asks, and the most they add together, basis points.</summary>
        public const int PremiumBp = 1_000;
        public const int MostPremiumBp = 5_000;

        /// <summary>The layout <see cref="Write"/> writes. 2 (issue #1786): the month a failed company may work again.</summary>
        public const int Layout = 2;

        const int MaxBooks = 256;

        readonly SortedDictionary<string, CompanyBook> m_Books = new SortedDictionary<string, CompanyBook>(StringComparer.Ordinal);

        /// <summary>The running game's.</summary>
        public static CompanyAccounts Current { get; set; } = new CompanyAccounts();

        /// <summary>A new game: no company has books yet.</summary>
        public static void Reset() => Current = new CompanyAccounts();

        /// <summary>Every company with books, in id order.</summary>
        public IEnumerable<CompanyBook> Books => m_Books.Values;

        public bool IsEmpty => m_Books.Count == 0;

        /// <summary>Bumped whenever anything is booked or settled, for panels.</summary>
        public int Revision { get; private set; }

        /// <summary>Company <paramref name="organisation"/>'s books, or null when it has none yet.</summary>
        public CompanyBook Of(string organisation) => organisation != null && m_Books.TryGetValue(organisation, out CompanyBook b) ? b : null;

        /// <summary>What company <paramref name="organisation"/> asks for its contracts against the rules' prices, basis points (<see cref="CompanyBook.PriceBp"/>).</summary>
        public int PriceBp(string organisation) => Of(organisation)?.PriceBp ?? 10_000;

        /// <summary>
        /// Company <paramref name="organisation"/>'s books, opened in
        /// <paramref name="month"/> with <paramref name="capitalCents"/> in hand
        /// when it has none yet (its first month is the one it opened in).
        /// </summary>
        public CompanyBook Open(string organisation, long capitalCents, int month)
        {
            if (string.IsNullOrEmpty(organisation)) throw new ArgumentNullException(nameof(organisation));
            if (!m_Books.TryGetValue(organisation, out CompanyBook b))
            {
                long capital = Math.Max(0, capitalCents);
                b = new CompanyBook { Organisation = organisation, CashCents = capital, CapitalCents = capital, SettledMonth = month - 1 };
                m_Books[organisation] = b;
                Revision++;
            }

            return b;
        }

        /// <summary>Books <paramref name="cents"/> of <paramref name="money"/> to a company's <paramref name="month"/> and moves its cash; nothing for no money or a negative amount.</summary>
        public void Book(string organisation, long capitalCents, int month, CompanyMoney money, long cents)
        {
            if (cents <= 0 || string.IsNullOrEmpty(organisation)) return;
            CompanyBook b = Open(organisation, capitalCents, month);
            Add(b, month, money, cents);
        }

        /// <summary>
        /// Gives back what was spent on something undone (issue #1412): comes off
        /// what <paramref name="month"/> has of <paramref name="money"/> (a cost),
        /// and the cash is whole again. Money spent the month before counts as a sale.
        /// </summary>
        public void Refund(string organisation, int month, CompanyMoney money, long cents)
        {
            CompanyBook b = Of(organisation);
            if (b == null || cents <= 0) return;
            CompanyMonth m = b.At(month);
            long back = Math.Min(cents, m[money]);
            m.Money[(int)money] -= back;
            b.CashCents += back;
            Revision++;
            if (cents > back) Add(b, month, CompanyMoney.Sales, cents - back);
        }

        /// <summary>A day of a company's lines: riders, the seconds they waited, the seconds the timetable promised, and every line's riders in town.</summary>
        public void Ridership(string organisation, long capitalCents, int month, long boardings, long waitSeconds, long scheduledWaitSeconds, long townBoardings)
        {
            if (string.IsNullOrEmpty(organisation) || (boardings <= 0 && townBoardings <= 0)) return;
            CompanyBook b = Open(organisation, capitalCents, month);
            CompanyMonth m = b.At(month);
            m.Boardings += Math.Max(0, boardings);
            m.WaitSeconds += Math.Max(0, waitSeconds);
            m.ScheduledWaitSeconds += Math.Max(0, scheduledWaitSeconds);
            m.TownBoardings += Math.Max(0, townBoardings);
            Revision++;
        }

        /// <summary>
        /// Whether company <paramref name="organisation"/> may spend
        /// <paramref name="cents"/> now: always while someone covers it
        /// (<paramref name="cover"/> not <see cref="CompanyCover.None"/>), else
        /// only out of the cash it has.
        /// </summary>
        public bool CanAfford(string organisation, long capitalCents, CompanyCover cover, long cents)
        {
            if (cover != CompanyCover.None || cents <= 0) return true;
            CompanyBook b = Of(organisation);
            long cash = b?.CashCents ?? Math.Max(0, capitalCents);
            return cash >= cents;
        }

        void Add(CompanyBook b, int month, CompanyMoney money, long cents)
        {
            b.At(month).Money[(int)money] += cents;
            b.CashCents += CompanyMonth.IsIncome(money) ? cents : -cents;
            Revision++;
        }

        /// <summary>
        /// Settles every company's months up to <paramref name="month"/> that
        /// are not yet settled (call once a month is over; again is harmless).
        /// <paramref name="coverOf"/> says who covers each company now
        /// (<see cref="CompanyCover"/>), and <paramref name="debtLimitOf"/> how deep
        /// each one's overdraft may go (null, or for none: its capital). Returns what happened worth telling,
        /// in id order; an <see cref="CompanyEvent.Insolvent"/> company's
        /// books stand at nothing until its years out are over
        /// (<see cref="CompanyEvent.Returned"/>), and the caller hands what it ran
        /// back to the town.
        /// </summary>
        public List<CompanySettlement> Settle(int month, Func<string, CompanyCover> coverOf, Func<string, long> debtLimitOf = null)
        {
            var events = new List<CompanySettlement>();
            foreach (CompanyBook b in m_Books.Values)
            {
                if (b.SettledMonth >= month) continue;
                CompanyCover cover = coverOf?.Invoke(b.Organisation) ?? CompanyCover.Owners;
                long limit = Math.Max(0, debtLimitOf?.Invoke(b.Organisation) ?? b.CapitalCents);
                CompanySettlement s = SettleOne(b, month, cover, limit);
                if (s.Event != CompanyEvent.None) events.Add(s);
            }

            return events;
        }

        CompanySettlement SettleOne(CompanyBook b, int month, CompanyCover cover, long debtLimitCents)
        {
            b.SettledMonth = month;
            Revision++;
            long cash = b.CashCents;
            if (b.IsOut && month + 1 >= b.OutUntilMonth)
            {
                b.OutUntilMonth = -1;
                Add(b, month, CompanyMoney.Capital, b.CapitalCents);
                return new CompanySettlement(b.Organisation, month, CompanyEvent.Returned, b.CashCents, 0);
            }

            switch (cover)
            {
                case CompanyCover.Town:
                {
                    // The town's own company: its month comes out even, the town paying the loss or taking the surplus.
                    CompanyMonth m = b.Of(month);
                    long net = m?.OperatingCents ?? 0;
                    if (net < 0) Add(b, month, CompanyMoney.Compensation, -net);
                    else if (net > 0) Add(b, month, CompanyMoney.TownShare, net);
                    return Back(b, month, cash);
                }

                case CompanyCover.Owners:
                    if (b.CashCents < 0) Add(b, month, CompanyMoney.Capital, -b.CashCents);
                    return Back(b, month, cash);

                default:
                    if (b.CashCents >= 0) return Back(b, month, cash);
                    b.OverdrawnMonths++;
                    b.Standing = CompanyStanding.Overdrawn;
                    bool past = -cash > debtLimitCents;
                    if (!past && b.OverdrawnMonths <= GraceMonths)
                    {
                        return new CompanySettlement(b.Organisation, month, b.OverdrawnMonths == 1 ? CompanyEvent.Overdrawn : CompanyEvent.StillOverdrawn, cash, b.OverdrawnMonths,
                            debtLimitCents);
                    }

                    // Insolvent, too long or too deep overdrawn: the debts are written off, and the owners start it again only years later (issue #1786).
                    int months = b.OverdrawnMonths;
                    Add(b, month, CompanyMoney.Capital, -b.CashCents);
                    b.Insolvencies++;
                    b.LastInsolventMonth = month;
                    b.OutUntilMonth = month + 1 + YearsOut * 12;
                    b.OverdrawnMonths = 0;
                    b.Standing = CompanyStanding.Sound;
                    return new CompanySettlement(b.Organisation, month, CompanyEvent.Insolvent, cash, months, debtLimitCents, past);
            }
        }

        // Covered, or in credit: sound again.
        static CompanySettlement Back(CompanyBook b, int month, long cash)
        {
            bool was = b.Standing == CompanyStanding.Overdrawn;
            b.Standing = CompanyStanding.Sound;
            b.OverdrawnMonths = 0;
            return new CompanySettlement(b.Organisation, month, was ? CompanyEvent.Recovered : CompanyEvent.None, cash, 0);
        }

        // ---------- saving (section politics.company-accounts, its own layout) ----------

        public void Write(BinaryWriter o)
        {
            o.Write((byte)Layout);
            o.Write(m_Books.Count);
            foreach (CompanyBook b in m_Books.Values)
            {
                o.Write(b.Organisation);
                o.Write(b.CashCents);
                o.Write(b.CapitalCents);
                o.Write((byte)b.Standing);
                o.Write(b.OverdrawnMonths);
                o.Write(b.Insolvencies);
                o.Write(b.LastInsolventMonth);
                o.Write(b.SettledMonth);
                o.Write(b.OutUntilMonth);
                o.Write(b.Months.Count);
                o.Write((byte)CompanyMonth.MoneyKinds);
                foreach (CompanyMonth m in b.Months)
                {
                    o.Write(m.Month);
                    for (int k = 0; k < CompanyMonth.MoneyKinds; k++) o.Write(m.Money[k]);
                    o.Write(m.Boardings);
                    o.Write(m.WaitSeconds);
                    o.Write(m.ScheduledWaitSeconds);
                    o.Write(m.TownBoardings);
                }
            }
        }

        /// <summary>Reads what <see cref="Write"/> wrote; refuses a layout newer than this build's and figures no game could have.</summary>
        public static CompanyAccounts Read(BinaryReader i)
        {
            int layout = i.ReadByte();
            if (layout < 1 || layout > Layout) throw new InvalidDataException($"company accounts have layout {layout}; this game reads up to {Layout}");
            var a = new CompanyAccounts();
            int count = i.ReadInt32();
            if (count < 0 || count > MaxBooks) throw new InvalidDataException($"company accounts have {count} companies");
            string last = null;
            for (int n = 0; n < count; n++)
            {
                var b = new CompanyBook
                {
                    Organisation = i.ReadString(),
                    CashCents = i.ReadInt64(),
                    CapitalCents = i.ReadInt64(),
                    Standing = (CompanyStanding)i.ReadByte(),
                    OverdrawnMonths = i.ReadInt32(),
                    Insolvencies = i.ReadInt32(),
                    LastInsolventMonth = i.ReadInt32(),
                    SettledMonth = i.ReadInt32(),
                    OutUntilMonth = layout >= 2 ? i.ReadInt32() : -1,
                };
                if (string.IsNullOrEmpty(b.Organisation) || (last != null && string.CompareOrdinal(last, b.Organisation) >= 0))
                {
                    throw new InvalidDataException($"company accounts list '{b.Organisation}' out of order");
                }

                if (b.CapitalCents < 0 || b.OverdrawnMonths < 0 || b.Insolvencies < 0 || b.OutUntilMonth < -1 || !Enum.IsDefined(typeof(CompanyStanding), b.Standing))
                {
                    throw new InvalidDataException($"company accounts have a bad book for '{b.Organisation}'");
                }

                last = b.Organisation;
                int months = i.ReadInt32();
                int kinds = i.ReadByte();
                if (months < 0 || months > KeptMonths || kinds < 1 || kinds > CompanyMonth.MoneyKinds)
                {
                    throw new InvalidDataException($"company accounts of '{b.Organisation}' have {months} months of {kinds} kinds");
                }

                int before = int.MinValue;
                for (int k = 0; k < months; k++)
                {
                    var m = new CompanyMonth { Month = i.ReadInt32() };
                    for (int x = 0; x < kinds; x++) m.Money[x] = i.ReadInt64();
                    m.Boardings = i.ReadInt64();
                    m.WaitSeconds = i.ReadInt64();
                    m.ScheduledWaitSeconds = i.ReadInt64();
                    m.TownBoardings = i.ReadInt64();
                    if (m.Month <= before || m.Money.Any(c => c < 0) || m.Boardings < 0 || m.WaitSeconds < 0 || m.ScheduledWaitSeconds < 0 || m.TownBoardings < 0)
                    {
                        throw new InvalidDataException($"company accounts of '{b.Organisation}' have a bad month {m.Month}");
                    }

                    before = m.Month;
                    b.Add(m);
                }

                a.m_Books[b.Organisation] = b;
            }

            return a;
        }
    }
}
