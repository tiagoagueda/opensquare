using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Dock
{
    /// <summary>
    /// The game's own dock (issues #459, #461, #419): the seven categories,
    /// their tabs, the nine transport groups with their sections, and where
    /// each built-in tool goes. Packages add to it (<see cref="DockContent"/>).
    ///
    /// Tools are named by id, as tutorials and permissions know them; today's
    /// toolbar groups map whole onto a tab, and the ids below move single
    /// tools out of their group's tab. Pictures are Lucide icons until the
    /// rendered ones (#466, #468).
    /// </summary>
    public static class DockDefaults
    {
        public const string Roads = "roads";
        public const string Transport = "transport";
        public const string Zones = "zones";
        public const string Utilities = "utilities";
        public const string Services = "services";
        public const string Landscape = "landscape";
        public const string More = "more";

        /// <summary>The nine transport groups of #419, as tab ids (the same as <c>TransportGroups.Id</c>).</summary>
        public const string Rail = "rail", Metro = "metro-and-light-rail", Trams = "trams", Buses = "buses", Individual = "individual",
            Air = "air", Water = "water", CableCars = "cable-cars", Funiculars = "funiculars";

        /// <summary>The transport tabs, in their order.</summary>
        public static readonly string[] TransportTabs = { Rail, Metro, Trams, Buses, Individual, Air, Water, CableCars, Funiculars };

        /// <summary>
        /// The managers' tool ids: their buttons are on the Manage rail (#457), not tiles of the dock. They stay
        /// registered tools, so scripts and tutorials open them by id.
        /// </summary>
        public static readonly string[] Managers =
        {
            "economy.budget", "economy.economy", "politics.panel", "politics.team", "transport.lines.panel", "statistics",
            "planning.districts", "emergency", "notifications",
        };

        /// <summary>Whether the tool is a manager's, shown on the Manage rail rather than in the dock.</summary>
        public static bool IsManager(string toolId) => toolId != null && System.Array.IndexOf(Managers, toolId) >= 0;

        /// <summary>A fresh copy of the game's own dock.</summary>
        public static DockCatalog Build()
        {
            var dock = new DockCatalog();
            Categories(dock);
            RoadTabs(dock);
            TransportTabsAndSections(dock);
            ZoneTabs(dock);
            UtilityTabs(dock);
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(Services, "services", "Public services", "hospital", 0, "Services"));
            LandscapeTabs(dock);
            MoreTabs(dock);
            return dock;
        }

        static void Categories(DockCatalog dock)
        {
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockCategoryOf(Roads, "Roads", "route", 0));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockCategoryOf(Transport, "Transport", "train-front", 1));
            dock.Add(DockCategoryOf(Zones, "Zones and plan", "layout-grid", 2));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockCategoryOf(Utilities, "Utilities", "utility-pole", 3));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockCategoryOf(Services, "Services", "hospital", 4));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockCategoryOf(Landscape, "Landscape", "trees", 5));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockCategoryOf(More, "More", "ellipsis-vertical", 6));
        }

        static void RoadTabs(DockCatalog dock)
        {
            DockTab streets = DockTabOf(Roads, "roads", "Streets and roads", "route", 0, "Roads");
            streets.Also.AddRange(new[] { "road.freepath", "surface.plaza" }); // #701: in Landscape, and here beside the streets
            dock.Add(streets);
            DockTab junctions = DockTabOf(Roads, "junctions", "Junctions and roundabouts", "merge", 1);
            junctions.Tools.AddRange(new[] { "road.junction", "road.roundabout", "road.roundabout.*" });
            dock.Add(junctions);
            DockTab bridges = DockTabOf(Roads, "bridges", "Bridges and tunnels", "spline", 2);
            bridges.Tools.AddRange(new[] { "road.bridge.*", "road.dig.*", "road.bores.*", "road.tunnel.*" });
            dock.Add(bridges);
            // Car parks are an individual mode of transport (#419) and a use of the kerb (#461): both show them.
            DockTab parking = DockTabOf(Roads, "parking", "Parking", "square-parking", 3, "Parking");
            parking.Tools.AddRange(new[] { "road.parking.*", "road.bays.*", "road.charger.*" });
            parking.Also.AddRange(new[] { "transport.parking.*", "transport.car-share-station", "transport.remove.Parking" });
            dock.Add(parking);
            // TRANSLATORS: A tab of the roads dock: what is painted on roads (#1406). Short text: keep the translation short too
            DockTab markings = DockTabOf(Roads, "markings", "Road markings", "grid-3x3", 4, "Road markings");
            markings.Also.AddRange(new[] { "road.parking.*", "road.bays.*" }); // how the bays are marked
            dock.Add(markings);
        }

        static void TransportTabsAndSections(DockCatalog dock)
        {
            // The tools that serve every system: shown in each tab where they are of use.
            string[] shared = { "transport.bus.line", "transport.lines.panel", "transport.remove.Buses" };

            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockTab rail = DockTabOf(Transport, Rail, "Rail", "train-front", 0, "Tracks");
            rail.Also.AddRange(shared);
            dock.Add(rail);
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Rail, "heavy", "Passenger rail", "train-front", 0, new[] { "heavy-rail", "commuter-rail" },
                "transport.rail.station", "transport.rail.station.main", "transport.rail.station.underground", "transport.rail.depot");
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Rail, "high-speed", "High-speed rail", "gauge", 1, new[] { "high-speed-rail" }, "transport.rail.station.highspeed");
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Rail, "freight", "Freight", "warehouse", 2, new[] { "freight" }, "transport.rail.freight.*", "transport.rail.goods.*",
                "transport.remove.freight");
            DockSectionOf(dock, Rail, "future", "Maglev and vacuum tube", "wind", 3, new[] { "maglev", "vacuum-tube" }, "transport.maglev.*", "transport.tube.*");
            // Car shuttles (#1197): the terminal where road vehicles drive onto the trains.
            // TRANSLATORS: A section of the transport dock: car-shuttle terminals, where road vehicles drive onto trains (#1197). Short text: keep the translation short too
            DockSectionOf(dock, Rail, "shuttles", "Car shuttles", "car", 4, null, "transport.rail.shuttle.*");

            DockTab metro = DockTabOf(Transport, Metro, "Metro and light rail", "zap", 1);
            metro.Also.AddRange(shared);
            metro.Also.Add("track.*");
            metro.Also.Add("transport.stations.draw"); // the one station tool (#1389), in the Rail tab
            dock.Add(metro);
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Metro, "metro", "Metro", "zap", 0, new[] { "metro" }, "transport.metro.*");
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Metro, "light-rail", "Light rail", "tram-front", 1, new[] { "light-rail" }, "transport.lightrail.*", "transport.metro.lightrail.*", "transport.metro.tram.*");
            DockSectionOf(dock, Metro, "monorail", "Monorails and people movers", "train-front", 2, new[] { "monorail" }, "transport.monorail.*");

            DockTab trams = DockTabOf(Transport, Trams, "Trams and trolleybuses", "tram-front", 2);
            trams.Also.AddRange(shared);
            trams.Also.Add("track.*");
            trams.Also.Add("transport.stations.draw"); // the one station tool, for tram track of its own (#1389)
            dock.Add(trams);
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Trams, "trams", "Trams", "tram-front", 0, new[] { "tram" }, "transport.tram.*");
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Trams, "trolleybuses", "Trolleybuses", "zap", 1, new[] { "trolleybus" });

            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(Transport, Buses, "Buses", "bus", 3, "Buses"));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Buses, "buses", "Buses", "bus", 0, new[] { "bus" }, "transport.bus.*");
            DockSectionOf(dock, Buses, "brt", "Bus rapid transit", "bus-front", 1, null, "transport.bus.brt");
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Buses, "coaches", "Coaches", "bus-front", 2, new[] { "coach" }, "transport.coach.*");

            DockTab individual = DockTabOf(Transport, Individual, "Taxis and individual vehicles", "car-taxi-front", 4);
            dock.Add(individual);
            DockSectionOf(dock, Individual, "parking", "Parking", "square-parking", 0, null, "transport.parking.*", "transport.remove.Parking");
            DockSectionOf(dock, Individual, "sharing", "Car and bike sharing", "bike", 1, null, "transport.car-share-station");
            DockSectionOf(dock, Individual, "taxis", "Taxis and robotaxis", "car-taxi-front", 2, null, "transport.robotaxi.*");

            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockTab air = DockTabOf(Transport, Air, "Air", "plane-takeoff", 5);
            air.Also.Add("transport.lines.panel");   // the helicopter and seaplane lines, and the seaplane bases (#1437)
            dock.Add(air);
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Air, "airports", "Airports", "plane-takeoff", 0, null, "transport.airport.*");
            // TRANSLATORS: A section of the Air tab in the dock: the tower, fire station, fuel, hangars. Short text: keep the translation short too
            DockSectionOf(dock, Air, "airport-buildings", "Airport buildings", "warehouse", 1, null, "transport.airport.tower", "transport.airport.firestation",
                "transport.airport.deicing", "transport.airport.fuelfarm", "transport.airport.fuelrack", "transport.airport.fuelpipeline", "transport.airport.hydrant",
                "transport.airport.bowserbay", "transport.airport.hangar", "transport.airport.windsock").Picture = "glyph:warehouse"; // until a scene of its own is rendered
            // TRANSLATORS: A section of the Air tab in the dock: radio aids, radars, approach lights and restricted areas. Short text: keep the translation short too
            DockSectionOf(dock, Air, "navigation-aids", "Navigation and airspace", "radio-tower", 2, null, "transport.airport.ils", "transport.airport.lights", "transport.airport.papi",
                "transport.airport.rvr", "transport.airport.rnav", "transport.airport.gbas", "transport.airport.vor", "transport.airport.radar", "transport.airport.mlat",
                "transport.airport.groundradar", "transport.airport.metstation", "transport.airport.afis", "transport.airport.remotetower", "transport.airport.restricted*").Picture = "glyph:radio-tower"; // until a scene of its own is rendered
            // TRANSLATORS: A section of the airport tools: the sheds, rooms, truck docks and stands of the airport's freight (#1421). Short text: keep the translation short too
            DockSectionOf(dock, Air, "air-cargo", "Air cargo", "package", 3, null, "transport.airport.cargo-*").Picture = "glyph:package"; // until a scene of its own is rendered
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Air, "helicopters", "Helicopters", "plane-landing", 3, null, "transport.heli.*");
            // TRANSLATORS: A section of the transport dock: seaplane bases and lines (#1437). Short text: keep the translation short too
            DockSectionOf(dock, Air, "seaplanes", "Seaplanes", "waves", 4, null, "transport.sea.*");
            DockSectionOf(dock, Air, "tours", "Balloons and airships", "cloud-sun", 5, null, "transport.air.*");

            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockTab water = DockTabOf(Transport, Water, "Water", "waves", 6);
            dock.Add(water);
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Water, "ferries", "Ferries", "waves", 0, new[] { "ferry" }, "transport.ferry.*");
            // Tankers (#428, #592): the tanker jetty and the tank farm that fills from it are placed assets, listed here and not under props.
            DockSectionOf(dock, Water, "cargo", "Cargo ships and ports", "package", 1, null,
                "props.asset.core.europe-ports/tanker-jetty", "props.asset.core.europe-ports/tank-farm");
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Water, "cruise", "Cruise ships", "sun", 2, null);

            DockTab cable = DockTabOf(Transport, CableCars, "Cable cars and ski lifts", "cable-car", 7);
            dock.Add(cable);
            DockSectionOf(dock, CableCars, "cable-cars", "Cable cars and gondolas", "cable-car", 0, new[] { "cable-car" }, "transport.cable.*");
            DockSectionOf(dock, CableCars, "ski", "Ski lifts and runs", "mountain", 1, null, "transport.ski.*");

            DockTab funiculars = DockTabOf(Transport, Funiculars, "Funiculars and lifts", "mountain", 8);
            dock.Add(funiculars);
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Funiculars, "funiculars", "Funiculars", "mountain", 0, new[] { "funicular" }, "transport.funicular.*");
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Funiculars, "lifts", "Public lifts", "arrow-up-from-line", 1, null, "transport.lift.*");
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockSectionOf(dock, Funiculars, "rack", "Rack railways", "cog", 2, new[] { "rack-railway" });
        }

        static void ZoneTabs(DockCatalog dock)
        {
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(Zones, "zones", "Zones", "layout-grid", 0, "Zoning", "ZoningShape"));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(Zones, "plan", "Land-use plan", "map", 1, "Planning"));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockTab districts = DockTabOf(Zones, "districts", "Districts", "map-pinned", 2);
            districts.Tools.Add("planning.districts");
            dock.Add(districts);
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockTab protectedAreas = DockTabOf(Zones, "protected", "Protected areas", "shield", 3);
            protectedAreas.Tools.Add("planning.protected-views");
            dock.Add(protectedAreas);
        }

        static void UtilityTabs(DockCatalog dock)
        {
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(Utilities, "electricity", "Electricity", "zap", 0, "Electricity"));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(Utilities, "water", "Water", "droplet", 1, "Water"));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(Utilities, "sewage", "Sewage", "droplets", 2, "Sewage"));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(Utilities, "storm", "Storm drains", "cloud-rain", 3, "Storm drains"));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(Utilities, "gas", "Gas", "flame", 4, "Gas"));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(Utilities, "telecom", "Telecommunications", "radio-tower", 5, "Telecommunications"));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(Utilities, "heating", "District heating", "heater", 6, "District heating"));
            dock.Add(DockTabOf(Utilities, "parallel", "Networks in parallel", "rows-3", 7, "Parallel"));
        }

        static void LandscapeTabs(DockCatalog dock)
        {
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(Landscape, "terrain", "Terrain", "mountain", 0, "Terrain"));
            dock.Add(DockTabOf(Landscape, "waterworks", "Walls and canals", "waves", 1, "Walls and canals"));
            dock.Add(DockTabOf(Landscape, "props", "Trees and props", "trees", 2, "Props"));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockTab geology = DockTabOf(Landscape, "geology", "Geology", "gem", 3);
            geology.Tools.Add("terrain.geology");
            dock.Add(geology);
            // TRANSLATORS: A tab of the landscape dock: plazas, freehand paths, and ground painted with paving, strips and stamps (#701, #702). Short text: keep the translation short too
            dock.Add(DockTabOf(Landscape, "paving", "Plazas, paths and paint", "footprints", 4, "Surfaces"));
        }

        static void MoreTabs(DockCatalog dock)
        {
            dock.Add(DockTabOf(More, "city", "City", "building-2", 0, "City"));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(More, "politics", "Politics", "vote", 1, "Politics"));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(More, "underground", "Underground", "layers", 2, "Underground"));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockTab disasters = DockTabOf(More, "disasters", "Disasters", "siren", 3);
            disasters.Tools.Add("god.disasters");
            dock.Add(disasters);
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            DockTab scenario = DockTabOf(More, "scenario", "Scenario editor", "trophy", 4);
            scenario.Tools.Add("scenario.editor");
            dock.Add(scenario);
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(More, "camera", "Camera", "camera", 5, "Camera"));
            // TRANSLATORS: A text in the dock defaults. Short text: keep the translation short too
            dock.Add(DockTabOf(More, DockCatalog.FallbackTab, "Plugins", "package", 6, "Plugins"));
        }

        static DockCategory DockCategoryOf(string id, [Localised] string name, string icon, int order) =>
            new DockCategory { Id = id, Name = name, Icon = icon, Order = order };

        static DockTab DockTabOf(string category, string id, [Localised] string name, string icon, int order, params string[] groups)
        {
            var tab = new DockTab { Category = category, Id = id, Name = name, Icon = icon, Order = order };
            tab.Groups.AddRange(groups);
            return tab;
        }

        static DockSection DockSectionOf(DockCatalog dock, string tab, string id, [Localised] string name, string icon, int order, string[] modes, params string[] tools)
        {
            var section = new DockSection { Category = Transport, Tab = tab, Id = id, Name = name, Icon = icon, Order = order };
            if (modes != null) section.Modes.AddRange(modes);
            section.Tools.AddRange(tools);
            dock.Add(section);
            return section;
        }
    }
}
