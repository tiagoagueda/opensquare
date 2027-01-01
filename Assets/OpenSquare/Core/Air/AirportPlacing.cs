using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Air
{
    /// <summary>One line drawn on the map while an airport part is placed (issues #1428, #1448), map metres.</summary>
    public readonly struct PlacingLine
    {
        public readonly float X0, Z0, X1, Z1;

        public PlacingLine(float x0, float z0, float x1, float z1)
        {
            X0 = x0;
            Z0 = z0;
            X1 = x1;
            Z1 = z1;
        }

        public double Length => Math.Sqrt((X1 - X0) * (double)(X1 - X0) + (Z1 - Z0) * (double)(Z1 - Z0));
    }

    /// <summary>What the checks say of a part before it is built (issue #1428): the first thing that refuses it, and what warns.</summary>
    public sealed class PlacingCheck
    {
        /// <summary>Why it may not be built (with <see cref="AirportFinding.Args"/>), or null.</summary>
        public AirportFinding? Refusal;

        /// <summary>Each warning once, in the checks' order, and how many parts it is about.</summary>
        public readonly List<(AirportFinding finding, int times)> Warnings = new List<(AirportFinding, int)>();

        internal void Warn(AirportFinding f)
        {
            for (int i = 0; i < Warnings.Count; i++)
            {
                if (Warnings[i].finding.English != f.English) continue;
                Warnings[i] = (Warnings[i].finding, Warnings[i].times + 1);
                return;
            }

            Warnings.Add((f, 1));
        }
    }

    /// <summary>
    /// An airport building the tool places (issue #1428, decision AC15): its kind
    /// and the grades it is built in (a tower's height, a fire station's category,
    /// a fuel farm's tanks, a bowser bay's refuellers, a windsock lit or not).
    /// </summary>
    public sealed class AirportBuilding
    {
        /// <summary>The end of its tool's id: <c>transport.airport.&lt;id&gt;</c>.</summary>
        public readonly string Id;
        public readonly AirportPartKind Kind;

        /// <summary>The grades, smallest first; empty for a building with none (a hangar is as large as it is drawn, a de-icing pad has a code letter).</summary>
        public readonly int[] Grades;

        /// <summary>The grade the tool starts with, an index into <see cref="Grades"/>.</summary>
        public readonly int First;

        /// <summary>Whether its footprint is drawn (its front, then its depth) rather than given by its grade.</summary>
        public readonly bool Drawn;

        internal AirportBuilding(string id, AirportPartKind kind, bool drawn, int first, params int[] grades)
        {
            Id = id;
            Kind = kind;
            Drawn = drawn;
            First = first;
            Grades = grades;
        }
    }

    /// <summary>
    /// Placing airport buildings by hand (issue #1428; docs/AVIATION.md "Placing
    /// and changing"): which airport a click is for, the footprint turned and
    /// snapped to the airport's grid of bays (decision AC15), the outline the tool
    /// draws, and what the checks say of it while it is placed. Works out a part;
    /// the command (<c>AddAirportPartCommand</c>) builds it with its own checks.
    /// </summary>
    public static class AirportPlacing
    {
        /// <summary>The bay the support buildings' plots are made of, metres: a steel frame's 6 m [E]. The terminal halls have their own (<see cref="AirportTerminals.BayM"/>).</summary>
        public const float BayM = 6f;

        /// <summary>A building turns in steps of this against the nearest runway, degrees: square to it, along it or at a clean angle.</summary>
        public const float TurnStepDeg = 15f;

        /// <summary>How far outside an airport's ground a click still counts as that airport's, metres: a building may widen it.</summary>
        public const float GroundMarginM = 300f;

        /// <summary>How far beside the control units' lines of sight a building's middle may lie and still reach them, metres.</summary>
        const float ViewMarginM = 200f;

        /// <summary>The smallest hangar drawn, bays each way.</summary>
        public const int MinDrawnBays = 5;

        /// <summary>The buildings the tool places, in the order of their pictures.</summary>
        public static readonly IReadOnlyList<AirportBuilding> Buildings = new[]
        {
            new AirportBuilding("tower", AirportPartKind.Tower, false, 1, 27, 45, 60, 90),
            new AirportBuilding("firestation", AirportPartKind.FireStation, false, 2, 3, 5, 7, 9, 10),
            new AirportBuilding("deicing", AirportPartKind.DeIcingPad, false, 0),
            new AirportBuilding("fuelfarm", AirportPartKind.FuelFarm, false, 2, 3, 6, 9, 15, 30),
            new AirportBuilding("bowserbay", AirportPartKind.BowserBay, false, 1, 2, 4, 6, 10),
            new AirportBuilding("hangar", AirportPartKind.Hangar, true, 0),
            new AirportBuilding("windsock", AirportPartKind.Windsock, false, 1, 0, 1),
        };

        public static AirportBuilding Building(string id)
        {
            foreach (AirportBuilding b in Buildings)
            {
                if (b.Id == id) return b;
            }

            return null;
        }

        /// <summary>The part a building of a grade is, with no place yet.</summary>
        public static AirportPart PartOf(AirportBuilding b, int grade, CodeLetter letter, AerodromeRules rules = null)
        {
            var p = new AirportPart { Kind = b.Kind, Letter = letter };
            switch (b.Kind)
            {
                case AirportPartKind.FuelFarm:
                    p.Count = grade;
                    p.Value = (int)Math.Min(AirportPartLimits.MaxFarmM3, grade * (double)(rules ?? AerodromeRules.Current).FuelTankM3);
                    p.Flags = AirportPart.Bunded;
                    break;
                case AirportPartKind.BowserBay:
                    p.Count = grade;
                    break;
                default:
                    p.Value = grade;
                    break;
            }

            return p;
        }

        /// <summary>
        /// The airport of parts a click is for: the one whose ground (with
        /// <see cref="GroundMarginM"/>) holds it, else, with <paramref name="reachM"/>,
        /// the one whose runway is nearest within that distance (a radar or a VOR
        /// stands off the airport). Null when there is none; <paramref name="legacy"/>
        /// says an old airport not yet of parts was the one hit.
        /// </summary>
        public static Airport AirportFor(AirportBook book, float x, float z, float reachM, out bool legacy)
        {
            legacy = false;
            if (book == null) return null;
            Airport on = book.FindAt(x, z) ?? book.FindAt(x, z, GroundMarginM);
            if (on != null && on.Plan != null) return on;
            Airport best = null;
            float bestD = reachM;
            foreach (Airport a in book.All)
            {
                if (a.Plan == null) continue;
                float d = a.Runway.DistanceToCentreLine(x, z);
                if (d > bestD || (best != null && d == bestD)) continue;
                best = a;
                bestD = d;
            }

            legacy = best == null && on != null;
            return best;
        }

        // ---------------------------------------------------------------- the bay grid

        /// <summary>The heading that faces the nearest runway square on: a building's front with no direction given.</summary>
        public static float FacingRunway(AirportLayout layout, float x, float z)
        {
            AirportRunway rw = layout.NearestRunway(x, z).Geometry;
            rw.ToLocal(x, z, out float _, out float right);
            return AirportRunway.NormaliseDegrees(rw.HeadingDeg + (right >= 0f ? -90f : 90f));
        }

        /// <summary>A heading turned to the nearest step of <see cref="TurnStepDeg"/> against the runway nearest the point.</summary>
        public static float SnapHeading(AirportLayout layout, float x, float z, float headingDeg)
        {
            float to = layout.NearestRunway(x, z).Geometry.HeadingDeg;
            float off = AirportRunway.NormaliseDegrees(headingDeg - to);
            return AirportRunway.NormaliseDegrees(to + (float)Math.Round(off / TurnStepDeg) * TurnStepDeg);
        }

        /// <summary>The plot of a part, whole bays that hold its footprint, metres.</summary>
        public static (float wide, float deep) PlotOf(AirportPart p)
        {
            (float w, float d) = AirportPartCatalog.Size(p);
            return (Bays(w) * BayM, Bays(d) * BayM);
        }

        static int Bays(float metres) => Math.Max(1, (int)Math.Ceiling(metres / BayM - 0.01f));

        /// <summary>
        /// Turns a building (<see cref="SnapHeading"/>) and moves its middle so that its plot
        /// lies on the grid of bays that starts at the middle of the runway nearest it.
        /// </summary>
        public static void SnapToBays(AirportLayout layout, AirportPart p)
        {
            if (p.Points.Count == 0) return;
            (float x, float z) = p.Points[0];
            p.HeadingDeg = SnapHeading(layout, x, z, p.HeadingDeg);
            AirportRunway rw = layout.NearestRunway(x, z).Geometry;
            Axes(p.HeadingDeg, out double fx, out double fz);
            (float wide, float deep) = PlotOf(p);
            double dx = x - rw.CentreX, dz = z - rw.CentreZ;
            double across = OnGrid(dx * fz - dz * fx, wide), along = OnGrid(dx * fx + dz * fz, deep);
            p.Points[0] = ((float)(rw.CentreX + across * fz + along * fx), (float)(rw.CentreZ - across * fx + along * fz));
        }

        /// <summary>A plot's middle along one axis, so its edges lie on whole bays.</summary>
        static double OnGrid(double middle, double size) => Math.Round((middle - size * 0.5) / BayM) * BayM + size * 0.5;

        static void Axes(float headingDeg, out double fx, out double fz)
        {
            double h = headingDeg * Math.PI / 180;
            fx = Math.Sin(h);
            fz = Math.Cos(h);
        }

        /// <summary>
        /// A building at a click, on the grid: facing the second point, or the nearest
        /// runway when there is none.
        /// </summary>
        public static AirportPart Place(AirportLayout layout, AirportPart part, IReadOnlyList<(float x, float z)> points)
        {
            AirportPart p = part.Clone();
            p.Points.Clear();
            (float x, float z) = points[0];
            p.Points.Add((x, z));
            float dx = points.Count > 1 ? points[1].x - x : 0f, dz = points.Count > 1 ? points[1].z - z : 0f;
            p.HeadingDeg = dx * dx + dz * dz > 1f
                ? AirportRunway.NormaliseDegrees((float)(Math.Atan2(dx, dz) * 180 / Math.PI))
                : FacingRunway(layout, x, z);
            SnapToBays(layout, p);
            return p;
        }

        /// <summary>
        /// A building drawn by the two ends of its front, then its depth: whole bays
        /// each way, at least <see cref="MinDrawnBays"/>, its front away from the
        /// depth's point. With fewer points, the least one at the points so far.
        /// </summary>
        public static AirportPart Draw(AirportLayout layout, AirportPart part, IReadOnlyList<(float x, float z)> points)
        {
            AirportPart p = part.Clone();
            float least = MinDrawnBays * BayM;
            p.SizeX = p.SizeZ = least;
            if (points.Count < 2) return Place(layout, p, points);
            (float ax, float az) = points[0];
            (float bx, float bz) = points[1];
            // The front's line, turned to the grid about its first end.
            float front = SnapHeading(layout, ax, az, (float)(Math.Atan2(bx - ax, bz - az) * 180 / Math.PI));
            Axes(front, out double ux, out double uz);
            double wide = Math.Max(least, Math.Round(((bx - ax) * ux + (bz - az) * uz) / BayM) * BayM);
            // Which side it goes, and how deep: by the third point, else away from the runway.
            double nx = uz, nz = -ux, deep = least;   // to the right of the front's line
            double side;
            if (points.Count > 2)
            {
                double off = (points[2].x - ax) * nx + (points[2].z - az) * nz;
                side = off < 0 ? -1 : 1;
                deep = Math.Max(least, Math.Round(Math.Abs(off) / BayM) * BayM);
            }
            else
            {
                Axes(FacingRunway(layout, ax, az), out double rx, out double rz);
                side = rx * nx + rz * nz > 0 ? -1 : 1;
            }

            p.SizeX = (float)wide;
            p.SizeZ = (float)deep;
            p.HeadingDeg = AirportRunway.NormaliseDegrees((float)(Math.Atan2(-nx * side, -nz * side) * 180 / Math.PI));
            p.Points.Clear();
            p.Points.Add(((float)(ax + ux * wide * 0.5 + nx * side * deep * 0.5), (float)(az + uz * wide * 0.5 + nz * side * deep * 0.5)));
            SnapToBays(layout, p);
            return p;
        }

        // ---------------------------------------------------------------- what the tool draws

        /// <summary>
        /// The lines of a building's plot: its outline, the bays inside it, its own
        /// footprint where that is smaller, and an arrow out of its front.
        /// </summary>
        public static List<PlacingLine> PlotLines(AirportPart p)
        {
            var lines = new List<PlacingLine>();
            if (p.Points.Count == 0) return lines;
            (float x, float z) = p.Points[0];
            Axes(p.HeadingDeg, out double fx, out double fz);
            void Line(double a0, double b0, double a1, double b1) => lines.Add(new PlacingLine(
                (float)(x + a0 * fz + b0 * fx), (float)(z - a0 * fx + b0 * fz), (float)(x + a1 * fz + b1 * fx), (float)(z - a1 * fx + b1 * fz)));
            void Box(double w, double d)
            {
                Line(-w, -d, w, -d);
                Line(w, -d, w, d);
                Line(w, d, -w, d);
                Line(-w, d, -w, -d);
            }

            (float wide, float deep) = PlotOf(p);
            double hw = wide * 0.5, hd = deep * 0.5;
            Box(hw, hd);
            for (int i = 1; i < Bays(wide); i++) Line(-hw + i * BayM, -hd, -hw + i * BayM, hd);
            for (int i = 1; i < Bays(deep); i++) Line(-hw, -hd + i * BayM, hw, -hd + i * BayM);
            (float ow, float od) = AirportPartCatalog.Size(p);
            if (ow < wide - 0.5f || od < deep - 0.5f) Box(ow * 0.5, od * 0.5);
            // The front.
            double tip = hd + Math.Max(8, Math.Min(20, hd * 0.5)), wing = Math.Max(3, (tip - hd) * 0.4);
            Line(0, hd, 0, tip);
            Line(-wing, tip - wing, 0, tip);
            Line(wing, tip - wing, 0, tip);
            return lines;
        }

        // ---------------------------------------------------------------- what the checks say

        /// <summary>
        /// The airport's checks with <paramref name="part"/> added, less what they said
        /// before: what refuses the part and what it would warn of, its own and
        /// the ones it brings other parts. With <paramref name="city"/> the buildings
        /// round the airport are asked too (<see cref="AtcSiting.Survey"/>): what the tower
        /// could not see, what stands in a navigation aid's zone.
        /// </summary>
        public static PlacingCheck Check(Airport a, AirportPart part, IAtcObstacles city = null, AerodromeRules rules = null)
        {
            var result = new PlacingCheck();
            if (a?.Plan == null || part == null) return result;
            AirportPlan trial = a.Plan.Clone();
            AirportPart added = trial.Add(part.Clone());
            AirportTerminals.Snap(added);
            var with = new AirportLayout(a.Type, a.Runway, trial);
            var before = new Dictionary<string, int>();
            foreach (AirportFinding f in AirportReview.Check(a.WholeLayout, null, rules)) Count(before, f);
            foreach (AirportFinding f in AirportReview.Check(with, null, rules)) Take(result, before, f, added.Id);
            if (AtcPlacing.Unused(trial, added))
            {
                // TRANSLATORS: A check of the airport tool: the navigation aid placed is for a better approach than its runway end was built for, so planes cannot use it.
                result.Warn(new AirportFinding(FindingLevel.Warn, Translations.Mark("This runway end is not built for such approaches: it would not be used."), added.Id));
            }

            if (city == null || !Surveyed(part.Kind)) return result;
            city = Near(city, with, added, (rules ?? AerodromeRules.Current).Atc);
            before.Clear();
            foreach (AirportFinding f in AtcSiting.Survey(a.WholeLayout, city, long.MinValue, rules).Findings) Count(before, f);
            foreach (AirportFinding f in AtcSiting.Survey(with, city, long.MinValue, rules).Findings) Take(result, before, f, added.Id);
            return result;
        }

        /// <summary>
        /// The city's obstacles that can matter to a part, so the survey is quick enough to follow
        /// the cursor: round a VOR or radar its zone's (the ones too low to rise into it left out,
        /// its turbines kept), round an ILS its critical area's, for a control unit those among the
        /// control units, the stands and the runway ends they look at.
        /// </summary>
        static AtcObstacleList Near(IAtcObstacles city, AirportLayout layout, AirportPart part, AtcRules r)
        {
            var near = new AtcObstacleList();
            bool radar = part.Kind == AirportPartKind.SurveillanceRadar;
            (float x, float z) = part.At;
            if (part.Kind == AirportPartKind.Ils)
            {
                city.Near(x, z, (float)(r.LocaliserCriticalLengthM + r.LocaliserCriticalHalfM), near.All);
                return near;
            }

            if (!radar && part.Kind != AirportPartKind.Vor)
            {
                x = layout.Runway.CentreX;
                z = layout.Runway.CentreZ;
                double far = 0;
                foreach (AirportPart p in layout.Plan.Parts)
                {
                    bool unit = p.Kind == AirportPartKind.Tower || p.Kind == AirportPartKind.AfisUnit || p.Kind == AirportPartKind.RemoteTowerMast;
                    if (!unit && p.Kind != AirportPartKind.Stand && p.Kind != AirportPartKind.Runway) continue;
                    foreach ((float px, float pz) in p.Points) far = Math.Max(far, (px - x) * (double)(px - x) + (pz - z) * (double)(pz - z));
                }

                city.Near(x, z, (float)Math.Sqrt(far) + ViewMarginM, near.All);
                return near;
            }

            city.Near(x, z, (float)(radar ? Math.Max(r.RadarProtectM, r.RadarTurbineM) : r.VorProtectM), near.All);
            double slope = Math.Tan((radar ? r.RadarProtectDeg : r.VorProtectDeg) * Math.PI / 180);
            near.All.RemoveAll(o => o.Kind != AtcObstacleKind.WindTurbine &&
                                    o.HeightM < Math.Max(0, Math.Sqrt((o.X - x) * (double)(o.X - x) + (o.Z - z) * (double)(o.Z - z)) - o.RadiusM) * slope);
            return near;
        }

        /// <summary>Whether what stands in the city round a part changes what it can do: the towers' view, the navigation aids' zones.</summary>
        public static bool Surveyed(AirportPartKind kind) =>
            kind == AirportPartKind.Tower || kind == AirportPartKind.AfisUnit || kind == AirportPartKind.RemoteTowerMast ||
            kind == AirportPartKind.Ils || kind == AirportPartKind.Vor || kind == AirportPartKind.SurveillanceRadar;

        static string KeyOf(in AirportFinding f) => (int)f.Level + ":" + f.PartId + ":" + f.English;

        static void Count(Dictionary<string, int> into, in AirportFinding f)
        {
            string key = KeyOf(f);
            into.TryGetValue(key, out int n);
            into[key] = n + 1;
        }

        static void Take(PlacingCheck result, Dictionary<string, int> before, in AirportFinding f, int addedId)
        {
            string key = KeyOf(f);
            if (before.TryGetValue(key, out int n) && n > 0)
            {
                before[key] = n - 1;
                return;
            }

            // A refusal is the new part's alone, as the command has it.
            if (f.Level == FindingLevel.Warn) result.Warn(f);
            else if (f.PartId == addedId && result.Refusal == null) result.Refusal = f;
        }

        // ---------------------------------------------------------------- pictures

        /// <summary>
        /// The model an airport tool's picture is of (issue #1428): the tool's id less
        /// <c>transport.airport.</c> to a package asset; null for a tool shown by its
        /// pictogram (a line, or a part with no model: a de-icing pad, an RNAV
        /// procedure).
        /// </summary>
        public static string PictureOf(string toolId)
        {
            const string prefix = "transport.airport.";
            if (toolId == null || !toolId.StartsWith(prefix, StringComparison.Ordinal)) return null;
            string id = toolId.Substring(prefix.Length);
            AirportBuilding b = Building(id);
            if (b != null)
            {
                return b.Kind == AirportPartKind.DeIcingPad ? null : AirportPartCatalog.DefaultAsset(b.Kind, PartOf(b, b.Grades.Length > 0 ? b.Grades[b.First] : 0, CodeLetter.C));
            }

            AtcAid aid = AtcPlacing.Aid(id);
            if (aid != null)
            {
                string asset = AtcParts.DefaultAsset(new AirportPart { Kind = aid.Kind });
                return asset.Length > 0 ? asset : null;
            }

            switch (id)
            {
                case "runway": return AirportPartCatalog.Pack + "runway-threshold";
                case "taxiway": return AirportPartCatalog.Pack + "taxiway-section";
                case "stand": return AirportPartCatalog.Pack + "aircraft-stand";
                case "hydrant": return AirportPartCatalog.Pack + "hydrant-pit";
                case "hall": return AirportPartCatalog.Pack + "terminal-large";
                case "satellite": return AirportPartCatalog.Pack + "terminal-small";
                case "pier": return AirportPartCatalog.Pack + "terminal-pier";
                // Air cargo (#1421): the models the parts are drawn with.
                case "cargo-shed": return AirportCargo.DefaultAsset(AirportPartKind.CargoShed);
                case "cargo-mail": return AirportCargo.DefaultAsset(AirportPartKind.MailCentre);
                case "cargo-room": return AirportCargo.DefaultAsset(AirportPartKind.ColdRoom);
                case "cargo-docks": return AirportCargo.DefaultAsset(AirportPartKind.TruckDocks);
                case "cargo-highbay": return AirportCargo.DefaultAsset(AirportPartKind.HighBay);
                case "cargo-sort": return AirportCargo.DefaultAsset(AirportPartKind.SortHub);
                case "cargo-stand": return AirportPartCatalog.Pack + "aircraft-stand";
                default: return null;
            }
        }
    }
}
