using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Monorails in the lines panel (issue #569): a chip in the line's colour
    /// beside the bus, tram and train lines, and, picked, the line's figures
    /// with its colour, trains, depots (#1145) and taking it down, through the
    /// monorail commands.
    /// </summary>
    public sealed partial class LinesPanel
    {
        /// <summary>The monorail picked in the panel, or 0 for none (a bus or rail line is shown).</summary>
        int m_SelectedMonorail;
        int m_ShownSelectedMonorail = -1;
        uint m_ShownMonorails = uint.MaxValue;

        /// <summary>True when the monorails changed (or another was picked) since the panel was drawn; notes the new state.</summary>
        bool MonorailsChanged(EntityManager em)
        {
            uint version = MonorailEditor.Version(em);
            int evasion = MonorailSystem.Of(em.World)?.EvasionBpOf(m_SelectedMonorail) ?? 0; // #1554
            if (version == m_ShownMonorails && m_SelectedMonorail == m_ShownSelectedMonorail && evasion == m_ShownMoverEvasion)
            {
                return false;
            }

            m_ShownMoverEvasion = evasion;

            m_ShownMonorails = version;
            m_ShownSelectedMonorail = m_SelectedMonorail;
            return true;
        }

        /// <summary>Adds a chip per monorail to the list; returns how many there are.</summary>
        int AddMonorailChips(EntityManager em)
        {
            List<(Entity entity, MonorailLine line)> lines = MonorailEditor.Lines(em);
            lines.Sort((a, b) => a.line.Number.CompareTo(b.line.Number));
            if (m_SelectedMonorail != 0 && !lines.Exists(l => l.line.Number == m_SelectedMonorail))
            {
                m_SelectedMonorail = 0;
            }

            foreach ((Entity _, MonorailLine line) in lines)
            {
                int number = line.Number;
                var chip = new Button(() =>
                {
                    m_SelectedMonorail = number;
                    m_Other = null;
                });
                chip.AddToClassList("os-line-chip");
                chip.SetSelected(number == m_SelectedMonorail && m_Other == null);
                chip.style.backgroundColor = ToColor(line.ColourRgb);
                chip.Add(new Icon(IconKind.Train).Classes("os-icon-sm", "os-lead-sm"));
                chip.Add(Ui.Raw("M" + number.ToString(Translations.Culture), "os-line-chip-number"));
                MonorailType type = MonorailCatalog.Type(line.TypeId);
                string label = LineLabels.Of(number.ToString(Translations.Culture), TransitLineNames.Get(em, NamedLineKind.Monorail, number));
                // TRANSLATORS: A tooltip in the lines panel. {0} is the label; {1} is the null
                chip.tooltip = Translations.T("Monorail {0}: {1}", label, type != null ? Translations.T(type.Name) : line.TypeId);
                m_List.Add(chip);
            }

            return lines.Count;
        }

        /// <summary>The picked monorail's figures and controls. False when it is gone.</summary>
        bool BuildMonorailDetail(EntityManager em)
        {
            Entity e = MonorailEditor.FindLine(em, m_SelectedMonorail);
            if (e == Entity.Null)
            {
                return false;
            }

            MonorailLine line = em.GetComponentData<MonorailLine>(e);
            MonorailType type = MonorailCatalog.Type(line.TypeId);
            int number = line.Number;

            var head = Ui.Box("os-row", "os-lines-section");
            var badge = Ui.Box("os-row", "os-line-badge");
            badge.style.backgroundColor = ToColor(line.ColourRgb);
            badge.Add(new Icon(IconKind.Train).Classes("os-lead-sm"));
            badge.Add(Ui.Raw("M" + number.ToString(Translations.Culture), "os-line-badge-number"));
            // TRANSLATORS: A tooltip in the lines panel. {0} is the number
            badge.tooltip = Translations.T("Monorail {0}", number);
            head.Add(badge);

            // The line's colour on the map: each click the next of the palette.
            int nextColour = LineColours.Next(line.Colour, number);
            var swatch = new Button(() => CommandQueue.Enqueue(new SetMonorailColourCommand(number, nextColour)));
            swatch.AddToClassList("os-icon-button");
            swatch.style.backgroundColor = ToColor(line.ColourRgb);
            swatch.Add(new Icon("paintbrush"));
            swatch.tooltip = Translations.T("Line colour on the map: click for the next one");
            head.Add(swatch);
            head.Add(Ui.Raw(type != null ? Translations.T(type.Name) : line.TypeId, "os-grow"));
            Button remove = Ui.IconButton(IconKind.Remove, "Take this monorail down", () =>
            {
                CommandQueue.Enqueue(new RemoveMonorailLineCommand(number));
                m_SelectedMonorail = 0;
            });
            if (MonorailEditor.RemoveRefusal(em, number) is string refused)
            {
                // Another line starts on its beams (#1145): the reason on the button, before the click.
                remove.SetEnabled(false);
                remove.tooltip = Translations.T(refused);
            }

            head.Add(remove);
            m_Detail.Add(head);
            BuildNameAndColour(NamedLineKind.Monorail, number, TransitLineNames.Get(em, e), line.ColourRgb,
                colour => CommandQueue.Enqueue(new SetMonorailColourCommand(number, colour)));
            BuildMoverFareCheck(em, NamedLineKind.Monorail, number); // #1554

            if (type != null)
            {
                MonorailLayout built = MonorailEditor.Built(em, e);
                double cycle = built.CycleSeconds(type);
                int owned = Monorails.ClampTrains(type, cycle, line.Trains);
                int trains = MonorailDepotEditor.InService(em, number);   // only those its depots have room for (#1145)
                // TRANSLATORS: A text in the lines panel (element os-note). {0} is the stations; {1} is a length; {2} is the trains; {3} is the headway seconds; {4} is the capacity per hour
                m_Detail.Add(Ui.Raw(Translations.T("{0} stations, {1} of beam, {2} trains, one every {3} s, {4} people an hour each way.",
                    built.Stations, DisplayUnits.Length(built.BeamMetres), trains, Monorails.HeadwaySeconds(cycle, trains),
                    Monorails.CapacityPerHour(type, Monorails.HeadwaySeconds(cycle, trains))), "os-note"));

                // Its switches and crossovers or loops, and the lines it shares beams with (#1145).
                built.CountSwitches(type, out int switches, out int loops);
                var shared = new List<string>();
                foreach ((Entity _, MonorailLine other) in MonorailEditor.Family(em, number)) shared.Add("M" + other.Number.ToString(Translations.Culture));
                m_Detail.Add(Ui.Raw(shared.Count == 0
                    // TRANSLATORS: a monorail line's beam switches and the loops its trains turn round at the ends; {0} and {1} counts.
                    ? Translations.T("{0} switches, {1} turning loops.", switches, loops)
                    // TRANSLATORS: as above; {2} other monorail lines such as "M2, M3", {3} a count of trains.
                    : Translations.T("{0} switches, {1} turning loops; shares beams with {2}, {3} trains an hour through the junctions at most.", switches, loops,
                        string.Join(", ", shared), (int)MonorailJunctions.JunctionTrainsPerHour(type)), "os-note"));

                // Its depots (#1145): a warehouse with the bays, or why its trains wait.
                var depot = Ui.Box("os-row", "os-lines-section");
                depot.Add(new Icon(IconKind.Warehouse).Classes("os-icon-sm", "os-lead-sm"));
                int bays = MonorailDepotEditor.FamilyBays(em, number);
                if (line.NoDepot)
                {
                    // TRANSLATORS: in the lines panel, a monorail line from a save made before depots: it keeps running all its trains.
                    depot.Add(Ui.Raw(Translations.T("No depot: built before depots, it keeps its trains anywhere."), "os-note"));
                }
                else if (trains < owned)
                {
                    // TRANSLATORS: in the lines panel; {0} the depots' bays, {1} the trains that do not run.
                    depot.Add(Ui.Raw(Translations.T("Depots for {0} trains: {1} wait for room. Build a depot with the monorail depot tool.", bays, owned - trains), "os-note"));
                }
                else
                {
                    // TRANSLATORS: in the lines panel; {0} the depots' bays, shared by the lines on the same beams.
                    depot.Add(Ui.Raw(Translations.T("Depots for {0} trains.", bays), "os-note"));
                }

                m_Detail.Add(depot);

                var fleet = Ui.Box("os-row", "os-lines-section");
                // TRANSLATORS: A label in the lines panel (element os-grow). Short text: keep the translation short too
                fleet.Add(Ui.Text("Trains", "os-grow"));
                fleet.Add(Ui.IconButton(IconKind.Minus, "One train fewer", () => CommandQueue.Enqueue(new SetMonorailTrainsCommand(number, System.Math.Max(1, line.Trains - 1)))));
                fleet.Add(Ui.Raw(line.Trains.ToString(Translations.Culture), "os-econ-strong"));
                fleet.Add(Ui.IconButton(IconKind.Plus, "One train more (as many as its signalling allows)", () => CommandQueue.Enqueue(new SetMonorailTrainsCommand(number, line.Trains + 1))));
                m_Detail.Add(fleet);
            }

            // TRANSLATORS: A text in the lines panel (element os-note). {0} is a number; {1} is a number; {2} is an amount of money; {3} is an amount of money
            m_Detail.Add(Ui.Raw(Translations.T("Riders: {0} this month, {1} last month. Fares {2}, running costs {3} this month.",
                DisplayUnits.Count(line.RidersThisMonth), DisplayUnits.Count(line.RidersLastMonth),
                DisplayUnits.Money(line.FaresThisMonthCents / 100.0), DisplayUnits.Money(line.RunningThisMonthCents / 100.0)), "os-note"));
            return true;
        }
    }
}
