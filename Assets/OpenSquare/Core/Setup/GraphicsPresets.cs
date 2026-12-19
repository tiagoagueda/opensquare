using System;

namespace OpenSquare.Core.Setup
{
    /// <summary>What the first launch knows of the machine (issue #1013).</summary>
    public struct GraphicsMachine
    {
        /// <summary>Graphics memory in MB as Unity reports it (shared memory on integrated graphics); 0 when unknown.</summary>
        public int GraphicsMemoryMB;

        /// <summary>The graphics card's name and vendor, as Unity reports them.</summary>
        public string DeviceName;
        public string Vendor;

        /// <summary>The screen, in pixels.</summary>
        public int ScreenWidth;
        public int ScreenHeight;
    }

    /// <summary>The graphics settings a first launch starts from.</summary>
    public struct GraphicsChoice
    {
        /// <summary>Quality level by name (ProjectSettings/QualitySettings.asset).</summary>
        public string Quality;

        /// <summary>Antialiasing samples: 1 (off), 2 or 4.</summary>
        public int Msaa;

        /// <summary>How far shadows reach, metres: one of the options page's distances.</summary>
        public float ShadowDistance;

        /// <summary>Shadow cascades: 2 for the short distance, 4 otherwise.</summary>
        public int ShadowCascades;

        /// <summary>3D rendering resolution relative to the screen.</summary>
        public float RenderScale;

        /// <summary>Texture quality, texture filtering and shadow quality steps (<see cref="GraphicsQuality"/>, issue #1268).</summary>
        public int Texture;
        public int Filtering;
        public int Shadow;
        public int Detail;
    }

    /// <summary>
    /// Chooses the graphics settings of a first launch from the machine
    /// (issue #1013), so a laptop with integrated graphics does not start at
    /// Ultra. Only the first launch (no settings file) asks; the choice is
    /// saved, so the options page shows it and the player can change it.
    /// Unity-free, tested in .NET; <c>UI/Common/FirstLaunchGraphics.cs</c>
    /// reads the machine. Measured figures are in docs/PERFORMANCE.md.
    /// </summary>
    public static class GraphicsPresets
    {
        public const string Medium = "Medium";
        public const string High = "High";
        public const string Ultra = "Ultra";

        /// <summary>Below this much graphics memory, a card gets the light settings.</summary>
        public const int LightBelowMB = 3 * 1024;

        /// <summary>Below this much (known) graphics memory, the light settings use half-size textures.</summary>
        public const int HalfTexturesBelowMB = 2 * 1024;

        /// <summary>Below this much (and at least <see cref="LightBelowMB"/>), the middle settings.</summary>
        public const int MiddleBelowMB = 6 * 1024;

        /// <summary>
        /// Whether a card is built into the processor (or is software
        /// rendering): it shares the system's memory, so its reported memory
        /// says little about its speed. Known by name, as Unity reports no type.
        /// </summary>
        public static bool IsIntegrated(string deviceName, string vendor)
        {
            string n = (deviceName ?? string.Empty).ToLowerInvariant();
            string v = (vendor ?? string.Empty).ToLowerInvariant();
            if (n.Length == 0 && v.Length == 0) return false;

            // Software renderers.
            if (n.Contains("llvmpipe") || n.Contains("swiftshader") || n.Contains("basic render") || n.Contains("softpipe")) return true;

            // Intel: everything but its Arc cards.
            if ((n.Contains("intel") || v.Contains("intel")) && !n.Contains("arc")) return true;

            // AMD APUs: "AMD Radeon(TM) Graphics", "Radeon Vega 8 Graphics", "Radeon 780M".
            if (n.Contains("radeon"))
            {
                string plain = n.Replace("(tm)", string.Empty).Replace("amd", string.Empty).Trim();
                if (plain == "radeon graphics" || (n.Contains("vega") && n.Contains("graphics")) || EndsWithMobileApuNumber(n)) return true;
            }

            // Apple silicon and phone-class chips share memory with the processor.
            if (n.StartsWith("apple", StringComparison.Ordinal) || n.Contains("adreno") || n.Contains("mali")) return true;
            return false;
        }

        // "Radeon 680M", "Radeon 780M", "Radeon 890M": the integrated graphics of Ryzen laptops.
        static bool EndsWithMobileApuNumber(string name)
        {
            string[] words = name.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return false;
            string last = words[words.Length - 1];
            return last.Length == 4 && last[3] == 'm' && last[0] >= '6' && last[0] <= '9' && char.IsDigit(last[1]) && char.IsDigit(last[2]);
        }

        /// <summary>The settings a first launch on <paramref name="m"/> starts from.</summary>
        public static GraphicsChoice For(GraphicsMachine m)
        {
            bool integrated = IsIntegrated(m.DeviceName, m.Vendor);
            bool unknown = m.GraphicsMemoryMB <= 0;
            bool aboveFullHd = m.ScreenHeight > 1080 || m.ScreenWidth > 1920;

            if (integrated || unknown || m.GraphicsMemoryMB < LightBelowMB)
            {
                return new GraphicsChoice
                {
                    Quality = Medium,
                    Msaa = 1,
                    ShadowDistance = 500f,
                    ShadowCascades = 2,
                    RenderScale = aboveFullHd ? 0.8f : 1f,
                    // Light: half-size textures on a card with under 2 GB (known), small shadow maps.
                    Texture = !unknown && m.GraphicsMemoryMB < HalfTexturesBelowMB ? GraphicsQuality.TextureHalf : GraphicsQuality.TextureFull,
                    Filtering = GraphicsQuality.FilteringOn,
                    Shadow = GraphicsQuality.ShadowLow,
                    Detail = GraphicsQuality.DetailNear,
                };
            }

            if (m.GraphicsMemoryMB < MiddleBelowMB)
            {
                return new GraphicsChoice
                {
                    Quality = High,
                    Msaa = 2,
                    ShadowDistance = 1000f,
                    ShadowCascades = 4,
                    RenderScale = 1f,
                    Texture = GraphicsQuality.ForPreset(High).Texture,
                    Filtering = GraphicsQuality.ForPreset(High).Filtering,
                    Shadow = GraphicsQuality.ForPreset(High).Shadow,
                    Detail = GraphicsQuality.ForPreset(High).Detail,
                };
            }

            // Today's defaults: a discrete card with room to spare.
            return new GraphicsChoice
            {
                Quality = Ultra,
                Msaa = 4,
                ShadowDistance = 1500f,
                ShadowCascades = 4,
                RenderScale = 1f,
                Texture = GraphicsQuality.ForPreset(Ultra).Texture,
                Filtering = GraphicsQuality.ForPreset(Ultra).Filtering,
                Shadow = GraphicsQuality.ForPreset(Ultra).Shadow,
                Detail = GraphicsQuality.ForPreset(Ultra).Detail,
            };
        }

        /// <summary>Shadow cascades for a shadow distance: the short distances need fewer.</summary>
        public static int CascadesFor(float shadowDistance) => shadowDistance <= 500f ? 2 : 4;
    }
}
