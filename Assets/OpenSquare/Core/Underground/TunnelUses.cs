using System;
using OpenSquare.Core.Rail;

namespace OpenSquare.Core.Underground
{
    /// <summary>What runs in a tunnel: each has rules of its own (#1679). Part of the save format: append only.</summary>
    public enum TunnelUse : byte
    {
        Road,
        /// <summary>A road for buses alone.</summary>
        BusRoad,
        /// <summary>Tram track without other traffic.</summary>
        Tram,
        LightRail,
        Metro,
        MainLine,
        HighSpeed,
        Rack,
        Maglev,
        VacuumTube,
        Monorail,
        Funicular,
        FootCycle,
        Canal,
    }

    /// <summary>What can go wrong in a tunnel.</summary>
    public enum TunnelIncident : byte
    {
        None,
        Fire,
        /// <summary>A vacuum tube's section fills with air (#1679).</summary>
        PressureLoss,
    }

    /// <summary>The rules of one use of tunnels. Metres, euro cents, years; grades as fractions.</summary>
    public sealed class TunnelUseRules
    {
        /// <summary>Steepest grade inside; 0 leaves it to the line's own rules.</summary>
        public float MaxGrade;

        /// <summary>Steepest grade of a ramp no longer than <see cref="ShortRampLength"/>, metres (#1763); 0 for none steeper than the rest.</summary>
        public float ShortMaxGrade;
        public float ShortRampLength;

        /// <summary>The grade of a ramp asked to be gentle; 0 for half the steepest.</summary>
        public float GentleGrade;

        /// <summary>Tunnels at least this long need emergency exits, at most <see cref="ExitSpacing"/> apart.</summary>
        public float ExitsFrom = 500f;
        public float ExitSpacing = 500f;

        /// <summary>Exhaust in the bore: jet fans from the rules' length.</summary>
        public bool JetFans;

        /// <summary>Stairs beside the track all the way, so no exit shafts (rack railways, funiculars).</summary>
        public bool StairsAlongside;

        /// <summary>The air a train pushes sizes the bore and makes a pressure wave at the mouth.</summary>
        public bool PushesAir;

        public TunnelIncident Incident;

        /// <summary>What an entrance costs against a road's of the same width: small ones have no control building (estimates).</summary>
        public double PortalShare = 1.0;

        /// <summary>Lighting, drainage, cables and safety systems, a metre of bore.</summary>
        public long FitOutPerMetreCents;

        /// <summary>Inspection, cleaning and small repairs, a metre of bore a year, before traffic, water and equipment.</summary>
        public long UpkeepPerMetreYearCents;

        /// <summary>The equipment's life, and the share of the fit-out its renewal costs, basis points.</summary>
        public int RenewalYears = 20;
        public int RenewalShareBp = 6_000;

        public TunnelUseRules Clone() => (TunnelUseRules)MemberwiseClone();
    }

    /// <summary>
    /// The rules by use (#1679). Sources: exits after the EU road directive (500 m), the rail TSI and
    /// BOStrab § 30 (300 m to the nearest exit or platform, so 600 m between them); upkeep after COST 345
    /// (road, €260 to €400 a metre of two-lane tunnel a year, everything counted) and the Gotthard base
    /// tunnel (about CHF 35 million a year for 57 km of twin bores, some €300 a metre of bore). The rest
    /// are estimates between them. Grades (#1763) by the standards and tunnels docs/TUNNELS.md names.
    /// </summary>
    public static class TunnelUses
    {
        public static readonly int Count = Enum.GetValues(typeof(TunnelUse)).Length;

        public static TunnelUse Of(RailKind kind) => kind switch
        {
            RailKind.LightRail => TunnelUse.LightRail,
            RailKind.Metro => TunnelUse.Metro,
            RailKind.HighSpeed => TunnelUse.HighSpeed,
            RailKind.Rack => TunnelUse.Rack,
            RailKind.Maglev => TunnelUse.Maglev,
            RailKind.VacuumTube => TunnelUse.VacuumTube,
            _ => TunnelUse.MainLine,
        };

        public static bool IsRoad(TunnelUse use) => use == TunnelUse.Road || use == TunnelUse.BusRoad;

        /// <summary>The defaults, by <see cref="TunnelUse"/>.</summary>
        public static TunnelUseRules[] Defaults()
        {
            var r = new TunnelUseRules[Count];
            r[(int)TunnelUse.Road] = new TunnelUseRules { MaxGrade = 0.05f, ShortMaxGrade = 0.07f, ShortRampLength = 300f, GentleGrade = 0.03f, JetFans = true, Incident = TunnelIncident.Fire, FitOutPerMetreCents = 400_000, UpkeepPerMetreYearCents = 15_000 };
            r[(int)TunnelUse.BusRoad] = new TunnelUseRules { MaxGrade = 0.05f, ShortMaxGrade = 0.08f, ShortRampLength = 150f, GentleGrade = 0.03f, JetFans = true, Incident = TunnelIncident.Fire, FitOutPerMetreCents = 350_000, UpkeepPerMetreYearCents = 14_000 };
            r[(int)TunnelUse.Tram] = new TunnelUseRules { MaxGrade = 0.08f, ShortMaxGrade = 0.10f, ShortRampLength = 300f, ExitsFrom = 600f, ExitSpacing = 600f, Incident = TunnelIncident.Fire, FitOutPerMetreCents = 300_000, UpkeepPerMetreYearCents = 15_000 };
            r[(int)TunnelUse.LightRail] = new TunnelUseRules { ShortMaxGrade = 0.085f, ShortRampLength = 500f, ExitsFrom = 600f, ExitSpacing = 600f, Incident = TunnelIncident.Fire, FitOutPerMetreCents = 300_000, UpkeepPerMetreYearCents = 16_000 };
            r[(int)TunnelUse.Metro] = new TunnelUseRules { ShortMaxGrade = 0.057f, ShortRampLength = 500f, ExitsFrom = 600f, ExitSpacing = 600f, Incident = TunnelIncident.Fire, FitOutPerMetreCents = 400_000, UpkeepPerMetreYearCents = 20_000 };
            r[(int)TunnelUse.MainLine] = new TunnelUseRules { ShortMaxGrade = 0.04f, ShortRampLength = 1_000f, PushesAir = true, Incident = TunnelIncident.Fire, FitOutPerMetreCents = 400_000, UpkeepPerMetreYearCents = 25_000 };
            r[(int)TunnelUse.HighSpeed] = new TunnelUseRules { ShortMaxGrade = 0.04f, ShortRampLength = 6_000f, PushesAir = true, Incident = TunnelIncident.Fire, FitOutPerMetreCents = 450_000, UpkeepPerMetreYearCents = 30_000 };
            r[(int)TunnelUse.Rack] = new TunnelUseRules { StairsAlongside = true, Incident = TunnelIncident.Fire, FitOutPerMetreCents = 250_000, UpkeepPerMetreYearCents = 15_000 };
            r[(int)TunnelUse.Maglev] = new TunnelUseRules { PushesAir = true, Incident = TunnelIncident.Fire, FitOutPerMetreCents = 500_000, UpkeepPerMetreYearCents = 30_000 };
            r[(int)TunnelUse.VacuumTube] = new TunnelUseRules { Incident = TunnelIncident.PressureLoss, FitOutPerMetreCents = 600_000, UpkeepPerMetreYearCents = 25_000 };
            r[(int)TunnelUse.Monorail] = new TunnelUseRules { Incident = TunnelIncident.Fire, FitOutPerMetreCents = 300_000, UpkeepPerMetreYearCents = 16_000 };
            r[(int)TunnelUse.Funicular] = new TunnelUseRules { PortalShare = 0.5, StairsAlongside = true, Incident = TunnelIncident.Fire, FitOutPerMetreCents = 200_000, UpkeepPerMetreYearCents = 10_000 };
            r[(int)TunnelUse.FootCycle] = new TunnelUseRules { PortalShare = 0.2, MaxGrade = 0.08f, ShortMaxGrade = 0.10f, ShortRampLength = 30f, GentleGrade = 0.05f, ExitsFrom = 600f, ExitSpacing = 600f, FitOutPerMetreCents = 120_000, UpkeepPerMetreYearCents = 8_000 };
            r[(int)TunnelUse.Canal] = new TunnelUseRules { PortalShare = 0.5, ExitsFrom = 1_000f, ExitSpacing = 1_000f, FitOutPerMetreCents = 100_000, UpkeepPerMetreYearCents = 8_000, RenewalYears = 40 };
            return r;
        }
    }
}
