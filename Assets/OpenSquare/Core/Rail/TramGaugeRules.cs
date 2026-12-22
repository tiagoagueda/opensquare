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

        /// <summary>Philadelphia's trolleys, 1581 mm, and Pittsburgh's and New Orleans' 1588 mm (5 ft 2.5 in). Both are called Pennsylvania trolley gauge, but no source was found for trams running on both, so each is its own (#1276).</summary>
        public const int PhiladelphiaGaugeMm = 1581;
        public const int PittsburghGaugeMm = 1588;

        /// <summary>
        /// The gauges tram track is offered in besides standard gauge, narrowest first: Lisbon 900, the
        /// metre, cape and Iberian gauges main lines use, and 1445 (Milan), 1495 (Toronto), 1520 and
        /// 1524 (Russia and neighbours; Helsinki's trams are 1000 mm, #1257), 1581 mm (Philadelphia), 1588 mm (Pittsburgh, New Orleans);
        /// and 950 (Cagliari, Sassari), 1450 (Dresden) and 1458 mm (Leipzig), gauges of their own (#1277).
        /// </summary>
        public static readonly int[] OfferedGauges =
        {
            RailRules.LisbonGaugeMm, ItalianGaugeMm, RailRules.MetreGaugeMm, RailRules.CapeGaugeMm, MilanGaugeMm, DresdenGaugeMm, LeipzigGaugeMm, TorontoGaugeMm,
            RailRules.RussianGaugeMm, RailRules.FinnishGaugeMm, PhiladelphiaGaugeMm, PittsburghGaugeMm, RailRules.IberianGaugeMm,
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

        /// <summary>Tightest curve on the open line of tram track of a gauge narrower than 1000 mm, metres: Lisbon's corner of R. Vítor Cordon (900 mm), about 10.5 m as measured on OpenStreetMap's drawing of it (#1257's fixture; #1276). Not a published limit: no network was found to publish one.</summary>
        public const float NarrowestMinRadius = 10.5f;

        /// <summary>Tightest curve of tram track of 1000 mm up to standard gauge, metres: Zürich's network (1000 mm) allows 14.5 m (VBZ network access conditions, 2024); De Lijn's Flexity 2, also 1000 mm, 16 m.</summary>
        public const float NarrowMinRadius = 14.5f;

        /// <summary>Steepest grade of the narrowest tram track (900 to 914 mm), a fraction: Calçada de São Francisco, Lisbon (28E) climbs 13.8 %, the steepest adhesion railway (Guinness World Records).</summary>
        public const float NarrowestMaxGrade = 0.138f;

        /// <summary>Steepest grade of other narrow tram track, a fraction: 10 %, which Île-de-France Mobilités calls the most a new line may take (Sheffield climbs 10 %).</summary>
        public const float NarrowMaxGrade = 0.10f;

        /// <summary>
        /// Figures of one gauge from standard gauge up (#1276), each from a source named in docs/TRANSIT.md, "Tram
        /// gauges and what they allow": the tightest curve, metres, and the steepest grade, a fraction; 0 where none was found.
        /// </summary>
        static (float radius, float grade) SourcedFigures(int gaugeMm) => gaugeMm switch
        {
            MilanGaugeMm => (17f, 0f),              // Stadler's data sheet of Milan's Tramlink
            DresdenGaugeMm => (0f, 0.08f),          // DVB's brochure on its NGT DX DD trams
            TorontoGaugeMm => (11f, 0.08f),         // NACTO-hosted circulator guidelines (2007); Railway Age on Toronto's Flexity Outlook
            RailRules.RussianGaugeMm => (20f, 0.09f), // Russia's SP 98.13330.2018: in cramped conditions, and the general limit of grade
            RailRules.FinnishGaugeMm => (20f, 0.09f), // the same: its trams' gauge is 1524 mm, 1520 mm allowed
            PhiladelphiaGaugeMm => (10.8f, 0f),     // the 2007 guidelines
            PittsburghGaugeMm => (12.2f, 0.10f),    // New Orleans' 40 ft (RTA, 2026); Pittsburgh's Allentown line, about 10 %
            _ => (0f, 0f),
        };

        /// <summary>Whether tram track of this gauge counts as narrow gauge: narrower than standard gauge, but not a small variation of it (1432 mm).</summary>
        public static bool IsNarrow(int gaugeMm) => gaugeMm > 0 && !CentralRail.Is(gaugeMm) && gaugeMm < RailRules.MinStandardFamilyMm;

        /// <summary>
        /// The tightest curve of tram track of a gauge on the open line, metres, where the rules give
        /// <paramref name="rulesRadius"/> (<see cref="RailKindRules.AbsoluteMinRadius"/>): the smaller of the two for a gauge with a figure
        /// (narrow gauge, and the wider ones of <see cref="SourcedFigures"/>). None given, standard gauge or a gauge with none: the rules' own.
        /// </summary>
        public static float MinRadius(float rulesRadius, int gaugeMm)
        {
            if (CentralRail.Is(gaugeMm)) return Math.Min(rulesRadius, CentralRail.TightestCurveMetres);   // #1261: its own figure, not a narrow gauge's
            if (!IsNarrow(gaugeMm))
            {
                float sourced = SourcedFigures(gaugeMm).radius;
                return sourced > 0f ? Math.Min(rulesRadius, sourced) : rulesRadius;
            }

            float figure = gaugeMm < RailRules.MetreGaugeMm ? NarrowestMinRadius : NarrowMinRadius;
            return Math.Min(rulesRadius, figure);
        }

        /// <summary>The tightest curve on the open line for tram track of a gauge in the rules in force, metres.</summary>
        public static float MinRadius(RailRules rules, int gaugeMm) => MinRadius(rules.Kind(RailKind.LightRail).AbsoluteMinRadius, gaugeMm);

        /// <summary>
        /// The steepest grade of tram track of a gauge, a fraction, where the rules give <paramref name="rulesGrade"/>
        /// (<see cref="RailKindRules.MaxGrade"/>): the larger of the two for a gauge with a figure, the rules' own otherwise.
        /// </summary>
        public static float MaxGrade(float rulesGrade, int gaugeMm)
        {
            if (CentralRail.Is(gaugeMm)) return Math.Max(rulesGrade, CentralRail.SteepestGradePercent / 100f);   // #1261
            if (!IsNarrow(gaugeMm)) return Math.Max(rulesGrade, SourcedFigures(gaugeMm).grade);
            return Math.Max(rulesGrade, gaugeMm <= SteepestNarrowMm ? NarrowestMaxGrade : NarrowMaxGrade);
        }

        /// <summary>The steepest grade of tram track of a gauge in the rules in force, a fraction.</summary>
        public static float MaxGrade(RailRules rules, int gaugeMm) => MaxGrade(rules.Kind(RailKind.LightRail).MaxGrade, gaugeMm);

        /// <summary>
        /// The fastest a tram takes a curve of <paramref name="radius"/> laid level on track of a gauge, m/s (#1308).
        /// What limits it is the sideways push on its passengers, v²/R, at most what the rules' cant deficiency
        /// stands for (100 mm on standard gauge: 0.65 m/s²). That push depends on no gauge: on a narrow track
        /// the same push is fewer millimetres of cant (the 11.8 of <see cref="RailRules.LevelCurveSpeed"/>
        /// falls with the gauge, and so do the millimetres allowed), and even 900 mm track is far from
        /// overturning at it. A central guide rail's tram on tyres keeps to the same comfort. So every gauge
        /// gets the standard figure; a gauge that needs its own is given it here.
        /// </summary>
        public static float LevelCurveSpeed(RailRules rules, float radius, int gaugeMm) => rules.LevelCurveSpeed(RailKind.LightRail, radius);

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
