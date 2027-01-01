using System.Collections.Generic;
using UnityEngine;

namespace OpenSquare.Presentation.Rendering
{
    /// <summary>
    /// Flat-colour materials made at runtime, until there is an art pass. Lit
    /// materials use URP/Lit (the shader the ground material already ships, so
    /// player builds include it). Overlays (previews, highlights, map modes) use the
    /// game's own <see cref="Overlay"/>: flat colour, no light and no fog. What shines
    /// or is black in the world itself (signal lamps, flames, tunnel mouths) is as flat
    /// but fades into the fog with what it stands on (<see cref="UnlitInFog"/>).
    /// </summary>
    public static class CityMaterials
    {
        /// <summary>
        /// The overlays' shader in Resources, so every player has it. Not URP/Unlit: nothing in the build asks for that
        /// one, so a player lacks it and overlays came out lit, dark at night and grey in the fog (#2129).
        /// </summary>
        public const string OverlayPath = "Shaders/Overlay";

        /// <summary>The same with fog. A shader of its own, not a keyword on the overlays': one set only from code is stripped from players.</summary>
        public const string InFogPath = "Shaders/UnlitInFog";

        internal enum Kind
        {
            Lit,
            Overlay,
            InFog,
        }

        static readonly Dictionary<(Color, Kind), Material> s_Cache = new Dictionary<(Color, Kind), Material>();

        static Shader s_Overlay, s_InFog;
        static bool s_OverlayMissing, s_InFogMissing;

        /// <summary>The shader of unlit materials (<see cref="OverlayPath"/>); the lit one, and an error in the log once, when it is missing.</summary>
        internal static Shader Overlay => Load(OverlayPath, ref s_Overlay, ref s_OverlayMissing);

        internal static Shader ShaderOf(Kind kind) => kind switch
        {
            Kind.Overlay => Overlay,
            Kind.InFog => Load(InFogPath, ref s_InFog, ref s_InFogMissing),
            _ => LitShader,
        };

        static Shader Load(string path, ref Shader shader, ref bool missing)
        {
            if (shader != null) return shader;
            shader = Resources.Load<Shader>(path);
            if (shader != null) return shader;
            if (!missing) Debug.LogError($"The shader Resources/{path} is missing: what it is for is drawn lit.");
            missing = true;
            return LitShader;
        }

        internal static Shader LitShader => Shader.Find("Universal Render Pipeline/Lit");

        public static Material Lit(Color color, float smoothness = 0.1f) => Get(color, Kind.Lit, smoothness);

        /// <summary>For overlays: full colour at any hour and distance.</summary>
        public static Material Unlit(Color color) => Get(color, Kind.Overlay, 0f);

        /// <summary>For things in the world that shine, or let no light out: full colour by night, and fog as on what is beside them.</summary>
        public static Material UnlitInFog(Color color) => Get(color, Kind.InFog, 0f);

        static Material Get(Color color, Kind kind, float smoothness)
        {
            if (s_Cache.TryGetValue((color, kind), out Material cached) && cached != null)
            {
                return cached;
            }

            var material = new Material(ShaderOf(kind)) { name = kind + " " + ColorUtility.ToHtmlStringRGB(color) };
            material.SetColor("_BaseColor", color);
            if (kind == Kind.Lit)
            {
                material.SetFloat("_Smoothness", smoothness);
            }

            material.enableInstancing = true;
            s_Cache[(color, kind)] = material;
            return material;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Cache.Clear();
            s_Overlay = s_InFog = null;
            s_OverlayMissing = s_InFogMissing = false;
        }
    }
}
