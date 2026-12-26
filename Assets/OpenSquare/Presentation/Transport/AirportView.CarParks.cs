using System;
using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Core.Assets;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Presentation.Traffic;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// The car parks (issue #1703): <see cref="AirportCarPark"/>'s asphalt, bays and decks in plain blocks, and the
    /// city's own car models in the bays that are taken. The cars stand still, in batches made again only when a car
    /// park changes or fills or empties by a tenth.
    /// </summary>
    public sealed partial class AirportView
    {
        /// <summary>How far from the camera the parked cars are drawn, metres, and the most of them in one car park.</summary>
        const float CarDistance = 1500f;
        const int MaxCars = 800;

        /// <summary>How often the stands are counted for how full the car parks are, seconds.</summary>
        const float CountSeconds = 2f;

        static readonly Color[] s_CarParkColors = { new(0.45f, 0.45f, 0.46f), new(0.94f, 0.94f, 0.93f), new(0.8f, 0.79f, 0.77f), new(0.66f, 0.46f, 0.38f), new(0.6f, 0.62f, 0.64f) };

        sealed class DrawnCarPark
        {
            public Airport Airport;
            public AirportCarPark Park;
            public Vector3 At;
            public float YawDeg, Reach;
            public int Tenths = -1;

            /// <summary><see cref="AirportCarPark.WantedPerSpace"/> on <see cref="WantedDay"/>: the airport's capacity takes milliseconds to work out.</summary>
            public float Wanted;
            public long? WantedDay;
            public readonly ModelSet Cars = new ModelSet();
        }

        readonly List<DrawnCarPark> m_CarParks = new List<DrawnCarPark>();
        readonly List<Matrix4x4>[] m_CarParkBlocks = { new(), new(), new(), new(), new() };
        readonly Dictionary<int, int> m_AtStand = new Dictionary<int, int>();
        CatalogAsset[] m_CarModels = Array.Empty<CatalogAsset>();
        int m_CarModelsFor = -1, m_CarModelsRegions = -1;
        float m_CountAt;

        void AddCarPark(Airport a, AirportPart part, float ground)
        {
            var drawn = new DrawnCarPark { Airport = a, Park = new AirportCarPark(part), At = new Vector3(part.At.x, ground, part.At.z), YawDeg = part.HeadingDeg };
            (float w, float d) = AirportPartCatalog.Size(part);
            drawn.Reach = Mathf.Sqrt(w * w + d * d) * 0.5f;
            Matrix4x4 place = Matrix4x4.TRS(drawn.At, Quaternion.Euler(0f, drawn.YawDeg, 0f), Vector3.one);
            foreach (CarParkBlock b in drawn.Park.Blocks)
            {
                // Unity tilts the front down for a positive angle.
                m_CarParkBlocks[(int)b.Kind].Add(place * Matrix4x4.TRS(new Vector3(b.Across, b.Up, b.Ahead), Quaternion.Euler(-b.RiseDeg, b.YawDeg, 0f), new Vector3(b.Width, b.High, b.Depth)));
            }

            m_CarParks.Add(drawn);
            m_CountAt = 0f;
        }

        void ClearCarParks()
        {
            m_CarParks.Clear();
            foreach (List<Matrix4x4> list in m_CarParkBlocks) list.Clear();
        }

        void DrawCarParks()
        {
            if (m_CarParks.Count == 0) return;
            for (int i = 0; i < m_CarParkBlocks.Length; i++) Render(m_CarParkBlocks[i], s_CarParkColors[i]);

            if (m_CarModelsFor != AssetCatalog.Generation || m_CarModelsRegions != Core.Regions.ActiveRegions.Version)
            {
                m_CarModelsRegions = Core.Regions.ActiveRegions.Version;
                m_CarModelsFor = AssetCatalog.Generation;
                m_CarModels = TrafficPresenter.ModelsFor(AgentProfile.Car);
                foreach (DrawnCarPark p in m_CarParks) p.Tenths = -1;
                m_CountAt = 0f;
            }

            if (Time.unscaledTime >= m_CountAt)
            {
                m_CountAt = Time.unscaledTime + CountSeconds;
                FillCarParks();
            }

            Camera camera = Camera.main;
            if (camera == null) return;
            Vector3 eye = camera.transform.position;
            foreach (DrawnCarPark p in m_CarParks)
            {
                if (p.Cars.Count > 0 && Vector3.Distance(eye, p.At) < CarDistance + p.Reach) p.Cars.Draw();
            }
        }

        /// <summary>Puts cars in the bays: as many as the airport's passengers want of them, by how full its stands are now.</summary>
        void FillCarParks()
        {
            m_AtStand.Clear();
            foreach (Aircraft plane in AirTrafficSession.Traffic.Aircraft)
            {
                if (plane.Phase != FlightPhase.AtStand || plane.AirfieldId <= 0 || plane.AirfieldId > int.MaxValue) continue;
                m_AtStand.TryGetValue((int)plane.AirfieldId, out int n);
                m_AtStand[(int)plane.AirfieldId] = n + 1;
            }

            Airport last = null;
            float taken = 0f;
            foreach (DrawnCarPark p in m_CarParks)
            {
                if (p.Airport != last)
                {
                    last = p.Airport;
                    m_AtStand.TryGetValue(last.Number, out int planes);
                    int stands = last.Layout?.Stands.Count ?? 0;
                    if (p.WantedDay != last.Today)
                    {
                        p.WantedDay = last.Today;
                        p.Wanted = AirportCarPark.WantedPerSpace(last);
                    }

                    taken = stands > 0 ? AirportCarPark.Taken(p.Wanted, (float)planes / stands) : 0f;
                }

                int tenths = Mathf.CeilToInt(taken * 10f);
                if (tenths == p.Tenths) continue;
                p.Tenths = tenths;
                p.Cars.Clear();
                IReadOnlyList<CarParkBay> bays = p.Park.Bays;
                if (m_CarModels.Length == 0 || bays.Count == 0) continue;
                float share = Mathf.Min(tenths / 10f, (float)MaxCars / bays.Count);
                Quaternion turn = Quaternion.Euler(0f, p.YawDeg, 0f);
                for (int i = 0; i < bays.Count; i++)
                {
                    CarParkBay b = bays[i];
                    if (b.Rank >= share) continue;
                    p.Cars.Add(m_CarModels[(int)(b.Rank * 65536f) % m_CarModels.Length].Key, p.At + turn * new Vector3(b.Across, b.Up, b.Ahead), p.YawDeg + b.YawDeg);
                }
            }
        }
    }
}
