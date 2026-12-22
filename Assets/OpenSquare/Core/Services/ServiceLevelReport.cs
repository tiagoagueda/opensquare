using System;
using System.Collections.Generic;
using OpenSquare.Core.Economy;

namespace OpenSquare.Core.Services
{
    /// <summary>A service building as the level report sees it: a snapshot of the ECS entity, with the district its door is in.</summary>
    public struct ServiceBuildingSample
    {
        /// <summary>The building's service id, never reused.</summary>
        public int Id;

        /// <summary><see cref="ServiceType.Key"/>.</summary>
        public uint TypeKey;

        /// <summary>The district number its position is in; 0 for land in none.</summary>
        public byte District;

        public bool Open;

        /// <summary>Workers at work now.</summary>
        public int Staffed;

        /// <summary>Extensions built on (issue #740).</summary>
        public int Wings;
    }

    /// <summary>One service category's line in the Services tab (issue #684): its level, its staff and what it costs.</summary>
    public sealed class ServiceLevelRow
    {
        public ServiceCategory Category;

        /// <summary>The category's level, 0 to 10 000: city-wide, whatever district the figures are for.</summary>
        public int LevelBp;

        /// <summary>Buildings of the category in the area counted (open or closed).</summary>
        public int Buildings;

        /// <summary>Of <see cref="Buildings"/>, those closed.</summary>
        public int Closed;

        /// <summary>Workers at work in its open buildings.</summary>
        public int Staffed;

        /// <summary>Posts its open buildings want at the level now (the staff their type needs, times the level).</summary>
        public int Posts;

        /// <summary>The posts its open buildings would have at full service.</summary>
        public int FullPosts;

        /// <summary>The month's cost to the city at this level, cents: running costs, and the wages of the people hired when the caller says what they are.</summary>
        public long CostCents;

        /// <summary>The share of households served, 0 to 1; NaN where there is nobody to count (a service for the whole city, or no home in the area).</summary>
        public double Served = double.NaN;

        /// <summary>The mean emergency response time, minutes; NaN where the category answers no calls here.</summary>
        public double ResponseMinutes = double.NaN;

        /// <summary>Emergency calls counted, and those no vehicle came to.</summary>
        public int Calls;
        public int Unanswered;

        /// <summary>Posts not filled.</summary>
        public int OpenPosts => Math.Max(0, Posts - Staffed);

        /// <summary>Whether the level pays for fewer posts than the buildings need.</summary>
        public bool LevelCutsStaff => Posts < FullPosts;

        /// <summary>Whether posts the level pays for stand empty: nobody to hire in reach, or not yet.</summary>
        public bool WorkersShort => OpenPosts > 0;

        /// <summary>Staff at work against the posts, 0 to 10 000; full when there are no posts to fill.</summary>
        public int StaffedBp => Posts <= 0 ? EconomyMath.BasisPoints : (int)Math.Min(EconomyMath.BasisPoints, (long)Staffed * EconomyMath.BasisPoints / Posts);
    }

    /// <summary>
    /// The Services tab's figures (issue #684, docs/design/SERVICES.md "Service
    /// levels"): for each service category, its level, the staff at work
    /// against the posts, the month's cost, the share of households served and
    /// the mean emergency response time, for the whole town or one district.
    /// The level is city-wide (<c>SetServiceLevelCommand</c>); only the
    /// figures differ by district. Unity-free: the caller reads the city and
    /// passes what it finds. Read only.
    /// </summary>
    public static class ServiceLevelReport
    {
        /// <summary>Stands for the whole town.</summary>
        public const int Town = ResponseReport.Everywhere;

        /// <summary>How far a level moves with one click: a tenth of full service.</summary>
        public const int StepBp = 1000;

        /// <summary>The level one step up or down, kept within 0 and full service and on the tenths.</summary>
        public static int Stepped(int levelBp, int steps)
        {
            int floor = Math.Max(0, levelBp) / StepBp;
            bool aligned = levelBp % StepBp == 0;
            // A level between tenths (the console can set one) first moves to the tenth in the direction asked.
            int tenth = steps > 0 || aligned ? floor + steps : floor + steps + 1;
            return Math.Max(0, Math.Min(ServiceLevels.FullBp, tenth * StepBp));
        }

        /// <summary>
        /// The rows, in registry order, for the categories that have a building anywhere in the town (a
        /// district without one shows the row with nothing in it). <paramref name="district"/> is a district
        /// number, or <see cref="Town"/>.
        /// </summary>
        /// <param name="departmentBp">The services department's own level (the budget's), which the category's level multiplies.</param>
        /// <param name="staffWages">The wages the city pays a building's staff a month, by building id; null counts the types' own upkeep.</param>
        /// <param name="served">The share of households served, by category id and district (or <see cref="Town"/>); NaN for none.</param>
        /// <param name="responses">The emergency calls' figures, by category id and district (or <see cref="Town"/>).</param>
        public static List<ServiceLevelRow> Build(ServiceRegistry registry, IReadOnlyList<ServiceBuildingSample> buildings, ServiceLevels levels, int departmentBp, int district,
            Func<int, long> staffWages = null, Func<string, int, double> served = null, Func<string, int, ResponseFigures> responses = null)
        {
            registry ??= ServiceRegistry.Current;
            levels ??= new ServiceLevels();
            var rows = new List<ServiceLevelRow>();
            var index = new Dictionary<string, ServiceLevelRow>(StringComparer.Ordinal);
            var inTown = new HashSet<string>(StringComparer.Ordinal);
            var points = new List<ServicePoint>();
            foreach (ServiceBuildingSample b in buildings)
            {
                ServiceType type = registry.Find(b.TypeKey);
                if (type == null) continue;
                inTown.Add(type.CategoryId);
                if (district != Town && b.District != district) continue;
                points.Add(new ServicePoint { Id = b.Id, TypeKey = b.TypeKey, Open = b.Open, Wings = b.Wings });
            }

            foreach (ServiceCategory category in registry.Categories)
            {
                if (!inTown.Contains(category.Id)) continue;
                var row = new ServiceLevelRow { Category = category, LevelBp = levels.LevelBp(category.Id) };
                rows.Add(row);
                index[category.Id] = row;
                if (served != null) row.Served = served(category.Id, district);
                if (responses != null)
                {
                    ResponseFigures f = responses(category.Id, district);
                    row.Calls = f.Calls;
                    row.Unanswered = f.Unanswered;
                    if (f.Answered > 0) row.ResponseMinutes = f.MeanMinutes;
                }
            }

            foreach (ServiceBuildingSample b in buildings)
            {
                if (district != Town && b.District != district) continue;
                ServiceType type = registry.Find(b.TypeKey);
                if (type == null || !index.TryGetValue(type.CategoryId, out ServiceLevelRow row)) continue;
                row.Buildings++;
                if (!b.Open)
                {
                    row.Closed++;
                    continue;
                }

                row.Staffed += Math.Max(0, b.Staffed);
                ServiceType grown = ServiceGrowth.Of(type, b.Wings);
                row.Posts += ServiceUpkeep.Staffed(grown, levels.StaffingBp(type.CategoryId, departmentBp));
                row.FullPosts += Math.Max(0, grown.Staff);
            }

            foreach ((ServiceCategory category, long cents) in ServiceUpkeep.MonthlyByCategory(registry, points, levels, cityShareOnly: true, staffWages: staffWages))
            {
                if (index.TryGetValue(category.Id, out ServiceLevelRow row)) row.CostCents = cents;
            }

            return rows;
        }
    }
}
