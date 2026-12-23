using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Air
{
    /// <summary>A ship channel drawn on the map (a river, canal or fairway of the waterway network): its centre line and width, for a waterlane's check (decision AW3).</summary>
    public sealed class ShipChannel
    {
        public readonly List<(float x, float z)> Points = new List<(float x, float z)>();
        public float WidthM;

        /// <summary>A natural river boats use rather than a channel drawn for them: a waterlane over it warns (boats will cross it) instead of being refused.</summary>
        public bool WarnOnly;

        public ShipChannel(IEnumerable<(float x, float z)> points, float widthM)
        {
            if (points != null) Points.AddRange(points);
            WidthM = widthM;
        }
    }

    /// <summary>
    /// The checks of a seaplane base (issue #1424; docs/AVIATION.md "Seaplane bases"): version 1
    /// looks at depth only (decision AW1), with the waterlane's length and width and the drawn
    /// ship channels (AW3). A preferred value warns, a limit refuses
    /// (<see cref="SeaplaneRules"/>). Plain arithmetic, the same on every machine; the water's
    /// depth comes in as a function (the map's sea-floor data, #1266).
    /// </summary>
    public static class SeaplaneReview
    {
        /// <summary>Metres between the depth samples along a waterlane's centre line and edges.</summary>
        public const float SampleM = 25f;

        /// <summary>
        /// Goes through the base's parts and returns what is wrong: refusals (the part may not be
        /// built so) and warnings. <paramref name="depthAt"/> is the water's depth at a point of
        /// the map in metres (0 on land); <paramref name="channels"/> the drawn ship channels (may
        /// be null); <paramref name="design"/> the base's design aircraft (default: none).
        /// </summary>
        public static List<AirportFinding> Check(SeaplaneBase b, Func<float, float, float> depthAt, IReadOnlyList<ShipChannel> channels, SeaplaneNeeds design = default, SeaplaneRules rules = null)
        {
            rules ??= SeaplaneRules.Current;
            var list = new List<AirportFinding>();
            float depthLimit = (float)Math.Max(rules.DepthLimitM, design.MinDepthM);
            float depthPreferred = Math.Max(rules.DepthPreferredM, depthLimit);
            float narrowest = b.NarrowestLaneM(rules);
            if (b.Plan.Count(AirportPartKind.Waterlane) == 0) list.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("A seaplane base needs a waterlane."), 0));
            else if (b.Berths == 0 && b.Plan.Count(AirportPartKind.Ramp) == 0) list.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("No aircraft can stop here: the base needs a floating berth or a ramp."), 0));

            foreach (AirportPart p in b.Plan.Parts)
            {
                switch (p.Kind)
                {
                    case AirportPartKind.Waterlane:
                        CheckLane(p, list, depthAt, channels, design, rules, depthLimit, depthPreferred);
                        break;
                    case AirportPartKind.TaxiChannel:
                        CheckTaxiChannel(p, list, depthAt, channels, rules, depthLimit);
                        break;
                    case AirportPartKind.TurningBasin:
                    {
                        if (p.Value < rules.TurningBasinLimitM)
                            // TRANSLATORS: A check of the seaplane tool: a turning basin is too small to turn in; {0} is its least diameter, a distance.
                            list.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("A turning basin is at least {0} across."), p.Id, DisplayUnits.Height(Math.Ceiling(rules.TurningBasinLimitM))));
                        else if (narrowest > 0f && p.Value < narrowest * rules.TurningBasinWidthFactor)
                            // TRANSLATORS: A check of the seaplane tool: a turning basin is smaller than recommended; {0} is the diameter it should have, a distance.
                            list.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("A turning basin should be twice the waterlane's width: {0}."), p.Id, DisplayUnits.Height(Math.Ceiling(narrowest * rules.TurningBasinWidthFactor))));
                        (float cx, float cz) = p.At;
                        float r = Math.Max(0f, p.Value) * 0.5f;
                        float least = Least(depthAt, new[] { (cx, cz), (cx + r, cz), (cx - r, cz), (cx, cz + r), (cx, cz - r) });
                        Depth(list, p.Id, least, depthLimit, depthPreferred);
                        break;
                    }

                    case AirportPartKind.FloatingBerth:
                    case AirportPartKind.FuelDock:
                    {
                        Depth(list, p.Id, Least(depthAt, p.Points), depthLimit, depthPreferred);
                        if (!Reached(b, p, rules.BerthReachM)) list.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("No taxi channel, basin or waterlane reaches this part."), p.Id));
                        break;
                    }

                    case AirportPartKind.Ramp:
                    {
                        // The toe (the second point) must stand in the water; the shore end is dry.
                        (float tx, float tz) = p.Points.Count > 1 ? p.Points[1] : p.At;
                        Depth(list, p.Id, Least(depthAt, new[] { (tx, tz) }), depthLimit, depthLimit);
                        if (!Reached(b, p, rules.BerthReachM)) list.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("No taxi channel, basin or waterlane reaches this part."), p.Id));
                        break;
                    }
                }
            }

            return list;
        }

        /// <summary>
        /// Every check of a base (issue #1439): the parts at the water's low level
        /// (<paramref name="lowDepthAt"/>: low tide, a lake in a dry season), then its waves and current
        /// (<see cref="SeaplaneWater.Check"/>). Where the ruleset lets a base work the tide
        /// (<see cref="SeaplaneRules.TidalOps"/>) the usual depth (<paramref name="depthAt"/>) is what refuses and
        /// low water only warns.
        /// </summary>
        public static List<AirportFinding> CheckAll(SeaplaneBase b, Func<float, float, float> depthAt, Func<float, float, float> lowDepthAt, IReadOnlyList<ShipChannel> channels,
            in SeaplaneClimate sea, SeaplaneNeeds design = default, SeaplaneRules rules = null)
        {
            rules ??= SeaplaneRules.Current;
            List<AirportFinding> found = Check(b, rules.TidalOps ? depthAt : lowDepthAt ?? depthAt, channels, design, rules);
            if (rules.TidalOps && lowDepthAt != null && !Refuses(found) && Refuses(Check(b, lowDepthAt, null, design, rules)))
            {
                // TRANSLATORS: A check of the seaplane tool, where the rules let a base work with the tide.
                found.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("At low water it is too shallow: flights stop until the tide rises."), 0));
            }

            SeaplaneWater.Check(sea, design, found, rules);
            return found;
        }

        /// <summary>Whether any finding refuses.</summary>
        public static bool Refuses(IEnumerable<AirportFinding> findings)
        {
            foreach (AirportFinding f in findings)
            {
                if (f.Level == FindingLevel.Refuse) return true;
            }

            return false;
        }

        static void CheckLane(AirportPart p, List<AirportFinding> list, Func<float, float, float> depthAt, IReadOnlyList<ShipChannel> channels, SeaplaneNeeds design,
            SeaplaneRules rules, float depthLimit, float depthPreferred)
        {
            if (p.Points.Count < 2) return;
            float length = p.Length;
            float width = p.WidthM > 0f ? p.WidthM : rules.WidthPreferredM;
            // TRANSLATORS: A check of the seaplane tool: a waterlane (a stretch of water seaplanes take off from and land on) is too narrow; {0} is the least width, a distance.
            if (width < rules.WidthLimitM) list.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("A waterlane is at least {0} wide."), p.Id, DisplayUnits.Height(Math.Ceiling(rules.WidthLimitM))));
            // TRANSLATORS: A check of the seaplane tool: a waterlane is narrower than recommended; {0} is the recommended width, a distance.
            else if (width < rules.WidthPreferredM) list.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("A waterlane should be {0} wide."), p.Id, DisplayUnits.Height(Math.Ceiling(rules.WidthPreferredM))));
            if (design.Tod50WaterM > 0)
            {
                double limit = design.Tod50WaterM * rules.LengthFactorLimit, preferred = design.Tod50WaterM * rules.LengthFactorPreferred;
                // TRANSLATORS: A check of the seaplane tool: the waterlane is too short for the largest aircraft the base is built for; {0} is the least length, a distance.
                if (length < limit) list.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("The design aircraft needs a waterlane of at least {0}."), p.Id, DisplayUnits.Length(Math.Ceiling(limit))));
                // TRANSLATORS: A check of the seaplane tool: the waterlane is shorter than recommended for the largest aircraft the base is built for; {0} is the recommended length, a distance.
                else if (length < preferred) list.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("The design aircraft takes off more safely from a waterlane of {0}."), p.Id, DisplayUnits.Length(Math.Ceiling(preferred))));
            }

            // Depth over the lane's whole width: the centre line and both edges.
            (float ax, float az) = p.Points[0];
            (float bx, float bz) = p.Points[p.Points.Count - 1];
            float dx = bx - ax, dz = bz - az, len = (float)Math.Sqrt(dx * dx + dz * dz);
            var samples = new List<(float x, float z)>();
            if (len > 0f)
            {
                float nx = -dz / len * width * 0.5f, nz = dx / len * width * 0.5f;
                int steps = Math.Max(1, (int)Math.Ceiling(len / SampleM));
                for (int i = 0; i <= steps; i++)
                {
                    float t = i / (float)steps, x = ax + dx * t, z = az + dz * t;
                    samples.Add((x, z));
                    samples.Add((x + nx, z + nz));
                    samples.Add((x - nx, z - nz));
                }
            }
            else
            {
                samples.Add((ax, az));
            }

            Depth(list, p.Id, Least(depthAt, samples), depthLimit, depthPreferred);
            if (channels == null) return;
            float closest = float.PositiveInfinity;
            bool onRiver = false;
            foreach (ShipChannel c in channels)
            {
                float gap = Gap(p.Points, width, c);
                if (c.WarnOnly) onRiver |= gap <= 0f;
                else closest = Math.Min(closest, gap);
            }

            if (onRiver && closest > 0f) list.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("This waterlane lies on a river that boats use: they will have to give way."), p.Id));

            if (closest <= 0f) list.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("A waterlane may not cross a shipping channel."), p.Id));
            // TRANSLATORS: A check of the seaplane tool: a waterlane lies close to a channel ships use; {0} is the distance between them.
            else if (closest < rules.ShippingBufferM) list.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("This waterlane is {0} from a shipping channel: boats will cross it."), p.Id, DisplayUnits.Length(Math.Round(closest))));
        }

        static void CheckTaxiChannel(AirportPart p, List<AirportFinding> list, Func<float, float, float> depthAt, IReadOnlyList<ShipChannel> channels, SeaplaneRules rules, float depthLimit)
        {
            float width = p.WidthM > 0f ? p.WidthM : rules.TaxiChannelPreferredM;
            // TRANSLATORS: A check of the seaplane tool: a taxi channel (the water seaplanes taxi along to their berths) is too narrow; {0} is the least width, a distance.
            if (width < rules.TaxiChannelLimitM) list.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("A taxi channel is at least {0} wide."), p.Id, DisplayUnits.Height(Math.Ceiling(rules.TaxiChannelLimitM))));
            // TRANSLATORS: A check of the seaplane tool: a taxi channel is narrower than recommended; {0} is the recommended width, a distance.
            else if (width < rules.TaxiChannelPreferredM) list.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("A taxi channel should be {0} wide."), p.Id, DisplayUnits.Height(Math.Ceiling(rules.TaxiChannelPreferredM))));
            var samples = new List<(float x, float z)>();
            for (int i = 0; i < p.Points.Count; i++)
            {
                samples.Add(p.Points[i]);
                if (i == 0) continue;
                (float x0, float z0) = p.Points[i - 1];
                (float x1, float z1) = p.Points[i];
                float len = (float)Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0));
                int steps = (int)(len / SampleM);
                for (int s = 1; s < steps; s++) samples.Add((x0 + (x1 - x0) * s / steps, z0 + (z1 - z0) * s / steps));
            }

            Depth(list, p.Id, Least(depthAt, samples), depthLimit, depthLimit);
            if (channels == null) return;
            foreach (ShipChannel c in channels)
            {
                if (Gap(p.Points, width, c) <= 0f)
                {
                    list.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("This taxi channel lies in a shipping channel: boats will hold the aircraft up."), p.Id));
                    break;
                }
            }
        }

        static void Depth(List<AirportFinding> list, int partId, float least, float limit, float preferred)
        {
            if (!(least > 0f)) list.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("Part of it lies on dry land."), partId));
            // TRANSLATORS: A check of the seaplane tool: the water under a part is too shallow for seaplanes; {0} is the least depth found, {1} the depth needed, both distances.
            else if (least < limit) list.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("The water is too shallow: {0} is the least here, and it needs {1}."), partId, Depth(least), Depth(limit)));
            // TRANSLATORS: A check of the seaplane tool: the water under a part is shallower than recommended; {0} is the least depth found, {1} the recommended depth, both distances.
            else if (least < preferred) list.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("The water is shallow: {0} is the least here, {1} is better."), partId, Depth(least), Depth(preferred)));
        }

        // A depth, down to the tenth below, in the player's units.
        static string Depth(float v) => DisplayUnits.Height(Math.Floor(v * 10f) / 10f);

        static float Least(Func<float, float, float> depthAt, IEnumerable<(float x, float z)> points)
        {
            float least = float.PositiveInfinity;
            foreach ((float x, float z) in points) least = Math.Min(least, depthAt == null ? 0f : depthAt(x, z));
            return float.IsPositiveInfinity(least) ? 0f : least;
        }

        /// <summary>Whether a berth, ramp or dock lies within <paramref name="reachM"/> of a taxi channel, basin or waterlane.</summary>
        static bool Reached(SeaplaneBase b, AirportPart part, float reachM)
        {
            foreach (AirportPart other in b.Plan.Parts)
            {
                if (other.Kind != AirportPartKind.TaxiChannel && other.Kind != AirportPartKind.TurningBasin && other.Kind != AirportPartKind.Waterlane) continue;
                float slack = other.Kind == AirportPartKind.TurningBasin ? other.Value * 0.5f : 0f;
                foreach ((float x, float z) in part.Points)
                {
                    if (DistanceToPolyline(x, z, other.Points) <= reachM + slack) return true;
                }
            }

            return false;
        }

        // ---------------------------------------------------------------- geometry

        /// <summary>The clear distance between a waterlane (centre line of <paramref name="width"/>) and a ship channel: negative or zero where they overlap.</summary>
        public static float Gap(IReadOnlyList<(float x, float z)> lane, float width, ShipChannel channel)
        {
            float best = float.PositiveInfinity;
            if (lane.Count == 0 || channel.Points.Count == 0) return best;
            for (int i = 0; i < Math.Max(1, lane.Count - 1); i++)
            {
                (float ax, float az) = lane[i];
                (float bx, float bz) = lane[Math.Min(i + 1, lane.Count - 1)];
                for (int k = 0; k < Math.Max(1, channel.Points.Count - 1); k++)
                {
                    (float cx, float cz) = channel.Points[k];
                    (float dx, float dz) = channel.Points[Math.Min(k + 1, channel.Points.Count - 1)];
                    best = Math.Min(best, SegmentDistance(ax, az, bx, bz, cx, cz, dx, dz));
                }
            }

            return best - width * 0.5f - channel.WidthM * 0.5f;
        }

        /// <summary>The distance between two segments, metres (0 where they cross).</summary>
        public static float SegmentDistance(float ax, float az, float bx, float bz, float cx, float cz, float dx, float dz)
        {
            if (Crosses(ax, az, bx, bz, cx, cz, dx, dz)) return 0f;
            float d = DistanceToSegment(ax, az, cx, cz, dx, dz);
            d = Math.Min(d, DistanceToSegment(bx, bz, cx, cz, dx, dz));
            d = Math.Min(d, DistanceToSegment(cx, cz, ax, az, bx, bz));
            return Math.Min(d, DistanceToSegment(dx, dz, ax, az, bx, bz));
        }

        static bool Crosses(float ax, float az, float bx, float bz, float cx, float cz, float dx, float dz)
        {
            double d1 = Cross(cx, cz, dx, dz, ax, az), d2 = Cross(cx, cz, dx, dz, bx, bz);
            double d3 = Cross(ax, az, bx, bz, cx, cz), d4 = Cross(ax, az, bx, bz, dx, dz);
            return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
        }

        static double Cross(float ox, float oz, float px, float pz, float qx, float qz) => (double)(px - ox) * (qz - oz) - (double)(pz - oz) * (qx - ox);

        /// <summary>The distance from a point to a segment, metres.</summary>
        public static float DistanceToSegment(float px, float pz, float ax, float az, float bx, float bz)
        {
            double dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
            double t = l2 <= 0 ? 0 : Math.Max(0, Math.Min(1, ((px - ax) * dx + (pz - az) * dz) / l2));
            double qx = ax + dx * t - px, qz = az + dz * t - pz;
            return (float)Math.Sqrt(qx * qx + qz * qz);
        }

        static float DistanceToPolyline(float x, float z, IReadOnlyList<(float x, float z)> line)
        {
            if (line.Count == 0) return float.PositiveInfinity;
            if (line.Count == 1) return (float)Math.Sqrt((x - line[0].x) * (x - line[0].x) + (z - line[0].z) * (z - line[0].z));
            float best = float.PositiveInfinity;
            for (int i = 1; i < line.Count; i++) best = Math.Min(best, DistanceToSegment(x, z, line[i - 1].x, line[i - 1].z, line[i].x, line[i].z));
            return best;
        }

        // ---------------------------------------------------------------- who may fly

        /// <summary>
        /// Why an aircraft of <paramref name="needs"/> may not use the base on day <paramref name="day"/>,
        /// or null when it may (marked for translation): it is a water aircraft; an open waterlane is
        /// long enough (<see cref="SeaplaneRules.LengthFactorLimit"/> times its take-off distance), wide
        /// enough and deep enough for it (its own minimum depth too); and an open berth takes its span
        /// (or, for an amphibian, a ramp is open). The waterlane limits which types may fly the line.
        /// </summary>
        public static string Refusal(SeaplaneBase b, in SeaplaneNeeds needs, long day, Func<float, float, float> depthAt, SeaplaneRules rules = null)
        {
            rules ??= SeaplaneRules.Current;
            if (!needs.IsWaterAircraft) return Translations.Mark("That aircraft cannot take off from water.");
            bool laneOk = false, shallow = false, narrow = false, short_ = false;
            foreach (AirportPart lane in b.Waterlanes)
            {
                if (!lane.IsOpenOn(day) || lane.Points.Count < 2) continue;
                float width = lane.WidthM > 0f ? lane.WidthM : rules.WidthPreferredM;
                if (lane.Length < needs.Tod50WaterM * rules.LengthFactorLimit) { short_ = true; continue; }
                if (width < rules.WidthLimitM) { narrow = true; continue; }
                (float ax, float az) = lane.Points[0];
                (float bx, float bz) = lane.Points[lane.Points.Count - 1];
                float least = float.PositiveInfinity;
                int steps = Math.Max(1, (int)Math.Ceiling(lane.Length / SampleM));
                for (int i = 0; i <= steps; i++) least = Math.Min(least, depthAt == null ? 0f : depthAt(ax + (bx - ax) * i / steps, az + (bz - az) * i / steps));
                if (least < Math.Max(rules.DepthLimitM, needs.MinDepthM)) { shallow = true; continue; }
                laneOk = true;
                break;
            }

            if (!laneOk)
            {
                if (short_) return Translations.Mark("No waterlane here is long enough for that aircraft.");
                if (narrow) return Translations.Mark("No waterlane here is wide enough.");
                if (shallow) return Translations.Mark("The water is too shallow here for that aircraft.");
                return Translations.Mark("This base has no open waterlane.");
            }

            foreach (AirportPart p in b.Plan.Of(AirportPartKind.FloatingBerth))
            {
                if (p.IsOpenOn(day) && (p.Value <= 0 || p.Value >= needs.SpanM)) return null;
            }

            if (needs.Amphibian)
            {
                foreach (AirportPart p in b.Plan.Of(AirportPartKind.Ramp))
                {
                    if (p.IsOpenOn(day)) return null;
                }
            }

            return Translations.Mark("This base has no open berth that takes that aircraft.");
        }
    }
}
