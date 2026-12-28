using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Politics
{
    /// <summary>One party's expected vote in a <see cref="VotePreview"/>.</summary>
    public struct PartyPreview
    {
        public int PartyId;
        public string Name;

        /// <summary>Its seats in the deciding body today (0 when nothing is voted by a body).</summary>
        public int Seats;
        public Vote Vote;
        public PartyBallot Ballot;
    }

    /// <summary>
    /// What would happen if a proposal were put today (issue #899), found without putting it: who lives within
    /// its neighbourhood, how they and the whole town stand, and how each party would vote on that count.
    /// </summary>
    public sealed class VotePreview
    {
        /// <summary>Who decides: the mayor alone, an elected body, a referendum or the state.</summary>
        public Approver DecidedBy;

        /// <summary>Households within the proposal's neighbourhood.</summary>
        public int NeighbourHouseholds;

        /// <summary>Of those, the households whose stance is against it.</summary>
        public int NeighbourHouseholdsAgainst;

        /// <summary>Electors in the neighbourhood and how many of them are against (<see cref="Proposal.LocalElectors"/>, <see cref="Proposal.LocalOpposed"/>).</summary>
        public long NeighbourElectors, NeighbourElectorsAgainst;

        /// <summary>Electors in the whole town for it and against it.</summary>
        public long TownFor, TownAgainst;

        /// <summary>The neighbours' opposition, 0 to 10 000.</summary>
        public int LocalOppositionBp;

        /// <summary>Where neighbouring households live (at most the cap asked for), and for each whether it is against.</summary>
        public readonly List<MapPoint> Homes = new List<MapPoint>();
        public readonly List<bool> HomeAgainst = new List<bool>();

        /// <summary>Every party's vote on today's count, in party order.</summary>
        public readonly List<PartyPreview> Parties = new List<PartyPreview>();

        /// <summary>Seats for, against and in all, when an elected body decides; otherwise 0.</summary>
        public int SeatsFor, SeatsAgainst, SeatsTotal;

        /// <summary>Whether the body, or the voters of a referendum, would pass it on today's count (only meaningful when <see cref="DecidedBy"/> is one of them).</summary>
        public bool WouldPass;
    }

    public sealed partial class PoliticsWorld
    {
        /// <summary>
        /// How <paramref name="r"/> would fare if it were submitted now, without submitting it or changing anything:
        /// the neighbourhood's households, the count for and against, and each party's vote on it. The parties'
        /// votes weigh the count as it stands (the decision later may differ as opinion moves and a petition grows).
        /// <paramref name="maxHomes"/> bounds the homes listed to be marked on the map.
        /// </summary>
        public VotePreview Preview(ProposalRequest r, int maxHomes = 500)
        {
            var p = new Proposal
            {
                Id = -1,
                Kind = r.Kind ?? Decisions.Works,
                Title = new LocalText(r.Title ?? r.Kind, r.TitleArgs ?? Array.Empty<object>()),
                CostCents = Math.Max(0, r.CostCents),
                HasLocation = r.HasLocation,
                Location = r.Location,
                RadiusM = Math.Max(0, r.RadiusM),
                Stance = r.Stance,
                Contested = r.Contested,
                SponsorParty = r.SponsorParty,
                SubmittedDay = Day,
            };
            if (r.LocalImpactBp != null) Array.Copy(r.LocalImpactBp, p.LocalImpactBp, Math.Min(Topics.Count, r.LocalImpactBp.Length));
            if (r.CityImpactBp != null) Array.Copy(r.CityImpactBp, p.CityImpactBp, Math.Min(Topics.Count, r.CityImpactBp.Length));
            p.Rule = m_Rules.ApprovalFor(p.Kind, p.CostCents);
            return Preview(p, maxHomes);
        }

        /// <summary>
        /// Whether <see cref="Submit"/> would enact <paramref name="r"/> at once, with no vote to forecast (issue #1791):
        /// the mayor's own decision, the state's while the player acts as the state, or anything ruled by decree.
        /// Keep it in step with <see cref="Submit"/>.
        /// </summary>
        public bool DecidedAtOnce(in ProposalRequest r)
        {
            string kind = r.Kind ?? Decisions.Works;
            if (kind == Decisions.NoConfidence) return false;
            ApprovalRule rule = m_Rules.ApprovalFor(kind, Math.Max(0, r.CostCents));
            bool players = r.SponsorParty < 0 || r.SponsorParty == PlayerPartyId;
            if (rule.By == Approver.State) return HeadActsAsState && players;
            if (RuleByDecree && players) return true;
            return rule.By == Approver.Mayor && rule.ConsultationDays == 0 && !rule.StateOpinion && !rule.RegionOpinion
                && (r.SponsorParty < 0 || r.SponsorParty == MayorPartyId);
        }

        /// <summary>How an open proposal would fare on today's count (issue #1791), counted on a copy: looking changes nothing. No homes are listed.</summary>
        public VotePreview Forecast(Proposal open)
        {
            var p = new Proposal
            {
                Id = open.Id,
                Kind = open.Kind,
                Title = open.Title,
                CostCents = open.CostCents,
                HasLocation = open.HasLocation,
                Location = open.Location,
                RadiusM = open.RadiusM,
                LocalImpactBp = open.LocalImpactBp,
                CityImpactBp = open.CityImpactBp,
                Stance = open.Stance,
                Contested = open.Contested,
                SponsorParty = open.SponsorParty,
                Rule = open.Rule,
                Stage = open.Stage,
                SubmittedDay = open.SubmittedDay,
                StageEndsDay = open.StageEndsDay,
                GoesToReferendum = open.GoesToReferendum,
                StateOpinion = open.StateOpinion,
                RegionOpinion = open.RegionOpinion,
                Petition = open.Petition,
                PlayerVote = open.PlayerVote,
            };
            return Preview(p, 0);
        }

        VotePreview Preview(Proposal p, int maxHomes)
        {
            Count(p);

            var preview = new VotePreview
            {
                DecidedBy = p.GoesToReferendum ? Approver.Referendum : p.Rule.By,
                NeighbourElectors = p.LocalElectors,
                NeighbourElectorsAgainst = p.LocalOpposed,
                TownFor = p.CityFor,
                TownAgainst = p.CityAgainst,
                LocalOppositionBp = p.LocalOppositionBp,
            };

            IReadOnlyList<VoterHousehold> voters = Electorate.Voters;
            IReadOnlyList<HouseholdOpinion> opinions = Electorate.Opinions;
            if (p.HasLocation && p.RadiusM > 0)
            {
                for (int i = 0; i < voters.Count; i++)
                {
                    VoterHousehold v = voters[i];
                    if (v.Home.DistanceTo(p.Location) >= p.RadiusM) continue;
                    bool against = Electorate.StatedStance(opinions[i], v, p) < -StanceThreshold; // as Count above has them, with their groups (issue #756)
                    preview.NeighbourHouseholds++;
                    if (against) preview.NeighbourHouseholdsAgainst++;
                    if (preview.Homes.Count < maxHomes)
                    {
                        preview.Homes.Add(v.Home);
                        preview.HomeAgainst.Add(against);
                    }
                }
            }

            string body = p.Rule.BodyId ?? m_Rules.MayorFrom;
            IReadOnlyList<int> seats = SeatsIn(body);
            foreach (Party party in m_Parties)
            {
                int s = preview.DecidedBy == Approver.Body && party.Id < seats.Count ? seats[party.Id] : 0;
                Vote vote = PartyVote(party, p, out PartyBallot ballot);
                ballot.Seats = s;
                preview.Parties.Add(new PartyPreview { PartyId = party.Id, Name = party.Name, Seats = s, Vote = vote, Ballot = ballot });
                preview.SeatsTotal += s;
                if (vote == Vote.For) preview.SeatsFor += s;
                else if (vote == Vote.Against) preview.SeatsAgainst += s;
            }

            preview.WouldPass = preview.DecidedBy == Approver.Referendum ? preview.TownFor > preview.TownAgainst : preview.DecidedBy == Approver.Body
                && Passes(p.Rule.Majority, new VoteRecord { For = preview.SeatsFor, Against = preview.SeatsAgainst, Total = preview.SeatsTotal });
            return preview;
        }
    }
}
