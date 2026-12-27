using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// The utility lines a tunnel carries (#1745, docs/TUNNELS.md "Services"): what a planned tunnel may carry, and laying a
    /// line in, or taking it out of, one that stands, which is works that close it for days. The lines are the utility
    /// modules of its segments, so a tunnel carries what the road or track in it has under it; a line being laid is kept
    /// on them (<see cref="RoadTunnel.LinesPending"/>) until its works end. The rules are Core's (<see cref="BoreLines"/>).
    /// </summary>
    public partial class TunnelOperationsSystem
    {
        /// <summary>
        /// Why the tunnels of a planned road or track cannot carry the lines of its cross-section, in English for the UI
        /// to translate, or null: no room in the bores, or a line that may not lie beside the traffic and has no place
        /// apart from it (a service bore, a gallery, or the trench under a sidewalk the tunnel keeps).
        /// </summary>
        public static string LinesRefusal(RoadPlan plan, CrossSection section)
        {
            if (plan == null || section == null || section.Modules.Count == 0 || plan.TunnelStretches.Count == 0) return null;
            BoreLineSet lines = BoreLines.Of(section);
            if (lines == BoreLineSet.None) return null;
            BoreLineRules rules = TunnelRules.Current.Lines;
            foreach (RoadPlan.TunnelStretch stretch in plan.TunnelStretches)
            {
                if (stretch.Run.Length <= 0.0) continue;
                if (BoreLines.Refusal(lines, UndergroundTunnels.LineSite(section, stretch.Run.Sidewalks, stretch.Run.Section), rules) is string why) return why;
            }

            return null;
        }

        /// <summary>
        /// Why a standing tunnel's segment cannot take the lines a rebuilt cross-section adds, or null. What it carries
        /// already stays, whatever the rules say now.
        /// </summary>
        public static string LinesRefusal(EntityManager em, Entity segment, CrossSection old, CrossSection becomes)
        {
            if (old == null || becomes == null || !UndergroundTunnels.IsInTunnel(em, segment)) return null;
            BoreLineSet has = BoreLines.Of(old), wanted = BoreLines.Of(becomes);
            if ((wanted & ~has) == 0) return null;
            Tunnel t = TunnelOf(em, segment);
            if (t == null) return null;
            BoreLineSite site = LineSite(em, t);
            BoreLineRules rules = TunnelRules.Current.Lines;
            // What is being laid through the tunnel has its room already.
            BoreLineSet carried = (has & wanted) | LinesBeingLaid(em, t);
            foreach (BoreLine line in BoreLines.In(wanted & ~has))
            {
                if (BoreLines.RefusalToAdd(carried, line, site, rules) is string why) return why;
                carried = carried.With(line);
            }

            return null;
        }

        /// <summary>
        /// The whole tunnel as a place for lines: what runs in it, its bores, and its sidewalks where it is a road's
        /// tunnel dug wider for them from end to end. A line runs the whole tunnel, so the narrowest sidewalks of its
        /// segments decide what lies under them, and a segment without any leaves the tunnel without a trench.
        /// </summary>
        public static BoreLineSite LineSite(EntityManager em, Tunnel t)
        {
            Tunnel whole = t.Whole ?? t;
            var site = new BoreLineSite { Use = whole.Use, Bores = BoresOf(whole) };
            float wide = float.MaxValue, narrow = float.MaxValue;
            foreach (Entity e in whole.Segments)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                BoreLineSite here = UndergroundTunnels.LineSite(section, how.Sidewalks, Bores(section, how, whole.Length));
                // Whichever way a segment was drawn: its wider side with the others' wider sides.
                wide = Math.Min(wide, Math.Max(here.SidewalkLeft, here.SidewalkRight));
                narrow = Math.Min(narrow, Math.Min(here.SidewalkLeft, here.SidewalkRight));
            }

            if (whole.Segments.Count > 0) (site.SidewalkLeft, site.SidewalkRight) = (wide, narrow);
            return site;
        }

        /// <summary>
        /// The lines of a tunnel that lie in the trenches under its sidewalks (<see cref="BoreLines.UnderSidewalk"/>),
        /// those being laid there too.
        /// </summary>
        public static BoreLineSet LinesUnderSidewalk(EntityManager em, Tunnel t)
        {
            BoreLineSet carried = LinesOf(em, t) | LinesBeingLaid(em, t);
            return carried == BoreLineSet.None ? BoreLineSet.None : BoreLines.UnderSidewalk(carried, LineSite(em, t), TunnelRules.Current.Lines);
        }

        /// <summary>The lines being laid through a tunnel: paid for, carrying nothing until the works that close it for them end.</summary>
        public static BoreLineSet LinesBeingLaid(EntityManager em, Tunnel t)
        {
            BoreLineSet lines = BoreLineSet.None;
            foreach (Entity e in (t.Whole ?? t).Segments) lines |= em.GetComponentData<RoadTunnel>(e).LinesPending;
            return lines;
        }

        /// <summary>The lines a tunnel carries: those under any of its segments, from end to end of the whole tunnel.</summary>
        public static BoreLineSet LinesOf(EntityManager em, Tunnel t)
        {
            BoreLineSet lines = BoreLineSet.None;
            foreach (Entity e in (t.Whole ?? t).Segments) lines |= BoreLines.Of(SegmentCrossSection.Read(em, e));
            return lines;
        }

        /// <summary>Whether a line lies in the trench under a sidewalk of a tunnel, or would if it were laid through it now.</summary>
        public static bool LineUnderSidewalk(EntityManager em, Tunnel t, BoreLine line) =>
            BoreLines.UnderSidewalk((LinesOf(em, t) | LinesBeingLaid(em, t)).With(line), LineSite(em, t), TunnelRules.Current.Lines).Has(line);

        /// <summary>
        /// What laying a line through a standing tunnel costs, or taking it out, over its whole length, and the days of
        /// works it takes, for which the tunnel is closed (<see cref="BoreLines.ChangeDays"/>): more money for a gas main
        /// that lies under a sidewalk (<see cref="BoreLines.SidewalkFactor"/>). Returns why it cannot be, in English for
        /// the UI to translate, or null.
        /// </summary>
        public static string PriceLine(EntityManager em, Tunnel t, BoreLine line, bool on, TunnelRules rules, out long cents, out int days)
        {
            cents = 0;
            days = 0;
            Tunnel whole = t.Whole ?? t;
            // TRANSLATORS: Why a utility line cannot be laid through a tunnel: the game's data has no pipe or cable of that kind. On the tunnel's card and in the console
            if (on && !BoreLines.Offered(line)) return Translations.Mark("No such pipe or cable can be laid in this game.");
            BoreLineSet pending = LinesBeingLaid(em, whole);
            if (pending.Has(line))
            {
                return on
                    // TRANSLATORS: Why a utility line is not laid through a tunnel: works to lay it are under way. On the tunnel's card and in the console
                    ? Translations.Mark("That line is being laid in the tunnel already.")
                    // TRANSLATORS: Why a utility line cannot be taken out of a tunnel yet: works to lay it are under way. On the tunnel's card and in the console
                    : Translations.Mark("That line is still being laid. Take it out when the works are done.");
            }

            // What is being laid has its room already, and its place under a sidewalk.
            BoreLineSet others = (LinesOf(em, whole) | pending).With(line, false);
            BoreLineSite site = LineSite(em, whole);
            if (on && BoreLines.RefusalToAdd(others, line, site, rules.Lines) is string why) return why;
            // Where it lies, or will lie, with the others: in the trench under a sidewalk a gas main costs more.
            bool under = BoreLines.UnderSidewalk(others.With(line), site, rules.Lines).Has(line);
            int changed = 0;
            double metres = 0.0;
            foreach (Entity e in whole.Segments)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                if (BoreLines.Of(section).Has(line) == on) continue;
                // TRANSLATORS: Why a utility line cannot be laid through a tunnel: the road or track in it is too narrow for one more line. On the tunnel's card and in the console
                if (BoreLines.With(section, line, on).Validate().Count > 0) return Translations.Mark("The road or track in the tunnel has no place for that line.");
                float length = em.GetComponentData<RoadSegment>(e).Length;
                cents += BoreLines.ChangeCents(section, line, on, length, rules.Lines, under);
                metres += length;
                changed++;
            }

            if (changed > 0)
            {
                days = BoreLines.ChangeDays(line, on, metres, rules.Lines);
                return null;
            }

            return on
                // TRANSLATORS: Why a utility line is not laid through a tunnel: it runs through it already. On the tunnel's card and in the console
                ? Translations.Mark("The tunnel carries that line already.")
                // TRANSLATORS: Why a utility line is not taken out of a tunnel: none of that kind runs through it. On the tunnel's card and in the console
                : Translations.Mark("The tunnel does not carry that line.");
        }

        /// <summary>
        /// Lays the line through the whole tunnel, or takes it out, priced by <see cref="PriceLine"/>, which gave the
        /// <paramref name="days"/>; the caller paid, and commits the road network (<see cref="RoadNetworkEditor.Touch"/>).
        /// It is works: the whole tunnel is closed for the days, half at a time where it can be, as for its sidewalks
        /// (<see cref="CloseForWorks"/>). A line being laid carries nothing until the works end
        /// (<see cref="FinishLines"/>); one taken out stops carrying at once. Works already under way in the tunnel go
        /// on first, and these follow them (<see cref="CloseForLines"/>). Where works take no time (the scenario
        /// editor, the instant-construction cheat, no calendar, rules without a pace) the line is laid at once and
        /// nothing closes. Whether anything changed.
        /// </summary>
        public static bool SetLine(EntityManager em, Tunnel t, BoreLine line, bool on, int days, TerraformContext context)
        {
            Tunnel whole = t.Whole ?? t;
            RoadWorksSystem.Schedule(em, context, days, out long nowMs, out int worksDays);
            bool any = false;
            foreach (Entity e in whole.Segments)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                if (BoreLines.Of(section).Has(line) == on) continue;
                if (on && worksDays > 0)
                {
                    if (BoreLines.With(section, line, true).Validate().Count > 0) continue;
                    RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                    how.LinesPending = how.LinesPending.With(line);
                    em.SetComponentData(e, how);
                    any = true;
                }
                else
                {
                    any |= RoadNetworkEditor.SetCrossSection(em, e, BoreLines.With(section, line, on), context, out _, out _);
                }
            }

            if (any && worksDays > 0) CloseForLines(em, whole, worksDays, nowMs);
            return any;
        }

        /// <summary>
        /// Closes a whole tunnel for works on its lines of so many days, half at a time where it can be. Works already
        /// under way in it (other lines being laid or taken out, maintenance, a renewal) go on first and these follow:
        /// it opens that many days after it would have, counted from the whole days it still had to go. So lines
        /// ordered one after another are laid one after another in one closure, each adding its own days.
        /// </summary>
        static void CloseForLines(EntityManager em, Tunnel whole, int days, long nowMs)
        {
            int left = 0;
            foreach (Entity e in whole.Segments)
            {
                if (em.HasComponent<RoadWorks>(e)) left = Math.Max(left, em.GetComponentData<RoadWorks>(e).DaysLeft(nowMs));
            }

            CloseForWorks(em, whole, left + days, HalfOpen(em, whole));
        }

        /// <summary>
        /// Lays the lines whose works are over: on every tunnel segment that is not under works any more, the lines
        /// that were being laid join the road's or track's own, and so their networks at the tunnel's ends. All the
        /// lines ordered in one closure join together, when the tunnel opens. A line the road has no place for any more
        /// (it was narrowed meanwhile) is left out. Segments in persistent-id order, the same on every machine. Returns
        /// how many segments got their lines.
        /// </summary>
        public static int FinishLines(EntityManager em)
        {
            List<Entity> done = null;
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadTunnel>()))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    if (em.GetComponentData<RoadTunnel>(e).LinesPending == BoreLineSet.None || em.HasComponent<RoadWorks>(e)) continue;
                    (done ??= new List<Entity>()).Add(e);
                }
            }

            if (done == null) return 0;
            done.Sort((a, b) => RoadNetworkEditor.CompareOrder(em, a, b));
            foreach (Entity e in done)
            {
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                BoreLineSet lines = how.LinesPending;
                how.LinesPending = BoreLineSet.None;
                em.SetComponentData(e, how);
                CrossSection section = SegmentCrossSection.Read(em, e);
                bool laid = false;
                foreach (BoreLine line in BoreLines.In(lines))
                {
                    if (BoreLines.Of(section).Has(line)) continue;
                    CrossSection with = BoreLines.With(section, line, true);
                    if (with.Validate().Count > 0) continue;
                    section = with;
                    laid = true;
                }

                if (laid) RoadNetworkEditor.SetCrossSection(em, e, section, TerraformContext.Game, out _, out _);
            }

            return done.Count;
        }
    }
}
