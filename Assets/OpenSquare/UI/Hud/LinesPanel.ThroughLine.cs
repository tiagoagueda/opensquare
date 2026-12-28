using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The card of a line with both ends beyond the map (issue #1414, <see cref="ThroughLines"/>): how far the towns beyond its two
    /// ends are, and the first station of one that calls at none. Goods trains have a card of their own, without the
    /// vehicles, fares and riders of a passenger line: their railway is beyond the map.
    /// </summary>
    public sealed partial class LinesPanel
    {
        /// <summary>The two ends: how far beyond each its town is, nearer or further, and where on the map edge it is.</summary>
        void BuildThroughEnds(int number, BusLine line, TransitMode mode)
        {
            m_Detail.Add(ThroughEnd(number, true, line.NearAt, line.NearKm, mode));
            m_Detail.Add(ThroughEnd(number, false, line.OutsideAt, line.OutsideKm, mode));
        }

        VisualElement ThroughEnd(int number, bool near, float2 at, int distance, TransitMode mode)
        {
            var row = Ui.Box("os-row", "os-stop-row");
            row.Add(new Icon(IconKind.Globe).Classes("os-lead-sm"));
            // TRANSLATORS: A text in the lines panel (element os-note). {0} is the kilometres
            row.Add(Ui.Raw(Translations.T("{0} beyond the map", DisplayUnits.Kilometres(distance * 1000.0)), "os-note"));
            row.Add(Ui.Box("os-grow"));
            var edge = new float3(at.x, 0f, at.y);
            row.Add(Small(IconKind.Follow, "Show where the line leaves the map", () => FlyTo(edge)));
            row.Add(Small(IconKind.Minus, "A nearer town", () =>
                CommandQueue.Enqueue(new SetBusLineOutsideCommand(number, edge, OutsideLinks.ClampKm(mode, distance * 2 / 3), near))));
            row.Add(Small(IconKind.Plus, "A town further away", () =>
                CommandQueue.Enqueue(new SetBusLineOutsideCommand(number, edge, OutsideLinks.ClampKm(mode, distance * 3 / 2), near))));
            return row;
        }

        /// <summary>For a passenger line that calls nowhere on the map: a way to give it a first station.</summary>
        void BuildFirstStop(int number)
        {
            var row = Ui.Box("os-row", "os-stop-row");
            row.Add(new Icon(IconKind.BusStop).Classes("os-lead-sm"));
            row.Add(Ui.Box("os-grow"));
            // TRANSLATORS: a tooltip in the lines panel, on a railway line that crosses the map without stopping
            row.Add(Small(IconKind.Plus, "Call at the station nearest the middle of the screen", () => InsertNearestAfter(number, new List<float3>(), -1)));
            m_Detail.Add(row);
        }

        /// <summary>A goods line: its train, how many run and how often, and its two ends.</summary>
        void BuildGoodsLine(LineInfo info)
        {
            int number = info.Line.Number;
            string train = TryWorld(out EntityManager em, out _) && em.Exists(info.Entity) ? TransportSystem.YardTrain(em, info.Entity).Name : info.Type.Name;
            var fleet = Ui.Box("os-row", "os-lines-section");
            fleet.Add(Ui.IconButton(IconKind.Minus, "One vehicle fewer", () => SendBuses(number, Math.Max(1, info.Line.Buses - 1))));
            var count = Ui.Box("os-row", "os-lines-stat");
            count.Add(new Icon(ModeIcon(info.Type)).Classes("os-lead-sm"));
            count.Add(Ui.Raw(info.Line.Buses.ToString(Translations.Culture), "os-stat-value"));
            // TRANSLATORS: a tooltip in the lines panel, on goods trains that cross the map. {0} is the train (its locomotive and wagons); {1} is how many of them run on the line
            count.tooltip = Translations.T("{0}, trains on the line: {1}. They belong to a railway beyond the map.", NameUnits.Shown(train), info.Line.Buses);
            fleet.Add(count);
            // TRANSLATORS: a tooltip in the lines panel, on goods trains that cross the map
            fleet.Add(Ui.IconButton(IconKind.Plus, "One train more", () => SendBuses(number, info.Line.Buses + 1)));
            m_Detail.Add(fleet);

            m_Detail.Add(SectionTitle(IconKind.Calendar, "Timetable: how often vehicles leave, by time of day"));
            BuildTimetable(number, m_Pending != null && m_PendingLine == number ? m_Pending : info.Timetable);
            // TRANSLATORS: a tooltip in the lines panel, on the heading above the two places where a railway line leaves the map
            m_Detail.Add(SectionTitle(IconKind.Globe, "Where the line leaves the map, at both ends"));
            BuildThroughEnds(number, info.Line, info.Mode);
        }
    }
}
