using System;
using System.IO;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Politics.Policies;

namespace OpenSquare.Core.Politics
{
    /// <summary>
    /// A proposal's payload that sets one thing to a value (a tax, a fee, the
    /// budget shares, the fares, a policy in a place): while a proposal of the
    /// same party about the same thing is open, asking for another value
    /// changes that proposal instead of putting a second (issue #1791).
    /// </summary>
    public interface IProposalSubject
    {
        /// <summary>What it sets, the same whatever the value (<see cref="ProposalSubjects"/>).</summary>
        string ProposalSubject { get; }
    }

    /// <summary>The names of the things proposals set (<see cref="IProposalSubject"/>). Never saved: read again from the proposal.</summary>
    public static class ProposalSubjects
    {
        public const string Budget = "budget";
        public const string Fares = "fares";

        public static string Tax(string taxId) => "tax:" + taxId;
        public static string Fee(string feeId) => "fee:" + feeId;
        public static string Policy(string policyId, byte district) => "policy:" + policyId + ":" + district.ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>What a proposal sets, from its payload, or its effect when that could not be saved or read back; null when it is not of that sort (a loan, a road, a motion).</summary>
        public static string Of(in ProposalEffect effect, object payload)
        {
            if (payload is IProposalSubject s) return s.ProposalSubject;
            if (effect.Kind == null) return null;
            if (effect.Kind == Decisions.Budget) return Budget;
            if (effect.Target == null) return null;
            if (effect.Kind == Decisions.TaxRate) return Tax(effect.Target);
            if (effect.Kind == Decisions.Fees) return Fee(effect.Target);
            return effect.Kind == PolicyRequests.EffectKind && PolicyRequests.ParseEffectTarget(effect.Target, out _, out string id, out byte district)
                ? Policy(id, district)
                : null;
        }
    }

    public sealed partial class PoliticsWorld
    {
        /// <summary>The open proposal of <paramref name="party"/> that would set <paramref name="subject"/> (<see cref="ProposalSubjects"/>), or null.</summary>
        public Proposal PendingFor(string subject, int party)
        {
            if (subject == null) return null;
            Proposal found = null;
            foreach (Proposal p in m_Open.Values)
            {
                // The newest: one waiting out its challenge window may stand beside a later change.
                if (p.IsOpen && SameSponsor(p.SponsorParty, party) && (found == null || p.Id > found.Id) && ProposalSubjects.Of(p.Effect, p.Payload) == subject) found = p;
            }

            return found;
        }

        /// <summary>
        /// Takes back what <paramref name="party"/> asked for about a subject that is
        /// asked back to the value in force (issue #1791). False when nothing was open or it is already decided.
        /// </summary>
        public bool WithdrawPending(string subject, int party) => PendingFor(subject, party) is Proposal p && Withdraw(p.Id, party);

        /// <summary>The mayor's office and the mayor's party speak with one voice, as for withdrawing.</summary>
        bool SameSponsor(int a, int b) => a == b || (a < 0 && b == MayorPartyId) || (b < 0 && a == MayorPartyId);

        /// <summary>
        /// The open proposal <paramref name="r"/> repeats (<paramref name="same"/>: it asks for just that already)
        /// or changes (another value for the same thing, not decided yet), or null when it is a new one.
        /// </summary>
        Proposal OpenLike(in ProposalRequest r, out bool same)
        {
            same = false;
            string subject = ProposalSubjects.Of(r.Effect, r.Payload);
            if (subject != null)
            {
                Proposal pending = PendingFor(subject, r.SponsorParty);
                if (pending == null) return null;
                same = Repeats(r, pending);
                return same || pending.Stage < ProposalStage.ChallengeWindow ? pending : null;
            }

            if (r.Kind == null || r.Kind == Decisions.NoConfidence) return null;
            byte[] bytes = null;
            foreach (Proposal p in m_Open.Values)
            {
                if (!p.IsOpen || p.Kind != r.Kind || !SameSponsor(p.SponsorParty, r.SponsorParty)) continue;
                if (r.Payload is IProposalPayload asked)
                {
                    if (!(p.Payload is IProposalPayload open) || open.PayloadId != asked.PayloadId) continue;
                    if (!SameBytes(bytes ??= Bytes(asked), Bytes(open))) continue;
                }
                else if (r.Payload != null || p.Payload != null || r.Effect.Kind == null || !SameEffect(r.Effect, p.Effect))
                {
                    continue; // nothing that says what it does: never taken for a repeat
                }

                same = true;
                return p;
            }

            return null;
        }

        static bool Repeats(in ProposalRequest r, Proposal p)
        {
            if (r.Effect.Kind != null && p.Effect.Kind != null) return SameEffect(r.Effect, p.Effect);
            return r.Payload is IProposalPayload a && p.Payload is IProposalPayload b && a.PayloadId == b.PayloadId && SameBytes(Bytes(a), Bytes(b));
        }

        static bool SameEffect(in ProposalEffect a, in ProposalEffect b) => a.Kind == b.Kind && a.Target == b.Target && a.Value == b.Value;

        static byte[] Bytes(IProposalPayload payload)
        {
            using var bytes = new MemoryStream();
            using (var w = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true)) payload.WritePayload(w);
            return bytes.ToArray();
        }

        static bool SameBytes(byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b);

        /// <summary>
        /// Puts the changed proposal in the place of the open one: the same number and the signatures
        /// against it; its consultation, opinions and vote start again, since they were about another value.
        /// </summary>
        void TakePlaceOf(Proposal old, Proposal p)
        {
            p.Petition = old.Petition;
            p.DelayDays = old.DelayDays;
            p.GoesToReferendum = old.GoesToReferendum && p.Rule.ReferendumAllowed;
            old.Stage = ProposalStage.Withdrawn;
            old.SettledDay = Day;
            m_Proposals[m_Proposals.IndexOf(old)] = p;
            m_Open[p.Id] = p;
        }
    }
}
