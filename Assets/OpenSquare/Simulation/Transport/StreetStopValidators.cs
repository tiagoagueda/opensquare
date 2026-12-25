using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Validators put on a drawn street stop after it was drawn (#1557, <c>SetStreetStopValidatorsCommand</c>): when and for
    /// how much, for undo. Whether the stop has any is <see cref="StreetStopFlags.Validators"/>, drawn with it or added.
    /// Saved by <see cref="StreetStopValidatorsBlock"/>.
    /// </summary>
    public struct StreetStopValidators : IComponentData
    {
        /// <summary>The calendar millisecond they were added.</summary>
        public long AddedMs;

        /// <summary>What the city paid for them, cents.</summary>
        public long PaidCents;
    }

    public static partial class TransportEditor
    {
        /// <summary>The drawn street stop nearest <paramref name="point"/> within <paramref name="radius"/> metres, or Null.</summary>
        public static Entity DrawnStreetStopAt(EntityManager em, float3 point, float radius) =>
            FindFacility(em, point, radius, (e, t) => t.Kind == TransportFacilityKind.BusStop && IsDrawnStreetStop(em, e));

        /// <summary>What validators on a drawn street stop cost, cents: one a berth (<see cref="StreetStopPlan.ValidatorsCents"/>).</summary>
        public static long StreetStopValidatorsCents(EntityManager em, Entity stop) =>
            IsDrawnStreetStop(em, stop) ? StreetStopPlan.ValidatorsCents(em.GetComponentData<StreetStop>(stop).Berths) : 0L;

        /// <summary>Puts validators on a drawn street stop, for <paramref name="paidCents"/>, or takes them off (nothing back). The caller has checked it.</summary>
        public static void SetStreetStopValidators(EntityManager em, Entity stop, bool fitted, long paidCents)
        {
            StreetStop s = em.GetComponentData<StreetStop>(stop);
            if (s.HasValidators == fitted) return;
            if (fitted)
            {
                s.Flags |= StreetStopFlags.Validators;
                TransportFacility f = em.GetComponentData<TransportFacility>(stop);
                f.CostCents += paidCents;
                em.SetComponentData(stop, f);
            }
            else
            {
                s.Flags &= ~StreetStopFlags.Validators;
            }

            em.SetComponentData(stop, s);
            if (em.HasComponent<StreetStopValidators>(stop)) em.RemoveComponent<StreetStopValidators>(stop);
            if (fitted) em.AddComponentData(stop, new StreetStopValidators { AddedMs = CalendarMsNow(em), PaidCents = paidCents });
            Bump(em); // the lines calling are built again with it
        }

        /// <summary>How far behind a berth's front its validator stands, m: by the front doors, clear of the pole or shelter at the stop's front.</summary>
        const float ValidatorBehindFront = 3f;

        /// <summary>Where the validators of a drawn street stop stand, one a berth, in line with its pole; adds none when it has none.</summary>
        public static void StreetStopValidatorPlaces(EntityManager em, Entity stop, System.Collections.Generic.List<(float3 position, float yaw)> places)
        {
            if (!IsDrawnStreetStop(em, stop)) return;
            StreetStop s = em.GetComponentData<StreetStop>(stop);
            if (!s.HasValidators) return;
            TransportFacility f = em.GetComponentData<TransportFacility>(stop);
            Core.Roads.Bezier3 curve = em.GetComponentData<Core.Roads.RoadSegment>(s.Segment).Curve;
            var arc = new Core.Roads.ArcLength(curve);
            float3 beside = curve.Position(curve.ClosestT(f.Position));
            float2 dir = math.normalizesafe(curve.Direction(curve.ClosestT(f.Position)).xz, new float2(1f, 0f));
            float across = math.dot(f.Position.xz - beside.xz, new float2(dir.y, -dir.x));
            int berths = math.max(1, (int)s.Berths);
            float each = s.Length / berths, back = math.min(ValidatorBehindFront, each * 0.5f);
            for (int i = 0; i < berths; i++)
            {
                float behind = i * each + back;
                float t = arc.TAt(math.clamp(s.Runs < 0 ? s.From + behind : s.To - behind, 0f, arc.Length));
                float3 on = curve.Position(t);
                float2 d = math.normalizesafe(curve.Direction(t).xz, dir);
                float2 xz = on.xz + new float2(d.y, -d.x) * across;
                places.Add((new float3(xz.x, f.Position.y + on.y - beside.y, xz.y), f.Yaw));
            }
        }

        /// <summary>Takes back validators added at <paramref name="stop"/> (undo): off, and out of the stop's price.</summary>
        public static void UndoStreetStopValidators(EntityManager em, Entity stop)
        {
            long paid = em.GetComponentData<StreetStopValidators>(stop).PaidCents;
            TransportFacility f = em.GetComponentData<TransportFacility>(stop);
            f.CostCents = math.max(0L, f.CostCents - paid);
            em.SetComponentData(stop, f);
            SetStreetStopValidators(em, stop, false, 0L);
        }
    }

    /// <summary>
    /// Validators added to a drawn street stop (#1557, <see cref="StreetStopValidators"/>) in the save: block
    /// <c>street-stops.validators</c> of its record in <c>transport.street-stops</c>, version 1: when they were added
    /// (calendar ms) and what was paid (cents). The stop's flags say whether it has validators; one drawn with them has no block.
    /// </summary>
    [StationSaveBlock]
    public sealed class StreetStopValidatorsBlock : StationSaveBlock
    {
        public override StationRecord Record => StationRecord.StreetStop;
        public override string Key => "street-stops.validators";
        public override int Version => 1;

        public override bool Has(EntityManager em, Entity entity) => em.HasComponent<StreetStopValidators>(entity);

        public override void Write(SaveWriter w, Entity entity)
        {
            StreetStopValidators v = w.EntityManager.GetComponentData<StreetStopValidators>(entity);
            w.Out.Write(v.AddedMs);
            w.Out.Write(v.PaidCents);
        }

        public override void Read(SaveReader r, Entity entity, int version)
        {
            EntityManager em = r.EntityManager;
            var v = new StreetStopValidators { AddedMs = r.In.ReadInt64(), PaidCents = math.max(0L, r.In.ReadInt64()) };
            if (em.HasComponent<StreetStopValidators>(entity)) em.SetComponentData(entity, v);
            else em.AddComponentData(entity, v);
        }
    }
}
