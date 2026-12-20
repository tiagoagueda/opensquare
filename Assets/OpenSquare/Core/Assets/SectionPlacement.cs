using System;
using Unity.Mathematics;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// Where one rigid body of a vehicle stands: where the whole model's origin would be if all of
    /// it were as stiff as this section, and the way its front (+z) points, up and down included.
    /// Every part of the section draws at its usual place in the model from there.
    /// </summary>
    public struct SectionPose
    {
        public float3 Origin;

        /// <summary>The way the front points, unit length.</summary>
        public float3 Forward;

        /// <summary>The place on the ground line, <paramref name="z"/> metres along the body.</summary>
        public float3 PointAt(float z) => Origin + Forward * z;

        /// <summary>Compass heading of the front, radians clockwise from +z.</summary>
        public float Yaw => math.atan2(Forward.x, Forward.z);

        /// <summary>How far the front points up, radians.</summary>
        public float Pitch => math.asin(math.clamp(Forward.y, -1f, 1f));

        public static SectionPose Through(float3 point, float z, float3 forward) => new SectionPose { Origin = point - forward * z, Forward = forward };
    }

    /// <summary>
    /// How the body sections of an articulated vehicle (<see cref="VehicleSections"/>) stand on the
    /// way behind its front (#1330), each with its own heading and slope (#1331). On rails every
    /// bogie is on the track, slid along it the few centimetres that keep the joints closed; on the
    /// road the front axle follows the lane and the rest trails behind, each axle running towards
    /// the hinge that draws it (a tractrix), so a bus or a trailer cuts the corner as real ones do.
    /// Each pose follows from the way alone, with nothing kept from the frame before: the same
    /// place gives the same picture whatever the speed of the game. Pure maths for the view.
    /// </summary>
    public static class SectionPlacement
    {
        /// <summary>A single bogie turns with the track between these distances either side of its centre, metres: about half its wheelbase.</summary>
        const float HalfWheelbase = 0.9f;

        /// <summary>The trailing bodies are run up to their place over this many times all their levers together, in steps of this length: what is left of the guess they start from is then a few centimetres.</summary>
        const float RunUp = 2f, RunUpStep = 0.75f;

        const int Rounds = 12;
        const float Closed = 0.0005f;

        /// <summary>How much of the way behind its front a vehicle needs, metres.</summary>
        public static float PathLength(VehicleSections sections, bool road, float length)
        {
            if (!road) return length + 2f;
            return length + Levers(sections) * RunUp + 1f;
        }

        /// <summary>
        /// Places every section of a vehicle whose front is <paramref name="frontZ"/> metres along its
        /// model and at the start of <paramref name="path"/>. <paramref name="poses"/> holds at least as many as there are sections.
        /// </summary>
        public static void Place(VehicleSections sections, bool road, VehiclePath path, float frontZ, SectionPose[] poses)
        {
            if (road) Trail(sections, path, frontZ, poses);
            else Track(sections, path, frontZ, poses);
        }

        // ---- on rails ----

        static void Track(VehicleSections sections, VehiclePath path, float frontZ, SectionPose[] poses)
        {
            float slid = 0f;   // how far the bogies have moved along the track to keep the joints closed
            poses[0] = OnTrack(sections.Carried[0], path, frontZ, ref slid);
            for (int s = 1; s < sections.Count; s++)
            {
                float joint = (float)sections.Joints[s - 1];
                float3 hinge = poses[s - 1].PointAt(joint);
                double[] carried = sections.Carried[s];
                if (carried.Length > 0)
                {
                    // Drawn by the joint in front: from there to its own bogie, the last if it has several.
                    float tail = (float)carried[carried.Length - 1];
                    float3 bogie = AtDistance(path, hinge, joint - tail, frontZ - tail, ref slid);
                    poses[s] = SectionPose.Through(hinge, joint, Direction(hinge - bogie, poses[s - 1].Forward));
                    continue;
                }

                // Hung: the carried section behind slides until this one just reaches from joint to joint.
                float next = (float)sections.Joints[s];
                SectionPose behind = default;
                for (int round = 0; round < Rounds; round++)
                {
                    float trial = slid;
                    behind = OnTrack(sections.Carried[s + 1], path, frontZ, ref trial);
                    float off = joint - next - math.distance(hinge, behind.PointAt(next));
                    if (math.abs(off) < Closed || round == Rounds - 1)
                    {
                        slid = trial;
                        break;
                    }

                    slid += off;
                }

                poses[s] = SectionPose.Through(hinge, joint, Direction(hinge - behind.PointAt(next), behind.Forward));
                // What is left of the gap, under a millimetre, goes into the place of the section behind.
                behind.Origin += poses[s].PointAt(next) - behind.PointAt(next);
                poses[++s] = behind;
            }
        }

        /// <summary>A body on bogies of its own: along the line between the first and the last, or along the track at its only one.</summary>
        static SectionPose OnTrack(double[] carried, VehiclePath path, float frontZ, ref float slid)
        {
            float front = (float)carried[0], back = (float)carried[carried.Length - 1];
            float at = frontZ - front + slid;
            float3 bogie = path.At(at);
            if (carried.Length == 1) return SectionPose.Through(bogie, front, Direction(path.At(at - HalfWheelbase) - path.At(at + HalfWheelbase), new float3(0f, 0f, 1f)));
            float3 second = AtDistance(path, bogie, front - back, frontZ - back, ref slid);
            return SectionPose.Through(bogie, front, Direction(bogie - second, new float3(0f, 0f, 1f)));
        }

        /// <summary>The place on the track a straight <paramref name="distance"/> from a point ahead, near <paramref name="back"/> metres behind the front.</summary>
        static float3 AtDistance(VehiclePath path, float3 from, float distance, float back, ref float slid)
        {
            float3 p = path.At(back + slid);
            for (int round = 0; round < Rounds; round++)
            {
                float off = distance - math.distance(from, p);
                if (math.abs(off) < Closed) break;
                slid += off;
                p = path.At(back + slid);
            }

            return p;
        }

        // ---- on the road ----

        /// <summary>From what draws a section (the front axle, or the hinge in front) to what trails (the middle of its other axles), metres.</summary>
        static float Lever(VehicleSections sections, int s) => Lead(sections, s) - Trailing(sections, s);

        static float Levers(VehicleSections sections)
        {
            float sum = 0f;
            for (int s = 0; s < sections.Count; s++) sum += Lever(sections, s);
            return sum;
        }

        static float Lead(VehicleSections sections, int s) => (float)(s == 0 ? sections.Carried[0][0] : sections.Joints[s - 1]);

        static float Trailing(VehicleSections sections, int s)
        {
            double[] axles = sections.Carried[s];
            double sum = 0;
            int first = s == 0 ? 1 : 0;
            for (int i = first; i < axles.Length; i++) sum += axles[i];
            return (float)(sum / (axles.Length - first));
        }

        static void Trail(VehicleSections sections, VehiclePath path, float frontZ, SectionPose[] poses)
        {
            int count = sections.Count;
            float run = Levers(sections) * RunUp, axle = frontZ - Lead(sections, 0);
            int steps = math.max(1, (int)math.ceil(run / RunUpStep));

            // Seen from above: Origin holds where each section's trailing axle is, first on the way itself.
            for (int s = 0; s < count; s++) poses[s].Origin = Flat(path.At(run + frontZ - Trailing(sections, s)));
            for (int i = 0; i <= steps; i++)
            {
                float3 lead = Flat(path.At(axle + run * (steps - i) / steps));
                for (int s = 0; s < count; s++)
                {
                    float lever = Lever(sections, s);
                    float3 forward = Direction(lead - poses[s].Origin, i == 0 ? new float3(0f, 0f, 1f) : poses[s].Forward);
                    poses[s].Forward = forward;
                    poses[s].Origin = lead - forward * lever;
                    if (s + 1 < count) lead -= forward * (Lead(sections, s) - Lead(sections, s + 1));
                }
            }

            // Then up and down, from what draws each section to the road under its trailing axle.
            float3 hinge = path.At(axle);
            for (int s = 0; s < count; s++)
            {
                float lever = Lever(sections, s), leadZ = Lead(sections, s);
                float rise = hinge.y - path.At(frontZ - Trailing(sections, s)).y;
                poses[s] = SectionPose.Through(hinge, leadZ, math.normalize(poses[s].Forward * lever + new float3(0f, rise, 0f)));
                if (s + 1 < count) hinge = poses[s].PointAt(Lead(sections, s + 1));
            }
        }

        static float3 Flat(float3 p) => new float3(p.x, 0f, p.z);

        static float3 Direction(float3 along, float3 otherwise)
        {
            float length = math.length(along);
            return length > 0.05f ? along / length : otherwise;
        }

        // ---- bellows ----

        /// <summary>
        /// Where a ring of the bellows at a joint stands: turned from the section in front
        /// (<paramref name="share"/> 0) towards the one behind (1), about the joint.
        /// </summary>
        public static SectionPose Between(in SectionPose front, in SectionPose behind, float joint, float share) =>
            SectionPose.Through(math.lerp(front.PointAt(joint), behind.PointAt(joint), share), joint,
                Direction(math.lerp(front.Forward, behind.Forward, share), front.Forward));

        /// <summary>The share of the turn a ring takes: its place between the first and the last ring of the bellows, half-way when there is only one.</summary>
        public static float RingShare(float ringZ, float frontZ, float backZ) =>
            frontZ - backZ < 0.01f ? 0.5f : math.saturate((frontZ - ringZ) / (frontZ - backZ));

        // ---- one rigid body on a slope ----

        /// <summary>
        /// A vehicle in one piece on a slope (#1331): the height of its model's origin and how far its front
        /// points up (radians), from the road's height at its front and its back wheels. Its place and
        /// heading on the ground stay as they were.
        /// </summary>
        public static void Tilt(float frontHeight, float frontZ, float backHeight, float backZ, out float height, out float pitch)
        {
            float apart = frontZ - backZ;
            if (!(apart > 0.3f))
            {
                height = (frontHeight + backHeight) * 0.5f;
                pitch = 0f;
                return;
            }

            float slope = (frontHeight - backHeight) / apart;
            pitch = math.atan(slope);
            height = frontHeight - slope * frontZ;
        }
    }
}
