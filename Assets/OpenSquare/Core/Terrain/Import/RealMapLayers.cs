using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Terrain.Import
{
    /// <summary>
    /// Which of a real place's layers <c>RealMapBuilder.Build</c> downloads
    /// and imports, as the developer switch <c>-osrealmaplayers</c> names them
    /// (issue #1098): a list such as <c>water,streets</c>. The elevation is always
    /// there. <c>streets</c> brings the railways and the transport routes with
    /// the streets (one download); <c>railways</c> and <c>rail</c> say the same.
    /// <c>all</c> is every layer, <c>none</c> the elevation alone. Without the
    /// switch, every layer, as from the menu. Unity-free.
    /// </summary>
    public struct RealMapLayers
    {
        public bool Water, LandUse, Boundary, Buildings, Streets, Plots, Geology;

        /// <summary>The real sea floor from open sea-floor grids (issue #1266); without it the sea is a flat 4 m deep.</summary>
        public bool SeaFloor;

        /// <summary>Every layer: what a map built from the menu has.</summary>
        public static RealMapLayers All => new RealMapLayers
        {
            Water = true, LandUse = true, Boundary = true, Buildings = true, Streets = true, Plots = true, Geology = true,
            SeaFloor = true,
        };

        /// <summary>The names the switch takes, each with the layer it turns on.</summary>
        public static readonly string[] Names = { "water", "landuse", "boundary", "buildings", "streets", "plots", "geology", "seafloor" };

        /// <summary>
        /// Reads a comma-separated list of layer names (case and spaces ignored).
        /// False, with what is wrong, for an empty list or a name it does not know.
        /// </summary>
        public static bool TryParse(string text, out RealMapLayers layers, out string error)
        {
            layers = default;
            error = null;
            if (string.IsNullOrWhiteSpace(text))
            {
                error = "no layers named (use none for the elevation alone)";
                return false;
            }

            var unknown = new List<string>();
            foreach (string raw in text.Split(','))
            {
                string name = raw.Trim().ToLowerInvariant();
                switch (name)
                {
                    case "": break;
                    case "all": layers = All; break;
                    case "none": break;
                    case "water": layers.Water = true; break;
                    case "landuse":
                    case "land-use": layers.LandUse = true; break;
                    case "boundary":
                    case "boundaries": layers.Boundary = true; break;
                    case "buildings": layers.Buildings = true; break;
                    case "streets":
                    case "railways":
                    case "rail": layers.Streets = true; break;
                    case "plots": layers.Plots = true; break;
                    case "geology": layers.Geology = true; break;
                    case "seafloor":
                    case "sea-floor": layers.SeaFloor = true; break;
                    default: unknown.Add(raw.Trim()); break;
                }
            }

            if (unknown.Count > 0)
            {
                error = "unknown layer(s) " + string.Join(", ", unknown) + "; known: " + string.Join(", ", Names) + ", all, none";
                return false;
            }

            return true;
        }

        /// <summary>The layers on, as the switch would name them ("water,streets"), or "none".</summary>
        public override string ToString()
        {
            var on = new List<string>();
            if (Water) on.Add("water");
            if (LandUse) on.Add("landuse");
            if (Boundary) on.Add("boundary");
            if (Buildings) on.Add("buildings");
            if (Streets) on.Add("streets");
            if (Plots) on.Add("plots");
            if (Geology) on.Add("geology");
            if (SeaFloor) on.Add("seafloor");
            return on.Count == 0 ? "none" : string.Join(",", on);
        }
    }
}
