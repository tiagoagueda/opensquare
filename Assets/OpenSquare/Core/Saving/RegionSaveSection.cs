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

        /// <summary>Makes a setup's regions the running game's: what shows (<see cref="ActiveRegions"/>) and the kit whose models are placed.</summary>
        public static void Apply(GameSetup setup)
        {
            if (setup == null)
            {
                ActiveRegions.Reset();
                RegionKitCatalog.ChooseNone();
                Calendar.RestDays.SetMapCountry(null); // issue #773
                Festivities.RegionCalendars.Force(string.Empty); // issues #761, #785
                return;
            }

            ActiveRegions.Set(setup.Regions, setup.AllRegions, setup.MapCountry);
            RegionKitCatalog.Choose(KitCountry(setup), setup.Regions ?? Array.Empty<string>());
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
