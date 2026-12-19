using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Rail
{
    /// <summary>
    /// The gauges tram and light-rail track is built to worldwide, and what each allows (#1260): the
    /// gauges the light-rail kind is offered in, and per gauge the tightest curve and steepest grade
    /// of tram track. Narrow gauge turns tighter and climbs steeper, as Lisbon's 900 mm trams do.
    /// Figures are those of docs/TRANSIT.md, "Tram figures and the Lisbon corner fixture" (#1257).
    /// Pure; the track's rules (<see cref="RailRules"/>) are the starting point, so a ruleset that
    /// sets a limit still has the last word where it is wider than the figure here.
    /// </summary>
    public static class TramGaugeRules
    {
        /// <summary>Milan, Turin and Rome: 1445 mm, a small variation of standard gauge whose trains work on it (#1151).</summary>
        public const int MilanGaugeMm = 1445;

        /// <summary>Dresden's trams: 1450 mm (#1277), a gauge of its own: no source says its trams and others' share track.</summary>
        public const int DresdenGaugeMm = 1450;

        /// <summary>Leipzig's trams: 1458 mm (#1277), of no family either.</summary>
        public const int LeipzigGaugeMm = 1458;

        /// <summary>Italian "metre gauge": 950 mm between the rails' inner edges (#1277): Cagliari's and Sassari's trams, Sardinia's and Etna's railways.</summary>
        public const int ItalianGaugeMm = 950;

        /// <summary>Toronto's streetcars: 1495 mm (4 ft 10 7/8 in), wider than standard gauge and of no family.</summary>
        public const int TorontoGaugeMm = 1495;

        /// <summary>Philadelphia's trolleys, 1581 mm, and Pittsburgh's and New Orleans' 1588 mm (5 ft 2.5 in): the Pennsylvania trolley gauge. Their trams interwork: the rules' gauge families have them together (#1260; judged from their near-equal width, not sourced).</summary>
        public const int PhiladelphiaGaugeMm = 1581;
        public const int PittsburghGaugeMm = 1588;

        /// <summary>
        /// The gauges tram track is offered in besides standard gauge, narrowest first: Lisbon 900, the
        /// metre, cape and Iberian gauges main lines use, and 1445 (Milan), 1495 (Toronto), 1520 and
        /// 1524 (Russia and neighbours; Helsinki's trams are 1000 mm, #1257), 1588 mm (Pittsburgh, New Orleans);
        /// and 950 (Cagliari, Sassari), 1450 (Dresden) and 1458 mm (Leipzig), gauges of their own (#1277).
        /// </summary>
        public static readonly int[] OfferedGauges =
        {
            RailRules.LisbonGaugeMm, ItalianGaugeMm, RailRules.MetreGaugeMm, RailRules.CapeGaugeMm, MilanGaugeMm, DresdenGaugeMm, LeipzigGaugeMm, TorontoGaugeMm,
            RailRules.RussianGaugeMm, RailRules.FinnishGaugeMm, PittsburghGaugeMm, RailRules.IberianGaugeMm,
        };

        /// <summary>
        /// Every gauge a tram network is known to use (docs/TRANSIT.md), standard gauge included: the map
        /// import lays one of these as it is when it is offered, else as the offered gauge of its family.
        /// </summary>
        public static readonly int[] KnownGauges =
        {
            900, 914, 950, 1000, 1009, 1067, 1100, 1372, 1435, 1445, 1450, 1458, 1495, 1520, 1524, 1581, 1588, 1668,
        };

        /// <summary>Gauges up to this are the narrowest: Lisbon (900 mm, 13.8 %), Linz (900 mm, 11.6 %), Sóller (914 mm).</summary>
        public const int SteepestNarrowMm = 914;

        /// <summary>Tightest curve on the open line of tram track of a gauge narrower than 1000 mm, metres. An estimate: Lisbon's two-axle tram (8.385 m, wheelbase 1.981 m) swings its corners out 0.61 m at 12 m; no network publishes a figure.</summary>
        public const float NarrowestMinRadius = 12f;

        /// <summary>Tightest curve of tram track of 1000 mm up to standard gauge, metres: Zürich's network (1000 mm) allows 14.5 m (VBZ network access conditions, 2024); De Lijn's Flexity 2, also 1000 mm, 16 m.</summary>
        public const float NarrowMinRadius = 14.5f;

        /// <summary>Steepest grade of the narrowest tram track (900 to 914 mm), a fraction: Calçada de São Francisco, Lisbon (28E) climbs 13.8 %, the steepest adhesion railway (Guinness World Records).</summary>
        public const float NarrowestMaxGrade = 0.138f;

        /// <summary>Steepest grade of other narrow tram track, a fraction: 10 %, which Île-de-France Mobilités calls the most a new line may take (Sheffield climbs 10 %).</summary>
        public const float NarrowMaxGrade = 0.10f;

        /// <summary>Whether tram track of this gauge counts as narrow gauge: narrower than standard gauge, but not a small variation of it (1432 mm).</summary>
        public static bool IsNarrow(int gaugeMm) => gaugeMm > 0 && !CentralRail.Is(gaugeMm) && gaugeMm < RailRules.MinStandardFamilyMm;

        /// <summary>
        /// The tightest curve of tram track of a gauge on the open line, metres, where the rules give
        /// <paramref name="rulesRadius"/> (<see cref="RailKindRules.AbsoluteMinRadius"/>): the smaller of the two for narrow gauge.
        /// None given or standard gauge and wider: the rules' own.
        /// </summary>
        public static float MinRadius(float rulesRadius, int gaugeMm)
        {
            if (CentralRail.Is(gaugeMm)) return Math.Min(rulesRadius, CentralRail.TightestCurveMetres);   // #1261: its own figure, not a narrow gauge's
            if (!IsNarrow(gaugeMm)) return rulesRadius;
            float figure = gaugeMm < RailRules.MetreGaugeMm ? NarrowestMinRadius : NarrowMinRadius;
            return Math.Min(rulesRadius, figure);
        }

        /// <summary>The tightest curve on the open line for tram track of a gauge in the rules in force, metres.</summary>
        public static float MinRadius(RailRules rules, int gaugeMm) => MinRadius(rules.Kind(RailKind.LightRail).AbsoluteMinRadius, gaugeMm);

        /// <summary>
        /// The steepest grade of tram track of a gauge, a fraction, where the rules give <paramref name="rulesGrade"/>
        /// (<see cref="RailKindRules.MaxGrade"/>): the larger of the two for narrow gauge, the rules' own otherwise.
        /// </summary>
        public static float MaxGrade(float rulesGrade, int gaugeMm)
        {
            if (CentralRail.Is(gaugeMm)) return Math.Max(rulesGrade, CentralRail.SteepestGradePercent / 100f);   // #1261
            if (!IsNarrow(gaugeMm)) return rulesGrade;
            return Math.Max(rulesGrade, gaugeMm <= SteepestNarrowMm ? NarrowestMaxGrade : NarrowMaxGrade);
        }

        /// <summary>The steepest grade of tram track of a gauge in the rules in force, a fraction.</summary>
        public static float MaxGrade(RailRules rules, int gaugeMm) => MaxGrade(rules.Kind(RailKind.LightRail).MaxGrade, gaugeMm);

        /// <summary>Whether a tram of one gauge runs on tram track of another: the same, or one of its family (<see cref="RailRules.GaugesWork"/>).</summary>
        public static bool Interworks(RailRules rules, int tramMm, int trackMm) => rules.GaugesWork(tramMm, trackMm);

        /// <summary>
        /// The tram gauges a little or somewhat wider than standard gauge that standard-gauge trams are also
        /// built to (<see cref="BuiltTo"/>). Russia's gauges are not here: a change of bogies serves them (<see cref="RailRules.Regauges"/>).
        /// </summary>
        static readonly int[] s_WiderTramGauges = { DresdenGaugeMm, LeipzigGaugeMm, TorontoGaugeMm, PhiladelphiaGaugeMm, PittsburghGaugeMm };

        /// <summary>
        /// Whether a tram designed for one gauge is also built to another (#1277): makers build their
        /// standard trams to the gauge of the network that orders them (Bombardier's Flexity Outlook at
        /// 1495 mm for Toronto, Stadler's Tramlink at 1445 mm for Milan). Here a tram of standard gauge or its
        /// family is offered in the wider gauges only trams use (1450, 1458, 1495, 1581, 1588 mm), and a metre-gauge tram
        /// in 950 mm. Which gauges is the game's judgement. It is another build, not one tram running on both:
        /// for that, see <see cref="Interworks"/>.
        /// </summary>
        public static bool BuiltTo(RailRules rules, int tramMm, int trackMm) =>
            (Array.IndexOf(s_WiderTramGauges, trackMm) >= 0 && rules.GaugesWork(tramMm, RailRules.StandardGaugeMm)) ||
            (trackMm == ItalianGaugeMm && tramMm == RailRules.MetreGaugeMm);

        /// <summary>The gauges tram track is offered in under these rules, narrowest first.</summary>
        public static List<int> Offered(RailRules rules)
        {
            List<int> gauges = rules.GaugesOf(RailKind.LightRail);
            gauges.Sort();
            return gauges;
        }
    }
}
