using System;
using System.Collections.Generic;
using OpenSquare.Core.Regions;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Core.Saving
{
    /// <summary>
    /// Which world regions a game shows (#962): chosen when a new game starts
    /// (<see cref="Choose"/>) and made the running game's by <see cref="Apply"/>,
    /// at the start and when a save is read.
    /// </summary>
    public static class GameRegions
    {
        /// <summary>
        /// Fills a new game's <see cref="GameSetup.Regions"/>, <see cref="GameSetup.AllRegions"/> and
        /// <see cref="GameSetup.MapCountry"/> from its map and the ruleset in force
        /// (<see cref="ActiveRegions.Resolve"/>). Where the player kept the default sides of the
        /// road and the kit of the map's country keeps left (<c>traffic = "left"</c>), every mode
        /// keeps left. The same on every machine: it reads only the setup, the map and the content.
        /// </summary>
        public static void Choose(GameSetup setup, TerrainMap map)
        {
            if (setup == null) return;
            MapDefinition d = map != null ? map.Definition : default;
            bool geographic = map != null && d.IsGeographic;
            string country = geographic ? Rail.RailRules.CleanCountry(map.Territory?.Country) : string.Empty;
            bool all = setup.AllRegions;
            setup.Regions = ActiveRegions.Resolve(RegionPlaces.Current, geographic, country, d.CentreLatitude, d.CentreLongitude,
                ActiveRegions.RulesetRegions, BuildingStyles.RulesetCountry, setup.ChosenRegions, setup.Mode == GameMode.Sandbox, ref all);
            setup.AllRegions = all;
            setup.MapCountry = country;

            TrafficSide? side = RegionKitCatalog.Current.TrafficFor(KitCountry(setup));
            if (side.HasValue && setup.TrafficSides.Equals(TrafficSides.Default))
            {
                setup.TrafficSides = new TrafficSides { Road = side.Value, HeavyRail = side.Value, LightRail = side.Value, Tram = side.Value, Metro = side.Value };
            }
        }

        /// <summary>The country whose kit a game uses: the map's, else the ruleset's.</summary>
        public static string KitCountry(GameSetup setup) =>
            !string.IsNullOrEmpty(setup?.MapCountry) ? setup.MapCountry : BuildingStyles.RulesetCountry ?? string.Empty;

        /// <summary>The country the figures of people are of for a new game on a map (issue #1870), as <see cref="KitCountry"/>: the map's, else the ruleset's.</summary>
        public static string CountryOf(TerrainMap map)
        {
            string country = map != null && map.Definition.IsGeographic ? Rail.RailRules.CleanCountry(map.Territory?.Country) : string.Empty;
            return string.IsNullOrEmpty(country) ? BuildingStyles.RulesetCountry ?? string.Empty : country;
        }

        /// <summary>
        /// A game's home regions: its map's place, else its ruleset's (<see cref="ActiveRegions.Resolve"/>),
        /// without what a sandbox player adds. Worked out again from the map and the ruleset, so it needs no save of its own.
        /// </summary>
        public static string[] Home(GameSetup setup, TerrainMap map)
        {
            MapDefinition d = map != null ? map.Definition : default;
            bool all = false;
            return ActiveRegions.Resolve(RegionPlaces.Current, map != null && d.IsGeographic, setup?.MapCountry, d.CentreLatitude, d.CentreLongitude,
                ActiveRegions.RulesetRegions, BuildingStyles.RulesetCountry, null, false, ref all);
        }

        /// <summary>
        /// Makes a setup's regions the running game's: what shows (<see cref="ActiveRegions"/>), the kit whose models,
        /// signs and markings are used, with the currency money is shown in (<see cref="Currency.Choose"/>, issue #1629),
        /// and the looks assets are drawn in (<see cref="Assets.RegionLooks"/>). The last two follow the
        /// home regions alone, so a sandbox player's extra regions change neither, and a map with every
        /// region home has the game's own. <paramref name="map"/> is the game's map, the open one when null.
        /// </summary>
        public static void Apply(GameSetup setup, TerrainMap map = null)
        {
            if (setup == null)
            {
                ActiveRegions.Reset();
                RegionKitCatalog.ChooseNone();
                Currency.ChooseNone();
                Assets.RegionLooks.Reset();
                Calendar.RestDays.SetMapCountry(null); // issue #773
                Festivities.RegionCalendars.Force(string.Empty); // issues #761, #785
                return;
            }

            ActiveRegions.Set(setup.Regions, setup.AllRegions, setup.MapCountry);
            map = map ?? MapSession.Current;
            string[] home = Home(setup, map);
            RegionKitCatalog.Choose(KitCountry(setup), home.Length < WorldRegions.Count ? home : Array.Empty<string>(), map != null && map.Definition.IsGeographic);
            Currency.Choose(RegionKitCatalog.InForce?.Currency);
            Assets.RegionLooks.Set(home, RegionKitCatalog.RegionOf(RegionKitCatalog.InForce), KitCountry(setup));
            Calendar.RestDays.SetMapCountry(setup.MapCountry); // issue #773
            Festivities.RegionCalendars.Choose(KitCountry(setup), setup.Regions ?? Array.Empty<string>()); // issues #761, #785
        }
    }

    /// <summary>
    /// The game's world regions (#962): <see cref="GameSetup.Regions"/>, the
    /// every-region switch and the map's country, read after <c>core.game</c>.
    /// A save from before it (no section) gets the regions a new game on its
    /// map and ruleset would (without the player's extra picks), which shows
    /// what it showed: no shipped asset named a region before.
    /// </summary>
    [SaveSection]
    public sealed class RegionSaveSection : SaveSection
    {
        public override string Id => "core.regions";
        public override int Version => 1;
        public override int Order => 21;

        public override void Write(SaveWriter w)
        {
            GameSetup s = GameSetup.Current;
            string[] regions = s.Regions ?? Array.Empty<string>();
            w.Out.Write(regions.Length);
            foreach (string r in regions) w.Out.Write(r ?? string.Empty);
            w.Out.Write(s.AllRegions);
            w.Out.Write(s.MapCountry ?? string.Empty);
        }

        public override void Read(SaveReader r)
        {
            GameSetup s = GameSetup.Current;
            var regions = new List<string>();
            int count = r.ReadCount(1, WorldRegions.Count, "the world regions");
            for (int i = 0; i < count; i++)
            {
                string id = r.In.ReadString();
                if (WorldRegions.IsId(id) && !regions.Contains(id)) regions.Add(id);
            }

            s.Regions = regions.ToArray();
            s.AllRegions = r.In.ReadBoolean();
            s.MapCountry = Rail.RailRules.CleanCountry(r.In.ReadString());
            GameRegions.Apply(s);
        }

        public override void ReadMissing(SaveReader r)
        {
            GameSetup s = GameSetup.Current;
            s.ChosenRegions = Array.Empty<string>();
            s.AllRegions = false;
            TrafficSides sides = s.TrafficSides; // a save keeps its sides
            GameRegions.Choose(s, MapSession.Current);
            s.TrafficSides = sides;
            GameRegions.Apply(s);
        }
    }
}
