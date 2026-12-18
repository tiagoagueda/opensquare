using OpenSquare.Core.Localization;
using OpenSquare.Core.Services;

namespace OpenSquare.UI
{
    /// <summary>
    /// What a hospital's card says of the health service (issue #742,
    /// docs/design/SERVICES.md "Health"): its beds, the calls waiting and the
    /// ambulances out, and the month's numbers. Unity-free so it is tested in
    /// .NET. Texts are English marked for translation; the panel translates them.
    /// </summary>
    public static class HealthFacts
    {
        /// <summary>One hospital's beds now.</summary>
        public readonly struct BedFigures
        {
            public readonly int Beds;
            public readonly int Occupied;
            public readonly int Corridor;

            public BedFigures(int beds, int occupied, int corridor)
            {
                Beds = beds;
                Occupied = occupied;
                Corridor = corridor;
            }

            public int Free => System.Math.Max(0, Beds - Occupied);
            public int OccupancyBp => HealthRules.OccupancyBp(Occupied, Beds);
        }

        /// <summary>The city's emergencies now.</summary>
        public readonly struct CallFigures
        {
            /// <summary>Reported and not yet called to an ambulance.</summary>
            public readonly int Waiting;

            /// <summary>Ambulances on the way to, or at, an emergency.</summary>
            public readonly int OnCall;

            public CallFigures(int waiting, int onCall)
            {
                Waiting = waiting;
                OnCall = onCall;
            }
        }

        /// <summary>The beds of <paramref name="hospital"/> (a building id); none when the health service does not know it.</summary>
        public static BedFigures BedsOf(HealthCare care, int hospital)
        {
            if (care == null || !care.TryHospital(hospital, out HospitalBeds h)) return new BedFigures(0, 0, 0);
            int corridor = 0;
            foreach (Inpatient p in care.Inpatients)
            {
                if (p.Hospital == hospital && p.Corridor) corridor++;
            }

            return new BedFigures(h.Beds, care.Occupied(hospital), corridor);
        }

        public static CallFigures CallsOf(HealthCare care) =>
            care == null ? new CallFigures(0, 0) : new CallFigures(care.Pending.Count, System.Linq.Enumerable.Count(care.OnCall));

        /// <summary>Open beds are good, nearly full is a warning, full (corridors) is bad; a hospital with no beds says so.</summary>
        public static FactTone BedsTone(in BedFigures f)
        {
            if (f.Beds <= 0) return FactTone.Bad;
            int bp = f.OccupancyBp;
            return bp > 10_000 ? FactTone.Bad : bp >= 9_000 ? FactTone.Warning : FactTone.Good;
        }

        /// <summary>The beds line, with {0} taken and {1} beds.</summary>
        public static string BedsLine(in BedFigures f) =>
            f.Beds <= 0 ? Translations.Mark("No beds: closed, or nobody on its staff")
                // TRANSLATORS: Row of a hospital's card. {0} is the number of beds taken, {1} the number of beds it has.
                : Translations.Mark("{0} of {1} beds taken");

        /// <summary>The month's share of emergencies reached within the target time, percent; -1 when no ambulance has answered yet.</summary>
        public static int OnTimePercent(HealthStats stats) =>
            stats == null || stats.ByAmbulance <= 0 ? -1 : (int)((long)stats.OnTime * 100 / stats.ByAmbulance);

        /// <summary>This month's numbers, or last month's while this month has had no emergency yet.</summary>
        public static HealthStats Figures(HealthCare care) =>
            care == null ? null : care.Month.Emergencies > 0 ? care.Month : care.LastMonth;
    }
}
