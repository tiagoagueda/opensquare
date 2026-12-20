using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Roads;
using OpenSquare.Simulation.Roads;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>
    /// The end of the streets' stage (#1238): the ground under the motorways where they are drawn, graded a few stretches a
    /// batch once the last street stands (<see cref="GradeDrawnBedsCommand"/>), so the game does not stop for all of them.
    /// </summary>
    public sealed partial class CityImport
    {
        /// <summary>Stretches in the first batch, the fewest and the most.</summary>
        public const int FirstBedBatch = 10, LeastBedBatch = 2, MostBedBatch = 200;

        // The stretches to grade, worked out once the streets stand; null before that.
        List<RoadNetworkEditor.DrawnStrip> m_Beds;
        bool m_BedsSent;
        int m_BedBatch = FirstBedBatch;

        /// <summary>Sends the next stretches, or an empty last batch when there are none, as that ends the import's hold; false once all are sent.</summary>
        bool NextBeds()
        {
            if (m_BedsSent || m_Pieces.Count == 0) return false;
            if (m_Beds == null)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                long clock = ImportPhases.Start();
                m_Beds = world != null && world.IsCreated ? RoadNetworkEditor.PlanDrawnBeds(world.EntityManager) : new List<RoadNetworkEditor.DrawnStrip>();
                ImportPhases.Stop("import: beds planned where the roads are drawn", clock);
                m_Next = 0;
            }

            int count = Math.Min(m_BedBatch, m_Beds.Count - m_Next);
            List<RoadNetworkEditor.DrawnStrip> batch = m_Beds.GetRange(m_Next, count);
            m_Next += count;
            m_BedsSent = m_Next >= m_Beds.Count;
            // Those beside them travel too, but not twice.
            var sent = new HashSet<RoadNetworkEditor.DrawnStrip>(batch);
            List<RoadNetworkEditor.DrawnStrip> beside = RoadNetworkEditor.DrawnBeside(m_Beds, batch);
            beside.RemoveAll(sent.Contains);
            Send(new GradeDrawnBedsCommand(batch, beside, moreToCome: !m_BedsSent), 0);
            return true;
        }

        void BedsApplied(GradeDrawnBedsCommand beds, float frame)
        {
            m_BedBatch = ImportBatches.Next(m_BedBatch, beds.ApplySeconds > 0 ? beds.ApplySeconds : frame,
                ImportBatches.BudgetFor(frame, beds.ApplySeconds), LeastBedBatch, MostBedBatch);
            if (Last != null) Last.StreetSeconds += beds.ApplySeconds;
        }
    }
}
