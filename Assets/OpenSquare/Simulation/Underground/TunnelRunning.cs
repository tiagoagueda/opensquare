using OpenSquare.Core.Underground;
using Unity.Entities;

namespace OpenSquare.Simulation.Underground
{
    /// <summary>
    /// What running a tunnel adds to how it was built (#1679), beside <see cref="RoadTunnel"/> on the segments that have
    /// any: the power it draws beyond its lights and fans, and the works on its entrances and fittings. Saved in
    /// <c>core.tunnel-running</c>.
    /// </summary>
    public struct TunnelRunning : IComponentData
    {
        /// <summary>Mean power drawn beyond <see cref="RoadTunnel.LoadKw"/>, kW: trains' extra drag, cooling, a tube's pumps. Worked out each day.</summary>
        public float ExtraKw;

        /// <summary>It gets hot: long and busy, without cooling. Worked out each month.</summary>
        public bool Hot;

        /// <summary>Works on the entrance at the start and at the end: the calendar time they are done (0 for none), and what is built.</summary>
        public long StartUntilMs, EndUntilMs;
        public TunnelPortalKind StartKind, EndKind;
        public float StartHood, EndHood;

        /// <summary>Ducts or cooling being fitted: when done (0 for none), and which.</summary>
        public long FittingsUntilMs;
        public TunnelFittings Fittings;

        // ---- core.tunnel-mouths (#1763) ------------------------------------

        /// <summary>
        /// How the line comes to the mouth at the start and at the end, as built: <see cref="MouthApproach.Straight"/> for one straight in the
        /// hillside; <see cref="MouthApproach.Auto"/> for one in a cutting, as every mouth was before there was a choice, and where nothing opens.
        /// Saved in a section of its own (<see cref="TunnelMouthsSaveSection"/>).
        /// </summary>
        public MouthApproach ApproachStart, ApproachEnd;

        /// <summary>Works that change it to the other kind at the start and at the end: the calendar time they are done; 0 for none.</summary>
        public long ApproachStartUntilMs, ApproachEndUntilMs;

        /// <summary>What was paid for those works, cents: given back when they end without the change being made.</summary>
        public long ApproachStartPaidCents, ApproachEndPaidCents;

        public readonly bool Empty => ExtraKw == 0f && !Hot && StartUntilMs == 0 && EndUntilMs == 0 && FittingsUntilMs == 0 && !HasMouths;

        /// <summary>Whether it says anything of the mouths' approaches.</summary>
        public readonly bool HasMouths => ApproachStart != MouthApproach.Auto || ApproachEnd != MouthApproach.Auto || ApproachStartUntilMs != 0 || ApproachEndUntilMs != 0;

        /// <summary>Shares it between the two pieces its segment was cut into: power by length, each entrance's works with its end.</summary>
        public readonly void Split(EntityManager em, float leftLength, float rightLength, Entity left, Entity right)
        {
            if (Empty) return;
            float share = leftLength + rightLength > 1e-3f ? leftLength / (leftLength + rightLength) : 0.5f;
            TunnelRunning a = this, b = this;
            a.ExtraKw = ExtraKw * share;
            b.ExtraKw = ExtraKw - a.ExtraKw;
            (a.EndUntilMs, a.EndKind, a.EndHood) = (0, TunnelPortalKind.Auto, 0f);
            (b.StartUntilMs, b.StartKind, b.StartHood) = (0, TunnelPortalKind.Auto, 0f);
            (a.ApproachEnd, a.ApproachEndUntilMs, a.ApproachEndPaidCents) = (MouthApproach.Auto, 0, 0);
            (b.ApproachStart, b.ApproachStartUntilMs, b.ApproachStartPaidCents) = (MouthApproach.Auto, 0, 0);
            Put(em, left, a);
            Put(em, right, b);
        }

        public static TunnelRunning Of(EntityManager em, Entity segment) =>
            em.HasComponent<TunnelRunning>(segment) ? em.GetComponentData<TunnelRunning>(segment) : default;

        /// <summary>Sets it on a segment, or takes it off when it says nothing.</summary>
        public static void Put(EntityManager em, Entity segment, in TunnelRunning running)
        {
            bool has = em.HasComponent<TunnelRunning>(segment);
            if (running.Empty)
            {
                if (has) em.RemoveComponent<TunnelRunning>(segment);
            }
            else if (has) em.SetComponentData(segment, running);
            else em.AddComponentData(segment, running);
        }
    }
}
