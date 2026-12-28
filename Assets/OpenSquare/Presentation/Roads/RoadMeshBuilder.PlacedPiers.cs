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

        /// <summary>
        /// Under a deck beside another structure: where that one's placed piers stand, metres along the road, how far their
        /// beam goes on under this deck and how deep it is (<see cref="BridgeSupports.CarriedBeams"/>).
        /// </summary>
        public readonly List<(PlacedPier beam, float depth)> CarriedBeams = new List<(PlacedPier beam, float depth)>();

        /// <summary>Leaves out the pier at the start or the end of the road, which another piece of the bridge draws.</summary>
        public bool SkipStartPier, SkipEndPier;

        /// <summary>Draws the pier at a place in its own form; false where the ordinary one stands.</summary>
        bool AddPlacedPier(BridgePath path, float along, float depth, float halfWidth, int subMesh)
        {
            if ((SkipStartPier && along < 0.01f) || (SkipEndPier && along > path.Length - 0.01f)) return true;
            int carried = CarriedBeams.FindIndex(b => math.abs(b.beam.Along - along) < 0.05f);
            if (carried >= 0)
            {
                (PlacedPier beam, float deep) = CarriedBeams[carried];
                float3 q = path.PositionAt(along), way = path.DirectionAt(along), out1 = Bezier3.RightOf(way), centre = q + out1 * ((beam.Left + beam.Right) * 0.5f);
                if (beam.Right - beam.Left > 0.05f) AddBox(subMesh, new float3(centre.x, 0f, centre.z), way * (PlacedPier.HalfAlong * 1.2f), out1 * ((beam.Right - beam.Left) * 0.5f), q.y - depth - deep, q.y - depth);
                return true;
            }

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
                to = PierTop(ground, to); // as far as it is built
                if (to - ground >= 0.5f) AddBox(subMesh, new float3(c.x, 0f, c.z), halfAlong, right * PlacedPier.HalfAcross, ground - 0.5f, to);
            }

            // The beam reaches both legs and most of the deck.
            float from = math.min(-halfWidth * PlacedPier.HeadShare, pier.Left - PlacedPier.HalfAcross), until = math.max(halfWidth * PlacedPier.HeadShare, pier.Right + PlacedPier.HalfAcross);
            float3 middle = deck + right * ((from + until) * 0.5f);
            bool portal = pier.Form == PierForm.Portal;
            float hangs = PierRoom.Beam(pier.Form, pier.Left, pier.Right, BridgeRules.Current);
            Leg(pier.Left, top - hangs);
            if (portal) Leg(pier.Right, top - hangs);
            if (PiersWhole) AddBox(subMesh, new float3(middle.x, 0f, middle.z), halfAlong * 1.2f, right * ((until - from) * 0.5f), top - hangs, top);
            return true;
        }

        /// <summary>Forgets the placed piers and the piers left out, after a road is drawn.</summary>
        public void ClearPiers()
        {
            PlacedPiers.Clear();
            CarriedBeams.Clear();
            SkipStartPier = SkipEndPier = false;
        }
    }
}
