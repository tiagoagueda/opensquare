using System;
using System.Collections.Generic;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Utilities
{
    /// <summary>
    /// What relaying the roads, tracks and poles that go along costs (issue
    /// #1808, <see cref="GroundRelay"/>), worked out from the same move
    /// <see cref="Follow"/> carries out: before the works for a preview, and
    /// again as they are done.
    /// </summary>
    public static partial class StandingOnGround
    {
        public sealed partial class Asked
        {
            /// <summary>The price of relaying what goes along, cents; 0 when refused, and with the cheat that makes moving earth free.</summary>
            /// <param name="work">What the same works moved before, added to here; null for works done at once.</param>
            /// <param name="times">How many such steps, for a price by the second.</param>
            /// <param name="without">For works done after others have cleared their ground: the roads, lines and facilities that are gone by then; what refuses them now is taken to be gone too. Null for works done now.</param>
            public long RelayCents(EntityManager em, RelayWork work = null, float times = 1f, HashSet<Entity> without = null) =>
                without == null && !Verdict.Allowed || Moved == null || Moved.None || Terraformer.Price(1.0, TerraformContext.Game) == 0.0
                    ? 0
                    : Relay(em, Standing, Moved, work ?? new RelayWork(), times, without);
        }

        static long Relay(EntityManager em, GroundStanding standing, MovedGround moved, RelayWork work, float times, HashSet<Entity> without)
        {
            long cents = 0; // each thing in whole cents: the sum is the same in whatever order they come
            foreach (RoadOnGround r in standing.Roads)
            {
                if (r.Fixed || r.Stood || !(r.Owner is Entity e) || !em.Exists(e) || without != null && without.Contains(e)) continue;
                cents += RelayRoad(em, r, e, moved, work, times);
            }

            var supports = new Dictionary<Entity, double>(); // each point's dearest overhead line
            float4 area = Bounds(moved);
            using (EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityLine>()))
            using (NativeArray<Entity> lines = q.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in lines)
                {
                    if (without != null && without.Contains(e)) continue;
                    UtilityLine line = em.GetComponentData<UtilityLine>(e);
                    if (!em.HasComponent<UtilityPoint>(line.A) || !em.HasComponent<UtilityPoint>(line.B)) continue;
                    float2 a = em.GetComponentData<UtilityPoint>(line.A).Position.xz, b = em.GetComponentData<UtilityPoint>(line.B).Position.xz;
                    if (math.any(math.max(a, b) < area.xy) || math.any(math.min(a, b) > area.zw)) continue;
                    LineType type = UtilityCatalog.Line(line.Type.ToString());
                    double full = GroundRelay.SupportCents(type);
                    if (full <= 0.0) continue;
                    foreach (Entity end in new[] { line.A, line.B }) supports[end] = Math.Max(full, supports.TryGetValue(end, out double other) ? other : 0.0);
                    int between = GroundRelay.SupportsBetween(type, math.distance(a, b));
                    if (between == 0) continue;
                    ulong id = IdOf(em, e);
                    between = work.PartsOf(id, between);
                    for (int k = 0; k < between; k++)
                    {
                        float2 at = math.lerp(a, b, (k + 1f) / (between + 1f));
                        cents += Whole(work.Move(id, k, between, moved.At(at.x, at.y) * times, full));
                    }
                }
            }

            foreach (KeyValuePair<Entity, double> support in supports)
            {
                UtilityPoint p = em.GetComponentData<UtilityPoint>(support.Key);
                if (p.Facility != Entity.Null && em.Exists(p.Facility) && (without == null || !without.Contains(p.Facility))) continue; // its facility's ground stays
                cents += Whole(work.Move(IdOf(em, support.Key), 0, 1, moved.At(p.Position.x, p.Position.z) * times, support.Value));
            }

            return cents;
        }

        static long RelayRoad(EntityManager em, RoadOnGround r, Entity e, MovedGround moved, RelayWork work, float times)
        {
            int last = r.Xs.Length - 1;
            bool any = false;
            float length = 0f;
            for (int k = 0; k <= last; k++)
            {
                any |= math.abs(GroundStanding.RoadMove(r, k, moved)) > GroundStanding.MovesM;
                if (k > 0) length += math.distance(new float2(r.Xs[k - 1], r.Zs[k - 1]), new float2(r.Xs[k], r.Zs[k]));
            }

            if (!any) return 0;
            ulong id = IdOf(em, e);
            int parts = work.PartsOf(id, (int)math.round(length / GroundRelay.PartM));
            double full = GroundRelay.CentsPerMetre(SegmentCrossSection.Read(em, e)) * length / parts, sum = 0.0;
            for (int p = 0; p < parts; p++)
            {
                float at = (p + 0.5f) / parts * last;
                int k = math.min(last - 1, (int)at);
                float step = math.lerp(GroundStanding.RoadMove(r, k, moved), GroundStanding.RoadMove(r, k + 1, moved), at - k);
                sum += work.Move(id, p, parts, step * times, full);
            }

            return Whole(sum);
        }

        static long Whole(double cents) => (long)Math.Round(cents);

        // Everything built has a number; the other only tells apart what a test made without one.
        static ulong IdOf(EntityManager em, Entity e) => PersistentIds.Of(em, e) is ulong id && id != 0 ? id : 1UL << 63 | (uint)e.Index;
    }
}
