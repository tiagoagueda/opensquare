using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Politics
{
    // What was turned down stays down for a while (issue #1789): the same proposal by the same side waits as the ruleset
    // says (`proposals.retry_months`, longer after a referendum). Read from the settled proposals.
    public sealed partial class PoliticsWorld
    {
        /// <summary>
        /// The day a proposal may be put to a decision again, when the same one by the same side was turned down (or
        /// annulled by a court) not long ago; 0 when it may be now. What the mayor or the state's own hand decides
        /// alone at once never waits, nor does asking again for just what is already open (issue #1791). A change of an
        /// open proposal into something that waits, waits too.
        /// </summary>
        public long RetryDay(ProposalRequest r) => OpenLike(r, out bool same) != null && same ? 0 : RetryDay(Draft(r));

        long RetryDay(Proposal p)
        {
            if (DecidedAtOnce(p)) return 0;
            long until = 0;
            foreach (Proposal old in m_Proposals.Concat(m_SettledHistory))
            {
                if ((old.Stage != ProposalStage.Rejected && old.Stage != ProposalStage.StruckDown) || Side(old) != Side(p) || !SameMatter(old, p)) continue;
                bool people = old.Vote != null && old.Vote.Referendum && !old.Vote.Passed;
                int months = people ? m_Rules.ReferendumRetryMonths : m_Rules.RetryMonths;
                until = Math.Max(until, old.SettledDay + months * 365L / 12);
            }

            return until > Day ? until : 0;
        }

        int Side(Proposal p) => p.SponsorParty < 0 ? MayorPartyId : p.SponsorParty;

        /// <summary>
        /// The same proposal again: its kind and what it is about, whatever the exact figure (a tax raise refused is a
        /// tax raise refused), within reach of the same place for one that has a place. One that says what it is about
        /// (<see cref="ProposalMatter"/>) goes by that alone. One that asks for a quarter less money or more is a new offer.
        /// </summary>
        static bool SameMatter(Proposal old, Proposal p)
        {
            if (old.Kind != p.Kind) return false;
            if (p.CostCents > 0 && p.CostCents * 4 <= old.CostCents * 3) return false;
            if (old.Matter.Id != null || p.Matter.Id != null) return p.Matter.SameAs(old.Matter);
            if (old.Title.English != p.Title.English || old.HasLocation != p.HasLocation) return false;
            if (p.HasLocation && old.Location.DistanceTo(p.Location) >= Math.Max(100, Math.Max(old.RadiusM, p.RadiusM))) return false;
            if (p.Kind == Decisions.Loan) return true; // its target is only how long it runs
            if (old.Effect.Kind != p.Effect.Kind || old.Effect.Target != p.Effect.Target) return false;
            if (p.Kind == Decisions.Merger || p.Kind == Decisions.Annexation) return old.Effect.Value == p.Effect.Value; // which neighbour
            return p.Effect.Kind != null || Subject(old.Title) == Subject(p.Title);
        }

        /// <summary>The first name in a title ("Heavy industry", a station's name), untranslated; figures say nothing of what it is about.</summary>
        static string Subject(in LocalText title)
        {
            object first = title.Args == null || title.Args.Length == 0 ? null : title.Args[0];
            return first is LocalText t ? t.English : first as string;
        }

        // ------------------------------------------------------------------ saving

        /// <summary>Version 19: what each proposal that says it is about (<see cref="ProposalMatter"/>), by proposal id.</summary>
        internal void WriteMatters(BinaryWriter o)
        {
            List<Proposal> named = m_Proposals.Concat(m_SettledHistory).Where(p => p.Matter.Id != null).ToList();
            o.Write(named.Count);
            foreach (Proposal p in named)
            {
                o.Write(p.Id);
                o.Write(p.Matter.Id);
                WriteInts(o, p.Matter.Figures ?? Array.Empty<int>());
            }
        }

        void ReadMatters(BinaryReader i)
        {
            var byId = new Dictionary<int, Proposal>();
            foreach (Proposal p in m_Proposals.Concat(m_SettledHistory)) byId[p.Id] = p;
            int count = BoundedRead.Count(i, 4 + 1 + 4, byId.Count, "what the proposals are about");
            for (int k = 0; k < count; k++)
            {
                int id = i.ReadInt32();
                if (!byId.TryGetValue(id, out Proposal p)) throw new InvalidDataException($"politics save says what proposal {id} is about, which it does not have");
                p.Matter = new ProposalMatter { Id = i.ReadString(), Figures = ReadInts(i) };
            }
        }

        // ------------------------------------------------------------------ news

        /// <summary>Tells the player that a proposal has to wait, once a day for each.</summary>
        void TellRetry(Proposal p, long until)
        {
            if (p.SponsorParty != PlayerPartyId) return;
            const string Wait = "{0} was turned down not long ago: it can be put forward again in {1} days";
            for (int k = News.Items.Count - 1; k >= 0 && News.Items[k].Day == Day; k--)
            {
                NewsItem n = News.Items[k];
                if (n.Headline == Wait && n.Args.Length > 0 && n.Args[0] is LocalText t && t.English == p.Title.English && Subject(t) == Subject(p.Title)) return;
            }

            // TRANSLATORS: News: the player proposed again what the assembly, a referendum or a court turned down recently. {0} is the proposal's title; {1} is a number of days
            Publish(NewsKind.Vote, "{0} was turned down not long ago: it can be put forward again in {1} days", -1, 0, 1, args: new object[] { p.Title, until - Day });
        }
    }
}
