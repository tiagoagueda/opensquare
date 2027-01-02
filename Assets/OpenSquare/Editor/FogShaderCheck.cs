using System.Collections.Generic;
using UnityEditor.Build;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenSquare.Editor
{
    /// <summary>
    /// Watches the shader variants a player build compiles, for the exponential
    /// fog the sky turns on from code (#2136): no scene has fog on, so Unity's
    /// automatic stripping once left it out of every build while the editor
    /// still drew it. The ground's shader stands for all of them, as the
    /// stripping is one setting for the project; only its lit pass is counted,
    /// the one that declares <c>multi_compile_fog</c> (its shadow and depth
    /// passes never have fog). <see cref="PlayerBuild"/> fails a batch build
    /// that compiled that pass without fog.
    /// </summary>
    public sealed class FogShaderCheck : IPreprocessShaders
    {
        const string GroundShader = "OpenSquare/Terrain";
        const string FoggedPass = "ForwardLit"; // SkyTests holds the name in the shader

        static bool s_Seen, s_Kept;

        /// <summary>
        /// True when this build compiled the ground's lit pass and none of its
        /// variants had the fog. False when that is unknown: the pass was not
        /// compiled again (a build that reused its data).
        /// </summary>
        public static bool Lost => s_Seen && !s_Kept;

        public static void Reset() => s_Seen = s_Kept = false;

        // Last, to see what every other stripper left.
        public int callbackOrder => int.MaxValue;

        public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
        {
            if (shader.name != GroundShader || snippet.passName != FoggedPass || data.Count == 0)
            {
                return;
            }

            s_Seen = true;
            var fog = new ShaderKeyword("FOG_EXP");
            foreach (ShaderCompilerData variant in data)
            {
                s_Kept |= variant.shaderKeywordSet.IsEnabled(fog);
            }
        }
    }
}
