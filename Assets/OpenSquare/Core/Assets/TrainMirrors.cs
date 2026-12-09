using System;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// The cab mirrors of one train for the view (#941): how far out the mirrors
    /// at each end of each car are, 0 folded to 1 out. Only the end that leads
    /// the train has them out (<see cref="ModelMotion.MirrorTarget"/>); when the
    /// train reverses the old leading cab's fold and the new one's swing out,
    /// each over <see cref="ModelMotion.MirrorSeconds"/>. Cars are kept by their
    /// place in the train as first seen, as <see cref="TrainPantographs"/> keeps
    /// them, so a reversal is told by the way the train points. Pure state, no
    /// Unity.
    /// </summary>
    public sealed class TrainMirrors
    {
        // Per car as first seen: its end towards the way the train first went, and its other end.
        float[] m_Toward = Array.Empty<float>();
        float[] m_Away = Array.Empty<float>();
        bool m_Seen;
        float m_FrontX, m_FrontZ, m_BackX, m_BackZ;
        ulong m_Tick;

        /// <summary>Whether the train now goes the other way from when it was first seen.</summary>
        public bool Reversed { get; private set; }

        /// <summary>Cars it keeps.</summary>
        public int Cars => m_Toward.Length;

        /// <summary>The view's frame it was last moved on in, so it moves on once a frame.</summary>
        public int LastFrame = -1;

        /// <summary>
        /// The train's front and back now (x, z) and the tick: notes a reversal and
        /// swings every mirror towards where it should be. A train first seen, or
        /// with another number of cars, starts with them where they should be.
        /// </summary>
        public void Update(int cars, float frontX, float frontZ, float backX, float backZ, ulong tick, int ticksPerSecond)
        {
            cars = Math.Max(1, cars);
            bool fresh = !m_Seen || cars != m_Toward.Length;
            if (fresh)
            {
                m_Toward = new float[cars];
                m_Away = new float[cars];
                Reversed = false;
            }
            else
            {
                float dot = (frontX - backX) * (m_FrontX - m_BackX) + (frontZ - backZ) * (m_FrontZ - m_BackZ);
                if (dot < 0f) Reversed = !Reversed;
            }

            float seconds = fresh || tick <= m_Tick || ticksPerSecond <= 0 ? 0f : (tick - m_Tick) / (float)ticksPerSecond;
            for (int i = 0; i < cars; i++)
            {
                // The leading end: the first car's end towards the first way, or once reversed the last car's other end.
                float toward = !Reversed && i == 0 ? 1f : 0f;
                float away = Reversed && i == cars - 1 ? 1f : 0f;
                m_Toward[i] = fresh ? toward : ModelMotion.MirrorStep(m_Toward[i], toward, seconds);
                m_Away[i] = fresh ? away : ModelMotion.MirrorStep(m_Away[i], away, seconds);
            }

            m_Seen = true;
            m_FrontX = frontX;
            m_FrontZ = frontZ;
            m_BackX = backX;
            m_BackZ = backZ;
            m_Tick = tick;
        }

        /// <summary>
        /// How far out the mirrors of the car drawn <paramref name="k"/>th from the
        /// front are, drawn turned round or not (<paramref name="drawnTurned"/>: its
        /// +Z against the way the train goes): at its +Z end and at its -Z end.
        /// </summary>
        public void Car(int k, bool drawnTurned, out float plusZ, out float minusZ)
        {
            int cars = m_Toward.Length;
            if (cars == 0)
            {
                plusZ = minusZ = 0f;
                return;
            }

            int i = Math.Max(0, Math.Min(cars - 1, Reversed ? cars - 1 - k : k));
            bool plusTowardFirst = drawnTurned == Reversed;
            plusZ = plusTowardFirst ? m_Toward[i] : m_Away[i];
            minusZ = plusTowardFirst ? m_Away[i] : m_Toward[i];
        }
    }
}
