using System.Collections.Generic;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Stations
{
    /// <summary>
    /// A segment of track taken up to be laid again (#1545, #1553): what it carried besides its cross-section, as a split
    /// keeps it (<see cref="RoadNetworkEditor"/>): the speed restriction, its name and street, what is stopped at its ends,
    /// its lane controls, when it was built and what was paid for it, the drawn platforms and street stops on it, and its freight role and loading places (#1363). An island's track moved
    /// apart, and the pieces of an earlier move joined into one segment again, are given it back
    /// (<see cref="GiveTo"/>).
    /// </summary>
    public sealed class TakenTrack
    {
        /// <summary>An end of the new track this near an end of the old one is the same end, m.</summary>
        const float SameEnd = 1f;

        public Bezier3 Curve { get; private set; }
        public CrossSection Section { get; private set; }
        public RoadVerticalMode Mode { get; private set; }

        float m_RestrictedKmh;
        string m_Name;
        uint m_Street;
        RoadModalFilter m_Filter;
        List<LaneControlEntry> m_Controls;
        long m_PaidCents;
        long m_BuiltMs = -1L;   // calendar ms; -1 when not known
        List<StationEditor.Taken> m_Platforms;
        List<TransportEditor.TakenStreetStop> m_Stops;
        Freight.FreightTaken m_Freight;   // null when it had neither a role nor a loading place
        string m_Company;   // the operator that owns it (#1414), or null

        /// <summary>Takes note of <paramref name="segment"/> and takes it up, its platforms and stops kept off it meanwhile.</summary>
        public static TakenTrack TakeUp(EntityManager em, Entity segment)
        {
            RoadSegment s = em.GetComponentData<RoadSegment>(segment);
            CrossSection section = SegmentCrossSection.Read(em, segment);
            var taken = new TakenTrack
            {
                Curve = s.Curve,
                Section = section,
                Mode = s.Vertical,
                m_RestrictedKmh = TrackRestrictions.OfKmh(section),
                m_Name = StreetNameEditor.Get(em, segment),
                m_Street = StreetEditor.StreetOf(em, segment),
                m_Filter = em.HasComponent<RoadModalFilter>(segment) ? em.GetComponentData<RoadModalFilter>(segment) : default,
                m_Controls = LaneControlEditor.Get(em, segment),
                m_PaidCents = em.HasComponent<RoadBuilt>(segment) ? em.GetComponentData<RoadBuilt>(segment).PaidFor(s.Length) : 0L,
                m_BuiltMs = em.HasComponent<RoadBuilt>(segment) ? em.GetComponentData<RoadBuilt>(segment).CalendarMs : -1L,
                m_Platforms = StationEditor.TakeFrom(em, segment),
                m_Stops = TransportEditor.TakeStreetStops(em, segment),
                m_Freight = Freight.FreightEditor.TakeFrom(em, segment),
                m_Company = InfrastructureOwners.OwnerOf(em, segment),
            };
            RoadNetworkEditor.Bulldoze(em, segment);
            return taken;
        }

        /// <summary>
        /// Gives <paramref name="laid"/> (the segments laid in their place) what the pieces <paramref name="taken"/> up had:
        /// each its nearest piece's name, street and lane controls, the filters at the ends that are still there, the
        /// platforms and stops, and what was paid shared by length. A segment laid over several pieces gets the lowest of
        /// their speed restrictions, so nothing runs faster than the player let it; <see cref="SignAgain"/> puts each stretch's
        /// own back once the track is cut again.
        /// </summary>
        public static void GiveTo(EntityManager em, IReadOnlyList<TakenTrack> taken, IReadOnlyList<Entity> laid)
        {
            var now = new List<Entity>();
            float metres = 0f;
            foreach (Entity e in laid)
            {
                if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<RoadSegment>(e)) continue;
                now.Add(e);
                metres += em.GetComponentData<RoadSegment>(e).Length;
            }

            if (now.Count == 0 || taken.Count == 0)
            {
                foreach (TakenTrack t in taken) t.PutBack(em, now);
                return;
            }

            long paid = 0, oldest = long.MaxValue;
            bool known = true, dated = true;
            foreach (TakenTrack t in taken)
            {
                known &= t.m_PaidCents >= 0;
                paid += math.max(0L, t.m_PaidCents);
                dated &= t.m_BuiltMs >= 0;
                oldest = math.min(oldest, t.m_BuiltMs);
            }

            var signs = new List<(Entity segment, float kmh)>();
            foreach (Entity e in now)
            {
                RoadSegment s = em.GetComponentData<RoadSegment>(e);
                TakenTrack nearest = NearestTo(taken, s.Curve.Position(0.5f));
                string name = nearest.m_Name;
                uint street = nearest.m_Street;
                foreach (TakenTrack t in taken)
                {
                    if (string.IsNullOrEmpty(name)) name = t.m_Name;
                    if (street == 0) street = t.m_Street;
                }

                StreetNameEditor.Carry(em, name, street, e);
                nearest.GiveRole(em, e);
                InfrastructureOwners.Carry(em, nearest.m_Company, e);
                CrossSection section = SegmentCrossSection.Read(em, e);
                bool same = math.dot(s.Curve.Direction(0.5f).xz, nearest.Curve.Direction(nearest.Curve.ClosestT(s.Curve.Position(0.5f))).xz) >= 0f;
                if (nearest.m_Controls != null && nearest.m_Controls.Count > 0 && same && section?.Lanes.Count == nearest.Section?.Lanes.Count)
                {
                    LaneControlEditor.Write(em, e, new List<LaneControlEntry>(nearest.m_Controls));
                }

                var filter = new RoadModalFilter { AtStart = FilterAt(taken, s.Curve.A), AtEnd = FilterAt(taken, s.Curve.D) };
                if (filter.AtStart != VehicleMask.None || filter.AtEnd != VehicleMask.None) ModalFilterEditor.Write(em, e, filter);

                // As old as the track it came from (as a split's pieces): laid again, old track must not be refunded as new.
                if (!dated) em.RemoveComponent<RoadBuilt>(e);
                else em.AddComponentData(e, new RoadBuilt { CalendarMs = oldest, PaidCents = known ? paid : -1L, PaidMetres = known ? metres : 0f });

                float kmh = 0f;
                foreach (TakenTrack t in taken)
                {
                    if (Covers(s.Curve, t.Curve)) kmh = TrackSplit.Lower(kmh, t.m_RestrictedKmh);
                }

                if (kmh > 0f && !TrackRestrictions.Same(kmh, TrackRestrictions.OfKmh(section))) signs.Add((e, kmh));
            }

            if (signs.Count > 0) RoadNetworkEditor.SetTrackRestrictions(em, signs);
            foreach (TakenTrack t in taken) t.PutBack(em, now);
        }

        /// <summary>
        /// Signs each of <paramref name="segments"/> as the piece of <paramref name="taken"/> it now stands nearest was: the
        /// track laid back in one segment was signed all along at its lowest restriction, then cut again for the island. Its
        /// freight role comes back the same way.
        /// </summary>
        public static void SignAgain(EntityManager em, IReadOnlyList<TakenTrack> taken, IReadOnlyList<Entity> segments)
        {
            if (taken.Count == 0) return;
            var signs = new List<(Entity segment, float kmh)>();
            foreach (Entity e in segments)
            {
                if (e == Entity.Null || !em.Exists(e) || !em.HasComponent<RoadSegment>(e)) continue;
                TakenTrack nearest = NearestTo(taken, em.GetComponentData<RoadSegment>(e).Curve.Position(0.5f));
                nearest.GiveRole(em, e);
                float kmh = nearest.m_RestrictedKmh;
                if (!TrackRestrictions.Same(kmh, TrackRestrictions.OfKmh(SegmentCrossSection.Read(em, e)))) signs.Add((e, kmh));
            }

            if (signs.Count > 0) RoadNetworkEditor.SetTrackRestrictions(em, signs);
        }

        void PutBack(EntityManager em, IReadOnlyList<Entity> laid)
        {
            StationEditor.CarryOverTo(em, m_Platforms, Curve, laid);
            TransportEditor.CarryOverStreetStops(em, m_Stops, Curve, Section, laid);
            Freight.FreightEditor.CarryOverTo(em, m_Freight, Curve, laid);
        }

        /// <summary>Gives a segment this piece's freight role, or none, unless a loading place beside it needs the one it has.</summary>
        void GiveRole(EntityManager em, Entity segment)
        {
            FreightTrackRole role = m_Freight?.Role ?? FreightTrackRole.None;
            if (role == Freight.FreightQueries.RoleOf(em, segment) || Freight.FreightQueries.PlacesNeed(em, segment, role) != null) return;
            Freight.FreightEditor.PutRole(em, segment, role, m_Freight?.RoleFrom ?? 0);
            Freight.FreightQueries.Changed();
        }

        /// <summary>Whether a piece's middle lies along the new track, not beyond its ends.</summary>
        static bool Covers(in Bezier3 laid, in Bezier3 piece)
        {
            float t = laid.ClosestT(piece.Position(0.5f), 64);
            return t > 1e-3f && t < 1f - 1e-3f || Along(piece, laid.Position(0.5f));
        }

        static bool Along(in Bezier3 piece, float3 p)
        {
            float t = piece.ClosestT(p, 64);
            return t > 1e-3f && t < 1f - 1e-3f;
        }

        static TakenTrack NearestTo(IReadOnlyList<TakenTrack> taken, float3 p)
        {
            TakenTrack best = taken[0];
            float nearest = float.PositiveInfinity;
            foreach (TakenTrack t in taken)
            {
                float d = t.Curve.DistanceXZ(p);
                if (d >= nearest) continue;
                nearest = d;
                best = t;
            }

            return best;
        }

        /// <summary>What was stopped at an end of a piece standing at <paramref name="p"/>.</summary>
        static VehicleMask FilterAt(IReadOnlyList<TakenTrack> taken, float3 p)
        {
            VehicleMask stopped = VehicleMask.None;
            foreach (TakenTrack t in taken)
            {
                if (math.distance(t.Curve.A.xz, p.xz) <= SameEnd) stopped |= t.m_Filter.AtStart;
                if (math.distance(t.Curve.D.xz, p.xz) <= SameEnd) stopped |= t.m_Filter.AtEnd;
            }

            return stopped;
        }
    }
}
