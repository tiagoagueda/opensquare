using System.Collections.Generic;
using OpenSquare.Core.Roads.Osm;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Streets under a bridge that come after it (issue #1246): the network keeps on each piece on piers
    /// the streets of the import that pass under it later (<see cref="OsmStreetPiece.Under"/>), whichever
    /// batch they come in, and the road editor keeps the bridge's piers off them
    /// (<c>RoadNetworkEditor.WithRoadsToCome</c>). Part of <see cref="ImportStreetsCommand"/>.
    /// </summary>
    public sealed partial class ImportStreetsCommand
    {
        /// <summary>The streets still to come under a piece, as the road editor takes them; null for none.</summary>
        static List<(float2 a, float2 d, float halfWidth)> RoadsToCome(OsmStreetPiece piece)
        {
            if (piece?.Under == null || piece.Under.Length == 0) return null;
            var roads = new List<(float2 a, float2 d, float halfWidth)>(piece.Under.Length);
            foreach (OsmStreetUnder u in piece.Under)
            {
                roads.Add((new float2(u.A.X, u.A.Y), new float2(u.D.X, u.D.Y), u.HalfWidth));
            }

            return roads;
        }
    }
}
