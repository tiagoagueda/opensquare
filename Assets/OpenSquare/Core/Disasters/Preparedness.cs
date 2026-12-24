using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Disasters
{
    /// <summary>One thing that makes a city ready for a risk (issue #770).</summary>
    public enum ReadinessFactor : byte
    {
        Warning,
        Shelter,
        FireCover,
        HealthCover,
        BuildingCodes,
        FloodWalls,
        SafeGround,
        TrimmedLines,
        LineCrews,
        DamUpkeep,
        DamPlans,
        Water,
    }

    public enum ReadinessLevel : byte
    {
        Poor,
        Fair,
        Good,
    }

    /// <summary>How ready the city is for one kind of disaster: the score and what it is made of.</summary>
    public sealed class RiskReadiness
    {
        public string KindId = string.Empty;

        /// <summary>0 to 10 000.</summary>
        public int ScoreBp;

        /// <summary>The factors that apply, each 0 to 10 000, in the order they are weighed.</summary>
        public readonly List<(ReadinessFactor factor, int bp)> Factors = new List<(ReadinessFactor, int)>();

        public ReadinessLevel Level => Preparedness.LevelOf(ScoreBp);
    }

    /// <summary>
    /// How ready the city is for each risk (issue #770; docs/design/DISASTERS.md,
    /// "Preparedness"): a weighted average of the factors that matter for the
    /// kind. Read-only and worked out when asked, so nothing is saved. Unity-free;
    /// the factors' figures come from the caller.
    /// </summary>
    public static class Preparedness
    {
        public const int FairFromBp = 4_000, GoodFromBp = 7_000;

        /// <summary>The share of residents the city should have shelter places for, bp.</summary>
        public const int ShelterNeedBp = 1_000;

        public static ReadinessLevel LevelOf(int scoreBp) =>
            scoreBp >= GoodFromBp ? ReadinessLevel.Good : scoreBp >= FairFromBp ? ReadinessLevel.Fair : ReadinessLevel.Poor;

        /// <summary>Shelter places against those the city should have, bp.</summary>
        public static int ShelterBp(long places, long residents)
        {
            if (residents <= 0) return 10_000;
            long need = Math.Max(1, residents * ShelterNeedBp / 10_000);
            return (int)Math.Min(10_000, Math.Max(0, places) * 10_000 / need);
        }

        /// <summary>Whether a line through these points passes within a distance of (x, z), metres.</summary>
        public static bool LineWithin(IReadOnlyList<float> xs, IReadOnlyList<float> zs, float x, float z, float reach)
        {
            for (int i = 0; i + 1 < (xs?.Count ?? 0); i++)
            {
                float ax = xs[i], az = zs[i], bx = xs[i + 1] - ax, bz = zs[i + 1] - az;
                float length = bx * bx + bz * bz;
                float t = length <= 0f ? 0f : Math.Max(0f, Math.Min(1f, ((x - ax) * bx + (z - az) * bz) / length));
                float dx = ax + t * bx - x, dz = az + t * bz - z;
                if (dx * dx + dz * dz <= reach * reach) return true;
            }

            return false;
        }

        static (ReadinessFactor, int)[] W(params (ReadinessFactor, int)[] weights) => weights;

        /// <summary>What matters for a kind, and how much. A kind from a mod gets the general ones.</summary>
        public static IReadOnlyList<(ReadinessFactor factor, int weight)> WeightsOf(string kindId)
        {
            const ReadinessFactor warn = ReadinessFactor.Warning, shelter = ReadinessFactor.Shelter, fire = ReadinessFactor.FireCover,
                health = ReadinessFactor.HealthCover, walls = ReadinessFactor.FloodWalls, ground = ReadinessFactor.SafeGround;
            switch (kindId)
            {
                case DisasterIds.RiverFlood:
                case DisasterIds.CoastalFlood: return W((walls, 4), (warn, 3), (shelter, 2));
                case DisasterIds.Tsunami: return W((warn, 4), (shelter, 2), (walls, 2));
                case DisasterIds.Earthquake: return W((ReadinessFactor.BuildingCodes, 5), (shelter, 2), (health, 2), (fire, 1));
                case DisasterIds.Wildfire: return W((fire, 4), (ground, 3), (warn, 2), (shelter, 1));
                case DisasterIds.Storm: return W((ReadinessFactor.TrimmedLines, 3), (warn, 3), (ReadinessFactor.LineCrews, 2), (shelter, 2));
                case DisasterIds.Tornado: return W((warn, 5), (shelter, 3), (health, 1));
                case DisasterIds.Landslide: return W((ground, 5), (warn, 2), (health, 1));
                case DisasterIds.Drought: return W((ReadinessFactor.Water, 1));
                case DisasterIds.Epidemic: return W((health, 1));
                case DisasterIds.Volcano: return W((warn, 3), (shelter, 3), (health, 1));
                case DisasterIds.DamBreak: return W((ReadinessFactor.DamUpkeep, 4), (warn, 3), (ReadinessFactor.DamPlans, 3));
                default: return W((warn, 2), (shelter, 2), (health, 2), (fire, 2));
            }
        }

        /// <summary>
        /// The readiness for a kind from the factors' figures (0 to 10 000, or
        /// null when one does not apply to this city), or null when none does.
        /// </summary>
        public static RiskReadiness Score(string kindId, Func<ReadinessFactor, int?> figure)
        {
            var risk = new RiskReadiness { KindId = kindId };
            long sum = 0, weights = 0;
            foreach ((ReadinessFactor factor, int weight) in WeightsOf(kindId))
            {
                if (!(figure(factor) is int bp)) continue;
                bp = Math.Max(0, Math.Min(10_000, bp));
                risk.Factors.Add((factor, bp));
                sum += (long)bp * weight;
                weights += weight;
            }

            if (weights == 0) return null;
            risk.ScoreBp = (int)(sum / weights);
            return risk;
        }
    }
}
