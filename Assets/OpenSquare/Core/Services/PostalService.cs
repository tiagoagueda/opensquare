using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Services
{
    /// <summary>
    /// One place mail is delivered to in a month (issue #296): the homes at a
    /// spot and the firms there, with the post office whose round takes it.
    /// </summary>
    public struct MailStop
    {
        /// <summary><see cref="ServiceSite.KeyOf"/> of the position.</summary>
        public long Key;
        public float X;
        public float Z;

        /// <summary>Letters and parcels for the month.</summary>
        public int Items;

        /// <summary>The post office serving it (<see cref="ServiceCoverageMap.ServedBy"/>), 0 for none.</summary>
        public int Office;
    }

    /// <summary>
    /// A delivery round (a postman's beat): a set of stops one van takes out
    /// every day from its post office. Planned at the start of each month
    /// (<see cref="PostalRules.Plan"/>), due once a day; a van takes the walkers of
    /// several (<see cref="PostCall"/>) and parks at <see cref="X"/>, <see cref="Z"/> of
    /// one of them (the stop nearest the round's middle).
    /// </summary>
    public sealed class PostRound
    {
        public int Id;
        public int Office;
        public float X;
        public float Z;
        public int Stops;

        /// <summary>Items for the month, and for one day (rounded up).</summary>
        public int MonthlyItems;
        public int DailyItems;

        /// <summary>Time the van stands while the round is walked, movement-clock seconds.</summary>
        public int ServiceSeconds;
    }

    /// <summary>
    /// One van's run (issue #1862): some rounds' days of mail, walked at the same time by
    /// as many of the office's people. What <see cref="PostalLedger.ReleaseDay"/> sends out.
    /// </summary>
    public struct PostCall
    {
        public int Office;

        /// <summary>The round it parks at, in the place of all of them.</summary>
        public int Round;
        public float X;
        public float Z;
        public int ServiceSeconds;

        /// <summary>Rounds' days of mail it takes out, and their items.</summary>
        public int Rounds;
        public int Items;

        /// <summary>The vans it stands for: the pace's, or more for mail held since a faster one.</summary>
        public int Weight;
    }

    /// <summary>The post's fixed numbers and its pure rules (docs/design/SERVICES.md, "Post").</summary>
    public static class PostalRules
    {
        /// <summary>The service category of post offices and sorting centres (and the ruleset's <c>services</c> entry).</summary>
        public const string Category = "post";

        /// <summary>The effect post offices have on the homes they serve, 0 to 100 points.</summary>
        public const string Effect = "post";

        /// <summary>The handler key of the daily round calls.</summary>
        public const string RoundKind = "post.round";

        /// <summary>Letters and parcels a household receives a month.</summary>
        public const int ItemsPerHouseholdMonth = 25;

        /// <summary>Items a firm receives a month per worker, and at least <see cref="ItemsPerFirmMonth"/>.</summary>
        public const int ItemsPerWorkerMonth = 20;
        public const int ItemsPerFirmMonth = 30;

        /// <summary>A round takes at most this many stops, and this many items a day.</summary>
        public const int MaxStopsPerRound = 40;
        public const int MaxDailyItemsPerRound = 600;

        /// <summary>Time on site: a base plus each stop, at most <see cref="MaxRoundSeconds"/> (movement clock).</summary>
        public const int BaseRoundSeconds = 120;
        public const int SecondsPerStop = 15;
        public const int MaxRoundSeconds = 1800;

        /// <summary>Rounds' days of mail one van takes out with their walkers; a call that stands for several vans, that many times as many.</summary>
        public const int RoundsPerVan = 10;

        /// <summary>A van call gives up after this long on the movement clock: an hour at any pace, so that a day passing in seconds is no reason to give up.</summary>
        public const ulong CallExpiresTicks = 3600UL * SimConstants.TicksPerSecond;

        /// <summary>Mail sorted outside the city (no sorting centre, or too little room) arrives on time this per cent of the time.</summary>
        public const int RegionalOnTimePercent = 60;

        /// <summary>Share of the post score, times reliability, added to quality of life.</summary>
        public const int QualityWeightPercent = 5;

        /// <summary>Items a month for <paramref name="households"/> households.</summary>
        public static int HouseholdItems(int households) => Math.Max(0, households) * ItemsPerHouseholdMonth;

        /// <summary>Items a month for a firm of <paramref name="workers"/> workers.</summary>
        public static int FirmItems(int workers) => Math.Max(ItemsPerFirmMonth, Math.Max(0, workers) * ItemsPerWorkerMonth);

        /// <summary>The share of the month's mail sorted in the city's own sorting centres, basis points.</summary>
        public static int SortedShareBp(long capacity, long items)
        {
            if (items <= 0) return capacity > 0 ? EconomyMath.BasisPoints : 0;
            return (int)Math.Min(EconomyMath.BasisPoints, EconomyMath.MulDiv(Math.Max(0, capacity), EconomyMath.BasisPoints, items));
        }

        /// <summary>
        /// Reliability of a post office's deliveries over a month, basis points:
        /// the items delivered on the day, of those due, with mail sorted out of
        /// town counting at <see cref="RegionalOnTimePercent"/>. Full when nothing was due.
        /// </summary>
        public static int ReliabilityBp(long due, long delivered, int sortedShareBp)
        {
            if (due <= 0) return EconomyMath.BasisPoints;
            int sorted = Math.Max(0, Math.Min(EconomyMath.BasisPoints, sortedShareBp));
            long weightBp = sorted + (long)(EconomyMath.BasisPoints - sorted) * RegionalOnTimePercent / 100;
            long onTime = EconomyMath.MulDiv(Math.Min(due, Math.Max(0, delivered)), weightBp, EconomyMath.BasisPoints);
            return (int)Math.Min(EconomyMath.BasisPoints, EconomyMath.MulDiv(onTime, EconomyMath.BasisPoints, due));
        }

        /// <summary>Points of quality of life from the post at a home: its post score times the office's reliability, times <see cref="QualityWeightPercent"/>.</summary>
        public static int QualityBonus(int postScore, int reliabilityBp) =>
            (int)(Math.Max(0, Math.Min(100, postScore)) * (long)Math.Max(0, Math.Min(EconomyMath.BasisPoints, reliabilityBp))
                  * QualityWeightPercent / (100L * EconomyMath.BasisPoints));

        /// <summary>
        /// The month's rounds: each office's stops, swept round it by bearing
        /// (then distance, then key), cut into rounds of at most
        /// <see cref="MaxStopsPerRound"/> stops and <see cref="MaxDailyItemsPerRound"/>
        /// items a day. Stops without an office or without mail are left out.
        /// Deterministic: offices by id, fixed orders, integer amounts.
        /// </summary>
        public static List<PostRound> Plan(IReadOnlyList<MailStop> stops, IReadOnlyList<ServicePoint> offices, int daysInMonth, ref int nextRoundId)
        {
            int days = Math.Max(1, daysInMonth);
            var rounds = new List<PostRound>();
            var byOffice = new SortedDictionary<int, List<MailStop>>();
            foreach (MailStop s in stops)
            {
                if (s.Office == 0 || s.Items <= 0) continue;
                if (!byOffice.TryGetValue(s.Office, out List<MailStop> list)) byOffice[s.Office] = list = new List<MailStop>();
                list.Add(s);
            }

            var where = new Dictionary<int, ServicePoint>();
            foreach (ServicePoint p in offices) where[p.Id] = p;
            foreach (KeyValuePair<int, List<MailStop>> e in byOffice)
            {
                if (!where.TryGetValue(e.Key, out ServicePoint office)) continue;
                List<MailStop> list = e.Value;
                list.Sort((a, b) =>
                {
                    int c = Bearing(office, a).CompareTo(Bearing(office, b));
                    if (c != 0) return c;
                    c = Distance2(office, a).CompareTo(Distance2(office, b));
                    return c != 0 ? c : a.Key.CompareTo(b.Key);
                });

                int start = 0, daily = 0;
                for (int i = 0; i < list.Count; i++)
                {
                    int d = Daily(list[i].Items, days);
                    if (i > start && (i - start >= MaxStopsPerRound || daily + d > MaxDailyItemsPerRound))
                    {
                        rounds.Add(Round(list, start, i, e.Key, days, nextRoundId++));
                        start = i;
                        daily = 0;
                    }

                    daily += d;
                }

                if (start < list.Count) rounds.Add(Round(list, start, list.Count, e.Key, days, nextRoundId++));
            }

            return rounds;
        }

        static int Daily(int items, int days) => (int)((items + (long)days - 1) / days);

        static PostRound Round(List<MailStop> list, int from, int to, int office, int days, int id)
        {
            double sx = 0, sz = 0;
            long items = 0;
            for (int i = from; i < to; i++)
            {
                sx += list[i].X;
                sz += list[i].Z;
                items += list[i].Items;
            }

            int n = to - from;
            double cx = sx / n, cz = sz / n;
            int park = from;
            double best = double.MaxValue;
            for (int i = from; i < to; i++)
            {
                double dx = list[i].X - cx, dz = list[i].Z - cz, d = dx * dx + dz * dz;
                if (d < best)
                {
                    best = d;
                    park = i;
                }
            }

            int monthly = (int)Math.Min(int.MaxValue, items);
            return new PostRound
            {
                Id = id,
                Office = office,
                X = list[park].X,
                Z = list[park].Z,
                Stops = n,
                MonthlyItems = monthly,
                DailyItems = Daily(monthly, days),
                ServiceSeconds = Math.Min(MaxRoundSeconds, BaseRoundSeconds + n * SecondsPerStop),
            };
        }

        /// <summary>A bearing round the office in [0, 4) without trigonometry (the "diamond angle"), so the sweep is the same everywhere.</summary>
        static double Bearing(in ServicePoint office, in MailStop s)
        {
            double dx = s.X - (double)office.X, dz = s.Z - (double)office.Z;
            double sum = Math.Abs(dx) + Math.Abs(dz);
            if (sum == 0) return 0;
            double p = dz / sum;
            if (dx >= 0) return dz >= 0 ? p : 4 + p;
            return 2 - p;
        }

        static double Distance2(in ServicePoint office, in MailStop s)
        {
            double dx = s.X - (double)office.X, dz = s.Z - (double)office.Z;
            return dx * dx + dz * dz;
        }
    }

    /// <summary>
    /// The post's state (issue #296): this month's rounds, the mail waiting for a van and
    /// the calls out, mail due and delivered per post office, last month's reliability
    /// per office, and the totals. Pure and saved (<see cref="Write"/>); the
    /// simulation (<c>Simulation/Services/PostalSystem.cs</c>) feeds it.
    /// </summary>
    public sealed class PostalLedger
    {
        /// <summary>Format of <see cref="Write"/>; 1 is the first, 2 calls of several rounds and the mail waiting for a van (issue #1862).</summary>
        public const int SaveVersion = 2;

        /// <summary>A call out: the office, and the rounds' days of mail and items it carries.</summary>
        struct Out
        {
            public int Office;
            public int Rounds;
            public int Items;
        }

        /// <summary>An office's mail not sent out yet.</summary>
        sealed class Waiting
        {
            public int Rounds;
            public long Items;

            /// <summary>Days it has been held for a van to come free.</summary>
            public int Days;

            /// <summary>Id of the last round a call parked at: the next call takes the ones after it.</summary>
            public int Last;

            /// <summary>
            /// The most vans a call stood for since some of it was held: after a change to a
            /// slower pace, what piled up while days passed in seconds is still carried by as many.
            /// </summary>
            public int Weight;
        }

        readonly SortedDictionary<int, PostRound> m_Rounds = new SortedDictionary<int, PostRound>();
        readonly SortedDictionary<long, Out> m_Jobs = new SortedDictionary<long, Out>();
        readonly SortedDictionary<int, Waiting> m_Waiting = new SortedDictionary<int, Waiting>();
        readonly SortedDictionary<int, long[]> m_Month = new SortedDictionary<int, long[]>(); // office: due, delivered
        readonly SortedDictionary<int, int> m_Reliability = new SortedDictionary<int, int>();

        public int NextRoundId = 1;

        /// <summary>This month's mail: all of it, the part no post office serves, and the share sorted in the city (bp).</summary>
        public long MailThisMonth { get; private set; }
        public long UnservedThisMonth { get; private set; }
        public int SortedShareBp { get; private set; }

        /// <summary>Totals since the game started: items due on rounds that ended, delivered, and rounds that did not get out in time.</summary>
        public long TotalDue { get; private set; }
        public long TotalDelivered { get; private set; }
        public int RoundsMissed { get; private set; }

        public IEnumerable<PostRound> Rounds => m_Rounds.Values;
        public int RoundCount => m_Rounds.Count;

        /// <summary>The calls out now (waiting, or a van on the round), in job order.</summary>
        public IEnumerable<long> OpenJobs => m_Jobs.Keys;

        /// <summary>The office a call out carries mail for, or 0.</summary>
        public int OfficeOf(long job) => m_Jobs.TryGetValue(job, out Out o) ? o.Office : 0;

        /// <summary>A post office's reliability over last month, basis points; full for an office with no month behind it.</summary>
        public int ReliabilityBp(int office) => m_Reliability.TryGetValue(office, out int bp) ? bp : EconomyMath.BasisPoints;

        /// <summary>Rounds' days of mail at an office waiting for a van.</summary>
        public int RoundsWaiting(int office) => m_Waiting.TryGetValue(office, out Waiting w) ? w.Rounds : 0;

        /// <summary>
        /// Items due and delivered so far this month at an office, counted when their van
        /// is done or gives up: mail out at the end of a month counts in the next.
        /// </summary>
        public long DueThisMonth(int office) => m_Month.TryGetValue(office, out long[] m) ? m[0] : 0;
        public long DeliveredThisMonth(int office) => m_Month.TryGetValue(office, out long[] m) ? m[1] : 0;

        /// <summary>
        /// Ends the month and starts the next: every office's reliability is
        /// worked out from the month gone (with the sorting share it had; an office
        /// none of whose vans came back keeps the one it had), the rounds are replaced, and
        /// the totals of the new month set. Vans out go on (issue #1862: a month can be
        /// shorter than a round): returns the calls to cancel, now none.
        /// </summary>
        public List<long> StartMonth(List<PostRound> rounds, long mail, long unserved, int sortedShareBp)
        {
            foreach (KeyValuePair<int, long[]> e in m_Month)
            {
                m_Reliability[e.Key] = PostalRules.ReliabilityBp(e.Value[0], e.Value[1], SortedShareBp);
            }

            var offices = new HashSet<int>();
            m_Rounds.Clear();
            foreach (PostRound r in rounds ?? new List<PostRound>())
            {
                m_Rounds[r.Id] = r;
                offices.Add(r.Office);
            }

            // Offices with no rounds and nothing done last month are closed: forgotten.
            foreach (int office in new List<int>(m_Reliability.Keys))
            {
                if (!offices.Contains(office) && !m_Month.ContainsKey(office)) m_Reliability.Remove(office);
            }

            m_Month.Clear();
            MailThisMonth = Math.Max(0, mail);
            UnservedThisMonth = Math.Max(0, unserved);
            SortedShareBp = Math.Max(0, Math.Min(EconomyMath.BasisPoints, sortedShareBp));
            return new List<long>();
        }

        /// <summary>
        /// Today's vans (issue #1862). Each round's day of mail is added to what waits at its
        /// office; the vans free there (<paramref name="free"/>: by office id, less the calls
        /// already waiting for one) share it, up to <see cref="PostalRules.RoundsPerVan"/> rounds
        /// a van, times <paramref name="weight"/>, the vans each call stands for (<see cref="PostCall.Weight"/>:
        /// the most since any of it was held, so a slower pace does not lose what waited at a faster one). With none free
        /// the mail is held for them until there is a full call's worth or it is that many
        /// days old, then called for. An office without vans (<paramref name="fleet"/>) calls at
        /// once: another's may come. Returns the calls to make, by office, each to be noted with <see cref="Released"/>.
        /// </summary>
        public List<PostCall> ReleaseDay(int weight, Func<int, int> fleet, Func<int, int> free)
        {
            int w = Math.Max(1, weight);
            var byOffice = new SortedDictionary<int, List<PostRound>>();
            foreach (PostRound r in m_Rounds.Values)
            {
                if (!byOffice.TryGetValue(r.Office, out List<PostRound> list)) byOffice[r.Office] = list = new List<PostRound>();
                list.Add(r);
                if (!m_Waiting.TryGetValue(r.Office, out Waiting wait)) m_Waiting[r.Office] = wait = new Waiting();
                wait.Weight = wait.Rounds > 0 ? Math.Max(w, wait.Weight) : w;
                wait.Rounds++;
                wait.Items += r.DailyItems;
            }

            var send = new List<PostCall>();
            foreach (int office in new List<int>(m_Waiting.Keys))
            {
                Waiting wait = m_Waiting[office];
                if (!byOffice.TryGetValue(office, out List<PostRound> rounds))
                {
                    // Closed, or nobody left to serve: what waited there is never delivered.
                    Book(new Out { Office = office, Rounds = wait.Rounds, Items = (int)Math.Min(int.MaxValue, wait.Items) }, false);
                    m_Waiting.Remove(office);
                    continue;
                }

                wait.Days++;
                int most = PostalRules.RoundsPerVan * wait.Weight;
                int vans = Math.Max(0, free(office));
                int full = (wait.Rounds + most - 1) / most;
                int calls;
                if (vans > 0) calls = Math.Max(full, Math.Min(vans, wait.Rounds));
                else if (wait.Days >= w || fleet(office) <= 0) calls = full;
                else calls = wait.Rounds / most;
                for (int k = 0; k < calls && wait.Rounds > 0; k++)
                {
                    // An even share of what is left; full ones while the rest goes on being held.
                    int take = calls < full ? most : (wait.Rounds + calls - k - 1) / (calls - k);
                    long items = wait.Items * take / wait.Rounds;
                    int at = rounds.FindIndex(r => r.Id > wait.Last);
                    PostRound park = rounds[at < 0 ? 0 : at];
                    int from = at < 0 ? 0 : at;
                    wait.Last = rounds[(int)((from + (long)take - 1) % rounds.Count)].Id;
                    wait.Rounds -= take;
                    wait.Items -= items;
                    send.Add(new PostCall
                    {
                        Office = office,
                        Round = park.Id,
                        X = park.X,
                        Z = park.Z,
                        ServiceSeconds = park.ServiceSeconds,
                        Rounds = take,
                        Items = (int)Math.Min(int.MaxValue, items),
                        Weight = wait.Weight,
                    });
                }

                if (calls > 0) wait.Days = 0;
            }

            return send;
        }

        /// <summary>A van's call was made: <paramref name="job"/> answers it.</summary>
        public void Released(in PostCall call, long job) => m_Jobs[job] = new Out { Office = call.Office, Rounds = call.Rounds, Items = call.Items };

        /// <summary>No van can be called at all: the mail of these calls is due and not delivered.</summary>
        public void Missed(in PostCall call) => Book(new Out { Office = call.Office, Rounds = call.Rounds, Items = call.Items }, false);

        /// <summary>A van finished its rounds: their mail is delivered. False for a call this ledger does not know.</summary>
        public bool Delivered(long job)
        {
            if (!m_Jobs.TryGetValue(job, out Out o)) return false;
            m_Jobs.Remove(job);
            Book(o, true);
            return true;
        }

        /// <summary>A van's call ended without the work (no van, expired, cancelled).</summary>
        public void Failed(long job)
        {
            if (!m_Jobs.TryGetValue(job, out Out o)) return;
            m_Jobs.Remove(job);
            Book(o, false);
        }

        void Book(in Out o, bool delivered)
        {
            if (o.Rounds <= 0 && o.Items <= 0) return;
            long[] month = Month(o.Office);
            month[0] += o.Items;
            TotalDue += o.Items;
            if (delivered)
            {
                month[1] += o.Items;
                TotalDelivered += o.Items;
            }
            else
            {
                RoundsMissed += o.Rounds;
            }
        }

        long[] Month(int office)
        {
            if (!m_Month.TryGetValue(office, out long[] m)) m_Month[office] = m = new long[2];
            return m;
        }

        public void Write(BinaryWriter w)
        {
            w.Write(NextRoundId);
            w.Write(MailThisMonth);
            w.Write(UnservedThisMonth);
            w.Write(SortedShareBp);
            w.Write(TotalDue);
            w.Write(TotalDelivered);
            w.Write(RoundsMissed);

            w.Write(m_Rounds.Count);
            foreach (PostRound r in m_Rounds.Values)
            {
                w.Write(r.Id);
                w.Write(r.Office);
                w.Write(r.X);
                w.Write(r.Z);
                w.Write(r.Stops);
                w.Write(r.MonthlyItems);
                w.Write(r.DailyItems);
                w.Write(r.ServiceSeconds);
            }

            w.Write(m_Jobs.Count);
            foreach (KeyValuePair<long, Out> e in m_Jobs)
            {
                w.Write(e.Key);
                w.Write(e.Value.Office);
                w.Write(e.Value.Rounds);
                w.Write(e.Value.Items);
            }

            w.Write(m_Waiting.Count);
            foreach (KeyValuePair<int, Waiting> e in m_Waiting)
            {
                w.Write(e.Key);
                w.Write(e.Value.Rounds);
                w.Write(e.Value.Items);
                w.Write(e.Value.Days);
                w.Write(e.Value.Last);
                w.Write(e.Value.Weight);
            }

            w.Write(m_Month.Count);
            foreach (KeyValuePair<int, long[]> e in m_Month)
            {
                w.Write(e.Key);
                w.Write(e.Value[0]);
                w.Write(e.Value[1]);
            }

            w.Write(m_Reliability.Count);
            foreach (KeyValuePair<int, int> e in m_Reliability)
            {
                w.Write(e.Key);
                w.Write(e.Value);
            }
        }

        public static PostalLedger Read(BinaryReader r, int version = SaveVersion)
        {
            var l = new PostalLedger
            {
                NextRoundId = r.ReadInt32(),
                MailThisMonth = r.ReadInt64(),
                UnservedThisMonth = r.ReadInt64(),
                SortedShareBp = r.ReadInt32(),
                TotalDue = r.ReadInt64(),
                TotalDelivered = r.ReadInt64(),
                RoundsMissed = r.ReadInt32(),
            };

            int rounds = r.ReadInt32();
            for (int i = 0; i < rounds; i++)
            {
                var p = new PostRound
                {
                    Id = r.ReadInt32(),
                    Office = r.ReadInt32(),
                    X = r.ReadSingle(),
                    Z = r.ReadSingle(),
                    Stops = r.ReadInt32(),
                    MonthlyItems = r.ReadInt32(),
                    DailyItems = r.ReadInt32(),
                    ServiceSeconds = r.ReadInt32(),
                };
                l.m_Rounds[p.Id] = p;
            }

            int jobs = r.ReadInt32();
            for (int i = 0; i < jobs; i++)
            {
                long job = r.ReadInt64();
                if (version < 2)
                {
                    // One round a call.
                    if (l.m_Rounds.TryGetValue(r.ReadInt32(), out PostRound of)) l.m_Jobs[job] = new Out { Office = of.Office, Rounds = 1, Items = of.DailyItems };
                    continue;
                }

                l.m_Jobs[job] = new Out { Office = r.ReadInt32(), Rounds = r.ReadInt32(), Items = r.ReadInt32() };
            }

            int waiting = version >= 2 ? r.ReadInt32() : 0;
            for (int i = 0; i < waiting; i++)
            {
                int office = r.ReadInt32();
                l.m_Waiting[office] = new Waiting { Rounds = r.ReadInt32(), Items = r.ReadInt64(), Days = r.ReadInt32(), Last = r.ReadInt32(), Weight = r.ReadInt32() };
            }

            int months = r.ReadInt32();
            for (int i = 0; i < months; i++)
            {
                int office = r.ReadInt32();
                l.m_Month[office] = new[] { r.ReadInt64(), r.ReadInt64() };
            }

            int rel = r.ReadInt32();
            for (int i = 0; i < rel; i++)
            {
                int office = r.ReadInt32();
                l.m_Reliability[office] = r.ReadInt32();
            }

            if (version < 2)
            {
                // The mail out was counted as due when it left; now it is when its van is done.
                foreach (Out o in l.m_Jobs.Values)
                {
                    long[] month = l.Month(o.Office);
                    month[0] = Math.Max(0, month[0] - o.Items);
                    l.TotalDue = Math.Max(0, l.TotalDue - o.Items);
                }
            }

            return l;
        }
    }
}
