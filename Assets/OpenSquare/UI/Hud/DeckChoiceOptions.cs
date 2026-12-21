using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;

namespace OpenSquare.UI
{
    /// <summary>
    /// The choices a structure's deck offers (#823), as pictures with their
    /// names on mouse-over: the number of tracks, the gauge (dual gauge
    /// included), the electrification and power system of a railway, the
    /// preset of a road or path. The placement tool's deck rows and the
    /// asset's card show the same.
    /// </summary>
    static class DeckChoiceOptions
    {
        public sealed class Option
        {
            /// <summary>The row it belongs to: "tracks", "gauge", "electrification", "power" or "preset".</summary>
            public string Axis;

            /// <summary>Unique within the deck, for ids.</summary>
            public string Key;

            /// <summary>Its picture, a Lucide icon by name.</summary>
            public string Picture;

            /// <summary>Its name on mouse-over, in English (marked); the HUD translates it.</summary>
            public string Name;

            /// <summary>A short value under the picture (a gauge, a power system), translated, for the deck as chosen; null for none.</summary>
            public Func<StructureDeck, string> Label;

            /// <summary>The choice with this option picked.</summary>
            public Func<StructureDeck, DeckChoice, DeckChoice> Pick;

            /// <summary>Whether the deck as chosen carries it.</summary>
            public Func<StructureDeck, bool> Carries;

            /// <summary>Whether its row shows for the deck as chosen (power systems only when it is electrified).</summary>
            public Func<StructureDeck, bool> Shown = _ => true;
        }

        /// <summary>The deck's options, row by row, each row its own first; empty when it offers no choice.</summary>
        public static List<Option> For(StructureDeck deck)
        {
            var options = new List<Option>();
            if (deck == null || !deck.HasChoices) return options;

            foreach (int n in DeckChoices.TrackOptions(deck))
            {
                int tracks = n;
                (string _, string name, string _) = RailPresets.NameParts(RailKind.Commuter, tracks, Electrification.None);
                options.Add(new Option
                {
                    Axis = "tracks", Key = "tracks." + tracks, Name = name,
                    Picture = tracks == 1 ? "minus" : tracks == 2 ? "equal" : tracks == 3 ? "menu" : "rows-3",
                    Pick = (own, c) => DeckChoices.WithTracks(own, c, tracks),
                    Carries = chosen => chosen.Tracks == tracks,
                });
            }

            foreach ((int g, int s) in DeckChoices.GaugeOptions(deck))
            {
                int gauge = g, second = s;
                options.Add(new Option
                {
                    Axis = "gauge", Key = "gauge." + gauge + "." + second, Picture = "ruler",
                    // TRANSLATORS: A name or label in the deck choice options. Short text: keep the translation short too
                    Name = second > 0 ? Translations.Mark("Dual gauge: three or four rails, for trains of either") : Translations.Mark("Track gauge"),
                    // TRANSLATORS: A text in the deck choice options. {0} is the millimetres; {1} is the millimetres
                    Label = _ => second > 0 ? Translations.T("{0} + {1}", DisplayUnits.Millimetres(gauge), DisplayUnits.Millimetres(second)) : DisplayUnits.Millimetres(gauge),
                    Pick = (own, c) => DeckChoices.WithGauge(own, c, gauge, second),
                    Carries = chosen => chosen.GaugeMm == gauge && chosen.SecondGaugeMm == second,
                });
            }

            foreach (string text in DeckChoices.ElectrificationOptions(deck))
            {
                string e = text;
                if (!ElectrificationExtensions.TryParse(e, out Electrification kind)) continue;
                (string _, string _, string name) = RailPresets.NameParts(RailKind.Commuter, 2, kind);
                options.Add(new Option
                {
                    Axis = "electrification", Key = "electrification." + e, Name = name,
                    Picture = kind == Electrification.None ? "fuel" : kind == Electrification.Overhead ? "cable" : "zap",
                    Pick = (own, c) => DeckChoices.WithElectrification(own, c, e),
                    Carries = chosen => chosen.Electrification == e,
                });
            }

            foreach (PowerSystem system in DeckChoices.PowerOptions(deck))
            {
                PowerSystem power = system;
                options.Add(new Option
                {
                    // TRANSLATORS: A name or label in the deck choice options. Short text: keep the translation short too
                    Axis = "power", Key = "power." + (power.IsNone ? "own" : power.IdPart), Name = Translations.Mark("Power system"), Picture = "plug",
                    Label = chosen => power.IsNone ? RulesPower(chosen) : power.ToString(),
                    Pick = (own, c) => DeckChoices.WithPower(own, c, power),
                    Carries = chosen => chosen.Power == power,
                    Shown = chosen => chosen.Electrification != "none",
                });
            }

            foreach (string id in DeckChoices.PresetOptions(deck))
            {
                string preset = id;
                CrossSection section = RoadPresets.Get(preset);
                options.Add(new Option
                {
                    Axis = "preset", Key = "preset." + preset, Name = section?.Name ?? preset,
                    Picture = deck.Network == DeckNetwork.Path ? "footprints" : "route",
                    Label = _ => Lanes(section),
                    Pick = (own, c) => DeckChoices.WithPreset(own, c, preset),
                    Carries = chosen => chosen.Preset == preset,
                });
            }

            return options;
        }

        /// <summary>The power system the rules give the deck's kind of line for its electrification, as text; "" when unknown.</summary>
        static string RulesPower(StructureDeck chosen)
        {
            if (!RailKindExtensions.TryParse(chosen.RailKind, out RailKind kind) || !ElectrificationExtensions.TryParse(chosen.Electrification, out Electrification e)) return string.Empty;
            return e == Electrification.None ? string.Empty : RailRules.Current.PowerOf(kind, e).ToString();
        }

        /// <summary>A road's driving lanes each way, "3 + 3"; null for a path.</summary>
        static string Lanes(CrossSection section)
        {
            if (section == null) return null;
            int forward = section.Lanes.Count(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Forward);
            int backward = section.Lanes.Count(l => l.Type == LaneType.Driving && l.Direction == LaneDirection.Backward);
            if (forward + backward == 0) return null;
            // TRANSLATORS: A text in the deck choice options. {0} is a number; {1} is a number
            return backward > 0 ? Translations.T("{0} + {1}", DisplayUnits.Number(forward), DisplayUnits.Number(backward)) : DisplayUnits.Number(forward);
        }

        /// <summary>
        /// The placement tool's deck rows (#823): for each structure the props
        /// menu offers whose decks have choices, a row per deck and kind of
        /// choice, shown while that structure is in hand for placing. Picking
        /// one is kept for the next one placed (<see cref="DeckPicks"/>).
        /// </summary>
        public static void RegisterPlacementRows(PropTool tool, string group, IEnumerable<CatalogAsset> offered)
        {
            foreach (CatalogAsset asset in offered)
            {
                string fullId = asset.FullId;
                List<StructureDeck> decks = asset.Definition.Decks;
                for (int d = 0; d < decks.Count && d < StructureDeck.MaxDecks; d++)
                {
                    int deck = d;
                    StructureDeck own = decks[d];
                    List<Option> options = For(own);
                    string[] axes = { "tracks", "gauge", "electrification", "power", "preset" };
                    foreach (Option o in options)
                    {
                        Option option = o;
                        StructureDeck Chosen() => DeckChoices.Applied(own, DeckPicks.Of(fullId, deck));
                        HudRegistry.Register(new HudMenuOption
                        {
                            Id = "props.deck." + fullId + "." + deck + "." + option.Key, Group = group,
                            Row = "deck." + deck + "." + option.Axis,
                            Order = 200 + deck * 40 + Array.IndexOf(axes, option.Axis) * 8 + Math.Min(7, options.Where(x => x.Axis == option.Axis).ToList().IndexOf(option)),
                            Name = option.Name, LucideIcon = option.Picture,
                            Label = option.Label == null ? null : (Func<string>)(() => option.Label(Chosen())),
                            Shown = () => tool != null && tool.AssetId == fullId && (tool.CurrentMode == PropTool.Mode.Single || tool.CurrentMode == PropTool.Mode.Line) && option.Shown(Chosen()),
                            IsSelected = () => option.Carries(Chosen()),
                            Select = () => DeckPicks.Set(fullId, deck, option.Pick(own, DeckPicks.Of(fullId, deck))),
                        });
                    }
                }
            }
        }
    }
}
