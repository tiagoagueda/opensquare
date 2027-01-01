using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Services
{
    /// <summary>
    /// The parks, sports grounds, libraries and other places with the
    /// <c>leisure</c> effect that people's outings go to (issue #1863), made
    /// each morning when the households plan their day. <see cref="TryPick"/>
    /// chooses one for an outing much as <see cref="TripVenues"/> chooses a
    /// shop: among the open, staffed ones that reach the home, the nearest,
    /// but less so the less they offer and the busier they already are today,
    /// with a small spread by person. Every building's reach is the one
    /// coverage uses. Integer scores, places in id order, so the same outings
    /// in the same order always pick the same places. Not saved: the day's
    /// picks are saved in the trips themselves.
    /// </summary>
    public sealed class LeisurePlaces
    {
        /// <summary>How much farther a place weighs for each leisure point it falls short of 100, metres: a town park (70) is worth 600 m more of walk than a playground (30).</summary>
        public const int MetresPerPoint = 15;

        /// <summary>Outings a day per 100 residents a place has room for: about a third of them go out on a day off.</summary>
        public const int OutingsPer100Places = 35;

        struct Place
        {
            public ServicePoint Point;
            public ServiceType Type;
            public int Points;
            public int CapacityPerDay;
            public int Visits;
        }

        readonly IServiceReach m_Reach;
        readonly Place[] m_Places;

        LeisurePlaces(IServiceReach reach, Place[] places)
        {
            m_Reach = reach;
            m_Places = places;
        }

        public int Count => m_Places.Length;

        /// <summary>The places of a city's coverage now; none without one.</summary>
        public static LeisurePlaces From(ServiceCoverageMap map)
        {
            var places = new List<Place>();
            if (map == null) return new LeisurePlaces(StraightLineReach.Instance, places.ToArray());
            foreach (ServicePoint p in map.Points)
            {
                ServiceType type = map.Registry.Find(p.TypeKey);
                if (!p.Open || p.StaffingBp <= 0 || type == null || type.Capacity <= 0) continue;
                long staffing = Math.Min(EconomyMath.BasisPoints, p.StaffingBp);
                int points = (int)EconomyMath.MulDiv(type.PointsOf(ServiceEffects.Leisure), staffing, EconomyMath.BasisPoints);
                if (points <= 0) continue;
                long room = EconomyMath.MulDiv(ServiceGrowth.Of(type, p.Wings).Capacity, staffing, EconomyMath.BasisPoints);
                places.Add(new Place
                {
                    Point = p, Type = type, Points = points,
                    CapacityPerDay = (int)Math.Max(TripVenues.MinCapacity, Math.Min(int.MaxValue, room * OutingsPer100Places / 100)),
                });
            }

            return new LeisurePlaces(map.Reach, places.ToArray());
        }

        /// <summary>Weighted outings picked today for a building.</summary>
        public int VisitsTo(int buildingId)
        {
            foreach (Place p in m_Places)
            {
                if (p.Point.Id == buildingId) return p.Visits;
            }

            return 0;
        }

        /// <summary>
        /// The place for an outing from a home at (x, z), counting the visit by
        /// <paramref name="weight"/>. False when none in reach takes anyone
        /// else today (twice its outings a day, as a shop).
        /// </summary>
        public bool TryPick(float x, float z, ulong personKey, uint seed, int weight, out ServicePoint place)
        {
            int best = -1;
            long bestScore = long.MaxValue;
            for (int i = 0; i < m_Places.Length; i++)
            {
                ref Place p = ref m_Places[i];
                if (p.Visits >= 2L * p.CapacityPerDay) continue;
                double dx = x - (double)p.Point.X, dz = z - (double)p.Point.Z;
                long score = (long)Math.Round(Math.Sqrt(dx * dx + dz * dz)) + (long)MetresPerPoint * (100 - p.Points)
                    + TripVenues.BusyPenaltyMetres * p.Visits / p.CapacityPerDay + TripVenues.Spread(seed, personKey, p.Point.Id);
                // The reach is the dear question: only asked of a place that would win.
                if (score >= bestScore || !m_Reach.TryReach(p.Type, p.Point, x, z, out _, out _)) continue;
                best = i;
                bestScore = score;
            }

            place = default;
            if (best < 0) return false;
            m_Places[best].Visits += Math.Max(1, weight);
            place = m_Places[best].Point;
            return true;
        }
    }
}
