using System.Collections.Generic;
using OpenSquare.Core.Farming;
using OpenSquare.Core.Fishing;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Simulation.Zoning;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The Food and timber map mode (issue #681, docs/design/SEEING_WHY.md
    /// "Farms, fisheries and forests visible"): the fields by their stage, the
    /// woods by their age and the fishing grounds by their stock
    /// (<see cref="HarvestLens"/>). Its legend's last row steps through the
    /// three views; with it on, a click on a field, a stand or a ground opens
    /// its card (<see cref="FieldInspector"/>, <see cref="StandInspector"/>,
    /// <see cref="FishGroundInspector"/>). It only reads. It paints only while
    /// it is up, when the view or what the view reads has changed (fields a
    /// day, stands a month, grounds a week, as their own steps run), and the
    /// map is 4 km across, so a repaint is tens of thousands of cells.
    /// </summary>
    public static class HarvestOverlay
    {
        /// <summary>The map mode's id, as the lens palette and the help line name it.</summary>
        public const string Id = "harvest";

        /// <summary>The number layer the three views are painted on, one at a time.</summary>
        public const string LayerName = "harvest";

        /// <summary>What a repaint was built from: when any of it changes, the layer is painted again.</summary>
        sealed class Snapshot
        {
            public HarvestView View;
            public FarmFields Fields;
            public ForestStands Stands;
            public FishingGrounds Grounds;
            public uint FieldsRevision, StandsRevision, GroundsRevision;

            public bool Same(HarvestView view, FarmFields fields, ForestStands stands, FishingGrounds grounds) =>
                View == view && ReferenceEquals(Fields, fields) && ReferenceEquals(Stands, stands) && ReferenceEquals(Grounds, grounds)
                && FieldsRevision == (fields?.Revision ?? 0u) && StandsRevision == (stands?.Revision ?? 0u) && GroundsRevision == (grounds?.Revision ?? 0u);
        }

        static HarvestView s_View;
        static Snapshot s_Snapshot;
        static LayerLens<Snapshot> s_Lens;

        /// <summary>The view the map mode shows (or will show when it is switched on).</summary>
        public static HarvestView View => s_View;

        /// <summary>Whether the map mode is up (for the inspectors, which only pick while it is).</summary>
        public static bool IsUp
        {
            get
            {
                foreach (HudOverlay overlay in HudRegistry.Overlays)
                {
                    if (overlay.Id == Id) return overlay.IsShown();
                }

                return false;
            }
        }

        static Snapshot Current()
        {
            FarmFields fields = FarmingSession.Current;
            ForestStands stands = ForestrySession.Current;
            FishingGrounds grounds = FishingSession.Current;
            if (s_Snapshot != null && s_Snapshot.Same(s_View, fields, stands, grounds)) return s_Snapshot;
            return s_Snapshot = new Snapshot
            {
                View = s_View, Fields = fields, Stands = stands, Grounds = grounds,
                FieldsRevision = fields?.Revision ?? 0u, StandsRevision = stands?.Revision ?? 0u, GroundsRevision = grounds?.Revision ?? 0u,
            };
        }

        public static void Register()
        {
            s_Lens ??= new LayerLens<Snapshot>
            {
                Id = "harvest", Icon = IconKind.Farm, LayerName = LayerName, CellMetres = HarvestLens.CellMetres,
                Data = _ => Current(),
                Paint = Paint,
                Ramp = snapshot => HarvestLens.RampOf(snapshot.View),
                Entries = Entries,
                Note = Note,
            };
            s_Lens.ListAs("Food and timber");
        }

        static void Paint(Snapshot snapshot, NumberLayer layer)
        {
            switch (snapshot.View)
            {
                case HarvestView.Woods:
                    HarvestLens.PaintWoods(snapshot.Stands, layer);
                    break;
                case HarvestView.Fish:
                    HarvestLens.PaintFish(snapshot.Grounds, layer);
                    break;
                default:
                    HarvestLens.PaintFields(snapshot.Fields, layer);
                    break;
            }
        }

        // ---------- The legend ----------

        static MapLegend.Entry Row(int rgb, string name) => new MapLegend.Entry { Colour = NumberLegend.ColourOf(rgb), Name = name };

        static int Colour(HarvestView view, int cls)
        {
            foreach ((int c, int rgb) in HarvestLens.Colours(view))
            {
                if (c == cls) return rgb;
            }

            return 0;
        }

        static IEnumerable<MapLegend.Entry> Entries(Snapshot snapshot, NumberRamp ramp)
        {
            switch (snapshot.View)
            {
                case HarvestView.Woods:
                    yield return Row(Colour(HarvestView.Woods, (int)HarvestLens.WoodClass.Ready), Translations.T("Ready to fell"));
                    // TRANSLATORS: A row in a panel in the harvest overlay. Short text: keep the translation short too
                    yield return Row(Colour(HarvestView.Woods, (int)HarvestLens.WoodClass.Growing), Translations.T("Growing"));
                    // TRANSLATORS: A row in a panel in the harvest overlay. Short text: keep the translation short too
                    yield return Row(Colour(HarvestView.Woods, (int)HarvestLens.WoodClass.Young), Translations.T("Young"));
                    yield return Row(Colour(HarvestView.Woods, (int)HarvestLens.WoodClass.Reserve), Translations.T("Reserve: never felled"));
                    yield return Row(Colour(HarvestView.Woods, (int)HarvestLens.WoodClass.Cleared), Translations.T("Felled or burnt, regrowing"));
                    break;
                case HarvestView.Fish:
                    // TRANSLATORS: A row in a panel in the harvest overlay. Short text: keep the translation short too
                    yield return Row(Colour(HarvestView.Fish, (int)HarvestLens.FishClass.Healthy), Translations.T("Healthy stock"));
                    // TRANSLATORS: A row in a panel in the harvest overlay. Short text: keep the translation short too
                    yield return Row(Colour(HarvestView.Fish, (int)HarvestLens.FishClass.FishedHard), Translations.T("Fished hard"));
                    // TRANSLATORS: A row in a panel in the harvest overlay. Short text: keep the translation short too
                    yield return Row(Colour(HarvestView.Fish, (int)HarvestLens.FishClass.Collapsing), Translations.T("Collapsing"));
                    yield return Row(Colour(HarvestView.Fish, (int)HarvestLens.FishClass.Reserve), Translations.T("Marine reserve: nobody fishes it"));
                    break;
                default:
                    // TRANSLATORS: A row in a panel in the harvest overlay. Short text: keep the translation short too
                    yield return Row(Colour(HarvestView.Fields, (int)HarvestLens.FieldClass.Ripe), Translations.T("Ripe"));
                    // TRANSLATORS: A row in a panel in the harvest overlay. Short text: keep the translation short too
                    yield return Row(Colour(HarvestView.Fields, (int)HarvestLens.FieldClass.Growing), Translations.T("Growing"));
                    // TRANSLATORS: A row in a panel in the harvest overlay. Short text: keep the translation short too
                    yield return Row(Colour(HarvestView.Fields, (int)HarvestLens.FieldClass.Sown), Translations.T("Sown"));
                    yield return Row(Colour(HarvestView.Fields, (int)HarvestLens.FieldClass.Bare), Translations.T("Bare or fallow"));
                    // TRANSLATORS: A row in a panel in the harvest overlay. Short text: keep the translation short too
                    yield return Row(Colour(HarvestView.Fields, (int)HarvestLens.FieldClass.GrowingWatered), Translations.T("Darker: irrigated"));
                    yield return Row(Colour(HarvestView.Fields, (int)HarvestLens.FieldClass.Poor), Translations.T("Poor last harvest: drought or frost"));
                    break;
            }

            // Which view the map shows; a click moves on to the next.
            yield return new MapLegend.Entry
            {
                Colour = UiColours.Clear,
                // TRANSLATORS: A map lens title in the harvest overlay. {0} is the view name
                Name = Translations.T("Showing: {0} (click for the next)", ViewName(snapshot.View)),
                IsPicked = () => false,
                Pick = () => s_View = (HarvestView)(((int)s_View + 1) % 3),
            };
        }

        /// <summary>The name of a view, translated.</summary>
        public static string ViewName(HarvestView view) => view switch
        {
            // TRANSLATORS: A text in the harvest overlay. Short text: keep the translation short too
            HarvestView.Woods => Translations.T("woods"),
            // TRANSLATORS: A text in the harvest overlay. Short text: keep the translation short too
            HarvestView.Fish => Translations.T("fishing grounds"),
            // TRANSLATORS: A text in the harvest overlay. Short text: keep the translation short too
            _ => Translations.T("fields"),
        };

        // ---------- The note: the place under the camera, then the town ----------

        static string Note(Snapshot snapshot, float2 at)
        {
            switch (snapshot.View)
            {
                case HarvestView.Woods: return WoodsNote(snapshot.Stands, at);
                case HarvestView.Fish: return FishNote(snapshot.Grounds, at);
                default: return FieldsNote(snapshot.Fields, at);
            }
        }

        static string FieldsNote(FarmFields fields, float2 at)
        {
            if (fields == null || fields.Count == 0) return Translations.T("No farm has fields yet.");
            int ripe = 0, poor = 0, watered = 0;
            foreach (FarmField f in fields.Fields)
            {
                if (f.Stage == FieldStage.Ripe) ripe++;
                if (HarvestLens.IsPoor(f)) poor++;
                if (f.Irrigated) watered++;
            }

            // TRANSLATORS: A text in the harvest overlay. {0} is a number; {1} is a number; {2} is a number; {3} is a number
            string town = Translations.T("Town: {0} fields, {1} ripe, {2} irrigated, {3} with a poor last harvest.",
                DisplayUnits.Count(fields.Count), DisplayUnits.Count(ripe), DisplayUnits.Count(watered), DisplayUnits.Count(poor));
            string place = fields.TryGetAt(at.x, at.y, out FarmField here)
                // TRANSLATORS: A text in the harvest overlay. {0} is the crop; {1} is the stage
                ? Translations.T("Where the camera looks: {0}, {1}.", HarvestText.Crop(here), HarvestText.Stage(here.Stage))
                : Translations.T("Where the camera looks: no field.");
            return place + "\n" + town;
        }

        static string WoodsNote(ForestStands stands, float2 at)
        {
            if (stands == null || stands.Count == 0) return Translations.T("No woods on the map.");
            stands.Totals(out double hectares, out double cubicMetres, out double matureCubicMetres);
            // TRANSLATORS: A text in the harvest overlay. {0} is an area; {1} is a volume; {2} is a volume
            string town = Translations.T("Town: {0} of woods holding {1} of timber, {2} of it ready to fell.",
                DisplayUnits.Area(hectares * 10_000.0), DisplayUnits.Volume(cubicMetres), DisplayUnits.Volume(matureCubicMetres));
            string place = stands.TryGetAt(at.x, at.y, out Stand here)
                // TRANSLATORS: A text in the harvest overlay. {0} is the kind; {1} is the n; {2} is a mass
                ? Translations.T("Where the camera looks: {0}, {1}, {2} of timber.", HarvestText.Kind(here.Kind),
                    // TRANSLATORS: A text in the harvest overlay. {0} is the count
                    Translations.N((int)System.Math.Round(here.AgeYears), "{0} year old", "{0} years old"), DisplayUnits.Mass(HarvestLens.StandTonnes(here), "#,0"))
                : Translations.T("Where the camera looks: no woods.");
            return place + "\n" + town;
        }

        static string FishNote(FishingGrounds grounds, float2 at)
        {
            if (grounds == null || grounds.Count == 0) return Translations.T("No water to fish on the map.");
            grounds.Totals(out double squareKm, out double capacityTonnes, out double stockTonnes);
            // TRANSLATORS: A text in the harvest overlay. {0} is a mass; {1} is an area; {2} is a mass
            string town = Translations.T("Town: {0} of fish in {1} of water, of {2} at most.", DisplayUnits.Mass(stockTonnes, "#,0"),
                DisplayUnits.Area(squareKm * 1_000_000.0), DisplayUnits.Mass(capacityTonnes, "#,0"));
            string place = grounds.TryGetAt(at.x, at.y, out Ground here) && here.Kind != GroundKind.None
                // TRANSLATORS: A text in the harvest overlay. {0} is the ground; {1} is a mass; {2} is a mass
                ? Translations.T("Where the camera looks: {0}, {1} of {2} left.", HarvestText.Ground(here.Kind), DisplayUnits.Mass(here.StockTonnes, "#,0"),
                    DisplayUnits.Mass(here.CapacityTonnes, "#,0"))
                : Translations.T("Where the camera looks: no fishing ground.");
            return place + "\n" + town;
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_View = HarvestView.Fields;
            s_Snapshot = null;
            s_Lens = null;
        }
    }

    /// <summary>The words the Food and timber map mode and its cards share, translated.</summary>
    public static class HarvestText
    {
        public static string Crop(in FarmField f) => Translations.T(f.CropDef.Name);

        public static string Stage(FieldStage stage) => stage switch
        {
            // TRANSLATORS: A text in the harvest text. Short text: keep the translation short too
            FieldStage.Sown => Translations.T("just sown"),
            // TRANSLATORS: A text in the harvest text. Short text: keep the translation short too
            FieldStage.Growing => Translations.T("growing"),
            FieldStage.Ripe => Translations.T("ripe, waiting to be brought in"),
            // TRANSLATORS: A text in the harvest text. Short text: keep the translation short too
            _ => Translations.T("bare"),
        };

        // TRANSLATORS: "broadleaf wood": A text in the harvest text. Short text: keep the translation short too | "conifer wood": A text in the harvest text. Short text: keep the translation short too
        public static string Kind(TreeKind kind) => kind == TreeKind.Broadleaf ? Translations.T("broadleaf wood") : Translations.T("conifer wood");

        public static string Ground(GroundKind kind) => kind switch
        {
            // TRANSLATORS: A text in the harvest text. Short text: keep the translation short too
            GroundKind.Coastal => Translations.T("coastal waters"),
            // TRANSLATORS: A text in the harvest text. Short text: keep the translation short too
            GroundKind.Offshore => Translations.T("offshore waters"),
            GroundKind.Inland => Translations.T("river or lake"),
            _ => Translations.T("no fishing ground"),
        };
    }
}
