using System;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Politics
{
    /// <summary>One area's say on a proposal (issue #757), in electors.</summary>
    public sealed class ConsultationArea
    {
        /// <summary>The district it is, or 0.</summary>
        public int District;

        /// <summary>The district's name (the players', not translated); empty for the land outside every district and for a ring.</summary>
        public string Name = string.Empty;

        /// <summary>A ring around the proposal (or the town's middle): its distances in metres; <see cref="ToM"/> is 0 for "and beyond", and both are 0 for an area that is no ring.</summary>
        public int FromM, ToM;

        public bool IsRing => FromM > 0 || ToM > 0;

        public long For, Against, Undecided;

        public long Electors => For + Against + Undecided;

        /// <summary>Those for less those against, as a share of its electors, -10 000 to 10 000.</summary>
        public int NetBp => Electors == 0 ? 0 : (int)((For - Against) * 10_000 / Electors);

        /// <summary>A share of its electors, 0 to 10 000.</summary>
        public int ShareBp(long electors) => Electors == 0 ? 0 : (int)(electors * 10_000 / Electors);

        internal void Add(int stance, int electors)
        {
            if (stance > PoliticsWorld.StanceThreshold) For += electors;
            else if (stance < -PoliticsWorld.StanceThreshold) Against += electors;
            else Undecided += electors;
        }
    }

    /// <summary>
    /// Who supports and who objects to a proposal, by area (issue #757): the
    /// districts the players drew, or, in a town with none, rings of distance
    /// around the proposal (around the middle of the town for one with no
    /// place). Counted as the consultation itself is
    /// (<see cref="PoliticsWorld.StanceThreshold"/>), so the areas add up to it.
    /// Reads only.
    /// </summary>
    public sealed class ConsultationAreas
    {
        /// <summary>The areas with electors: districts the most opposed first, rings outwards.</summary>
        public IReadOnlyList<ConsultationArea> Areas { get; private set; }

        /// <summary>The whole town.</summary>
        public ConsultationArea Town { get; } = new ConsultationArea();

        /// <summary>Those within the proposal's reach, in whatever area they live; null when it has no place.</summary>
        public ConsultationArea Near { get; private set; }

        /// <summary>The areas are rings of distance: the town has no districts.</summary>
        public bool Rings { get; private set; }

        public static ConsultationAreas Of(PoliticsWorld world, Proposal p) => Of(world.Electorate.Voters, world.Electorate.Opinions, p, world.Services.Areas);

        public static ConsultationAreas Of(IReadOnlyList<VoterHousehold> voters, IReadOnlyList<HouseholdOpinion> opinions, Proposal p, IPoliticalAreas places)
        {
            var result = new ConsultationAreas();
            int n = Math.Min(voters.Count, opinions.Count);
            var districts = new int[n];
            bool any = false;
            long x = 0, z = 0, electors = 0;
            for (int i = 0; i < n; i++)
            {
                VoterHousehold v = voters[i];
                if (v.Electors <= 0) continue;
                districts[i] = places?.DistrictAt(v.Home) ?? 0;
                any |= districts[i] != 0;
                x += (long)v.Home.X * v.Electors;
                z += (long)v.Home.Z * v.Electors;
                electors += v.Electors;
            }

            bool reach = p.HasLocation && p.RadiusM > 0;
            if (reach) result.Near = new ConsultationArea { ToM = p.RadiusM };
            result.Rings = !any;
            MapPoint centre = p.HasLocation ? p.Location : electors == 0 ? default : new MapPoint((int)(x / electors), (int)(z / electors));
            int[] bounds = reach ? new[] { 0, p.RadiusM, p.RadiusM + 1_000, p.RadiusM + 3_000 } : new[] { 0, 1_000, 2_000, 4_000 };
            var areas = new SortedDictionary<int, ConsultationArea>();
            for (int i = 0; i < n; i++)
            {
                VoterHousehold v = voters[i];
                if (v.Electors <= 0 || opinions[i] == null) continue;
                int stance = Electorate.StatedStance(opinions[i], v, p);
                int key = districts[i];
                if (result.Rings)
                {
                    long d = v.Home.DistanceTo(centre);
                    key = bounds.Length - 1;
                    while (key > 0 && d < bounds[key]) key--;
                }

                if (!areas.TryGetValue(key, out ConsultationArea area))
                {
                    area = result.Rings
                        ? new ConsultationArea { FromM = bounds[key], ToM = key + 1 < bounds.Length ? bounds[key + 1] : 0 }
                        : new ConsultationArea { District = key, Name = key == 0 ? string.Empty : places.DistrictName(key) ?? string.Empty };
                    areas.Add(key, area);
                }

                area.Add(stance, v.Electors);
                result.Town.Add(stance, v.Electors);
                if (reach && v.Home.DistanceTo(p.Location) < p.RadiusM) result.Near.Add(stance, v.Electors);
            }

            // Rings read outwards; districts the most opposed first.
            result.Areas = (result.Rings ? areas.Values : (IEnumerable<ConsultationArea>)areas.Values.OrderBy(a => a.NetBp).ThenBy(a => a.District)).ToList();
            return result;
        }
    }
}
