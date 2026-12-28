using System;
using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// What a tunnel's card shows for every use (#1679), beside a road tunnel's own rules: its upkeep, the age and renewal of
    /// its equipment, its entrances, ducts and cooling, crossovers, and a foot tunnel's night closing. Prices are on mouse-over.
    /// </summary>
    public sealed partial class RoadInspector
    {
        /// <summary>Night closings offered for a foot or cycle tunnel, minutes of the day; the first is none.</summary>
        static readonly (int from, int to)[] NightHours = { (0, 0), (22 * 60, 6 * 60), (0, 5 * 60) };

        /// <summary>Most entrances the card lists: the nearest ones.</summary>
        const int EntrancesShown = 4;

        /// <summary>A tunnel without cars: a railway's, a tramway's, a foot tunnel's.</summary>
        void FillLineTunnel(EntityManager em, Entity segment, float3 at, InspectView view)
        {
            TunnelOperationsSystem.Tunnel tunnel = TunnelOperationsSystem.UnitOf(em, segment);
            if (tunnel == null) return;
            InspectTarget shown = m_Shown;
            // TRANSLATORS: A text in the road inspector, beside the underground icon. {0} is a length
            view.Section(IconKind.Underground, Translations.T("Tunnel {0} long", DisplayUnits.Length((tunnel.Whole ?? tunnel).Length)));
            if (tunnel.UnderConstruction)
            {
                view.Note(Translations.T("The tunnel is still being built."));
                return;
            }

            long nowMs = NowMs(em);
            bool shut = false, night = false;
            int daysLeft = 0;
            foreach (Entity e in tunnel.Segments)
            {
                shut |= em.GetComponentData<RoadTunnel>(e).ClosedByFire;
                if (!em.HasComponent<RoadWorks>(e)) continue;
                RoadWorks works = em.GetComponentData<RoadWorks>(e);
                daysLeft = math.max(daysLeft, works.DaysLeft(nowMs));
                night |= works.Night && nowMs >= works.DayUntilMs;
            }

            if (shut) view.Row(IconKind.Warning, Translations.T("Closed: something went wrong inside."), null, FactTone.Bad);
            if (daysLeft > 0)
            {
                view.Row(IconKind.Construction, night
                    // TRANSLATORS: A row on a tunnel's card, beside the construction icon: works done at night only; by day the tunnel is open. {0} is the days left
                    ? Translations.T("Night works in the tunnel: {0} days left.", daysLeft)
                    // TRANSLATORS: A row in a panel in the road inspector, beside the construction icon. {0} is the days left
                    : Translations.T("Works in the tunnel: {0} days left.", daysLeft), null, FactTone.Warning);
            }
            if (tunnel.Use == TunnelUse.FootCycle) FillNightHours(em, segment, at, view, shown);
            FillTunnelRunning(em, tunnel, at, view, shown);
            ShowTunnelRefusal(view, shown);
        }

        void FillNightHours(EntityManager em, Entity segment, float3 at, InspectView view, InspectTarget shown)
        {
            (int from, int to) now = (0, 0);
            if (em.HasComponent<PathTunnelHours>(segment))
            {
                PathTunnelHours h = em.GetComponentData<PathTunnelHours>(segment);
                now = (h.ShutFrom, h.ShutTo);
            }

            VisualElement row = ButtonRow();
            row.Add(new Icon(IconKind.Moon));
            foreach ((int from, int to) hours in NightHours)
            {
                (int from, int to) = hours;
                Button b = Ui.Plain(new Button(() => SendTunnel(shown, new SetPathTunnelHoursCommand(at, from, to)))
                {
                    // TRANSLATORS: A button on a foot tunnel's card: it is not shut at night. Short text: keep the translation short too
                    text = from == to ? Translations.T("Open all night") : Minutes(from) + "–" + Minutes(to),
                });
                // TRANSLATORS: A tooltip on a foot tunnel's card. {0} and {1} are times of the day
                b.tooltip = from == to ? Translations.T("Open day and night") : Translations.T("Shut from {0} to {1}", Minutes(from), Minutes(to));
                b.SetSelected(from == to ? now.from == now.to : now == hours);
                row.Add(b);
            }

            view.Add(row);
            static string Minutes(int minute) => (minute / 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (minute % 60).ToString("00", CultureInfo.InvariantCulture);
        }

        /// <summary>Its upkeep, equipment, entrances and what can be added: the same for every use.</summary>
        void FillTunnelRunning(EntityManager em, TunnelOperationsSystem.Tunnel tunnel, float3 at, InspectView view, InspectTarget shown)
        {
            TunnelRules rules = TunnelRules.Current;
            // In a company's tunnel (#1414) only its team orders works: the buttons say whose it is, and those who may see what the company pays.
            string whose = TunnelOwner.Of(em, tunnel).Refusal(GovernanceSession.LocalPlayer);
            long today = GameCalendar.DayNumber(NowMs(em)), upkeep = 0;
            bool hot = false;
            foreach (Entity e in tunnel.Segments)
            {
                upkeep += em.GetComponentData<RoadTunnel>(e).UpkeepPerYearCents;
                hot |= TunnelRunning.Of(em, e).Hot;
            }

            // TRANSLATORS: A row on a tunnel's card, beside the money icon. {0} is an amount of money
            if (upkeep > 0) view.Row(IconKind.Money, Translations.T("Upkeep {0} a year", Cents(upkeep)));
            // A train the bores were not dug for (#1763).
            if (TunnelTraffic.Trains(tunnel.Use) && TunnelTrains.TooBigFor(em, tunnel.Segments) is string tooBig) view.Row(IconKind.Warning, tooBig, null, FactTone.Warning);
            if (hot) view.Row(IconKind.Temperature, Translations.T("Hot inside: it wears out faster. Cooling would help."), null, FactTone.Warning);
            FillRenewal(em, tunnel, at, view, shown, rules, today, whose);
            FillSidewalks(em, tunnel, at, view, shown, rules, whose);
            FillOverhead(em, tunnel, at, view, shown, rules, whose);
            FillEntrances(em, tunnel, at, view, shown, rules, whose);
            FillAdditions(em, tunnel, at, view, shown, rules, whose);
            FillTunnelLines(em, tunnel, at, view, shown, whose);   // what it carries besides its traffic (#1745)
        }

        void FillRenewal(EntityManager em, TunnelOperationsSystem.Tunnel tunnel, float3 at, InspectView view, InspectTarget shown, TunnelRules rules, long today, string whose)
        {
            int life = rules.For(tunnel.Use).RenewalYears;
            TunnelOperationsSystem.Equipment(em, tunnel, rules, out long oldest, out long cents);
            if (life <= 0 || cents <= 0 || oldest == 0) return;
            double age = TunnelRenewal.AgeYears(oldest, today);
            bool half = TunnelOperationsSystem.HalfOpen(em, tunnel);
            // TRANSLATORS: A tooltip on a tunnel's card about renewing its lights, fans and signals. {0} is an amount of money; {1} is a number of days
            string price = Translations.T("{0}, {1} days.", Cents(cents), TunnelRenewal.Days(rules, tunnel.Length, half))
                + " " + (half ? Translations.T("Half of it stays open.") : Translations.T("It is closed meanwhile."));
            // TRANSLATORS: A row on a tunnel's card: its lights, fans, pumps and signals. {0} is their age in years; {1} is how many years they last
            view.Row(IconKind.Settings, Translations.T("Equipment {0} years old, lasts {1}", age.ToString("0", CultureInfo.InvariantCulture), life), null,
                age >= life ? FactTone.Bad : age >= life - 2 ? FactTone.Warning : FactTone.Normal);
            VisualElement row = ButtonRow();
            long planned = TunnelOperationsSystem.PlannedRenewal(em, tunnel);
            if (planned != 0)
            {
                // TRANSLATORS: On a tunnel's card. {0} is a number of days
                row.Add(Ui.Raw(Translations.T("Renewed in {0} days", Math.Max(0, planned - today))));
                // TRANSLATORS: A button on a tunnel's card. Short text: keep the translation short too
                if (whose == null) row.Add(Ui.Button("Cancel the renewal", () => SendTunnel(shown, new PlanTunnelRenewalCommand(at, PlanTunnelRenewalCommand.Cancel))));
            }
            else if (whose == null)
            {
                // TRANSLATORS: A button on a tunnel's card. Short text: keep the translation short too
                Button now = Ui.Button("Renew now", () => SendTunnel(shown, new PlanTunnelRenewalCommand(at, 0)));
                now.tooltip = price;
                row.Add(now);
                int due = (int)Math.Min(PlanTunnelRenewalCommand.MaxDays, Math.Ceiling((life - age) * TunnelRenewal.DaysPerYear));
                if (due > 0)
                {
                    // TRANSLATORS: A button on a tunnel's card: its equipment is renewed when it is worn out. Short text: keep the translation short too
                    Button later = Ui.Button("Renew when due", () => SendTunnel(shown, new PlanTunnelRenewalCommand(at, due)));
                    // TRANSLATORS: A tooltip on a tunnel's card. {0} is a number of days
                    later.tooltip = Translations.T("In {0} days.", due) + " " + price;
                    row.Add(later);
                }
            }

            if (row.childCount > 0) view.Add(row);
        }

        /// <summary>A road with sidewalks: whether its tunnel has them, and changing that at a price (#1744).</summary>
        void FillSidewalks(EntityManager em, TunnelOperationsSystem.Tunnel tunnel, float3 at, InspectView view, InspectTarget shown, TunnelRules rules, string whose)
        {
            if (!TunnelOperationsSystem.HasSidewalks(em, tunnel)) return;
            bool kept = TunnelOperationsSystem.SidewalksKept(em, tunnel), half = TunnelOperationsSystem.HalfOpen(em, tunnel);
            VisualElement row = ButtonRow();
            foreach (bool each in new[] { true, false })
            {
                bool keep = each;
                string problem = TunnelOperationsSystem.PriceSidewalks(em, tunnel, keep, rules, out long cents, out int days) ?? whose;
                Button b = GlyphButton(Hud.SidewalksIcon(keep), () => SendTunnel(shown, new SetTunnelSidewalksCommand(at, keep)));
                b.SetSelected(kept == keep);
                b.SetEnabled(problem == null);
                string name = Translations.T(TunnelSidewalkRules.Name(keep));
                // The one it has says only what it is; the other its price and days, or why it cannot be.
                if (kept == keep) b.tooltip = name;
                else if (problem != null) b.tooltip = name + ". " + Translations.T(problem);
                // TRANSLATORS: A tooltip on a tunnel's card. {0} is what is built, such as "No sidewalks"; {1} is an amount of money; {2} is a number of days
                else
                {
                    b.tooltip = Translations.T("{0}: {1}, {2} days.", name, Cents(cents), days);
                    // Works that take no time (the instant-construction cheat) close nothing.
                    if (days > 0) b.tooltip += " " + (half ? Translations.T("Half of it stays open.") : Translations.T("It is closed meanwhile."));
                }

                row.Add(b);
            }

            view.Add(row);
        }

        /// <summary>
        /// A railway with overhead wires: how they are fixed to the tunnel's roof, what that holds trains to, and fitting
        /// another design at a price (#1757). One that needs a taller bore than the tunnel has says so and cannot be chosen.
        /// </summary>
        void FillOverhead(EntityManager em, TunnelOperationsSystem.Tunnel tunnel, float3 at, InspectView view, InspectTarget shown, TunnelRules rules, string whose)
        {
            TunnelOperationsSystem.Tunnel whole = tunnel.Whole ?? tunnel;
            if (!TunnelOperationsSystem.OverheadOf(em, whole, out TunnelOverhead fitted, out TunnelOverhead drawn, out _, out OverheadLine line) || line.Street) return;
            bool half = TunnelOperationsSystem.HalfOpen(em, whole);
            float slows = TunnelOverheads.Slows(fitted, line.Kmh, rules);
            if (slows > 0f)
            {
                view.Row(IconKind.Warning, Translations.T(TunnelOverheads.SlowsText, Translations.T(TunnelOverheads.Name(fitted)), DisplayUnits.Speed(slows)), null, FactTone.Warning);
            }

            // A bore dug before the wire followed the line's tallest trains, with no room to hang it higher: it stays, and the card says so.
            if (TunnelOperationsSystem.WireOf(em, whole, out float wire, out float tallest, out bool tooLow) && tooLow)
            {
                view.Row(IconKind.Warning, Translations.T(TunnelOverheads.WireTooLow, DisplayUnits.Elevation(wire), DisplayUnits.Elevation(tallest)), null, FactTone.Warning);
            }

            VisualElement row = ButtonRow();
            foreach (TunnelOverhead each in TunnelOverheads.All)
            {
                TunnelOverhead design = each;
                bool has = fitted == design || (fitted == TunnelOverhead.Unchosen && drawn == design);
                if (!has && !TunnelOverheads.Allowed(design, line, rules)) continue; // not for this line
                string problem = TunnelOperationsSystem.PriceOverhead(em, whole, design, rules, out long cents, out int days) ?? whose;
                Button b = GlyphButton(Hud.OverheadIcon(design), () => SendTunnel(shown, new SetTunnelOverheadCommand(at, design)));
                b.SetSelected(has);
                b.SetEnabled(problem == null);
                string name = Translations.T(TunnelOverheads.Name(design));
                // The one it has says only what it is; the others their price and days, or why they cannot be.
                if (fitted == design) b.tooltip = name;
                else if (problem != null) b.tooltip = name + ". " + Translations.T(problem);
                else
                {
                    b.tooltip = Translations.T("{0}: {1}, {2} days.", name, Cents(cents), days);
                    if (days > 0) b.tooltip += " " + (half ? Translations.T("Half of it stays open.") : Translations.T("It is closed meanwhile."));
                    float limit = TunnelOverheads.Slows(design, line.Kmh, rules);
                    if (limit > 0f) b.tooltip += " " + Translations.T(TunnelOverheads.SlowsText, name, DisplayUnits.Speed(limit));
                }

                row.Add(b);
            }

            if (row.childCount > 0) view.Add(row);
        }

        void FillEntrances(EntityManager em, TunnelOperationsSystem.Tunnel tunnel, float3 at, InspectView view, InspectTarget shown, TunnelRules rules, string whose)
        {
            List<TunnelOperationsSystem.Entrance> entrances = TunnelOperationsSystem.Entrances(em, new List<TunnelOperationsSystem.Tunnel> { tunnel }, rules, slowOnly: false);
            entrances.Sort((a, b) => math.distancesq(a.At, at).CompareTo(math.distancesq(b.At, at)));
            for (int i = 0; i < entrances.Count && i < EntrancesShown; i++)
            {
                TunnelOperationsSystem.Entrance e = entrances[i];
                string name = Translations.T(TunnelPortals.Name(e.Kind == TunnelPortalKind.Auto ? TunnelPortalKind.Headwall : e.Kind));
                if (e.Hood > 0f) name += " " + DisplayUnits.Length(e.Hood);
                // TRANSLATORS: A warning on a tunnel's card, after the kind of entrance. {0} and {1} are speeds; a hood is a long roof before the entrance, {2} its length
                view.Row(IconKind.Underground, e.SlowKmh > 0f ? name + ". " + Translations.T("Trains slow from {0} to {1}: a hood of {2} lets them run on.",
                    DisplayUnits.Speed(e.LineKmh), DisplayUnits.Speed(e.SlowKmh), DisplayUnits.Length(e.NeedsHood)) : name, null, e.SlowKmh > 0f ? FactTone.Warning : FactTone.Normal);
                FillApproach(em, e, view, shown, rules, whose);
                VisualElement row = ButtonRow();
                for (TunnelPortalKind kind = TunnelPortalKind.Headwall; kind <= TunnelPortalKind.TubeCollar; kind++)
                {
                    if (kind == TunnelPortalKind.VentedHood) continue; // a long hood is always vented
                    TunnelPortalKind built = kind;
                    float hood = 0f;
                    bool present = e.Kind == kind || kind == TunnelPortalKind.Hood && e.Kind == TunnelPortalKind.VentedHood;
                    string problem = TunnelOperationsSystem.PriceEntrance(em, e, rules, ref built, ref hood, out long cents, out int days) ?? whose;
                    if (problem != null && !present) continue; // not for what runs here, or works are under way
                    TunnelPortalKind choice = kind;
                    float3 where = e.At;
                    Button b = GlyphButton(Hud.EntranceIcon(kind), () => SendTunnel(shown, new SetTunnelEntranceCommand(where, choice)));
                    b.SetSelected(present);
                    b.SetEnabled(problem == null);
                    // TRANSLATORS: A tooltip on a tunnel's card. {0} is what is built, such as a kind of entrance; {1} is an amount of money; {2} is a number of days
                    b.tooltip = problem != null ? Translations.T(TunnelPortals.Name(kind)) : Translations.T("{0}: {1}, {2} days.", Translations.T(TunnelPortals.Name(built)), Cents(cents), days);
                    row.Add(b);
                }

                if (row.childCount > 0) view.Add(row);
            }
        }

        /// <summary>How the line comes to an entrance (#1763): what it is, and the other way with its price and days, or why the ground does not allow it.</summary>
        void FillApproach(EntityManager em, TunnelOperationsSystem.Entrance e, InspectView view, InspectTarget shown, TunnelRules rules, string whose)
        {
            MouthApproach now = TunnelOperationsSystem.ApproachOf(em, e);
            VisualElement row = ButtonRow();
            foreach (MouthApproach each in new[] { MouthApproach.Cutting, MouthApproach.Straight })
            {
                MouthApproach approach = each;
                float3 where = e.At;
                Button b = GlyphButton(Hud.ApproachIcon(approach), () => SendTunnel(shown, new SetTunnelMouthCommand(where, approach)));
                string name = Translations.T(TunnelMouthPlacing.Name(approach));
                bool present = approach == now;
                b.SetSelected(present);
                TunnelMouthChange change = present ? null : RoadNetworkEditor.PlanMouthChange(em, e.Segment, e.AtEnd, approach, rules);
                string problem = change == null ? null : change.Problem ?? whose;
                b.SetEnabled(change != null && problem == null);
                b.tooltip = change == null ? name
                    : problem != null ? name + ". " + Translations.T(problem)
                    : Translations.T("{0}: {1}, {2} days.", name, Cents(change.Cents), change.Days);
                // TRANSLATORS: Added to a tooltip on a tunnel's card, after a way for the road to come to the entrance: it is what the game would choose there
                if (change != null && problem == null && change.Pick == approach) b.tooltip += " " + Translations.T("The ground suggests this one.");
                row.Add(b);
            }

            view.Add(row);
        }

        /// <summary>Ducts, cooling and a crossover, where they can still be added.</summary>
        void FillAdditions(EntityManager em, TunnelOperationsSystem.Tunnel tunnel, float3 at, InspectView view, InspectTarget shown, TunnelRules rules, string whose)
        {
            if (!TunnelTraffic.Trains(tunnel.Use)) return;
            VisualElement row = ButtonRow();
            foreach (TunnelFittings each in new[] { TunnelFittings.ReliefDucts, TunnelFittings.Cooling })
            {
                TunnelFittings fitting = each;
                bool fitted = (tunnel.Built.Fittings & fitting) != 0;
                string problem = TunnelOperationsSystem.PriceFittings(em, tunnel, fitting, rules, out long cents, out int days) ?? whose;
                if (problem != null && !fitted) continue;
                Button b = GlyphButton(Hud.FittingIcon(fitting), () => SendTunnel(shown, new FitTunnelCommand(at, fitting)));
                b.SetSelected(fitted);
                b.SetEnabled(problem == null);
                // TRANSLATORS: What can be fitted to a railway tunnel: openings that let air across between its two bores. Short text: keep the translation short too
                string name = fitting == TunnelFittings.ReliefDucts ? Translations.T("Ducts between the bores")
                    // TRANSLATORS: What can be fitted to a railway tunnel. Short text: keep the translation short too
                    : Translations.T("Cooling");
                b.tooltip = problem != null ? name : Translations.T("{0}: {1}, {2} days.", name, Cents(cents), days);
                row.Add(b);
            }

            TunnelCrossoverPlan plan = RoadNetworkEditor.PlanTunnelCrossover(em, at);
            if (plan.Valid && whose == null)
            {
                Button b = GlyphButton("os-track-gauntlet", () => SendTunnel(shown, new BuildTunnelCrossoverCommand(at)));
                // TRANSLATORS: What can be built in a railway tunnel: switches between its two tracks. Short text: keep the translation short too
                b.tooltip = Translations.T("{0}: {1}, {2} days.", Translations.T("Crossover between the tracks"), Cents(plan.TotalCents), plan.Days) + " " + Translations.T("It is closed meanwhile.");
                row.Add(b);
            }

            if (row.childCount > 0) view.Add(row);
        }

        /// <summary>Why the last command sent from this card did nothing.</summary>
        void ShowTunnelRefusal(InspectView view, InspectTarget shown)
        {
            if (m_Sent == null || !m_SentFor.Same(shown)) return;
            string refusal = SentCommands.Result(m_Sent) switch
            {
                SetTunnelDangerousGoodsCommand c => c.Refusal,
                CloseTunnelForWorksCommand c => c.Refusal,
                PlanTunnelRenewalCommand c => c.Refusal,
                SetTunnelEntranceCommand c => c.Refusal,
                SetTunnelMouthCommand c => c.Refusal,
                FitTunnelCommand c => c.Refusal,
                SetTunnelSidewalksCommand c => c.Refusal,
                SetTunnelOverheadCommand c => c.Refusal,
                SetTunnelLineCommand c => c.Refusal,
                SetPathTunnelHoursCommand c => c.Refusal,
                BuildTunnelCrossoverCommand c => c.Reason,
                _ => null,
            };
            if (refusal != null) view.Note(Translations.T(refusal));
        }

        static VisualElement ButtonRow()
        {
            VisualElement row = Ui.Box("os-row", "os-inspect-row");
            row.style.flexWrap = Wrap.Wrap;
            return row;
        }

        static Button GlyphButton(string glyph, Action clicked)
        {
            Button b = Ui.Plain(new Button(clicked));
            b.AddToClassList("os-icon-button");
            b.Add(new Icon(glyph));
            return b;
        }

        static string Cents(long cents) => DisplayUnits.Money(cents / 100.0);

        static long NowMs(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
        }
    }
}
