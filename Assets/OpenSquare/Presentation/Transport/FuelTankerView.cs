using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Terrain;
using OpenSquare.Presentation.Assets;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the road tankers standing at the airports' racks while they unload
    /// (issue #1442): on the roads the traffic draws them. As many side by side as
    /// the rack has bays. Reads the simulation only.
    /// </summary>
    public sealed class FuelTankerView : MonoBehaviour
    {
        /// <summary>The space of a tank lorry at the rack, metres.</summary>
        const float BayWidth = 4.5f;

        readonly Dictionary<(int airport, int rack), int> m_Bays = new Dictionary<(int airport, int rack), int>();
        AssetCatalog m_Catalog;
        uint m_Key;

        void LateUpdate()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            AirportFuelSystem fuel = AirportFuelSystem.Of(world);
            AirportBook book = AirportSystem.Of(world)?.Book;
            if (fuel == null || book == null || fuel.Supply.Tankers.Trips.Count == 0) return;
            if (m_Catalog != AssetCatalog.Current)
            {
                m_Catalog = AssetCatalog.Current;
                m_Key = m_Catalog?.Find(TrafficFreightCarrier.TankLorryAsset)?.Key ?? 0;
            }

            if (m_Key == 0) return;
            m_Bays.Clear();
            foreach (FuelTrip t in fuel.Supply.Tankers.Trips)
            {
                if (t.Phase != FuelTripPhase.Unloading) continue;
                AirportPart rack = book.Find(t.Airport)?.Plan?.Find(t.Rack);
                if (rack == null) continue;
                m_Bays.TryGetValue((t.Airport, t.Rack), out int bay);
                m_Bays[(t.Airport, t.Rack)] = bay + 1;
                int bays = Math.Max(1, rack.Count);
                if (bay >= bays) continue;   // no bay left to draw it in
                float across = (bay - (bays - 1) * 0.5f) * BayWidth, h = rack.HeadingDeg * Mathf.Deg2Rad;
                float x = rack.At.x + Mathf.Cos(h) * across, z = rack.At.z - Mathf.Sin(h) * across;
                AssetModels.Draw(m_Key, new Vector3(x, MapSession.GroundHeight(x, z), z), rack.HeadingDeg);
            }
        }
    }
}
