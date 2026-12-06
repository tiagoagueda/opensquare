using OpenSquare.Core.Terrain;
using UnityEngine;

namespace OpenSquare.Presentation.Terrain
{
    /// <summary>
    /// The contour lines on the terrain (issue #413), a layer over any lens (#480). The lines are drawn in the
    /// terrain shader from the height of each pixel, so there is no per-line geometry and no per-frame work on
    /// the CPU beyond setting four shader values. The interval follows the camera's height
    /// (<see cref="ContourIntervals"/>); a major line is thicker. Ground below sea level (the seabed) is drawn
    /// in a second colour, so a harbour or an outfall into the sea can be planned.
    /// Ground under a lake or river takes the bed's colour too (the terrain mesh carries the water's depth).
    /// <see cref="Interval"/>, <see cref="Opacity"/> and <see cref="Labels"/> are the player's settings
    /// (<c>UserSettings.Apply</c>); the HUD writes the heights on the major lines (<c>ContourLabels</c>).
    /// </summary>
    public static class TerrainContours
    {
        static readonly int MinorId = Shader.PropertyToID("_OsContourMinor");
        static readonly int MajorEveryId = Shader.PropertyToID("_OsContourMajorEvery");
        static readonly int ColourId = Shader.PropertyToID("_OsContourColour");
        static readonly int BedColourId = Shader.PropertyToID("_OsContourBedColour");

        /// <summary>Whether the layer is on.</summary>
        public static bool Enabled;

        /// <summary>The player's own interval in metres; 0 for the automatic one.</summary>
        public static float Interval;

        /// <summary>How strong the lines are, 0.1 to 1.</summary>
        public static float Opacity = ContourIntervals.DefaultOpacity;

        /// <summary>Whether the heights (and depths under water) are written on the major lines.</summary>
        public static bool Labels = true;

        /// <summary>The minor interval in force at the last draw, in metres; 0 while off. The HUD names it on mouse-over.</summary>
        public static float CurrentMinor { get; private set; }

        /// <summary>Sets the shader's values for this frame; the terrain renderer calls it before it draws.</summary>
        public static void Apply(Camera camera)
        {
            if (!Enabled || camera == null)
            {
                CurrentMinor = 0f;
                Shader.SetGlobalFloat(MinorId, 0f);
                return;
            }

            Vector3 at = camera.transform.position;
            float above = at.y - MapSession.GroundHeight(at.x, at.z);
            CurrentMinor = ContourIntervals.Minor(above, Interval);
            Shader.SetGlobalFloat(MinorId, CurrentMinor);
            Shader.SetGlobalFloat(MajorEveryId, ContourIntervals.MajorEvery);
            float opacity = ContourIntervals.ClampOpacity(Opacity);
            // Brown on land, as on a printed map; blue over the seabed.
            Shader.SetGlobalVector(ColourId, new Vector4(0.36f, 0.22f, 0.10f, opacity));
            Shader.SetGlobalVector(BedColourId, new Vector4(0.08f, 0.28f, 0.55f, opacity));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Enabled = false;
            CurrentMinor = 0f;
        }
    }
}
