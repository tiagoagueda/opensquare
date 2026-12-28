using System.Collections.Generic;
using OpenSquare.Core.Roads.Bridges;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// The spans of the player's movable bridges that are not shut now (opening, open or closing), for the views that
    /// draw things on them (#1765): the road leaves its deck out there (<see cref="RoadMeshBuilder.DeckGaps"/>), and
    /// overhead wires with their masts, conductor rails and noise walls are cut (<see cref="Covers"/>). Also the leaves
    /// themselves, which the roads' presenter builds from the road's own cross-section and
    /// <see cref="MovableBridgePresenter"/> moves. Read from the simulation, never by it.
    /// </summary>
    public static class MovableOpenings
    {
        /// <summary>One moving piece of a span: its mesh where it lies shut, in world metres, and what it turns on.</summary>
        public sealed class Leaf
        {
            public Mesh Mesh;

            /// <summary>Which submeshes hold anything.</summary>
            public readonly List<int> SubMeshes = new List<int>();

            /// <summary>The point it turns on: a bascule's hinge at its end of the span, a swing span's middle.</summary>
            public float3 Hinge;

            /// <summary>For a bascule: which end of the span its hinge is at, -1 the start, 1 the end; else 0.</summary>
            public int End;

            /// <summary>For a design that opens in a way of its own (<see cref="MovableMotion"/>): which of its pieces this is, or -1; and with it the span and its frame in the world (X to the right, Y up, Z along).</summary>
            public int Piece = -1;
            public MovableFrame Span;
            public Matrix4x4 Frame;

            /// <summary>The hull under this piece where it floats on the sea, drawn at mean water and moved with the tide; null for none. With what of its submeshes holds anything.</summary>
            public Mesh Hull;
            public readonly List<int> HullSubMeshes = new List<int>();

            /// <summary>Whether its span floats on the sea: shut, it lies at the road's height; open, all of it goes up and down with the tide.</summary>
            public bool OnTide;
        }

        static readonly List<MovableBridgeSite> s_Sites = new List<MovableBridgeSite>();
        static readonly HashSet<string> s_Keys = new HashSet<string>();
        static readonly Dictionary<string, List<Leaf>> s_Leaves = new Dictionary<string, List<Leaf>>();
        static readonly List<string> s_Shut = new List<string>();

        /// <summary>What the leaves and the bridges under lines are drawn with: the roads' own materials, by submesh, from when the roads' presenter wakes.</summary>
        public static Material[] Materials;

        /// <summary>Changes when a span leaves its place or is shut again: views that cut things there draw them again.</summary>
        public static int Stamp { get; private set; } = 17;

        public static bool Any => s_Sites.Count > 0;

        /// <summary>Reads which spans built with the road are not shut; true when that changed.</summary>
        public static bool Read(IEnumerable<MovableBridge> bridges)
        {
            int stamp = 17;
            s_Sites.Clear();
            s_Keys.Clear();
            foreach (MovableBridge b in bridges)
            {
                if (b.Site.Key == null || !b.Site.Key.StartsWith("road:", System.StringComparison.Ordinal)) continue;
                if (b.Phase != MovablePhase.Opening && b.Phase != MovablePhase.Open && b.Phase != MovablePhase.Closing) continue;
                s_Sites.Add(b.Site);
                s_Keys.Add(b.Site.Key);
                stamp = unchecked(stamp * 31 + b.Site.Key.GetHashCode());
            }

            if (stamp == Stamp) return false;
            Stamp = stamp;
            s_Shut.Clear();
            foreach (string key in s_Leaves.Keys)
            {
                if (!s_Keys.Contains(key)) s_Shut.Add(key);
            }

            foreach (string key in s_Shut) SetLeaves(key, null);
            return true;
        }

        /// <summary>Whether the span with this site key is not shut.</summary>
        public static bool IsOpen(string key) => s_Keys.Contains(key);

        /// <summary>Whether a point lies on or over a span that is not shut: what stands or hangs there is not drawn.</summary>
        public static bool Covers(float3 p)
        {
            foreach (MovableBridgeSite s in s_Sites)
            {
                if (p.y > s.Y - 3f && p.y < s.Y + 20f && s.Covers(p.x, p.z, 1f)) return true;
            }

            return false;
        }

        /// <summary>The moving pieces of a span, null when none are built.</summary>
        public static List<Leaf> LeavesOf(string key) => s_Leaves.TryGetValue(key, out List<Leaf> leaves) ? leaves : null;

        /// <summary>Takes a span's moving pieces in place of those it had (null: none any more), whose meshes are destroyed.</summary>
        public static void SetLeaves(string key, List<Leaf> leaves)
        {
            if (s_Leaves.TryGetValue(key, out List<Leaf> old))
            {
                foreach (Leaf leaf in old)
                {
                    Object.Destroy(leaf.Mesh);
                    if (leaf.Hull != null) Object.Destroy(leaf.Hull);
                }

                s_Leaves.Remove(key);
            }

            if (leaves != null) s_Leaves.Add(key, leaves);
        }

        /// <summary>Forgets every span, as when another city is opened.</summary>
        public static void Clear()
        {
            s_Shut.Clear();
            s_Shut.AddRange(s_Leaves.Keys);
            foreach (string key in s_Shut) SetLeaves(key, null);
            s_Sites.Clear();
            s_Keys.Clear();
            Stamp = 17;
        }
    }
}
