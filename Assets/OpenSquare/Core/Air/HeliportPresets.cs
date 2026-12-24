using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The ready-made heliports and vertiports (issue #1423, decision AP1): package data of
    /// kind <c>heliport</c> in the same catalogue as the airports
    /// (<c>core.transport/transport/airport-presets.toml</c>), laid out by
    /// <see cref="Build"/> as true parts the player can change: the pads in a row across
    /// their first approach path, each with its paths spread over 180°, the stands in a row
    /// beside them with a charger at each (a vertiport), and the fire cover beyond. Its price is the
    /// sum of its parts.
    /// </summary>
    public static class HeliportPresets
    {
        /// <summary>Most pads, stands and paths a preset lays out.</summary>
        public const int MaxPads = 8, MaxStands = 40;

        /// <summary>What is wrong with a heliport preset read from a file.</summary>
        public static void Check(AirportPreset p, List<string> problems)
        {
            if (!(p.PadDM >= 3f && p.PadDM <= 40f)) problems.Add("'pad_d_m' must be 3 to 40");
            if (p.Pads < 1 || p.Pads > MaxPads) problems.Add($"'pads' must be 1 to {MaxPads}");
            if (p.Paths < 1 || p.Paths > HeliportDesign.MaxPaths) problems.Add($"'paths' must be 1 to {HeliportDesign.MaxPaths}");
            if (p.HeliStands < 0 || p.HeliStands > MaxStands) problems.Add($"'heli_stands' must be 0 to {MaxStands}");
            if (p.PadHeightM < 0f || p.PadHeightM > 500f) problems.Add("'pad_height_m' must be 0 to 500");
            if (p.PadHeightM > 0f && p.Host == HeliHost.Ground) problems.Add("a pad above the ground stands on a 'host' (station, car-park, building or terminal)");
            if (p.PadHeightM <= 0f && p.Host != HeliHost.Ground) problems.Add("a pad on a 'host' needs a 'pad_height_m' above 0");
            if (p.PadHeightM > 0f && !p.Lift && !p.Stair) problems.Add("a pad on a roof needs a 'lift' or a 'stair' core");
            if (p.Vertiport && p.HeliStands < 1) problems.Add("a vertiport needs 'heli_stands'");
            if (p.ChargerKw < 0 || p.ChargerKw > 5_000) problems.Add("'charger_kw' must be 0 to 5000");
            if (p.ChargerKw > 0 && !p.Vertiport) problems.Add("only a vertiport has chargers ('vertiport = true')");
            if (p.Paths < 2) problems.Add("a pad needs at least two approach paths (Annex 14 4.2.7): 'paths' 2 or more");
        }

        /// <summary>
        /// Lays out <paramref name="preset"/> with its first pad at (<paramref name="x"/>, <paramref name="z"/>) and its first
        /// approach path flown in along <paramref name="headingDeg"/> (the pads continue to the right of it), each part
        /// priced and opening <see cref="AirportPartCatalog.BuildDays"/> after <paramref name="today"/>
        /// (<see cref="long.MinValue"/>: open at once). Throws for a preset that is not a heliport.
        /// A preset for a roof has its pads at <paramref name="padHeightM"/> when that is above 0: the roof that is there.
        /// </summary>
        public static AirportPlan Build(AirportPreset preset, float x, float z, float headingDeg, long today = long.MinValue, float padHeightM = 0f)
        {
            if (preset == null) throw new ArgumentNullException(nameof(preset));
            if (preset.Kind != AirportPresetKind.Heliport) throw new ArgumentException("not a heliport preset", nameof(preset));
            var plan = new AirportPlan();
            HeliportRules rules = AerodromeRules.Current.Heliport;
            HeliPadSize size = HeliportDesign.Size(preset.PadDM, rules);
            double yaw = AirportRunway.NormaliseDegrees(headingDeg) * Math.PI / 180.0;
            float fx = (float)Math.Sin(yaw), fz = (float)Math.Cos(yaw), rx = fz, rz = -fx;
            (float x, float z) P(float along, float right) => (x + fx * along + rx * right, z + fz * along + rz * right);

            AirportPart Add(AirportPart part)
            {
                part.CostCents = AirportPartCatalog.PriceCents(part);
                part.OpensDay = today == long.MinValue ? long.MinValue : today + AirportPartCatalog.BuildDays(part);
                return plan.Add(part);
            }

            // The pads in a row, a site and a half apart, so the take-off and safety areas never touch.
            float pitch = (float)(size.Site * 1.5);
            var pads = new List<AirportPart>();
            for (int i = 0; i < preset.Pads; i++)
            {
                var pad = new AirportPart
                {
                    Kind = AirportPartKind.HeliPad,
                    HeadingDeg = AirportRunway.NormaliseDegrees(headingDeg),
                    SizeX = preset.PadDM,
                    SizeZ = preset.PadHeightM > 0f && padHeightM > 0f ? padHeightM : preset.PadHeightM,
                    Value = HeliportDesign.Flags(preset.Vertiport, preset.Lift, preset.Stair, preset.Host),
                };
                pad.Points.Add(P(0f, i * pitch));
                pads.Add(Add(pad));
            }

            foreach (AirportPart pad in pads)
            {
                for (int k = 0; k < preset.Paths; k++)
                {
                    float spread = preset.Paths > 1 ? 180f * k / (preset.Paths - 1) : 0f;
                    var path = new AirportPart { Kind = AirportPartKind.HeliApproach, Value = pad.Id, HeadingDeg = AirportRunway.NormaliseDegrees(headingDeg + spread) };
                    path.Points.Add(pad.At);
                    Add(path);
                }
            }

            // The stands in a row to the right of the pads, beyond their safety areas, a charger at each.
            float standSize = (float)(preset.PadDM * rules.StandFactor);
            float rowAcross = (float)(size.Site * 0.5 + standSize * 0.5 + 6.0) + (preset.Pads - 1) * pitch;
            float standPitch = standSize + 4f;
            for (int i = 0; i < preset.HeliStands; i++)
            {
                var stand = new AirportPart { Kind = AirportPartKind.HeliStand, HeadingDeg = AirportRunway.NormaliseDegrees(headingDeg + 90f), SizeX = preset.PadDM, Value = 0 };
                stand.Points.Add(P(i * standPitch - (preset.HeliStands - 1) * standPitch * 0.5f, rowAcross));
                AirportPart placed = Add(stand);
                if (preset.ChargerKw > 0)
                {
                    var charger = new AirportPart { Kind = AirportPartKind.HeliCharger, Value = preset.ChargerKw, Count = placed.Id, HeadingDeg = stand.HeadingDeg };
                    charger.Points.Add(P(i * standPitch - (preset.HeliStands - 1) * standPitch * 0.5f, rowAcross + standSize * 0.5f + 1.5f));
                    Add(charger);
                }
            }

            if (preset.FireCover)
            {
                var fire = new AirportPart { Kind = AirportPartKind.HeliFireCover, Value = HeliportDesign.FireCategoryFor(preset.PadDM, rules), HeadingDeg = AirportRunway.NormaliseDegrees(headingDeg) };
                fire.Points.Add(P(0f, -(float)(size.Site * 0.5 + 12.0)));
                Add(fire);
            }

            return plan;
        }

        /// <summary>The price of a heliport preset, cents (the sum of its parts).</summary>
        public static long PriceCents(AirportPreset preset) => Build(preset, 0f, 0f, 0f).CostCents;
    }
}
