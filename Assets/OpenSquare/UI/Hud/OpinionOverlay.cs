using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Presentation.Cameras;
using OpenSquare.Presentation.Terrain;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The opinion map mode: households' opinions blended into a smooth map
    /// tinting the ground (<see cref="OpinionMap"/>), red where people are
    /// against the mayor, blue where they approve, with a legend. The legend
    /// also switches the map from approval of the mayor to how happy people
    /// are with one topic. A proposal's card in the politics panel shows it for
    /// that proposal instead (issue #757): blue where people support it, red
    /// where they object, with the count by area under the legend. Rebuilt once
    /// a game day while shown; it only reads politics.
    /// </summary>
    public static class OpinionOverlay
    {
        public const string LayerName = "opinion";

        static CategoryLayer s_Layer;
        static OpinionMap s_Map;
        static TerrainMap s_BuiltFor;
        static long s_BuiltDay = long.MinValue;
        static int s_BuiltMeasure = int.MinValue;
        static float s_BuiltAt = float.MinValue;
        static int s_Measure = OpinionMap.Approval;
        static MapLegend s_Legend;
        static int s_LegendMeasure = int.MinValue;

        // The proposal shown while the measure is OpinionMap.OfProposal, and its count by area (issue #757).
        static int s_Proposal, s_BuiltProposal, s_LegendProposal;
        static ConsultationAreas s_Areas;
        static ScrollView s_AreaRows;

        static bool Shown => TerrainRenderer.Overlay != null && TerrainRenderer.Overlay == s_Layer;

        /// <summary>Lists the map mode with the overlays and hosts its legend over the city.</summary>
        public static void Register()
        {
            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: A text in the opinion overlay, beside the opinion icon. Short text: keep the translation short too
                Id = "opinion", Name = "Opinion", Icon = IconKind.Opinion,
                IsShown = () => Shown,
                Show = Show,
            });

            if (s_Legend == null)
            {
                // TRANSLATORS: A map lens title in the opinion overlay, beside the opinion icon. Short text: keep the translation short too
                s_Legend = new MapLegend(IconKind.Opinion, "Opinion", () => Show(false), lens: "opinion");
                s_AreaRows = new ScrollView(ScrollViewMode.Vertical);
                s_AreaRows.style.maxHeight = 180;
                s_AreaRows.SetShown(false);
                s_Legend.AddBelow(s_AreaRows);
                s_Legend.Root.schedule.Execute(Refresh).Every(250);
                s_Legend.Root.SetShown(false);
            }

            HudRegistry.Register(new HudPanel { Id = "opinion.legend", Root = s_Legend.Root });
        }

        /// <summary>
        /// Shows who supports and who objects to a proposal of the player's town
        /// (issue #757), and moves the camera to its place when it has one.
        /// False when politics has no such proposal open.
        /// </summary>
        public static bool ShowProposal(int id)
        {
            if (!MapSession.HasMap || s_Legend == null) return false;
            Core.Economy.MapPoint? place;
            using (LocalPolitics())
            {
                Proposal p = PoliticsSession.Current?.Proposal(id);
                if (p == null || !p.IsOpen) return false;
                place = p.HasLocation ? p.Location : (Core.Economy.MapPoint?)null;
            }

            foreach (HudOverlay other in HudRegistry.Overlays.Where(o => o.Id != "opinion" && o.Available && o.IsShown() && !LensLayers.IsLayerMode(o.Id)).ToList())
            {
                other.Show(false);
            }

            s_Measure = OpinionMap.OfProposal;
            s_Proposal = id;
            Show(true);
            if (place.HasValue) LookAt(place.Value);
            return true;
        }

        /// <summary>Moves the camera to a place politics names.</summary>
        internal static void LookAt(Core.Economy.MapPoint at)
        {
            if (!MapSession.HasMap) return;
            UnityEngine.Object.FindAnyObjectByType<RtsCameraController>()?.JumpTo(new Unity.Mathematics.float3(at.X, MapSession.GroundHeight(at.X, at.Z), at.Z));
        }

        /// <summary>The politics the player lives under: a neighbour's player sees its own town's, as in the politics panel (issue #442).</summary>
        static IDisposable LocalPolitics() => GovernanceSession.EnterMunicipality(GovernanceSession.LocalMunicipality);

        /// <summary>The proposal the map shows; null when it shows something else, or politics no longer keeps it.</summary>
        static Proposal ShownProposal(PoliticsWorld world) => s_Measure == OpinionMap.OfProposal ? world?.Proposal(s_Proposal) : null;

        static void Show(bool shown)
        {
            using IDisposable local = LocalPolitics();
            if (shown)
            {
                if (!MapSession.HasMap) return;
                // Opened again from the menu after its proposal was decided: back to the mayor.
                if (s_Measure == OpinionMap.OfProposal && ShownProposal(PoliticsSession.Current)?.IsOpen != true) s_Measure = OpinionMap.Approval;
                Rebuild();
                TerrainRenderer.Overlay = s_Layer;
                TerrainRenderer.OverlayColours = Colour;
            }
            else if (Shown)
            {
                TerrainRenderer.Overlay = null;
            }

            Refresh();
        }

        /// <summary>Keeps the map a day fresh, and the legend in step, while the map mode is up.</summary>
        static void Refresh()
        {
            bool shown = Shown && MapSession.HasMap;
            s_Legend.Root.SetShown(shown);
            if (!shown) return;

            using IDisposable local = LocalPolitics();
            PoliticsWorld world = PoliticsSession.Current;
            if (s_Measure == OpinionMap.OfProposal && ShownProposal(world) == null) s_Measure = OpinionMap.Approval;
            long day = world?.Day ?? long.MinValue;
            // A new day redraws at most every two seconds, so fast speeds do not redraw the ground constantly.
            bool stale = s_BuiltDay != day && Time.realtimeSinceStartup - s_BuiltAt > 2f;
            if (s_BuiltFor != MapSession.Current || s_BuiltMeasure != s_Measure || (s_Measure == OpinionMap.OfProposal && s_BuiltProposal != s_Proposal) || stale)
            {
                Rebuild();
                TerrainRenderer.Overlay = s_Layer;
            }

            if (s_LegendMeasure != s_Measure || (s_Measure == OpinionMap.OfProposal && s_LegendProposal != s_Proposal))
            {
                s_LegendMeasure = s_Measure;
                s_LegendProposal = s_Proposal;
                s_Legend.SetEntries(s_Measure == OpinionMap.OfProposal ? ProposalEntries(ShownProposal(world)) : Entries());
            }

            s_Legend.SetNote(Note(world));
            s_Legend.Refresh();
        }

        /// <summary>Blends today's opinions into a new layer (a new layer makes the ground redraw its tint).</summary>
        static void Rebuild()
        {
            PoliticsWorld world = PoliticsSession.Current;
            Proposal proposal = ShownProposal(world);
            s_Map = proposal != null ? OpinionMap.ForProposal(world.Electorate, proposal) : OpinionMap.Build(world?.Electorate, s_Measure);
            s_Areas = proposal != null ? ConsultationAreas.Of(world, proposal) : null;
            s_BuiltProposal = s_Proposal;
            FillAreas(world, proposal);
            s_BuiltFor = MapSession.Current;
            s_BuiltDay = world?.Day ?? long.MinValue;
            s_BuiltMeasure = s_Measure;
            s_BuiltAt = Time.realtimeSinceStartup;

            // About 16 m cells, read smoothly from the blend, so the tint has no visible steps.
            MapDefinition definition = s_BuiltFor.Definition;
            int factor = 1;
            while (definition.CellSize * factor * 2 <= 16f) factor *= 2;
            s_Layer?.Dispose();
            s_Layer = new CategoryLayer(LayerName, definition, factor, new Source(s_Map));
        }

        static Color32 Colour(byte cell)
        {
            double? value = OpinionMap.Decode(cell);
            if (value == null) return default;
            int rgb = OpinionMap.Colour(value.Value);
            return UiColours.Pixel(rgb);
        }

        static Color Swatch(double value)
        {
            int rgb = OpinionMap.Colour(value);
            return UiColours.FromRgb(rgb);
        }

        static IEnumerable<MapLegend.Entry> Entries()
        {
            bool approval = s_Measure == OpinionMap.Approval;
            // TRANSLATORS: "Strongly approve": A map lens title in the opinion overlay. Short text: keep the translation short too | "Very happy": A map lens title in the opinion overlay. Short text: keep the translation short too
            yield return new MapLegend.Entry { Colour = Swatch(1), Name = approval ? Translations.T("Strongly approve") : Translations.T("Very happy") };
            // TRANSLATORS: "Approve": A map lens title in the opinion overlay. Short text: keep the translation short too | "Happy": A map lens title in the opinion overlay. Short text: keep the translation short too
            yield return new MapLegend.Entry { Colour = Swatch(0.5), Name = approval ? Translations.T("Approve") : Translations.T("Happy") };
            // TRANSLATORS: "Undecided": A map lens title in the opinion overlay. Short text: keep the translation short too | "Indifferent": A map lens title in the opinion overlay. Short text: keep the translation short too
            yield return new MapLegend.Entry { Colour = Swatch(0), Name = approval ? Translations.T("Undecided") : Translations.T("Indifferent") };
            // TRANSLATORS: "Disapprove": A map lens title in the opinion overlay. Short text: keep the translation short too | "Unhappy": A map lens title in the opinion overlay. Short text: keep the translation short too
            yield return new MapLegend.Entry { Colour = Swatch(-0.5), Name = approval ? Translations.T("Disapprove") : Translations.T("Unhappy") };
            // TRANSLATORS: "Strongly disapprove": A map lens title in the opinion overlay. Short text: keep the translation short too | "Very unhappy": A map lens title in the opinion overlay. Short text: keep the translation short too
            yield return new MapLegend.Entry { Colour = Swatch(-1), Name = approval ? Translations.T("Strongly disapprove") : Translations.T("Very unhappy") };
            yield return new MapLegend.Entry { Colour = UiColours.Clear, Name = Translations.T("Nobody lives here") };

            // What the map shows; a click moves on to the next topic, then back to the mayor.
            string shows = approval ? Translations.T("Approval of the mayor") : Translations.T(Topics.Name((Topic)s_Measure));
            yield return new MapLegend.Entry
            {
                Colour = UiColours.Clear,
                // TRANSLATORS: A map lens title in the opinion overlay. {0} is the shows
                Name = Translations.T("Showing: {0} (click for the next)", shows),
                IsPicked = () => false,
                Pick = () => s_Measure = s_Measure + 1 >= Topics.Count ? OpinionMap.Approval : s_Measure + 1,
            };
        }

        /// <summary>The legend of a proposal's map (issue #757).</summary>
        static IEnumerable<MapLegend.Entry> ProposalEntries(Proposal p)
        {
            // TRANSLATORS: A map lens title in the opinion overlay: these residents support a proposal. Short text: keep the translation short too
            yield return new MapLegend.Entry { Colour = Swatch(1), Name = Translations.T("Support it") };
            yield return new MapLegend.Entry { Colour = Swatch(0), Name = Translations.T("Undecided") };
            // TRANSLATORS: A map lens title in the opinion overlay: these residents object to a proposal. Short text: keep the translation short too
            yield return new MapLegend.Entry { Colour = Swatch(-1), Name = Translations.T("Object to it") };
            yield return new MapLegend.Entry { Colour = UiColours.Clear, Name = Translations.T("Nobody lives here") };
            yield return new MapLegend.Entry
            {
                Colour = UiColours.Clear,
                // TRANSLATORS: A row in the opinion overlay's legend. {0} is a proposal's title; a click goes back to the map of the mayor's approval
                Name = Translations.T("Showing: {0} (click for the mayor's approval)", p.Title.ToString()),
                IsPicked = () => false,
                Pick = () => s_Measure = OpinionMap.Approval,
            };
        }

        /// <summary>The count by area under the legend: a name and a bar each, the figures on mouse-over, then the interest groups' sides.</summary>
        static void FillAreas(PoliticsWorld world, Proposal p)
        {
            if (s_AreaRows == null) return;
            s_AreaRows.Clear();
            s_AreaRows.SetShown(p != null && s_Areas != null && s_Areas.Town.Electors > 0);
            if (p == null || s_Areas == null) return;
            foreach (ConsultationArea area in s_Areas.Areas)
            {
                var row = Ui.Box("os-row");
                row.Add(Ui.Raw(AreaName(area), "os-tiny", "os-grow"));
                row.Add(AreaBar(area));
                row.tooltip = Split(area);
                s_AreaRows.Add(row);
            }

            if (PoliticsHud.GroupSides(world, p) is VisualElement sides) s_AreaRows.Add(sides);
        }

        /// <summary>An area in words: its district, or how far from the proposal (from the middle of the town for one with no place).</summary>
        internal static string AreaName(ConsultationArea area)
        {
            if (area.District > 0) return area.Name;
            // TRANSLATORS: The land of the town that is in none of the districts the player drew. Short text: keep the translation short too
            if (!area.IsRing) return Translations.T("Outside the districts");
            // TRANSLATORS: A ring around a proposal: the homes nearer than {0}, a distance. Short text: keep the translation short too
            if (area.FromM == 0) return Translations.T("Within {0}", DisplayUnits.Length(area.ToM));
            // TRANSLATORS: A ring around a proposal: the homes further than {0}, a distance. Short text: keep the translation short too
            if (area.ToM == 0) return Translations.T("Beyond {0}", DisplayUnits.Length(area.FromM));
            // TRANSLATORS: A ring around a proposal: the homes between two distances. Short text: keep the translation short too
            return Translations.T("{0} to {1}", DisplayUnits.Length(area.FromM), DisplayUnits.Length(area.ToM));
        }

        /// <summary>An area's say in figures.</summary>
        internal static string Split(ConsultationArea area) =>
            // TRANSLATORS: How the residents of an area see a proposal; {0}, {1} and {2} are percentages
            Translations.T("For {0}, against {1}, undecided {2}", Percent(area.ShareBp(area.For)), Percent(area.ShareBp(area.Against)), Percent(area.ShareBp(area.Undecided)));

        static string Percent(int bp) => DisplayUnits.Number(bp / 100.0, "0") + " %";

        /// <summary>Those for, undecided and against, in the map's own colours.</summary>
        static VisualElement AreaBar(ConsultationArea area)
        {
            var bar = Ui.Box("os-politics-bar");
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.flexGrow = 0;
            bar.style.width = 90;
            Part(area.For, 1);
            Part(area.Undecided, 0);
            Part(area.Against, -1);
            return bar;

            void Part(long electors, double value)
            {
                var part = new VisualElement();
                part.style.width = Length.Percent(area.ShareBp(electors) / 100f);
                part.style.height = Length.Percent(100f);
                part.style.backgroundColor = Swatch(value);
                bar.Add(part);
            }
        }

        static string Note(PoliticsWorld world)
        {
            if (world == null) return Translations.T("Opinions form once the game's first day begins.");
            if (s_Map == null || s_Map.Households == 0) return Translations.T("No households yet.");
            if (s_Measure == OpinionMap.OfProposal)
            {
                if (s_Areas == null) return string.Empty;
                // TRANSLATORS: A text in the opinion overlay. {0} is how a whole town sees a proposal ("For 40 %, against 35 %, undecided 25 %")
                string town = Translations.T("Whole town: {0}", Split(s_Areas.Town));
                if (s_Areas.Near == null || s_Areas.Near.Electors == 0) return town;
                // TRANSLATORS: A text in the opinion overlay. {0} is how those living near a proposal see it ("For 10 %, against 65 %, undecided 25 %")
                return town + "\n" + Translations.T("Its neighbours: {0}", Split(s_Areas.Near));
            }

            if (s_Measure == OpinionMap.Approval)
            {
                // TRANSLATORS: A text in the opinion overlay. {0} is a value
                return Translations.T("{0} % of electors approve of the mayor.", (world.ApprovalBp + 50) / 100);
            }

            // TRANSLATORS: A text in the opinion overlay. {0} is a value
            return Translations.T("Satisfaction in town: {0} %.", (world.Electorate.TopicSatisfaction[s_Measure] + 50) / 100);
        }

        /// <summary>The layer's cells, read from the blend at each cell's place.</summary>
        sealed class Source : ICategorySource
        {
            readonly OpinionMap m_Map;

            public Source(OpinionMap map) => m_Map = map;

            public void FillTile(CategoryLayer layer, TileKey key, byte[] cells)
            {
                int size = CategoryLayer.Size;
                int i0 = key.X * size, j0 = key.Z * size;
                int cellsX = layer.CellsX(key.Level), cellsZ = layer.CellsZ(key.Level);
                for (int j = 0; j < size; j++)
                {
                    for (int i = 0; i < size; i++)
                    {
                        Unity.Mathematics.float2 p = layer.CellPosition(key.Level, System.Math.Min(i0 + i, cellsX - 1), System.Math.Min(j0 + j, cellsZ - 1));
                        cells[j * size + i] = m_Map.TrySample(p.x, p.y, out double value) ? OpinionMap.Encode(value) : (byte)0;
                    }
                }
            }

            public void Dispose() { }
        }

#if UNITY_5_3_OR_NEWER
        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Layer = null;
            s_Map = null;
            s_BuiltFor = null;
            s_BuiltDay = long.MinValue;
            s_BuiltMeasure = int.MinValue;
            s_BuiltAt = float.MinValue;
            s_Measure = OpinionMap.Approval;
            s_Legend = null;
            s_LegendMeasure = int.MinValue;
            s_Proposal = s_BuiltProposal = s_LegendProposal = 0;
            s_Areas = null;
            s_AreaRows = null;
        }
#endif
    }
}
