using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Air;
using OpenSquare.Core.Dock;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>The Transport tabs' named rows (issues #601, #829): every facility is in one row, and the rows are data.</summary>
    public class TransportRowsTests
    {
        static TransportContent Base()
        {
            var errors = new List<string>();
            TransportContent content = TransportContent.LoadBase(errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            return content;
        }

        /// <summary>Every tool the transport catalogues list: its id and its tab, as the HUD lists them.</summary>
        static List<(string id, string tab)> Listed(TransportContent c)
        {
            var all = new List<(string, string)>();
            foreach (TransportFacilityType t in c.Facilities.All) all.Add(("transport." + t.Id, TransportGroups.Id(TransportGroups.Of(t))));
            foreach (FerryType t in c.Ferries.All) all.Add(("transport." + t.Id, TransportGroups.Id(TransportGroups.Of(t))));
            foreach (MonorailType t in c.Monorails.All) all.Add(("transport." + t.Id, TransportGroups.Id(TransportGroups.Of(t))));
            foreach (RopewayType t in c.CableCars.All) all.Add(("transport." + t.Id, TransportGroups.Id(TransportGroups.Of(t))));
            foreach (AirTourType t in c.AirTours.All) all.Add(("transport." + t.Id, TransportGroups.Id(TransportGroups.Of(t))));
            foreach (StreetLiftType t in c.StreetLifts.All) all.Add(("transport." + t.Id, TransportGroups.Id(TransportGroups.Of(t))));
            foreach (FunicularType t in c.Funiculars.All) all.Add(("transport." + t.Id, TransportGroups.Id(TransportGroups.Of(t))));
            foreach (AirportType t in c.Airports.All) all.Add(("transport." + t.Id, TransportGroups.Id(TransportGroups.Of(t))));
            foreach (HelicopterServiceType t in c.Helicopters.All) all.Add(("transport." + t.Id, TransportGroups.Id(TransportGroups.Of(t))));
            return all;
        }

        [Test]
        public void EveryTransportToolIsInOneNamedRowOfItsTab()
        {
            DockCatalog dock = DockDefaults.Build();
            TransportContent content = Base();
            List<(string id, string tab)> listed = Listed(content);
            Assert.That(listed.Count, Is.GreaterThan(content.Facilities.Count), "every catalogue is read");
            Assert.That(listed.Select(l => l.id), Is.Unique, "one tool a type");

            foreach ((string id, string tab) in listed)
            {
                DockPlace place = dock.Resolve(id, "Buses", DockDefaults.Transport, tab);
                Assert.That(place.Tab, Is.EqualTo(tab), id);
                Assert.That(place.Section, Is.Not.Null, id + " is in no row of " + tab);
                Assert.That(dock.SectionsOf(DockDefaults.Transport, tab).Select(s => s.Id), Has.Member(place.Section), id);
                // One row: no section of another tab names it.
                Assert.That(dock.AllSections.Where(s => s.Tab != tab && s.Tools.Contains(id)), Is.Empty, id);
            }
        }

        [Test]
        public void ARowCarriesTheNameOfItsKindFromTheDock()
        {
            DockCatalog dock = DockDefaults.Build();
            foreach (string tab in DockDefaults.TransportTabs)
            {
                foreach (DockSection s in dock.SectionsOf(DockDefaults.Transport, tab))
                {
                    Assert.That(s.Name, Is.Not.Empty, s.ToString());
                    Assert.That(s.Icon, Is.Not.Empty, s.ToString());
                }
            }

            Assert.That(dock.Section("transport", "metro-and-light-rail", "monorail").Name, Is.Not.Empty);
            Assert.That(dock.Section("transport", "funiculars", "funiculars").Name, Is.Not.Empty);
        }

        [Test]
        public void AFacilityOfAnotherIdFindsItsRowByTheKindOfLineItServes()
        {
            DockCatalog dock = DockDefaults.Build();
            var tramDepot = new TransportFacilityType { Id = "someone.tramshed", Kind = TransportFacilityKind.TramDepot };
            Assert.That(TransportRows.ModeOf(tramDepot), Is.EqualTo("tram"));
            Assert.That(TransportRows.SectionOf(dock, "trams", "transport.someone.tramshed", TransportRows.ModeOf(tramDepot)), Is.EqualTo("trams"));

            var coach = new TransportFacilityType { Id = "someone.coachyard", Kind = TransportFacilityKind.CoachTerminal };
            Assert.That(TransportRows.SectionOf(dock, "buses", "transport.someone.coachyard", TransportRows.ModeOf(coach)), Is.EqualTo("coaches"));

            var metro = new TransportFacilityType { Id = "someone.undergroundyard", Kind = TransportFacilityKind.RailDepot, Yards = new[] { "metro" } };
            Assert.That(TransportRows.SectionOf(dock, "metro-and-light-rail", "transport.someone.undergroundyard", TransportRows.ModeOf(metro)), Is.EqualTo("metro"));

            var light = new TransportFacilityType { Id = "someone.lightyard", Kind = TransportFacilityKind.RailDepot, Yards = new[] { "light_rail" } };
            Assert.That(TransportRows.ModeOf(light), Is.EqualTo("light-rail"));

            // A mode of another tab is not a row of this one; a car park has no kind of line.
            Assert.That(TransportRows.SectionOf(dock, "buses", "transport.someone.tramshed", "tram"), Is.Null);
            Assert.That(TransportRows.ModeOf(new TransportFacilityType { Kind = TransportFacilityKind.SurfaceParking }), Is.Null);
        }

        [Test]
        public void APackagesFerryCableCarFunicularAndMonorailFindTheirRowByKind()
        {
            DockCatalog dock = DockDefaults.Build();
            // The modes FerryHud, RopewayHud and PathToolsHud pass to TransportHud.List, for ids no section names.
            Assert.That(TransportRows.SectionOf(dock, "water", "transport.someone.hovercraft", "ferry"), Is.EqualTo("ferries"));
            Assert.That(TransportRows.SectionOf(dock, "cable-cars", "transport.someone.gondola", "cable-car"), Is.EqualTo("cable-cars"));
            Assert.That(TransportRows.SectionOf(dock, "funiculars", "transport.someone.incline", "funicular"), Is.EqualTo("funiculars"));
            Assert.That(TransportRows.SectionOf(dock, "metro-and-light-rail", "transport.someone.beam", "monorail"), Is.EqualTo("monorail"));
            // A package that groups its type in another tab gets no row of the wrong tab.
            Assert.That(TransportRows.SectionOf(dock, "air", "transport.someone.hovercraft", "ferry"), Is.Null);
        }

        [Test]
        public void TheRowsOfAPackagesDockAreUsedToo()
        {
            DockCatalog dock = DockDefaults.Build();
            dock.Add(new DockSection { Category = "transport", Tab = "trams", Id = "heritage", Name = "Heritage trams", Icon = "tram-front", Order = 5, Modes = { "heritage-tram" } });
            Assert.That(TransportRows.SectionOf(dock, "trams", "transport.someone.shed", "heritage-tram"), Is.EqualTo("heritage"));
        }
    }
}
