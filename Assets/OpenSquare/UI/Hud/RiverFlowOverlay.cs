using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Utilities;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The river flow map mode (issue #581; MAPS.md "River flow"): every
    /// stretch of river drawn as a band over the map, as wide as its flow now
    /// (<see cref="RiverMap.HalfWidthM"/>) and coloured by how that flow
    /// stands against its yearly mean (<see cref="RiverMap.Band"/>), from red
    /// in a drought to purple in flood, a dry bed (a wadi) brown and dashed; across a reservoir that drowns it the
    /// band carries on, pale, over the water; each dam a white disc on its
    /// wall (<see cref="RiverFlowView"/> draws them). A legend
    /// (<see cref="MapLegend"/>) names the colours and counts the stretches
    /// very low and in flood. It only reads the flow model.
    /// </summary>
    public static class RiverFlowOverlay
    {
        public const string Id = "river-flow";

        // The legend's colours, also the materials': very low, low, normal, high, flood, a dry bed, through a reservoir, a dam.
        // From the palette in force (#487): short of water is bad and warm, plenty of it cool and then deep.
        static Color[] s_Colours;
        static ColourPalette s_ColoursFor;

        internal static Color[] Colours
        {
            get
            {
                if (s_Colours == null || s_ColoursFor != ColourPalettes.Current)
                {
                    s_ColoursFor = ColourPalettes.Current;
                    Color info = UiColours.Tone(UiTone.Info);
                    s_Colours = new[]
                    {
                        UiColours.Tone(UiTone.Bad), UiColours.Tone(UiTone.Warn), info, UiColours.Series(4),
                        UiColours.Shade(UiColours.Series(4), 0.45f), UiColours.FromRgb(DryBedRgb), UiColours.Tint(info, 0.55f), UiColours.Tone(UiTone.OnDark),
                    };
                }

                return s_Colours;
            }
        }

        /// <summary>Bare earth, darker than the other classes; a dry bed is dashed too, so it needs no eye for colour.</summary>
        const int DryBedRgb = 0x6B4A2B;

        internal const int DryBucket = (int)RiverFlowBand.Dry, ThroughBucket = DryBucket + 1, DamBucket = DryBucket + 2;

        static MapLegend s_Legend;
        static RiverFlowView s_View;
        static bool s_Shown;

        public static bool Shown => s_Shown;

        /// <summary>Lists the map mode with the overlays and hosts its legend over the city.</summary>
        public static void Register()
        {
            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: A text in the river flow overlay, beside the water icon. Short text: keep the translation short too
                Id = Id, Name = "River flow", Icon = IconKind.Water,
                IsShown = () => s_Shown,
                Show = Show,
            });

            if (s_Legend == null)
            {
                // TRANSLATORS: A map lens title in the river flow overlay, beside the water icon. Short text: keep the translation short too
                s_Legend = new MapLegend(IconKind.Water, "River flow", () => Show(false), lens: Id);
                s_Legend.SetEntries(Entries());
                s_Legend.Root.schedule.Execute(Refresh).Every(1000);
                s_Legend.Root.SetShown(false);
            }

            HudRegistry.Register(new HudPanel { Id = Id + ".legend", Root = s_Legend.Root });
        }

        static void Show(bool shown)
        {
            s_Shown = shown && MapSession.HasMap;
            if (s_Shown && s_View == null) s_View = new GameObject("River flow view").AddComponent<RiverFlowView>();
            if (s_View != null) s_View.Dirty();
            Refresh();
        }

        static void Refresh()
        {
            if (s_Legend == null) return;
            if (s_Shown && !MapSession.HasMap) s_Shown = false;
            s_Legend.Root.SetShown(s_Shown);
            if (!s_Shown) return;

            RiverFlow flow = RiverFlowSession.Current;
            string note;
            if (flow == null || flow.Count == 0)
            {
                note = Translations.T("This map has no rivers.");
            }
            else
            {
                int low = 0, flood = 0;
                foreach (RiverReach r in flow.Reaches)
                {
                    RiverFlowBand band = RiverMap.Band(r.FlowM3s, r.YearlyMeanM3s, r.Dry);
                    if (band == RiverFlowBand.VeryLow) low++;
                    else if (band == RiverFlowBand.Flood) flood++;
                }

                // TRANSLATORS: A text in the river flow overlay. {0} is a number; {1} is a number; {2} is a number
                note = Translations.T("Width shows the water flowing now. {0} stretches: {1} very low, {2} in flood.",
                    DisplayUnits.Count(flow.Count), DisplayUnits.Count(low), DisplayUnits.Count(flood));
            }

            s_Legend.SetNote(note);
            s_Legend.Refresh();
        }

        static IEnumerable<MapLegend.Entry> Entries()
        {
            yield return new MapLegend.Entry { Colour = Colours[4], Name = Translations.T("In flood: over four times its mean") };
            yield return new MapLegend.Entry { Colour = Colours[3], Name = Translations.T("High: two to four times its mean") };
            yield return new MapLegend.Entry { Colour = Colours[2], Name = Translations.T("Normal: half to twice its mean") };
            yield return new MapLegend.Entry { Colour = Colours[1], Name = Translations.T("Low: under half its mean") };
            yield return new MapLegend.Entry { Colour = Colours[0], Name = Translations.T("Very low: under a quarter of its mean") };
            // TRANSLATORS: A class of the river flow map's key: a wadi, a river bed with no water but after storms, drawn as a dashed line
            yield return new MapLegend.Entry { Colour = Colours[DryBucket], Name = Translations.T("Dry bed (dashed): water only after hard rain") };
            yield return new MapLegend.Entry { Colour = Colours[ThroughBucket], Name = Translations.T("Through a reservoir") };
            // TRANSLATORS: A map lens title in the river flow overlay. Short text: keep the translation short too
            yield return new MapLegend.Entry { Colour = Colours[DamBucket], Name = Translations.T("Dam") };
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Legend = null;
            s_View = null;
            s_Shown = false;
        }
    }
}
