using System;
using System.Collections.Generic;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// The utility lines a tunnel carries (#1745, docs/TUNNELS.md "Services"): what a planned tunnel may carry, and laying a
    /// line in, or taking it out of, one that stands, which is works of days: they close the tunnel, at night only
    /// where it has twin bores or a service bore, but for a line in its service bore or gallery, whose works leave
    /// the traffic alone. The lines are the utility modules of its
    /// segments, so a tunnel carries what the road or track in it has under it; a line being laid is kept on them
    /// (<see cref="RoadTunnel.LinesPending"/>) until its works end. The rules are Core's (<see cref="BoreLines"/>).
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

        /// <summary>The lines being laid through a tunnel: paid for, carrying nothing until their works end.</summary>
        public static BoreLineSet LinesBeingLaid(EntityManager em, Tunnel t)
        {
            BoreLineSet lines = BoreLineSet.None;
            foreach (Entity e in (t.Whole ?? t).Segments) lines |= em.GetComponentData<RoadTunnel>(e).LinesPending;
            return lines;
        }

        /// <summary>
        /// How the works on a line of a tunnel go, laying it or taking it out: where it lies, or would lie, with what
        /// the tunnel carries and is being given (<see cref="BoreLines.Works"/>).
        /// </summary>
        public static BoreLineWorks LineWorks(EntityManager em, Tunnel t, BoreLine line, TunnelRules rules = null) =>
            BoreLines.Works((LinesOf(em, t) | LinesBeingLaid(em, t)).With(line, false), line, LineSite(em, t), (rules ?? TunnelRules.Current).Lines);

        /// <summary>
        /// The whole days until a line being laid through a tunnel carries: what is left of its works in the service
        /// bore, or of the works that close the tunnel for it. 0 for a line that is not being laid.
        /// </summary>
        public static int LineDaysLeft(EntityManager em, Tunnel t, BoreLine line, long nowMs)
        {
            long day = GameCalendar.MsPerDay;
            int left = 0;
            foreach (Entity e in (t.Whole ?? t).Segments)
            {
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                if (!how.LinesPending.Has(line)) continue;
                if (how.LinesPendingApart.Has(line)) left = Math.Max(left, how.LinesApartDoneMs <= nowMs ? 0 : (int)((how.LinesApartDoneMs - nowMs + day - 1) / day));
                else if (em.HasComponent<RoadWorks>(e)) left = Math.Max(left, em.GetComponentData<RoadWorks>(e).DaysLeft(nowMs));
            }

            return left;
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
        /// What laying a line through a standing tunnel costs, or taking it out, over its whole length, the days of
        /// works it takes (<see cref="BoreLines.ChangeDays"/>, at the game's construction speed,
        /// <see cref="ConstructionSpeeds.NowDays"/>) and how they go (<see cref="BoreLines.Works"/>): the
        /// tunnel is closed for them, at night only where it has twin bores or a service bore, but for a line in its
        /// service bore or gallery. More money for a gas main that
        /// lies under a sidewalk (<see cref="BoreLines.SidewalkFactor"/>). Returns why it cannot be, in English for
        /// the UI to translate, or null.
        /// </summary>
        public static string PriceLine(EntityManager em, Tunnel t, BoreLine line, bool on, TunnelRules rules, out long cents, out int days, out BoreLineWorks works)
        {
            cents = 0;
            days = 0;
            works = BoreLineWorks.Closed;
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
            BoreLineSet carried = LinesOf(em, whole), others = (carried | pending).With(line, false);
            BoreLineSite site = LineSite(em, whole);
            if (BoreLines.OrderRefusal(carried, pending, line, on) is string order) return order;
            if (on && BoreLines.RefusalToAdd(others, line, site, rules.Lines) is string why) return why;
            // Where it lies, or will lie, with the others: in the trench under a sidewalk a gas main costs more.
            bool under = BoreLines.UnderSidewalk(others.With(line), site, rules.Lines).Has(line);
            works = BoreLines.Works(others, line, site, rules.Lines);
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
                // At the game's construction speed, as all building; none with the instant-construction cheat.
                days = ConstructionSpeeds.NowDays(BoreLines.ChangeDays(line, on, metres, rules.Lines, works));
                return null;
            }

            return on
                // TRANSLATORS: Why a utility line is not laid through a tunnel: it runs through it already. On the tunnel's card and in the console
                ? Translations.Mark("The tunnel carries that line already.")
                // TRANSLATORS: Why a utility line is not taken out of a tunnel: none of that kind runs through it. On the tunnel's card and in the console
                : Translations.Mark("The tunnel does not carry that line.");
        }

        /// <summary>As <see cref="PriceLine(EntityManager, Tunnel, BoreLine, bool, TunnelRules, out long, out int, out BoreLineWorks)"/>, for a caller that does not ask how the works go.</summary>
        public static string PriceLine(EntityManager em, Tunnel t, BoreLine line, bool on, TunnelRules rules, out long cents, out int days) =>
            PriceLine(em, t, line, on, rules, out cents, out days, out _);

        /// <summary>
        /// Lays the line through the whole tunnel, or takes it out, priced by <see cref="PriceLine"/>, which gave the
        /// <paramref name="days"/>; the caller paid, and commits the road network (<see cref="RoadNetworkEditor.Touch"/>).
        /// It is works. Beside the traffic or under a sidewalk the whole tunnel is closed for the days, half at a time
        /// where it can be, as for its sidewalks (<see cref="CloseForWorks"/>), in a tunnel with twin bores or a
        /// service bore only in the hours of the night (<see cref="BoreLineWorks.Night"/>); works already under way
        /// in the tunnel go on first, and these follow them (<see cref="CloseForLines"/>). In the service bore or a box's gallery
        /// the works take their days and close nothing (<see cref="WorkApart"/>). A line being laid carries nothing
        /// until its works end (<see cref="FinishLines"/>); one taken out stops carrying at once. Where works take no
        /// time (the scenario editor, the instant-construction cheat, no calendar, rules without a pace) the line is
        /// laid at once and nothing closes. Whether anything changed.
        /// </summary>
        public static bool SetLine(EntityManager em, Tunnel t, BoreLine line, bool on, int days, TerraformContext context)
        {
            Tunnel whole = t.Whole ?? t;
            // Where the line lies, or will lie: asked before anything changes.
            BoreLineWorks works = LineWorks(em, whole, line);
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
                    if (works == BoreLineWorks.Apart) how.LinesPendingApart = how.LinesPendingApart.With(line);
                    em.SetComponentData(e, how);
                    any = true;
                }
                else
                {
                    any |= RoadNetworkEditor.SetCrossSection(em, e, BoreLines.With(section, line, on), context, out _, out _);
                }
            }

            if (any && worksDays > 0)
            {
                if (works == BoreLineWorks.Apart) WorkApart(em, whole, worksDays, nowMs);
                else CloseForLines(em, whole, worksDays, nowMs, works == BoreLineWorks.Night);
            }

            return any;
        }

        /// <summary>
        /// Whether the works on a segment are works on its tunnel's utility lines too (#1745): night works, which
        /// only line works are, or works that a line being laid beside the traffic or under a sidewalk waits for
        /// (<see cref="FinishLines"/>). What undoes the cause of such works (a hall, a crossover) leaves them to
        /// run: with them gone, the line would join its network on that segment at once while the rest of the
        /// tunnel is still closed for it.
        /// </summary>
        public static bool WorksOnLines(EntityManager em, Entity segment)
        {
            if (!em.HasComponent<RoadWorks>(segment)) return false;
            if (em.GetComponentData<RoadWorks>(segment).Night) return true;
            if (!em.HasComponent<RoadTunnel>(segment)) return false;
            RoadTunnel how = em.GetComponentData<RoadTunnel>(segment);
            return (how.LinesPending & ~how.LinesPendingApart) != BoreLineSet.None;
        }

        /// <summary>
        /// Works of so many days on a line in the service bore or the gallery of a tunnel. They close nothing, and
        /// neither wait for works that close the tunnel nor lengthen them. Works already under way in the service
        /// bore go on first and these follow: lines laid there one after another each add their days, and all of
        /// them join their networks when the last is done.
        /// </summary>
        static void WorkApart(EntityManager em, Tunnel whole, int days, long nowMs)
        {
            long until = nowMs;
            foreach (Entity e in whole.Segments) until = Math.Max(until, em.GetComponentData<RoadTunnel>(e).LinesApartDoneMs);
            until += days * GameCalendar.MsPerDay;
            foreach (Entity e in whole.Segments)
            {
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                how.LinesApartDoneMs = until;
                em.SetComponentData(e, how);
            }
        }

        /// <summary>
        /// Closes a whole tunnel for works on its lines of so many days, half at a time where it can be. Works already
        /// under way in it (other lines being laid or taken out, maintenance, a renewal) go on first and these follow:
        /// it opens that many days after it would have, counted from the whole days it still had to go. So lines
        /// ordered one after another are laid one after another in one closure, each adding its own days.
        /// <paramref name="night"/> works close it in the rules' hours of the night only; where works that close it
        /// all day are under way they go on all day, and the night works follow them
        /// (<see cref="RoadWorksSystem.Start"/>). Works by day over night works close it all day for their own days
        /// only, and the nights go on after (<see cref="RoadWorksSystem.StartAfter"/>).
        /// </summary>
        static void CloseForLines(EntityManager em, Tunnel whole, int days, long nowMs, bool night)
        {
            int left = 0;
            foreach (Entity e in whole.Segments)
            {
                if (em.HasComponent<RoadWorks>(e)) left = Math.Max(left, em.GetComponentData<RoadWorks>(e).DaysLeft(nowMs));
            }

            BoreLineRules rules = TunnelRules.Current.Lines;
            if (night) CloseForWorks(em, whole, left + days, HalfOpen(em, whole), RoadWorksKind.TunnelMaintenance, rules.NightWorksFromMinute, rules.NightWorksToMinute);
            else RoadWorksSystem.StartAfter(em, whole.Segments, RoadWorksKind.TunnelMaintenance, days, HalfOpen(em, whole), TerraformContext.Game);
        }

        /// <summary>
        /// Lays the lines whose works are over, on every tunnel segment: those being laid in the service bore or the
        /// gallery when their days there have passed, the others when the segment is not under works any more. They
        /// join the road's or track's own lines, and so their networks at the tunnel's ends. All the lines of one
        /// closure join together when the tunnel opens, and all those of the service bore when its works end. A line
        /// the road has no place for any more (it was narrowed meanwhile) is left out. Segments in persistent-id
        /// order, the same on every machine. Returns how many segments got their lines.
        /// </summary>
        public static int FinishLines(EntityManager em, long nowMs)
        {
            List<Entity> due = null;
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadTunnel>()))
            using (NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in entities)
                {
                    RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                    if (how.LinesPending == BoreLineSet.None && how.LinesApartDoneMs == 0) continue;
                    if (ApartDone(how, nowMs) || ((how.LinesPending & ~how.LinesPendingApart) != BoreLineSet.None && !em.HasComponent<RoadWorks>(e)))
                    {
                        (due ??= new List<Entity>()).Add(e);
                    }
                }
            }

            if (due == null) return 0;
            due.Sort((a, b) => RoadNetworkEditor.CompareOrder(em, a, b));
            int done = 0;
            foreach (Entity e in due)
            {
                RoadTunnel how = em.GetComponentData<RoadTunnel>(e);
                BoreLineSet apart = how.LinesPendingApart & how.LinesPending, lines = BoreLineSet.None;
                if (ApartDone(how, nowMs))
                {
                    lines |= apart;
                    how.LinesPendingApart = BoreLineSet.None;
                    how.LinesApartDoneMs = 0;
                }

                if (!em.HasComponent<RoadWorks>(e)) lines |= how.LinesPending & ~apart;
                how.LinesPending &= ~lines;
                em.SetComponentData(e, how);
                if (lines == BoreLineSet.None) continue; // only a line taken out of the service bore: its days are over
                done++;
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

            return done;
        }

        /// <summary>Whether a segment's works in the service bore or the gallery are over: their time has come, or (it should not be) lines wait there without one.</summary>
        static bool ApartDone(in RoadTunnel how, long nowMs) =>
            how.LinesApartDoneMs != 0 ? nowMs >= how.LinesApartDoneMs : how.LinesPendingApart != BoreLineSet.None;
    }
}
