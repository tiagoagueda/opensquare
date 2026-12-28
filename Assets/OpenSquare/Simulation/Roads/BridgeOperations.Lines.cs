using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Roads
{
    /// <summary>
    /// The utility lines a bridge carries under its deck (#1765, docs/ROADS.md "Utility lines on bridges"): which a planned
    /// bridge may have, and laying a line over one that stands, or taking it out, which is works of days with one lane
    /// closed. As in a tunnel the lines are the utility modules of its segments, so they join their networks at the
    /// bridge's ends; one being laid is kept in the bridge's state (<see cref="BridgeCell.LinesPending"/>) until its works
    /// end. The rules are Core's: the lines, prices and days are a tunnel's (<see cref="BoreLines"/>), what a bridge may
    /// carry is <see cref="BridgeLines"/>.
    /// </summary>
    public static partial class BridgeOperations
    {
        // ------------------------------------------------------------------ what it carries

        /// <summary>
        /// The pieces of a bridge on the same deck as a segment: the structure's own, or a second deck it carries on that level
        /// and side. Each deck has lines of its own.
        /// </summary>
        public static List<Piece> DeckOf(EntityManager em, Bridge b, Entity segment)
        {
            int place = PlaceOf(em, segment);
            List<Piece> deck = b.Pieces.FindAll(p => PlaceOf(em, p.Segment) == place);
            return deck.Count > 0 ? deck : b.Pieces;
        }

        static int PlaceOf(EntityManager em, Entity segment)
        {
            if (!em.HasComponent<SharedStructure>(segment)) return -1;
            SharedStructure share = em.GetComponentData<SharedStructure>(segment);
            return (int)share.Level * 2 + (share.Offset < 0f ? 1 : 0);
        }

        /// <summary>The lines a deck carries: those under any of its segments.</summary>
        public static BoreLineSet LinesOf(IReadOnlyList<Piece> deck)
        {
            BoreLineSet lines = BoreLineSet.None;
            foreach (Piece p in deck) lines |= BoreLines.Of(p.Section);
            return lines;
        }

        /// <summary>The lines being laid over a deck: paid for, carrying nothing until their works end.</summary>
        public static BoreLineSet LinesBeingLaid(IReadOnlyList<Piece> deck)
        {
            BoreLineSet lines = BoreLineSet.None;
            foreach (Piece p in deck)
            {
                if (BridgeUpkeepSession.TryGet(p.Segment, out BridgeCell c)) lines |= c.LinesPending;
            }

            return lines;
        }

        /// <summary>Whole days until the lines being laid over a deck carry; 0 when none are.</summary>
        public static int LineDaysLeft(EntityManager em, IReadOnlyList<Piece> deck, long nowMs)
        {
            int left = 0;
            foreach (Piece p in deck)
            {
                if (em.HasComponent<RoadWorks>(p.Segment)) left = math.max(left, em.GetComponentData<RoadWorks>(p.Segment).DaysLeft(nowMs));
            }

            return left;
        }

        /// <summary>A deck of a standing bridge as a place for lines.</summary>
        public static BridgeLineSite LineSite(EntityManager em, IReadOnlyList<Piece> deck, Entity changed = default, CrossSection becomes = null)
        {
            var site = new BridgeLineSite();
            BridgeRules rules = BridgeRules.Current;
            foreach (Piece p in deck)
            {
                CrossSection section = becomes != null && p.Segment == changed ? becomes : p.Section;
                float length = em.GetComponentData<RoadSegment>(p.Segment).Length, width = section != null ? section.HalfWidth * 2f : p.Width;
                BridgeLoads loads = BridgeTraffic.Of(section);
                foreach (RoadBridgeSpan s in p.Spans) site.Add(s.Along(s.T0 * length, s.T1 * length), width, loads, rules);
            }

            return site;
        }

        // ------------------------------------------------------------------ refusals

        /// <summary>
        /// Why the bridges of a planned road or track cannot carry the lines of its cross-section. Each is judged from
        /// abutment to abutment, over the junctions on it, and one that goes on from a bridge that stands is as long as both.
        /// </summary>
        public static BridgeLineProblem LinesProblem(EntityManager em, RoadPlan plan, CrossSection section)
        {
            if (plan == null || section == null || section.Modules.Count == 0 || plan.Bridges.Count == 0) return BridgeLineProblem.None;
            BoreLineSet lines = BoreLines.Of(section);
            if (lines == BoreLineSet.None) return BridgeLineProblem.None;
            BridgeRules rules = BridgeRules.Current;
            BridgeLoads loads = BridgeTraffic.Of(section);
            const float near = 1f; // a metre short of the junction is still up to it
            var site = new BridgeLineSite();
            bool fromStart = false, runsOn = false;
            for (int i = 0; i < plan.Bridges.Count; i++)
            {
                BridgeDesign design = plan.Bridges[i];
                for (int k = 0; k < design.Structures.Count; k++)
                {
                    BridgeStructure one = design.Structures[k];
                    bool atStart = k == 0 && one.From <= near;
                    if (!(atStart && runsOn))
                    {
                        if (Judge(false) is BridgeLineProblem before && before != BridgeLineProblem.None) return before;
                        site = new BridgeLineSite();
                        fromStart = i == 0 && atStart;
                    }

                    foreach (BridgeSpan span in one.Spans) site.Add(span, section.HalfWidth * 2f, loads, rules);
                    runsOn = one.To >= design.RoadLength - near;
                }

                if (design.Structures.Count == 0) runsOn = false;
            }

            return Judge(runsOn);

            BridgeLineProblem Judge(bool toEnd)
            {
                BridgeLineProblem problem = BridgeLines.Problem(lines, site, rules);
                if (problem != BridgeLineProblem.Transmission || plan.Profile.Count == 0) return problem;
                if (fromStart) Join(plan.Profile[0]);
                if (toEnd) Join(plan.Profile[plan.Profile.Count - 1]);
                return BridgeLines.Problem(lines, site, rules);
            }

            void Join(float3 end)
            {
                if (!(Find(em, end, 2f, out Entity deck) is Bridge standing)) return;
                BridgeLineSite other = LineSite(em, DeckOf(em, standing, deck));
                site.Length += other.Length;
                site.LongestSpan = math.max(site.LongestSpan, other.LongestSpan);
            }
        }

        /// <summary>
        /// Why a bridge's segment cannot be rebuilt from one cross-section to another for the lines it carries or is to
        /// carry, translated, or null: a deck too narrow for them, or one of another kind. What it could not carry before
        /// either is left alone.
        /// </summary>
        public static string LinesRefusal(EntityManager em, Entity segment, CrossSection from, CrossSection to)
        {
            if (from == null || to == null || !IsBridged(em, segment)) return null;
            BoreLineSet has = BoreLines.Of(from), wanted = BoreLines.Of(to);
            if (BridgeUpkeepSession.TryGet(segment, out BridgeCell c)) (has, wanted) = (has | c.LinesPending, wanted | c.LinesPending);
            if (wanted == BoreLineSet.None || !(BridgeOf(em, segment) is Bridge b)) return null;
            List<Piece> deck = DeckOf(em, b, segment);
            BridgeLineProblem now = BridgeLines.Problem(wanted, LineSite(em, deck, segment, to));
            return now == BridgeLineProblem.None || BridgeLines.Problem(has, LineSite(em, deck, segment, from)) == now ? null : BridgeLines.Why(now);
        }

        /// <summary>Why another bridge cannot take the place of one that stands for the lines it carries, translated, or null.</summary>
        internal static string LinesRefusal(EntityManager em, Bridge b, RoadNetworkEditor.BridgeReplacement plan)
        {
            BoreLineSet lines = LinesOf(b.Pieces) | LinesBeingLaid(b.Pieces);
            if (lines == BoreLineSet.None) return null;
            var site = new BridgeLineSite();
            BridgeRules rules = BridgeRules.Current;
            foreach ((Entity segment, BridgePath _, BridgeDesign design) in plan.Designs)
            {
                Piece p = b.Pieces.Find(o => o.Segment == segment);
                foreach (BridgeStructure one in design.Structures)
                {
                    foreach (BridgeSpan span in one.Spans) site.Add(span, p.Width, BridgeTraffic.Of(p.Section), rules);
                }
            }

            BridgeLineProblem problem = BridgeLines.ProblemToKeep(lines, LineSite(em, b.Pieces), site, rules);
            // TRANSLATORS: After the reason why the bridge that is to replace another cannot carry a pipe or cable of the one that stands. On the bridge's card and in the console
            return problem == BridgeLineProblem.None ? null : BridgeLines.Why(problem, rules) + " " + Translations.T("Take the line out of this bridge first.");
        }

        /// <summary>
        /// Why a pipe or cable cannot be laid under, or taken out of, a segment with the utility tools, or null: on a bridge
        /// that is works which close a lane, ordered on the bridge's card.
        /// </summary>
        public static string LineToolRefusal(EntityManager em, Entity segment, in Core.Networks.UndergroundModule module) =>
            segment != Entity.Null && BoreLines.LineOf(module) != null && IsBridged(em, segment) ? BridgeLines.OnCard : null;

        /// <summary>A cross-section sent for a segment on a bridge with the bridge's lines left as they are (<see cref="Underground.TunnelOperationsSystem.KeepLines"/>); any other segment's as sent.</summary>
        public static CrossSection KeepLines(EntityManager em, Entity segment, CrossSection old, CrossSection sent, out bool changed)
        {
            changed = false;
            return IsBridged(em, segment) ? Underground.TunnelOperationsSystem.KeepLines(old, sent, out changed) : sent;
        }

        // ------------------------------------------------------------------ works

        /// <summary>Whether works on the lines of a deck leave lanes open: every piece has more than one to run on, and closes one.</summary>
        public static bool ClosesOneLane(IReadOnlyList<Piece> deck)
        {
            foreach (Piece p in deck)
            {
                if (p.Section == null || RoadWorksSystem.ClosedStrips(p.Section, new RoadWorks { Kind = RoadWorksKind.BridgeLines }) == null) return false;
            }

            return true;
        }

        /// <summary>
        /// What laying a line over a deck of a standing bridge costs, or taking it out, over the whole length of its segments,
        /// and the days of works it takes at the game's construction speed: a tunnel's (<see cref="BoreLines.ChangeCents"/>,
        /// <see cref="BoreLines.ChangeDays"/>). Returns why it cannot be, for the UI to translate or translated, or null.
        /// </summary>
        public static string PriceLine(EntityManager em, Bridge b, IReadOnlyList<Piece> deck, BoreLine line, bool on, out long cents, out int days)
        {
            cents = 0;
            days = 0;
            // TRANSLATORS: Why a utility line cannot be laid over a bridge: the game's data has no pipe or cable of that kind. On the bridge's card and in the console
            if (on && !BoreLines.Offered(line)) return Translations.Mark("No such pipe or cable can be laid in this game.");
            BridgeCell state = StateOf(b, Today(em));
            if (state.Works == BridgeWorksKind.Demolition || b.Pieces.Exists(p => ComingDown(em, p.Segment))) return Translations.Mark("This bridge is being taken down already.");
            if (b.Building) return Translations.Mark("This bridge is still being built.");
            if (WaitingAt(em, b) >= 0) return Translations.Mark("An order for this bridge begins tomorrow. Cancel it first.");
            foreach (Piece p in b.Pieces)
            {
                // Lines follow one another in one closure; any other works end first.
                if (em.HasComponent<RoadWorks>(p.Segment) && em.GetComponentData<RoadWorks>(p.Segment).Kind != RoadWorksKind.BridgeLines) return Translations.Mark("There are works on this bridge already.");
            }

            BoreLineSet pending = LinesBeingLaid(deck);
            if (pending.Has(line))
            {
                return on
                    // TRANSLATORS: Why a utility line is not laid over a bridge: works to lay it are under way. On the bridge's card and in the console
                    ? Translations.Mark("That line is being laid over the bridge already.")
                    // TRANSLATORS: Why a utility line cannot be taken out of a tunnel or off a bridge yet: works to lay it are under way. On its card and in the console
                    : Translations.Mark("That line is still being laid. Take it out when the works are done.");
            }

            BoreLineRules rules = TunnelRules.Current.Lines;
            if (on && BridgeLines.ProblemToAdd(LinesOf(deck) | pending, line, LineSite(em, deck)) is BridgeLineProblem problem && problem != BridgeLineProblem.None) return BridgeLines.Why(problem);
            bool any = false;
            double metres = 0.0;
            foreach (Piece p in deck)
            {
                if (p.Section == null || BoreLines.Of(p.Section).Has(line) == on) continue;
                // TRANSLATORS: Why a utility line cannot be laid over a bridge: the road or track on it is too narrow for one more line. On the bridge's card and in the console
                if (BoreLines.With(p.Section, line, on).Validate().Count > 0) return Translations.Mark("The road or track on the bridge has no place for that line.");
                float length = em.GetComponentData<RoadSegment>(p.Segment).Length;
                cents += BoreLines.ChangeCents(p.Section, line, on, length, rules);
                metres += length;
                any = true;
            }

            if (any)
            {
                days = ConstructionSpeeds.NowDays(BoreLines.ChangeDays(line, on, metres, rules));
                return null;
            }

            return on
                // TRANSLATORS: Why a utility line is not laid over a bridge: it runs over it already. On the bridge's card and in the console
                ? Translations.Mark("The bridge carries that line already.")
                // TRANSLATORS: Why a utility line is not taken off a bridge: none of that kind runs over it. On the bridge's card and in the console
                : Translations.Mark("The bridge does not carry that line.");
        }

        /// <summary>
        /// Lays the line over a deck, or takes it out, priced by <see cref="PriceLine"/>, which gave the
        /// <paramref name="days"/>; the caller paid, and commits the road network. One lane of the deck is closed for them
        /// (<see cref="RoadWorksRules.OneClosedLane"/>), all of it where it has one only; lines ordered one after another are
        /// laid one after another in one closure. A line being laid carries nothing until the works end
        /// (<see cref="FinishLines"/>), one taken out stops at once. Where works take no time it is done at once and nothing
        /// closes. Whether anything changed.
        /// </summary>
        public static bool SetLine(EntityManager em, IReadOnlyList<Piece> deck, BoreLine line, bool on, int days, TerraformContext context)
        {
            RoadWorksSystem.Schedule(em, context, days, out long nowMs, out int worksDays);
            long day = Today(em);
            int left = worksDays > 0 ? LineDaysLeft(em, deck, nowMs) : 0;
            bool any = false;
            foreach (Piece p in deck)
            {
                CrossSection section = SegmentCrossSection.Read(em, p.Segment);
                if (section == null || BoreLines.Of(section).Has(line) == on) continue;
                CrossSection with = BoreLines.With(section, line, on);
                if (with.Validate().Count > 0) continue;
                if (on && worksDays > 0)
                {
                    if (!BridgeUpkeepSession.TryGet(p.Segment, out BridgeCell c)) c = BridgeCell.New(day);
                    c.LinesPending = c.LinesPending.With(line);
                    BridgeUpkeepSession.Put(p.Segment, c);
                    any = true;
                }
                else
                {
                    any |= RoadNetworkEditor.SetCrossSection(em, p.Segment, with, context, out _, out _);
                }
            }

            if (!any || worksDays <= 0) return any;
            foreach (Piece p in deck)
            {
                if (!RoadWorksSystem.Start(em, p.Segment, RoadWorksKind.BridgeLines, left + worksDays, phased: true, context)) continue;
                if (!BridgeUpkeepSession.TryGet(p.Segment, out BridgeCell c)) c = BridgeCell.New(day);
                c.Works = BridgeWorksKind.Lines;
                BridgeUpkeepSession.Put(p.Segment, c);
            }

            BridgeUpkeepSession.Version++;
            return true;
        }

        /// <summary>
        /// Lays the lines whose works are over: on every segment with lines being laid and no works any more. They join the
        /// road's or track's own, and so their networks at the bridge's ends. One the road has no place for any more is left
        /// out. In persistent-id order, the same on every machine. Returns how many segments got their lines.
        /// </summary>
        public static int FinishLines(EntityManager em)
        {
            List<Entity> due = null;
            foreach (KeyValuePair<Entity, BridgeCell> kv in BridgeUpkeepSession.Cells)
            {
                if ((kv.Value.LinesPending != BoreLineSet.None || kv.Value.Works == BridgeWorksKind.Lines) && em.Exists(kv.Key) && !em.HasComponent<RoadWorks>(kv.Key))
                {
                    (due ??= new List<Entity>()).Add(kv.Key);
                }
            }

            if (due == null) return 0;
            due.Sort((a, b) => RoadNetworkEditor.CompareOrder(em, a, b));
            int done = 0;
            foreach (Entity e in due)
            {
                BridgeUpkeepSession.TryGet(e, out BridgeCell c);
                BoreLineSet lines = c.LinesPending;
                c.LinesPending = BoreLineSet.None;
                if (c.Works == BridgeWorksKind.Lines) c.Works = BridgeWorksKind.None;
                BridgeUpkeepSession.Put(e, c);
                CrossSection section = SegmentCrossSection.Read(em, e);
                if (lines == BoreLineSet.None || section == null) continue; // only a line taken out: its days are over
                bool laid = false;
                foreach (BoreLine line in BoreLines.In(lines))
                {
                    if (BoreLines.Of(section).Has(line)) continue;
                    CrossSection with = BoreLines.With(section, line, true);
                    if (with.Validate().Count > 0) continue;
                    section = with;
                    laid = true;
                }

                if (laid && RoadNetworkEditor.SetCrossSection(em, e, section, TerraformContext.Game, out _, out _)) done++;
            }

            BridgeUpkeepSession.Version++;
            return done;
        }

        // ------------------------------------------------------------------ what they carry

        /// <summary>
        /// Whether the lines over a segment's bridge carry nothing now: the bridge is down, not built yet, or being taken
        /// down or replaced. A span that opens, or a bridge closed to traffic, does not stop them: there they lie under the
        /// channel, or hang on.
        /// </summary>
        public static bool LinesCut(EntityManager em, Entity segment)
        {
            if (Disasters.DisasterDamage.IsCut(segment)) return true;
            if (!em.HasComponent<RoadWorks>(segment) || !IsBridged(em, segment)) return false;
            RoadWorksKind works = em.GetComponentData<RoadWorks>(segment).Kind;
            return works == RoadWorksKind.Construction || works == RoadWorksKind.BridgeReplacement || works == RoadWorksKind.BridgeDemolition;
        }

        /// <summary>
        /// Whether nothing taps the lines of a segment at a point: they hang under a deck there. The bridges of older saves
        /// keep the taps they had (<see cref="BridgeCell.Tapped"/>).
        /// </summary>
        public static bool NoTaps(EntityManager em, Entity segment, float t) =>
            OnSpan(em, segment, t) && !(BridgeUpkeepSession.TryGet(segment, out BridgeCell c) && c.Tapped);

        /// <summary>Whether a point along a segment is on a span, its lines under the deck and not in the ground.</summary>
        public static bool OnSpan(EntityManager em, Entity segment, float t)
        {
            if (!em.HasBuffer<RoadBridgeSpan>(segment)) return false;
            foreach (RoadBridgeSpan s in em.GetBuffer<RoadBridgeSpan>(segment, isReadOnly: true))
            {
                if (t >= s.T0 && t <= s.T1) return true;
            }

            return false;
        }

        /// <summary>The lines of a save this game knows.</summary>
        public static BoreLineSet Known(BoreLineSet saved)
        {
            BoreLineSet known = BoreLineSet.None;
            foreach (BoreLine line in BoreLines.In(saved)) known = known.With(line);
            return known;
        }
    }
}
