using System.Collections.Generic;
using OpenSquare.Core.Keys;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Which level the end of a road takes where roads lie over each other (#1765): the one at the height the tool is
    /// set to, and a key (N) steps to the others. A ring at each level shows them, the wide one where the end goes.
    /// </summary>
    public sealed partial class RoadTool
    {
        /// <summary>The levels under the cursor, lowest first, and the one the end takes.</summary>
        readonly List<RoadLevel> m_Levels = new List<RoadLevel>();
        int m_LevelAt;

        /// <summary>The height the player stepped to, kept while there is a level at it under the cursor; null for the tool's own choice.</summary>
        float? m_SteppedTo;

        /// <summary>The levels the start and the end of the road being drawn take, world Y; null before there is one.</summary>
        static float? s_StartLevel, s_EndLevel;

        /// <summary>What the road being drawn is built with: <see cref="Shape"/>, its ends at the levels chosen under the cursor.</summary>
        static RoadShape DrawnShape
        {
            get
            {
                RoadShape shape = Shape;
                shape.StartLevel = s_StartLevel;
                shape.EndLevel = s_EndLevel;
                shape.Crest = true; // over a channel its straight line is too low for
                return shape;
            }
        }

        /// <summary>Puts the cursor's point on the level it takes, stepping to the next one up when the key is pressed.</summary>
        void SnapToLevel(EntityManager em, Keyboard keyboard, float3 ground)
        {
            float above = Vertical == RoadVerticalMode.FollowTerrain ? 0f : Elevation;
            RoadNetworkEditor.LevelsAt(em, ground, above, m_Levels);
            float wanted = (MapSession.HasMap ? MapSession.GroundHeight(ground.x, ground.z) : 0f) + above;
            m_LevelAt = m_SteppedTo is float height ? RoadLevels.At(m_Levels, height) : -1;
            if (m_LevelAt < 0)
            {
                m_SteppedTo = null;
                m_LevelAt = RoadLevels.Default(m_Levels, wanted, Core.Roads.Bridges.BridgeRules.Current.ViaductFrom);
            }

            if (m_Levels.Count > 1 && KeyInput.Pressed(KeyIds.RoadLevel, keyboard))
            {
                m_LevelAt = (m_LevelAt + 1) % m_Levels.Count;
                m_SteppedTo = m_Levels[m_LevelAt].Height;
            }

            RoadLevel level = m_Levels[m_LevelAt];
            m_HoverSnapped = level.Joins;
            m_Hover = level.Joins ? new float3(level.X, level.Height, level.Z) : new float3(ground.x, 0f, ground.z);
            s_EndLevel = level.Height;
        }

        /// <summary>The start is clicked: it keeps its level whatever the end takes.</summary>
        void StartAtLevel()
        {
            s_StartLevel = s_EndLevel;
            m_SteppedTo = null;
        }

        /// <summary>A road was built: the next one starts where it ended.</summary>
        void ChainLevel(RoadPlan built)
        {
            s_StartLevel = built != null ? built.EndHeight : s_EndLevel;
            m_SteppedTo = null;
        }

        /// <summary>A ring at every level under the cursor, where there is more than one: wide where the end goes, thin at the others.</summary>
        void AddLevelRings()
        {
            if (m_Levels.Count < 2 || m_HoverDeckEnd >= 0) return;
            for (int i = 0; i < m_Levels.Count; i++)
            {
                var at = new float3(m_Levels[i].X, m_Levels[i].Height + PreviewY, m_Levels[i].Z);
                if (i == m_LevelAt) m_Builder.AddAloftRing(at, 4f, 1.6f);
                else m_Builder.AddAloftRing(at, 3f, 0.4f);
            }
        }

        /// <summary>Which level the end takes and the key for the next, or null where there is only one.</summary>
        string LevelLine()
        {
            if (m_Levels.Count < 2 || !m_HasHover || m_HoverDeckEnd >= 0) return null;
            RoadLevel level = m_Levels[m_LevelAt];
            string which = level.Joins
                // TRANSLATORS: which of the roads lying over each other the end of the new road joins. {0} is which of them, counted from the lowest; {1} is how many there are; {2} is a key
                ? Translations.T("Joins the road on level {0} of {1} ({2} for the next).", m_LevelAt + 1, m_Levels.Count, KeyInput.Display(KeyIds.RoadLevel))
                // TRANSLATORS: the end of the new road joins none of the roads lying over each other there. {0} is which level it is on, counted from the lowest; {1} is how many there are; {2} is a key
                : Translations.T("Ends on its own on level {0} of {1} ({2} for the next).", m_LevelAt + 1, m_Levels.Count, KeyInput.Display(KeyIds.RoadLevel));
            return which;
        }
    }
}
