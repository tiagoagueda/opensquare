using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The lens box (issues #478, #479, #480, #482): the box in the HUD's Lens slot that shows the active
    /// lens. From top to bottom: the header (the active lens's swatch, icon and name, or "No lens"), the
    /// palette of map modes in named groups, then three places other lanes fill: the legend
    /// (<see cref="SetLegend"/>), the layer toggles (<see cref="AddLayerToggle"/>) and the minimap
    /// (<see cref="MinimapSlot"/>). Each is hidden while it is empty. Pictures first: a map mode is its swatch
    /// and icon, and its name and how to improve it show on mouse-over.
    /// </summary>
    public sealed class LensBox
    {
        readonly VisualElement m_Header;
        readonly VisualElement m_HeaderSwatch;
        readonly VisualElement m_HeaderIcon;
        readonly Label m_HeaderName;
        readonly VisualElement m_Palette;
        readonly VisualElement m_LegendHost;
        readonly VisualElement m_Layers;
        readonly Dictionary<string, Button> m_LayerToggles = new Dictionary<string, Button>();
        readonly Dictionary<string, Func<bool>> m_LayerStates = new Dictionary<string, Func<bool>>();

        /// <summary>The box; the HUD puts it in the Lens slot.</summary>
        public VisualElement Root { get; }

        /// <summary>Where the minimap goes (#482); an empty box, hidden until something is put in it.</summary>
        public VisualElement MinimapSlot { get; }

        public LensBox()
        {
            Root = Ui.Box("os-lens-box");
            Root.name = "lens-box";

            m_Header = Ui.Box("os-lens-header");
            m_HeaderSwatch = Ui.Box("os-lens-swatch", "os-lens-header-swatch");
            m_HeaderIcon = Ui.Box("os-lens-header-icon");
            m_HeaderName = new Label { name = "lens-name" };
            m_HeaderName.AddToClassList("os-lens-name");
            m_Header.Add(m_HeaderSwatch);
            m_Header.Add(m_HeaderIcon);
            m_Header.Add(m_HeaderName);
            Root.Add(m_Header);

            m_Palette = Ui.Box("os-lens-palette");
            Root.Add(m_Palette);

            m_LegendHost = Ui.Box("os-lens-legend");
            m_LegendHost.SetShown(false);
            Root.Add(m_LegendHost);

            m_Layers = Ui.Box("os-lens-layers");
            m_Layers.SetShown(false);
            Root.Add(m_Layers);

            MinimapSlot = Ui.Box("os-lens-minimap");
            MinimapSlot.SetShown(false);
            Root.Add(MinimapSlot);

            SetActive(null);
        }

        /// <summary>Names the active lens in the header, with its swatch and icon; null says there is none.</summary>
        public void SetActive(HudOverlay overlay)
        {
            m_HeaderSwatch.SetShown(overlay != null);
            m_HeaderIcon.Clear();
            if (overlay == null)
            {
                Ui.Localise(m_HeaderName, "No lens");
                m_HeaderName.tooltip = string.Empty;
                return;
            }

            FillSwatch(m_HeaderSwatch, overlay.Swatch);
            m_HeaderIcon.Add(new Icon(overlay.Icon));
            Ui.Localise(m_HeaderName, overlay.Name);
            m_HeaderName.tooltip = TooltipOf(overlay);
        }

        /// <summary>
        /// Builds the palette: the map modes in named groups, each a tile with its swatch and icon.
        /// <paramref name="choose"/> is called with the tile's overlay when it is clicked (a map mode that is
        /// not available yet does nothing, and shows when it comes).
        /// </summary>
        public void BuildPalette(IEnumerable<HudOverlay> overlays, Action<HudOverlay> choose)
        {
            m_Palette.Clear();
            HudOverlay active = null;
            foreach ((string group, List<HudOverlay> members) in LensTaxonomy.Grouped(overlays, o => o.Group))
            {
                var section = Ui.Box("os-lens-group");
                var title = Ui.Text(LensTaxonomy.NameOf(group), "os-lens-group-name");
                section.Add(title);
                var tiles = Ui.Box("os-lens-tiles");
                foreach (HudOverlay overlay in members)
                {
                    HudOverlay o = overlay;
                    bool on = o.Available && o.IsShown();
                    if (on && active == null) active = o;
                    tiles.Add(Tile(o, on, () => choose?.Invoke(o)));
                }

                section.Add(tiles);
                m_Palette.Add(section);
            }

            SetActive(active);
        }

        /// <summary>A palette tile: the swatch strip over the icon, lit while it is the active lens.</summary>
        static Button Tile(HudOverlay o, bool on, Action clicked)
        {
            var tile = new Button(clicked) { name = "overlay." + o.Id };
            tile.AddToClassList("os-tool");
            tile.AddToClassList("os-lens-tile");
            tile.EnableInClassList("os-on", on);
            // Disabled buttons get no hover, so a coming lens stays enabled and does nothing.
            tile.EnableInClassList("os-coming", !o.Available);
            var strip = Ui.Box("os-lens-swatch");
            FillSwatch(strip, o.Swatch);
            tile.Add(strip);
            tile.Add(new Icon(o.Icon));
            tile.tooltip = TooltipOf(o);
            return tile;
        }

        /// <summary>The name, and how to improve what it shows (#685), or when a map mode that is not there yet arrives.</summary>
        static string TooltipOf(HudOverlay o)
        {
            if (!o.Available) return Translations.T(o.Name) + " · " + Translations.T(o.Coming);
            string help = LensHelp.For(o.Id);
            return help != null ? Translations.T(o.Name) + "\n" + Translations.T(help) : Translations.T(o.Name);
        }

        static void FillSwatch(VisualElement strip, uint[] colours)
        {
            strip.Clear();
            foreach (uint rgb in colours != null && colours.Length > 0 ? colours : LensTaxonomy.PlainSwatch)
            {
                var stop = Ui.Box("os-lens-swatch-stop");
                stop.style.backgroundColor = new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
                strip.Add(stop);
            }
        }

        /// <summary>Puts the active lens's legend in the box, in place of the last one; null empties the place.</summary>
        public void SetLegend(VisualElement legend)
        {
            m_LegendHost.Clear();
            if (legend != null) m_LegendHost.Add(legend);
            m_LegendHost.SetShown(legend != null);
        }

        /// <summary>
        /// Adds a toggle for a layer drawn over the city (#480), or replaces the one with this id. It is an icon
        /// button lit while <paramref name="isOn"/> says so; the name shows on mouse-over.
        /// </summary>
        public Button AddLayerToggle(string id, IconKind icon, [Localised] string englishName, Func<bool> isOn, Action<bool> set)
        {
            RemoveLayerToggle(id);
            Button b = null;
            b = Ui.IconButton(icon, englishName, () =>
            {
                set?.Invoke(!(isOn?.Invoke() ?? false));
                RefreshLayerToggles();
            }, "os-lens-layer");
            b.name = "layer." + id;
            b.EnableInClassList("os-on", isOn?.Invoke() ?? false);
            m_LayerToggles[id] = b;
            m_LayerStates[id] = isOn;
            m_Layers.Add(b);
            m_Layers.SetShown(true);
            return b;
        }

        /// <summary>Takes a layer toggle away.</summary>
        public void RemoveLayerToggle(string id)
        {
            if (!m_LayerToggles.TryGetValue(id, out Button old)) return;
            old.RemoveFromHierarchy();
            m_LayerToggles.Remove(id);
            m_LayerStates.Remove(id);
            m_Layers.SetShown(m_LayerToggles.Count > 0);
        }

        /// <summary>The ids of the layer toggles, in the order added (for tests).</summary>
        public IReadOnlyCollection<string> LayerIds => m_LayerToggles.Keys;

        /// <summary>Lights the toggles to match their layers.</summary>
        public void RefreshLayerToggles()
        {
            foreach (KeyValuePair<string, Button> t in m_LayerToggles)
            {
                t.Value.EnableInClassList("os-on", m_LayerStates[t.Key]?.Invoke() ?? false);
            }
        }
    }
}
