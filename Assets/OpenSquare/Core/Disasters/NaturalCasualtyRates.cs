using System;

namespace OpenSquare.Core.Disasters
{
    /// <summary>
    /// How deadly a volcano, a landslide, a storm and a wildfire are to people
    /// who are there when they strike (issue #1817), as shares of the people
    /// caught, not of the city: whoever was evacuated is not among them
    /// (<c>DisasterCasualties</c> skips them). Deaths come from published
    /// records, named at each figure and in docs/design/DISASTERS.md
    /// ("Casualties"). Where the record counts no injured, the injury share is
    /// a rounded game value and says so. Pure arithmetic.
    /// </summary>
    public static class NaturalCasualtyRates
    {
        // ------------------------------------------------------------------ landslides

        /// <summary>Debris shallower than this killed nobody in the records, metres (Pollock and Wartman 2020).</summary>
        public const float DebrisDeadlyFromM = 0.8f;

        /// <summary>
        /// The dead among upper-floor occupants against ground-floor ones:
        /// 94.7 % and 60.1 % survived (Pollock and Wartman 2020), so 5.3 to 39.9.
        /// </summary>
        public const double UpperFloorDeathShare = 5.3 / 39.9;

        /// <summary>
        /// People where landslide debris this deep comes to rest. The deaths are
        /// the curve W. Pollock and J. Wartman fitted to 334 people in 95
        /// buildings hit by 38 landslides ("Human Vulnerability to Landslides",
        /// GeoHealth, 2020): 1 - exp(-0.4096 depth^0.7758), a third at one metre
        /// and half at two. Taller buildings lose fewer (<see cref="UpperFloorDeathShare"/>).
        /// Someone out of doors is taken as on the ground floor. Half the
        /// survivors of deadly debris are hurt, and up to one in ten below it (game values).
        /// </summary>
        public static CasualtyChance Debris(float depthM, int floors = 1)
        {
            if (!(depthM > 0f)) return default;
            if (depthM < DebrisDeadlyFromM) return new CasualtyChance(0, 0.1 * depthM / DebrisDeadlyFromM);
            double ground = 1 - Math.Exp(-0.4096 * Math.Pow(depthM, 0.7758));
            int f = Math.Max(1, floors);
            double share = (1 + (f - 1) * UpperFloorDeathShare) / f;
            return new CasualtyChance(ground * share, 0.5 * share);
        }

        // ------------------------------------------------------------------ volcanoes

        /// <summary>
        /// People at home where lava buries the building. Lava is mostly slow
        /// enough to walk away from, so few die: Nyiragongo in 2002 killed about
        /// 245 people and left nearly 120 000 homeless, two in a thousand. One in
        /// a hundred hurt (a game value).
        /// </summary>
        public static CasualtyChance Lava => new CasualtyChance(245.0 / 120_000.0, 0.01);

        /// <summary>
        /// People in a building whose roof the ash brings down, by its floors.
        /// R. Spence et al., "Residential building and occupant vulnerability to
        /// tephra fall" (Natural Hazards and Earth System Sciences 5, 2005,
        /// section 3.4): a third of the people in a single-storey building are
        /// trapped, a tenth with two storeys, a fifth of the top floor's with
        /// three or more; half of them die and half are badly hurt.
        /// </summary>
        public static CasualtyChance RoofCollapse(int floors)
        {
            double trapped = floors <= 1 ? 1.0 / 3 : floors == 2 ? 0.1 : 0.2 / floors;
            double death = trapped / 2;
            return new CasualtyChance(death, death / (1 - death)); // the hurt are drawn among the survivors
        }

        // ------------------------------------------------------------------ wildfires

        // Victoria, 7 February 2009 (Black Saturday): 173 dead, 113 of them in a house; 414 hurt; the homes of 7 562 people lost.
        const double FireHomeless = 7_562, FireDeadInside = 113, FireDead = 173, FireHurt = 414;

        /// <summary>
        /// People who stayed in a building a wildfire sets alight, from the
        /// Victorian fires of 7 February 2009 (Black Saturday): 113 people died
        /// inside houses and 414 were hurt, against 7 562 who lost their homes.
        /// </summary>
        public static CasualtyChance WildfireInside => new CasualtyChance(FireDeadInside / FireHomeless, FireHurt / FireHomeless);

        /// <summary>What of it falls on someone out of doors beside the building: the same fires' 60 dead outside, in cars and on the roads.</summary>
        public const double WildfireOutdoorsShare = (FireDead - FireDeadInside) / FireDeadInside;

        // ------------------------------------------------------------------ storms

        /// <summary>From this gust trees and loose things fall on people, m/s (the conifers' windthrow onset).</summary>
        public static float FallingFromMs => StormRules.WindthrowOnsetMs(true);

        /// <summary>The gust the storm figures are of, m/s: 92 mph, passed along the coasts in the storm of 25 January 1990.</summary>
        public const float StormReferenceMs = 41f;

        /// <summary>
        /// Deaths for each million hours people spend out of doors at
        /// <see cref="StormReferenceMs"/>. The storm of 25 January 1990 (Burns'
        /// Day) killed 47 people in the United Kingdom, a country of 57 million,
        /// from late morning through the afternoon (Royal Meteorological
        /// Society), taken as six hours; about one person in eight is out of
        /// doors then (<see cref="PeopleWhereabouts"/>).
        /// </summary>
        public const double StormDeathsPerMillionHours = 47.0 / (57.0 * 0.12 * 6);

        /// <summary>People hurt for each one killed out of doors in a storm (a game value: the record counts only the dead).</summary>
        public const double StormHurtPerDeath = 10;

        /// <summary>
        /// Someone out of doors through an hour of a gust, under falling trees,
        /// branches and tiles: grows with the cube of the gust over the onset, as
        /// storm losses do (Klawa and Ulbrich 2003), eight times the reference at
        /// most. A warned city keeps indoors: half of it (as
        /// <c>DisasterResponseRules.WarnedInjuryPercent</c>).
        /// </summary>
        public static CasualtyChance StormOutdoors(float gustMs, bool warned)
        {
            float from = FallingFromMs;
            if (!(gustMs > from)) return default;
            double over = (gustMs - from) / (StormReferenceMs - from);
            double death = StormDeathsPerMillionHours / 1e6 * Math.Min(8, over * over * over) * (warned ? 0.5 : 1);
            return new CasualtyChance(death, death * StormHurtPerDeath);
        }
    }
}
