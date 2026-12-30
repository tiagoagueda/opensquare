using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// A neighbour's own figures, counted on its land by the full simulation
    /// once a month (issue #442): the households whose home lies on it, their
    /// people, work and income, and what they owe under the neighbour's own
    /// rates (<see cref="LocalTaxBill"/> of its budget). Whole numbers, saved.
    /// </summary>
    public sealed class MunicipalCensus
    {
        /// <summary>Calendar day of the count (days since 1 January 1970), 0 before the first.</summary>
        public long Day;
        public int Households;
        public int Residents;
        public int Adults;
        public int Workers;
        public int JobSeekers;
        public long MonthlyIncomeCents;

        /// <summary>Local taxes and fees the residents owe a month under the neighbour's own rates.</summary>
        public long LocalTaxCents;

        /// <summary>Job seekers among those in the labour market, in basis points (0 with nobody in it).</summary>
        public int UnemploymentRateBp => Workers + JobSeekers == 0 ? 0 : (int)((long)JobSeekers * 10_000 / (Workers + JobSeekers));

        public void Write(BinaryWriter o)
        {
            o.Write(Day);
            o.Write(Households);
            o.Write(Residents);
            o.Write(Adults);
            o.Write(Workers);
            o.Write(JobSeekers);
            o.Write(MonthlyIncomeCents);
            o.Write(LocalTaxCents);
        }

        public static MunicipalCensus Read(BinaryReader i)
        {
            var c = new MunicipalCensus
            {
                Day = i.ReadInt64(),
                Households = i.ReadInt32(),
                Residents = i.ReadInt32(),
                Adults = i.ReadInt32(),
                Workers = i.ReadInt32(),
                JobSeekers = i.ReadInt32(),
                MonthlyIncomeCents = i.ReadInt64(),
                LocalTaxCents = i.ReadInt64(),
            };
            if (c.Households < 0 || c.Residents < 0 || c.Adults < 0 || c.Workers < 0 || c.JobSeekers < 0)
            {
                throw new InvalidDataException("a neighbour's census has negative counts");
            }

            return c;
        }
    }

    /// <summary>
    /// The property tax on homes let or empty on a neighbour's land goes to
    /// that neighbour, at its own rate, as the residents' taxes do (issues
    /// #576 and #1781): the owner, who paid the governed municipality at month
    /// end, gets that back and is charged the neighbour's instead. Whole
    /// numbers, in the order the homes are given.
    /// </summary>
    public static class NeighbourLandlords
    {
        /// <summary>
        /// Settles the owners' accounts, and adds by neighbour what the governed municipality took
        /// from them (<paramref name="paidAtHome"/>, which it hands over) and what they owe there (<paramref name="owed"/>).
        /// </summary>
        /// <param name="charged">The homes as they were charged (<see cref="EconomyWorld.ChargedLetHomes"/>).</param>
        /// <param name="home">The governed municipality's bill of the month just closed.</param>
        /// <param name="neighbours">The bills of the neighbours with a budget of their own.</param>
        public static void Settle(IReadOnlyList<LetHomes> charged, IHomeOwners owners, LocalTaxBill home, IReadOnlyDictionary<byte, LocalTaxBill> neighbours,
            Func<MapPoint, byte> territoryAt, SortedDictionary<byte, long> paidAtHome, SortedDictionary<byte, long> owed)
        {
            if (charged == null || owners == null || home == null || territoryAt == null || neighbours.Count == 0) return;
            foreach (LetHomes let in charged)
            {
                byte at = territoryAt(let.Position);
                if (!neighbours.TryGetValue(at, out LocalTaxBill bill)) continue;
                long paid = home.OnLetHomes(let), own = bill.OnLetHomes(let);
                if (paid != own) owners.Charge(let.Id, own - paid);
                paidAtHome[at] = (paidAtHome.TryGetValue(at, out long sum) ? sum : 0) + paid;
                owed[at] = (owed.TryGetValue(at, out long due) ? due : 0) + own;
            }
        }
    }

    /// <summary>
    /// A voter directory that can give one municipality's households alone
    /// (issue #576): the people model's, which leaves the households of a
    /// neighbour governed by players out of the governed municipality's
    /// electorate and gives them to the neighbour's.
    /// </summary>
    public interface IMunicipalVoters
    {
        /// <summary>The households whose home lies on <paramref name="municipality"/>'s land, ordered by id.</summary>
        void GetVotersIn(byte municipality, List<VoterHousehold> into);
    }

    /// <summary>
    /// A neighbour's electorate (issue #442): the households of
    /// <paramref name="source"/> (the city's own voters, every household of the
    /// full simulation) whose home lies on its land, in id order.
    /// </summary>
    public sealed class TerritoryVoters : IVoterDirectory
    {
        readonly Func<IVoterDirectory> m_Source;
        readonly byte m_Municipality;
        readonly List<VoterHousehold> m_All = new List<VoterHousehold>();

        public TerritoryVoters(Func<IVoterDirectory> source, byte municipality)
        {
            m_Source = source ?? throw new ArgumentNullException(nameof(source));
            m_Municipality = municipality;
        }

        public void GetVoters(List<VoterHousehold> into)
        {
            into.Clear();
            IVoterDirectory source = m_Source();
            if (source is IMunicipalVoters municipal)
            {
                municipal.GetVotersIn(m_Municipality, into);
                return;
            }

            Func<MapPoint, byte> territory = GovernanceSession.TerritoryAt;
            if (source == null || territory == null)
            {
                return;
            }

            source.GetVoters(m_All);
            foreach (VoterHousehold h in m_All)
            {
                if (territory(h.Home) == m_Municipality) into.Add(h);
            }
        }
    }

    /// <summary>What a neighbour's politics reads of it (issue #442): its own budget and census.</summary>
    public sealed class NeighbourCity : ICityReadings
    {
        readonly byte m_Municipality;

        public NeighbourCity(byte municipality) => m_Municipality = municipality;

        MunicipalBudget Budget => GovernanceSession.BudgetOf(m_Municipality);

        public long MoneyCents => Budget?.BalanceCents ?? 0;
        public long DebtCents => Budget?.DebtCents ?? 0;
        public int UnemploymentRateBp => GovernanceSession.CensusOf(m_Municipality)?.UnemploymentRateBp ?? 700;
        public int TaxRateBp(string taxId) => Budget?.TaxRateBp(taxId) ?? 0;
    }
}
