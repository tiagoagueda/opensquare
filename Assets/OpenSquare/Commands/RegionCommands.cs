using System;
using System.Collections.Generic;
using OpenSquare.Core.Regions;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Changes which world regions the running game shows (#962): back to the
    /// place's (<see cref="Place"/>), every region (<see cref="All"/>) or the
    /// place's plus the regions named in <see cref="Extra"/>. Only a sandbox
    /// game adds regions; elsewhere the place decides and only
    /// <see cref="Place"/> applies. A command because what shows changes what
    /// grows and drives, and every machine must change it at the same tick.
    /// </summary>
    public sealed class SetWorldRegionsCommand : ISimCommand, IValidatedCommand
    {
        public readonly string[] Extra;
        public readonly bool All;
        public readonly bool Place;

        public SetWorldRegionsCommand(string[] extra, bool all, bool place)
        {
            Extra = extra ?? Array.Empty<string>();
            All = all;
            Place = place;
        }

        /// <summary>Whether it was applied (false outside sandbox mode when it adds regions).</summary>
        public bool Applied { get; private set; }

        public string Validate()
        {
            // A decoded command has no constructor run, so Extra may be null (none) or hold anything.
            if (Extra == null) return null;
            string count = CommandLimits.Count("regions", Extra, WorldRegions.Count);
            if (count != null) return count;
            foreach (string r in Extra)
            {
                if (!WorldRegions.IsId(r)) return "a region is not a world region id";
            }

            return null;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            GameSetup setup = GameSetup.Current;
            bool adds = !Place && (All || (Extra != null && Extra.Length > 0));
            if (setup == null || (adds && setup.Mode != GameMode.Sandbox)) return;

            var extra = new List<string>();
            if (!Place && Extra != null)
            {
                foreach (string r in Extra)
                {
                    if (WorldRegions.IsId(r) && !extra.Contains(r)) extra.Add(r);
                }
            }

            setup.ChosenRegions = extra.ToArray();
            setup.AllRegions = !Place && All;
            TrafficSides sides = setup.TrafficSides; // a running game keeps its sides of the road
            GameRegions.Choose(setup, MapSession.Current);
            setup.TrafficSides = sides;
            GameRegions.Apply(setup);
            Applied = true;
        }
    }
}
