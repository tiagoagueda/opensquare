using System;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// How far a tilting train's car bodies lean into a curve (#932). A car that
    /// declares <c>tilt_max_deg</c> (<see cref="VehicleSpec.TiltMaxDegrees"/>)
    /// leans towards the inside of the curve by a share of the angle that would
    /// cancel the sideways pull its passengers feel at that speed, up to its
    /// most; not at all below <see cref="StartKmh"/>, fully from
    /// <see cref="FullKmh"/>; and it moves towards that angle at
    /// <see cref="DegreesPerSecond"/>. The curve is the change of heading along
    /// the car, from its back to its front, so it eases in through a curve's
    /// transition as the car enters it. Positive leans to the left of the way it
    /// goes. Driven by the simulation's positions, speeds and ticks only. Pure
    /// maths for the view, which leans each car's body on its bogies.
    /// </summary>
    public static class BodyTilt
    {
        /// <summary>The most any train may declare, degrees: real ones lean 3.5 (Talgo's passive tilt) to 10 (the ETR 401).</summary>
        public const double MostDegrees = 15;

        /// <summary>
        /// The share of the sideways pull that tilting takes away (estimate: active
        /// tilt such as the Pendolino's is set to leave passengers about a third of
        /// it, so they still feel the curve).
        /// </summary>
        public const float CompensatedShare = 0.65f;

        /// <summary>Below this speed the bodies stay upright; from <see cref="FullKmh"/> they lean fully (estimates: tilt is cut out at low speed).</summary>
        public const float StartKmh = 50f, FullKmh = 80f;

        /// <summary>How fast a body leans over or back, degrees a second (estimate: a Pendolino reaches its 8 degrees in about two seconds).</summary>
        public const float DegreesPerSecond = 4f;

        const float Gravity = 9.81f;

        /// <summary>
        /// The track's curvature along a car, 1/metres, from the way its back points
        /// to the way its front points (x, z on the ground) over its length: positive
        /// turning to the left (from +Z towards -X), negative to the right, 0 straight.
        /// </summary>
        public static float Curvature(float backX, float backZ, float frontX, float frontZ, float metres)
        {
            if (metres <= 1e-3f) return 0f;
            float cross = backX * frontZ - backZ * frontX;
            float dot = backX * frontX + backZ * frontZ;
            if (Math.Abs(cross) < 1e-9f && dot >= 0f) return 0f;
            return (float)Math.Atan2(cross, dot) / metres;
        }

        /// <summary>
        /// The lean a car should have now, degrees, positive to the left: on a curve
        /// of <paramref name="curvature"/> (1/m, positive turning left) at
        /// <paramref name="speedMs"/>, for a train that leans <paramref name="maxDegrees"/>
        /// at most. 0 for a train that does not tilt, at low speed and on the straight.
        /// </summary>
        public static float TargetDegrees(float curvature, float speedMs, double maxDegrees)
        {
            if (maxDegrees <= 0 || speedMs <= 0f || curvature == 0f) return 0f;
            float kmh = speedMs * 3.6f;
            float fade = Math.Max(0f, Math.Min(1f, (kmh - StartKmh) / (FullKmh - StartKmh)));
            if (fade <= 0f) return 0f;
            float sideways = speedMs * speedMs * Math.Abs(curvature);
            float cancel = (float)(Math.Atan(sideways / Gravity) * 180.0 / Math.PI);
            float lean = Math.Min((float)Math.Min(maxDegrees, MostDegrees), CompensatedShare * cancel) * fade;
            return curvature > 0f ? lean : -lean;
        }

        /// <summary>
        /// Whether a train of coupled units leans at all (#933): only where every unit
        /// tilts. A tilting unit coupled to one that does not has its tilt locked out,
        /// as railways do (a train runs at the speed of its slowest unit through
        /// curves, and a car leaning beside an upright one would foul it at the
        /// gangway): <paramref name="unitsTilt"/>, front to back, each whether that
        /// unit's models lean. False for none.
        /// </summary>
        public static bool TrainLeans(System.Collections.Generic.IReadOnlyList<bool> unitsTilt)
        {
            if (unitsTilt == null || unitsTilt.Count == 0) return false;
            for (int i = 0; i < unitsTilt.Count; i++)
            {
                if (!unitsTilt[i]) return false;
            }

            return true;
        }

        /// <summary>A lean moved from <paramref name="current"/> towards <paramref name="target"/> over <paramref name="seconds"/>, at <see cref="DegreesPerSecond"/>.</summary>
        public static float Step(float current, float target, float seconds)
        {
            float most = Math.Max(0f, seconds) * DegreesPerSecond;
            float change = target - current;
            if (Math.Abs(change) <= most) return target;
            return current + (change > 0f ? most : -most);
        }
    }

    /// <summary>
    /// The lean of each car of one tilting train as the view keeps it (#932),
    /// by its place from the front, moved towards each car's target by game
    /// time (<see cref="BodyTilt.Step"/>), so a train leans into a curve and
    /// rights itself after it over a second or two. A train first seen, or with
    /// another number of cars, starts at its targets.
    /// </summary>
    public sealed class TrainTilt
    {
        float[] m_Degrees = Array.Empty<float>();
        bool m_Fresh = true;
        float m_Seconds;
        ulong m_Tick;
        bool m_Seen;

        /// <summary>The frame it was last updated in, for the view to forget trains no longer drawn; -1 before the first.</summary>
        public int LastFrame = -1;

        /// <summary>The cars kept.</summary>
        public int Cars => m_Degrees.Length;

        /// <summary>Starts a frame at <paramref name="tick"/>: the game time since the last one is what each car may move by.</summary>
        public void Begin(int cars, ulong tick, int ticksPerSecond)
        {
            cars = Math.Max(1, cars);
            m_Fresh = !m_Seen || cars != m_Degrees.Length;
            if (m_Fresh) m_Degrees = new float[cars];
            m_Seconds = m_Fresh || tick <= m_Tick || ticksPerSecond <= 0 ? 0f : (tick - m_Tick) / (float)ticksPerSecond;
            m_Tick = tick;
            m_Seen = true;
        }

        /// <summary>The lean of the car <paramref name="k"/>th from the front this frame, degrees, moved towards <paramref name="target"/>.</summary>
        public float Car(int k, float target)
        {
            if (m_Degrees.Length == 0) return 0f;
            int i = Math.Max(0, Math.Min(m_Degrees.Length - 1, k));
            m_Degrees[i] = m_Fresh ? target : BodyTilt.Step(m_Degrees[i], target, m_Seconds);
            return m_Degrees[i];
        }
    }
}
