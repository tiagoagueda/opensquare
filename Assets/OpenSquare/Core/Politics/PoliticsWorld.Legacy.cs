using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Politics
{
    public sealed partial class PoliticsWorld
    {
        /// <summary>The most finished terms kept; the oldest go first.</summary>
        public const int MaxTerms = 200;

        /// <summary>The bytes of one saved term: two days, four figures and two counts, and how it ended.</summary>
        const int TermBytes = 2 * sizeof(long) + 6 * sizeof(int) + 1;

        readonly List<TermRecord> m_Terms = new List<TermRecord>();

        // The term under way (issue #656) and what the opposition has done in it (issue #764).
        long m_TermStartDay = TermRecord.UnknownDay;
        long m_TermApprovalSum;
        int m_TermApprovalSamples;
        int m_TermBestApprovalBp = -1;
        int m_TermPetitions;

        /// <summary>The finished terms, oldest first.</summary>
        public IReadOnlyList<TermRecord> FinishedTerms => m_Terms;

        /// <summary>The term under way as it stands today.</summary>
        public TermRecord CurrentTerm() => TermNow(TermEnd.Ongoing);

        /// <summary>Every term, oldest first, the one under way last.</summary>
        public List<TermRecord> LegacyTerms()
        {
            var all = new List<TermRecord>(m_Terms);
            if (Started) all.Add(CurrentTerm());
            return all;
        }

        /// <summary>One monthly reading of approval for the term under way.</summary>
        void SampleTerm()
        {
            if (Electorate.Electors <= 0) return;
            m_TermApprovalSum += ApprovalBp;
            m_TermApprovalSamples++;
            m_TermBestApprovalBp = Math.Max(m_TermBestApprovalBp, ApprovalBp);
        }

        TermRecord TermNow(TermEnd how)
        {
            bool electors = Electorate.Electors > 0;
            var term = new TermRecord
            {
                StartDay = m_TermStartDay,
                EndDay = Day,
                PartyId = MayorPartyId,
                ApprovalBp = m_TermApprovalSamples > 0 ? (int)(m_TermApprovalSum / m_TermApprovalSamples) : electors ? ApprovalBp : -1,
                BestApprovalBp = m_TermApprovalSamples > 0 ? m_TermBestApprovalBp : electors ? ApprovalBp : -1,
                EndApprovalBp = electors ? ApprovalBp : -1,
                How = how,
            };
            CountPromises(term);
            return term;
        }

        void CountPromises(TermRecord term)
        {
            term.Kept = term.Broken = 0;
            foreach (Promise p in m_Promises)
            {
                if (p.PartyId != term.PartyId || p.SettledDay > term.EndDay
                    || (term.StartDay != TermRecord.UnknownDay && p.SettledDay <= term.StartDay))
                {
                    continue;
                }

                if (p.Status == PromiseStatus.Kept) term.Kept++;
                else if (p.Status == PromiseStatus.Broken) term.Broken++;
            }
        }

        /// <summary>The office changes hands, or an election gives a new mandate: the term is put on record and another starts.</summary>
        void CloseTerm(TermEnd how)
        {
            AddTerm(TermNow(how));
            StartTerm(Day);
        }

        void AddTerm(TermRecord term)
        {
            m_Terms.Add(term);
            if (m_Terms.Count > MaxTerms) m_Terms.RemoveAt(0);
        }

        void StartTerm(long day)
        {
            m_TermStartDay = day;
            m_TermApprovalSum = 0;
            m_TermApprovalSamples = 0;
            m_TermBestApprovalBp = -1;
            m_TermPetitions = 0;
        }

        /// <summary>
        /// The terms of a save from before they were recorded, worked out from
        /// its elections, promises and monthly polls. A change of mayor by a
        /// motion of no confidence is not in them and is left out.
        /// </summary>
        void RebuildTerms()
        {
            m_Terms.Clear();
            long from = TermRecord.UnknownDay;
            int party = PlayerPartyId; // the game starts with the player in office
            foreach (ElectionResult e in m_Elections)
            {
                var term = new TermRecord { StartDay = from, EndDay = e.Day, PartyId = party, How = TermEnd.Election };
                ReadPolls(term.StartDay, term.EndDay, out long sum, out int n, out int best, out int last);
                term.ApprovalBp = n > 0 ? (int)(sum / n) : -1;
                term.BestApprovalBp = best;
                term.EndApprovalBp = last;
                CountPromises(term);
                AddTerm(term);
                from = e.Day;
                party = e.MayorParty >= 0 && e.MayorParty < m_Parties.Count ? e.MayorParty : PlayerPartyId; // a damaged save names nobody
            }

            StartTerm(from);
            ReadPolls(from, long.MaxValue, out m_TermApprovalSum, out m_TermApprovalSamples, out m_TermBestApprovalBp, out _);
        }

        void ReadPolls(long from, long to, out long sum, out int count, out int best, out int last)
        {
            sum = 0;
            count = 0;
            best = last = -1;
            foreach (TopicPoll t in m_TopicPolls)
            {
                if ((from != TermRecord.UnknownDay && t.Day <= from) || t.Day > to) continue;
                sum += t.ApprovalBp;
                count++;
                best = Math.Max(best, t.ApprovalBp);
                last = t.ApprovalBp;
            }
        }

        internal void WriteLegacy(BinaryWriter o)
        {
            o.Write(true); // false in a save brought up from before terms were recorded
            o.Write(m_TermStartDay);
            o.Write(m_TermApprovalSum);
            o.Write(m_TermApprovalSamples);
            o.Write(m_TermBestApprovalBp);
            o.Write(m_TermPetitions);
            o.Write(m_Terms.Count);
            foreach (TermRecord t in m_Terms)
            {
                o.Write(t.StartDay);
                o.Write(t.EndDay);
                o.Write(t.PartyId);
                o.Write(t.ApprovalBp);
                o.Write(t.BestApprovalBp);
                o.Write(t.EndApprovalBp);
                o.Write(t.Kept);
                o.Write(t.Broken);
                o.Write((byte)t.How);
            }
        }

        void ReadLegacy(BinaryReader i)
        {
            if (!i.ReadBoolean())
            {
                RebuildTerms();
                return;
            }

            m_TermStartDay = i.ReadInt64();
            m_TermApprovalSum = i.ReadInt64();
            m_TermApprovalSamples = i.ReadInt32();
            m_TermBestApprovalBp = i.ReadInt32();
            m_TermPetitions = i.ReadInt32();
            if (m_TermApprovalSamples < 0 || m_TermPetitions < 0)
            {
                throw new InvalidDataException("politics save has a damaged term under way");
            }

            int count = BoundedRead.Count(i, TermBytes, MaxTerms, "the mayors' terms");
            m_Terms.Clear();
            for (int k = 0; k < count; k++)
            {
                var t = new TermRecord
                {
                    StartDay = i.ReadInt64(), EndDay = i.ReadInt64(), PartyId = i.ReadInt32(), ApprovalBp = i.ReadInt32(),
                    BestApprovalBp = i.ReadInt32(), EndApprovalBp = i.ReadInt32(), Kept = i.ReadInt32(), Broken = i.ReadInt32(),
                    How = (TermEnd)i.ReadByte(),
                };
                if (t.PartyId < 0 || t.PartyId >= m_Parties.Count || t.How > TermEnd.NoConfidence)
                {
                    throw new InvalidDataException("politics save has a damaged term");
                }

                m_Terms.Add(t);
            }
        }
    }
}
