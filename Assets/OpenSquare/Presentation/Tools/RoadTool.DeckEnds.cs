using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Roads;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Snapping to the ends of a landmark's decks (issue #925): while a road,
    /// track or path is being drawn, each free deck end shows a marker (a ring at
    /// the deck's height, with a stroke the way the deck runs out of it), and
    /// the cursor snaps to one within <see cref="DeckEnds.SnapRadius"/> across
    /// the ground, or near it on the screen when it stands high. A road started
    /// there takes the deck's cross-section (its preset, lanes, gauge and power)
    /// when the one in hand is not it, starts as a viaduct (a tunnel under the
    /// ground) at the deck's height, and leaves along the deck's heading; one
    /// drawn to it arrives along it. What is built is an ordinary road. Part of
    /// <see cref="RoadTool"/>.
    /// </summary>
    public sealed partial class RoadTool
    {
        readonly List<LandmarkDeckEnd> m_DeckEnds = new List<LandmarkDeckEnd>();
        uint m_DeckEndsVersion;
        bool m_DeckEndsRead;

        /// <summary>The deck end under the cursor (index in <see cref="m_DeckEnds"/>), or -1.</summary>
        int m_HoverDeckEnd = -1;

        /// <summary>The road being drawn starts at a deck end, and leaves it along <see cref="m_StartHeading"/>.</summary>
        bool m_StartAtDeck;
        float3 m_StartHeading;

        Mesh m_DeckEndMesh;
        readonly RoadMeshBuilder m_DeckEndBuilder = new RoadMeshBuilder();
        readonly List<DeckEnd> m_DeckEndCandidates = new List<DeckEnd>();
        readonly List<int> m_DeckEndIndices = new List<int>();
        readonly List<double> m_DeckEndScreen = new List<double>();

        bool DrawsNetwork => m_Mode == Mode.StraightRoad || m_Mode == Mode.CurvedRoad;

        void ReadDeckEnds(EntityManager em)
        {
            uint version = RoadNetworkEditor.GetVersion(em);
            if (m_DeckEndsRead && version == m_DeckEndsVersion) return;
            m_DeckEnds.Clear();
            m_DeckEnds.AddRange(RoadNetworkEditor.LandmarkDeckEnds(em));
            m_DeckEndsVersion = version;
            m_DeckEndsRead = true;
        }

        /// <summary>Whether a road drawn on with the cross-section in hand may end at the deck end: the same network, a path at a path.</summary>
        static bool CarriesOn(in LandmarkDeckEnd end)
        {
            CrossSection section = Section;
            if (section == null || section.Network != end.Network) return false;
            bool path = section.Network == TrackNetwork.Road && !section.Has(LaneType.Driving) && !section.Has(LaneType.Bus);
            return path == end.Path;
        }

        /// <summary>
        /// Puts the cursor's point on the deck end under it, at the deck's height
        /// (<see cref="DeckEnds.Pick"/>); false, and nothing changed, when there is none.
        /// The first click may take any deck end (it brings its cross-section); later
        /// ones only those the road in hand carries on.
        /// </summary>
        bool SnapToDeckEnd(EntityManager em, Vector2 pointer, float3 ground)
        {
            m_HoverDeckEnd = -1;
            if (!DrawsNetwork) return false;
            ReadDeckEnds(em);
            if (m_DeckEnds.Count == 0) return false;
            m_DeckEndCandidates.Clear();
            m_DeckEndIndices.Clear();
            m_DeckEndScreen.Clear();
            Camera camera = Camera.main;
            for (int i = 0; i < m_DeckEnds.Count; i++)
            {
                LandmarkDeckEnd end = m_DeckEnds[i];
                if (!end.Free || (m_PointCount > 0 && !CarriesOn(end))) continue; // a joined end is a junction, snapped as any
                m_DeckEndCandidates.Add(end.ToDeckEnd());
                m_DeckEndIndices.Add(i);
                double screen = double.NaN;
                if (camera != null)
                {
                    Vector3 at = camera.WorldToScreenPoint((Vector3)end.Position);
                    if (at.z > 0f) screen = Vector2.Distance(pointer, new Vector2(at.x, at.y));
                }

                m_DeckEndScreen.Add(screen);
            }

            int pick = DeckEnds.Pick(m_DeckEndCandidates, ground.x, ground.z, DeckEnds.SnapRadius, m_DeckEndScreen);
            if (pick < 0) return false;
            m_HoverDeckEnd = m_DeckEndIndices[pick];
            m_Hover = m_DeckEnds[m_HoverDeckEnd].Position;
            m_HoverSnapped = true;
            return true;
        }

        /// <summary>
        /// The first click, on a deck end (or not): the road leaves along the deck,
        /// with the deck's cross-section when the one in hand is not it, as a viaduct
        /// from a deck in the air and a tunnel from one under the ground.
        /// </summary>
        void StartAtDeckEnd(EntityManager em)
        {
            m_StartAtDeck = false;
            if (m_HoverDeckEnd < 0 || m_HoverDeckEnd >= m_DeckEnds.Count) return;
            LandmarkDeckEnd end = m_DeckEnds[m_HoverDeckEnd];
            m_StartAtDeck = true;
            m_StartHeading = end.Heading;
            m_PrevDir = end.Heading;
            m_HasPrevDir = true;
            m_PrevDirEither = false;

            CrossSection offered = RoadNetworkEditor.DeckApproachSection(em, end);
            if (offered != null && !RoadNetworkEditor.SameApproach(Section, offered))
            {
                Section = end.Network == TrackNetwork.Road && !end.Path ? WithStarterLines(offered) : offered;
            }

            float ground = MapSession.HasMap ? MapSession.GroundHeight(end.Position.x, end.Position.z) : 0f;
            float above = end.Position.y - ground;
            if (above > (float)DeckEnds.JoinHeight && Vertical != RoadVerticalMode.ConstantSlopeElevated)
            {
                SetVertical(RoadVerticalMode.ConstantSlopeElevated);
            }
            else if (above < -(float)DeckEnds.JoinHeight && !Vertical.Tunnels())
            {
                SetVertical(RoadVerticalMode.ConstantSlopeTunnel);
            }
        }

        /// <summary>
        /// A straight line drawn from or to a deck end bent to leave or meet it along
        /// the deck's heading (<see cref="DeckEnds.Handles"/>); other lines as they are.
        /// </summary>
        Bezier3 CarryDeckHeading(Bezier3 line)
        {
            bool from = m_StartAtDeck;
            bool to = m_HoverDeckEnd >= 0 && m_HoverDeckEnd < m_DeckEnds.Count;
            if (!from && !to) return line;
            (double X, double Z)? a = null, d = null;
            if (from) a = (m_StartHeading.x, m_StartHeading.z);
            if (to)
            {
                float3 heading = m_DeckEnds[m_HoverDeckEnd].Heading;
                d = (heading.x, heading.z);
            }

            var handles = DeckEnds.Handles((line.A.x, line.A.z), a, (line.D.x, line.D.z), d);
            return new Bezier3(line.A,
                new float3((float)handles.B.X, math.lerp(line.A.y, line.D.y, 1f / 3f), (float)handles.B.Z),
                new float3((float)handles.C.X, math.lerp(line.A.y, line.D.y, 2f / 3f), (float)handles.C.Z),
                line.D);
        }

        /// <summary>The hint's line while the cursor is on a deck end: whose deck, how high; null otherwise.</summary>
        string DeckEndLine()
        {
            if (!DrawsNetwork || !m_HasHover || m_HoverDeckEnd < 0 || m_HoverDeckEnd >= m_DeckEnds.Count) return null;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return null;
            LandmarkDeckEnd end = m_DeckEnds[m_HoverDeckEnd];
            if (!world.EntityManager.Exists(end.Segment)) return null;
            string name = RoadNetworkEditor.LandmarkNameOf(world.EntityManager, end.Segment);
            float ground = MapSession.HasMap ? MapSession.GroundHeight(end.Position.x, end.Position.z) : 0f;
            string height = DisplayUnits.Length(math.abs(end.Position.y - ground));
            if (m_PointCount > 0 && DeckEnds.Buried(end.Position.y, ground))
            {
                // Drawn to a deck under the ground: it comes out of a tunnel to it (RoadNetworkEditor.MustTunnelToDeck).
                return string.IsNullOrEmpty(name)
                    // TRANSLATORS: A text in the road tool. {0} is the height
                    ? Translations.T("Joins the deck's end, {0} down.", height)
                    // TRANSLATORS: A text in the road tool. {0} is a name; {1} is the height
                    : Translations.T("Joins the end of {0}'s deck, {1} down.", name, height);
            }

            if (m_PointCount > 0)
            {
                // Drawn to a deck in the air: a ramp, on a viaduct where high (RoadNetworkEditor.Plan).
                return string.IsNullOrEmpty(name)
                    // TRANSLATORS: A text in the road tool. {0} is the height
                    ? Translations.T("Joins the deck's end, {0} up.", height)
                    // TRANSLATORS: A text in the road tool. {0} is a name; {1} is the height
                    : Translations.T("Joins the end of {0}'s deck, {1} up.", name, height);
            }

            return string.IsNullOrEmpty(name)
                // TRANSLATORS: A text in the road tool. {0} is the height
                ? Translations.T("Carries the deck on from its end, {0} up, with its lanes or tracks.", height)
                // TRANSLATORS: A text in the road tool. {0} is a name; {1} is the height
                : Translations.T("Carries {0}'s deck on from its end, {1} up, with its lanes or tracks.", name, height);
        }

        /// <summary>A ring on each free deck end while a road, track or path is drawn, at the deck's height, with a stroke the way it runs out.</summary>
        void DrawDeckEnds()
        {
            if (!DrawsNetwork) return;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            ReadDeckEnds(world.EntityManager);
            if (m_DeckEnds.Count == 0) return;
            if (m_DeckEndMesh == null)
            {
                m_DeckEndMesh = new Mesh { name = "Road Tool Deck Ends" };
                m_DeckEndMesh.MarkDynamic();
            }

            m_DeckEndBuilder.Clear();
            for (int i = 0; i < m_DeckEnds.Count; i++)
            {
                LandmarkDeckEnd end = m_DeckEnds[i];
                if (!end.Free) continue;
                bool hovered = i == m_HoverDeckEnd;
                float y = end.Position.y + 0.3f;
                float radius = hovered ? 6f : 4.5f;
                m_DeckEndBuilder.AddRing(end.Position, radius, hovered ? 1.2f : 0.8f, y);
                float3 from = end.Position + end.Heading * radius;
                m_DeckEndBuilder.AddFlatStrip(Bezier3.Line(from, from + end.Heading * 8f), 8f, y, 0.4f);
            }

            m_DeckEndBuilder.ToMesh(m_DeckEndMesh);
            var renderParams = new RenderParams(m_SnapMaterial) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off };
            Graphics.RenderMesh(renderParams, m_DeckEndMesh, RoadMeshBuilder.AsphaltSubMesh, Matrix4x4.identity);
        }
    }
}
