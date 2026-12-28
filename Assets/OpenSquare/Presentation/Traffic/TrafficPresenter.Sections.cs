using System;
using System.Collections.Generic;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Traffic;
using OpenSquare.Presentation.Assets;
using OpenSquare.Simulation.Traffic;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Traffic
{
    /// <summary>
    /// How vehicles stand on the road or track under them: tilted with its slope (#1331), and an
    /// articulated one bent at its joints, each body section on its own piece of the way
    /// (#1330, <see cref="SectionPlacement"/>). Far from the camera a vehicle stands level and in
    /// one piece, as the difference cannot be seen there. Reads the simulation only.
    /// </summary>
    public sealed partial class TrafficPresenter
    {
        /// <summary>Vehicles nearer the camera than this tilt with the slope, and nearer than this bend, metres: long ones show it from further off.</summary>
        const float TiltWithin = 500f, BendWithin = 1500f;

        /// <summary>
        /// The way a single vehicle has come: an agent's route behind its front, or the lane a standing one
        /// is <see cref="m_Distance"/> metres along. A struct, so thousands of cars allocate nothing.
        /// </summary>
        readonly struct DrivenWay
        {
            readonly TrafficSim m_Sim;
            readonly TrafficAgent m_Agent;
            readonly int m_Lane;
            readonly float m_Distance;
            readonly TravelMode m_Mode;

            public DrivenWay(TrafficSim sim, TrafficAgent agent)
            {
                m_Sim = sim;
                m_Agent = agent;
                m_Lane = -1;
                m_Distance = 0f;
                m_Mode = agent.Mode;
            }

            public DrivenWay(TrafficSim sim, int lane, float distance, TravelMode mode)
            {
                m_Sim = sim;
                m_Agent = null;
                m_Lane = lane;
                m_Distance = distance;
                m_Mode = mode;
            }

            /// <summary>The point on the road <paramref name="back"/> metres behind the front.</summary>
            public float3 At(float back)
            {
                if (m_Agent != null)
                {
                    m_Sim.GetDrawPoseBehind(m_Agent, back, out float3 p, out float3 _, out int traversable);
                    return OnLane(m_Sim.Network, traversable, p, m_Mode);
                }

                Polyline path = m_Sim.Network.PathOf(m_Lane);
                return OnLane(m_Sim.Network, m_Lane, path.PointAt(math.clamp(m_Distance - back, 0f, path.Length)), m_Mode);
            }
        }

        /// <summary>The way a vehicle with sections last came, whole, so its tail stays in the bend while it stands at a stop and as it sets off (<see cref="VehiclePath.Continue"/>).</summary>
        sealed class Tail
        {
            public readonly VehiclePath Path = new();
            public int LastFrame;
        }

        readonly Dictionary<long, Tail> m_Tails = new();
        readonly List<long> m_OldTails = new();

        /// <summary>The way and the sections of the vehicle being placed, used again for each.</summary>
        readonly VehiclePath m_Way = new();
        readonly SectionPose[] m_Sections = new SectionPose[VehicleSections.MaxSections];

        Vector3 m_Eye;
        bool m_HasEye;

        /// <summary>Notes where the camera is, once a frame, for <see cref="Near"/>.</summary>
        void NoteCamera()
        {
            Camera camera = Camera.main;
            m_HasEye = camera != null;
            if (m_HasEye) m_Eye = camera.transform.position;
        }

        bool Near(float3 at, float within) => !m_HasEye || math.distancesq(at, (float3)m_Eye) < within * within;

        static VehicleSections SectionsOf(string key) => key == null ? null : AssetCatalog.Current.Find(key)?.Definition.Spec?.Sections;

        /// <summary>What a vehicle's way is kept under while it runs and stands: its run of a line, or itself.</summary>
        long TailKey(int agent) => m_PantographRuns.TryGetValue(agent, out long run) ? run : (1L << 40) + agent;

        /// <summary>
        /// Draws one vehicle that is one model, its front at <paramref name="front"/> facing <paramref name="direction"/>.
        /// With body sections (and not <paramref name="rigid"/>, a wreck) each follows the way it came; any other stands
        /// where it always stood, tilted by the road's height under its first and last wheels. False while the model loads.
        /// </summary>
        bool DrawOnRoad(CatalogAsset model, in DrivenWay way, long tailKey, bool rigid, float3 front, float3 direction, in ModelPose pose, out Matrix4x4 world)
        {
            float length = (float)model.Definition.DepthMetres;
            float3 f = math.normalizesafe(new float3(direction.x, 0f, direction.z), new float3(0f, 0f, 1f));
            VehicleSections sections = model.Definition.Spec?.Sections;
            if (sections != null && !rigid && Near(front, BendWithin))
            {
                bool road = model.Definition.Mode == VehicleMode.Road;
                float need = SectionPlacement.PathLength(sections, road, length);
                m_Way.Clear();
                for (float back = 0f; back <= need && !m_Way.Ended; back += VehiclePath.Spacing) m_Way.Add(way.At(back));
                KeepTail(tailKey, f, need);
                // Sliding across to the lane it has just changed to: all of it, as any other vehicle does.
                float2 aside = front.xz - m_Way.At(0f).xz;
                if (math.lengthsq(aside) > 1e-4f) m_Way.Move(aside);
                SectionPlacement.Place(sections, road, m_Way, length * 0.5f, m_Sections);
                world = AssetModels.MatrixOf(m_Sections[0]);
                return AssetModels.DrawSections(model.Key, m_Sections, pose);
            }

            float3 c = front - f * (length * 0.5f);
            float pitch = 0f;
            if (Near(front, TiltWithin))
            {
                AssetModels.Wheels(model.Key, length, out float frontZ, out float backZ);
                float3 first = way.At(length * 0.5f - frontZ), last = way.At(length * 0.5f - backZ);
                // Where the way begins under the vehicle its back wheels have no place on it yet: the slope of what there is.
                float run = math.distance(first.xz, last.xz);
                if (run < 0.5f * (frontZ - backZ)) backZ = frontZ - run;
                SectionPlacement.Tilt(first.y, frontZ, last.y, backZ, out c.y, out pitch);
            }

            world = Standing(c, f, pitch);
            return AssetModels.Draw(model.Key, world, pose);
        }

        /// <summary>A body standing at <paramref name="at"/>, facing <paramref name="f"/> on the ground, its front <paramref name="pitch"/> radians up.</summary>
        static Matrix4x4 Standing(float3 at, float3 f, float pitch) =>
            Matrix4x4.TRS(at, Quaternion.Euler(-math.degrees(pitch), AssetModels.YawOf(f.xz), 0f), Vector3.one);

        /// <summary>Lengthens the way of a vehicle that has just set off or stands at a stop by the way it came, and keeps a whole one for then.</summary>
        void KeepTail(long key, float3 heading, float need)
        {
            bool known = m_Tails.TryGetValue(key, out Tail tail);
            if (m_Way.Ended)
            {
                if (known) m_Way.Continue(tail.Path, heading, need);
                m_Way.Close(heading);
            }
            else
            {
                if (!known) m_Tails[key] = tail = new Tail();
                tail.Path.CopyFrom(m_Way);
            }

            if (tail != null) tail.LastFrame = Time.frameCount;
        }

        void ForgetOldTails()
        {
            if (m_Tails.Count == 0 || Time.frameCount % 120 != 0) return;
            m_OldTails.Clear();
            foreach (KeyValuePair<long, Tail> pair in m_Tails)
            {
                if (pair.Value.LastFrame < Time.frameCount - ForgetTrainFrames) m_OldTails.Add(pair.Key);
            }

            foreach (long key in m_OldTails) m_Tails.Remove(key);
        }

        /// <summary>
        /// Draws one car of a train, its origin at <paramref name="c"/> facing <paramref name="f"/> when level and in one
        /// piece; it takes <paramref name="length"/> metres of the train from <paramref name="along"/> metres behind its front,
        /// and <paramref name="behind"/> gives the track there. A car with sections bends on it; one with both its ends on the
        /// track (<paramref name="byEnds"/>, #941) tilts by its ends, so cars meet there up and down too; any other by its wheels.
        /// </summary>
        bool DrawCar(CatalogAsset model, Func<float, (float3 at, float3 dir)> behind, float along, float length, bool reversed, bool byEnds, float3 c, float3 f, in ModelPose pose)
        {
            VehicleSections sections = model.Definition.Spec?.Sections;
            if (sections != null && model.Definition.Mode == VehicleMode.Rail && Near(c, BendWithin))
            {
                float depth = (float)model.Definition.DepthMetres, need = SectionPlacement.PathLength(sections, false, length);
                m_Way.Clear();
                for (float back = 0f; back <= need && !m_Way.Ended; back += VehiclePath.Spacing) m_Way.Add(behind(along + back).at);
                m_Way.Close(reversed ? -f : f);
                if (reversed) m_Way.Reverse(length);
                SectionPlacement.Place(sections, false, m_Way, depth * 0.5f, m_Sections);
                return AssetModels.DrawSections(model.Key, m_Sections, pose);
            }

            float pitch = 0f;
            if (Near(c, TiltWithin * 2f))
            {
                float frontZ = length * 0.5f, backZ = -frontZ;
                if (!byEnds) AssetModels.Wheels(model.Key, length, out frontZ, out backZ);
                SectionPlacement.Tilt(Height(frontZ), frontZ, Height(backZ), backZ, out c.y, out pitch);
            }

            return AssetModels.Draw(model.Key, Standing(c, f, pitch), pose);

            float Height(float z) => behind(along + length * 0.5f + (reversed ? z : -z)).at.y;
        }
    }
}
