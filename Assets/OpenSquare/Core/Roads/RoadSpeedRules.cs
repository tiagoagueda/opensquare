using System;
using OpenSquare.Core.Roads.Lanes;

namespace OpenSquare.Core.Roads
{
    /// <summary>
    /// Speed limits per kind of road, from the ruleset's road classes that name a
    /// <c>game_class</c> (the first class naming a kind wins; unnamed collectors
    /// take the local street's). A road preset signed at its kind's usual limit
    /// (<see cref="BuiltInLimitKmh"/>) gets the class's <c>speed_limit</c> when it
    /// is built; a preset signed otherwise (a narrow street at 30, an expressway
    /// at 100) and any limit the player or a structure sets keep their own.
    /// Heavy goods vehicles and buses keep to the class's <c>heavy_speed_limit</c>
    /// where it is lower than the road's limit. The class's design speed governs
    /// curves (<c>RoadCurves</c>), not the signs. Pure data, read when roads
    /// are built and when the lane network is made, so it is the same on every machine.
    /// </summary>
    public sealed class RoadSpeedRules
    {
        const int ClassCount = 8;

        /// <summary>How close a preset's limit must be to its kind's usual limit to follow the ruleset, m/s.</summary>
        const float SameLimit = 0.05f;

        readonly int[] m_LimitKmh = new int[ClassCount];
        readonly int[] m_HeavyKmh = new int[ClassCount];

        // Limits for some kinds of lane on a road of each kind (issue #923), km/h; 0 where the ruleset names none.
        readonly int[] m_BusLaneKmh = new int[ClassCount];
        readonly int[] m_TramKmh = new int[ClassCount];

        /// <summary>The rules of the ruleset in force; null when none is (tests, before a game starts): presets keep their own limits.</summary>
        public static RoadSpeedRules Current { get; set; }

        /// <summary>
        /// The limit the built-in presets are signed at for a kind of road, km/h,
        /// or 0 for footways (their limits are walking and cycling paces, not the code's).
        /// </summary>
        public static int BuiltInLimitKmh(RoadClass roadClass) => roadClass switch
        {
            RoadClass.Local or RoadClass.Collector or RoadClass.Arterial => 50,
            RoadClass.Rural or RoadClass.Trunk => 90,
            RoadClass.Motorway => 120,
            _ => 0,
        };

        /// <summary>
        /// Rules from a ruleset: <paramref name="classes"/> gives the speed limit and
        /// heavy-vehicle limit (km/h) for a kind of road, or null when no class
        /// names it. Footways never follow a class.
        /// </summary>
        public static RoadSpeedRules From(Func<RoadClass, (int limit, int heavy)?> classes)
        {
            var rules = new RoadSpeedRules();
            if (classes == null)
            {
                return rules;
            }

            (int limit, int heavy)? local = classes(RoadClass.Local);
            for (int i = 0; i < ClassCount; i++)
            {
                var c = (RoadClass)i;
                if (c == RoadClass.Footway)
                {
                    continue;
                }

                (int limit, int heavy)? l = classes(c);
                if (l == null && c == RoadClass.Collector)
                {
                    l = local;
                }

                if (l.HasValue && l.Value.limit > 0)
                {
                    (int limit, int heavy) = l.Value;
                    rules.m_LimitKmh[i] = limit;
                    rules.m_HeavyKmh[i] = heavy > 0 ? Math.Min(heavy, limit) : limit;
                }
            }

            return rules;
        }

        /// <summary>
        /// Gives a ruleset's limits for some kinds of lane (issue #923): <paramref name="lanes"/>
        /// gives the bus lanes' and the tram tracks' limits (km/h, 0 for none) on a road of a
        /// kind, or null when no class names it. Returns these rules.
        /// </summary>
        public RoadSpeedRules WithLaneKinds(Func<RoadClass, (int bus, int tram)?> lanes)
        {
            if (lanes == null)
            {
                return this;
            }

            for (int i = 0; i < ClassCount; i++)
            {
                (int bus, int tram)? kinds = (RoadClass)i == RoadClass.Footway ? null : lanes((RoadClass)i);
                if (kinds == null)
                {
                    continue;
                }

                m_BusLaneKmh[i] = Math.Max(0, kinds.Value.bus);
                m_TramKmh[i] = Math.Max(0, kinds.Value.tram);
            }

            return this;
        }

        static bool InRange(RoadClass c) => (int)c < ClassCount;

        /// <summary>The class's limit for a kind of lane, km/h (bus lanes and tram track, issue #923); 0 when the ruleset names none.</summary>
        public int LaneKindLimitKmh(RoadClass roadClass, LaneType type) =>
            !InRange(roadClass) ? 0
            : type == LaneType.Bus ? m_BusLaneKmh[(int)roadClass]
            : type == LaneType.LightRail ? m_TramKmh[(int)roadClass]
            : 0;

        /// <summary>
        /// The limit, m/s, a lane of <paramref name="type"/> with no limit of its own keeps on a road
        /// of this kind signed at <paramref name="roadLimit"/> (m/s), issue #923: the road's limit,
        /// unless the ruleset signs that kind of lane on this kind of road (bus lanes, tram track).
        /// Then the lane takes the ruleset's limit while the road is at its class's limit, and never
        /// more than the road's when the road is signed otherwise.
        /// </summary>
        public float LaneLimitFor(RoadClass roadClass, LaneType type, float roadLimit)
        {
            int kindKmh = LaneKindLimitKmh(roadClass, type);
            if (kindKmh <= 0)
            {
                return roadLimit;
            }

            float kind = kindKmh / 3.6f;
            int classKmh = LimitKmh(roadClass);
            bool atClass = classKmh > 0 && Math.Abs(roadLimit - classKmh / 3.6f) <= SameLimit;
            return atClass ? kind : Math.Min(kind, roadLimit);
        }

        /// <summary>The class's speed limit, km/h; 0 when no road class covers this kind.</summary>
        public int LimitKmh(RoadClass roadClass) => InRange(roadClass) ? m_LimitKmh[(int)roadClass] : 0;

        /// <summary>The class's limit for heavy goods vehicles and buses, km/h; 0 when no road class covers this kind.</summary>
        public int HeavyLimitKmh(RoadClass roadClass) => InRange(roadClass) ? m_HeavyKmh[(int)roadClass] : 0;

        /// <summary>
        /// The speed limit, m/s, a new road built from a preset of this kind signed
        /// at <paramref name="presetLimit"/> (m/s) gets: the class's limit when the
        /// preset is signed at its kind's usual limit, the preset's own otherwise.
        /// </summary>
        public float LimitFor(RoadClass roadClass, float presetLimit)
        {
            int classKmh = LimitKmh(roadClass);
            int usualKmh = BuiltInLimitKmh(roadClass);
            if (classKmh <= 0 || usualKmh <= 0 || Math.Abs(presetLimit - usualKmh / 3.6f) > SameLimit)
            {
                return presetLimit;
            }

            return classKmh / 3.6f;
        }

        /// <summary>
        /// The limit, m/s, heavy goods vehicles and buses keep on a road of this
        /// kind whose limit is <paramref name="roadLimit"/> (m/s): the class's heavy
        /// limit where it is lower, otherwise 0 (they keep to the road's limit).
        /// </summary>
        public float HeavyLimitFor(RoadClass roadClass, float roadLimit)
        {
            int heavyKmh = HeavyLimitKmh(roadClass);
            if (heavyKmh <= 0)
            {
                return 0f;
            }

            float heavy = heavyKmh / 3.6f;
            return heavy < roadLimit - 0.01f ? heavy : 0f;
        }
    }
}
