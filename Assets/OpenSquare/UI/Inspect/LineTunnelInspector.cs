using System;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Calendar;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The card of a tunnel of a funicular, a monorail or a canal (#1763), opened by a click over it: its length, works,
    /// upkeep and equipment, the entrance at each end and the utility lines it carries, as on the card of a road's or a
    /// railway's. A click on another entrance or a line has it built or laid; prices and days are on the tooltips.
    /// <see cref="InspectTarget.Id"/> is the tunnel's first piece on its line.
    /// </summary>
    public sealed class LineTunnelInspector : IInspector
    {
        public static readonly LineTunnelInspector Instance = new LineTunnelInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>How far from a tunnel's line a click on the ground still picks it, metres.</summary>
        const float PickRadius = 8f;

        ISimCommand m_Sent;
        InspectTarget m_SentFor;

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            if (float.IsInfinity(groundDistance) || groundDistance <= 0f) return false;
            Vector3 p = ray.GetPoint(groundDistance);
            LineTunnels.Tunnel tunnel = LineTunnels.Find(em, new float3(p.x, p.y, p.z), PickRadius);
            if (tunnel == null) return false;
            target = new InspectTarget(tunnel.Line, tunnel.First);

            // Behind everything that stands or runs on the ground over it: a road is picked at half a metre.
            distance = groundDistance + 0.6f;
            return true;
        }

        static LineTunnels.Tunnel TunnelOf(EntityManager em, in InspectTarget target)
        {
            if (!em.Exists(target.Entity)) return null;
            foreach (LineTunnels.Tunnel t in LineTunnels.TunnelsOf(em, target.Entity))
            {
                if (t.First == target.Id) return t;
            }

            return null;
        }

        public bool Exists(EntityManager em, in InspectTarget target) => TunnelOf(em, target) != null;

        static string Cents(long cents) => DisplayUnits.Money(cents / 100.0);

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            LineTunnels.Tunnel tunnel = TunnelOf(em, target);
            if (tunnel == null) return;
            InspectTarget shown = target;
            // TRANSLATORS: The title of a tunnel's card. Short text: keep the translation short too
            string title = tunnel.Use == TunnelUse.Funicular ? Translations.T("Funicular tunnel")
                // TRANSLATORS: The title of a tunnel's card. Short text: keep the translation short too
                : tunnel.Use == TunnelUse.Monorail ? Translations.T("Monorail tunnel")
                : Translations.T("Canal tunnel");
            view.Title(IconKind.Underground, title, Translations.T("Tunnel {0} long", DisplayUnits.Length(tunnel.Length)));
            view.GoTo(tunnel.A);
            view.Row(IconKind.Construction, Translations.T(DigPlanner.Name(tunnel.Method)));
            LineTunnelState state = em.HasComponent<LineTunnelState>(tunnel.Line) ? em.GetComponentData<LineTunnelState>(tunnel.Line) : default;
            long nowMs = LineTunnels.NowMs(em);
            if (state.UnderConstruction)
            {
                view.Row(IconKind.Construction, Translations.T("Works in the tunnel: {0} days left.", Days(state.OpensMs - nowMs)), null, FactTone.Warning);
                view.Note(Translations.T("The tunnel is still being built."));
                return;
            }

            int works = LineTunnels.ClosedDaysLeft(em, tunnel.Line, out bool night);
            if (works > 0)
            {
                view.Row(IconKind.Construction, night ? Translations.T("Night works in the tunnel: {0} days left.", works) : Translations.T("Works in the tunnel: {0} days left.", works),
                    null, FactTone.Warning);
            }

            long year = LineTunnels.YearCents(em, tunnel.Line, 0.0);
            // TRANSLATORS: A tooltip on the card of a funicular's, a monorail's or a canal's tunnel, on its yearly upkeep
            if (year > 0) view.Row(IconKind.Money, Translations.T("Upkeep {0} a year", Cents(year)), Translations.T("For all the tunnels of this line, before the wear of what runs through them."));
            int life = TunnelRules.Current.For(tunnel.Use).RenewalYears;
            if (life > 0 && state.EquipmentDay > 0)
            {
                double age = TunnelRenewal.AgeYears(state.EquipmentDay, GameCalendar.DayNumber(nowMs));
                // TRANSLATORS: A tooltip on the card of a funicular's, a monorail's or a canal's tunnel, on the age of its lamps, pumps and fans
                view.Row(IconKind.Clock, Translations.T("Equipment {0} years old, lasts {1}", DisplayUnits.Number(age, "0"), life), Translations.T("It is renewed by itself when it is worn out."));
            }

            FillEntrance(em, tunnel, false, view, shown);
            FillEntrance(em, tunnel, true, view, shown);
            FillLines(em, tunnel, view, shown);
            ShowRefusal(view, shown);
        }

        static int Days(long ms) => (int)math.max(1L, (ms + GameCalendar.MsPerDay - 1) / GameCalendar.MsPerDay);

        void FillEntrance(EntityManager em, LineTunnels.Tunnel tunnel, bool atEnd, InspectView view, InspectTarget shown)
        {
            TunnelPortalKind there = atEnd ? tunnel.PortalB : tunnel.PortalA;
            if (there == TunnelPortalKind.Auto) return; // it ends at a station below ground
            string name = Translations.T(TunnelPortals.Name(there));
            int left = LineTunnels.EntranceDaysLeft(em, tunnel, atEnd, out TunnelPortalKind building);
            if (left > 0)
            {
                // TRANSLATORS: On a tunnel's card: another entrance is being built. {0} is the kind there now; {1} the kind being built; {2} a number of days
                view.Row(IconKind.Underground, Translations.T("{0}, being rebuilt: {1}, {2} days left.", name, Translations.T(TunnelPortals.Name(building)), left), null, FactTone.Warning);
                return;
            }

            view.Row(IconKind.Underground, name);
            float3 at = atEnd ? tunnel.B : tunnel.A;
            VisualElement row = ButtonRow();
            foreach (TunnelPortalKind each in LineTunnelWish.Entrances(tunnel.Use))
            {
                TunnelPortalKind kind = each;
                if (kind == TunnelPortalKind.Auto) continue;
                bool present = kind == there;
                string problem = SetLineTunnelEntranceCommand.Check(em, tunnel, atEnd, kind, GameSession.IsScenarioEditor, out long cents, out int days);
                if (problem != null && !present) continue;
                Button b = GlyphButton(Hud.EntranceIcon(kind), () => Send(new SetLineTunnelEntranceCommand(at, kind), shown));
                b.SetSelected(present);
                b.SetEnabled(problem == null);
                b.tooltip = problem != null ? Translations.T(TunnelPortals.Name(kind)) : Translations.T("{0}: {1}, {2} days.", Translations.T(TunnelPortals.Name(kind)), Cents(cents), days);
                row.Add(b);
            }

            if (row.childCount > 0) view.Add(row);
            FillApproach(em, tunnel, atEnd, at, view, shown);
        }

        /// <summary>How the line comes to an entrance: what it is, and the other way with its price and days, or why the ground does not allow it; as on a road's card.</summary>
        void FillApproach(EntityManager em, LineTunnels.Tunnel tunnel, bool atEnd, float3 at, InspectView view, InspectTarget shown)
        {
            MouthApproach now = LineTunnels.ApproachOf(em, tunnel, atEnd);
            VisualElement row = ButtonRow();
            foreach (MouthApproach each in new[] { MouthApproach.Cutting, MouthApproach.Straight })
            {
                MouthApproach approach = each;
                Button b = GlyphButton(Hud.ApproachIcon(approach), () => Send(new SetLineTunnelMouthCommand(at, approach), shown));
                string name = Translations.T(TunnelMouthPlacing.Name(approach));
                LineMouthChange change = approach == now ? null : SetLineTunnelMouthCommand.Check(em, tunnel, atEnd, approach, GameSession.IsScenarioEditor);
                b.SetSelected(approach == now);
                b.SetEnabled(change != null && change.Problem == null);
                b.tooltip = change == null ? name
                    : change.Problem != null ? name + ". " + Translations.T(change.Problem)
                    : Translations.T("{0}: {1}, {2} days.", name, Cents(change.Cents), change.Days);
                // TRANSLATORS: Added to a tooltip on a tunnel's card, after a way for the line to come to the entrance: it is what the game would choose there
                if (change != null && change.Problem == null && change.Pick == approach) b.tooltip += " " + Translations.T("The ground suggests this one.");
                row.Add(b);
            }

            view.Add(row);
        }

        void FillLines(EntityManager em, LineTunnels.Tunnel tunnel, InspectView view, InspectTarget shown)
        {
            if (!LineTunnelLines.Carries(tunnel.Use)) return;
            BoreLineSet carried = LineTunnels.LinesOf(em, tunnel), laying = LineTunnels.LinesBeingLaid(em, tunnel);
            bool editor = GameSession.IsScenarioEditor, asState = GovernanceSession.LocalMay(Permissions.StateGrid);
            VisualElement row = ButtonRow();
            foreach (BoreLine each in BoreLines.All)
            {
                BoreLine line = each;
                bool has = carried.Has(line);
                if (!has && !BoreLines.Offered(line)) continue;
                string problem = SetLineTunnelLineCommand.Check(em, tunnel, line, !has, editor, asState, out long cents, out int days, out BoreLineWorks works);
                Button b = GlyphButton(BoreLines.Icon(line), () => Send(new SetLineTunnelLineCommand(tunnel.A, line, !has) { AsState = asState }, shown));
                b.SetSelected(has);
                b.SetEnabled(problem == null);
                string name = Translations.T(BoreLines.Name(line));
                if (laying.Has(line))
                {
                    b.tooltip = Translations.T("{0}: being laid, {1} days left. It carries nothing until the works are done.", name, LineTunnels.LineDaysLeft(em, tunnel, line));
                }
                else if (problem != null) b.tooltip = Translations.T("{0}. {1}", name, Translations.T(problem));
                else if (days <= 0)
                {
                    b.tooltip = has ? Translations.T("{0}: runs through the tunnel. Take it out for {1}.", name, Cents(cents)) : Translations.T("{0}: lay it through the tunnel for {1}.", name, Cents(cents));
                }
                else
                {
                    b.tooltip = (has ? Translations.T("{0}: runs through the tunnel. Take it out for {1}, {2} days.", name, Cents(cents), days)
                        : Translations.T("{0}: lay it through the tunnel for {1}, {2} days.", name, Cents(cents), days)) + " " + Translations.T(BoreLines.WorksNote(works, false));
                }

                row.Add(b);
            }

            if (row.childCount == 0) return;
            view.Row(IconKind.Utilities, Translations.T("Lines through the tunnel"),
                // TRANSLATORS: A tooltip on the card of a funicular's or a monorail's tunnel, on the pipes and cables through it. {0} is a distance
                Translations.T("At each entrance a line joins the nearest of its kind within {0}.", DisplayUnits.Length(TunnelRules.Current.Lines.JoinReach)));
            view.Add(row);
        }

        void ShowRefusal(InspectView view, InspectTarget shown)
        {
            if (m_Sent == null || !m_SentFor.Same(shown)) return;
            string refusal = SentCommands.Result(m_Sent) switch
            {
                SetLineTunnelEntranceCommand c => c.Refusal,
                SetLineTunnelMouthCommand c => c.Refusal,
                SetLineTunnelLineCommand c => c.Refusal,
                _ => null,
            };
            if (refusal != null) view.Note(Translations.T(refusal));
        }

        void Send(ISimCommand command, InspectTarget shown)
        {
            SentCommands.Send(command);
            m_Sent = command;
            m_SentFor = shown;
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
    }
}
