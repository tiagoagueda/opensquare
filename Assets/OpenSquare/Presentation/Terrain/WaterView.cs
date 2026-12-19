using System;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Tools;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Terrain
{
    /// <summary>The kinds of water surface the game draws, each by its own renderer.</summary>
    public enum WaterSurfaceKind
    {
        /// <summary>The water carried by the ground's grid: the sea, lakes, wide rivers, reservoirs (<see cref="TerrainRenderer"/>).</summary>
        Grid,

        /// <summary>Streams and narrow rivers drawn along their lines (<see cref="WaterLineRenderer"/>).</summary>
        Lines,

        /// <summary>Ponds and small lakes drawn to their outline (<see cref="WaterPondRenderer"/>).</summary>
        Ponds,
    }

    /// <summary>
    /// The view without the water surface (issue #1267): Shift+I hides the
    /// sea, rivers, lakes and ponds, foam and shore included (they are drawn
    /// by the water's own shader), so the bed shows, shaded by its depth with a
    /// line every <see cref="BandMetres"/>; the cursor reads the depth below
    /// the tide's level now, or below a river's or lake's own surface. Ships
    /// and boats stay where they float. It goes with the underground view: with
    /// both, a tunnel under a river shows whole through the bed. A view only,
    /// kept in the player's settings (<c>HideWater</c>), never in the save: it
    /// never changes the city.
    /// </summary>
    public sealed class WaterView : MonoBehaviour
    {
        static readonly int HiddenId = Shader.PropertyToID("_OsWaterHidden");
        static readonly int BandId = Shader.PropertyToID("_OsBedBand");

        /// <summary>The depth between two lines drawn on the bed, metres.</summary>
        public const float BandMetres = 5f;

        /// <summary>Whether the water surface is hidden.</summary>
        public static bool Hidden { get; private set; }

        /// <summary>Raised when the water is hidden or shown again.</summary>
        public static event Action Changed;

        /// <summary>Under what water the ground under the cursor lies, while the water is hidden.</summary>
        public static WaterBedKind HoverKind { get; private set; }

        /// <summary>Metres of water over the ground under the cursor (0 when dry or nothing is hovered).</summary>
        public static float HoverDepth { get; private set; }

        /// <summary>Whether the cursor is on the map.</summary>
        public static bool HasHover { get; private set; }

        /// <summary>Hides the water surface or shows it again; tells whoever listens (the settings keep it).</summary>
        public static void SetHidden(bool hidden)
        {
            Shader.SetGlobalFloat(HiddenId, hidden ? 1f : 0f);
            Shader.SetGlobalFloat(BandId, BandMetres);
            if (Hidden == hidden) return;
            Hidden = hidden;
            Changed?.Invoke();
        }

        public static void Toggle() => SetHidden(!Hidden);

        /// <summary>Whether a kind of water surface is drawn now: none of them while the water is hidden.</summary>
        public static bool Draws(WaterSurfaceKind kind) => !Hidden;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Hidden = false;
            Changed = null;
            HasHover = false;
            HoverDepth = 0f;
            HoverKind = WaterBedKind.Dry;
        }

        void OnEnable() => SetHidden(Hidden);   // the shader's value, after a domain reload or a new scene

        void Update()
        {
            Keyboard keyboard = ToolCoordinator.TextInputActive ? null : Keyboard.current;
            if (ToolCoordinator.PlainKeys(keyboard) && KeyInput.Pressed(KeyIds.HideWater, keyboard))
            {
                Toggle();
            }

            HasHover = false;
            HoverDepth = 0f;
            HoverKind = WaterBedKind.Dry;
            if (Hidden && MapSession.HasMap)
            {
                ReadHover(MapSession.Current);
            }
        }

        /// <summary>The depth of the bed under the cursor.</summary>
        static void ReadHover(TerrainMap map)
        {
            Camera camera = Camera.main;
            Mouse mouse = Mouse.current;
            if (camera == null || mouse == null) return;
            Vector2 pointer = mouse.position.ReadValue();
            if (ToolCoordinator.IsOverPanel(pointer)) return;
            Ray ray = camera.ScreenPointToRay(pointer);
            if (!map.Raycast(ray.origin, ray.direction, camera.farClipPlane, out float3 hit)) return;

            float ground = map.HeightAt(hit.xz);
            float surface = map.WaterSurfaceAt(hit.xz);
            bool tidal = map.Definition.IsTidal(surface);
            float tide = TideClock.SeaLevelNow(map.Definition);
            HasHover = true;
            HoverKind = WaterBed.Kind(ground, surface, tidal, tide);
            HoverDepth = WaterBed.Depth(ground, surface, tidal, tide);
        }

        /// <summary>One line for the HUD: the depth under the cursor and the key.</summary>
        public static string Hint()
        {
            string key = KeyInput.Display(KeyIds.HideWater);
            string depth = !HasHover ? null : HoverKind switch
            {
                // TRANSLATORS: hint with the water hidden (Shift+I), over the sea; {0} is a depth with its unit ("12 m"). The sea's level changes with the tide.
                WaterBedKind.Sea => Translations.T("The bed here is {0} below the sea's level now.", DisplayUnits.Length(HoverDepth)),
                // TRANSLATORS: hint with the water hidden, over a river, lake or pond; {0} is a depth with its unit ("3 m").
                WaterBedKind.Inland => Translations.T("The bed here is {0} below the water's surface.", DisplayUnits.Length(HoverDepth)),
                _ => Translations.T("No water over the ground here."),
            };
            // TRANSLATORS: hint while the water surface is hidden; {0} is the contour spacing with its unit ("5 m"), {1} the key that shows the water again ("Shift+I").
            string line = Translations.T("Water hidden: the beds show their depth, a line every {0}. {1} shows the water again.",
                DisplayUnits.Length(BandMetres), key);
            return depth != null ? depth + "\n" + line : line;
        }
    }
}
