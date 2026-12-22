using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// What the heliport parts cost, how long they take to build and who works at them
    /// (issue #1423; docs/AVIATION.md "Heliports and vertiports"), beside
    /// <see cref="AirportPartCatalog"/>, which asks here for the kinds it does not know.
    /// All [E]: a pad's paving by its ground, a lift and a structure over a roof,
    /// a fire cover by its category, a charger by its power.
    /// </summary>
    public static class HeliportCatalog
    {
        const long Euro = 100;

        public static bool IsHeliKind(AirportPartKind kind) => kind >= AirportPartKind.HeliPad && kind <= AirportPartKind.HeliCharger;

        /// <summary>A pad part's price, cents: its site's paving (250 a m²), lights and marking, a structure 20 000 a metre of height when elevated, a vertiport's extra 400 000.</summary>
        public static long PriceCents(AirportPart p)
        {
            switch (p.Kind)
            {
                case AirportPartKind.HeliPad:
                {
                    double site = HeliportDesign.Size(p).Site;
                    long cost = (long)Math.Round(site * site * 250.0) + 150_000;
                    cost += (long)Math.Round(HeliportDesign.HeightOf(p) * 20_000.0);
                    if (HeliportDesign.HasLift(p)) cost += 300_000;
                    if (HeliportDesign.HasStair(p)) cost += 60_000;
                    if (HeliportDesign.IsVertiport(p)) cost += 400_000;
                    return cost * Euro;
                }
                case AirportPartKind.HeliApproach: return 0;
                case AirportPartKind.HeliStand: return 120_000 * Euro;
                case AirportPartKind.HeliFireCover: return (new long[] { 80_000, 400_000, 900_000, 1_600_000 })[Math.Max(0, Math.Min(3, p.Value))] * Euro;
                case AirportPartKind.HeliCharger: return (40_000 + 1_500L * Math.Max(1, p.Value)) * Euro;
                default: return 0;
            }
        }

        /// <summary>Days a part takes to build: a pad 60 (and 30 more on a roof), a path 1, a stand 20, a fire cover 90, a charger 15.</summary>
        public static int BuildDays(AirportPart p)
        {
            switch (p.Kind)
            {
                case AirportPartKind.HeliPad: return 60 + (HeliportDesign.IsElevated(p) ? 30 : 0);
                case AirportPartKind.HeliApproach: return 1;
                case AirportPartKind.HeliStand: return 20;
                case AirportPartKind.HeliFireCover: return 90;
                case AirportPartKind.HeliCharger: return 15;
                default: return 30;
            }
        }

        /// <summary>A part's footprint, metres: a pad's site (take-off and safety areas), a stand's 1.2 D circle's square.</summary>
        public static (float x, float z) Size(AirportPart p)
        {
            switch (p.Kind)
            {
                case AirportPartKind.HeliPad:
                {
                    float site = (float)HeliportDesign.Size(p).Site;
                    return (site, site);
                }
                case AirportPartKind.HeliStand:
                {
                    float d = (float)(HeliportDesign.DOf(p) * AerodromeRules.Current.Heliport.StandFactor);
                    return (d, d);
                }
                case AirportPartKind.HeliFireCover: return (14f, 10f);
                case AirportPartKind.HeliCharger: return (2f, 1.5f);
                default: return (0f, 0f);
            }
        }

        /// <summary>Whether a part's upkeep is a mechanical system's (a lift, a charger).</summary>
        public static bool Mechanical(AirportPart p) => p.Kind == AirportPartKind.HeliCharger || (p.Kind == AirportPartKind.HeliPad && HeliportDesign.HasLift(p));

        /// <summary>A part's posts: a fire cover's crew, the pad's marshaller.</summary>
        public static void AddPosts(AirportPart p, Dictionary<AirportEmployer, int> into)
        {
            int n = p.Kind == AirportPartKind.HeliFireCover ? 4 + 2 * Math.Max(0, Math.Min(3, p.Value)) : p.Kind == AirportPartKind.HeliPad ? 2 : 0;
            if (n <= 0) return;
            into.TryGetValue(AirportEmployer.Operator, out int had);
            into[AirportEmployer.Operator] = had + n;
        }
    }
}
