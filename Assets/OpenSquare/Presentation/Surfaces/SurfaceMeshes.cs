using System.Collections.Generic;
using OpenSquare.Core.Surfaces;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Roads;
using UnityEngine;

namespace OpenSquare.Presentation.Surfaces
{
    /// <summary>Turns what a <see cref="SurfaceMesher"/> laid into a mesh with the roads' materials: for the surface layer and for the ground of goods terminals (#2068).</summary>
    static class SurfaceMeshes
    {
        /// <summary>Puts what a mesher laid in a mesh, a submesh for each material, and the materials on its renderer.</summary>
        public static void Fill(Mesh mesh, MeshRenderer renderer, SurfaceMesher mesher)
        {
            var positions = new List<Vector3>();
            var uvs = new List<Vector2>();
            var gloss = new List<Vector2>();
            var parts = new List<(List<int> triangles, int first)>();
            var materials = new List<Material>();
            void Append(SurfaceMesh part, Material material)
            {
                if (part.Triangles.Count == 0 || material == null) return;
                parts.Add((part.Triangles, positions.Count));
                materials.Add(material);
                for (int i = 0; i < part.Positions.Count; i++)
                {
                    positions.Add(part.Positions[i]);
                    uvs.Add(part.Uvs[i]);
                    gloss.Add(new Vector2(part.Gloss[i], 0f));
                }
            }

            foreach (KeyValuePair<string, SurfaceMesh> part in mesher.Surfaces) Append(part.Value, MaterialOf(part.Key));
            Append(mesher.Stamps, StampMaterial());

            mesh.Clear();
            mesh.indexFormat = positions.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(positions);
            mesh.SetUVs(0, uvs);
            mesh.SetUVs(1, gloss);
            mesh.subMeshCount = parts.Count;
            for (int i = 0; i < parts.Count; i++) mesh.SetTriangles(parts[i].triangles, i, calculateBounds: false, baseVertex: parts[i].first);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            renderer.sharedMaterials = materials.ToArray();
        }

        /// <summary>A surface's material: the roads' own, so painted gravel goes wet with the gravel roads; a paint's flat colour.</summary>
        static Material MaterialOf(string key)
        {
            SurfaceMaterial m = SurfaceMaterials.Of(key);
            if (m == null) return null;
            if (!m.Surface.HasValue) return CityMaterials.Lit(new Color(m.Colour.x, m.Colour.y, m.Colour.z, m.Colour.w), m.Gloss);
            if (s_Roads == null) s_Roads = Object.FindAnyObjectByType<RoadMeshPresenter>();
            Material[] roads = s_Roads != null ? s_Roads.Materials : null;
            if (roads == null) roads = s_Spare ??= RoadMeshPresenter.CreateRoadMaterials();
            return roads[RoadMeshBuilder.SurfaceSubMesh(m.Surface.Value)];
        }

        static RoadMeshPresenter s_Roads;
        static Material[] s_Spare;
        static Material s_Stamps;
        static Texture2D s_Atlas;
        static int s_AtlasVersion = -1;

        /// <summary>The stamps' material with every stamp's picture, painted again when a stamp was registered since; null without its shader.</summary>
        static Material StampMaterial()
        {
            if (s_Stamps == null)
            {
                Shader shader = Resources.Load<Shader>("Shaders/SurfaceStamps");
                if (shader == null) return null;
                s_Stamps = new Material(shader) { name = "Surface stamps" };
                s_AtlasVersion = -1;
            }

            if (s_AtlasVersion == SurfaceStamps.Version && s_Atlas != null) return s_Stamps;
            byte[] pixels = SurfaceStamps.Atlas(out int side);
            if (s_Atlas != null) Object.Destroy(s_Atlas);
            s_Atlas = new Texture2D(side, side, TextureFormat.RGBA32, mipChain: true)
            {
                name = "Surface stamps", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4,
            };
            s_Atlas.SetPixelData(pixels, 0);
            s_Atlas.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            s_Stamps.SetTexture("_BaseMap", s_Atlas);
            s_AtlasVersion = SurfaceStamps.Version;
            return s_Stamps;
        }
    }
}
