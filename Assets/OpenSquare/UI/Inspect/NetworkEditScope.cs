using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>What a change made from a network piece's card takes (issue #435).</summary>
    public enum EditScope
    {
        /// <summary>The piece shown alone.</summary>
        Piece,

        /// <summary>Its whole run: the pieces built alike joined end to end up to a junction (<see cref="NetworkRuns"/>).</summary>
        Run,

        /// <summary>The part of its run the player drags along on the map.</summary>
        Stretch,
    }

    /// <summary>
    /// Which pieces a change made from a network piece's card takes (issue
    /// #435; docs/UI.md, "Inspecting and editing network pieces"): the piece,
    /// its whole run, or a stretch of the run the player drags along on the
    /// map. The card's editing pages (Upgrade, Electrification, Features) show
    /// the choice as a row of three pictures (<see cref="Row"/>) and send one
    /// command for every piece it takes (<see cref="Pieces"/>). While the
    /// stretch is chosen, a press on the run starts it and dragging along the
    /// run sets its other end (<see cref="NetworkPieceView"/> drives it, and
    /// the card leaves those clicks alone: <see cref="TakesClick"/>); every
    /// piece taken is marked in the city. A new piece on the card starts again
    /// at the piece alone. Reads the simulation only.
    /// </summary>
    static class NetworkEditScope
    {
        /// <summary>How far from the run a press still starts the stretch, metres.</summary>
        const float Reach = 12f;

        static Entity s_Piece;
        static uint s_Version = uint.MaxValue;
        static List<Entity> s_Run = new List<Entity>();
        static Entity s_From, s_To;

        /// <summary>What the next change takes.</summary>
        internal static EditScope Scope { get; private set; }

        /// <summary>Whether the player is dragging the stretch along now.</summary>
        internal static bool Dragging { get; private set; }

        /// <summary>Goes up whenever the pieces taken change, so their mark is drawn again.</summary>
        internal static int Revision { get; private set; }

        /// <summary>The piece the choice is for.</summary>
        internal static Entity Piece => s_Piece;

        /// <summary>
        /// Follows the card: a new piece starts at the piece alone, and the run
        /// is read again when its network changes (a stretch keeps its ends
        /// while they are still on the run).
        /// </summary>
        internal static void For(EntityManager em, Entity piece)
        {
            if (piece != s_Piece)
            {
                s_Piece = piece;
                Scope = EditScope.Piece;
                Dragging = false;
                s_From = s_To = piece;
                s_Version = uint.MaxValue;
                Revision++;
            }

            uint version = VersionOf(em, piece);
            if (version == s_Version) return;
            s_Version = version;
            s_Run = em.HasComponent<UtilityLine>(piece) ? UtilityLineChange.RunOf(em, piece) : SegmentRuns.RunOf(em, piece);
            if (!s_Run.Contains(s_From)) s_From = piece;
            if (!s_Run.Contains(s_To)) s_To = piece;
            Revision++;
        }

        /// <summary>Forgets the piece (the card closed or shows something else).</summary>
        internal static void Forget()
        {
            if (s_Piece == Entity.Null) return;
            s_Piece = Entity.Null;
            s_Run = new List<Entity>();
            Scope = EditScope.Piece;
            Dragging = false;
            Revision++;
        }

        // The version of the piece's network: the roads', or the utilities' (read, never made).
        static uint VersionOf(EntityManager em, Entity piece)
        {
            if (!em.HasComponent<UtilityLine>(piece)) return RoadNetworkEditor.GetVersion(em);
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityNetworks>());
            return q.CalculateEntityCount() == 1 ? q.GetSingleton<UtilityNetworks>().Version : 0u;
        }

        /// <summary>Whether the piece's run has more than the piece: only then is there a choice.</summary>
        internal static bool HasRun => s_Run.Count > 1;

        /// <summary>The pieces the next change takes, the shown piece first when it is among them.</summary>
        internal static List<Entity> Pieces()
        {
            var pieces = new List<Entity>();
            switch (Scope)
            {
                case EditScope.Run when HasRun:
                    pieces.AddRange(s_Run);
                    break;
                case EditScope.Stretch when HasRun:
                    pieces.AddRange(NetworkRuns.Between(s_Run, s_Run.IndexOf(s_From), s_Run.IndexOf(s_To)));
                    break;
            }

            if (pieces.Count == 0) pieces.Add(s_Piece);
            int at = pieces.IndexOf(s_Piece);
            if (at > 0)
            {
                pieces.RemoveAt(at);
                pieces.Insert(0, s_Piece);
            }

            return pieces;
        }

        /// <summary>The middles of the pieces the next change takes, where its command aims, the shown piece first.</summary>
        internal static float3[] Middles(EntityManager em)
        {
            List<Entity> pieces = Pieces();
            var middles = new List<float3>(pieces.Count);
            foreach (Entity piece in pieces)
            {
                if (!em.Exists(piece)) continue;
                if (em.HasComponent<RoadSegment>(piece)) middles.Add(em.GetComponentData<RoadSegment>(piece).Curve.Position(0.5f));
                else if (em.HasComponent<UtilityLine>(piece)) middles.Add(UtilityLineChange.Middle(em, piece));
            }

            return middles.ToArray();
        }

        /// <summary>How long the pieces taken are, metres.</summary>
        internal static float Metres(EntityManager em)
        {
            float metres = 0f;
            foreach (Entity piece in Pieces())
            {
                if (!em.Exists(piece)) continue;
                if (em.HasComponent<RoadSegment>(piece)) metres += em.GetComponentData<RoadSegment>(piece).Length;
                else if (em.HasComponent<UtilityLine>(piece)) metres += em.GetComponentData<UtilityLine>(piece).Length;
            }

            return metres;
        }

        /// <summary>What choosing the whole run takes, for its picture's mouse-over.</summary>
        internal static string RunTooltip(EntityManager em)
        {
            float run = 0f;
            foreach (Entity piece in s_Run) run += LengthOf(em, piece);
            // TRANSLATORS: A text in the network edit scope. {0} is the count; {1} is a length
            return Translations.T("The whole run: {0} pieces, {1}", s_Run.Count, DisplayUnits.Length(run));
        }

        /// <summary>What choosing a stretch takes, for its picture's mouse-over.</summary>
        internal static string StretchTooltip(EntityManager em) => Scope == EditScope.Stretch
            // TRANSLATORS: A text in the network edit scope. {0} is a length
            ? Translations.T("A stretch: drag along it on the map. Now {0}", DisplayUnits.Length(Metres(em)))
            : Translations.T("A stretch: drag along it on the map");

        internal static void Choose(EditScope scope)
        {
            Scope = scope;
            Dragging = false;
            if (scope == EditScope.Stretch) s_From = s_To = s_Piece;
            Revision++;
        }

        static float LengthOf(EntityManager em, Entity piece) =>
            !em.Exists(piece) ? 0f
            : em.HasComponent<RoadSegment>(piece) ? em.GetComponentData<RoadSegment>(piece).Length
            : em.HasComponent<UtilityLine>(piece) ? em.GetComponentData<UtilityLine>(piece).Length
            : 0f;

        /// <summary>Whether a click on the ground at <paramref name="ground"/> is the stretch's to take, not the card's: the stretch is chosen and the click is on the run.</summary>
        internal static bool TakesClick(EntityManager em, float3 ground) =>
            Scope == EditScope.Stretch && s_Piece != Entity.Null && Nearest(em, ground) >= 0;

        /// <summary>
        /// Drives the stretch with the pointer, each frame while it is chosen:
        /// a press on the run starts it there, dragging moves its other end
        /// along the run, letting go keeps it.
        /// </summary>
        internal static void Drag(EntityManager em)
        {
            Mouse mouse = Mouse.current;
            if (Scope != EditScope.Stretch || s_Piece == Entity.Null || mouse == null)
            {
                Dragging = false;
                return;
            }

            if (Dragging && !mouse.leftButton.isPressed)
            {
                Dragging = false;
                return;
            }

            bool press = mouse.leftButton.wasPressedThisFrame;
            if (!press && !Dragging) return;
            Vector2 screen = mouse.position.ReadValue();
            if (press && !InspectPanel.ClickIsFree(screen)) return;
            Camera camera = Camera.main;
            if (camera == null) return;
            InspectPanel.GroundDistance(camera.ScreenPointToRay(screen), camera.farClipPlane, out float3 ground);
            int index = Nearest(em, ground);
            if (index < 0) return;
            Entity under = s_Run[index];
            if (press)
            {
                Dragging = true;
                s_From = s_To = under;
                Revision++;
            }
            else if (under != s_To)
            {
                s_To = under;
                Revision++;
            }
        }

        /// <summary>The index in the run of the piece nearest a point on the ground, within <see cref="Reach"/>; -1 when none is.</summary>
        static int Nearest(EntityManager em, float3 ground)
        {
            int best = -1;
            float bestDistance = Reach;
            for (int i = 0; i < s_Run.Count; i++)
            {
                float d = DistanceTo(em, s_Run[i], ground);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = i;
                }
            }

            return best;
        }

        static float DistanceTo(EntityManager em, Entity piece, float3 p)
        {
            if (!em.Exists(piece)) return float.MaxValue;
            if (em.HasComponent<UtilityLine>(piece))
            {
                return UtilityLineChange.Ends(em, piece, out float3 a, out float3 b) ? UtilityEditor.DistanceToSegmentXZ(p, a, b, out _) : float.MaxValue;
            }

            if (!em.HasComponent<RoadSegment>(piece)) return float.MaxValue;
            Bezier3 curve = em.GetComponentData<RoadSegment>(piece).Curve;
            float best = float.MaxValue;
            float3 previous = curve.Position(0f);
            for (int k = 1; k <= 8; k++)
            {
                float3 next = curve.Position(k / 8f);
                best = math.min(best, UtilityEditor.DistanceToSegmentXZ(p, previous, next, out _));
                previous = next;
            }

            return best;
        }

        // Enter Play Mode runs without a domain reload, so static state must be reset by hand.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Piece = s_From = s_To = Entity.Null;
            s_Version = uint.MaxValue;
            s_Run = new List<Entity>();
            Scope = EditScope.Piece;
            Dragging = false;
            Revision = 0;
        }
    }

    /// <summary>
    /// The row of the three choices (<see cref="NetworkEditScope"/>), made
    /// once and updated in place, so a click on it is never lost to the
    /// card's refresh: pictures with what each takes on mouse-over, hidden
    /// while the piece's run is the piece alone.
    /// </summary>
    sealed class ScopeRow
    {
        internal readonly VisualElement Root = Ui.Box("os-row", "os-inspect-row", "os-edit-scope");
        readonly Button m_Piece, m_Run, m_Stretch;

        internal ScopeRow()
        {
            m_Piece = Choice(EditScope.Piece, IconKind.Focus);
            m_Run = Choice(EditScope.Run, IconKind.Link);
            m_Stretch = Choice(EditScope.Stretch, IconKind.Measure);
        }

        Button Choice(EditScope scope, IconKind icon)
        {
            var button = new Button(() => NetworkEditScope.Choose(scope));
            button.AddToClassList("os-icon-button");
            button.Add(new Icon(icon));
            Root.Add(button);
            return button;
        }

        /// <summary>Shows the choice as it is now.</summary>
        internal void Refresh(EntityManager em)
        {
            bool shown = NetworkEditScope.HasRun;
            Root.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (!shown) return;
            m_Piece.tooltip = Translations.T("This piece only");
            m_Run.tooltip = NetworkEditScope.RunTooltip(em);
            m_Stretch.tooltip = NetworkEditScope.StretchTooltip(em);
            m_Piece.SetSelected(NetworkEditScope.Scope == EditScope.Piece);
            m_Run.SetSelected(NetworkEditScope.Scope == EditScope.Run);
            m_Stretch.SetSelected(NetworkEditScope.Scope == EditScope.Stretch);
        }
    }
}
