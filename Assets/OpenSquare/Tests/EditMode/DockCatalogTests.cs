using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using OpenSquare.Core.Dock;
using OpenSquare.Core.Modding;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;

namespace OpenSquare.Tests
{
    /// <summary>The build dock as data (issues #459, #461, #419): categories, tabs, sections and where each tool goes.</summary>
    public class DockCatalogTests
    {
        static DockCatalog Dock() => DockDefaults.Build();

        [Test]
        public void TheGamesOwnDockIsSound()
        {
            DockCatalog dock = Dock();
            Assert.That(dock.Check(), Is.Empty);
            Assert.That(dock.Categories.Select(c => c.Id), Is.EqualTo(new[] { "roads", "transport", "zones", "utilities", "services", "landscape", "more" }));
            foreach (DockCategory c in dock.Categories)
            {
                Assert.That(c.Name, Is.Not.Empty, c.Id);
                Assert.That(c.Icon, Is.Not.Empty, c.Id);
                Assert.That(dock.TabsOf(c.Id), Is.Not.Empty, c.Id);
                Assert.That(c.PictureKey, Is.EqualTo("dock/" + c.Id));
            }

            foreach (DockTab t in dock.AllTabs)
            {
                Assert.That(t.Name, Is.Not.Empty, t.ToString());
                Assert.That(t.Icon, Is.Not.Empty, t.ToString());
            }

            Assert.That(dock.Section("transport", "rail", "high-speed").PictureKey, Is.EqualTo("dock/transport/rail/high-speed"));
        }

        [Test]
        public void TheTransportTabsAreTheNineGroupsInTheirOrder()
        {
            DockCatalog dock = Dock();
            string[] groups = Enum.GetValues(typeof(TransportGroup)).Cast<TransportGroup>()
                .Where(g => g != TransportGroup.Auto).Select(TransportGroups.Id).ToArray();
            Assert.That(dock.TabsOf("transport").Select(t => t.Id), Is.EqualTo(groups));
            Assert.That(DockDefaults.TransportTabs, Is.EqualTo(groups));
        }

        [Test]
        public void EveryTransitModeHasOnePlaceInTransport()
        {
            DockCatalog dock = Dock();
            foreach (TransitMode mode in Enum.GetValues(typeof(TransitMode)))
            {
                string id = TransportContent.KebabCase(mode.ToString());
                DockPlace? place = dock.PlaceOfMode(id);
                Assert.That(place, Is.Not.Null, id);
                Assert.That(place.Value.Category, Is.EqualTo("transport"), id);
            }

            Assert.That(dock.PlaceOfMode("high-speed-rail"), Is.EqualTo(new DockPlace("transport", "rail", "high-speed")));
            Assert.That(dock.PlaceOfMode("monorail"), Is.EqualTo(new DockPlace("transport", "metro-and-light-rail", "monorail")));
            Assert.That(dock.PlaceOfMode("rack-railway"), Is.EqualTo(new DockPlace("transport", "funiculars", "rack")));
            Assert.That(dock.PlaceOfMode("hovercraft"), Is.Null);
            Assert.That(dock.ModesOf("transport", "trams"), Is.EquivalentTo(new[] { "tram", "trolleybus" }));
        }

        [Test]
        public void TodaysGroupsMapOntoTabs()
        {
            DockCatalog dock = Dock();
            Assert.That(dock.OfGroup("Buses"), Is.EqualTo(("transport", "buses")));
            Assert.That(dock.OfGroup("Tracks"), Is.EqualTo(("transport", "rail")));
            Assert.That(dock.OfGroup("Parking"), Is.EqualTo(("roads", "parking")));
            Assert.That(dock.OfGroup("ZoningShape"), Is.EqualTo(("zones", "zones")));
            Assert.That(dock.OfGroup("Walls and canals"), Is.EqualTo(("landscape", "waterworks")));
            Assert.That(dock.OfGroup("Storm drains"), Is.EqualTo(("utilities", "storm")));
            Assert.That(dock.OfGroup("Someone's plugin"), Is.EqualTo(("more", "plugins")));
            Assert.That(dock.OfGroup(null), Is.EqualTo(("more", "plugins")));
        }

        [Test]
        public void SingleToolsMoveOutOfTheirGroupsTab()
        {
            DockCatalog dock = Dock();
            Assert.That(dock.Resolve("road.bridge.viaduct", "Roads"), Is.EqualTo(new DockPlace("roads", "bridges")));
            Assert.That(dock.Resolve("transport.airport.tower", "Transport"), Is.EqualTo(new DockPlace("transport", "air", "airport-buildings")));
            Assert.That(dock.Resolve("transport.airport.restricted-remove", "Transport"), Is.EqualTo(new DockPlace("transport", "air", "navigation-aids")));
            Assert.That(dock.Resolve("transport.airport.runway", "Transport"), Is.EqualTo(new DockPlace("transport", "air", "airports")));
            Assert.That(dock.Resolve("transport.airport.cargo-shed", "Transport"), Is.EqualTo(new DockPlace("transport", "air", "air-cargo")));
            Assert.That(dock.Resolve("road.roundabout", "Roads"), Is.EqualTo(new DockPlace("roads", "junctions")));
            Assert.That(dock.Resolve("road.straight", "Roads"), Is.EqualTo(new DockPlace("roads", "roads")));
            Assert.That(dock.Resolve("planning.districts", "Planning"), Is.EqualTo(new DockPlace("zones", "districts")));
            Assert.That(dock.Resolve("planning.landuse", "Planning"), Is.EqualTo(new DockPlace("zones", "plan")));
            Assert.That(dock.Resolve("terrain.geology", "Terrain"), Is.EqualTo(new DockPlace("landscape", "geology")));
            Assert.That(dock.Resolve("god.disasters", "City"), Is.EqualTo(new DockPlace("more", "disasters")));
            Assert.That(dock.Resolve("scenario.editor", "City"), Is.EqualTo(new DockPlace("more", "scenario")));
            Assert.That(dock.Resolve("track.straight", "Tracks"), Is.EqualTo(new DockPlace("transport", "rail")));
        }

        [Test]
        public void TransportToolsGoToTheirGroupAndSection()
        {
            DockCatalog dock = Dock();
            // As TransportHud lists a catalogue type: its group's tab, the section from the dock.
            Assert.That(dock.Resolve("transport.rail.station.highspeed", "Buses", "transport", "rail"), Is.EqualTo(new DockPlace("transport", "rail", "high-speed")));
            Assert.That(dock.Resolve("transport.rail.station", "Buses", "transport", "rail"), Is.EqualTo(new DockPlace("transport", "rail", "heavy")));
            Assert.That(dock.Resolve("transport.metro.lightrail.depot", "Buses", "transport", "metro-and-light-rail").Section, Is.EqualTo("light-rail"));
            Assert.That(dock.Resolve("transport.metro.depot", "Buses", "transport", "metro-and-light-rail").Section, Is.EqualTo("metro"));
            Assert.That(dock.Resolve("transport.bus.brt", "Buses", "transport", "buses").Section, Is.EqualTo("brt"));
            Assert.That(dock.Resolve("transport.parking.garage", "Parking", "transport", "individual").Section, Is.EqualTo("parking"));
            // A package's type that names another group: no section of the wrong tab.
            Assert.That(dock.Resolve("transport.bus.someone-boat", "Buses", "transport", "water"), Is.EqualTo(new DockPlace("transport", "water")));

            // Tools that are not catalogue types: by their id.
            Assert.That(dock.Resolve("transport.ferry.remove", "Buses"), Is.EqualTo(new DockPlace("transport", "water", "ferries")));
            Assert.That(dock.Resolve("transport.ski.run.piste", "Buses"), Is.EqualTo(new DockPlace("transport", "cable-cars", "ski")));
            Assert.That(dock.Resolve("transport.heli.corridor", "Buses"), Is.EqualTo(new DockPlace("transport", "air", "helicopters")));
            Assert.That(dock.Resolve("transport.sea.berth", "Buses"), Is.EqualTo(new DockPlace("transport", "air", "seaplanes")));
            Assert.That(dock.Resolve("transport.sea.shuttle", "Buses", "transport", "air"), Is.EqualTo(new DockPlace("transport", "air", "seaplanes")));
            Assert.That(dock.Resolve("transport.airport.remove", "Buses"), Is.EqualTo(new DockPlace("transport", "air", "airports")));
            Assert.That(dock.Resolve("transport.robotaxi.area.draw", "Buses"), Is.EqualTo(new DockPlace("transport", "individual", "taxis")));
            Assert.That(dock.Resolve("transport.lift.remove", "Buses"), Is.EqualTo(new DockPlace("transport", "funiculars", "lifts")));
            Assert.That(dock.Resolve("transport.bus.line", "Buses"), Is.EqualTo(new DockPlace("transport", "buses", "buses")));
            // Tankers (#428, #592): the jetty and its tank farm are listed under Water, Cargo ships and ports.
            Assert.That(dock.Resolve("props.asset.core.europe-ports/tanker-jetty", "Props"), Is.EqualTo(new DockPlace("transport", "water", "cargo")));
            Assert.That(dock.Resolve("props.asset.core.europe-ports/tank-farm", "Props"), Is.EqualTo(new DockPlace("transport", "water", "cargo")));
        }

        [Test]
        public void SharedToolsShowInEachTabTheyServe()
        {
            DockCatalog dock = Dock();
            DockPlace line = dock.Resolve("transport.lines.panel", "Buses");
            Assert.That(line, Is.EqualTo(new DockPlace("transport", "buses")));
            Assert.That(dock.PlacesOf("transport.lines.panel", line).Select(p => p.Tab),
                Is.EqualTo(new[] { "buses", "rail", "metro-and-light-rail", "trams", "air" }));

            DockPlace track = dock.Resolve("track.curved", "Tracks");
            Assert.That(dock.PlacesOf("track.curved", track).Select(p => p.Tab), Is.EqualTo(new[] { "rail", "metro-and-light-rail", "trams" }));

            // Car parks: an individual mode of transport, and a use of the kerb.
            DockPlace park = dock.Resolve("transport.parking.surface", "Parking", "transport", "individual");
            Assert.That(dock.PlacesOf("transport.parking.surface", park).Select(p => p.ToString()),
                Is.EqualTo(new[] { "transport/individual/parking", "roads/parking" }));
            Assert.That(dock.Resolve("transport.remove.Parking", "Parking"), Is.EqualTo(new DockPlace("transport", "individual", "parking")));
        }

        [Test]
        public void TheFreightToolsShareARow()
        {
            DockCatalog dock = Dock();
            foreach (string id in new[] { "transport.rail.freight.yard", "transport.rail.freight.preset", "transport.remove.freight" })
            {
                Assert.That(dock.Resolve(id, "Tracks"), Is.EqualTo(new DockPlace("transport", "rail", "freight")), id);
            }
        }

        [Test]
        public void AnEntrysOwnPlaceWins()
        {
            DockCatalog dock = Dock();
            // A service type names its tab (its category), not its category: the group's category with it.
            Assert.That(dock.Resolve("services.type.health.clinic", "Services", null, "health"), Is.EqualTo(new DockPlace("services", "health")));
            Assert.That(dock.Resolve("god.disasters", "City", "landscape", "terrain"), Is.EqualTo(new DockPlace("landscape", "terrain")));
            // A category and no tab: the category's first tab.
            Assert.That(dock.Resolve("x", "Someone's", "utilities"), Is.EqualTo(new DockPlace("utilities", "electricity")));
        }

        [Test]
        public void TheLongestPatternWinsThenTheLatest()
        {
            var dock = new DockCatalog();
            dock.Add(new DockCategory { Id = "c", Name = "C" });
            DockTab a = Tab("c", "a", "x.*");
            DockTab b = Tab("c", "b", "x.y.*");
            DockTab exact = Tab("c", "exact", "x.y");
            dock.Add(a);
            dock.Add(b);
            dock.Add(exact);
            Assert.That(dock.Place("x.z")?.Tab, Is.EqualTo("a"));
            Assert.That(dock.Place("x.y.z")?.Tab, Is.EqualTo("b"));
            Assert.That(dock.Place("x.y")?.Tab, Is.EqualTo("exact"));
            Assert.That(dock.Place("w"), Is.Null);

            dock.Add(Tab("c", "later", "x.*"));
            Assert.That(dock.Place("x.z")?.Tab, Is.EqualTo("later"), "a tie goes to the latest added");
            a.Tools.Add("x.q");
            dock.Touch(a);
            Assert.That(dock.Place("x.q")?.Tab, Is.EqualTo("a"));
        }

        static DockTab Tab(string category, string id, params string[] tools)
        {
            var tab = new DockTab { Category = category, Id = id, Name = id };
            tab.Tools.AddRange(tools);
            return tab;
        }

        [Test]
        public void APackageAddsACategoryATabAndASection()
        {
            DockCatalog dock = Dock();
            var errors = new List<string>();
            int taken = DockContent.AddFile(dock, "someone.space", "someone.space: dock.toml", @"
[""transport/space/orbital""]
name = ""Orbital lifts""
modes = [""space-elevator""]
tools = [""transport.someone.elevator*""]

[""transport/space""]
name = ""Spaceports""
icon = ""plane-takeoff""
order = 9
groups = [""Spaceports""]
tools = [""transport.someone.*""]
also = [""transport.lines.panel""]

[""harbour""]
name = ""Harbour""
icon = ""waves""
order = 7

[""harbour/quays""]
name = ""Quays""
", errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            Assert.That(taken, Is.EqualTo(4));
            Assert.That(dock.Check(), Is.Empty, string.Join("\n", dock.Check()));
            Assert.That(dock.Categories.Last().Id, Is.EqualTo("harbour"));
            Assert.That(dock.Category("harbour").Package, Is.EqualTo("someone.space"));
            Assert.That(dock.TabsOf("transport").Last().Id, Is.EqualTo("space"));
            Assert.That(dock.OfGroup("Spaceports"), Is.EqualTo(("transport", "space")));
            Assert.That(dock.Resolve("transport.someone.pad", null), Is.EqualTo(new DockPlace("transport", "space")));
            Assert.That(dock.Resolve("transport.someone.elevator.base", null), Is.EqualTo(new DockPlace("transport", "space", "orbital")));
            Assert.That(dock.PlaceOfMode("space-elevator"), Is.EqualTo(new DockPlace("transport", "space", "orbital")));
            Assert.That(dock.PlacesOf("transport.lines.panel", new DockPlace("transport", "buses")).Select(p => p.Tab), Has.Member("space"));
        }

        [Test]
        public void APackageChangesWhatItNamesAndTakesOverGroupsAndModes()
        {
            DockCatalog dock = Dock();
            var errors = new List<string>();
            DockContent.AddFile(dock, "someone.tidy", "t.toml", @"
[""transport/rail""]
tools = [""transport.someone.halt""]

[""transport/rail/heavy""]
order = 9

[""more/city""]
groups = [""Props""]

[""transport/buses/buses""]
modes = [""trolleybus""]
", errors);
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            DockTab rail = dock.Tab("transport", "rail");
            Assert.That(rail.Name, Is.EqualTo("Rail"), "a key left out stays");
            Assert.That(rail.Groups, Is.EqualTo(new[] { "Tracks" }));
            Assert.That(dock.Resolve("transport.someone.halt", null), Is.EqualTo(new DockPlace("transport", "rail")));
            Assert.That(dock.SectionsOf("transport", "rail").Last().Id, Is.EqualTo("heavy"));
            Assert.That(dock.OfGroup("Props"), Is.EqualTo(("more", "city")));
            Assert.That(dock.Tab("landscape", "props").Groups, Is.Empty);
            Assert.That(dock.PlaceOfMode("trolleybus"), Is.EqualTo(new DockPlace("transport", "buses", "buses")));
            Assert.That(dock.Check(), Is.Empty, string.Join("\n", dock.Check()));
        }

        [Test]
        public void ABrokenTableIsLeftOutAndSaysWhy()
        {
            DockCatalog dock = Dock();
            var errors = new List<string>();
            int taken = DockContent.AddFile(dock, "p", "p: d.toml", @"
[""nowhere/tab""]
name = ""Lost""

[""transport/rail/heavy/deeper""]
name = ""Too deep""

[""transport/fresh""]
icon = ""bus""

[""transport/rail/odd""]
name = ""Odd""
groups = [""Roads""]

[""roads""]
colour = ""red""

[""transport/wild""]
name = ""Wild""
tools = [""a*b""]

[""Transport""]
name = ""Capital""
", errors);
            Assert.That(taken, Is.EqualTo(0));
            Assert.That(errors, Has.Count.EqualTo(7), string.Join("\n", errors));
            Assert.That(errors.All(e => e.StartsWith("p: d.toml", StringComparison.Ordinal)));
            Assert.That(errors, Has.Some.Contains("there is no category 'nowhere'"));
            Assert.That(errors, Has.Some.Contains("needs a name"));
            Assert.That(errors, Has.Some.Contains("unknown key 'colour'"));
            Assert.That(errors, Has.Some.Contains("not groups"));
            Assert.That(errors, Has.Some.Contains("only at its end"));
            Assert.That(dock.Check(), Is.Empty);

            errors.Clear();
            DockContent.AddFile(dock, "p", "p: e.toml", "[\"a\"\n", errors);
            Assert.That(errors.Single(), Does.StartWith("p: e.toml: line"));
        }

        [Test]
        public void AGameLoadsTheGamesOwnThenEachPackagesFiles()
        {
            string dir = Path.Combine(Path.GetTempPath(), "os-dock-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(dir, "hud"));
            try
            {
                File.WriteAllText(Path.Combine(dir, ModManifest.FileName),
                    "id = \"someone.dock\"\nname = \"Dock\"\nversion = \"1.0.0\"\ndock = [\"hud/dock.toml\", \"hud/missing.toml\"]\n");
                File.WriteAllText(Path.Combine(dir, "hud", "dock.toml"), "[\"landscape/beaches\"]\nname = \"Beaches\"\nicon = \"sun\"\ntools = [\"plugin.someone.dock/*\"]\n");
                var errors = new List<string>();
                DockCatalog dock;
                using (ModPackage mod = ModPackage.Open(dir))
                {
                    dock = DockContent.Load(new[] { mod }, errors);
                }

                Assert.That(errors.Single(), Is.EqualTo("someone.dock: hud/missing.toml is listed under dock but is not in the package"));
                Assert.That(dock.Tab("landscape", "beaches").Package, Is.EqualTo("someone.dock"));
                Assert.That(dock.Resolve("plugin.someone.dock/sand/rake", "Plugins"), Is.EqualTo(new DockPlace("landscape", "beaches")));
                Assert.That(dock.Categories, Has.Count.EqualTo(7));
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [Test]
        public void IdsAreShortKebabCase()
        {
            Assert.That(DockCatalog.IsValidId("metro-and-light-rail"), Is.True);
            Assert.That(DockCatalog.IsValidId("Rail"), Is.False);
            Assert.That(DockCatalog.IsValidId("a/b"), Is.False);
            Assert.That(DockCatalog.IsValidId(""), Is.False);
            Assert.That(DockCatalog.IsValidId(new string('a', 65)), Is.False);
        }
    }
}
