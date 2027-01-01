using System;
using System.IO;
using OpenSquare.Core.Saving;

namespace OpenSquare.Core.Transport
{
    /// <summary>
    /// Which loads by road are drawn (issues #1694 and #1949; docs/design/TRAFFIC.md, "A vehicle stands for several"). An hour
    /// of play has all the loads of a day, a month or more, so only one real vehicle in several drives. For each kind of
    /// vehicle those left out are summed, and the next one drawn stands for them too: what the drawn stand for and the sum
    /// make up the real vehicles exactly, whatever the pace was. The order of dispatch decides, so every machine draws the same.
    /// </summary>
    public sealed class RoadSampling
    {
        const int Kinds = (int)DeliveryVehicle.Motorcycle + 1;

        readonly long[] m_Undrawn = new long[Kinds];

        /// <summary>Real vehicles of a kind that no vehicle drawn stands for yet.</summary>
        public long Undrawn(DeliveryVehicle kind) => m_Undrawn[(int)kind];

        /// <summary>
        /// How many real vehicles the next of a kind stands for when one in <paramref name="realPerDrawn"/> is drawn: itself and
        /// those left out before it; 0 when it is left out itself. Counted by <see cref="Count"/> once it is on its way.
        /// </summary>
        public int StandsFor(DeliveryVehicle kind, int realPerDrawn)
        {
            long sum = m_Undrawn[(int)kind] + 1;
            return sum >= realPerDrawn ? (int)Math.Min(int.MaxValue, sum) : 0;
        }

        /// <summary>One of a kind set off, for as many as <see cref="StandsFor"/> said: 0, and it is added to those left out.</summary>
        public void Count(DeliveryVehicle kind, int standsFor) =>
            m_Undrawn[(int)kind] = standsFor > 0 ? Math.Max(0, m_Undrawn[(int)kind] + 1 - standsFor) : m_Undrawn[(int)kind] + 1;

        public void Clear() => Array.Clear(m_Undrawn, 0, Kinds);

        public void Write(BinaryWriter w)
        {
            w.Write(Kinds);
            foreach (long sum in m_Undrawn) w.Write(sum);
        }

        public void Read(BinaryReader r)
        {
            Clear();
            int kinds = BoundedRead.Count(r, 8, Kinds, "the kinds of delivery vehicle");
            for (int i = 0; i < kinds; i++) m_Undrawn[i] = Math.Max(0, r.ReadInt64());
        }
    }
}
