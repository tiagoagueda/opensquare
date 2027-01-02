using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Underground;
using OpenSquare.Presentation.Terrain;
using OpenSquare.Presentation.Tools;
using OpenSquare.Presentation.Underground;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    public sealed partial class Hud
    {
        /// <summary>The lens box (#478): in the Lens slot, with the legend, the layers, the minimap and the palette.</summary>
        LensBox m_LensBox;

        Minimap m_Minimap;
        LensFollower m_LensFollower;
        IVisualElementScheduledItem m_LensTicker;
        string m_LensBoxActive;

        const string LensSlotId = "lens";

        /// <summary>The HUD's lens box, made on first use.</summary>
        public LensBox LensBox => m_LensBox ??= new LensBox();

        /// <summary>
        /// Puts the lens box in the HUD's Lens slot (#456) and starts what keeps it up to date: the legends it
        /// takes in (#479), the layers (#480), the minimap (#482) and the lens following the tool (#481).
        /// Called each time the HUD is built.
        /// </summary>
        void MountLensBox(VisualElement hud)
        {
            LensBox box = LensBox;
            box.Root.RemoveFromHierarchy();
            box.ClearLegends();
            hud.Add(box.Root);
            HudLayout.Place(box.Root, HudSlot.Lens);
            box.Root.SetShown(false);

            box.ExpandedChanged -= OnLensBoxExpanded;
            box.ExpandedChanged += OnLensBoxExpanded;
            box.FavouriteRequested = ToggleLensFavourite;

            // TRANSLATORS: A text in the hud, beside the mountain icon. Short text: keep the translation short too
            box.AddLayerToggle(LensLayers.Contours, IconKind.Mountain, "Contour lines", () => TerrainContours.Enabled, on => TerrainContours.Enabled = on);
            box.AddLayerToggle(LensLayers.Underground, IconKind.Underground, "See through the ground",
                () => UndergroundView.Mode != UndergroundViewMode.Off,
                on => UndergroundView.SetMode(on ? UndergroundViewMode.XRay : UndergroundViewMode.Off));
            box.AddLayerToggle(LensLayers.NoWater, IconKind.Water, "Hide the water, to see the beds (Shift+I)", () => WaterView.Hidden, WaterView.SetHidden);
            // TRANSLATORS: A text in the hud, beside the district icon. Short text: keep the translation short too
            box.AddLayerToggle(LensLayers.DistrictNames, IconKind.District, "District names", () => DistrictsHud.NamesLayer, on => DistrictsHud.NamesLayer = on);

            if (m_Minimap == null) m_Minimap = new Minimap();
            m_Minimap.Root.RemoveFromHierarchy();
            box.MinimapSlot.Add(m_Minimap.Root);

            m_LensFollower ??= new LensFollower(new LensScreen(this));
            m_LensTicker?.Pause();   // built again: one ticker only
            m_LensTicker = box.Root.schedule.Execute(TickLensBox);
            m_LensTicker.Every(200);
        }

        void OnLensBoxExpanded()
        {
            LensBox box = LensBox;
            if (box.Expanded)
            {
                RebuildLensPalette();
                // In the Lens slot, so Esc (the layout's one ladder) and another panel in the slot fold it.
                HudLayout.Open(HudSlot.Lens, LensSlotId, () => box.SetExpanded(false));
            }
            else
            {
                HudLayout.Closed(LensSlotId);
            }

            TickLensBox();
        }

        /// <summary>The Layers button: opens the lens box with its palette, or folds the palette.</summary>
        void ToggleLensBox()
        {
            if (m_OpenMenu != null) SetOpenMenu(null);
            LensBox.SetExpanded(!LensBox.Expanded);
        }

        void RebuildLensPalette() => LensBox.BuildPalette(HudRegistry.Overlays, ChooseLens);

        /// <summary>A lens chosen from the palette or a favourite: it takes the ground from any other; chosen again, it goes.</summary>
        void ChooseLens(HudOverlay overlay)
        {
            if (overlay == null || !overlay.Available) return;
            bool now = !overlay.IsShown();
            foreach (HudOverlay other in HudRegistry.Overlays.Where(x => x != overlay && x.Available && x.IsShown() && !LensLayers.IsLayerMode(x.Id)))
            {
                other.Show(false);
            }

            overlay.Show(now);
            // The player picked it, so a tool in hand no longer owns the lens (#481).
            LensBox.SetExpanded(false);
            TickLensBox();
        }

        void ToggleLensFavourite(HudOverlay overlay)
        {
            UserSettings settings = UserSettings.Current;
            if (!LensFavourites.Toggle(ref settings.LensFavourites, overlay.Id)) return; // all four are taken
            settings.Save();
            TickLensBox();
        }

        /// <summary>F1 to F4 choose the lens on them (#478). Called from the HUD's keys, when no text is typed.</summary>
        void UpdateLensKeys(Keyboard keyboard)
        {
            if (keyboard == null) return;
            string[] slots = UserSettings.Current.LensFavourites;
            for (int i = 0; i < LensFavourites.Count; i++)
            {
                bool pressed = i switch
                {
                    0 => KeyInput.Pressed(KeyIds.Lens1, keyboard),
                    1 => KeyInput.Pressed(KeyIds.Lens2, keyboard),
                    2 => KeyInput.Pressed(KeyIds.Lens3, keyboard),
                    _ => KeyInput.Pressed(KeyIds.Lens4, keyboard),
                };
                if (!pressed || slots == null || i >= slots.Length || string.IsNullOrEmpty(slots[i])) continue;
                ChooseLens(FindLens(slots[i]));
                return;
            }
        }

        static HudOverlay FindLens(string id) => HudRegistry.Overlays.FirstOrDefault(o => o.Id == id);

        /// <summary>The map mode shown now, apart from those that are layers.</summary>
        static HudOverlay ActiveLens()
        {
            foreach (HudOverlay o in HudRegistry.Overlays)
            {
                if (o.Available && !LensLayers.IsLayerMode(o.Id) && o.IsShown()) return o;
            }

            return null;
        }

        /// <summary>Four times a second: legends in, header and favourites up to date, the box shown or not, the tool's lens, the minimap.</summary>
        void TickLensBox()
        {
            LensBox box = m_LensBox;
            if (box == null || m_PanelLayer == null) return;

            // Legends other lanes put on the HUD's layer move into the box; one taken in before (os-legend-hosted)
            // and put back on the layer by a rebuild goes in again (M13 w8 U, #829: it floated over the box).
            foreach (VisualElement child in m_PanelLayer.Children().ToList())
            {
                if (child.ClassListContains("os-legend")) box.AdoptLegend(child);
            }

            m_LensFollower?.Tick(RuleOfToolInHand() ?? LensRules.Selected);   // else the selected network piece's lens (#435)

            HudOverlay active = ActiveLens();
            string activeId = active?.Id;
            if (activeId != m_LensBoxActive || (active == null) != (box.ActiveId == null))
            {
                m_LensBoxActive = activeId;
                box.SetActive(active);
                if (box.Expanded) RebuildLensPalette();
            }

            box.SetFavourites(UserSettings.Current.LensFavourites, FindLens, activeId, ChooseLens);
            box.RefreshLayerToggles();
            box.RefreshLegendHost();

            bool hasMap = Core.Terrain.MapSession.HasMap;
            bool anyLayer = TerrainContours.Enabled || UndergroundView.Mode != UndergroundViewMode.Off || WaterView.Hidden || DistrictsHud.NamesLayer;
            bool shown = hasMap && (box.Expanded || active != null || box.HasLegend || anyLayer);
            box.Root.SetShown(shown);
            box.MinimapSlot.SetShown(shown);
            if (shown) m_Minimap?.Tick();
            if (shown) KeepLensBoxClear(box.Root);
        }

        /// <summary>The lens box's right edge in Panels.uss (.os-slot-lens).</summary>
        const float LensBoxRight = 10f;

        float m_LensBoxRight = LensBoxRight;

        /// <summary>
        /// The lens box steps left of what stands beside it at its height (M13 w8 U, #829): the Manage rail, when
        /// the box is tall (the palette, a long legend), and a manager open in the Manage slot (the Districts
        /// manager turns its lens on). It covered both before.
        /// </summary>
        void KeepLensBoxClear(VisualElement box)
        {
            if (box.panel == null) return;
            float width = box.panel.visualTree.layout.width;
            Rect at = box.worldBound;
            if (float.IsNaN(width) || float.IsNaN(at.height) || at.height <= 0f) return;
            float right = LensBoxRight;
            void Avoid(VisualElement other)
            {
                if (other == null || other == box || other.panel != box.panel || other.ClassListContains("os-hidden")) return;
                if (other.resolvedStyle.display == DisplayStyle.None || other.resolvedStyle.visibility == Visibility.Hidden) return;
                Rect o = other.worldBound;
                if (float.IsNaN(o.width) || o.width <= 0f || o.yMax <= at.yMin || o.yMin >= at.yMax) return;
                right = Mathf.Max(right, width - o.xMin + 6f);
            }

            Avoid(m_ManageRail);
            box.panel.visualTree.Query<VisualElement>(className: HudLayout.ClassOf(HudSlot.Manage)).ForEach(Avoid);
            if (Mathf.Abs(right - m_LensBoxRight) < 0.5f) return;
            m_LensBoxRight = right;
            if (right <= LensBoxRight + 0.5f) box.style.right = StyleKeyword.Null;
            else box.style.right = right;
        }

        /// <summary>The rule of the first tool in hand that has one (#481), or null.</summary>
        static LensRule RuleOfToolInHand()
        {
            foreach (HudTool tool in HudRegistry.Tools)
            {
                if (!tool.IsActive()) continue;
                LensRule rule = LensRules.For(tool.Id, tool.Group);
                if (rule != null) return rule;
            }

            return null;
        }

        /// <summary>What the lens follower turns on and off.</summary>
        sealed class LensScreen : LensFollower.IScreen
        {
            readonly Hud m_Hud;

            public LensScreen(Hud hud) => m_Hud = hud;

            // A lesson's land-use plan is not the player's lens, to come back after a tool, and it stays while they zone (#1998).
            public string Lens => LandUseTool.PlanForLesson ? null : ActiveLens()?.Id;

            public bool CanShow(string lens) => FindLens(lens)?.Available == true && !(LandUseTool.PlanForLesson && lens == "zoning");

            public void SetLens(string lens)
            {
                foreach (HudOverlay o in HudRegistry.Overlays)
                {
                    if (o.Available && !LensLayers.IsLayerMode(o.Id) && o.IsShown() && o.Id != lens) o.Show(false);
                }

                HudOverlay wanted = lens == null ? null : FindLens(lens);
                if (wanted != null && wanted.Available && !wanted.IsShown()) wanted.Show(true);
            }

            public bool Layer(string layer) => layer switch
            {
                LensLayers.Contours => TerrainContours.Enabled,
                LensLayers.Underground => UndergroundView.Mode != UndergroundViewMode.Off,
                LensLayers.NoWater => WaterView.Hidden,
                LensLayers.DistrictNames => DistrictsHud.NamesLayer,
                _ => false,
            };

            public void SetLayer(string layer, bool on)
            {
                switch (layer)
                {
                    case LensLayers.Contours: TerrainContours.Enabled = on; break;
                    case LensLayers.Underground: UndergroundView.SetMode(on ? UndergroundViewMode.XRay : UndergroundViewMode.Off); break;
                    case LensLayers.NoWater: WaterView.SetHidden(on); break;
                    case LensLayers.DistrictNames: DistrictsHud.NamesLayer = on; break;
                }
            }
        }
    }
}
