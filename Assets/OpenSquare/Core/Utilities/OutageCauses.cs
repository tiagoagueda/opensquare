using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;

namespace OpenSquare.Core.Utilities
{
    /// <summary>What the last utility solve found wrong, as plain counts (issue #745).</summary>
    public struct OutageFacts
    {
        /// <summary>Buildings dark because a line or transformer on the way tripped on overload.</summary>
        public int BuildingsTripped;

        /// <summary>Buildings shed because there was not enough supply.</summary>
        public int BuildingsShed;

        /// <summary>Power lines and transformers that tripped.</summary>
        public int LinesTripped;

        /// <summary>Buildings with no water, or too little, at the last solve.</summary>
        public int BuildingsDry;

        /// <summary>Water works, pumps and treatment plants that stand without power.</summary>
        public int WorksWithoutPower;

        /// <summary>Wells that have run dry.</summary>
        public int WellsDry;

        /// <summary>Buildings whose sewage backs up, and those on sewers that lead nowhere.</summary>
        public int SewersBackedUp;
        public int SewersNoOutlet;
    }

    /// <summary>One thing that failed: where, how many buildings it left out, and what the player can do.</summary>
    public readonly struct OutageCause
    {
        /// <summary>The network that failed.</summary>
        public readonly UtilityKind Network;

        /// <summary>A stable name for it, for tests and sorting.</summary>
        public readonly string Key;

        /// <summary>Buildings it left out, or the works or wells it hit when no building count fits.</summary>
        public readonly int Count;

        /// <summary>What failed and why, English marked for translation; <c>{0}</c> is <see cref="Count"/>, <c>{1}</c> is <see cref="Detail"/>.</summary>
        public readonly string What;

        /// <summary>What to do about it, English marked for translation.</summary>
        public readonly string Fix;

        /// <summary>A second number for <see cref="What"/> (lines tripped).</summary>
        public readonly int Detail;

        public OutageCause(UtilityKind network, string key, int count, string what, string fix, int detail = 0)
        {
            Network = network;
            Key = key;
            Count = count;
            What = what;
            Fix = fix;
            Detail = detail;
        }
    }

    /// <summary>
    /// Says what failed in a blackout, a dry spell or a sewage backup, and why (issue #745), from
    /// the counts of the last solve. Pure, so the notification and the console share it and it is tested in .NET.
    /// </summary>
    public static class OutageCauses
    {
        /// <summary>The causes, in a fixed order: power, water, sewage. Empty when nothing is wrong.</summary>
        public static List<OutageCause> Of(in OutageFacts f)
        {
            var causes = new List<OutageCause>();
            if (f.BuildingsTripped > 0)
            {
                causes.Add(new OutageCause(UtilityKind.Power, "power.tripped", f.BuildingsTripped,
                    Translations.Mark("Buildings without power: {0}. Lines or transformers tripped on overload: {1}."),
                    Translations.Mark("Lay a second or a thicker cable where they tripped, or put a substation nearer the load."), f.LinesTripped));
            }

            if (f.BuildingsShed > 0)
            {
                causes.Add(new OutageCause(UtilityKind.Power, "power.shed", f.BuildingsShed,
                    Translations.Mark("Buildings shed in rolling blackouts: {0}. The plants and connections cannot supply all that is asked."),
                    Translations.Mark("Build more generation or an outside connection, or add storage.")));
            }

            if (f.WorksWithoutPower > 0 && f.BuildingsDry > 0)
            {
                causes.Add(new OutageCause(UtilityKind.Water, "water.nopower", f.BuildingsDry,
                    Translations.Mark("Buildings without water: {0}. Pumps or treatment works without power: {1}."),
                    Translations.Mark("Bring a power line to the pumps and works, or mend the one that tripped."), f.WorksWithoutPower));
            }

            if (f.WellsDry > 0 && f.BuildingsDry > 0)
            {
                causes.Add(new OutageCause(UtilityKind.Water, "water.wells", f.WellsDry,
                    Translations.Mark("Wells run dry: {0}. The groundwater is pumped faster than it recharges."),
                    Translations.Mark("Draw less from them, add a source, or let the ground recover.")));
            }

            if (f.BuildingsDry > 0 && f.WorksWithoutPower == 0 && f.WellsDry == 0)
            {
                causes.Add(new OutageCause(UtilityKind.Water, "water.short", f.BuildingsDry,
                    Translations.Mark("Buildings with too little water or none: {0}. The mains or sources are too small, or the ground is too high for the pressure."),
                    Translations.Mark("Lay thicker mains, add a source, or raise the pressure with a pump or a tower.")));
            }

            if (f.SewersBackedUp > 0)
            {
                causes.Add(new OutageCause(UtilityKind.Sewage, "sewage.backedup", f.SewersBackedUp,
                    Translations.Mark("Buildings where sewage backs up: {0}. More flows in than the sewers take."),
                    Translations.Mark("Lay wider sewers or a second outlet.")));
            }

            if (f.SewersNoOutlet > 0)
            {
                causes.Add(new OutageCause(UtilityKind.Sewage, "sewage.nooutlet", f.SewersNoOutlet,
                    Translations.Mark("Buildings on sewers that lead to no treatment works or outfall: {0}."),
                    Translations.Mark("Join the sewers to a treatment works or an outfall.")));
            }

            return causes;
        }

        /// <summary>The causes of one network only.</summary>
        public static List<OutageCause> Of(in OutageFacts f, UtilityKind network)
        {
            List<OutageCause> all = Of(f);
            all.RemoveAll(c => c.Network != network);
            return all;
        }

        /// <summary>One cause as a sentence, translated, with what to do after it.</summary>
        public static string Describe(in OutageCause c) =>
            Translations.T(c.What, c.Count, c.Detail) + " " + Translations.T(c.Fix);
    }
}
