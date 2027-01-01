using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The gradients of an airport's parts against the rules (issue #1429; docs/AVIATION.md "Gradients"): a runway's climb
    /// from end to end and the ground off its straight grade, a taxiway's climb along its centre line, a stand's slope.
    /// Preferred values warn, limits refuse (decision AC3). The runway is built on its straight grade; the other parts lie
    /// on the ground, whose heights the caller gives (<c>ground(x, z)</c>, world Y). Plain arithmetic.
    /// </summary>
    public static class AirportGradients
    {
        /// <summary>A taxiway's climb is taken over pieces this long, metres: shorter bumps are evened out by the pavement [E].</summary>
        public const float TaxiwayPieceM = 60f;

        /// <summary>A gradient this little over its value still passes, percent: rounding of the ground's heights.</summary>
        const double Tolerance = 0.02;

        // TRANSLATORS: refusal of the airport tool: the ground climbs too much from one end of the runway to the other.
        static readonly string s_Runway = Translations.Mark("The ground slopes too much along the runway.");

        // TRANSLATORS: refusal of the airport tool: hills or hollows along the runway.
        static readonly string s_Uneven = Translations.Mark("The ground is too uneven for a runway here: level it first.");

        // TRANSLATORS: refusal of the airport tool: planes cannot taxi up a slope like this.
        static readonly string s_Taxiway = Translations.Mark("The ground is too steep for a taxiway here.");

        // TRANSLATORS: refusal of the airport tool: a parked plane would roll on a slope like this.
        static readonly string s_Stand = Translations.Mark("The ground is too steep for an aircraft stand here.");

        // TRANSLATORS: refusal of the airport tool: a cargo shed, its truck docks or its lorry yard needs nearly level ground.
        static readonly string s_Cargo = Translations.Mark("The ground is too steep for a cargo building here.");

        /// <summary>Whether levelling the ground (<see cref="AirportGrading"/>) takes away a refusal with this message.</summary>
        public static bool LevellingHelps(string message) => message == s_Runway || message == s_Uneven || message == s_Taxiway || message == s_Stand || message == s_Cargo;

        /// <summary>
        /// Why a runway of <paramref name="lengthM"/> metres cannot be built on this ground (untranslated), or null.
        /// <paramref name="ground"/>: heights along the centre line from end A to end B, evenly spaced (at least two).
        /// </summary>
        public static string RunwayRefusal(double lengthM, IReadOnlyList<float> ground, AerodromeRules rules = null)
        {
            if (ground == null || ground.Count < 2 || !(lengthM > 0)) return null;
            AerodromeRules r = rules ?? AerodromeRules.Current;
            float a = ground[0], b = ground[ground.Count - 1];
            if (Math.Abs(b - a) * 100.0 / lengthM > r.RunwayGradientLimit(AerodromeCode.NumberOfLength(lengthM)) + Tolerance) return s_Runway;
            for (int i = 1; i < ground.Count - 1; i++)
            {
                float grade = a + (b - a) * i / (ground.Count - 1);
                if (Math.Abs(ground[i] - grade) > r.MaxGradingM) return s_Uneven;
            }

            return null;
        }

        /// <summary>Why the ground refuses a part by its gradient (untranslated), or null: a runway on its even grade, a taxiway, a stand or a cargo part (#1421); other parts are not checked.</summary>
        public static string Refusal(AirportPart part, Func<float, float, float> ground, AerodromeRules rules = null)
        {
            AerodromeRules r = rules ?? AerodromeRules.Current;
            switch (part.Kind)
            {
                case AirportPartKind.Runway:
                {
                    if (!(part.RunwayGeometry(0f) is AirportRunway runway)) return null;
                    int steps = Math.Max(1, (int)Math.Ceiling(runway.LengthM / Airports.SurveyStepM));
                    var along = new List<float>(steps + 1);
                    for (int i = 0; i <= steps; i++)
                    {
                        runway.ToWorld(runway.LengthM * (i / (float)steps - 0.5f), 0f, out float x, out float z);
                        along.Add(ground(x, z));
                    }

                    return RunwayRefusal(runway.LengthM, along, r);
                }

                case AirportPartKind.Taxiway when part.Points.Count >= 2:
                    return SteepestPct(part.Points, ground) > r.TaxiwayGradientLimit(part.Letter) + Tolerance ? s_Taxiway : null;
                case AirportPartKind.Stand:
                    return StandSlopePct(part, ground, r) > r.StandSlopeMaxPct + Tolerance ? s_Stand : null;
                default:
                    return AirportCargoPlacing.TooSteep(part, ground) ? s_Cargo : null;
            }
        }

        /// <summary>The steepest piece of a line over the ground, percent (its pieces <see cref="TaxiwayPieceM"/> long or a little less; a line under 10 m has none).</summary>
        public static double SteepestPct(IReadOnlyList<(float x, float z)> line, Func<float, float, float> ground)
        {
            double length = Length(line);
            if (length < 10) return 0;
            int pieces = Math.Max(1, (int)Math.Ceiling(length / TaxiwayPieceM));
            double step = length / pieces, worst = 0;
            float before = At(line, 0, ground);
            for (int i = 1; i <= pieces; i++)
            {
                float here = At(line, step * i, ground);
                worst = Math.Max(worst, Math.Abs(here - before) * 100.0 / step);
                before = here;
            }

            return worst;
        }

        static double Length(IReadOnlyList<(float x, float z)> line)
        {
            double sum = 0;
            for (int i = 1; i < line.Count; i++) sum += Distance(line[i - 1], line[i]);
            return sum;
        }

        static double Distance((float x, float z) a, (float x, float z) b)
        {
            double dx = b.x - a.x, dz = b.z - a.z;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        static float At(IReadOnlyList<(float x, float z)> line, double along, Func<float, float, float> ground)
        {
            for (int i = 1; i < line.Count; i++)
            {
                double piece = Distance(line[i - 1], line[i]);
                if (along <= piece || i == line.Count - 1)
                {
                    float t = piece > 0 ? (float)Math.Min(1, along / piece) : 0f;
                    return ground(line[i - 1].x + (line[i].x - line[i - 1].x) * t, line[i - 1].z + (line[i].z - line[i - 1].z) * t);
                }

                along -= piece;
            }

            return ground(line[0].x, line[0].z);
        }

        /// <summary>The slope of the plane that fits the ground under a stand best, percent.</summary>
        public static double StandSlopePct(AirportPart stand, Func<float, float, float> ground, AerodromeRules rules = null)
        {
            (float w, float d) = AirportPartCatalog.StandSize(stand, rules);
            (float x, float z) = stand.At;
            GroundPlane plane = GroundPlane.Fit(x, z, stand.HeadingDeg, w, d, ground);
            return plane.SlopePct;
        }

        /// <summary>
        /// The gradient findings of an airport of parts, in part order: every part's, or only <paramref name="partId"/>'s.
        /// A runway's climb is that of its surveyed ends.
        /// </summary>
        public static List<AirportFinding> Check(AirportLayout layout, Func<float, float, float> ground, AerodromeRules rules = null, int partId = 0)
        {
            var found = new List<AirportFinding>();
            if (layout?.Plan == null || ground == null) return found;
            AerodromeRules r = rules ?? AerodromeRules.Current;

            foreach (LaidRunway lr in layout.Runways)
            {
                int id = lr.PartId;
                if (partId != 0 && id != partId) continue;
                int code = AerodromeCode.NumberOfLength(lr.Geometry.LengthM);
                double climb = Math.Abs(lr.Geometry.GradientPct), preferred = r.RunwayGradientPreferred(code);
                if (climb > r.RunwayGradientLimit(code) + Tolerance)
                {
                    found.Add(new AirportFinding(FindingLevel.Refuse, s_Runway, id));
                }
                else if (climb > preferred + Tolerance)
                {
                    // TRANSLATORS: A check of the airport tool: the runway climbs more than it should; {0} and {1} are percentages.
                    found.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("The runway climbs {0}%: at most {1}% is better."), id, Shown(climb), Shown(preferred)));
                }
            }

            foreach (AirportPart p in layout.Plan.Parts)
            {
                if (partId != 0 && p.Id != partId) continue;
                if (p.Kind == AirportPartKind.Taxiway && p.Points.Count >= 2)
                {
                    double climb = SteepestPct(p.Points, ground), preferred = r.TaxiwayGradientPreferred(p.Letter);
                    if (climb > r.TaxiwayGradientLimit(p.Letter) + Tolerance)
                    {
                        found.Add(new AirportFinding(FindingLevel.Refuse, s_Taxiway, p.Id));
                    }
                    else if (climb > preferred + Tolerance)
                    {
                        // TRANSLATORS: A check of the airport tool: a taxiway climbs more than it should; {0} and {1} are percentages.
                        found.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("A taxiway climbs {0}%: at most {1}% is better."), p.Id, Shown(climb), Shown(preferred)));
                    }
                }
                else if (p.Kind == AirportPartKind.Stand)
                {
                    double slope = StandSlopePct(p, ground, r);
                    if (slope > r.StandSlopeMaxPct + Tolerance)
                    {
                        found.Add(new AirportFinding(FindingLevel.Refuse, s_Stand, p.Id));
                    }
                    else if (slope < r.StandSlopeMinPct - Tolerance)
                    {
                        // TRANSLATORS: A check of the airport tool: rain stays on an aircraft stand that is too level; {0} is a percentage.
                        found.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("A stand is too flat to drain: it should fall at least {0}%."), p.Id, Shown(r.StandSlopeMinPct)));
                    }
                }
                else if (AirportCargoPlacing.TooSteep(p, ground))
                {
                    found.Add(new AirportFinding(FindingLevel.Refuse, s_Cargo, p.Id));
                }
            }

            return found;
        }

        static double Shown(double pct) => Math.Round(pct, 1);
    }

    /// <summary>A plane over a rectangle of ground: its height in the middle and its rise per metre along the rectangle's heading and to its right.</summary>
    public readonly struct GroundPlane
    {
        public readonly float X, Z, HeadingDeg, Middle;
        public readonly double Along, Right;

        public GroundPlane(float x, float z, float headingDeg, float middle, double along, double right)
        {
            X = x;
            Z = z;
            HeadingDeg = headingDeg;
            Middle = middle;
            Along = along;
            Right = right;
        }

        /// <summary>How steep it is the steepest way, percent.</summary>
        public double SlopePct => Math.Sqrt(Along * Along + Right * Right) * 100;

        public float HeightAt(float x, float z)
        {
            double h = HeadingDeg * Math.PI / 180, fx = Math.Sin(h), fz = Math.Cos(h);
            double dx = x - X, dz = z - Z;
            return (float)(Middle + (dx * fx + dz * fz) * Along + (dx * fz - dz * fx) * Right);
        }

        /// <summary>The plane that fits the ground best (least squares) at five by five points of a rectangle <paramref name="width"/> across and <paramref name="depth"/> along its heading.</summary>
        public static GroundPlane Fit(float x, float z, float headingDeg, float width, float depth, Func<float, float, float> ground)
        {
            double h = headingDeg * Math.PI / 180, fx = Math.Sin(h), fz = Math.Cos(h);
            double sum = 0, along = 0, right = 0, squares = 0;
            for (int j = -2; j <= 2; j++)
            {
                for (int i = -2; i <= 2; i++)
                {
                    double a = depth * 0.25 * j, c = width * 0.25 * i;
                    double y = ground((float)(x + fx * a + fz * c), (float)(z + fz * a - fx * c));
                    sum += y;
                    along += y * j;
                    right += y * i;
                    squares += j * j;
                }
            }

            return new GroundPlane(x, z, headingDeg, (float)(sum / 25),
                depth > 0 ? along / (squares * depth * 0.25) : 0, width > 0 ? right / (squares * width * 0.25) : 0);
        }

        /// <summary>The same plane no steeper than <paramref name="maxPct"/> and no flatter than <paramref name="minPct"/>, about its middle; a level one falls to the back.</summary>
        public GroundPlane Within(double minPct, double maxPct)
        {
            double slope = SlopePct;
            if (slope > maxPct) return Scaled(maxPct / slope);
            if (slope >= minPct) return this;
            return slope > 1e-6 ? Scaled(minPct / slope) : new GroundPlane(X, Z, HeadingDeg, Middle, minPct / 100, 0);
        }

        GroundPlane Scaled(double by) => new GroundPlane(X, Z, HeadingDeg, Middle, Along * by, Right * by);
    }
}
