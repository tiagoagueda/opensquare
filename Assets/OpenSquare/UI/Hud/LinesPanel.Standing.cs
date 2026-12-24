using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Utilities;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Transport;
using OpenSquare.Presentation.Utilities;
using OpenSquare.Simulation.Transport;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Lines whose vehicles stand, on their card and their chip: no electricity in the wires (#1338), with the way to the
    /// power lines; a street too steep (#1339), with the way there and a vehicle that climbs it.
    /// </summary>
    public sealed partial class LinesPanel
    {
        int m_ShownStanding;

        /// <summary>The vehicle offered for the line stopped by a steep street, kept while the line is the same: finding it tries its way.</summary>
        BusService.Line m_ClimberOf;
        TransitVehicleType m_Climber;

        /// <summary>The map marks the streets too steep for the line the panel is open on.</summary>
        void ShowSteepStreets()
        {
            if (GetComponent<SteepStretchView>() == null) gameObject.AddComponent<SteepStretchView>();
            SteepStretchView.OpenLine = () => this != null && m_Open && !m_ShowFleet && !m_ShowFares && !m_ShowRobotaxi && m_SelectedMonorail == 0 && m_Other == null ? m_Selected : 0;
        }

        /// <summary>Whether the line's vehicles stand for want of electricity: no feed, and no battery to go on without.</summary>
        static bool StandsWithoutPower(BusService.Line running) => running != null && !running.Powered && running.OffWire == null;

        /// <summary>Whether a line stopped, went dark or came back since the panel was drawn.</summary>
        bool StandingChanged(BusService service)
        {
            int hash = 17;
            if (service != null)
            {
                foreach (BusService.Line line in service.Lines)
                {
                    hash = hash * 31 + line.Number * 4 + (line.Suspended ? 2 : 0) + (StandsWithoutPower(line) ? 1 : 0);
                    if (line.Suspended) hash = hash * 31 + (line.CutReason?.GetHashCode() ?? 0); // cut elsewhere, or by another slope
                    if (line.Number == m_Selected && StandsWithoutPower(line)) hash = hash * 31 + (int)FeedOf(line);
                }
            }

            if (hash == m_ShownStanding) return false;
            m_ShownStanding = hash;
            return true;
        }

        static PowerService FeedOf(BusService.Line line) =>
            TryWorld(out EntityManager em, out _) && DepotOf(em, line.Number, out Entity depot, out _) ? TractionPower.ServiceOf(depot) : PowerService.NotConnected;

        static bool DepotOf(EntityManager em, int number, out Entity depot, out float3 at)
        {
            foreach ((Entity _, BusLine line) in TransportEditor.Lines(em))
            {
                if (line.Number != number || !em.Exists(line.Depot) || !em.HasComponent<TransportFacility>(line.Depot)) continue;
                depot = line.Depot;
                at = em.GetComponentData<TransportFacility>(depot).Position;
                return true;
            }

            depot = Entity.Null;
            at = default;
            return false;
        }

        /// <summary>A small warning on the chip of a line that stands, so it is found among many.</summary>
        static void MarkStanding(VisualElement chip, LineInfo info)
        {
            if (info.Running == null) return;
            if (info.Running.Suspended)
            {
                chip.Add(new Icon(IconKind.Warning).Classes("os-icon-sm"));
                if (info.Running.CutReason != null) chip.tooltip += "\n" + info.Running.CutReason;
            }

            if (StandsWithoutPower(info.Running))
            {
                chip.Add(new Icon(IconKind.Electric).Classes("os-icon-sm"));
                chip.tooltip += "\n" + LineFeeds.Standing(VehiclesOf(info.Type));
            }
        }

        /// <summary>What the line's system calls its vehicles (#434), buses when it says nothing.</summary>
        static string VehiclesOf(TransitVehicleType type) =>
            // TRANSLATORS: What a line's vehicles are called, in "its buses stand"
            TransitSystems.Of(type.Mode).VehiclesName is string named ? Translations.T(named) : Translations.T("buses");

        /// <summary>The card's rows for a line that stands: below why it is cut, the way to a street too steep and a vehicle that climbs it (not when the state runs the line, <paramref name="theirs"/>); and its dead wires.</summary>
        void AddStanding(LineInfo info, bool theirs = false)
        {
            BusService.Line running = info.Running;
            if (running == null) return;
            if (running.CutSteep != null) AddSteep(info, running, theirs);
            if (StandsWithoutPower(running)) AddDeadWires(info, running);
        }

        void AddSteep(LineInfo info, BusService.Line running, bool theirs)
        {
            int number = info.Line.Number;
            float3 at = running.CutSteep.Middle;
            var row = Ui.Box("os-row", "os-lines-section");
            // TRANSLATORS: A button's tooltip on a stopped line's card: moves the view to the street its trams cannot climb
            row.Add(Ui.IconButton(IconKind.Focus, "Go to the street that is too steep", () => LookAt(at)));
            if (theirs)
            {
                m_Detail.Add(row);
                return; // its trains are the state's to choose
            }

            if (!ReferenceEquals(m_ClimberOf, running))
            {
                m_ClimberOf = running;
                m_Climber = TryWorld(out EntityManager em, out _) ? TransportEditor.ClimberFor(em, number, running.CutSteep) : null;
            }

            if (m_Climber != null)
            {
                TransitVehicleType t = m_Climber;
                var change = new Button(() => CommandQueue.Enqueue(new SetBusLineServiceCommand(number, vehicleType: t.Id)));
                change.AddToClassList("os-row");
                change.Add(new Icon(IconKind.Mountain).Classes("os-icon-sm"));
                change.Add(new Icon(ModeIcon(t)).Classes("os-icon-sm"));
                change.Add(Ui.Raw(DisplayUnits.Permille(t.MaxGradientPermille), "os-vehicle-card-small"));
                Hud.MarkCustomVehicle(change, t.Id);
                // TRANSLATORS: A button's tooltip on the card of a line stopped by a steep street. {0} is a vehicle's name; {1} is the steepest slope it climbs, such as "13.5%"; {2} is how many people it holds
                change.tooltip = Translations.T("Run the line with {0}: it climbs {1} and holds {2}", Translations.T(t.Name), DisplayUnits.Permille(t.MaxGradientPermille), t.Capacity);
                row.Add(change);
            }
            else if (SteepStreets.Offer(info.Type, running.CutSteep.GradePermille, OnSaleNow()) is string offer)
            {
                row.Add(Ui.Raw(offer, "os-note")); // on track of another gauge, or it does not get through elsewhere
            }

            m_Detail.Add(row);
        }

        static System.Func<TransitVehicleType, bool> OnSaleNow()
        {
            long? today = AssetCalendar.Now();
            return t => OnSale(t, today);
        }

        void AddDeadWires(LineInfo info, BusService.Line running)
        {
            var row = Ui.Box("os-row", "os-lines-section");
            row.Add(new Icon(IconKind.Electric).Classes("os-lead-sm"));
            Label words = Ui.Raw(LineFeeds.Standing(VehiclesOf(info.Type)), "os-error");
            words.AddToClassList("os-grow");
            row.Add(words);
            row.tooltip = LineFeeds.Cause(FeedOf(running), TractionPower.Reach);
            int number = info.Line.Number;
            // TRANSLATORS: A button's tooltip on the card of a line without electricity: moves the view to the line's depot, whose connection powers the wires
            row.Add(Ui.IconButton(IconKind.Focus, "Go to its depot, which feeds the line", () =>
            {
                if (TryWorld(out EntityManager em, out _) && DepotOf(em, number, out _, out float3 at)) LookAt(at);
            }));
            // TRANSLATORS: A button's tooltip on the card of a line without electricity: opens the tool for overhead power lines on poles or pylons
            row.Add(Ui.IconButton(IconKind.PowerLine, "Draw a power line to its depot", () => DrawPower("power.mv_overhead", UtilityFamilies.OverheadLines)));
            // TRANSLATORS: A button's tooltip on the card of a line without electricity: opens the tool for underground power cables
            row.Add(Ui.IconButton(IconKind.Cable, "Lay a power cable to its depot", () => DrawPower("power.mv_cable", UtilityFamilies.Cables)));
            m_Detail.Add(row);
        }

        /// <summary>The power tool in hand with a medium-voltage line, which a depot takes; the family's own choice where the rules have no such line.</summary>
        static void DrawPower(string lineType, string family)
        {
            UtilityTool tool = UnityEngine.Object.FindAnyObjectByType<UtilityTool>();
            if (tool != null && UtilityFamilies.FamilyOfType(lineType) == family) tool.SelectVariant(lineType);
            else NoticeCards.Run(NoticeAction.Panel(family, string.Empty));
        }

        static void LookAt(float3 at) => UnityEngine.Object.FindAnyObjectByType<RtsCameraController>()?.JumpTo(at);
    }
}
