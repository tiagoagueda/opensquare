using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// Editing what is built from the road tool (#412; docs/UI.md, "Inspecting and editing
    /// network pieces"): with a drawing tool, a double-click on a road opens its card's Lanes
    /// page and one on a junction opens it, where a single click still starts a road; with the
    /// upgrade tool, dragging rebuilds a stretch, each road the cursor passes over once, and
    /// Shift+click rebuilds the whole street.
    /// </summary>
    public sealed partial class RoadTool
    {
        /// <summary>The longest gap between the two clicks of a double-click, seconds, and how far apart on screen they may be, pixels.</summary>
        const float DoubleClickSeconds = 0.4f, DoubleClickPixels = 6f;

        /// <summary>
        /// Raised when a double-click with a drawing tool asks to edit a built road (#412): the HUD
        /// opens its card on the Lanes page. A junction opens through <see cref="EditJunction"/>.
        /// </summary>
        public static event System.Action<Entity> RoadEditRequested;

        /// <summary>The roads rebuilt since the button went down, so a drag rebuilds each once.</summary>
        readonly HashSet<Entity> m_UpgradedInDrag = new HashSet<Entity>();

        /// <summary>When and where on screen the road being drawn was started, and whether by a click of its own (not by the road before it ending there).</summary>
        float m_StartTime;
        Vector2 m_StartScreen;
        bool m_StartFresh;

        /// <summary>A ring over the road being drawn at each place it would be cut, where the areas it runs in keep to other sides (#1729).</summary>
        void AddChangeovers()
        {
            List<SideRuns.Run> runs = RoadNetworkEditor.SidesAlong(m_PreviewCurve, Section);
            for (int i = 1; runs != null && i < runs.Count; i++)
            {
                float3 at = m_PreviewCurve.Position(runs[i].From);
                if (m_Plan != null)
                {
                    // On its planned heights, as the road is shown.
                    float nearest = float.MaxValue;
                    foreach (float3 p in m_Plan.Profile)
                    {
                        float apart = math.distancesq(p.xz, at.xz);
                        if (apart >= nearest) continue;
                        nearest = apart;
                        at.y = p.y;
                    }
                }

                m_Builder.AddRing(at, Section.HalfWidth + 2f, 1f, PreviewY + 0.02f);
            }
        }

        void NoteStart(Vector2 pointer, bool fresh)
        {
            m_StartFresh = fresh;
            m_StartTime = Time.unscaledTime;
            m_StartScreen = pointer;
        }

        /// <summary>
        /// A second click at once on the spot a road was just started from: the start goes, and
        /// the junction or the road built there opens for editing. False when the click is not
        /// that, or nothing is built there (it is then an ordinary click).
        /// </summary>
        bool OpenBuilt(EntityManager em, Vector2 pointer)
        {
            if (m_PointCount != 1 || !m_StartFresh || Time.unscaledTime - m_StartTime > DoubleClickSeconds ||
                (pointer - m_StartScreen).sqrMagnitude > DoubleClickPixels * DoubleClickPixels)
            {
                return false;
            }

            Entity node = NodeAt(em, m_Start, ends: false);
            Entity segment = node == Entity.Null ? RoadNetworkEditor.FindSegment(em, m_Start, RoadSpec.HalfWidth, out _) : Entity.Null;
            if (node == Entity.Null && (segment == Entity.Null || RoadEditRequested == null))
            {
                return false;
            }

            m_PointCount = 0;
            m_StartFresh = false;
            if (node != Entity.Null)
            {
                EditJunction(em.GetComponentData<RoadNode>(node).Position, node);
            }
            else
            {
                RoadEditRequested.Invoke(segment);
            }

            return true;
        }

        /// <summary>Rebuilds the road under the cursor with <see cref="Section"/>, unless this drag did already or it has those lanes.</summary>
        void UpgradeAt(EntityManager em, float3 ground, Entity segment)
        {
            CrossSection old = SegmentCrossSection.Read(em, segment);
            CrossSection next = KeepingPaint(old, RoadNetworkEditor.ForSegment(em, segment, Section));   // #1729: as its traffic keeps to its side
            if (!m_UpgradedInDrag.Add(segment) || LaneDraft.Same(old, next))
            {
                return;
            }

            // A state road is rebuilt by the state: asked for (issue #829, RoadTool.StateAsks.cs). A town's road
            // whose state lines would change is rebuilt keeping them, and the whole change is offered to the state.
            bool asks = RebuildAsksTheState(old, next);
            if (asks || RebuildChangesStateLines(old, next)) OfferRebuild(em, ground, segment, old, next);
            if (!asks) CommandQueue.Enqueue(new SetCrossSectionCommand(ground, next) { AsState = ActsAsState, CloseRoad = CloseRoadForWorks });
        }

        /// <summary>Rebuilds every piece of the street of <paramref name="segment"/> built as it is (<see cref="StreetPieces"/>) with <see cref="Section"/>.</summary>
        void UpgradeStreet(EntityManager em, Entity segment)
        {
            var pieces = new List<SetCrossSectionCommand>(); // one work (#1823)
            foreach (Entity piece in StreetPieces(em, segment))
            {
                CrossSection old = SegmentCrossSection.Read(em, piece);
                CrossSection next = KeepingPaint(old, RoadNetworkEditor.ForSegment(em, piece, Section));
                if (LaneDraft.Same(old, next)) continue;
                float3 middle = em.GetComponentData<RoadSegment>(piece).Curve.Position(0.5f);
                var rebuild = new SetCrossSectionCommand(middle, next) { AsState = ActsAsState, CloseRoad = CloseRoadForWorks };
                if (RebuildAsksTheState(old, next)) CommandQueue.Enqueue(rebuild); // the state's piece does not keep the city's from being rebuilt
                else pieces.Add(rebuild);
            }

            foreach (RebuildStreetCommand street in RebuildStreetCommand.Of(pieces)) CommandQueue.Enqueue(street);
        }

        /// <summary>The road chosen, with the lamps and the paint of the road it replaces kept where they still fit (#435, #1406).</summary>
        static CrossSection KeepingPaint(CrossSection old, CrossSection chosen) => RoadPaintEdits.Keeping(old, KeepingLamps(old, chosen));

        /// <summary>The road chosen, with the lamps as the road it replaces had them: an upgrade does not light a street whose lamps were turned off (#435).</summary>
        static CrossSection KeepingLamps(CrossSection old, CrossSection chosen) =>
            chosen == null || old == null || !old.Unlit || chosen.Unlit ? chosen : chosen.WithStreetLights(false);

        /// <summary>
        /// The pieces of road a change to the whole street of <paramref name="segment"/> takes
        /// (#412): those of its street (the same name) built with the same lanes as it is, itself
        /// first; only itself when it has no street.
        /// </summary>
        public static List<Entity> StreetPieces(EntityManager em, Entity segment)
        {
            var pieces = new List<Entity> { segment };
            uint street = StreetEditor.StreetOf(em, segment);
            if (street == 0) return pieces;
            CrossSection built = RoadNetworkEditor.InHand(em, segment);   // #1729: alike whichever side each keeps to
            foreach (Entity piece in StreetEditor.SegmentsOf(em, street))
            {
                if (piece == segment || !em.Exists(piece) || !em.HasComponent<RoadSegment>(piece)) continue;
                if (LaneDraft.Same(RoadNetworkEditor.InHand(em, piece), built)) pieces.Add(piece);
            }

            return pieces;
        }
    }
}
