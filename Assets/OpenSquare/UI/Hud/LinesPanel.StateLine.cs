using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// A line the national operator runs at the town's request (issue #893), in the lines panel: the state as its
    /// operator, its trains and how often they run, and its stops, none of them the town's to change. In place of
    /// the town's controls, "ask for a change" opens the line tool with the line drawn, to ask the state for other
    /// stops or another frequency. Its name and colour on the map stay the town's to choose.
    /// </summary>
    public sealed partial class LinesPanel
    {
        /// <summary>Builds the card of a line the state runs. False for a line of the town's (its own card is built).</summary>
        bool BuildStateLineDetail(LineInfo info)
        {
            if (!TransportEditor.IsStateLine(info.Line) || Core.GameSession.IsScenarioEditor || Core.Transport.TransportRules.GodMode) return false;
            int number = info.Line.Number;

            // Identity, the state as the operator, asking for a change.
            var head = Ui.Box("os-row", "os-lines-section");
            var badge = Ui.Box("os-row", "os-line-badge");
            badge.style.backgroundColor = ColourOf(info.Line);
            badge.Add(new Icon(ModeIcon(info.Type)).Classes("os-lead-sm"));
            badge.Add(Ui.Raw(number.ToString(Translations.Culture), "os-line-badge-number"));
            // TRANSLATORS: A tooltip in the lines panel. {0} is the number
            badge.tooltip = Translations.T("Line {0}", number);
            head.Add(badge);
            head.Add(Ui.Box("os-lines-gap"));
            var state = Ui.Box("os-row", "os-lines-stat");
            state.Add(new Icon(IconKind.Politics).Classes("os-lead-sm"));
            string operatorName = TransitRules.Current.Operator(TransitOperator.NationalId)?.Name ?? Translations.Mark("National railway operator");
            // TRANSLATORS: A tooltip in the lines panel. {0} is the t
            state.tooltip = Translations.T("Run by: {0}", Translations.T(operatorName)) + "\n"
                            + Translations.T("The state buys its trains, pays to run them and keeps the fares: the town's budget sees none of it.");
            head.Add(state);
            head.Add(Ui.Box("os-grow"));
            head.Add(Ui.IconButton(IconKind.Megaphone, "Ask the state for a change: other stops or another frequency", () => AskStateForChange(info)));
            m_Detail.Add(head);
            BuildNameAndColour(NamedLineKind.Transit, number, info.Name, info.Line.ColourRgb,
                colour => CommandQueue.Enqueue(new SetBusLineServiceCommand(number, colour: colour)));

            // A line its depot cannot reach every stop of runs nothing: say which leg is cut.
            if (info.Running?.CutReason != null)
            {
                var cut = Ui.Box("os-row", "os-lines-section");
                cut.Add(new Icon(IconKind.Warning).Classes("os-lead-sm"));
                cut.Add(Ui.Raw(info.Running.CutReason, "os-error"));
                m_Detail.Add(cut);
            }

            AddStanding(info, theirs: true); // #1338, #1339

            // Its trains and how often they run, as the state runs them.
            var service = Ui.Box("os-row", "os-lines-section");
            var trains = Ui.Box("os-row", "os-lines-stat");
            trains.Add(new Icon(ModeIcon(info.Type)).Classes("os-lead-sm"));
            trains.Add(Ui.Raw(info.Line.Buses.ToString(Translations.Culture), "os-stat-value"));
            // TRANSLATORS: A tooltip in the lines panel. {0} is the buses; {1} is the t
            trains.tooltip = Translations.T("Trains on the line: {0} ({1})", info.Line.Buses, Translations.T(info.Type.Name));
            service.Add(trains);
            int headway = StateLinePlan.HeadwayOf(info.Timetable), peak = StateLinePlan.PeakOf(info.Timetable);
            if (headway > 0)
            {
                var often = Ui.Box("os-row", "os-lines-stat");
                often.Add(new Icon(IconKind.Clock).Classes("os-lead-sm"));
                // TRANSLATORS: A text in the lines panel (element os-stat-value). {0} is the headway
                often.Add(Ui.Raw(Translations.T("{0} min", headway), "os-stat-value"));
                // TRANSLATORS: A tooltip in the lines panel. {0} is the headway
                often.tooltip = Translations.T("A train every {0} minutes, every day from 6:00 to midnight", headway);
                service.Add(often);
            }

            if (peak > 0)
            {
                // More trains at the weekday rush hours (#893).
                var rush = Ui.Box("os-row", "os-lines-stat");
                rush.Add(new Icon(IconKind.Briefcase).Classes("os-lead-sm"));
                // TRANSLATORS: A text in the lines panel (element os-stat-value). {0} is the peak
                rush.Add(Ui.Raw(Translations.T("{0} min", peak), "os-stat-value"));
                // TRANSLATORS: A tooltip in the lines panel. {0} is the peak
                rush.tooltip = Translations.T("At weekday rush hours (7:00 to 9:30 and 16:30 to 19:00), a train every {0} minutes", peak);
                service.Add(rush);
            }

            m_Detail.Add(service);

            // Its stops, in order: shown, not changed.
            m_Detail.Add(SectionTitle(IconKind.BusStop, "Stops, in order"));
            Color colour = ColourOf(info.Line);
            for (int i = 0; i < info.Stops.Count; i++)
            {
                float3 at = info.Stops[i];
                var row = Ui.Box("os-row", "os-stop-row");
                var dot = Ui.Box("os-stop-dot");
                dot.style.borderTopColor = dot.style.borderBottomColor = dot.style.borderLeftColor = dot.style.borderRightColor = colour;
                row.Add(dot);
                row.Add(Ui.Raw((i + 1).ToString(Translations.Culture), "os-stop-number"));
                if (i + 1 < info.Stops.Count) row.Add(Ui.Raw(DisplayUnits.Length(math.distance(at.xz, info.Stops[i + 1].xz)), "os-note"));
                row.Add(Ui.Box("os-grow"));
                row.Add(Small(IconKind.Follow, "Show this stop", () => FlyTo(at)));
                m_Detail.Add(row);
            }

            // Yesterday (or today so far).
            m_Stats = Ui.Box("os-col");
            m_Detail.Add(m_Stats);
            return true;
        }

        /// <summary>Opens the line tool with the state's line drawn, to ask the state for other stops or another frequency.</summary>
        void AskStateForChange(LineInfo info)
        {
            TransportTool tool = FindAnyObjectByType<TransportTool>();
            World world = World.DefaultGameObjectInjectionWorld;
            if (tool == null || world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            if (!em.Exists(info.Line.Depot) || !em.HasComponent<TransportFacility>(info.Line.Depot)) return;
            tool.AskStateForChange(info.Line.Number, em.GetComponentData<TransportFacility>(info.Line.Depot).Position, new List<float3>(info.Stops), info.Mode,
                StateLinePlan.HeadwayOf(info.Timetable), StateLinePlan.PeakOf(info.Timetable));
        }
    }
}
