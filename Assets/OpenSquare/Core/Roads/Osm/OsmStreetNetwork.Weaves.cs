using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Roads.Osm
{
    /// <summary>
    /// A point where one slip road joins a motorway or trunk carriageway and the next leaves it (#1238): between the loops of a
    /// cloverleaf OSM often maps both on one node. Four roads at a node are an ordinary junction to the game, drawn as a slab
    /// with the carriageway pushed metres off its line by the slip road; a join and an exit one after the other are two forks,
    /// and the carriageway runs through both. So the exit is moved <see cref="WeaveApart"/> metres on along the carriageway.
    /// </summary>
    public sealed partial class OsmStreetNetwork
    {
        /// <summary>Metres from where the one slip road joins to where the other leaves.</summary>
        public const float WeaveApart = 20f;

        /// <summary>Cosine of the most the carriageway may turn at the node, or the slip roads from it (40°).</summary>
        const float WeaveCosine = 0.766f;

        /// <summary>Nodes where a slip road joined and another left, taken apart (#1238).</summary>
        public int WeavesSplit;

        void SplitWeaves(List<Edge> edges, Dictionary<long, Vector2> at, ref long nextSynthetic)
        {
            var ends = new SortedDictionary<long, List<(Edge Edge, bool Start)>>();
            foreach (Edge edge in edges)
            {
                for (int side = 0; side < 2; side++)
                {
                    long n = edge.Nodes[side == 0 ? 0 : edge.Nodes.Count - 1];
                    if (!ends.TryGetValue(n, out List<(Edge, bool)> list)) ends[n] = list = new List<(Edge, bool)>();
                    list.Add((edge, side == 0));
                }
            }

            foreach (KeyValuePair<long, List<(Edge Edge, bool Start)>> node in ends)
            {
                if (node.Value.Count != 4) continue;
                (Edge Edge, bool Start) mainIn = default, mainOut = default, linkIn = default, linkOut = default;
                bool fits = true;
                foreach ((Edge Edge, bool Start) end in node.Value)
                {
                    OsmStreetProfile p = end.Edge.ProfileOrWay;
                    bool onward = p.Rail == null && p.Count(Lanes.LaneType.Driving, Lanes.LaneDirection.Forward) > 0;
                    fits &= p.Rail == null && KeptAsCarriageways(p.Class) && onward != p.Count(Lanes.LaneType.Driving, Lanes.LaneDirection.Backward) > 0;
                    bool leaves = end.Start == onward;
                    if (IsLink(p) && leaves) linkOut = end;
                    else if (IsLink(p)) linkIn = end;
                    else if (leaves) mainOut = end;
                    else mainIn = end;
                }

                if (!fits || mainIn.Edge == null || mainOut.Edge == null || linkIn.Edge == null || linkOut.Edge == null || mainIn.Edge == mainOut.Edge || linkIn.Edge == linkOut.Edge) continue;
                Vector2 travel = Away(mainOut, at);
                if (Vector2.Dot(Away(mainIn, at), travel) > -WeaveCosine || Vector2.Dot(Away(linkIn, at), travel) > -WeaveCosine ||
                    Vector2.Dot(Away(linkOut, at), travel) < WeaveCosine) continue;
                if (RunOf(mainOut.Edge, at) < WeaveApart + 2f * MinPiece || RunOf(linkOut.Edge, at) < 3f * WeaveApart) continue;

                // The carriageway up to the exit is a piece of its own.
                long exit = nextSynthetic--;
                var piece = new Edge { Way = mainOut.Edge.Way, Profile = mainOut.Edge.Profile };
                List<long> rest = FromNode(mainOut);
                piece.Nodes.Add(rest[0]);
                for (float run = 0f; ;)
                {
                    Vector2 a = at[rest[0]], b = at[rest[1]];
                    float step = Vector2.Distance(a, b);
                    if (run + step < WeaveApart)
                    {
                        run += step;
                        rest.RemoveAt(0);
                        piece.Nodes.Add(rest[0]);
                        continue;
                    }

                    at[exit] = Vector2.Lerp(a, b, (WeaveApart - run) / step);
                    if (piece.Nodes.Count > 1 && WeaveApart - run < 1f) piece.Nodes.RemoveAt(piece.Nodes.Count - 1);
                    rest[0] = exit;
                    if (rest.Count > 2 && run + step - WeaveApart < 1f) rest.RemoveAt(1);
                    break;
                }

                piece.Nodes.Add(exit);
                if (mainOut.Start)
                {
                    piece.StartControl = mainOut.Edge.StartControl;
                    mainOut.Edge.StartControl = default;
                }
                else
                {
                    piece.EndControl = mainOut.Edge.EndControl;
                    mainOut.Edge.EndControl = default;
                    piece.Nodes.Reverse();
                }

                SetFromNode(mainOut, rest);

                // The slip road leaves from there, and is back on its own line within as much again.
                List<long> link = FromNode(linkOut);
                while (link.Count > 2 && Vector2.Distance(at[node.Key], at[link[1]]) < 2f * WeaveApart) link.RemoveAt(1);

                link[0] = exit;
                SetFromNode(linkOut, link);
                edges.Insert(edges.IndexOf(mainOut.Edge) + (mainOut.Start ? 0 : 1), piece);
                WeavesSplit++;
            }
        }

        /// <summary>An edge's nodes from one of its ends on.</summary>
        static List<long> FromNode((Edge Edge, bool Start) end)
        {
            var nodes = new List<long>(end.Edge.Nodes);
            if (!end.Start) nodes.Reverse();
            return nodes;
        }

        static void SetFromNode((Edge Edge, bool Start) end, List<long> nodes)
        {
            if (!end.Start) nodes.Reverse();
            end.Edge.Nodes.Clear();
            end.Edge.Nodes.AddRange(nodes);
        }

        static Vector2 Away((Edge Edge, bool Start) end, Dictionary<long, Vector2> at)
        {
            List<long> n = end.Edge.Nodes;
            return end.Start ? UnitOf(at[n[1]] - at[n[0]]) : UnitOf(at[n[n.Count - 2]] - at[n[n.Count - 1]]);
        }

        static float RunOf(Edge edge, Dictionary<long, Vector2> at)
        {
            float run = 0f;
            for (int i = 1; i < edge.Nodes.Count; i++) run += Vector2.Distance(at[edge.Nodes[i - 1]], at[edge.Nodes[i]]);
            return run;
        }
    }
}
