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
    }
}
