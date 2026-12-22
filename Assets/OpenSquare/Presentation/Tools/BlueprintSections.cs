using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Blueprints;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Between a copy and its blueprint file (issue #688): a road's cross-section as preset text,
    /// laid out for right-hand traffic as a package's presets are, and back again for the city's
    /// own traffic side; a vertical mode by its name. Railway and tram track that has no preset
    /// file form keeps its preset's id, and comes back as that preset.
    /// </summary>
    public static class BlueprintSections
    {
        /// <summary>The id the preset text is written under; the road keeps its own preset's id when it comes back.</summary>
        const string TextId = "blueprint.section";

        static TrafficSides Sides => GameSetup.Current?.TrafficSides ?? default;

        /// <summary>A copy's road cross-section as the file keeps it: its preset's id and its preset text (empty when it has none).</summary>
        public static (string preset, string text) Of(object held)
        {
            if (!(held is CrossSection section)) return (string.Empty, string.Empty);
            string preset = section.Id ?? string.Empty;
            if (section.Network != TrackNetwork.Road) return (preset, string.Empty);
            var problems = new List<string>();
            string text = RoadPresetExport.ToFile(section, section.Name ?? preset, Sides.Road, problems, TextId);
            return (preset, text ?? string.Empty);
        }

        /// <summary>The cross-section to build from the file's preset id and text, for this city's traffic; null when neither gives one.</summary>
        public static object Make(string preset, string text)
        {
            if (!string.IsNullOrEmpty(text))
            {
                var roads = new List<RoadPresetData>();
                var problems = new List<string>();
                RoadPresetFile.Parse("blueprint", text, roads, new List<RailCrossSection>(), problems);
                if (problems.Count == 0 && roads.Count == 1)
                {
                    CrossSection made = RoadPresetLoader.ToCrossSection(roads[0], problems);
                    if (made != null && problems.Count == 0)
                    {
                        if (Sides.Road == TrafficSide.Left) made = made.Mirrored();
                        if (!string.IsNullOrEmpty(preset)) made.Id = preset;
                        return made;
                    }
                }
            }

            return string.IsNullOrEmpty(preset) ? null : RoadPresets.Get(preset, Sides);
        }

        /// <summary>The name of a vertical mode, as the file keeps it.</summary>
        public static string VerticalName(int mode) =>
            Enum.IsDefined(typeof(RoadVerticalMode), (byte)mode) ? ((RoadVerticalMode)mode).ToString() : RoadVerticalMode.FollowTerrain.ToString();

        /// <summary>The vertical mode named; -1 for a name this game does not know.</summary>
        public static int VerticalOf(string name) =>
            Enum.TryParse(name, false, out RoadVerticalMode mode) && Enum.IsDefined(typeof(RoadVerticalMode), mode) ? (int)mode : -1;

        /// <summary>A copy as a blueprint named <paramref name="name"/>, with the city's traffic side and the version of each package it uses (<paramref name="versionOf"/>, may be null).</summary>
        public static Blueprint ToBlueprint(PlacedGroup group, string name, Func<string, string> versionOf)
        {
            Blueprint blueprint = Blueprint.Of(group, name, Of, VerticalName);
            blueprint.Traffic = Sides.Road == TrafficSide.Left ? "left" : "right";
            blueprint.Created = DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            foreach (PlacedGroup.Road road in group.Roads)
            {
                if (road.Section is CrossSection section && RoadPresets.PackageOf(section.Id) is string package && package.Length > 0)
                {
                    blueprint.Packages[package] = string.Empty;
                }
            }

            if (versionOf != null)
            {
                foreach (string package in new List<string>(blueprint.Packages.Keys)) blueprint.Packages[package] = versionOf(package) ?? string.Empty;
            }

            return blueprint;
        }

        /// <summary>A blueprint as a copy to put down; what cannot come is said in <paramref name="problems"/>.</summary>
        public static PlacedGroup ToGroup(Blueprint blueprint, List<string> problems) => blueprint.ToGroup(Make, VerticalOf, problems);
    }
}
