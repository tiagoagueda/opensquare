using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// The utility lines a tunnel carries (#1745, docs/TUNNELS.md "Services"): what a planned tunnel may carry, and laying a
    /// line in, or taking it out of, one that stands. The lines are the utility modules of its segments, so a tunnel carries
    /// what the road or track in it has under it; the rules are Core's (<see cref="BoreLines"/>).
    /// </summary>
    public partial class TunnelOperationsSystem
    {
        /// <summary>
        /// Why the tunnels of a planned road or track cannot carry the lines of its cross-section, in English for the UI
        /// to translate, or null: no room in the bores, or a line that may not lie beside the traffic.
        /// </summary>
        public static string LinesRefusal(RoadPlan plan, CrossSection section)
        {
            if (plan == null || section == null || section.Modules.Count == 0 || plan.TunnelStretches.Count == 0) return null;
            BoreLineSet lines = BoreLines.Of(section);
            if (lines == BoreLineSet.None) return null;
            TunnelUse use = UndergroundTunnels.UseOf(section);
            BoreLineRules rules = TunnelRules.Current.Lines;
            foreach (RoadPlan.TunnelStretch stretch in plan.TunnelStretches)
            {
                if (stretch.Run.Length <= 0.0) continue;
                if (BoreLines.Refusal(lines, new BoreLineSite { Use = use, Bores = stretch.Run.Section }, rules) is string why) return why;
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
            BoreLineSite site = LineSite(t);
            BoreLineRules rules = TunnelRules.Current.Lines;
            BoreLineSet carried = has & wanted;
            foreach (BoreLine line in BoreLines.In(wanted & ~has))
            {
                if (BoreLines.RefusalToAdd(carried, line, site, rules) is string why) return why;
                carried = carried.With(line);
            }

            return null;
        }

        /// <summary>The tunnel as a place for lines: what runs in it and its bores.</summary>
        public static BoreLineSite LineSite(Tunnel t) => new BoreLineSite { Use = t.Use, Bores = BoresOf(t) };

        /// <summary>The lines a tunnel carries: those under any of its segments, from end to end of the whole tunnel.</summary>
        public static BoreLineSet LinesOf(EntityManager em, Tunnel t)
        {
            BoreLineSet lines = BoreLineSet.None;
            foreach (Entity e in (t.Whole ?? t).Segments) lines |= BoreLines.Of(SegmentCrossSection.Read(em, e));
            return lines;
        }

        /// <summary>
        /// What laying a line through a standing tunnel costs, or taking it out, over its whole length. Returns why it
        /// cannot be, in English for the UI to translate, or null.
        /// </summary>
        public static string PriceLine(EntityManager em, Tunnel t, BoreLine line, bool on, TunnelRules rules, out long cents)
        {
            cents = 0;
            Tunnel whole = t.Whole ?? t;
            // TRANSLATORS: Why a utility line cannot be laid through a tunnel: the game's data has no pipe or cable of that kind. On the tunnel's card and in the console
            if (on && !BoreLines.Offered(line)) return Translations.Mark("No such pipe or cable can be laid in this game.");
            BoreLineSet others = LinesOf(em, whole).With(line, false);
            if (on && BoreLines.RefusalToAdd(others, line, LineSite(whole), rules.Lines) is string why) return why;
            int changed = 0;
            foreach (Entity e in whole.Segments)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                if (BoreLines.Of(section).Has(line) == on) continue;
                // TRANSLATORS: Why a utility line cannot be laid through a tunnel: the road or track in it is too narrow for one more line. On the tunnel's card and in the console
                if (BoreLines.With(section, line, on).Validate().Count > 0) return Translations.Mark("The road or track in the tunnel has no place for that line.");
                cents += BoreLines.ChangeCents(section, line, on, em.GetComponentData<RoadSegment>(e).Length, rules.Lines);
                changed++;
            }

            if (changed > 0) return null;
            return on
                // TRANSLATORS: Why a utility line is not laid through a tunnel: it runs through it already. On the tunnel's card and in the console
                ? Translations.Mark("The tunnel carries that line already.")
                // TRANSLATORS: Why a utility line is not taken out of a tunnel: none of that kind runs through it. On the tunnel's card and in the console
                : Translations.Mark("The tunnel does not carry that line.");
        }

        /// <summary>
        /// Lays the line through the whole tunnel, or takes it out, priced by <see cref="PriceLine"/>; the caller paid. It
        /// is laid in the nights beside the traffic, so nothing closes, and joins its network at the tunnel's ends at once.
        /// </summary>
        public static bool SetLine(EntityManager em, Tunnel t, BoreLine line, bool on, TerraformContext context)
        {
            bool any = false;
            foreach (Entity e in (t.Whole ?? t).Segments)
            {
                CrossSection section = SegmentCrossSection.Read(em, e);
                if (BoreLines.Of(section).Has(line) == on) continue;
                any |= RoadNetworkEditor.SetCrossSection(em, e, BoreLines.With(section, line, on), context, out _, out _);
            }

            return any;
        }
    }
}
