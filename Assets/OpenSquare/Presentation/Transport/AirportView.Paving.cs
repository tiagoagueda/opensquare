using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The taxiways (issue #1703): one mesh an airport, from <see cref="TaxiwayPaving"/>, in the taxiway model's own
    /// materials, so it looks as the runways and stands beside it do.
    /// </summary>
    public sealed partial class AirportView
    {
        /// <summary>The heights of the shoulders, asphalt and lines over the ground, metres: the taxiway model's, the lines a little higher so uneven ground does not swallow them.</summary>
        static readonly float[] s_PavingHeights = { 0.04f, 0.05f, 0.065f };

        /// <summary>The model whose materials the pavement takes, their names by <see cref="PavingKind"/> and then the edge lights', and the colours until it has loaded.</summary>
        const string TaxiwayModel = AirportPartCatalog.Pack + "taxiway-section";
        static readonly string[] s_PavingMaterials = { "concrete_light", "runway_asphalt", "marking_yellow", "light_blue" };
        static readonly Color[] s_PavingColors = { new(0.9f, 0.9f, 0.88f), new(0.51f, 0.51f, 0.52f), new(0.96f, 0.89f, 0.35f), new(0.42f, 0.63f, 0.98f) };

        static readonly Vector3 LightSize = new(0.16f, 0.42f, 0.16f);

        sealed class Paved
        {
            public AirportLayout Layout;
            public int Shown;
            public TaxiwayPaving Paving;
            public Mesh Mesh;
            public bool Used;
        }

        readonly Dictionary<int, Paved> m_Paved = new Dictionary<int, Paved>();
        readonly List<int> m_Unpaved = new List<int>();
        readonly List<Matrix4x4> m_EdgeLights = new List<Matrix4x4>();
        readonly PropMesh m_PavingMesh = new PropMesh(3);
        readonly Material[] m_PavingLooks = new Material[4];
        AssetModel m_PavingModel;

        void OnDestroy()
        {
            foreach (Paved p in m_Paved.Values) Destroy(p.Mesh);
            m_Paved.Clear();
        }

        /// <summary>The pavement of an airport's taxiways, those built; worked out again only when they change, laid on the ground each time.</summary>
        void Pave(Airport a, AirportLayout layout, AirportSiteStage stage, long day, int speed)
        {
            bool Shown(AirportPart p) => AirportWorks.Shows(AirportWorks.StageOf(p, day, speed), AirportPieceKind.Taxiway);
            int shown = 17;
            if (a.Plan == null)
            {
                if (!AirportWorks.Shows(stage, AirportPieceKind.Taxiway)) return;
            }
            else
            {
                foreach (AirportPart p in a.Plan.Parts)
                {
                    if ((p.Kind == AirportPartKind.Taxiway || p.Kind == AirportPartKind.Runway) && Shown(p)) shown = unchecked(shown * 31 + p.Id);
                }
            }

            if (!m_Paved.TryGetValue(a.Number, out Paved paved)) m_Paved[a.Number] = paved = new Paved { Mesh = new Mesh { name = "Taxiways" } };
            paved.Used = true;
            if (paved.Layout != layout || paved.Shown != shown)
            {
                paved.Layout = layout;
                paved.Shown = shown;
                paved.Paving = TaxiwayPaving.Of(layout, Shown);
            }

            TaxiwayPaving paving = paved.Paving;
            Vector3 On(double x, double z, float up)
            {
                float y = paving.RunwayHeight(x, z, out float grade) ? grade : MapSession.HasMap ? MapSession.GroundHeight((float)x, (float)z) : a.Runway.Elevation;
                return new Vector3((float)x, y + up, (float)z);
            }

            m_PavingMesh.Clear();
            foreach (TaxiwayPaving.Piece piece in paving.Pieces)
            {
                float up = s_PavingHeights[(int)piece.Kind];
                (double x, double z)[] q = piece.Points;
                Vector3 first = On(q[0].x, q[0].z, up), last = On(q[1].x, q[1].z, up);
                for (int i = 2; i < q.Length; i++)
                {
                    Vector3 next = On(q[i].x, q[i].z, up);
                    m_PavingMesh.Triangle((int)piece.Kind, first, last, next, Vector3.up);
                    last = next;
                }
            }

            m_PavingMesh.Fill(paved.Mesh);
            foreach ((double x, double z) in paving.Lights) m_EdgeLights.Add(Matrix4x4.TRS(On(x, z, LightSize.y * 0.5f), Quaternion.identity, LightSize));
        }

        /// <summary>Drops the pavement of the airports that have none any more.</summary>
        void ForgetUnpaved()
        {
            m_Unpaved.Clear();
            foreach (KeyValuePair<int, Paved> p in m_Paved)
            {
                if (!p.Value.Used) m_Unpaved.Add(p.Key);
            }

            foreach (int number in m_Unpaved)
            {
                Destroy(m_Paved[number].Mesh);
                m_Paved.Remove(number);
            }
        }

        void DrawPaving()
        {
            if (m_Paved.Count == 0) return;
            // Looked up once: a material's name is a new string each time.
            AssetModels.TryGet(Key(TaxiwayModel), out AssetModel model);
            if (model != m_PavingModel)
            {
                m_PavingModel = model;
                System.Array.Clear(m_PavingLooks, 0, m_PavingLooks.Length);
                if (model != null)
                {
                    foreach (AssetModel.Part part in model.Parts)
                    {
                        int at = part.Material != null ? System.Array.IndexOf(s_PavingMaterials, part.Material.name) : -1;
                        if (at >= 0) m_PavingLooks[at] = part.Material;
                    }
                }
            }

            for (int i = 0; i < m_PavingLooks.Length; i++)
            {
                if (m_PavingLooks[i] == null) m_PavingLooks[i] = CityMaterials.Lit(s_PavingColors[i]);
            }

            foreach (Paved p in m_Paved.Values)
            {
                for (int i = 0; i < p.Mesh.subMeshCount; i++)
                {
                    if (p.Mesh.GetSubMesh(i).indexCount == 0) continue;
                    var parameters = new RenderParams(m_PavingLooks[i]) { shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = true, worldBounds = p.Mesh.bounds };
                    Graphics.RenderMesh(parameters, p.Mesh, i, Matrix4x4.identity);
                }
            }

            Render(m_EdgeLights, m_PavingLooks[3]);
        }
    }
}
