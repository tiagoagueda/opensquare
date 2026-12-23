using System;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Terrain.Layers;

namespace OpenSquare.Core.Air
{
    /// <summary>What zoning says of a place under airport noise (issue #1422, decision AX6).</summary>
    public enum NoiseVerdict : byte
    {
        /// <summary>Quiet enough: homes may be built.</summary>
        Allowed = 0,

        /// <summary>From the warning level (the EU's 55 dB): homes may be built, and the player is told.</summary>
        Warned = 1,

        /// <summary>From the refusal level (65 dB): no new homes.</summary>
        Refused = 2,
    }

    /// <summary>
    /// Zoning by airport noise and the insulation programme (issue #1422, decision AX6):
    /// new homes are refused where the contours reach <see cref="NoiseRules.ZoneRefuseDb"/> (65 dB) and
    /// warned from <see cref="NoiseRules.ZoneWarnDb"/> (the EU's 55 dB; the US only refuses). What stands stays;
    /// the insulation programme (the policy <c>airport_insulation</c>) pays to take half the loss off the homes inside the
    /// refusal level, a budget line (<see cref="MonthlyCents"/>). Plain functions of the numbers.
    /// </summary>
    public static class AirportNoiseZoning
    {
        /// <summary>The verdict for a home at a level of airport noise, dB.</summary>
        public static NoiseVerdict Verdict(double airportDb, NoiseRules rules)
        {
            rules = rules ?? NoiseRules.Default;
            if (airportDb >= rules.ZoneRefuseDb) return NoiseVerdict.Refused;
            if (rules.ZoneWarnDb > 0 && airportDb >= rules.ZoneWarnDb) return NoiseVerdict.Warned;
            return NoiseVerdict.Allowed;
        }

        /// <summary>The verdict at a point of the map (the contour layer's raw level, before any insulation).</summary>
        public static NoiseVerdict VerdictAt(NumberLayerSet layers, float x, float z, NoiseRules rules)
        {
            NumberLayer layer = layers?.Get(AirportNoise.LayerName);
            if (layer == null || layer.IsEmpty) return NoiseVerdict.Allowed;
            return Verdict(layer.Sample(x, z), rules);
        }

        /// <summary>Whether a new home may not be built at a point (no zone growing homes grows them there).</summary>
        public static bool RefusesHomes(NumberLayerSet layers, float x, float z, NoiseRules rules) =>
            VerdictAt(layers, x, z, rules) == NoiseVerdict.Refused;

        /// <summary>The message a verdict gives the player, in English (translated when shown); empty for none.</summary>
        public static string Message(NoiseVerdict verdict, NoiseRules rules)
        {
            rules = rules ?? NoiseRules.Default;
            switch (verdict)
            {
                case NoiseVerdict.Refused:
                    // TRANSLATORS: On the card by the cursor while homes are zoned near an airport: homes will not be built there
                    return Translations.Mark("Aircraft noise here is too loud for new homes.");
                case NoiseVerdict.Warned:
                    // TRANSLATORS: On the card by the cursor while homes are zoned near an airport: homes are allowed there
                    return Translations.Mark("Aircraft noise here will annoy people who live in new homes.");
                default:
                    return string.Empty;
            }
        }

        /// <summary>
        /// What the insulation programme costs a month, cents, with <paramref name="homes"/> homes inside the refusal
        /// level and <paramref name="sharePercent"/> of them (0 to 100) to be insulated: each costs
        /// <see cref="NoiseRules.InsulationCentsPerHome"/>, the programme spread over <see cref="NoiseRules.InsulationYears"/> years.
        /// </summary>
        public static long MonthlyCents(int homes, int sharePercent, NoiseRules rules)
        {
            rules = rules ?? NoiseRules.Default;
            if (homes <= 0 || sharePercent <= 0) return 0;
            long share = Math.Min(100, sharePercent);
            long months = Math.Max(1, (long)rules.InsulationYears * 12);
            return rules.InsulationCentsPerHome * homes * share / 100 / months;
        }

        /// <summary>The quality-of-life points noise of <paramref name="db"/> takes off a home that has its share of the programme (<see cref="AirportNoise.Relieved"/>).</summary>
        public static int QualityPenalty(float db, double insulatedShare)
        {
            double was = AirportNoise.InsulatedShare;
            AirportNoise.InsulatedShare = insulatedShare;
            try { return Traffic.TrafficNoise.QualityPenalty(AirportNoise.Relieved(db)); }
            finally { AirportNoise.InsulatedShare = was; }
        }
    }
}
