using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The ready-made seaplane bases (decision AP1; generic layouts patterned on real sites, the
    /// research's section C4: a harbour flight centre, a lake base, a lagoon hub, a city river dock).
    /// Laid out in the waterlane's frame: the waterlanes on the water side, a taxi channel along
    /// the lane's strip, a turning basin at each end, the berths in a row on the shore side of the
    /// channel with the fuel dock and ramp at its ends, then the terminal, hangar and windsock.
    /// </summary>
    public static class SeaplanePresets
    {
        /// <summary>The presets in play, in catalogue order.</summary>
        public static IReadOnlyList<AirportPreset> All => AirportPresets.OfKind(AirportPresetKind.SeaplaneBase);

        public static AirportPreset Find(string id)
        {
            foreach (AirportPreset p in All)
            {
                if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) return p;
            }

            return null;
        }

        /// <summary>Most berths a preset lays out.</summary>
        public const int MaxBerths = 120;

        /// <summary>What is wrong with a preset read from a file, appended to <paramref name="problems"/>.</summary>
        public static void Check(AirportPreset p, List<string> problems)
        {
            if (string.IsNullOrEmpty(p.DesignAircraft) || p.DesignAircraft.IndexOf('/') <= 0) problems.Add("'design_aircraft' is <package id>/<asset id>");
            if (!(p.MinRunwayM >= 300 && p.MinRunwayM <= p.DefaultRunwayM && p.DefaultRunwayM <= p.MaxRunwayM && p.MaxRunwayM <= 6_000))
                problems.Add("lane lengths must be 300 <= min_runway_m <= default_runway_m <= max_runway_m <= 6000");
            if (p.Lanes < 1 || p.Lanes > 8) problems.Add("'lanes' is 1 to 8");
            if (p.LaneSpacingM < 150 || p.LaneSpacingM > 2_000) problems.Add("'lane_spacing_m' is 150 to 2000");
            if (p.LaneWidthM != 0 && (p.LaneWidthM < 30 || p.LaneWidthM > 300)) problems.Add("'lane_width_m' is 0 (the rules') or 30 to 300");
            if (p.Berths < 0 || p.Berths > MaxBerths) problems.Add($"'berths' is 0 to {MaxBerths}");
            if (p.Kind != AirportPresetKind.SeaplaneBase) problems.Add("not a seaplane base");
            if (p.Berths == 0 && !p.Ramp) problems.Add("a base needs berths or a ramp");
            if (p.BerthSpanM < 5 || p.BerthSpanM > 60) problems.Add("'berth_span_m' is 5 to 60");
            if (p.FuelDockPlaces < 0 || p.FuelDockPlaces > 10) problems.Add("'fuel_dock_places' is 0 to 10");
            if (p.TurningBasins < 0 || p.TurningBasins > 2) problems.Add("'turning_basins' is 0, 1 or 2");
            if (p.TerminalPassengersPerHour < 0 || p.TerminalPassengersPerHour > 2_000) problems.Add("'terminal_passengers_per_hour' is 0 to 2000");
        }

        /// <summary>A waterlane length for a preset: whole 10 m within its range.</summary>
        public static int ClampLane(AirportPreset preset, float lengthM)
        {
            float l = lengthM > 0f ? lengthM : preset.DefaultRunwayM;
            return (int)Math.Round(Math.Max(preset.MinRunwayM, Math.Min(preset.MaxRunwayM, l)) / 10f) * 10;
        }

        /// <summary>
        /// Lays out <paramref name="preset"/> round <paramref name="lane"/> (a waterlane's middle, heading and
        /// length), its shore on <paramref name="side"/> (+1 right of the heading), every part priced and
        /// opening <see cref="SeaplanePartCatalog.BuildDays"/> after <paramref name="today"/>
        /// (<see cref="long.MinValue"/>: open at once). The base's night flag starts from the preset's.
        /// </summary>
        public static SeaplaneBase Build(AirportPreset preset, in AirportRunway lane, int side, long today = long.MinValue, SeaplaneRules rules = null)
        {
            if (preset == null) throw new ArgumentNullException(nameof(preset));
            rules ??= SeaplaneRules.Current;
            var b = new SeaplaneBase { PresetId = preset.Id, DesignAircraft = preset.DesignAircraft, NightOps = preset.NightOps || rules.NightOps };
            AirportPlan plan = b.Plan;
            int s = side < 0 ? -1 : 1;
            AirportRunway rw = lane;
            (float x, float z) P(float along, float across)
            {
                rw.ToWorld(along, across * s, out float x, out float z);
                return (x, z);
            }

            float facing = AirportRunway.NormaliseDegrees(rw.HeadingDeg - 90f * s);   // from the shore towards the water
            float half = rw.LengthM * 0.5f;
            float width = preset.LaneWidthM > 0 ? preset.LaneWidthM : rules.WidthPreferredM;

            AirportPart Add(AirportPart p)
            {
                p.CostCents = SeaplanePartCatalog.PriceCents(p);
                p.OpensDay = today == long.MinValue ? long.MinValue : today + SeaplanePartCatalog.BuildDays(p);
                return plan.Add(p);
            }

            AirportPart Line(AirportPartKind kind, float w, params (float x, float z)[] points)
            {
                var p = new AirportPart { Kind = kind, WidthM = w };
                p.Points.AddRange(points);
                return Add(p);
            }

            // The waterlanes on the water side: the first on the line drawn, the rest further out.
            for (int k = 0; k < preset.Lanes; k++) Line(AirportPartKind.Waterlane, preset.LaneWidthM, P(-half, -k * preset.LaneSpacingM), P(half, -k * preset.LaneSpacingM));

            // The taxi channel along the first lane's strip (ICAO: 30 m each side), on the shore side.
            float channelW = rules.TaxiChannelPreferredM;
            float channelAcross = width * 0.5f + 30f + channelW * 0.5f;
            bool hasShoreWork = preset.Berths > 0 || preset.Ramp || preset.FuelDockPlaces > 0;
            float basin = (float)Math.Max(rules.TurningBasinLimitM, width * rules.TurningBasinWidthFactor);
            float reach = half + 60f + (preset.TurningBasins > 0 ? basin * 0.5f : 0f);
            if (hasShoreWork)
            {
                Line(AirportPartKind.TaxiChannel, channelW, P(-reach, channelAcross), P(reach, channelAcross));
                for (int k = 1; k < preset.Lanes; k++)
                {
                    // To each further lane round the strip's end (60 m beyond the lane's end).
                    Line(AirportPartKind.TaxiChannel, channelW, P(-half - 60f, channelAcross), P(-half - 60f, -k * preset.LaneSpacingM), P(-half, -k * preset.LaneSpacingM));
                }
            }

            if (hasShoreWork)
            {
                for (int i = 0; i < preset.TurningBasins; i++)
                {
                    float sign = i == 0 ? -1f : 1f;
                    var t = new AirportPart { Kind = AirportPartKind.TurningBasin, Value = (int)Math.Ceiling(basin) };
                    t.Points.Add(P(sign * (half + 60f), channelAcross));
                    Add(t);
                }
            }

            // The berths in rows on the shore side of the channel, aircraft nose to the water.
            float span = preset.BerthSpanM;
            float pitch = span + 15f;   // the wingtip clearance of 15 m (AC 150/5395-1B)
            int perRow = Math.Max(1, (int)((rw.LengthM + 2f * 60f) / pitch));
            int rows = preset.Berths > 0 ? (preset.Berths + perRow - 1) / perRow : 0;
            float firstRow = channelAcross + channelW * 0.5f + SeaplanePartCatalog.BerthLengthM(span) * 0.5f + 8f;
            float rowPitch = SeaplanePartCatalog.BerthLengthM(span) + 40f;
            float rowHalf = 0f;
            for (int i = 0; i < preset.Berths; i++)
            {
                int row = i / perRow, col = i % perRow;
                int inRow = Math.Min(perRow, preset.Berths - row * perRow);
                float along = (col - (inRow - 1) * 0.5f) * pitch;
                rowHalf = Math.Max(rowHalf, inRow * pitch * 0.5f);
                var berth = new AirportPart { Kind = AirportPartKind.FloatingBerth, Value = (int)span, HeadingDeg = facing };
                berth.Points.Add(P(along, firstRow + row * rowPitch));
                Add(berth);
            }

            float lastRow = firstRow + Math.Max(0, rows - 1) * rowPitch;
            if (preset.FuelDockPlaces > 0)
            {
                var dock = new AirportPart { Kind = AirportPartKind.FuelDock, Count = preset.FuelDockPlaces, HeadingDeg = facing };
                dock.Points.Add(P(rowHalf + 45f, firstRow));
                Add(dock);
            }

            if (preset.Ramp)
            {
                // Shore end behind the berths, the toe in the water beside the channel.
                float at = -(rowHalf + 45f);
                Line(AirportPartKind.Ramp, 12f, P(at, lastRow + 30f), P(at, channelAcross + channelW * 0.5f + 8f));
            }

            float behind = lastRow + SeaplanePartCatalog.BerthLengthM(span) * 0.5f + 25f;
            if (preset.TerminalPassengersPerHour > 0)
            {
                double area = Math.Max(300, preset.TerminalPassengersPerHour * 25.0);
                float depth = (float)Math.Max(15, Math.Min(35, Math.Sqrt(area / 2)));
                var t = new AirportPart { Kind = AirportPartKind.Terminal, Value = preset.TerminalPassengersPerHour, HeadingDeg = facing, SizeX = (float)(area / depth), SizeZ = depth };
                t.Points.Add(P(0f, behind + depth * 0.5f));
                Add(t);
            }

            if (preset.Hangar)
            {
                var h = new AirportPart { Kind = AirportPartKind.Hangar, HeadingDeg = facing };
                (float hx, float hz) = AirportPartCatalog.Size(h);
                h.Points.Add(P(rowHalf + 45f + 60f + hx * 0.5f, behind + hz * 0.5f));
                Add(h);
            }

            if (preset.Windsock)
            {
                var sock = new AirportPart { Kind = AirportPartKind.Windsock };
                sock.Points.Add(P(0f, hasShoreWork ? channelAcross + channelW * 0.5f + 4f : width * 0.5f + 12f));
                Add(sock);
            }

            return b;
        }
    }
}
