using System.Collections.Generic;
using OpenSquare.Core.Air;
using OpenSquare.Presentation.Assets;
using OpenSquare.Presentation.Rendering;
using OpenSquare.Simulation.Transport;
using UnityEngine;

namespace OpenSquare.Presentation.Transport
{
    /// <summary>
    /// Draws the light aircraft (issue #1430) where the simulation has them
    /// (<see cref="LightAircraftSession.Traffic"/>): parked, taxiing, round the
    /// circuit and on their way off the map, nose up in the climb and banked in
    /// the turns. One whose model is not loaded yet is drawn as a stand-in of
    /// its size. Reads the simulation only.
    /// </summary>
    public sealed class LightAircraftView : MonoBehaviour
    {
        const int Batch = 1022;

        /// <summary>Nose up in the climb and just before touchdown, degrees, and the most bank in a turn.</summary>
        const float ClimbAttitudeDegrees = 4f, FlareDegrees = 5f, MaxBankDegrees = 30f;

        readonly Matrix4x4[] m_Buffer = new Matrix4x4[Batch];
        Mesh m_Cube;
        Material m_StandIn;

        void Awake()
        {
            m_Cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            m_StandIn = CityMaterials.Lit(new Color(0.86f, 0.87f, 0.9f), 0.4f);
        }

        void LateUpdate()
        {
            IReadOnlyList<LightAircraft> aircraft = LightAircraftSession.Traffic.Aircraft;
            int n = 0;
            foreach (LightAircraft a in aircraft)
            {
                if (!LightTraffic.TryPose(a, out FlightPose p)) continue;
                Matrix4x4 world = WorldOf(a, p);
                if (AssetModels.Draw(a.Type.Key, world)) continue;
                // A fuselage and a wing until the model is loaded.
                m_Buffer[n++] = world * Matrix4x4.TRS(new Vector3(0f, 1.2f, 0f), Quaternion.identity, new Vector3(1f, 1.1f, (float)a.Type.Airframe.Length));
                m_Buffer[n++] = world * Matrix4x4.TRS(new Vector3(0f, 1.8f, 0.8f), Quaternion.identity, new Vector3((float)a.Type.Airframe.Wingspan, 0.15f, 1.5f));
                if (n < Batch) continue;
                GraphicsGuard.RenderMeshInstanced(new RenderParams(m_StandIn), m_Cube, 0, m_Buffer, n);
                n = 0;
            }

            if (n > 0) GraphicsGuard.RenderMeshInstanced(new RenderParams(m_StandIn), m_Cube, 0, m_Buffer, n);
        }

        /// <summary>The model matrix: its pose with the attitude of what it is doing.</summary>
        static Matrix4x4 WorldOf(LightAircraft a, in FlightPose p)
        {
            float pitch = (float)(p.Pitch * Mathf.Rad2Deg), bank = 0f;
            if (a.Airborne && a.Path != null)
            {
                if (p.Pitch > 0.02) pitch += ClimbAttitudeDegrees;
                double left = a.Path.Length - a.Agent.Distance;
                // The nose comes up over the last metres before it touches down.
                if (a.Phase != LightPhase.Leave && a.Phase != LightPhase.Orbit) pitch = Mathf.Lerp(FlareDegrees, pitch, Mathf.InverseLerp(0f, 80f, (float)left));
                // Banked into the turn, as a coordinated turn (tan bank = v * rate / g).
                double v = System.Math.Max(1.0, a.Agent.Speed);
                double turn = System.Math.IEEERemainder(a.Path.Sample(a.Agent.Distance + v).Yaw - p.Yaw, 2 * System.Math.PI);
                bank = Mathf.Clamp((float)(System.Math.Atan(v * turn / 9.81) * Mathf.Rad2Deg), -MaxBankDegrees, MaxBankDegrees);
            }

            // Unity: +X rotation pitches the nose down; +Z rolls the right wing up (so a right turn is -Z).
            Quaternion rotation = Quaternion.Euler(-pitch, (float)(p.Yaw * Mathf.Rad2Deg), -bank);
            return Matrix4x4.TRS(new Vector3((float)p.X, (float)p.Y, (float)p.Z), rotation, Vector3.one);
        }
    }
}
