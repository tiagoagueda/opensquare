using System;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// The pantographs of one train as the view keeps them (#919), each car by
    /// its place in the train as it was first seen, so a train that reverses
    /// keeps its cars: its front car is the one that was at the back. The view
    /// draws a train front first, so it finds a reversal by which way the train
    /// points (from its back to its front): against the way it pointed when last
    /// seen (<see cref="Update"/>). That holds however far it moved since, so a
    /// short car at a high game speed is not taken for one that reversed. Each car keeps how far up the pantograph at
    /// each of its ends is, the ends named by the way the train first went
    /// (towards it, away from it), and each rises or folds over
    /// <see cref="ModelMotion.PantographSeconds"/> of game time: under wires
    /// the trailing one rises and the other folds, so every reversal is seen
    /// as one folding and the other rising. A car with a single pantograph
    /// raises it under wires whichever way it goes. Driven by the simulation's
    /// ticks and positions only.
    /// </summary>
    public sealed class TrainPantographs
    {
        float[] m_Toward = Array.Empty<float>();
        float[] m_Away = Array.Empty<float>();
        float[] m_Single = Array.Empty<float>();
        bool m_Seen;
        float m_FrontX, m_FrontZ, m_BackX, m_BackZ;
        ulong m_Tick;

        /// <summary>Whether the train now goes the other way from how it was first seen: its cars in reverse order.</summary>
        public bool Reversed { get; private set; }

        /// <summary>The cars kept.</summary>
        public int Cars => m_Toward.Length;

        /// <summary>The frame it was last updated in, for the view to forget trains no longer drawn; -1 before the first.</summary>
        public int LastFrame = -1;

        /// <summary>
        /// The train's front and back now (x, z), whether it is under wires and the
        /// tick: notes a reversal and moves every pantograph towards where it should be.
        /// A train first seen, or with another number of cars, starts with them where they should be.
        /// </summary>
        public void Update(int cars, float frontX, float frontZ, float backX, float backZ, bool underWire, ulong tick, int ticksPerSecond)
        {
            cars = Math.Max(1, cars);
            bool fresh = !m_Seen || cars != m_Toward.Length;
            if (fresh)
            {
                m_Toward = new float[cars];
                m_Away = new float[cars];
                m_Single = new float[cars];
                Reversed = false;
            }
            else
            {
                float dot = (frontX - backX) * (m_FrontX - m_BackX) + (frontZ - backZ) * (m_FrontZ - m_BackZ);
                if (dot < 0f) Reversed = !Reversed;
            }

            // Under wires the trailing end's pantograph rises: away from the first way while it goes that way.
            bool towardUp = underWire && Reversed, awayUp = underWire && !Reversed;
            float seconds = fresh || tick <= m_Tick || ticksPerSecond <= 0 ? 0f : (tick - m_Tick) / (float)ticksPerSecond;
            for (int i = 0; i < cars; i++)
            {
                if (fresh)
                {
                    m_Toward[i] = towardUp ? 1f : 0f;
                    m_Away[i] = awayUp ? 1f : 0f;
                    m_Single[i] = underWire ? 1f : 0f;
                    continue;
                }

                m_Toward[i] = ModelMotion.PantographStep(m_Toward[i], towardUp, seconds);
                m_Away[i] = ModelMotion.PantographStep(m_Away[i], awayUp, seconds);
                m_Single[i] = ModelMotion.PantographStep(m_Single[i], underWire, seconds);
            }

            m_Seen = true;
            m_FrontX = frontX;
            m_FrontZ = frontZ;
            m_BackX = backX;
            m_BackZ = backZ;
            m_Tick = tick;
        }

        /// <summary>
        /// The pantographs of the car drawn <paramref name="k"/>th from the front, drawn
        /// turned round or not (<paramref name="drawnTurned"/>: its +Z against the way
        /// the train goes): a single one's, the one at its +Z end's and at its -Z end's.
        /// </summary>
        public void Car(int k, bool drawnTurned, out float single, out float plusZ, out float minusZ)
        {
            int cars = m_Toward.Length;
            if (cars == 0)
            {
                single = plusZ = minusZ = 0f;
                return;
            }

            int i = Math.Max(0, Math.Min(cars - 1, Reversed ? cars - 1 - k : k));
            // Its +Z points the first way when it is drawn along the way the train goes now and that is the first way, or both are turned.
            bool plusTowardFirst = drawnTurned == Reversed;
            single = m_Single[i];
            plusZ = plusTowardFirst ? m_Toward[i] : m_Away[i];
            minusZ = plusTowardFirst ? m_Away[i] : m_Toward[i];
        }
    }
}
