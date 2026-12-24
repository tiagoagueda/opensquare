using OpenSquare.Core.Disasters;
using OpenSquare.Core.Localization;
using OpenSquare.Scripting;
using OpenSquare.Simulation.Disasters;
using System.Collections.Generic;
using Unity.Entities;

namespace OpenSquare.UI
{
    /// <summary>The words and pictures of the preparedness panel and console command (issue #770).</summary>
    public static class PreparednessViews
    {
        /// <summary>The risks now, with the water figure the statistics give; empty without a game.</summary>
        public static List<RiskReadiness> Read()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return new List<RiskReadiness>();
            int? water = RuleStats.Has("water_supplied") ? (int?)RuleStats.Read("water_supplied") : null;
            return PreparednessReader.Read(world.EntityManager, water);
        }

        public static string NameOf(string kindId)
        {
            DisasterKind kind = DisasterRegistry.Default.Get(kindId);
            return kind == null ? kindId : Translations.T(kind.Name);
        }

        public static string PictureOf(string kindId)
        {
            switch (kindId)
            {
                case DisasterIds.RiverFlood:
                case DisasterIds.CoastalFlood:
                case DisasterIds.Tsunami: return "waves";
                case DisasterIds.Earthquake: return "zap";
                case DisasterIds.Wildfire:
                case DisasterIds.Volcano: return "flame";
                case DisasterIds.Storm: return "cloud-lightning";
                case DisasterIds.Tornado: return "wind";
                case DisasterIds.Landslide: return "mountain";
                case DisasterIds.Drought: return "sun";
                case DisasterIds.Epidemic: return "heart-pulse";
                case DisasterIds.DamBreak: return "brick-wall";
                default: return "shield";
            }
        }

        public static string PictureOf(ReadinessFactor factor)
        {
            switch (factor)
            {
                case ReadinessFactor.Warning: return "siren";
                case ReadinessFactor.Shelter: return "house";
                case ReadinessFactor.FireCover: return "flame";
                case ReadinessFactor.HealthCover: return "heart-pulse";
                case ReadinessFactor.BuildingCodes: return "hammer";
                case ReadinessFactor.FloodWalls: return "brick-wall";
                case ReadinessFactor.SafeGround: return "trees";
                case ReadinessFactor.TrimmedLines: return "tree-pine";
                case ReadinessFactor.LineCrews: return "users";
                case ReadinessFactor.DamUpkeep: return "shield-check";
                case ReadinessFactor.DamPlans: return "megaphone";
                default: return "droplet";
            }
        }

        public static string NameOf(ReadinessFactor factor)
        {
            switch (factor)
            {
                // TRANSLATORS: Something that readies a city for a disaster. Short text: keep the translation short too
                case ReadinessFactor.Warning: return Translations.T("Warnings reaching homes");
                // TRANSLATORS: Something that readies a city for a disaster. Short text: keep the translation short too
                case ReadinessFactor.Shelter: return Translations.T("Shelter places");
                // TRANSLATORS: Something that readies a city for a disaster. Short text: keep the translation short too
                case ReadinessFactor.FireCover: return Translations.T("Fire cover");
                // TRANSLATORS: Something that readies a city for a disaster. Short text: keep the translation short too
                case ReadinessFactor.HealthCover: return Translations.T("Health cover");
                // TRANSLATORS: Something that readies a city for a disaster. Short text: keep the translation short too
                case ReadinessFactor.BuildingCodes: return Translations.T("Buildings built to resist shaking");
                // TRANSLATORS: Something that readies a city for a disaster. Short text: keep the translation short too
                case ReadinessFactor.FloodWalls: return Translations.T("Homes near water behind flood walls");
                // TRANSLATORS: Something that readies a city for a disaster. Short text: keep the translation short too
                case ReadinessFactor.SafeGround: return Translations.T("Homes away from the danger");
                // TRANSLATORS: Something that readies a city for a disaster. Short text: keep the translation short too
                case ReadinessFactor.TrimmedLines: return Translations.T("Trees trimmed back from power lines");
                // TRANSLATORS: Something that readies a city for a disaster. Short text: keep the translation short too
                case ReadinessFactor.LineCrews: return Translations.T("Line crews on standby");
                // TRANSLATORS: Something that readies a city for a disaster. Short text: keep the translation short too
                case ReadinessFactor.DamUpkeep: return Translations.T("Condition of the dams");
                // TRANSLATORS: Something that readies a city for a disaster. Short text: keep the translation short too
                case ReadinessFactor.DamPlans: return Translations.T("Warning plans for the dams");
                // TRANSLATORS: Something that readies a city for a disaster. Short text: keep the translation short too
                default: return Translations.T("Water supplied");
            }
        }

        public static string Percent(int bp) => (bp / 100) + " %";
    }
}
