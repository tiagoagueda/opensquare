using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Assets;
using OpenSquare.Simulation.Transport;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the ticket validators of drawn street stops (#1557): the station part's model, one a berth
    /// (<see cref="TransportEditor.StreetStopValidatorPlaces"/>), gathered again only when the transport network changes.
    /// </summary>
    public sealed class StreetStopValidatorsView : MonoBehaviour
    {
        readonly List<Matrix4x4> m_Places = new List<Matrix4x4>();
        readonly List<(float3 position, float yaw)> m_Scratch = new List<(float3, float)>();
        World m_World;
        long m_Version = -1;

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;
            uint version = TransportEditor.Version(world.EntityManager);
            if (world != m_World || m_Version != version)
            {
                m_World = world;
                m_Version = version;
                Gather(world.EntityManager);
            }

            if (m_Places.Count == 0) return;
            CatalogAsset asset = AssetCatalog.Current?.Find(StationPartCatalog.ModelId(StationPartKind.Validator));
            if (asset == null) return;
            foreach (Matrix4x4 at in m_Places) AssetModels.Draw(asset.Key, at);
        }

        void Gather(EntityManager em)
        {
            m_Places.Clear();
            m_Scratch.Clear();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<StreetStop>(), ComponentType.ReadOnly<TransportFacility>());
            using NativeArray<Entity> stops = q.ToEntityArray(Allocator.Temp);
            foreach (Entity e in stops)
            {
                int first = m_Scratch.Count;
                TransportEditor.StreetStopValidatorPlaces(em, e, m_Scratch);
                if (m_Scratch.Count == first || Simulation.Roads.RoadNetworkEditor.IsLandmarkDeck(em, em.GetComponentData<StreetStop>(e).Segment)) continue;
                // On the platform drawn raised, as the stop's own model stands (#1561).
                float lift = StreetStopDrawing.ModelLift(TransportEditor.StopLookOf(em, e), 0f);
                for (int i = first; i < m_Scratch.Count; i++) m_Scratch[i] = (m_Scratch[i].position + new float3(0f, lift, 0f), m_Scratch[i].yaw);
            }

            foreach ((float3 position, float yaw) in m_Scratch)
            {
                m_Places.Add(Matrix4x4.TRS((Vector3)position, Quaternion.Euler(0f, math.degrees(yaw), 0f), Vector3.one));
            }
        }
    }
}
