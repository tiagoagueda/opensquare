using System;
using System.Collections.Generic;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The airport buildings' tools (issue #1428; docs/AVIATION.md "Placing and
    /// changing"): the tower, the fire station, the de-icing pad, the fuel farm,
    /// the bowser bay, the hangar and the windsock, each by its picture. The
    /// footprint is drawn on the ground from the first hover, snapped to the
    /// airport's grid of bays (decision AC15), with its grade from the submenu or
    /// the size keys, and the card by the cursor says what the airport's checks
    /// refuse and warn of. The logic is <see cref="AirportPlacing"/>'s; the checks
    /// that count and the money are the command's.
    /// </summary>
    public static partial class PathToolsHud
    {
        /// <summary>The most warnings on the card by the cursor; the rest are counted.</summary>
        const int WarningsShown = 5;

        /// <summary>The grade picked of each building and navigation aid with grades: an index into its grades, by the end of its tool's id.</summary>
        static readonly Dictionary<string, int> s_AirportGrades = new Dictionary<string, int>(StringComparer.Ordinal);

        static IAtcObstacles s_City;
        static float s_CityAt = float.NegativeInfinity, s_CityAsked = float.NegativeInfinity;

        /// <summary>Adds the building tools and their grades' rows to <paramref name="group"/>.</summary>
        static void AirportBuildingTools(string group, Action<PathToolSpec, string, int, string, IconKind, string> add)
        {
            string feature = OpenSquare.Core.Rules.Features.Airport;
            foreach (AirportBuilding b in AirportPlacing.Buildings)
            {
                (string name, IconKind icon) = BuildingName(b.Kind);
                add(AirportBuildingTool(b), group, 47, name, icon, feature);
            }

            // TRANSLATORS: How to use an airport tool, shown while it is picked.
            add(PartTool("transport.airport.hydrant", Translations.Mark("Click along the fuel pipe under the apron, from the fuel farm past the stands; Enter finishes it."),
                2, 64, 2f, points => Shape(AirportPartKind.HydrantLine, points)), group, 47,
                // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws the fuel pipe under the apron that feeds the stands. Short text: keep the translation short too
                Translations.Mark("Airport: draw a hydrant line"), IconKind.Gas, feature);

            // TRANSLATORS: The mouse-over of a row in the airport tool's submenu; a click on it takes the next value.
            GradeOption(group, 420, "tower", "How tall the control tower placed is: click for the next", IconKind.Raise, g => DisplayUnits.Height(g));
            // TRANSLATORS: The mouse-over of a row in the airport tool's submenu; a click on it takes the next value. A fire category (3 to 10) is how large an aircraft the station can cover.
            GradeOption(group, 421, "firestation", "The fire category of the station placed (the largest aircraft it covers): click for the next", IconKind.Critical, g => DisplayUnits.Number(g));
            // TRANSLATORS: In the airport tool's submenu: how many tanks the fuel farm placed has. Short text: keep the translation short too
            GradeOption(group, 422, "fuelfarm", "The tanks of the fuel farm placed: click for the next", IconKind.Tank, g => Translations.N(g, "{0} tank", "{0} tanks"));
            // TRANSLATORS: In the airport tool's submenu: how many fuel lorries the bay placed has. Short text: keep the translation short too
            GradeOption(group, 423, "bowserbay", "The fuel lorries of the bay placed: click for the next", IconKind.Freight, g => Translations.N(g, "{0} lorry", "{0} lorries"));
            // TRANSLATORS: The mouse-over of a row in the airport tool's submenu; a click on it takes the next value.
            GradeOption(group, 424, "windsock", "Whether the windsock placed is lit (flights at night need a lit one): click to change", IconKind.Moon,
                // TRANSLATORS: "lit": In the airport tool's submenu: a windsock with lamps. Short text: keep the translation short too | "unlit": In the airport tool's submenu: a windsock without lamps. Short text: keep the translation short too
                g => g > 0 ? Translations.T("lit") : Translations.T("unlit"));
        }

        /// <summary>A building's name on mouse-over and its pictogram until its picture is there.</summary>
        static (string name, IconKind icon) BuildingName(AirportPartKind kind) => kind switch
        {
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places the air traffic control tower. Short text: keep the translation short too
            AirportPartKind.Tower => (Translations.Mark("Airport: place a control tower"), IconKind.RadioTower),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places the airport's own fire station. Short text: keep the translation short too
            AirportPartKind.FireStation => (Translations.Mark("Airport: place a fire station"), IconKind.Critical),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places a pad where planes are cleared of ice before take-off. Short text: keep the translation short too
            AirportPartKind.DeIcingPad => (Translations.Mark("Airport: place a de-icing pad"), IconKind.Snow),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places a fuel farm (tanks in a bund) on an airport of parts. Short text: keep the translation short too
            AirportPartKind.FuelFarm => (Translations.Mark("Airport: place a fuel farm"), IconKind.Tank),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places the bay where the airport's fuel lorries stand. Short text: keep the translation short too
            AirportPartKind.BowserBay => (Translations.Mark("Airport: place a fuel lorry bay"), IconKind.Freight),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: draws an aircraft hangar. Short text: keep the translation short too
            AirportPartKind.Hangar => (Translations.Mark("Airport: draw a hangar"), IconKind.Warehouse),
            // TRANSLATORS: The name of an airport tool, shown on mouse-over: places a windsock. Short text: keep the translation short too
            _ => (Translations.Mark("Airport: place a windsock"), IconKind.Wind),
        };

        // ---------------------------------------------------------------- grades

        static int[] GradesOf(string id) => AirportPlacing.Building(id)?.Grades ?? AtcPlacing.Aid(id)?.Grades ?? Array.Empty<int>();

        static int GradeIndex(string id) => s_AirportGrades.TryGetValue(id, out int i) ? i : AirportPlacing.Building(id)?.First ?? 0;

        /// <summary>The grade picked of a building or aid (0 for one with none).</summary>
        static int GradeOf(string id)
        {
            int[] grades = GradesOf(id);
            return grades.Length == 0 ? 0 : grades[math.clamp(GradeIndex(id), 0, grades.Length - 1)];
        }

        static void StepGrade(string id, int step)
        {
            int n = GradesOf(id).Length;
            if (n > 0) s_AirportGrades[id] = math.clamp(GradeIndex(id) + step, 0, n - 1);
        }

        /// <summary>A submenu row showing a building's or aid's grade; a click takes the next, round and round.</summary>
        static void GradeOption(string group, int order, string id, [Localised] string name, IconKind icon, Func<int, string> value) =>
            WorksOption(group, "airport", order, "transport.airport.option." + id, name, icon, () => value(GradeOf(id)),
                () => s_AirportGrades[id] = (GradeIndex(id) + 1) % Math.Max(1, GradesOf(id).Length));

        // ---------------------------------------------------------------- the tools

        static List<(float x, float z)> Flat(IReadOnlyList<float3> points)
        {
            var list = new List<(float x, float z)>(points.Count);
            foreach (float3 p in points) list.Add((p.x, p.z));
            return list;
        }

        static PathToolSpec AirportBuildingTool(AirportBuilding b)
        {
            AirportPart Make(Core.Air.Airport a, IReadOnlyList<float3> points)
            {
                AirportPart part = AirportPlacing.PartOf(b, GradeOf(b.Id), s_StandLetter);
                return b.Drawn ? AirportPlacing.Draw(a.WholeLayout, part, Flat(points)) : AirportPlacing.Place(a.WholeLayout, part, Flat(points));
            }

            string instructions = b.Drawn
                // TRANSLATORS: How to use an airport tool, shown while it is picked. It is a hangar; bays are the squares of the building grid.
                ? Translations.Mark("Click the two ends of its front, then how deep it is: it snaps to the airport's bays.")
                : b.Kind == AirportPartKind.DeIcingPad
                    // TRANSLATORS: How to use an airport tool, shown while it is picked. Bays are the squares of the building grid; the code letter (A to F) is the size of aircraft.
                    ? Translations.Mark("Click where it goes, then the way it faces: it snaps to the airport's bays. The submenu sets its code letter.")
                    // TRANSLATORS: How to use an airport tool, shown while it is picked. Bays are the squares of the building grid; [ and ] are keys.
                    : Translations.Mark("Click where it goes, then the way it faces: it snaps to the airport's bays. The submenu, or [ and ], sets its size.");
            PathToolSpec spec = LaidOutTool("transport.airport." + b.Id, instructions, b.Drawn ? 3 : 1, b.Drawn ? 3 : 2, 0f, Make,
                (a, p) => b.Kind == AirportPartKind.Tower ? AtcPlacing.Zones(a.WholeLayout, p) : AirportPlacing.PlotLines(p));
            if (b.Grades.Length > 1) spec.ResizeRing = step => StepGrade(b.Id, step);
            return spec;
        }

        /// <summary>The airport of parts a click is for (with <paramref name="reachM"/>, the nearest within it), or null and why not.</summary>
        static Core.Air.Airport AirportFor(EntityManager em, IReadOnlyList<float3> points, float reachM, out string reason)
        {
            reason = null;
            bool legacy = false;
            Core.Air.Airport a = points.Count > 0 ? AirportPlacing.AirportFor(AirportEditor.Book(em), points[0].x, points[0].z, reachM, out legacy) : null;
            if (a != null) return a;
            // TRANSLATORS: Refusals of the airport tools: an airport of the old kind has to be converted first; or the click is on no airport.
            reason = legacy ? Translations.Mark("Convert the airport to parts first.") : Translations.Mark("Start on an airport.");
            return null;
        }

        /// <summary>
        /// A tool whose part is laid out by the airport it is for (snapped to its bays or its runway end),
        /// drawn from the first hover by <paramref name="lines"/>, checked and warned of as it moves.
        /// </summary>
        static PathToolSpec LaidOutTool(string id, [Localised] string instructions, int minPoints, int maxPoints, float reachM,
            Func<Core.Air.Airport, IReadOnlyList<float3>, AirportPart> make, Func<Core.Air.Airport, AirportPart, List<PlacingLine>> lines,
            Func<Core.Air.Airport, AirportPart, string> refuse = null) => new PathToolSpec
        {
            Id = id,
            MinPoints = minPoints,
            MaxPoints = maxPoints,
            HalfWidth = 1f,
            OverlayHalfWidth = 0.6f,
            Instructions = instructions,
            Check = (em, points, _) =>
            {
                Core.Air.Airport a = AirportFor(em, points, reachM, out string where);
                if (a == null) return (where, null);
                AirportPart part = make(a, points);
                string reason = refuse?.Invoke(a, part);
                return reason != null ? (reason, null) : CheckAndQuote(em, a, part);
            },
            Overlay = (em, points) =>
            {
                Core.Air.Airport a = AirportFor(em, points, reachM, out string _);
                if (a == null) return null;
                var segments = new List<(float2 a, float2 b)>();
                foreach (PlacingLine l in lines(a, make(a, points))) segments.Add((new float2(l.X0, l.Z0), new float2(l.X1, l.Z1)));
                return segments;
            },
            Make = (points, _) =>
            {
                World world = World.DefaultGameObjectInjectionWorld;
                Core.Air.Airport a = world == null ? null : AirportFor(world.EntityManager, points, reachM, out string _);
                return a == null ? null : new AddAirportPartCommand(a.Number, make(a, points), Editor, s_LevelGround);
            },
            Result = PartResult,
        };

        /// <summary>
        /// A part's refusal, or its price with what the checks warn of: on ground levelled for it while the submenu's
        /// option is on (issue #1429), else with the offer to level it.
        /// </summary>
        static (string error, string info) CheckAndQuote(EntityManager em, Core.Air.Airport a, AirportPart part)
        {
            string reason = AirportEditor.CheckPart(em, a, part, Editor, s_LevelGround, out AirportEditor.Levelling levelling);
            if (reason != null)
            {
                return (WithLevelOffer(reason, () => (AirportEditor.CheckPart(em, a, part.Clone(), Editor, true, out AirportEditor.Levelling l), l)), null);
            }

            reason = Unpaid(em, a, part, levelling);
            return reason != null ? (reason, null) : (null, Quote(em, a, part, GradingQuote(levelling, levelling != null ? null : AirportEditor.PartGradientFindings(a, part))));
        }

        /// <summary>Why the city's money refuses a part and the earthworks for it, as the command asks it (untranslated), or null.</summary>
        static string Unpaid(EntityManager em, Core.Air.Airport a, AirportPart part, AirportEditor.Levelling levelling) =>
            // TRANSLATORS: Refusal of the airport tools: the part costs more than the city has.
            Editor || CityAffords(AirportPartCatalog.PriceCents(part) + AirportEditor.PartWoodCents(a, part) + (levelling == null ? 0 : levelling.Cents + AirportEditor.UnchargedEarthworksCents(em))) ? null : Translations.Mark("The city cannot afford it.");

        /// <summary>What the applied command says: why not, or that it is built and what it cost.</summary>
        static string PartResult(ISimCommand c) => c is AddAirportPartCommand add && (add.Added != 0 || add.Reason != null)
            // TRANSLATORS: "Built." is shown after an airport part (taxiway, apron, stand) is placed, followed by its price.
            ? add.Reason != null ? Translations.T(add.Reason) : Translations.T("Built.") + Cost(add.CostCents + add.EarthworksCents)
            : null;

        // ---------------------------------------------------------------- the card by the cursor

        /// <summary>What a part would cost with its earthworks or gradients (<paramref name="grading"/>), and under it what the airport's checks would warn of.</summary>
        static string Quote(EntityManager em, Core.Air.Airport a, AirportPart part, string grading)
        {
            PlacingCheck check = AirportPlacing.Check(a, part, AirportPlacing.Surveyed(part.Kind) ? City(em) : null);
            long wood = AirportEditor.PartWoodCents(a, part); // #1823
            return Money(AirportPartCatalog.PriceCents(part) + wood) + WoodQuote(wood) + grading + PairLines(a, part) + WarningLines(check.Warnings) + FuelPartWarnings(em, a, part);
        }

        /// <summary>What of a price is for felling the wood on the ground (issue #1823), or empty.</summary>
        static string WoodQuote(long cents) =>
            Editor || cents <= 0 ? string.Empty
                // TRANSLATORS: Added to the price of an airport or a part of one that stands on woodland. {0} is an amount of money, part of the price
                : " " + Translations.T("{0} of it for felling the wood.", Money(cents));

        /// <summary>For a runway: how it would work with each of the airport's others (issue #1447), one a line.</summary>
        static string PairLines(Core.Air.Airport a, AirportPart part)
        {
            if (part.Kind != AirportPartKind.Runway) return string.Empty;
            AirportPlan trial = a.Plan.Clone();
            AirportPart added = trial.Add(part.Clone());
            var layout = new AirportLayout(a.Type, a.Runway, trial);
            string name = RunwayMarks.NameOf(layout, added.Id);
            var text = new StringBuilder();
            foreach (RunwayPairMark p in RunwayMarks.Pairs(layout))
            {
                if (p.B == name) text.Append('\n').Append(AirspaceText.Pair(p));
            }

            return text.ToString();
        }

        /// <summary>The checks' warnings, one a line, each with how many parts it is about when more than one.</summary>
        static string WarningLines(IReadOnlyList<(AirportFinding finding, int times)> warnings)
        {
            var text = new StringBuilder();
            for (int i = 0; i < warnings.Count && i < WarningsShown; i++)
            {
                (AirportFinding f, int times) = warnings[i];
                text.Append("\n! ").Append(Translations.T(f.Message, f.Args));
                if (times > 1) text.Append(" (").Append(DisplayUnits.Number(times)).Append(')');
            }

            // TRANSLATORS: On the card by the cursor of the airport tool, under its warnings: how many more there are. {0} is the count
            if (warnings.Count > WarningsShown) text.Append('\n').Append(Translations.N(warnings.Count - WarningsShown, "and {0} more warning", "and {0} more warnings"));
            return text.ToString();
        }

        /// <summary>
        /// The city's buildings and wind turbines, gathered when a tool starts to ask and once a minute while it goes on:
        /// every building of a big city is gone through, too long to do again and again under the cursor.
        /// </summary>
        static IAtcObstacles City(EntityManager em)
        {
            float now = Time.unscaledTime;
            if (s_City == null || now - s_CityAsked > 5f || now - s_CityAt > 60f || now < s_CityAt)
            {
                s_City = AirportSystem.CityObstacles(em);
                s_CityAt = now;
            }

            s_CityAsked = now;

            return s_City;
        }

        // ---------------------------------------------------------------- pictures

        /// <summary>Gives the airport's tools the pictures of their models and the prices of what they place, for the tiles (issue #1428).</summary>
        static void AirportPictures()
        {
            const string prefix = "transport.airport.";
            foreach (HudTool tool in HudRegistry.Tools)
            {
                if (tool.Id == null || !tool.Id.StartsWith(prefix, StringComparison.Ordinal)) continue;
                tool.PictureAsset ??= AirportPlacing.PictureOf(tool.Id);
                string id = tool.Id.Substring(prefix.Length);
                AirportBuilding b = AirportPlacing.Building(id);
                AtcAid aid = b == null ? AtcPlacing.Aid(id) : null;
                // A hangar costs by its drawn size.
                if (b != null && !b.Drawn) tool.Price = () => HudPrice.Each(AirportPartCatalog.PriceCents(AirportPlacing.PartOf(b, GradeOf(id), s_StandLetter)));
                else if (aid != null) tool.Price = () => HudPrice.Each(AirportPartCatalog.PriceCents(new AirportPart { Kind = aid.Kind, Value = GradeOf(id) }));
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetAirportTools()
        {
            s_AirportGrades.Clear();
            s_City = null;
            s_CityAt = s_CityAsked = float.NegativeInfinity;
        }
    }
}
