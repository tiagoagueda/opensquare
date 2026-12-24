using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The aircraft noise map mode (issue #1435; docs/AVIATION.md "Noise, curfews and zoning"): the airports' noise as rings on
    /// the ground, 55, 60, 65 and 70 dB in the ruleset's metric (Lden, or DNL in the US), drawn by <see cref="AirportNoiseRingsView"/>.
    /// The legend names each ring and what zoning does from it. Lines, so another map mode may tint the ground under them.
    /// It only reads the layer, which <c>AirportNoiseSession</c> builds.
    /// </summary>
    public static class AirportNoiseOverlay
    {
        static MapLegend s_Legend;
        static AirportNoiseRingsView s_View;
        static bool s_Shown;

        public static bool Shown => s_Shown;

        /// <summary>The colour of a ring: the palette's ramp, the louder the worse.</summary>
        internal static Color ColourOf(int ring, int rings) => UiColours.Ramp(rings < 2 ? 1f : 0.4f + 0.6f * ring / (rings - 1));

        /// <summary>The airport noise layer of the map, null for none.</summary>
        internal static NumberLayer Layer => MapSession.HasMap ? MapSession.Current.NumberLayers.Get(AirportNoise.LayerName) : null;

        /// <summary>Lists the map mode with the overlays and hosts its legend over the city.</summary>
        public static void Register()
        {
            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: The map mode that shows how loud aircraft are round the airports, beside the sound icon. Short text: keep the translation short too
                Id = "airport-noise", Name = "Aircraft noise", Icon = IconKind.Sound,
                IsShown = () => s_Shown,
                Show = Show,
            });

            // Registered again (a new HUD): the old legend leaves the screen.
            s_Legend?.Root.RemoveFromHierarchy();
            // TRANSLATORS: The title of the legend of the map mode that shows how loud aircraft are round the airports. Short text: keep the translation short too
            s_Legend = new MapLegend(IconKind.Sound, "Aircraft noise", () => Show(false), lens: "airport-noise");
            MapLegend legend = s_Legend;
            string language = null;
            NoiseRules rules = null;
            ColourPalette palette = ColourPalettes.Current;

            void Update()
            {
                // The view also draws the rings while homes are zoned, with the map mode off.
                if (s_View == null && MapSession.HasMap) s_View = new GameObject("Aircraft noise rings").AddComponent<AirportNoiseRingsView>();
                if (s_Shown && !MapSession.HasMap) s_Shown = false;
                legend.Root.SetShown(s_Shown);
                if (!s_Shown) return;
                NoiseRules now = AerodromeRules.NoiseNow;
                if (language != Translations.Language || !ReferenceEquals(rules, now) || palette != ColourPalettes.Current)
                {
                    language = Translations.Language;
                    rules = now;
                    palette = ColourPalettes.Current;
                    legend.SetEntries(Entries(now));
                }

                legend.SetNote(Note(now));
                legend.Refresh();
            }

            legend.Root.schedule.Execute(Update).Every(250);
            legend.Root.SetShown(false);
            HudRegistry.Register(new HudPanel { Id = "airport-noise.legend", Root = legend.Root });
        }

        static void Show(bool shown)
        {
            s_Shown = shown && MapSession.HasMap;
            s_Legend?.Root.SetShown(s_Shown);
        }

        /// <summary>One row a ring, loudest first, with what zoning does from the ring inwards.</summary>
        static IEnumerable<MapLegend.Entry> Entries(NoiseRules rules)
        {
            List<double> levels = AirportNoiseRings.Levels(rules);
            for (int i = levels.Count - 1; i >= 0; i--)
            {
                yield return new MapLegend.Entry { Colour = ColourOf(i, levels.Count), Name = NameOf(levels[i], rules) };
            }
        }

        static string NameOf(double level, NoiseRules rules)
        {
            string db = level.ToString("0.#");
            // TRANSLATORS: A ring in the aircraft noise legend: inside it no new homes may be built. {0} is a sound level in decibels. Short text: keep the translation short too
            if (Math.Abs(level - rules.ZoneRefuseDb) < 0.01) return Translations.T("{0} dB: no new homes inside", db);
            // TRANSLATORS: A ring in the aircraft noise legend: inside it new homes are allowed, but the noise annoys the people in them. {0} is a sound level in decibels. Short text: keep the translation short too
            if (Math.Abs(level - rules.ZoneWarnDb) < 0.01) return Translations.T("{0} dB: noisy for homes", db);
            // TRANSLATORS: A ring in the aircraft noise legend. {0} is a sound level in decibels
            return Translations.T("{0} dB", db);
        }

        static string Note(NoiseRules rules)
        {
            NumberLayer layer = Layer;
            // TRANSLATORS: Under the aircraft noise legend while nothing is drawn
            if (layer == null || layer.IsEmpty) return Translations.T("No aircraft noise: rings show round an airport once planes fly from it.");
            // TRANSLATORS: Under the aircraft noise legend: how the level is measured. DNL is the United States' measure, the day-night level; keep the letters
            if (rules.MetricDnl) return Translations.T("Average level over a day (DNL): a flight at night counts ten times.");
            // TRANSLATORS: Under the aircraft noise legend: how the level is measured. Lden is the European measure, the day-evening-night level; keep the letters
            return Translations.T("Average level over a day (Lden): a flight in the evening counts three times, at night ten times.");
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Legend = null;
            s_View = null;
            s_Shown = false;
        }
    }
}
