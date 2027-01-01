using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Goals;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Simulation.Services;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The service coverage map mode (issue #280): one service category at a
    /// time, how much of its buildings' effect reaches each place by travel
    /// time over the networks (<see cref="ServiceCoverageLayer"/>, a derived
    /// number layer), green where it is strong, nothing where no building
    /// reaches. The homes it is for that have no building are marked over it
    /// (<see cref="ServiceGapView"/>): those in reach of one that is full, and
    /// those out of reach of all. A row of pictures in the legend picks the
    /// category, and so do the tool that puts one up and the list of problems
    /// (<see cref="Pick"/>). Redrawn when the buildings, their staffing, the
    /// roads or the category change, at most once a second; it only reads the
    /// services.
    /// </summary>
    public static class ServiceCoverageOverlay
    {
        static readonly NumberRamp s_Ramp = NumberRamp.Goodness(high: 100f, low: 0f);

        static NumberLayer s_Layer;
        static MapLegend s_Legend;
        static VisualElement s_Pictures;
        static ServiceGapView s_Gaps;
        static readonly List<(string id, Button button)> s_Buttons = new List<(string, Button)>();
        static readonly List<(ServiceSite site, ServiceGap gap)> s_LeftOut = new List<(ServiceSite, ServiceGap)>();

        /// <summary>The category shown, by id; null for the first.</summary>
        static string s_Category;
        static ServiceRegistry s_PicturesOf;
        static int s_PicturesVersion = int.MinValue;
        static ServiceCoverageMap s_BuiltMap;
        static int s_BuiltReach = int.MinValue;
        static string s_BuiltCategory;
        static TerrainMap s_BuiltFor;
        static float s_BuiltAt = float.MinValue;
        static string s_Note = string.Empty;

        internal static bool Shown => s_Layer != null && TerrainRenderer.NumberOverlay == s_Layer && TerrainRenderer.Overlay == null;

        /// <summary>Lists the map mode with the overlays and hosts its legend over the city.</summary>
        public static void Register()
        {
            HudRegistry.Register(new HudOverlay
            {
                // TRANSLATORS: A text in the service coverage overlay, beside the health icon. Short text: keep the translation short too
                Id = "services", Name = "Service coverage", Icon = IconKind.Health,
                IsShown = () => Shown,
                Show = Show,
            });

            if (s_Legend == null)
            {
                // TRANSLATORS: A map lens title in the service coverage overlay, beside the health icon. Short text: keep the translation short too
                s_Legend = new MapLegend(IconKind.Health, "Service coverage", () => Show(false), lens: "services");
                s_Pictures = Ui.Box("os-row", "os-wrap-items", "os-legend-pictures");
                s_Legend.AddBelow(s_Pictures);
                s_Legend.Root.schedule.Execute(Refresh).Every(250);
                s_Legend.Root.SetShown(false);
            }

            HudRegistry.Register(new HudPanel { Id = "services.legend", Root = s_Legend.Root });
        }

        static void Show(bool shown)
        {
            if (shown)
            {
                if (!MapSession.HasMap) return;
                Rebuild();
                TerrainRenderer.ShowNumbers(s_Layer, s_Ramp);
            }
            else if (Shown)
            {
                TerrainRenderer.HideNumbers(s_Layer);
            }

            Refresh();
        }

        /// <summary>
        /// Shows this category the next time the map mode is drawn, or at once
        /// when it is up; the map mode itself is switched on and off as before.
        /// Returns whether another one was shown.
        /// </summary>
        public static bool Pick(string categoryId)
        {
            if (categoryId == null || categoryId == Category?.Id || Categories.All(c => c.Id != categoryId)) return false;
            s_Category = categoryId;
            s_BuiltAt = float.MinValue; // asked for: not held back to once a second
            if (s_Legend != null) Refresh();
            return true;
        }

        /// <summary>The categories with something to put up.</summary>
        static IEnumerable<ServiceCategory> Categories =>
            ServiceRegistry.Current.Categories.Where(c => ServiceRegistry.Current.Types.Any(t => t.CategoryId == c.Id));

        static ServiceCategory Category => Categories.FirstOrDefault(c => c.Id == s_Category) ?? Categories.FirstOrDefault();

        static EntityManager? Entities()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            return world != null && world.IsCreated ? world.EntityManager : (EntityManager?)null;
        }

        static void Refresh()
        {
            bool shown = Shown && MapSession.HasMap;
            s_Legend.Root.SetShown(shown);
            if (!shown) return;

            ShowPictures();
            ServiceCategory category = Category;
            ServiceCoverageMap map = Coverage();
            int reach = (ServiceBuildings.Reach as TravelTimeReach)?.Revision ?? 0;
            bool changed = s_BuiltFor != MapSession.Current || s_BuiltCategory != category?.Id || s_BuiltMap != map || s_BuiltReach != reach;
            if (changed && Time.realtimeSinceStartup - s_BuiltAt > 1f)
            {
                Rebuild();
                TerrainRenderer.ShowNumbers(s_Layer, s_Ramp);
            }

            foreach ((string id, Button button) in s_Buttons) button.SetSelected(id == category?.Id);
            s_Legend.SetNote(s_Note);
        }

        /// <summary>The row of pictures, a category each, its name on mouse-over; made again when the packages change.</summary>
        static void ShowPictures()
        {
            ServiceRegistry registry = ServiceRegistry.Current;
            if (s_PicturesOf == registry && s_PicturesVersion == registry.Version) return;
            s_PicturesOf = registry;
            s_PicturesVersion = registry.Version;
            s_Pictures.Clear();
            s_Buttons.Clear();
            foreach (ServiceCategory category in Categories)
            {
                string id = category.Id;
                Button button = Ui.IconButton(IconKind.None, null, () => Pick(id), "os-lines-small");
                button.Clear();
                button.Add(new Icon(!string.IsNullOrEmpty(category.Icon) && GlyphPictures.Has(category.Icon) ? category.Icon : "building-2"));
                button.tooltip = Translations.T(category.Name);
                button.name = "services.show." + id;
                s_Pictures.Add(button);
                s_Buttons.Add((id, button));
            }

            s_Pictures.SetShown(s_Buttons.Count > 1);
        }

        static ServiceCoverageMap Coverage()
        {
            EntityManager? em = Entities();
            if (!em.HasValue) return null;

            // Only read: before the services have run there is nothing to show, and the HUD makes no entities.
            using EntityQuery q = em.Value.CreateEntityQuery(typeof(ServiceCoverageState));
            return q.IsEmpty ? null : ServiceBuildings.Coverage(em.Value);
        }

        /// <summary>Paints the picked category into the layer, marks the homes left out and words the legend.</summary>
        static void Rebuild()
        {
            TerrainMap terrain = MapSession.Current;
            s_Layer = terrain.NumberLayers.GetOrCreateMetres(ServiceCoverageLayer.LayerName, NumberLayerKind.Derived, cellMetres: 32f, baseline: 0f, min: 0f, max: 100f);
            ServiceCoverageMap map = Coverage();
            ServiceCategory category = Category;
            int buildings = category == null ? 0 : ServiceCoverageLayer.Paint(s_Layer, map, category.Id);
            if (category == null) s_Layer.Clear();

            s_BuiltFor = terrain;
            s_BuiltMap = map;
            s_BuiltReach = (ServiceBuildings.Reach as TravelTimeReach)?.Revision ?? 0;
            s_BuiltCategory = category?.Id;
            s_BuiltAt = Time.realtimeSinceStartup;

            EntityManager? em = Entities();
            List<ServiceSite> sites = em.HasValue ? ServiceMonthSystem.Sites(em.Value) : new List<ServiceSite>();
            s_LeftOut.Clear();
            long full = 0, outOfReach = 0;
            if (map != null && category != null && buildings > 0) (full, outOfReach) = ServiceCoverageLayer.LeftOut(map, sites, category.Id, s_LeftOut);
            if (s_Gaps == null) s_Gaps = new GameObject("Homes without the service").AddComponent<ServiceGapView>();
            s_Gaps.Mark(s_LeftOut);
            s_Note = Note(map, category, buildings, sites);
            s_Legend.SetEntries(Entries(full, outOfReach));
        }

        static string Note(ServiceCoverageMap map, ServiceCategory category, int buildings, List<ServiceSite> sites)
        {
            if (category == null) return Translations.T("No public services are declared by the loaded packages.");
            // TRANSLATORS: A note in the service coverage overlay. {0} is the service's name (Primary schools)
            if (buildings == 0) return Translations.T("Nothing open for {0} yet.", Translations.T(category.Name));
            ServiceDemand? demand = ServedShares.DemandOf(ServiceRegistry.Current, category.Id);
            // TRANSLATORS: A note in the service coverage overlay, for a service that homes have no place at (a prison, a landfill). {0} is the service's name
            if (demand == null || !CoveragePreview.ComesFromHomes(demand.Value)) return Translations.T("{0}: for the whole city.", Translations.T(category.Name));
            if (sites.Count == 0) return Translations.T("No households yet.");
            if (sites.All(s => s.DemandFor(demand.Value) <= 0))
            {
                // TRANSLATORS: A note in the service coverage overlay. {0} is the service's name (Primary schools)
                return Translations.T("{0}: nobody needs it yet.", Translations.T(category.Name));
            }

            int share = ServedShares.ShareBp(map, sites, category.Id);
            // TRANSLATORS: A note in the service coverage overlay. {0} is a whole number; {1} is the service's name. "Those it is for" are the pupils for a school, the residents for a clinic
            return Translations.T("{1}: {0} % of those it is for have a place.", (share + 50) / 100, Translations.T(category.Name));
        }

        static IEnumerable<MapLegend.Entry> Entries(long full, long outOfReach)
        {
            // TRANSLATORS: A map lens title in the service coverage overlay. {0} is a whole number: how much of a service's effect arrives at a place
            foreach (MapLegend.Entry e in NumberLegend.Entries(s_Ramp, v => Translations.T("{0} % of full effect", Mathf.RoundToInt(v)), rows: 3,
                hiddenName: Translations.T("Out of reach")))
            {
                yield return e;
            }

            if (full > 0)
            {
                // TRANSLATORS: A row in the service coverage legend: homes marked with a ring, near a building with no place left. {0} is the count of people
                yield return new MapLegend.Entry { Colour = ServiceGapView.ColourOf(ServiceGap.Full), Name = Translations.T("Ring: full, {0} without a place", DisplayUnits.Count(full)) };
            }

            if (outOfReach > 0)
            {
                // TRANSLATORS: A row in the service coverage legend: homes marked with a disc, too far from any building. {0} is the count of people
                yield return new MapLegend.Entry { Colour = ServiceGapView.ColourOf(ServiceGap.OutOfReach), Name = Translations.T("Disc: out of reach, {0} without a place", DisplayUnits.Count(outOfReach)) };
            }
        }

#if UNITY_5_3_OR_NEWER
        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Layer = null;
            s_Legend = null;
            s_Pictures = null;
            s_Gaps = null;
            s_Buttons.Clear();
            s_LeftOut.Clear();
            s_Category = null;
            s_PicturesOf = null;
            s_PicturesVersion = int.MinValue;
            s_BuiltMap = null;
            s_BuiltReach = int.MinValue;
            s_BuiltCategory = null;
            s_BuiltFor = null;
            s_BuiltAt = float.MinValue;
            s_Note = string.Empty;
        }
#endif
    }
}
