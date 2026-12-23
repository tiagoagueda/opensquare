using System;
using System.Collections.Generic;
using System.Numerics;
using OpenSquare.Core.Roads.Osm;

namespace OpenSquare.Core.Roads.Audit
{
    /// <summary>
    /// Finds junctions OpenStreetMap does not have (issues #1205, #1206): a node of the game where two streets cross that OSM has
    /// on two levels (<see cref="OsmStreetPass"/>), with arms along both. The route checks cannot see one: it joins too
    /// much, so every route is still found. An arm OSM joins the upper street to at the node (<see cref="OsmStreetJoin"/>,
    /// #1238) is that street's own, however it runs. Free of Unity.
    /// </summary>
    public sealed class FalseJoins
    {
        const float Cell = ImportPasses.Most;

        readonly Dictionary<(int, int), List<(OsmStreetPass Pass, long Upper, OsmStreetJoin[] Joins)>> m_Cells =
            new Dictionary<(int, int), List<(OsmStreetPass, long, OsmStreetJoin[])>>();

        /// <summary>Crossings on two levels known.</summary>
        public int Count { get; private set; }

        /// <summary>Adds the crossings of a piece of the import, those it passes over: the street it passes over has the same ones.</summary>
        public void Add(OsmStreetPiece piece)
        {
            if (piece?.Passes == null) return;
            OsmStreetJoin[] joins = null;
            foreach (OsmStreetPass pass in piece.Passes)
            {
                if (!pass.Over) continue;
                joins ??= OwnAndJoined(piece);
                (int, int) key = ((int)Math.Floor(pass.At.X / Cell), (int)Math.Floor(pass.At.Y / Cell));
                if (!m_Cells.TryGetValue(key, out List<(OsmStreetPass, long, OsmStreetJoin[])> list)) m_Cells[key] = list = new List<(OsmStreetPass, long, OsmStreetJoin[])>(1);
                list.Add((pass, piece.WayId, joins));
                Count++;
            }
        }

        /// <summary>The roads OSM joins a piece to at its ends, and the piece itself as it leaves them: at a node there, the arms that are the upper street's.</summary>
        static OsmStreetJoin[] OwnAndJoined(OsmStreetPiece piece)
        {
            var joins = new List<OsmStreetJoin>();
            if (piece.Joins != null) joins.AddRange(piece.Joins);
            Own(piece.A, piece.B - piece.A, piece.D - piece.A);
            Own(piece.D, piece.C - piece.D, piece.A - piece.D);
            return joins.ToArray();

            void Own(Vector2 at, Vector2 way, Vector2 chord)
            {
                if (way.LengthSquared() < 1e-6f) way = chord;
                if (way.LengthSquared() >= 1e-6f) joins.Add(new OsmStreetJoin { At = at, Direction = Vector2.Normalize(way) });
            }
        }

        /// <summary>
        /// Whether a node at (x, z), whose arms leave it in the directions (<paramref name="dx"/>, <paramref name="dz"/>), joins two streets OSM
        /// has cross there on two levels; <paramref name="upper"/>: the OSM way on top.
        /// </summary>
        public bool At(float x, float z, IReadOnlyList<float> dx, IReadOnlyList<float> dz, out long upper)
        {
            upper = 0;
            if (dx.Count < 3 || Count == 0) return false;
            var p = new Vector2(x, z);
            int cx = (int)Math.Floor(x / Cell), cz = (int)Math.Floor(z / Cell);
            for (int i = -1; i <= 1; i++)
            for (int j = -1; j <= 1; j++)
            {
                if (!m_Cells.TryGetValue((cx + i, cz + j), out List<(OsmStreetPass Pass, long Upper, OsmStreetJoin[] Joins)> list)) continue;
                foreach ((OsmStreetPass pass, long way, OsmStreetJoin[] joins) in list)
                {
                    var one = new[] { pass };
                    bool along = false, across = false;
                    for (int k = 0; k < dx.Count; k++)
                    {
                        // An arm of the other street, or of the upper one; only at the crossing itself. One OSM joins the
                        // upper street to at this node is not the other street's, though it runs as that does (#1238).
                        if (ImportPasses.PassedAtNode(one, joins, p, new Vector2(dx[k], dz[k]))) across = true;
                        else along = true;
                    }

                    if (!along || !across) continue;
                    upper = way;
                    return true;
                }
            }

            return false;
        }
    }
}
