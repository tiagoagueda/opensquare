using System;
using System.Collections.Generic;
using OpenSquare.Core.Zoning;

namespace OpenSquare.Core.Services
{
    /// <summary>
    /// Which services homes have (issue #660): for each need of
    /// <see cref="HomeStandards"/> that a public service meets, whether a
    /// building of that kind serves a place. One the month's assignment gave the
    /// homes counts; so does an open one in reach with room left, so homes with
    /// no children are not told they lack a school, and a school just built
    /// counts at once.
    /// </summary>
    public sealed class HomeServices
    {
        /// <summary>The needs a public service meets.</summary>
        public const HomeNeeds Answered = HomeNeeds.School | HomeNeeds.Healthcare | HomeNeeds.Park | HomeNeeds.HigherSchool;

        /// <summary>The buildings that meet one need.</summary>
        sealed class Kind
        {
            public HomeNeeds Need;
            public readonly HashSet<int> Ids = new HashSet<int>();
            public readonly List<string> Categories = new List<string>();
            public readonly List<(ServiceType Type, ServicePoint Point)> WithRoom = new List<(ServiceType Type, ServicePoint Point)>();
        }

        readonly ServiceCoverageMap m_Map;
        readonly List<Kind> m_Kinds = new List<Kind>();

        public HomeServices(ServiceCoverageMap map)
        {
            m_Map = map;
            if (map == null) return;
            foreach (HomeNeeds need in HomeStandards.Each(Answered))
            {
                var kind = new Kind { Need = need };
                foreach (ServicePoint p in map.Points)
                {
                    ServiceType type = map.Registry.Find(p.TypeKey);
                    if (!p.Open || !Meets(type, need)) continue;
                    kind.Ids.Add(p.Id);
                    if (!kind.Categories.Contains(type.CategoryId)) kind.Categories.Add(type.CategoryId);
                    ServiceType grown = ServiceGrowth.Of(type, p.Wings);
                    long room = (long)grown.Capacity * Math.Max(0, Math.Min(10_000, p.StaffingBp)) / 10_000;
                    if (map.Load(p.Id) < room) kind.WithRoom.Add((type, p));
                }

                m_Kinds.Add(kind);
            }
        }

        /// <summary>Whether a service of this type meets a need of homes.</summary>
        public static bool Meets(ServiceType type, HomeNeeds need)
        {
            if (type == null) return false;
            switch (need)
            {
                case HomeNeeds.School: return type.Has(ServiceEffects.School) && Schooling.Serves(type.Demand, SchoolLevel.Primary);
                case HomeNeeds.HigherSchool:
                    return (type.Has(ServiceEffects.School) && Schooling.Serves(type.Demand, SchoolLevel.Secondary))
                        || (type.Has(ServiceEffects.University) && Schooling.Serves(type.Demand, SchoolLevel.University));
                case HomeNeeds.Healthcare: return type.Has(ServiceEffects.Healthcare);
                case HomeNeeds.Park: return type.Has(ServiceEffects.Leisure) || type.PointsOf(ServiceEffects.GreenSpace) > 0;
                default: return false;
            }
        }

        /// <summary>The needs of <see cref="Answered"/> met at a place.</summary>
        public HomeNeeds At(float x, float z)
        {
            HomeNeeds met = HomeNeeds.None;
            foreach (Kind kind in m_Kinds)
            {
                if (Serves(kind, x, z)) met |= kind.Need;
            }

            return met;
        }

        bool Serves(Kind kind, float x, float z)
        {
            foreach (string category in kind.Categories)
            {
                if (kind.Ids.Contains(m_Map.ServedBy(x, z, category))) return true;
            }

            foreach ((ServiceType type, ServicePoint point) in kind.WithRoom)
            {
                if (m_Map.Reach.TryReach(type, point, x, z, out _, out _)) return true;
            }

            return false;
        }
    }
}
