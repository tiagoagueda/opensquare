using System.Collections.Generic;
using OpenSquare.Core.Services;
using Unity.Entities;

namespace OpenSquare.Core.Goals
{
    /// <summary>
    /// The served shares (<see cref="ServedShares"/>) as worked out at the
    /// last monthly assignment of the services, in the order of
    /// <see cref="ServedShares.Stats"/>, basis points. Kept on one entity of
    /// the world and saved with the challenges (<c>goals.challenges</c>), so a
    /// loaded game reads the same figures as the game that saved it until the
    /// next assignment. A save without them is worked out again on the first
    /// tick (<see cref="Known"/> false until then).
    /// </summary>
    public sealed class ServedShareState : IComponentData
    {
        public readonly int[] Bp = new int[ServedShares.Stats.Count];

        /// <summary>False until the figures are worked out or loaded.</summary>
        public bool Known;

        /// <summary>This world's state, made on first use.</summary>
        public static ServedShareState Of(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(ServedShareState));
            if (!q.IsEmpty) return em.GetComponentData<ServedShareState>(q.GetSingletonEntity());
            Entity e = em.CreateEntity();
            em.SetName(e, "ServedShares"); // i18n-ignore: entity name for the debugger
            var state = new ServedShareState();
            em.AddComponentData(e, state);
            return state;
        }

        /// <summary>This world's state, or null before it is made (readers outside the simulation never make it).</summary>
        public static ServedShareState Find(EntityManager em)
        {
            using EntityQuery q = em.CreateEntityQuery(typeof(ServedShareState));
            return q.IsEmpty ? null : em.GetComponentData<ServedShareState>(q.GetSingletonEntity());
        }

        /// <summary>Works the figures out from an assignment and the homes it was made for.</summary>
        public void Remember(ServiceCoverageMap map, IReadOnlyList<ServiceSite> sites)
        {
            for (int i = 0; i < Bp.Length; i++) Bp[i] = ServedShares.ShareBp(map, sites, ServedShares.Stats[i].category);
            Known = true;
        }

        /// <summary>The figure of one statistic, 0 when it is not one of these or not known yet.</summary>
        public int Read(string stat)
        {
            if (!Known) return 0;
            for (int i = 0; i < Bp.Length; i++)
            {
                if (ServedShares.Stats[i].stat == stat) return Bp[i];
            }

            return 0;
        }
    }
}
