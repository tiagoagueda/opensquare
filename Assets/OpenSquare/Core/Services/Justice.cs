using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Services
{
    /// <summary>
    /// The numbers of the justice model (issue #286, docs/design/SERVICES.md
    /// "Courts and prisons"). Constants for now; a ruleset could set them.
    /// </summary>
    public static class JusticeRules
    {
        /// <summary>Cases reaching the courts each month per 10 000 residents from the rest of the justice system (the state's police, complaints), whatever the city's own police do.</summary>
        public const int BaselineCasesPer10k = 3;

        /// <summary>
        /// Without a courthouse in the city, the district court elsewhere hears this many of the city's cases a month per 10 000 residents
        /// (at least one), and more when more wait (<see cref="StandInBacklogMonths"/>, issue #1867).
        /// </summary>
        public const int StandInCourtCasesPer10k = 4;

        /// <summary>The district court elsewhere hears at least one in this many of the cases waiting each month, so its backlog stays within the grace (issue #1867).</summary>
        public const int StandInBacklogMonths = 3;

        /// <summary>
        /// Deterrence points a city without a courthouse lacks: justice is far away (issue #1867). The same however many
        /// cases there are, so an arrest never costs deterrence.
        /// </summary>
        public const int NoCourtPenalty = 5;

        /// <summary>
        /// Without a prison in the city, the state's prisons elsewhere have this many places for it per 10 000 residents (at least ten),
        /// and as many more as it has prisoners (issue #1867).
        /// </summary>
        public const int StandInPrisonPlacesPer10k = 12;

        /// <summary>Per cent of the cases heard that end in a prison sentence; the rest are acquittals, fines and suspended sentences.</summary>
        public const int CustodialPercent = 20;

        /// <summary>Prison sentences, in months, and the per cent of custodial sentences of each length.</summary>
        public static readonly int[] SentenceMonths = { 6, 12, 24, 60 };

        public static readonly int[] SentencePercent = { 40, 30, 20, 10 };

        /// <summary>Prisons take prisoners up to this per cent of their places; beyond it a prison sentence is suspended.</summary>
        public const int MaxOccupancyPercent = 150;

        /// <summary>A backlog this many months long (in tenths) costs no deterrence.</summary>
        public const int BacklogGraceTenths = 30;

        /// <summary>Deterrence points lost per month of backlog beyond the grace.</summary>
        public const int BacklogPointsPerMonth = 6;

        public const int MaxBacklogPenalty = 50;

        /// <summary>Overcrowding costs one point per two per cent of occupancy over 100 %, so at most 25 at <see cref="MaxOccupancyPercent"/>.</summary>
        public const int MaxOvercrowdingPenalty = 25;

        /// <summary>Points lost when every prison sentence of the month was suspended for want of places.</summary>
        public const int MaxSuspendedPenalty = 25;
    }

    /// <summary>The courts' and prisons' capacity for one month: the city's buildings, or the state's stand-in elsewhere when it has none.</summary>
    public struct JusticeCapacity
    {
        /// <summary>Cases heard a month.</summary>
        public int CourtCases;

        /// <summary>Prison places.</summary>
        public int PrisonPlaces;

        /// <summary>No courthouse in the city: the district court elsewhere hears its cases.</summary>
        public bool CourtStandIn;

        /// <summary>No prison in the city: the state's prisons elsewhere hold its prisoners.</summary>
        public bool PrisonStandIn;

        /// <summary>
        /// The capacity of <paramref name="points"/>: every open court
        /// (<see cref="ServiceDemand.Cases"/>) and prison
        /// (<see cref="ServiceDemand.Inmates"/>) at its capacity times its
        /// staffing. A city with no building of a kind at all (open or
        /// closed) uses the stand-in; one whose buildings are closed or
        /// unstaffed has none.
        /// </summary>
        public static JusticeCapacity Of(ServiceRegistry registry, IReadOnlyList<ServicePoint> points, int residents)
        {
            var c = new JusticeCapacity();
            bool courts = false, prisons = false;
            foreach (ServicePoint p in points ?? Array.Empty<ServicePoint>())
            {
                ServiceType t = ServiceGrowth.Of(registry?.Find(p.TypeKey), p.Wings);
                if (t == null) continue;
                if (t.Demand == ServiceDemand.Cases)
                {
                    courts = true;
                    c.CourtCases += Room(t, p);
                }
                else if (t.Demand == ServiceDemand.Inmates)
                {
                    prisons = true;
                    c.PrisonPlaces += Room(t, p);
                }
            }

            long r = Math.Max(0, residents);
            if (!courts)
            {
                c.CourtStandIn = true;
                c.CourtCases = (int)Math.Max(1, r * JusticeRules.StandInCourtCasesPer10k / 10_000);
            }

            if (!prisons)
            {
                c.PrisonStandIn = true;
                c.PrisonPlaces = (int)Math.Max(10, r * JusticeRules.StandInPrisonPlacesPer10k / 10_000);
            }

            return c;
        }

        /// <summary>A building's room: its capacity times its staffing, nothing while closed.</summary>
        public static int Room(ServiceType type, in ServicePoint p) =>
            p.Open && type != null ? (int)((long)type.Capacity * Math.Max(0, Math.Min(10_000, p.StaffingBp)) / 10_000) : 0;
    }

    /// <summary>What the justice system did in the last month.</summary>
    public struct JusticeMonth
    {
        /// <summary>Cases filed, arrests among them.</summary>
        public int Filed;

        /// <summary>Cases heard, those heard elsewhere among them (<see cref="HeardElsewhere"/>).</summary>
        public int Heard;

        /// <summary>Of <see cref="Heard"/>, those the courts elsewhere heard: all without a courthouse, else the arrests the city's own had no room for.</summary>
        public int HeardElsewhere;

        /// <summary>Prison sentences handed down.</summary>
        public int Sentenced;

        /// <summary>Of <see cref="Sentenced"/>, those suspended because the prisons were full.</summary>
        public int Suspended;

        public int Released;
        public int CourtCases;
        public int PrisonPlaces;
        public bool CourtStandIn;
        public bool PrisonStandIn;
    }

    /// <summary>
    /// The path from arrest to sentence (issue #286), city-wide and
    /// deterministic: cases are filed (<see cref="FileCases"/>: a baseline from the
    /// rest of the justice system, and crimes brought to court, #287) into the courts' backlog; each month the
    /// courts hear as many as their capacity allows, a share of them end in
    /// prison sentences of fixed lengths, and the prisons take the convicts
    /// up to <see cref="JusticeRules.MaxOccupancyPercent"/> of their places
    /// (beyond it the sentence is suspended). A long backlog, overcrowded
    /// prisons and suspended sentences lower <see cref="Deterrence"/>, which
    /// crime reads. Prisoners are counts, not people taken out of households.
    ///
    /// The arrests of the city's police (<see cref="FileArrests"/>, #285) never
    /// wait and never lower deterrence (issue #1867): the city's courts and
    /// prisons take them with the room the other cases leave, the state's
    /// elsewhere take the rest. Otherwise police that do their work would
    /// raise crime in the whole city. So the two are reckoned apart, remainders included.
    /// Integer arithmetic with carried remainders, so the same everywhere.
    /// </summary>
    public sealed class JusticeLedger
    {
        /// <summary>Months run so far: release dates count from it.</summary>
        public int Month { get; private set; }

        /// <summary>Cases waiting to be heard (not the month's arrests, which do not wait).</summary>
        public int Backlog { get; private set; }

        /// <summary>Prisoners serving sentences now, in the city and elsewhere.</summary>
        public int Inmates => m_Cases.Inmates + m_Arrests.Inmates;

        /// <summary>
        /// 0 to 100: how sure and swift punishment is. 100 when cases are heard
        /// within three months in the city, the prisons are within their places and no
        /// sentence is suspended; crime (#287) treats 100 as the norm and
        /// lower values as more crime. Recomputed every month.
        /// </summary>
        public int Deterrence { get; private set; } = 100;

        /// <summary>The last month, for the UI and advisors.</summary>
        public JusticeMonth Last;

        public long TotalFiled { get; private set; }
        public long TotalHeard { get; private set; }
        public long TotalImprisoned { get; private set; }
        public long TotalSuspended { get; private set; }

        int m_FiledThisMonth;
        int m_ArrestsThisMonth;
        int m_BaselineCarry;

        // The convicts of the cases that wait their turn, and of the arrests: apart, so arrests change nothing for the others.
        readonly Convicts m_Cases = new Convicts();
        readonly Convicts m_Arrests = new Convicts();

        /// <summary>Convicts on their way through the prisons, with the remainders of their sentences.</summary>
        sealed class Convicts
        {
            public int Inmates;
            public int CustodyCarry;

            /// <summary>What each length of <see cref="JusticeRules.SentenceMonths"/> is owed, hundredths of a sentence; they add up to nothing.</summary>
            public readonly int[] LengthCarry = new int[JusticeRules.SentenceMonths.Length];

            // Release month -> prisoners released then. Sorted, so saves and releases go in order.
            public readonly SortedDictionary<int, int> Releases = new SortedDictionary<int, int>();

            /// <summary>Prison sentences among <paramref name="heard"/> cases, the remainder carried.</summary>
            public int Sentence(int heard)
            {
                long custody = (long)heard * JusticeRules.CustodialPercent + CustodyCarry;
                CustodyCarry = (int)(custody % 100);
                return (int)(custody / 100);
            }

            /// <summary>Frees those whose sentence is over by <paramref name="month"/>.</summary>
            public int Release(int month)
            {
                int released = 0;
                while (Releases.Count > 0)
                {
                    int first = FirstKey();
                    if (first > month) break;
                    released += Releases[first];
                    Releases.Remove(first);
                }

                Inmates -= released;
                return released;
            }

            /// <summary>
            /// Takes in <paramref name="count"/>, each length its share of them: whole hundreds at once, the rest one by one to the
            /// length owed most (the shorter of equals), what is owed carried to the next month (issue #1867).
            /// </summary>
            public void Admit(int count, int month)
            {
                if (count <= 0) return;
                int[] shares = JusticeRules.SentencePercent;
                var given = new int[shares.Length];
                for (int i = 0; i < shares.Length; i++) given[i] = count / 100 * shares[i];
                for (int k = count % 100; k > 0; k--)
                {
                    int most = 0;
                    for (int i = 0; i < shares.Length; i++)
                    {
                        LengthCarry[i] += shares[i];
                        if (LengthCarry[i] > LengthCarry[most]) most = i;
                    }

                    LengthCarry[most] -= 100;
                    given[most]++;
                }

                for (int i = 0; i < given.Length; i++)
                {
                    if (given[i] <= 0) continue;
                    int release = month + JusticeRules.SentenceMonths[i];
                    Releases[release] = (Releases.TryGetValue(release, out int had) ? had : 0) + given[i];
                }

                Inmates += count;
            }

            int FirstKey()
            {
                foreach (int k in Releases.Keys) return k;
                return int.MaxValue;
            }

            public void WriteReleases(BinaryWriter w)
            {
                w.Write(Releases.Count);
                foreach (KeyValuePair<int, int> kv in Releases)
                {
                    w.Write(kv.Key);
                    w.Write(kv.Value);
                }
            }

            public void ReadReleases(BinaryReader r)
            {
                int n = r.ReadInt32();
                if (n < 0 || n > 1_000_000) throw new InvalidDataException("justice: bad release count");
                for (int i = 0; i < n; i++)
                {
                    int month = r.ReadInt32();
                    Releases[month] = r.ReadInt32();
                }
            }

            public void WriteLengths(BinaryWriter w)
            {
                w.Write(LengthCarry.Length);
                foreach (int c in LengthCarry) w.Write(c);
            }

            public void ReadLengths(BinaryReader r)
            {
                int n = r.ReadInt32();
                if (n < 0 || n > 100) throw new InvalidDataException("justice: bad sentence count");
                for (int i = 0; i < n; i++)
                {
                    int c = r.ReadInt32();
                    if (n == LengthCarry.Length) LengthCarry[i] = Math.Max(-100, Math.Min(100, c));
                }
            }
        }

        /// <summary>Changes whenever cases are filed or a month is run.</summary>
        public int Version { get; private set; }

        /// <summary>
        /// Files <paramref name="cases"/> cases with the courts, to wait their
        /// turn: crime (#287) or a mod for offences brought to court. Arrests go
        /// through <see cref="FileArrests"/>. Negative counts are ignored.
        /// </summary>
        public void FileCases(int cases)
        {
            if (cases <= 0) return;
            Backlog = (int)Math.Min(int.MaxValue, (long)Backlog + cases);
            m_FiledThisMonth = (int)Math.Min(int.MaxValue, (long)m_FiledThisMonth + cases);
            TotalFiled += cases;
            Version++;
        }

        /// <summary>
        /// Files the cases of <paramref name="arrests"/> arrests by the city's police (#285): heard this month, in the
        /// city's courts as far as the other cases leave room, else elsewhere (issue #1867). Negative counts are ignored.
        /// </summary>
        public void FileArrests(int arrests)
        {
            if (arrests <= 0) return;
            m_ArrestsThisMonth = (int)Math.Min(int.MaxValue, (long)m_ArrestsThisMonth + arrests);
            TotalFiled += arrests;
            Version++;
        }

        /// <summary>The backlog in months of the courts' capacity, in tenths (999 when the courts hear nothing).</summary>
        public int BacklogMonthsTenths => BacklogTenths(Backlog, Last.CourtCases);

        /// <summary>
        /// Prisoners in the city's own prisons: all but the arrested ones its places have no room for, who are held elsewhere
        /// (as all are without a prison).
        /// </summary>
        public int HeldHere => Last.PrisonStandIn ? 0 : m_Cases.Inmates + Math.Min(m_Arrests.Inmates, Math.Max(0, Last.PrisonPlaces - m_Cases.Inmates));

        /// <summary>Prisoners over places, per cent, in the city's prisons (without one, in those elsewhere).</summary>
        public int OccupancyPercent => Occupancy(Last.PrisonStandIn ? Inmates : HeldHere, Last.PrisonPlaces);

        /// <summary>
        /// One month of justice: the baseline cases are filed, the courts hear
        /// what they can, prisoners whose sentence is over go free, the new
        /// convicts go to prison while there is room, and deterrence is reckoned.
        /// Without a courthouse or a prison those elsewhere take whatever there is.
        /// </summary>
        public JusticeMonth RunMonth(JusticeCapacity capacity, int residents)
        {
            long baseline = (long)Math.Max(0, residents) * JusticeRules.BaselineCasesPer10k + m_BaselineCarry;
            m_BaselineCarry = (int)(baseline % 10_000);
            FileCases((int)(baseline / 10_000));

            int arrests = m_ArrestsThisMonth;
            int court = Math.Max(0, capacity.CourtCases);
            if (capacity.CourtStandIn) court = Math.Max(court, (int)(((long)Backlog + JusticeRules.StandInBacklogMonths - 1) / JusticeRules.StandInBacklogMonths));
            var m = new JusticeMonth
            {
                Filed = (int)Math.Min(int.MaxValue, (long)m_FiledThisMonth + arrests),
                CourtCases = court,
                PrisonPlaces = Math.Max(0, capacity.PrisonPlaces),
                CourtStandIn = capacity.CourtStandIn,
                PrisonStandIn = capacity.PrisonStandIn,
            };
            m_FiledThisMonth = 0;
            m_ArrestsThisMonth = 0;

            int heard = Math.Min(Backlog, court);
            Backlog -= heard;
            m.Heard = (int)Math.Min(int.MaxValue, (long)heard + arrests);
            m.HeardElsewhere = capacity.CourtStandIn ? m.Heard : Math.Max(0, arrests - (court - heard));
            TotalHeard += m.Heard;

            int sentenced = m_Cases.Sentence(heard), arrested = m_Arrests.Sentence(arrests);
            m.Sentenced = sentenced + arrested;
            m.Released = m_Cases.Release(Month) + m_Arrests.Release(Month);

            long room = capacity.PrisonStandIn ? long.MaxValue : (long)m.PrisonPlaces * JusticeRules.MaxOccupancyPercent / 100 - m_Cases.Inmates;
            int admitted = (int)Math.Max(0, Math.Min(sentenced, room));
            m.Suspended = sentenced - admitted;
            m_Cases.Admit(admitted, Month);
            m_Arrests.Admit(arrested, Month);
            TotalImprisoned += admitted + arrested;
            TotalSuspended += m.Suspended;
            if (capacity.PrisonStandIn) m.PrisonPlaces = Math.Max(m.PrisonPlaces, Inmates);

            // Of the cases that wait their turn only: an arrest costs no deterrence.
            int deterrence = DeterrenceOf(Backlog, court, m_Cases.Inmates, m.PrisonPlaces, sentenced, m.Suspended);
            Deterrence = Math.Max(0, deterrence - (capacity.CourtStandIn ? JusticeRules.NoCourtPenalty : 0));
            Last = m;
            Month++;
            Version++;
            return m;
        }

        /// <summary>The backlog in tenths of months of capacity.</summary>
        public static int BacklogTenths(int backlog, int casesPerMonth)
        {
            if (backlog <= 0) return 0;
            if (casesPerMonth <= 0) return 999;
            return (int)Math.Min(999, (long)backlog * 10 / casesPerMonth);
        }

        public static int Occupancy(int inmates, int places)
        {
            if (inmates <= 0) return 0;
            if (places <= 0) return 999;
            return (int)Math.Min(999, (long)inmates * 100 / places);
        }

        /// <summary>Deterrence, 0 to 100, from the backlog, the prisons' occupancy and the share of prison sentences suspended.</summary>
        public static int DeterrenceOf(int backlog, int casesPerMonth, int inmates, int places, int sentenced, int suspended)
        {
            int tenths = BacklogTenths(backlog, casesPerMonth);
            int backlogPenalty = Math.Min(JusticeRules.MaxBacklogPenalty,
                Math.Max(0, (tenths - JusticeRules.BacklogGraceTenths) * JusticeRules.BacklogPointsPerMonth / 10));
            int crowdPenalty = Math.Min(JusticeRules.MaxOvercrowdingPenalty, Math.Max(0, (Occupancy(inmates, places) - 100) / 2));
            int suspendedPenalty = sentenced > 0 ? (int)((long)Math.Max(0, suspended) * JusticeRules.MaxSuspendedPenalty / sentenced) : 0;
            return Math.Max(0, 100 - backlogPenalty - crowdPenalty - suspendedPenalty);
        }

        /// <summary>
        /// Shares <paramref name="total"/> out between buildings by their room,
        /// proportionally, the remainder one each to the first in order (for
        /// the buildings' <c>Load</c>: cases heard, prisoners held).
        /// </summary>
        public static int[] ShareOut(int total, IReadOnlyList<int> rooms)
        {
            var shares = new int[rooms.Count];
            long sum = 0;
            foreach (int r in rooms) sum += Math.Max(0, r);
            if (total <= 0 || sum <= 0) return shares;
            int given = 0;
            for (int i = 0; i < rooms.Count; i++)
            {
                shares[i] = (int)((long)total * Math.Max(0, rooms[i]) / sum);
                given += shares[i];
            }

            for (int i = 0; given < total && rooms.Count > 0; i = (i + 1) % rooms.Count)
            {
                if (rooms[i] <= 0) continue;
                shares[i]++;
                given++;
            }

            return shares;
        }

        /// <summary>Format of <see cref="Write"/>; 1 is the first, 2 arrests apart from the cases that wait, and the remainders of the sentences' lengths (issue #1867).</summary>
        public const int SaveVersion = 2;

        public void Write(BinaryWriter w)
        {
            w.Write(SaveVersion);
            w.Write(Month);
            w.Write(Backlog);
            w.Write(m_Cases.Inmates);
            w.Write(Deterrence);
            w.Write(m_FiledThisMonth);
            w.Write(m_BaselineCarry);
            w.Write(m_Cases.CustodyCarry);
            w.Write(TotalFiled);
            w.Write(TotalHeard);
            w.Write(TotalImprisoned);
            w.Write(TotalSuspended);
            w.Write(Last.Filed);
            w.Write(Last.Heard);
            w.Write(Last.Sentenced);
            w.Write(Last.Suspended);
            w.Write(Last.Released);
            w.Write(Last.CourtCases);
            w.Write(Last.PrisonPlaces);
            w.Write(Last.CourtStandIn);
            w.Write(Last.PrisonStandIn);
            m_Cases.WriteReleases(w);

            // Version 2.
            m_Cases.WriteLengths(w);
            w.Write(Last.HeardElsewhere);
            w.Write(m_ArrestsThisMonth);
            w.Write(m_Arrests.Inmates);
            w.Write(m_Arrests.CustodyCarry);
            m_Arrests.WriteLengths(w);
            m_Arrests.WriteReleases(w);
        }

        public static JusticeLedger Read(BinaryReader r)
        {
            int version = r.ReadInt32();
            if (version < 1 || version > SaveVersion) throw new InvalidDataException($"justice: unknown version {version}");
            var j = new JusticeLedger();
            j.Month = r.ReadInt32();
            j.Backlog = r.ReadInt32();
            j.m_Cases.Inmates = r.ReadInt32();
            j.Deterrence = r.ReadInt32();
            j.m_FiledThisMonth = r.ReadInt32();
            j.m_BaselineCarry = r.ReadInt32();
            j.m_Cases.CustodyCarry = r.ReadInt32();
            j.TotalFiled = r.ReadInt64();
            j.TotalHeard = r.ReadInt64();
            j.TotalImprisoned = r.ReadInt64();
            j.TotalSuspended = r.ReadInt64();
            j.Last = new JusticeMonth
            {
                Filed = r.ReadInt32(),
                Heard = r.ReadInt32(),
                Sentenced = r.ReadInt32(),
                Suspended = r.ReadInt32(),
                Released = r.ReadInt32(),
                CourtCases = r.ReadInt32(),
                PrisonPlaces = r.ReadInt32(),
                CourtStandIn = r.ReadBoolean(),
                PrisonStandIn = r.ReadBoolean(),
            };
            j.m_Cases.ReadReleases(r);
            if (version < 2)
            {
                // Arrests and other cases were one: they all wait their turn.
                j.Last.HeardElsewhere = j.Last.CourtStandIn ? j.Last.Heard : 0;
                return j;
            }

            j.m_Cases.ReadLengths(r);
            j.Last.HeardElsewhere = r.ReadInt32();
            j.m_ArrestsThisMonth = r.ReadInt32();
            j.m_Arrests.Inmates = r.ReadInt32();
            j.m_Arrests.CustodyCarry = r.ReadInt32();
            j.m_Arrests.ReadLengths(r);
            j.m_Arrests.ReadReleases(r);
            return j;
        }
    }
}
