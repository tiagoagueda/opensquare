using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Politics
{
    /// <summary>The four ways back to the mayor's office (issue #764).</summary>
    public enum WinBackKind : byte
    {
        /// <summary>Lead the mayor's party in the polls.</summary>
        Polls,

        /// <summary>Start a petition against one of the mayor's proposals this term.</summary>
        Petition,

        /// <summary>Make every campaign promise when the campaign opens.</summary>
        Promises,

        /// <summary>Win the endorsement of an interest group.</summary>
        Endorsement,
    }

    /// <summary>One goal of the opposition and how far along it is.</summary>
    public readonly struct WinBackGoal
    {
        public readonly WinBackKind Kind;

        /// <summary>What there is and what it takes; for <see cref="WinBackKind.Polls"/> the two parties' shares in basis points.</summary>
        public readonly int Have, Need;

        public readonly bool Met;

        public WinBackGoal(WinBackKind kind, int have, int need, bool met)
        {
            Kind = kind;
            Have = have;
            Need = need;
            Met = met;
        }

        /// <summary>0 to 10 000; 10 000 only when met.</summary>
        public int ProgressBp => Met ? 10_000 : Need <= 0 ? 0 : (int)Math.Min(9_900, Have * 10_000L / Need);
    }

    public sealed partial class PoliticsWorld
    {
        /// <summary>
        /// The goals for winning the office back, while the player is in
        /// opposition; none in office. Reads only: nothing pays out, winning
        /// the election is the reward.
        /// </summary>
        public List<WinBackGoal> WinBackGoals()
        {
            var goals = new List<WinBackGoal>();
            if (!Started || PlayerIsMayor || MayorPartyId < 0 || MayorPartyId >= m_Parties.Count) return goals;

            long total = 0;
            foreach (long p in m_Poll) total += Math.Max(0, p);
            if (total > 0)
            {
                long mine = Math.Max(0, m_Poll[PlayerPartyId]), theirs = Math.Max(0, m_Poll[MayorPartyId]);
                goals.Add(new WinBackGoal(WinBackKind.Polls, (int)(mine * 10_000 / total), (int)(theirs * 10_000 / total), mine > theirs));
            }

            goals.Add(new WinBackGoal(WinBackKind.Petition, Math.Min(1, m_TermPetitions), 1, m_TermPetitions >= 1));

            int made = InCampaign ? CampaignPromisesMade(PlayerPartyId) : 0;
            goals.Add(new WinBackGoal(WinBackKind.Promises, made, MaxCampaignPromises, made >= MaxCampaignPromises));

            if (Groups.Count > 0)
            {
                int endorsing = 0;
                foreach (InterestGroup g in Groups)
                {
                    if (g.EndorsedParty == PlayerPartyId) endorsing++;
                }

                goals.Add(new WinBackGoal(WinBackKind.Endorsement, Math.Min(1, endorsing), 1, endorsing >= 1));
            }

            return goals;
        }
    }
}
