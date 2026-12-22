using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Stations;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the station parts placed (#1390): each part's model from the catalog
    /// (<see cref="StationPartCatalog.ModelId"/>, the slot the models lane fills), or until one is there a plain box the
    /// part's size, stood on its floor and turned its way. The boxes under the street are drawn by the underground view
    /// (their volumes); the parts list is gathered again only when parts change.
    /// </summary>
    public sealed class StationPartsView : MonoBehaviour
    {
        static Mesh s_Cube;
        static Material s_Placeholder, s_Glass;

        readonly List<StationPart> m_Parts = new List<StationPart>();
        uint m_Version = uint.MaxValue;
        int m_Count = -1;

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            EntityManager em = world.EntityManager;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StationPart>());
            int count = q.CalculateEntityCount();
            if (count == 0)
            {
                m_Parts.Clear();
                m_Count = 0;
                return;
            }

            if (count != m_Count || StationPartPlacer.Version != m_Version)
            {
                m_Count = count;
                m_Version = StationPartPlacer.Version;
                m_Parts.Clear();
                using NativeArray<StationPart> all = q.ToComponentDataArray<StationPart>(Allocator.Temp);
                foreach (StationPart p in all)
                {
                    if (p.Kind != StationPartKind.StationBox && p.Kind != StationPartKind.Cavern && !StationPartKinds.IsUnit(p.Kind)) m_Parts.Add(p);
                }
            }

            EnsureAssets();
            foreach (StationPart p in m_Parts)
            {
                string id = StationPartCatalog.ModelId(p.Kind);
                if (AssetCatalog.Current != null && id.Length > 0 && AssetCatalog.Current.Find(id) != null &&
                    AssetModels.Draw(id, (Vector3)p.Position, math.degrees(p.Yaw)))
                {
                    continue;
                }

                Material m = p.Kind == StationPartKind.ScreenDoorsFull || p.Kind == StationPartKind.ScreenDoorsHalf ? s_Glass : s_Placeholder;
                Graphics.RenderMesh(new RenderParams(m), s_Cube, 0, BoxMatrix(p));
            }
        }

        /// <summary>The height of a part's placeholder box, m, and how far above its floor it starts.</summary>
        public static (float height, float lift) HeightOf(in StationPart p) => p.Kind switch
        {
            StationPartKind.Stairs or StationPartKind.Escalator or StationPartKind.Ramp => (math.max(0.3f, p.Rise), 0f),
            StationPartKind.Lift => (math.max(3f, p.Rise + 3f), 0f),
            StationPartKind.Footbridge => (1.2f, -1.2f),
            StationPartKind.Underpass => (2.5f, 0f),
            StationPartKind.FootCrossing => (0.05f, 0f),
            StationPartKind.Concourse or StationPartKind.ConcourseOverTracks or StationPartKind.Building => (4f, 0f),
            StationPartKind.StreetEntrance => (3f, 0f),
            StationPartKind.StreetEntranceStairs => (1.1f, 0f),
            StationPartKind.Canopy => (0.3f, 3.5f),
            StationPartKind.Bench => (0.5f, 0f),
            StationPartKind.EndBarrier => (1.2f, 0f),
            StationPartKind.EndRamp => (0.2f, 0f),
            StationPartKind.MiniHigh => (0.6f, 0f),
            StationPartKind.Airlock => (3f, 0f),
            StationPartKind.ScreenDoorsHalf => (1.5f, 0f),
            StationPartKind.ScreenDoorsFull => (2.6f, 0f),
            StationPartKind.TicketGate or StationPartKind.Validator or StationPartKind.TicketMachine => (1.2f, 0f),
            StationPartKind.StaffPoint or StationPartKind.ControlRoom or StationPartKind.VacuumPlant => (2.8f, 0f),
            _ => (1f, 0f),
        };

        /// <summary>A unit cube's matrix for a part's placeholder: its footprint, stood on its floor (<see cref="StationPart.Position"/>).</summary>
        public static Matrix4x4 BoxMatrix(in StationPart p)
        {
            (float height, float lift) = HeightOf(p);
            var size = new Vector3(math.max(0.2f, p.Width), height, math.max(0.2f, p.Length));
            Vector3 centre = (Vector3)p.Position + new Vector3(0f, lift + height * 0.5f, 0f);
            return Matrix4x4.TRS(centre, Quaternion.Euler(0f, math.degrees(p.Yaw), 0f), size);
        }

        static void EnsureAssets()
        {
            if (s_Cube == null) s_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            if (s_Placeholder == null) s_Placeholder = CityMaterials.Lit(new Color(0.62f, 0.64f, 0.66f));
            if (s_Glass == null) s_Glass = CityMaterials.Lit(new Color(0.55f, 0.7f, 0.78f), 0.6f);
        }
    }
}
