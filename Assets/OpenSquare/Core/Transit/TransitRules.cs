using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Transit
{
    /// <summary>
    /// The rules of public transport in the game in progress: fares, how
    /// people choose a mode, the operators and who runs each mode. Read from
    /// the ruleset's <c>transit</c> table when one is activated (see
    /// docs/RULESETS.md); <see cref="Default"/> until then: the municipality
    /// runs the buses through its own company, at Portuguese and European
    /// prices of 2024.
    /// </summary>
    public sealed class TransitRules
    {
        static TransitRules s_Current;

        public static TransitRules Current
        {
            get => s_Current ??= Default();
            set => s_Current = value;
        }

        public FareRules Fares = new FareRules();
        public ModeChoiceParams ModeChoice = new ModeChoiceParams();

        /// <summary>Taxi licences and the meter (issue #184), from <c>transit.taxis</c>.</summary>
        public TaxiRules Taxis = new TaxiRules();

        /// <summary>Shared bikes and e-scooters: operator, fares, stocking and rebalancing (issue #175), from <c>transit.bike_share</c>.</summary>
        public BikeShareRules BikeShare = new BikeShareRules();

        /// <summary>Ride-hailing, robotaxis, car sharing and self-driving cars (issues #422 to #424), from <c>transit.on_demand</c>.</summary>
        public OnDemandRules OnDemand = new OnDemandRules();

        /// <summary>Helicopter flight paths over the dense town (issue #425), from <c>transit.helicopters</c>.</summary>
        public HelicopterRules Helicopters = new HelicopterRules();

        /// <summary>Car shuttles' check-in, boarding and fares (issue #1197), from <c>transit.car_shuttles</c>.</summary>
        public ShuttleRules CarShuttles = new ShuttleRules();

        List<TransitOperator> m_Operators = new List<TransitOperator>();
        Dictionary<TransitMode, string> m_DefaultOperator = new Dictionary<TransitMode, string>();

        /// <summary>Longest people wait at a stop before giving up and going another way, seconds of the movement clock.</summary>
        public int MaxWaitSeconds = 30 * 60;

        /// <summary>
        /// How far along the street the stop on the other side may be for a line out and back to call there on its way
        /// back (#1321), metres. Bus stop guides stagger the two stops of a pair tail to tail, or put each past the same
        /// junction: some 30 m each side of it and the crossing between. Less than half of the 250 to 400 m between
        /// stops, so the other side of one stop is never the next one's.
        /// </summary>
        public float WayBackStopMetres = 100f;

        /// <summary>
        /// Seconds a bus or tram may lose going round to the lane or track beside a stop (#1321): more, and it calls
        /// from across the street, as it does where no way leads to that side.
        /// </summary>
        public int OwnSideDetourSeconds = 120;

        /// <summary>
        /// What a company running trains on the main lines (commuter, intercity and high-speed rail) pays the railway's
        /// infrastructure manager per train-km, cents (issue #1411, <c>track_access_per_km</c>): booked in the company's
        /// own accounts, and paid by the town's budget for its own company's trains. In a company's own tunnel it goes to
        /// that company (issue #1414, <see cref="Core.Politics.TrackAccess"/>). European charges run from about 1 to 8 euros a train-km.
        /// </summary>
        public long TrackAccessPerKmCents = 300;

        /// <summary>Whether a mode's trains run on the main lines, where track access is charged.</summary>
        public static bool PaysTrackAccess(TransitMode mode) =>
            mode == TransitMode.CommuterRail || mode == TransitMode.HeavyRail || mode == TransitMode.HighSpeedRail;

        public IReadOnlyList<TransitOperator> Operators => m_Operators;

        public TransitOperator Operator(string id)
        {
            foreach (TransitOperator o in m_Operators)
            {
                if (o.Id == id)
                {
                    return o;
                }
            }

            return null;
        }

        public void SetOperator(TransitOperator op)
        {
            if (op?.Id == null)
            {
                throw new ArgumentNullException(nameof(op));
            }

            m_Operators.RemoveAll(o => o.Id == op.Id);
            m_Operators.Add(op);
        }

        /// <summary>A copy whose operators and tables can be replaced without changing these (issue #1414: a scenario's additions).</summary>
        public TransitRules Clone()
        {
            var copy = (TransitRules)MemberwiseClone();
            copy.m_Operators = new List<TransitOperator>(m_Operators);
            copy.m_DefaultOperator = new Dictionary<TransitMode, string>(m_DefaultOperator);
            return copy;
        }

        /// <summary>The operator a new line of a mode gets; the municipal company when the rules name none.</summary>
        public TransitOperator DefaultOperatorFor(TransitMode mode) =>
            (m_DefaultOperator.TryGetValue(mode, out string id) ? Operator(id) : null) ?? Operator(TransitOperator.MunicipalId) ?? m_Operators[0];

        public void SetDefaultOperator(TransitMode mode, string operatorId) => m_DefaultOperator[mode] = operatorId;

        /// <summary>
        /// A single ticket €1.80 (integrated, 60 minutes to change), a monthly
        /// pass €40 (Portugal's metropolitan passes since 2019), children up to
        /// 12 free, students a quarter off, over-65s half price. A municipal
        /// company, and a concessionaire on a gross-cost contract at €3.20 a
        /// bus-kilometre, which the player may switch lines to; and the national
        /// railway operator, which runs the lines the state grants (issue #893).
        /// </summary>
        public static TransitRules Default()
        {
            var r = new TransitRules();
            r.SetOperator(new TransitOperator { Id = TransitOperator.MunicipalId, Name = Translations.Mark("Municipal transport company"), Kind = OperatorKind.Municipal });
            r.SetOperator(new TransitOperator
            {
                // TRANSLATORS: A name or label in the transit rules. Short text: keep the translation short too
                Id = "concession", Name = Translations.Mark("Concessionaire"), Kind = OperatorKind.Concession,
                Contract = ConcessionContract.GrossCost, PricePerKmCents = 320,
            });

            // The state's lines on its railways (issue #893): never offered for the town's own lines.
            r.SetOperator(new TransitOperator { Id = TransitOperator.NationalId, Name = Translations.Mark("National railway operator"), Kind = OperatorKind.Authority });
            return r;
        }
    }
}
