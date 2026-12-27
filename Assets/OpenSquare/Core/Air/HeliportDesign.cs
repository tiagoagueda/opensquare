using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Air
{
    /// <summary>What a pad stands on (issue #1423): the ground, or the roof of a facility it is one face of (docs/AVIATION.md "Hub faces").</summary>
    public enum HeliHost : byte
    {
        Ground = 0,
        Station = 1,
        CarPark = 2,
        Building = 3,
        Terminal = 4,
    }

    /// <summary>The sizes of a pad for a design helicopter of length D (<see cref="HeliportDesign.Size"/>), metres.</summary>
    public readonly struct HeliPadSize
    {
        public readonly double D, Fato, Tlof, Safety;

        public HeliPadSize(double d, double fato, double tlof, double safety)
        {
            D = d;
            Fato = fato;
            Tlof = tlof;
            Safety = safety;
        }

        /// <summary>The ground it takes: the take-off area and the safety area all round it, across.</summary>
        public double Site => Fato + 2 * Safety;
    }

    /// <summary>
    /// What a pad offers a hub (issue #1423, the seam for #1367 modular hubs): a pad on a
    /// station's or a car park's roof is one face of that building, reached through its
    /// lift or stair core. A hub reads the face to know where the pad's passengers join it.
    /// </summary>
    public readonly struct HeliHubFace
    {
        public readonly int PartId;
        public readonly HeliHost Host;
        public readonly float X, Z, HeightM;
        public readonly bool Lift, Stair;

        public HeliHubFace(int partId, HeliHost host, float x, float z, float heightM, bool lift, bool stair)
        {
            PartId = partId;
            Host = host;
            X = x;
            Z = z;
            HeightM = heightM;
            Lift = lift;
            Stair = stair;
        }

        public bool HasCore => Lift || Stair;
    }

    /// <summary>
    /// Heliports and vertiports from parts (issue #1423; docs/AVIATION.md "Heliports and
    /// vertiports"): the sizes from the design helicopter's length D (decision AH1: the
    /// take-off area 1.5 D, the touchdown area 0.83 D, a safety area of a quarter D and
    /// 3 m at least), the approach paths, the obstacle surface and the vertiport's
    /// vertical box, the fire category, and the movements a pad takes (decision AH3).
    /// Pure arithmetic, the same on every machine. The checks of a whole plan are in
    /// <see cref="HeliportReview"/>.
    /// </summary>
    public static class HeliportDesign
    {
        /// <summary>The bits of a pad part's <see cref="AirportPart.Value"/>: a vertiport, a lift core, a stair core; the host (<see cref="HeliHost"/>) from bit 4.</summary>
        public const int VertiportBit = 1, LiftBit = 2, StairBit = 4, HostShift = 4;

        /// <summary>Most approach paths a pad has.</summary>
        public const int MaxPaths = 4;

        /// <summary>A pad's take-off area edge is this much clear of obstacles above its own level, metres (Annex 14: a 25 cm surface at the area's edge).</summary>
        public const double SiteClearanceM = 0.25;

        public static bool IsVertiport(AirportPart pad) => (pad.Value & VertiportBit) != 0;

        public static bool HasLift(AirportPart pad) => (pad.Value & LiftBit) != 0;

        public static bool HasStair(AirportPart pad) => (pad.Value & StairBit) != 0;

        public static HeliHost HostOf(AirportPart pad) => (HeliHost)((pad.Value >> HostShift) & 15);

        /// <summary>A pad's height above the ground, metres (0: on the ground).</summary>
        public static float HeightOf(AirportPart pad) => Math.Max(0f, pad.SizeZ);

        public static bool IsElevated(AirportPart pad) => HeightOf(pad) > 0f;

        /// <summary>A pad's flags for <see cref="AirportPart.Value"/>.</summary>
        public static int Flags(bool vertiport, bool lift, bool stair, HeliHost host) =>
            (vertiport ? VertiportBit : 0) | (lift ? LiftBit : 0) | (stair ? StairBit : 0) | ((int)host << HostShift);

        /// <summary>A pad's design helicopter's D, metres: its own, or the old pads' (decision AH1).</summary>
        public static double DOf(AirportPart pad, HeliportRules rules = null) => pad.SizeX > 0f ? pad.SizeX : (rules ?? AerodromeRules.Current.Heliport).DefaultDM;

        /// <summary>The pad's take-off area, touchdown area and safety area for a helicopter of length <paramref name="d"/>.</summary>
        public static HeliPadSize Size(double d, HeliportRules rules = null)
        {
            HeliportRules r = rules ?? AerodromeRules.Current.Heliport;
            double fato = Math.Max(r.FatoFactor * d, r.FatoMinM);
            return new HeliPadSize(d, fato, r.TlofFactor * d, Math.Max(r.SafetyMinM, r.SafetyFactor * d));
        }

        public static HeliPadSize Size(AirportPart pad, HeliportRules rules = null) => Size(DOf(pad, rules), rules);

        /// <summary>The fire category H0 to H3 a pad for a helicopter of length <paramref name="d"/> needs (Annex 14 table 6-1, from the fuselage's length).</summary>
        public static int FireCategoryFor(double d, HeliportRules rules = null)
        {
            HeliportRules r = rules ?? AerodromeRules.Current.Heliport;
            double fuselage = d * r.FuselageShare;
            return fuselage >= r.FireH3M ? 3 : fuselage >= r.FireH2M ? 2 : fuselage >= r.FireH1M ? 1 : 0;
        }

        /// <summary>The approach paths of a pad, in id order.</summary>
        public static List<AirportPart> Paths(AirportPlan plan, AirportPart pad)
        {
            var list = new List<AirportPart>();
            foreach (AirportPart p in plan.Of(AirportPartKind.HeliApproach))
            {
                if (p.Value == pad.Id) list.Add(p);
            }

            return list;
        }

        /// <summary>The widest angle between any two of the headings, degrees 0 to 180.</summary>
        public static double WidestSeparation(IReadOnlyList<float> headings)
        {
            double best = 0;
            for (int i = 0; i < headings.Count; i++)
            {
                for (int j = i + 1; j < headings.Count; j++)
                {
                    double d = Math.Abs(headings[i] - headings[j]) % 360.0;
                    if (d > 180) d = 360 - d;
                    best = Math.Max(best, d);
                }
            }

            return best;
        }

        /// <summary>The pad as a face of the building it stands on, for hubs (<see cref="HeliHubFace"/>); null for a pad on the ground.</summary>
        public static HeliHubFace? HubFace(AirportPart pad)
        {
            if (pad == null || pad.Kind != AirportPartKind.HeliPad) return null;
            HeliHost host = HostOf(pad);
            if (host == HeliHost.Ground) return null;
            (float x, float z) = pad.At;
            return new HeliHubFace(pad.Id, host, x, z, HeightOf(pad), HasLift(pad), HasStair(pad));
        }

        // ---------------------------------------------------------------- surfaces

        /// <summary>
        /// The obstacles (x, z, top above the ground, radius), by index, that pierce a pad's
        /// surfaces: anything above the pad's own level on its take-off area and safety area,
        /// a vertiport's vertical box (3 D wide, 4 D long, 30.5 m tall) with nothing in it, and
        /// the approach and take-off surface along each path, rising 12.5 % from the safety
        /// area's edge and widening 15 % a side. The ground under each obstacle is the pad's
        /// (the pad's height is above it).
        /// </summary>
        public static List<int> Obstructions(AirportPart pad, IReadOnlyList<float> pathHeadings, IReadOnlyList<(float x, float z, float top, float radius)> obstacles, HeliportRules rules = null)
        {
            HeliportRules r = rules ?? AerodromeRules.Current.Heliport;
            var hits = new List<int>();
            if (obstacles == null) return hits;
            HeliPadSize size = Size(pad, r);
            double half = size.Site * 0.5, height = HeightOf(pad), slope = r.SlopePct / 100.0, spread = r.DivergencePct / 100.0;
            (float px, float pz) = pad.At;
            // The pad's square is turned with it (its heading), as it is drawn and marked.
            double turn = pad.HeadingDeg * Math.PI / 180.0, sin = Math.Sin(turn), cos = Math.Cos(turn);
            bool vertiport = IsVertiport(pad);
            for (int i = 0; i < obstacles.Count; i++)
            {
                (float x, float z, float top, float radius) = obstacles[i];
                double dx = x - px, dz = z - pz;
                if (Math.Abs(dx * cos - dz * sin) - radius <= half && Math.Abs(dx * sin + dz * cos) - radius <= half && top > height + SiteClearanceM)
                {
                    hits.Add(i);
                    continue;
                }

                bool hit = false;
                foreach (float heading in pathHeadings)
                {
                    double yaw = heading * Math.PI / 180.0, fx = Math.Sin(yaw), fz = Math.Cos(yaw);
                    double along = dx * fx + dz * fz, across = Math.Abs(-dx * fz + dz * fx);
                    if (vertiport && Math.Abs(along) - radius <= r.VerticalBoxLengthD * size.D * 0.5
                        && across - radius <= r.VerticalBoxWidthD * size.D * 0.5 && top > height + SiteClearanceM)
                    {
                        hit = true;
                        break;
                    }

                    double from = along - radius - half;
                    if (along + radius < 0 || from > r.SurfaceLengthM) continue;
                    from = Math.Max(0, from);
                    if (across - radius > half + from * spread) continue;
                    if (top > height + from * slope + SiteClearanceM)
                    {
                        hit = true;
                        break;
                    }
                }

                if (hit) hits.Add(i);
            }

            return hits;
        }

        // ---------------------------------------------------------------- movements (decision AH3)

        /// <summary>Movements an hour at a pad from a shuttle line of <paramref name="type"/>: a take-off and a landing a headway.</summary>
        public static int LineMovementsPerHour(HelicopterServiceType type)
        {
            if (type == null || type.HeadwayMinutes <= 0) return 0;
            return 2 * (int)Math.Ceiling(60.0 / type.HeadwayMinutes);
        }

        /// <summary>The most movements an hour a pad takes: the limit, lowered by the region's cap and the player's.</summary>
        public static int LimitFor(int playerCap, HeliportRules rules = null)
        {
            HeliportRules r = rules ?? AerodromeRules.Current.Heliport;
            int limit = r.MovementsLimit;
            if (r.MovementCap > 0) limit = Math.Min(limit, r.MovementCap);
            if (playerCap > 0) limit = Math.Min(limit, playerCap);
            return limit;
        }

        /// <summary>The preferred movements an hour, never above the limit that applies.</summary>
        public static int PreferredFor(int playerCap, HeliportRules rules = null)
        {
            HeliportRules r = rules ?? AerodromeRules.Current.Heliport;
            return Math.Min(r.MovementsPreferred, LimitFor(playerCap, r));
        }

        /// <summary>Whether a pad is one only a class 1 helicopter may use (an elevated pad, or one in a congested area).</summary>
        public static bool NeedsClass1(float heightM, bool congested) => heightM > 0f || congested;
    }

    /// <summary>
    /// The checks of heliports and vertiports (issue #1423; docs/AVIATION.md "Heliports and
    /// vertiports"): <see cref="Check"/> of a plan's pads, <see cref="LineFindings"/> of a
    /// shuttle line's use of a pad (what <see cref="HeliLineSet.Add"/> asks). Findings are
    /// those of <see cref="AirportReview"/>: preferred values warn, limits refuse.
    /// </summary>
    public static class HeliportReview
    {
        /// <summary>
        /// The findings for the pads, approach paths, stands, chargers and fire cover of
        /// <paramref name="plan"/>, into <paramref name="found"/> (refusals first, by part).
        /// <paramref name="obstacles"/>: buildings and trees round the pad (x, z, top, radius),
        /// or null for none known.
        /// </summary>
        public static List<AirportFinding> Check(AirportPlan plan, List<AirportFinding> found = null, AerodromeRules rules = null,
            IReadOnlyList<(float x, float z, float top, float radius)> obstacles = null)
        {
            found = found ?? new List<AirportFinding>();
            if (plan == null) return found;
            HeliportRules r = (rules ?? AerodromeRules.Current).Heliport;
            var pads = new List<AirportPart>(plan.Of(AirportPartKind.HeliPad));
            int first = found.Count;
            void Warn(string m, int id, params object[] args) => found.Add(new AirportFinding(FindingLevel.Warn, m, id, args));
            void Refuse(string m, int id, params object[] args) => found.Add(new AirportFinding(FindingLevel.Refuse, m, id, args));
            void Level(RuleLevel level, string m, int id, params object[] args)
            {
                if (level == RuleLevel.Refuse) Refuse(m, id, args);
                else if (level == RuleLevel.Warn) Warn(m, id, args);
            }

            foreach (AirportPart pad in pads)
            {
                double d = HeliportDesign.DOf(pad, r);
                if (d < 3 || d > 40) Refuse(Translations.Mark("A pad is designed for a helicopter between the smallest and the largest the rules allow."), pad.Id);
                HeliPadSize size = HeliportDesign.Size(d, r);

                // Approach paths (Annex 14 4.2.7): at least two, the widest pair 135 degrees apart.
                List<AirportPart> paths = HeliportDesign.Paths(plan, pad);
                var headings = new List<float>();
                foreach (AirportPart p in paths) headings.Add(p.HeadingDeg);
                if (paths.Count == 0) Refuse(Translations.Mark("A pad needs an approach path."), pad.Id);
                // TRANSLATORS: Airport check shown to the player. {0} is the number of approach paths a pad should have
                else if (paths.Count < r.MinPaths) Warn(Translations.Mark("A pad should have {0} approach paths."), pad.Id, r.MinPaths);
                else if (HeliportDesign.WidestSeparation(headings) < r.PathSeparationDeg)
                    // TRANSLATORS: Airport check shown to the player. {0} is an angle in degrees
                    Warn(Translations.Mark("A pad's approach paths should be at least {0}° apart."), pad.Id, (int)r.PathSeparationDeg);
                // TRANSLATORS: Airport check shown to the player. {0} is the most approach paths a pad has
                if (paths.Count > HeliportDesign.MaxPaths) Refuse(Translations.Mark("A pad has at most {0} approach paths."), pad.Id, HeliportDesign.MaxPaths);

                // Obstacles on the surfaces.
                if (obstacles != null && paths.Count > 0)
                {
                    List<int> hits = HeliportDesign.Obstructions(pad, headings, obstacles, r);
                    if (hits.Count > 0) Refuse(HeliportDesign.IsVertiport(pad)
                        ? Translations.Mark("Something stands in the vertiport's vertical box or on its approach.")
                        : Translations.Mark("Something stands on the pad's approach or safety area."), pad.Id);
                }

                // Fire cover (decision AH4).
                bool elevated = HeliportDesign.IsElevated(pad);
                int need = HeliportDesign.FireCategoryFor(d, r), have = -1;
                foreach (AirportPart f in plan.Of(AirportPartKind.HeliFireCover)) have = Math.Max(have, f.Value);
                if (have < need)
                {
                    RuleLevel level = elevated ? r.FireElevated : r.FireGround;
                    // TRANSLATORS: Airport check shown to the player. {0} is a helicopter fire category number, 0 to 3, written after the letter H
                    Level(level, have < 0 ? Translations.Mark("A pad needs fire cover of category H{0}.") : Translations.Mark("The pad's fire cover is below category H{0}."), pad.Id, need);
                }

                // An elevated pad on a building needs a way up (a lift or a stair core).
                if (elevated && HeliportDesign.HostOf(pad) != HeliHost.Ground && !HeliportDesign.HasLift(pad) && !HeliportDesign.HasStair(pad))
                    Level(r.ElevatedCore, Translations.Mark("A pad on a roof needs a lift or a stair core."), pad.Id);

                if (HeliportDesign.IsVertiport(pad))
                {
                    int stands = 0;
                    foreach (AirportPart s in plan.Of(AirportPartKind.HeliStand))
                    {
                        if (s.Value != 0 && s.Value != pad.Id) continue;
                        stands++;
                    }

                    if (stands == 0) Warn(Translations.Mark("A vertiport needs stands to turn its aircraft round."), pad.Id);
                }

                // Other pads' ground, and stands on the take-off and safety areas.
                foreach (AirportPart other in pads)
                {
                    if (other.Id <= pad.Id) continue;
                    HeliPadSize o = HeliportDesign.Size(other, r);
                    double dist = Dist(pad.At, other.At);
                    if (dist < (size.Site + o.Site) * 0.5) Refuse(Translations.Mark("Two pads' take-off and safety areas overlap."), other.Id);
                }

                foreach (AirportPart s in plan.Of(AirportPartKind.HeliStand))
                {
                    // Whichever pad it serves: a stand on another pad's area is as much in the way (issue #1444).
                    if (Dist(pad.At, s.At) < size.Site * 0.5) Refuse(Translations.Mark("A stand is on a pad's take-off or safety area."), s.Id);
                }

                // The fire cover and the chargers stand clear of it too (issue #1444); a roof pad's monitors are at its deck's edge.
                foreach (AirportPart p in plan.Parts)
                {
                    if (p.Kind != AirportPartKind.HeliFireCover && p.Kind != AirportPartKind.HeliCharger) continue;
                    // TRANSLATORS: Airport check shown to the player: the fire cover or an aircraft charger was placed where helicopters land.
                    if (Dist(pad.At, p.At) < size.Site * 0.5) Refuse(Translations.Mark("The fire cover and the chargers stay off a pad's take-off and safety areas."), p.Id);
                }
            }

            // Stands clear of each other, and nothing standing on one (issue #1444).
            var parked = new List<AirportPart>(plan.Of(AirportPartKind.HeliStand));
            for (int i = 0; i < parked.Count; i++)
            {
                double half = HeliportDesign.DOf(parked[i], r) * r.StandFactor * 0.5;
                for (int j = i + 1; j < parked.Count; j++)
                {
                    double other = HeliportDesign.DOf(parked[j], r) * r.StandFactor * 0.5;
                    if (Dist(parked[i].At, parked[j].At) < half + other) Refuse(Translations.Mark("Two helicopter stands overlap."), parked[j].Id);
                }

                foreach (AirportPart p in plan.Parts)
                {
                    if (p.Kind != AirportPartKind.HeliFireCover && p.Kind != AirportPartKind.HeliCharger) continue;
                    // TRANSLATORS: Airport check shown to the player: the fire cover or an aircraft charger was placed on the circle where a helicopter parks.
                    if (Dist(parked[i].At, p.At) < half) Refuse(Translations.Mark("The fire cover and the chargers stand beside a stand, not on it."), p.Id);
                }
            }

            // Every stand of a vertiport has a charger.
            foreach (AirportPart s in plan.Of(AirportPartKind.HeliStand))
            {
                bool vertiport = false;
                foreach (AirportPart pad in pads)
                {
                    if ((s.Value == 0 || s.Value == pad.Id) && HeliportDesign.IsVertiport(pad)) vertiport = true;
                }

                if (!vertiport) continue;
                bool charged = false;
                foreach (AirportPart c in plan.Of(AirportPartKind.HeliCharger))
                {
                    if (c.Count == s.Id || (c.Count == 0 && Dist(c.At, s.At) <= ChargerReachM)) charged = true;
                }

                if (!charged) Warn(Translations.Mark("A vertiport stand has no charger."), s.Id);
            }

            found.Sort(first, found.Count - first, Comparer<AirportFinding>.Create((x, y) => x.Level != y.Level ? y.Level.CompareTo(x.Level) : x.PartId.CompareTo(y.PartId)));
            return found;
        }

        /// <summary>A charger without a stand named serves the stands this near, metres.</summary>
        public const float ChargerReachM = 15f;

        static double Dist((float x, float z) a, (float x, float z) b)
        {
            double dx = a.x - b.x, dz = a.z - b.z;
            return Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// The class 1 rule at a pad (decision AH2): a craft that cannot fly performance class 1 at an elevated or
        /// congested pad is refused or warned of as the region says; null when it may fly there. Asked of a new
        /// line; those there are fly on when the town grows round a pad (<see cref="Outgrown"/>).
        /// </summary>
        public static AirportFinding? Class1Finding(in HeliPad pad, HelicopterServiceType type, HeliportRules rules = null)
        {
            HeliportRules r = rules ?? AerodromeRules.Current.Heliport;
            if (type == null || type.Class1 || r.Class1 == RuleLevel.Off || !HeliportDesign.NeedsClass1(pad.HeightM, pad.Congested)) return null;
            return new AirportFinding(r.Class1 == RuleLevel.Refuse ? FindingLevel.Refuse : FindingLevel.Warn,
                Translations.Mark("A single-engine helicopter should not fly to a rooftop pad or over a congested area; a twin-engine one can."), 0);
        }

        /// <summary>
        /// Whether the town has closed in on a pad so that the class 1 rule refuses a new line of
        /// <paramref name="type"/> there. A line that is there flies on and the player is warned (issue #1728).
        /// A rooftop alone says nothing: it was one when the line opened.
        /// </summary>
        public static bool Outgrown(in HeliPad pad, HelicopterServiceType type, HeliportRules rules = null) =>
            pad.Congested && Class1Finding(pad, type, rules) is AirportFinding f && f.Level == FindingLevel.Refuse;

        /// <summary>
        /// What using <paramref name="pad"/> with a shuttle of <paramref name="type"/> costs the pad
        /// (issue #1423): the craft longer than the pad's D (refused), a craft that cannot fly
        /// class 1 at an elevated or congested pad (the region's rule: refused, warned or
        /// nothing), and the busy hour's movements (<paramref name="otherPerHour"/> of the lines
        /// already using it and the new line's): over the preferred value warns, over the limit
        /// refuses (decision AH3).
        /// </summary>
        public static List<AirportFinding> LineFindings(in HeliPad pad, HelicopterServiceType type, int otherPerHour, AerodromeRules rules = null)
        {
            var found = new List<AirportFinding>();
            if (type == null) return found;
            HeliportRules r = (rules ?? AerodromeRules.Current).Heliport;
            double padD = pad.DesignDM > 0f ? pad.DesignDM : r.DefaultDM;
            if (type.DiameterM > 0f && type.DiameterM > padD + 0.05)
                found.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("The pad is too small for this craft."), 0));
            if (Class1Finding(pad, type, r) is AirportFinding single) found.Add(single);

            int perHour = otherPerHour + HeliportDesign.LineMovementsPerHour(type);
            int limit = HeliportDesign.LimitFor(pad.CapPerHour, r), preferred = HeliportDesign.PreferredFor(pad.CapPerHour, r);
            if (perHour > limit)
                found.Add(new AirportFinding(FindingLevel.Refuse, Translations.Mark("The pad cannot take any more take-offs and landings in its busy hour."), 0));
            else if (perHour > preferred)
                // TRANSLATORS: Airport check shown to the player. {0} is the pad's take-offs and landings in its busiest hour; {1} is the preferred most
                found.Add(new AirportFinding(FindingLevel.Warn, Translations.Mark("The pad takes {0} movements an hour; more than {1} crowds it."), 0, perHour, preferred));
            return found;
        }
    }
}
