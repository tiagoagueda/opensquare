using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Traffic;
using Unity.Mathematics;

namespace OpenSquare.Core.Transit
{
    /// <summary>A street or track on a line's way that its vehicles do not climb (#1339): how steep, what they climb, and where.</summary>
    public sealed class SteepStretch
    {
        /// <summary>Its steepest slope, rise per thousand (<see cref="Lane.GradePermille"/>).</summary>
        public readonly int GradePermille;

        /// <summary>The steepest slope the line's vehicles climb, rise per thousand.</summary>
        public readonly int LimitPermille;

        /// <summary>The parts of the way over the limit, along the track.</summary>
        public readonly IReadOnlyList<IReadOnlyList<float3>> Parts;

        /// <summary>The middle of the steepest part.</summary>
        public readonly float3 Middle;

        public SteepStretch(int gradePermille, int limitPermille, IReadOnlyList<IReadOnlyList<float3>> parts, float3 middle)
        {
            GradePermille = gradePermille;
            LimitPermille = limitPermille;
            Parts = parts;
            Middle = middle;
        }
    }

    /// <summary>
    /// Why a line cannot get through where a street is too steep for its vehicles (#1339): the stretch, its slope
    /// and their limit in words, and a vehicle that climbs it. The bus service finds the way, this
    /// reads it; the rule itself is <see cref="Traction.ClimbsTrack"/>.
    /// </summary>
    public static class SteepStreets
    {
        /// <summary>Whether a vehicle climbs a lane: a tram by its slope or because real trams do (<see cref="Lane.MappedTrack"/>), a train by its slope.</summary>
        public static bool Climbs(TransitVehicleType type, Lane lane) =>
            type == null || lane == null ||
            Traction.ClimbsTrack(type, lane.GradePermille, lane.MappedTrack && TransitSystems.Of(type.Mode).StreetTrack);

        /// <summary>The stretches of a way the vehicle does not climb, or null when it climbs them all.</summary>
        public static SteepStretch On(TransitVehicleType type, IEnumerable<Lane> way)
        {
            if (type == null || way == null) return null;
            var parts = new List<IReadOnlyList<float3>>();
            Lane steepest = null;
            int at = 0;
            foreach (Lane lane in way)
            {
                if (Climbs(type, lane)) continue;
                if (steepest == null || lane.GradePermille > steepest.GradePermille)
                {
                    steepest = lane;
                    at = parts.Count;
                }

                parts.Add(SteepPart(lane.Path, type.MaxGradientPermille));
            }

            return steepest == null ? null : new SteepStretch(steepest.GradePermille, type.MaxGradientPermille, parts, MiddleOf(parts[at]));
        }

        /// <summary>
        /// The part of a path steeper than <paramref name="limitPermille"/>: its steepest <see cref="Lane.GradeWindowMetres"/> and the
        /// steep ones that touch it. The whole path when none is.
        /// </summary>
        public static List<float3> SteepPart(Polyline path, int limitPermille)
        {
            int n = path.PointCount;
            var steep = new List<(int from, int to)>();
            int worst = -1;
            float steepest = 0f;
            for (int i = 0, j = 0; i < n - 1 && j < n - 1; i++)
            {
                j = math.max(j, i + 1);
                while (j < n - 1 && math.distance(path[i].xz, path[j].xz) < Lane.GradeWindowMetres) j++;
                float run = math.distance(path[i].xz, path[j].xz);
                if (run < 1f) continue;
                float grade = math.abs(path[j].y - path[i].y) / run;
                if (grade * 1000f <= limitPermille) continue;
                if (grade > steepest)
                {
                    steepest = grade;
                    worst = steep.Count;
                }

                steep.Add((i, j));
            }

            int first = 0, last = n - 1;
            if (worst >= 0)
            {
                (first, last) = steep[worst];
                for (int k = worst - 1; k >= 0 && steep[k].to >= first; k--) first = math.min(first, steep[k].from);
                for (int k = worst + 1; k < steep.Count && steep[k].from <= last; k++) last = math.max(last, steep[k].to);
            }

            var part = new List<float3>(last - first + 1);
            for (int i = first; i <= last; i++) part.Add(path[i]);
            return part;
        }

        static float3 MiddleOf(IReadOnlyList<float3> part)
        {
            float left = 0f;
            for (int i = 1; i < part.Count; i++) left += math.distance(part[i - 1], part[i]) * 0.5f;
            for (int i = 1; i < part.Count; i++)
            {
                float piece = math.distance(part[i - 1], part[i]);
                if (piece >= left && piece > 0f) return math.lerp(part[i - 1], part[i], left / piece);
                left -= piece;
            }

            return part[part.Count - 1];
        }

        /// <summary>
        /// A vehicle that climbs a slope the line's own does not: of its mode, on <paramref name="offered"/> (null: all are),
        /// built for the line's gauge; when there is none, one for another gauge (<paramref name="otherGauge"/>). The nearest
        /// in capacity, the catalog's first of equals. Null when none climbs it.
        /// </summary>
        public static TransitVehicleType Climber(TransitVehicleType own, int gradePermille, Func<TransitVehicleType, bool> offered, out bool otherGauge)
        {
            otherGauge = false;
            if (own == null) return null;
            List<TransitVehicleType> fitting = Climbers(own, gradePermille, offered);
            if (fitting.Count > 0) return fitting[0];
            var others = new List<TransitVehicleType>();
            foreach (TransitVehicleType t in TransitVehicleCatalog.ChoicesFor(own.Mode)) AddClimber(others, t, own, gradePermille, offered);
            otherGauge = others.Count > 0;
            return otherGauge ? NearestFirst(others, own)[0] : null;
        }

        /// <summary>The vehicles on offer that climb a slope the line's own does not, built for the line's gauge, the nearest to its own in capacity first.</summary>
        public static List<TransitVehicleType> Climbers(TransitVehicleType own, int gradePermille, Func<TransitVehicleType, bool> offered)
        {
            var found = new List<TransitVehicleType>();
            if (own == null) return found;
            foreach (TransitVehicleType t in TransitVehicleCatalog.ChoicesForLine(own))
            {
                if (FleetFits.SameTrack(own, t)) AddClimber(found, t, own, gradePermille, offered);
            }

            return NearestFirst(found, own);
        }

        // Only a vehicle that says what it climbs: one that says nothing is let up any slope, which is no reason to offer it.
        static void AddClimber(List<TransitVehicleType> found, TransitVehicleType t, TransitVehicleType own, int grade, Func<TransitVehicleType, bool> offered)
        {
            if (t.Mode == own.Mode && t.Id != own.Id && t.MaxGradientPermille >= Math.Abs(grade) && (offered == null || offered(t))) found.Add(t);
        }

        static List<TransitVehicleType> NearestFirst(List<TransitVehicleType> list, TransitVehicleType own) =>
            System.Linq.Enumerable.ToList(System.Linq.Enumerable.OrderBy(list, t => Math.Abs(t.Capacity - own.Capacity)));   // stable: equals stay in the catalog's order

        /// <summary>Why the line tool refuses a line: the slope, the limit, and a vehicle that climbs it, if there is one.</summary>
        public static string Refusal(string vehicles, SteepStretch steep, string from, string to, TransitVehicleType own, Func<TransitVehicleType, bool> offered)
        {
            // TRANSLATORS: Why a line is refused. {0} is what its vehicles are called, such as "trams"; {1} and {2} are places, such as "stop 2" or "the depot"; {3} is the slope of a street and {4} the steepest they climb, both percentages such as "9%"
            string why = Translations.T("The way from {1} to {2} is too steep: it climbs {3}, and the line's {0} climb {4} at most.",
                vehicles, from, to, DisplayUnits.Permille(steep.GradePermille), DisplayUnits.Permille(steep.LimitPermille));
            string offer = Offer(own, steep.GradePermille, offered);
            return offer == null ? why : why + " " + offer;
        }

        /// <summary>The same for a line that is open and can no longer get through.</summary>
        public static string Suspension(string vehicles, SteepStretch steep, string from, string to) =>
            // TRANSLATORS: Why a line is stopped. {0} is what its vehicles are called, such as "trams"; {1} and {2} are places, such as "stop 2" or "the depot"; {3} is the slope of a street and {4} the steepest they climb, both percentages such as "9%"
            Translations.T("Suspended: the way from {1} to {2} is too steep. It climbs {3}, and its {0} climb {4} at most.",
                vehicles, from, to, DisplayUnits.Permille(steep.GradePermille), DisplayUnits.Permille(steep.LimitPermille));

        /// <summary>Names a vehicle that climbs a slope, and its track when that is not the line's; null when none does.</summary>
        public static string Offer(TransitVehicleType own, int gradePermille, Func<TransitVehicleType, bool> offered)
        {
            TransitVehicleType climber = Climber(own, gradePermille, offered, out bool otherGauge);
            if (climber == null) return null;
            string name = Translations.T(climber.Name);
            if (!otherGauge)
            {
                // TRANSLATORS: Follows the reason why a street is too steep for a line's vehicles. {0} is the name of a tram or train that does climb it
                return Translations.T("This one climbs it: {0}.", name);
            }

            if (climber.CentralRail)
            {
                // TRANSLATORS: Follows the reason why a street is too steep for a line's vehicles. {0} is the name of a guided tram that does climb it
                return Translations.T("This one climbs it, on track with a central guide rail: {0}.", name);
            }

            // TRANSLATORS: Follows the reason why a street is too steep for a line's vehicles. {0} is the name of a tram or train that does climb it; {1} is the gauge of the track it needs, such as "1000 mm"
            return Translations.T("This one climbs it, on track of {1}: {0}.", name, DisplayUnits.Millimetres(TrainRoutes.GaugeOf(climber, RailRules.Current)));
        }

        /// <summary>The body of the notice after loading a city: its lines that can no longer get through, each by number and name.</summary>
        public static string NoticeBody(IReadOnlyList<string> lines) =>
            // TRANSLATORS: A notice after a city is loaded. {0} is a list of lines by number and name, such as "4, 12 Harbour"
            Translations.T("Their vehicles cannot climb a street or track on the way, so they stand: {0}. Open a line for the slope and a vehicle that climbs it.", NoticeLines.List(lines));
    }

    /// <summary>Several lines named in one notice.</summary>
    public static class NoticeLines
    {
        /// <summary>Most lines named; the rest are counted.</summary>
        public const int Most = 8;

        /// <summary>The first <see cref="Most"/> lines, and how many more there are.</summary>
        public static string List(IReadOnlyList<string> lines)
        {
            var named = new List<string>();
            for (int i = 0; i < lines.Count && i < Most; i++) named.Add(lines[i]);
            string list = string.Join(", ", named);
            int more = lines.Count - named.Count;
            if (more <= 0) return list;
            // TRANSLATORS: A list of lines cut short in a notice. {1} is the list, such as "4, 12 Harbour"; {0} is how many more there are
            return Translations.N(more, "{1} and {0} more", "{1} and {0} more", list);
        }
    }
}
