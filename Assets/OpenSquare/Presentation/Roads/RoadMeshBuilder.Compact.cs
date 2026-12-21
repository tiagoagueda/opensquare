using System.Collections.Generic;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// A road's mesh with only the submeshes it uses (issue #1124). A segment or junction has
    /// eleven submeshes, one per material, and most are empty: a motorway draws asphalt, paint
    /// and its verge, not ballast, rails, setts or gravel. A renderer given all eleven
    /// materials makes Unity sort and batch eleven draws for each of the map's tens of thousands
    /// of roads every frame; given only the ones used, three or four. It looks the same.
    /// </summary>
    public sealed partial class RoadMeshBuilder
    {
        /// <summary>
        /// As <see cref="ToMesh"/>, but leaving out the empty submeshes: <paramref name="used"/> gets
        /// each submesh's own index in <see cref="ToMesh"/>'s order (its material), in order. At
        /// least one submesh is always written, empty when nothing is drawn.
        /// </summary>
        public void ToCompactMesh(Mesh mesh, List<int> used)
        {
            used.Clear();
            for (int i = 0; i < m_Triangles.Length; i++)
            {
                if (m_Triangles[i].Count > 0) used.Add(i);
            }

            if (used.Count == 0) used.Add(AsphaltSubMesh);
            mesh.Clear();
            mesh.indexFormat = m_Vertices.Count > 65000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(m_Vertices);
            mesh.SetNormals(m_Normals);
            mesh.SetUVs(0, m_Uvs);
            mesh.subMeshCount = used.Count;
            for (int k = 0; k < used.Count; k++)
            {
                mesh.SetTriangles(NearTriangles(used[k]), k, calculateBounds: false);   // the near level of detail (#1178)
            }

            mesh.RecalculateBounds();
        }

        /// <summary>A mask of the submeshes <paramref name="used"/> lists, one bit each.</summary>
        public static int MaskOf(List<int> used)
        {
            int mask = 0;
            foreach (int i in used) mask |= 1 << i;
            return mask;
        }
    }
}
