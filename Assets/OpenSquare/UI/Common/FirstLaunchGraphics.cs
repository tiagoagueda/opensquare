using System;
using OpenSquare.Core.Setup;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The graphics a first launch starts from (issue #1013): on the first
    /// run only (no settings file), <see cref="UserSettings.Load"/> asks
    /// <see cref="GraphicsPresets.For"/> with what this machine reports, and
    /// saves the answer, so the options page shows it and the player can
    /// change it. The shadow cascades follow the shadow distance
    /// (<see cref="GraphicsPresets.CascadesFor"/>, in <see cref="GraphicsOptions"/>).
    /// </summary>
    public static class FirstLaunchGraphics
    {
        /// <summary>What this machine reports.</summary>
        public static GraphicsMachine ReadMachine()
        {
            Resolution screen = Screen.currentResolution;
            return new GraphicsMachine
            {
                GraphicsMemoryMB = SystemInfo.graphicsMemorySize,
                DeviceName = SystemInfo.graphicsDeviceName,
                Vendor = SystemInfo.graphicsDeviceVendor,
                ScreenWidth = screen.width,
                ScreenHeight = screen.height,
            };
        }

        /// <summary>Sets the graphics of <paramref name="settings"/> for this machine.</summary>
        public static void Choose(UserSettings settings)
        {
            GraphicsMachine machine = ReadMachine();
            GraphicsChoice choice = GraphicsPresets.For(machine);
            if (Array.IndexOf(QualitySettings.names, choice.Quality) >= 0)
            {
                settings.Quality = choice.Quality;
            }

            settings.Msaa = choice.Msaa;
            settings.ShadowDistance = choice.ShadowDistance;
            settings.RenderScale = choice.RenderScale;
            settings.TextureQuality = choice.Texture;
            settings.TextureFiltering = choice.Filtering;
            settings.ShadowQuality = choice.Shadow;
            settings.ObjectDetail = choice.Detail;
            Debug.Log($"OpenSquare: first launch on {machine.DeviceName} ({machine.GraphicsMemoryMB} MB, {machine.ScreenWidth}x{machine.ScreenHeight}): " +
                      $"{choice.Quality}, MSAA {choice.Msaa}, shadows {choice.ShadowDistance:0} m in {choice.ShadowCascades} cascades, render scale {choice.RenderScale:0.0#}, textures {choice.Texture}, filtering {choice.Filtering}, shadow quality {choice.Shadow}, object detail {choice.Detail}");
        }
    }
}
