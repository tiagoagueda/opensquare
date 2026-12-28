using System.Collections.Generic;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Terrain;
using UnityEngine;

namespace OpenSquare.Presentation.Roads
{
    /// <summary>
    /// What of the roads floats on the sea (#1765): the hulls of floating bridges, with their lines and posts. They are no part of
    /// the chunks but renderers of their own under one transform, which goes up and down with the tide, so nothing is built
    /// again for it. Their decks and what stands on the shore stay where they are.
    /// </summary>
    public sealed partial class RoadMeshPresenter
    {
        /// <summary>One road's hulls, drawn as they lie at mean water.</summary>
        sealed class Afloat
        {
            public Mesh Mesh;
            public MeshRenderer Renderer;

            public void Destroy()
            {
                Object.Destroy(Mesh);
                Object.Destroy(Renderer.gameObject);
            }
        }

        readonly Dictionary<View, Afloat> m_Afloat = new Dictionary<View, Afloat>();
        readonly List<int> m_AfloatUsed = new List<int>();
        Transform m_TideRoot;

        /// <summary>Moves the hulls to where the sea is now.</summary>
        void RideTide()
        {
            if (m_Afloat.Count == 0 || !MapSession.HasMap) return;
            m_TideRoot.localPosition = new Vector3(0f, TideClock.RiseNow(MapSession.Current.Definition), 0f);
        }

        /// <summary>Gives a road the hulls that were just built with it, in place of those it had.</summary>
        void PlaceAfloat(View view)
        {
            if (m_Builder.OnTide.Vertices.Count == 0)
            {
                TakeAfloat(view);
                return;
            }

            if (!m_Afloat.TryGetValue(view, out Afloat afloat))
            {
                var go = new GameObject("Hulls");
                go.transform.SetParent(m_TideRoot, false);
                afloat = new Afloat { Mesh = new Mesh { name = "Hulls" }, Renderer = go.AddComponent<MeshRenderer>() };
                go.AddComponent<MeshFilter>().sharedMesh = afloat.Mesh;
                afloat.Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // as the chunks
                m_Afloat.Add(view, afloat);
                RideTide();
            }

            m_Builder.OnTide.ToCompactMesh(afloat.Mesh, m_AfloatUsed);
            var materials = new Material[m_AfloatUsed.Count];
            for (int i = 0; i < materials.Length; i++) materials[i] = m_Materials[m_AfloatUsed[i]];
            afloat.Renderer.sharedMaterials = materials;
        }

        void TakeAfloat(View view)
        {
            if (m_Afloat.Remove(view, out Afloat afloat)) afloat.Destroy();
        }
    }
}
