using System.Collections.Generic;
using UnityEngine;

namespace OpenSquare.Presentation.Rendering
{
    /// <summary>
    /// Flat-colour materials made at runtime, until there is an art pass. Lit
    /// materials use URP/Lit (the shader the ground material already ships, so
    /// player builds include it); overlays use the game's own <see cref="Overlay"/>:
    /// flat colour, no light and no fog.
    /// </summary>
    public static class CityMaterials
    {
        /// <summary>
        /// The overlays' shader in Resources, so every player has it. Not URP/Unlit: nothing in the build asks for that
        /// one, so a player lacks it and overlays came out lit, dark at night and grey in the fog (#2129).
        /// </summary>
        public const string OverlayPath = "Shaders/Overlay";

        static readonly Dictionary<(Color, bool), Material> s_Cache = new Dictionary<(Color, bool), Material>();

        static Shader s_Overlay;
        static bool s_OverlayMissing;

        /// <summary>The shader of unlit materials (<see cref="OverlayPath"/>); the lit one, and an error in the log once, when it is missing.</summary>
        internal static Shader Overlay
        {
            get
            {
                if (s_Overlay != null) return s_Overlay;
                s_Overlay = Resources.Load<Shader>(OverlayPath);
                if (s_Overlay != null) return s_Overlay;
                if (!s_OverlayMissing) Debug.LogError($"The shader Resources/{OverlayPath} is missing: overlays are drawn lit.");
                s_OverlayMissing = true;
                return LitShader;
            }
        }

        internal static Shader LitShader => Shader.Find("Universal Render Pipeline/Lit");

        public static Material Lit(Color color, float smoothness = 0.1f) => Get(color, unlit: false, smoothness);

        public static Material Unlit(Color color) => Get(color, unlit: true, 0f);

        static Material Get(Color color, bool unlit, float smoothness)
        {
            if (s_Cache.TryGetValue((color, unlit), out Material cached) && cached != null)
            {
                return cached;
            }

            var material = new Material(unlit ? Overlay : LitShader) { name = (unlit ? "Unlit " : "Lit ") + ColorUtility.ToHtmlStringRGB(color) };
            material.SetColor("_BaseColor", color);
            if (!unlit)
            {
                material.SetFloat("_Smoothness", smoothness);
            }

            material.enableInstancing = true;
            s_Cache[(color, unlit)] = material;
            return material;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Cache.Clear();
            s_Overlay = null;
            s_OverlayMissing = false;
        }
    }
}
