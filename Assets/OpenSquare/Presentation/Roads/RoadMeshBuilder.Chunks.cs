using System;
using System.Collections.Generic;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// A road's mesh kept as plain arrays (issue #1124), to be put together with its chunk's other roads into
    /// one mesh (<see cref="RoadMeshPresenter"/>) instead of drawn by a renderer of its own.
    /// </summary>
    public sealed class RoadMeshPiece
    {
        public Vector3[] Vertices = Array.Empty<Vector3>();
        public Vector3[] Normals = Array.Empty<Vector3>();
        public Vector2[] Uvs = Array.Empty<Vector2>();

        /// <summary>The builder's submeshes it uses (each one's material), in order; <see cref="Triangles"/> holds each one's.</summary>
        public int[] SubMeshes = Array.Empty<int>();

        /// <summary>Three indices into <see cref="Vertices"/> a triangle, one array for each of <see cref="SubMeshes"/>.</summary>
        public int[][] Triangles = Array.Empty<int[]>();

        /// <summary>What it covers, in the map's space; empty for a piece with nothing drawn.</summary>
        public Bounds Bounds;

        /// <summary>True when it draws nothing (a landmark's own deck).</summary>
        public bool Empty => Vertices.Length == 0;

        /// <summary>
        /// Runs of triangles drawn at one level of detail only (#1178): each the index into
        /// <see cref="SubMeshes"/>, the first and one past the last index into that one's
        /// <see cref="Triangles"/>, and whether the run is drawn only far off (else only near).
        /// Empty for a piece drawn the same at every distance.
        /// </summary>
        public (int SubMesh, int Start, int End, bool Far)[] LodRuns = Array.Empty<(int, int, int, bool)>();

        /// <summary>Whether a triangle index of a submesh (an index into <see cref="SubMeshes"/>) is drawn at the level asked (near or far).</summary>
        public bool DrawnAt(int subMesh, int index, bool far)
        {
            foreach ((int s, int start, int end, bool runFar) in LodRuns)
            {
                if (s == subMesh && index >= start && index < end) return runFar == far;
            }

            return true;
        }
    }

    public sealed partial class RoadMeshBuilder
    {
        /// <summary>
        /// Copies what was built into <paramref name="piece"/>: the vertices and only the submeshes that hold
        /// triangles (as <see cref="ToCompactMesh"/>), and its bounds.
        /// </summary>
        public void ToPiece(RoadMeshPiece piece)
        {
            int used = 0;
            for (int i = 0; i < m_Triangles.Length; i++)
            {
                if (m_Triangles[i].Count > 0) used++;
            }

            if (used == 0 || m_Vertices.Count == 0)
            {
                piece.Vertices = Array.Empty<Vector3>();
                piece.Normals = Array.Empty<Vector3>();
                piece.Uvs = Array.Empty<Vector2>();
                piece.SubMeshes = Array.Empty<int>();
                piece.Triangles = Array.Empty<int[]>();
                piece.LodRuns = Array.Empty<(int, int, int, bool)>();
                piece.Bounds = default;
                return;
            }

            piece.Vertices = m_Vertices.ToArray();
            piece.Normals = m_Normals.Count == m_Vertices.Count ? m_Normals.ToArray() : new Vector3[m_Vertices.Count];
            piece.Uvs = m_Uvs.Count == m_Vertices.Count ? m_Uvs.ToArray() : new Vector2[m_Vertices.Count];
            piece.SubMeshes = new int[used];
            piece.Triangles = new int[used][];
            int k = 0;
            for (int i = 0; i < m_Triangles.Length; i++)
            {
                if (m_Triangles[i].Count == 0) continue;
                piece.SubMeshes[k] = i;
                piece.Triangles[k] = m_Triangles[i].ToArray();
                k++;
            }

            piece.LodRuns = LodRunsOf(piece.SubMeshes);

            Vector3 min = m_Vertices[0], max = m_Vertices[0];
            for (int i = 1; i < m_Vertices.Count; i++)
            {
                min = Vector3.Min(min, m_Vertices[i]);
                max = Vector3.Max(max, m_Vertices[i]);
            }

            var bounds = new Bounds();
            bounds.SetMinMax(min, max);
            piece.Bounds = bounds;
        }

        // ------------------------------------------------------------ levels of detail (#1178)

        /// <summary>The runs of triangles built for one level of detail only: submesh, first and end index, and whether far.</summary>
        readonly List<(int SubMesh, int Start, int End, bool Far)> m_LodRuns = new List<(int, int, int, bool)>();

        int[] m_LodStart;
        bool m_LodFar, m_InLod;

        /// <summary>Whether anything was built for one level of detail only.</summary>
        public bool HasLevelsOfDetail => m_LodRuns.Count > 0;

        /// <summary>
        /// From here until <see cref="EndLevelOfDetail"/>, what is built is drawn only near
        /// (fine detail: <paramref name="far"/> false) or only far off (a plain stand-in).
        /// Not nested.
        /// </summary>
        void BeginLevelOfDetail(bool far)
        {
            m_LodStart ??= new int[m_Triangles.Length];
            for (int i = 0; i < m_Triangles.Length; i++) m_LodStart[i] = m_Triangles[i].Count;
            m_LodFar = far;
            m_InLod = true;
        }

        void EndLevelOfDetail()
        {
            if (!m_InLod) return;
            m_InLod = false;
            for (int i = 0; i < m_Triangles.Length; i++)
            {
                if (m_Triangles[i].Count > m_LodStart[i]) m_LodRuns.Add((i, m_LodStart[i], m_Triangles[i].Count, m_LodFar));
            }
        }

        /// <summary>Whether triangle index <paramref name="index"/> of submesh <paramref name="subMesh"/> is drawn at the level asked.</summary>
        bool BuiltDrawnAt(int subMesh, int index, bool far)
        {
            foreach ((int s, int start, int end, bool runFar) in m_LodRuns)
            {
                if (s == subMesh && index >= start && index < end) return runFar == far;
            }

            return true;
        }

        /// <summary>The triangles of a submesh drawn near (as <see cref="ToMesh"/> and a piece's near level draw them).</summary>
        List<int> NearTriangles(int subMesh)
        {
            if (m_LodRuns.Count == 0) return m_Triangles[subMesh];
            var near = new List<int>(m_Triangles[subMesh].Count);
            List<int> all = m_Triangles[subMesh];
            for (int i = 0; i < all.Count; i++)
            {
                if (BuiltDrawnAt(subMesh, i, far: false)) near.Add(all[i]);
            }

            return near;
        }

        (int, int, int, bool)[] LodRunsOf(int[] used)
        {
            if (m_LodRuns.Count == 0) return Array.Empty<(int, int, int, bool)>();
            var runs = new List<(int, int, int, bool)>(m_LodRuns.Count);
            foreach ((int subMesh, int start, int end, bool far) in m_LodRuns)
            {
                int k = Array.IndexOf(used, subMesh);
                if (k >= 0) runs.Add((k, start, end, far));
            }

            return runs.ToArray();
        }

        void ClearLevelsOfDetail()
        {
            m_LodRuns.Clear();
            m_InLod = false;
        }
    }
}
