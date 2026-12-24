using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The parts a player adds to a seaplane base by hand (issue #1437): which kinds, how many
    /// points and what numbers each takes (<see cref="Problem"/>, the command's own check, for a
    /// peer's part too), and where a part belongs (<see cref="BaseFor"/>).
    /// </summary>
    public static class SeaplaneParts
    {
        /// <summary>Whether a shore building of a base is on something an airport has there (<see cref="HeliportParts.OnField"/>); a base may lie beside that, inside the airport's ground.</summary>
        public static bool OnField(AirportPlan airfield, AirportPart part)
        {
            if (airfield == null || part == null || part.Points.Count == 0 || SeaplanePartCatalog.IsWaterPart(part.Kind)) return false;
            (float w, float d) = AirportPartCatalog.Size(part);
            return HeliportParts.OnField(airfield, part.At, Math.Max(w, d) * 0.5);
        }

        /// <summary>Most parts of one base, and most corners of a taxi channel.</summary>
        public const int MaxParts = 256, MaxCorners = 64;

        /// <summary>The longest waterlane and taxi channel, metres.</summary>
        public const float MaxLaneM = 6_000f, MaxChannelM = 20_000f;

        /// <summary>A part drawn within this of a base's parts joins it, metres.</summary>
        public const float JoinM = 600f;

        /// <summary>The kinds a base may have, in the order the tools list them: the water parts, then the terminal, hangar, windsock, AFIS unit and tower of an airport.</summary>
        public static readonly AirportPartKind[] Kinds =
        {
            AirportPartKind.Waterlane, AirportPartKind.TaxiChannel, AirportPartKind.TurningBasin, AirportPartKind.FloatingBerth, AirportPartKind.Ramp, AirportPartKind.FuelDock,
            AirportPartKind.Terminal, AirportPartKind.Hangar, AirportPartKind.Windsock, AirportPartKind.AfisUnit, AirportPartKind.Tower,
        };

        public static bool Allowed(AirportPartKind kind) => Array.IndexOf(Kinds, kind) >= 0;

        /// <summary>The points a kind is drawn with: the least and the most.</summary>
        public static (int least, int most) Points(AirportPartKind kind)
        {
            switch (kind)
            {
                case AirportPartKind.Waterlane:
                case AirportPartKind.Ramp: return (2, 2);
                case AirportPartKind.TaxiChannel: return (2, MaxCorners);
                default: return (1, 1);
            }
        }

        /// <summary>Why a part's numbers are not a base's (English, for the log), or null. Reads the part only, so every machine answers alike.</summary>
        public static string Problem(AirportPart p)
        {
            if (!Allowed(p.Kind)) return $"A {p.Kind} is no part of a seaplane base";
            (int least, int most) = Points(p.Kind);
            if (p.Points.Count < least || p.Points.Count > most) return $"{p.Points.Count} points are not a {p.Kind}'s";
            if (!SeaplanePartCatalog.IsWaterPart(p.Kind)) return AirportPartLimits.Problem(p);
            if (p.Flags != 0) return $"Flags {p.Flags} are not a {p.Kind}'s";
            string In(string what, double v, double min, double max) => v >= min && v <= max ? null : $"{what} {v} of a {p.Kind} is not from {min} to {max}";
            switch (p.Kind)
            {
                case AirportPartKind.Waterlane:
                    return In("Length", p.Length, 100, MaxLaneM) ?? (p.WidthM == 0f ? null : In("Width", p.WidthM, 30, 300));
                case AirportPartKind.TaxiChannel:
                    return In("Length", p.Length, 5, MaxChannelM) ?? (p.WidthM == 0f ? null : In("Width", p.WidthM, 5, 300));
                case AirportPartKind.TurningBasin: return In("Diameter", p.Value, 20, 1_000);
                case AirportPartKind.FloatingBerth: return In("Span", p.Value, 0, 60);
                case AirportPartKind.Ramp: return In("Length", p.Length, 2, 300) ?? (p.WidthM == 0f ? null : In("Width", p.WidthM, 3, 60));
                case AirportPartKind.FuelDock: return In("Places", p.Count, 1, 10);
                default: return null;
            }
        }

        /// <summary>
        /// The base a part drawn at these points belongs to: the one with a part nearest them within
        /// <see cref="JoinM"/>, the lowest number on a tie, or null (a waterlane then starts a new base).
        /// </summary>
        public static SeaplaneBase BaseFor(SeaplaneBook book, IReadOnlyList<(float x, float z)> points, float joinM = JoinM)
        {
            SeaplaneBase best = null;
            double nearest = double.PositiveInfinity;
            foreach (SeaplaneBase b in book.Bases)
            {
                foreach (AirportPart p in b.Plan.Parts)
                {
                    double d = Distance(p, points);
                    if (d <= joinM && d < nearest)
                    {
                        nearest = d;
                        best = b;
                    }
                }
            }

            return best;
        }

        /// <summary>The part nearest a point within <paramref name="withinM"/> of its edge, with its base; false for none. Small parts win over the lane or channel under them.</summary>
        public static bool PartAt(SeaplaneBook book, float x, float z, float withinM, out SeaplaneBase owner, out AirportPart part)
        {
            owner = null;
            part = null;
            double best = double.PositiveInfinity;
            var at = new[] { (x, z) };
            foreach (SeaplaneBase b in book.Bases)
            {
                foreach (AirportPart p in b.Plan.Parts)
                {
                    double d = Distance(p, at) - Reach(p);
                    if (d > withinM) continue;
                    // Inside several: the smallest.
                    double score = d <= 0 ? -1.0 / Math.Max(1f, Reach(p)) : d;
                    if (score < best)
                    {
                        best = score;
                        owner = b;
                        part = p;
                    }
                }
            }

            return part != null;
        }

        /// <summary>How far a part reaches from its line or point, metres.</summary>
        static float Reach(AirportPart p)
        {
            switch (p.Kind)
            {
                case AirportPartKind.Waterlane: return (p.WidthM > 0f ? p.WidthM : SeaplaneRules.Current.WidthPreferredM) * 0.5f;
                case AirportPartKind.TaxiChannel: return (p.WidthM > 0f ? p.WidthM : SeaplaneRules.Current.TaxiChannelPreferredM) * 0.5f;
                case AirportPartKind.TurningBasin: return Math.Max(1, p.Value) * 0.5f;
                case AirportPartKind.FloatingBerth: return (p.Value > 0 ? p.Value : SeaplanePartCatalog.DefaultBerthSpanM) * 0.5f;
                case AirportPartKind.Ramp: return (p.WidthM > 0f ? p.WidthM : 12f) * 0.5f;
                case AirportPartKind.FuelDock: return 15f;
                default:
                {
                    (float sx, float sz) = AirportPartCatalog.Size(p);
                    return Math.Max(3f, Math.Min(sx, sz) * 0.5f);
                }
            }
        }

        static double Distance(AirportPart p, IReadOnlyList<(float x, float z)> points)
        {
            double best = double.PositiveInfinity;
            if (p.Points.Count == 0 || points.Count == 0) return best;
            for (int i = 0; i < Math.Max(1, p.Points.Count - 1); i++)
            {
                (float ax, float az) = p.Points[i];
                (float bx, float bz) = p.Points[Math.Min(i + 1, p.Points.Count - 1)];
                for (int k = 0; k < Math.Max(1, points.Count - 1); k++)
                {
                    (float cx, float cz) = points[k];
                    (float dx, float dz) = points[Math.Min(k + 1, points.Count - 1)];
                    best = Math.Min(best, SeaplaneReview.SegmentDistance(ax, az, bx, bz, cx, cz, dx, dz));
                }
            }

            return best;
        }

        static bool StandsAtAPoint(AirportPartKind kind) => Points(kind).most == 1 && kind != AirportPartKind.TurningBasin;

        /// <summary>
        /// Why a part may not join a base (untranslated), or null: the base is full, or a check of
        /// the base with it (<paramref name="check"/>, <see cref="SeaplaneReview.CheckAll"/> with the
        /// map) refuses the new part or, for a waterlane, the water itself. What was already
        /// wrong with the base's other parts does not stop it.
        /// </summary>
        public static string Refusal(SeaplaneBase b, AirportPart p, Func<SeaplaneBase, List<AirportFinding>> check, out AirportFinding finding)
        {
            finding = default;
            // TRANSLATORS: Refusal of the seaplane base tools: the base has as many parts as it may.
            if (b.Plan.Parts.Count >= MaxParts) return Translations.Mark("This seaplane base has as many parts as it can have.");
            foreach (AirportPart other in b.Plan.Parts)
            {
                // One on top of another (a second click): what stands at a point keeps its place.
                if (StandsAtAPoint(p.Kind) && StandsAtAPoint(other.Kind) && Distance(other, p.Points) < Math.Min(Reach(p), Reach(other))) return Translations.Mark("Something else stands here.");
            }

            SeaplaneBase with = b.Clone();
            AirportPart added = with.Plan.Add(p.Clone());
            foreach (AirportFinding f in check(with))
            {
                if (f.Level != FindingLevel.Refuse || (f.PartId != added.Id && !(f.PartId == 0 && p.Kind == AirportPartKind.Waterlane))) continue;
                finding = f;
                return f.Message;
            }

            return null;
        }
    }
}
