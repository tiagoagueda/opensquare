using System.Collections.Generic;
using OpenSquare.Core.Setup;
using UnityEngine;

namespace OpenSquare.Presentation.Rendering
{
    /// <summary>
    /// The one place the 3D views get a colour that means something (issue #907): a tool's preview, a
    /// highlight, a state on a map mode. It comes from <see cref="ColourPalettes.View(ViewTone, float)"/>, so
    /// the colour-blind palettes and high contrast reach the world as they reach the HUD. The materials made
    /// here are recoloured when the palette changes, so a tool that made its materials once keeps up.
    /// Colours that are art (sky, water, materials) stay where they are drawn, on the allow list of
    /// <c>UiColourRulesTests</c>.
    /// </summary>
    public static class ViewColours
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        static readonly Dictionary<(ViewTone tone, float lighten, CityMaterials.Kind kind, float smoothness), Material> s_Materials =
            new Dictionary<(ViewTone, float, CityMaterials.Kind, float), Material>();

        static bool s_Listening;

        /// <summary>A palette colour as a Unity colour, opaque unless <paramref name="alpha"/> says otherwise.</summary>
        public static Color Of(Rgb colour, float alpha = 1f) => new Color(colour.R, colour.G, colour.B, alpha);

        /// <summary>The colour of <paramref name="tone"/> in the palette in force, lightened towards white by <paramref name="lighten"/>.</summary>
        public static Color Of(ViewTone tone, float lighten = 0f) => Of(ColourPalettes.View(tone, lighten));

        /// <summary>An unlit material in <paramref name="tone"/>, for previews and overlays; it follows the palette.</summary>
        public static Material Unlit(ViewTone tone, float lighten = 0f) => Get(tone, lighten, CityMaterials.Kind.Overlay, 0f);

        /// <summary>The same for a lamp that stands in the world (<see cref="CityMaterials.UnlitInFog"/>); it follows the palette.</summary>
        public static Material UnlitInFog(ViewTone tone) => Get(tone, 0f, CityMaterials.Kind.InFog, 0f);

        /// <summary>A lit material in <paramref name="tone"/>; it follows the palette.</summary>
        public static Material Lit(ViewTone tone, float smoothness = 0.1f) => Get(tone, 0f, CityMaterials.Kind.Lit, smoothness);

        static Material Get(ViewTone tone, float lighten, CityMaterials.Kind kind, float smoothness)
        {
            Listen();
            var key = (tone, lighten, kind, smoothness);
            if (s_Materials.TryGetValue(key, out Material cached) && cached != null) return cached;

            var material = new Material(CityMaterials.ShaderOf(kind)) { name = kind + " " + tone, enableInstancing = true };
            material.SetColor(BaseColorId, Of(tone, lighten));
            if (kind == CityMaterials.Kind.Lit) material.SetFloat("_Smoothness", smoothness);
            s_Materials[key] = material;
            return material;
        }

        static void Listen()
        {
            if (s_Listening) return;
            s_Listening = true;
            ColourPalettes.Changed -= Recolour;
            ColourPalettes.Changed += Recolour;
        }

        static void Recolour()
        {
            foreach (KeyValuePair<(ViewTone tone, float lighten, CityMaterials.Kind kind, float smoothness), Material> m in s_Materials)
            {
                if (m.Value != null) m.Value.SetColor(BaseColorId, Of(m.Key.tone, m.Key.lighten));
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Materials.Clear();
            s_Listening = false;
        }
    }
}
