using NUnit.Framework;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Transit;
using OpenSquare.UI;
using UnityEngine.UIElements;

namespace OpenSquare.Tests
{
    /// <summary>The riders a vehicle needs to pay its way, as the lines panel's vehicle cards show them (#725, #1627).</summary>
    public class LinesPanelBreakEvenTests
    {
        [Test]
        public void AVehicleCardShowsTheRidersTheLineWizardShows()
        {
            TransitVehicleType bus = TransitVehicleCatalog.DefaultFor(TransitMode.Bus);
            Timetable timetable = Timetable.UrbanDefault();
            const long TicketCents = 200;
            WizardFigures wizard = WizardFigures.Of(bus, 10_000, 1_500, 20, timetable, 100, 0, 0, 0, TicketCents);
            var line = new LineGeometry { Mode = TransitMode.Bus, RoundKm = 10.0, DrivingSeconds = 1_500, Calls = 20, Termini = 2 };

            VisualElement figure = LinesPanel.BreakEvenFigure(FleetEstimate.For(bus, line, timetable), TicketCents);

            Assert.That(wizard.BreakEvenRiders, Is.GreaterThan(0));
            Assert.That(figure.Q<Label>().text, Is.EqualTo(DisplayUnits.Count(wizard.BreakEvenRiders)));
            Assert.That(figure.tooltip, Is.Not.Empty);
        }

        [Test]
        public void AVehicleCardShowsNoFigureWhileTravelIsFree()
        {
            Assert.That(LinesPanel.BreakEvenFigure(new FleetEstimate { YearlyRunningCents = 1_000_000 }, 0), Is.Null);
        }
    }
}
