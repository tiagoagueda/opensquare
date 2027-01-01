using System.IO;
using OpenSquare.Core;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Sky;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Sets how many ploughs and gritters the city keeps for the winter
    /// (<see cref="WinterServiceLevel"/>): a service level, so it needs the
    /// <see cref="Permissions.ServicesLevel"/> permission. The fleet's monthly
    /// cost follows from the next tick (<see cref="RoadSnowSystem"/>). Where
    /// the ruleset wants a vote on service levels it becomes a proposal first,
    /// as <see cref="SetServiceLevelCommand"/> does (issue #1796).
    /// </summary>
    public sealed class SetWinterServiceCommand : ISimCommand, IGovernedCommand, IProposalPayload, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): its proposal, when it goes to politics, is their party's (issue #546).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly WinterServiceLevel Level;

        /// <summary>Already approved (by politics), or made in the scenario editor: apply without asking.</summary>
        [Net.RulesOnly] public readonly bool Approved;

        /// <summary>Politics took it as a proposal, or is deciding an earlier one: nothing changed.</summary>
        public bool Proposed { get; private set; }

        public SetWinterServiceCommand(WinterServiceLevel level) : this(level, GameSession.IsScenarioEditor)
        {
        }

        public SetWinterServiceCommand(WinterServiceLevel level, bool approved)
        {
            Level = level > WinterServiceLevel.Full ? WinterServiceLevel.Full : level;
            Approved = approved;
        }

        public string Permission => Permissions.ServicesLevel;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!Approved && Level != RoadSnowSession.Level && PoliticsSession.Current != null)
            {
                if (PoliticalGate.ServiceLevelPending(PlayerRequests.WinterService))
                {
                    Proposed = true;
                    return;
                }

                if (!PoliticalGate.WinterService(this, RoadSnowSession.Level, out Proposal answer))
                {
                    Proposed = PoliticsSession.StandsProposed(answer, out string why);
                    PoliticalGate.TellTurnedDown(entityManager, Issuer, NotificationArea.Finance, "finance", why);
                    return;
                }
            }

            RoadSnowSession.Level = Level;
        }

        public SetWinterServiceCommand AsApproved() => new SetWinterServiceCommand(Level, approved: true) { Issuer = Issuer };

        // Kept in saved games while its proposal is open (PoliticalGate.WinterService).
        public string PayloadId => "services.winter";

        public void WritePayload(BinaryWriter o)
        {
            o.Write((byte)Level);
            o.Write(Approved);
        }

        [ProposalPayloadReader("services.winter")]
        static SetWinterServiceCommand ReadPayload(BinaryReader i) => new SetWinterServiceCommand((WinterServiceLevel)i.ReadByte(), i.ReadBoolean());
    }
}
