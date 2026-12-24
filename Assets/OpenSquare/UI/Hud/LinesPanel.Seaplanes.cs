using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The seaplane bases and lines in the lines panel (issue #1437): a chip per line beside the
    /// other lines', with its figures and what the water cost it (#1439), and a chip per base
    /// that goes there and opens its card (<see cref="SeaplaneBaseInspector"/>).
    /// </summary>
    public sealed partial class LinesPanel
    {
        static void AddSeaplaneLines(EntityManager em, List<OtherLine> result)
        {
            SeaplaneSystem system = SeaplaneSystem.Of(em.World);
            if (system == null) return;
            foreach (SeaplaneLine l in system.Lines.Lines)
            {
                result.Add(new OtherLine { Kind = NamedLineKind.Seaplane, Number = l.Number, Colour = l.ColourRgb });
            }
        }

        void AddSeaplaneBaseChips(EntityManager em)
        {
            SeaplaneSystem system = SeaplaneSystem.Of(em.World);
            if (system == null) return;
            foreach (SeaplaneBase b in system.Book.Bases)
            {
                int number = b.Id;
                (float x, float z) = b.Middle;
                var chip = new Button(() =>
                {
                    FlyTo(new float3(x, 0f, z));
                    SeaplaneBaseInspector.Open(number);
                });
                chip.AddToClassList("os-line-chip");
                var icon = new Icon("ship");
                icon.AddToClassList("os-icon-sm");
                icon.AddToClassList("os-lead-sm");
                chip.Add(icon);
                chip.Add(Ui.Raw(number.ToString(Translations.Culture), "os-line-chip-number"));
                // TRANSLATORS: Mouse-over of a seaplane base's chip in the lines panel. {0} is the base's name
                chip.tooltip = Translations.T("{0}: go there", PathToolsHud.SeaBaseName(b));
                m_List.Add(chip);
            }
        }

        static OtherDetail DescribeSeaplane(EntityManager em, int number)
        {
            SeaplaneSystem system = SeaplaneSystem.Of(em.World);
            SeaplaneLine line = system?.Lines.Line(number);
            if (line == null) return null;
            SeaplaneServiceType type = TransportContent.Current.SeaplaneServices.Find(line.TypeId);
            SeaplaneBase from = system.Book.Find(line.FromBase);
            return new OtherDetail
            {
                TypeName = type != null ? Translations.T(type.Name) : line.TypeId,
                Colour = line.Colour,
                ColourRgb = line.ColourRgb,
                SetColour = c => CommandQueue.Enqueue(new SetSeaplaneLineColourCommand(number, c)),
                Remove = () => CommandQueue.Enqueue(new RemoveSeaplaneLineCommand(number)),
                At = from != null ? new float3(from.Middle.x, 0f, from.Middle.z) : (float3?)null,
            };
        }

        static void SeaplaneFigures(EntityManager em, int number, List<string> figures)
        {
            SeaplaneSystem system = SeaplaneSystem.Of(em.World);
            SeaplaneLine line = system?.Lines.Line(number);
            if (line == null) return;
            SeaplaneBase from = system.Book.Find(line.FromBase), to = system.Book.Find(line.ToBase);
            // TRANSLATORS: A seaplane line in the lines panel: the bases it flies between. {0} and {1} are their names
            if (from != null && to != null) figures.Add(Translations.T("{0} to {1}.", PathToolsHud.SeaBaseName(from), PathToolsHud.SeaBaseName(to)));
            HeliShuttleDay day = line.Stats.LastDay;
            // TRANSLATORS: A seaplane line in the lines panel, one that does not fly.
            if (!line.Flying) figures.Add(Translations.T("Not flying: a base is not open, its water does not take the craft, or its craft is not yet on the market."));
            // TRANSLATORS: A text in the lines panel. {0} is the departures; {1} is a number; {2} is a number; {3} is an amount of money; {4} is an amount of money
            figures.Add(Translations.T("Last day: {0} flights, {1} passengers ({2} to or from planes), fares {3}, costs {4}.",
                day.Departures, DisplayUnits.Count(day.Passengers), DisplayUnits.Count(day.AirportPassengers),
                MunicipalBudget.Money(day.FareCents), MunicipalBudget.Money(day.CostCents)));
            string why = SeaplaneWater.Describe(line.Shut);
            if (line.OpenShare < 1f && why != null)
            {
                // TRANSLATORS: A seaplane line in the lines panel: hours the water or the weather took from it. {0} is a percentage; {1} is why ("High waves", "Low water")
                figures.Add(Translations.T("{0} of its hours lost: {1}.", DisplayUnits.Permille((int)math.round((1f - line.OpenShare) * 1000f)), Translations.T(why)));
            }

            // TRANSLATORS: A text in the lines panel. {0} is a number; {1} is a number
            figures.Add(Translations.T("Since it opened: {0} flights, {1} passengers.", DisplayUnits.Count(line.Stats.Flights), DisplayUnits.Count(line.Stats.Passengers)));
        }
    }
}
