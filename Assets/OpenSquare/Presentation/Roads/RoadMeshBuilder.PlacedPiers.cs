using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The piers of a viaduct placed for the street or track below it (#1765): one column off the deck's middle with a head
    /// under it, or a portal, a beam on two legs. Set before <see cref="AddBridges"/> and cleared after it.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>The road's placed piers, metres along it; the others are drawn as its ordinary ones.</summary>
        public readonly List<PlacedPier> PlacedPiers = new List<PlacedPier>();

        /// <summary>Leaves out the pier at the start or the end of the road, which another piece of the bridge draws.</summary>
        public bool SkipStartPier, SkipEndPier;

        /// <summary>Draws the pier at a place in its own form; false where the ordinary one stands.</summary>
        bool AddPlacedPier(BridgePath path, float along, float depth, float halfWidth, int subMesh)
        {
            if ((SkipStartPier && along < 0.01f) || (SkipEndPier && along > path.Length - 0.01f)) return true;
            int at = PlacedPiers.FindIndex(p => math.abs(p.Along - along) < 0.05f);
            if (at < 0) return false;
            PlacedPier pier = PlacedPiers[at];
            float3 deck = path.PositionAt(along), dir = path.DirectionAt(along), right = Bezier3.RightOf(dir);
            float top = deck.y - depth;
            float3 halfAlong = dir * PlacedPier.HalfAlong;

            void Leg(float across, float to)
            {
                float3 c = deck + right * across;
                float ground = MapSession.GroundHeight(c.x, c.z);
                if (to - ground >= 0.5f) AddBox(subMesh, new float3(c.x, 0f, c.z), halfAlong, right * PlacedPier.HalfAcross, ground - 0.5f, to);
            }

            // The beam reaches both legs and most of the deck.
            float from = math.min(-halfWidth * 0.8f, pier.Left - PlacedPier.HalfAcross), until = math.max(halfWidth * 0.8f, pier.Right + PlacedPier.HalfAcross);
            float3 middle = deck + right * ((from + until) * 0.5f);
            bool portal = pier.Form == PierForm.Portal;
            float beam = portal ? BridgeRules.Current.PortalBeamDepth(pier.Right - pier.Left) : PierRoom.BeamDepth * 0.5f;
            Leg(pier.Left, top - beam);
            if (portal) Leg(pier.Right, top - beam);
            AddBox(subMesh, new float3(middle.x, 0f, middle.z), halfAlong * 1.2f, right * ((until - from) * 0.5f), top - beam, top);
            return true;
        }

        /// <summary>Forgets the placed piers and the piers left out, after a road is drawn.</summary>
        public void ClearPiers()
        {
            PlacedPiers.Clear();
            SkipStartPier = SkipEndPier = false;
        }
    }
}
