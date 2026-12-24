using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// Heliport parts one by one (issue #1444; docs/AVIATION.md "Heliports and
    /// vertiports"), pure: a pad with its approach paths, a path, a stand, a charger or the
    /// fire cover added to a plan (<see cref="Add"/>, a pad of its own starting a new
    /// heliport), or taken out of it (<see cref="Remove"/>) with what hangs on it. What a change
    /// refuses is what the checks refuse after it and did not before (<see cref="Refusal"/>), so
    /// an older heliport that breaks a newer rule can still be changed.
    /// </summary>
    public static class HeliportParts
    {
        /// <summary>A part drawn within this many metres of a heliport joins it; a pad farther from all of them starts a heliport.</summary>
        public const float JoinM = 120f;

        /// <summary>Most parts a heliport has.</summary>
        public const int MaxParts = 400;

        /// <summary>The smallest and largest design helicopter (D) and the highest pad, metres; the strongest charger, kW; the most movements an hour a cap says.</summary>
        public const float MinDM = 3f, MaxDM = 40f, MaxHeightM = 500f;
        public const int MaxChargerKw = 5_000, MaxCapPerHour = 200;

        /// <summary>How far to the side of a pad's approach path a click still means the path, and how far out along it, metres.</summary>
        public const float PathPickM = 12f, PathPickOutM = 80f;

        /// <summary>Why a heliport part's numbers are not its kind's (English, for the log), or null: what a peer may send (as <see cref="AirportPartLimits.Problem"/>).</summary>
        public static string Problem(AirportPart p)
        {
            if (p == null) return "Part is missing";
            if (!HeliportCatalog.IsHeliKind(p.Kind)) return $"{p.Kind} is not a heliport part";
            if (p.Points.Count != 1) return $"A {p.Kind} has one point, not {p.Points.Count}";
            string Range(string what, double v, double min, double max) => v >= min && v <= max ? null : $"{what} {v} of a {p.Kind} is not from {min} to {max}";
            // A number its kind does not have stays 0, so none travels or is saved that nothing reads.
            bool pad = p.Kind == AirportPartKind.HeliPad, sized = pad || p.Kind == AirportPartKind.HeliStand;
            if ((!sized && p.SizeX != 0f) || (!pad && p.SizeZ != 0f) || (!pad && p.Kind != AirportPartKind.HeliCharger && p.Count != 0)) return $"A {p.Kind} has a number that is not its kind's";
            switch (p.Kind)
            {
                case AirportPartKind.HeliPad:
                {
                    int known = HeliportDesign.Flags(true, true, true, HeliHost.Ground) | (15 << HeliportDesign.HostShift);
                    return Range("Design length", p.SizeX, MinDM, MaxDM) ?? Range("Height", p.SizeZ, 0, MaxHeightM) ?? Range("Cap", p.Count, 0, MaxCapPerHour)
                        ?? (p.Value >= 0 && (p.Value & ~known) == 0 ? null : $"Value {p.Value} is not a pad's")
                        ?? Range("Host", (int)HeliportDesign.HostOf(p), 0, (int)HeliHost.Terminal);
                }

                case AirportPartKind.HeliStand: return Range("Design length", p.SizeX, MinDM, MaxDM) ?? Range("Pad", p.Value, 0, int.MaxValue);
                case AirportPartKind.HeliFireCover: return Range("Category", p.Value, 0, 3);
                case AirportPartKind.HeliCharger: return Range("Power", p.Value, 1, MaxChargerKw) ?? Range("Stand", p.Count, 0, int.MaxValue);
                default: return Range("Pad", p.Value, 0, int.MaxValue);
            }
        }

        /// <summary>
        /// Why a part may not join a plan (untranslated), or null: the pad or stand it names is not one of the plan's, or
        /// it is farther than <see cref="JoinM"/> from the parts of a heliport (<paramref name="heliport"/>; an airport's own
        /// ground is asked elsewhere), or there are as many as there may be. What the tool does not send but a peer can.
        /// </summary>
        public static string JoinRefusal(AirportPlan plan, AirportPart part, bool heliport)
        {
            if (plan == null || part == null) return null;
            bool Is(int id, AirportPartKind kind) => id == 0 || plan.Find(id)?.Kind == kind;
            bool known = part.Kind == AirportPartKind.HeliCharger ? Is(part.Count, AirportPartKind.HeliStand)
                : (part.Kind != AirportPartKind.HeliStand && part.Kind != AirportPartKind.HeliApproach) || Is(part.Value, AirportPartKind.HeliPad);
            // TRANSLATORS: Refusal of the heliport tools: the pad or parking stand the new part was meant for is not there.
            if (!known) return Translations.Mark("There is no such part.");
            // TRANSLATORS: Refusal of the heliport tools: the click is too far from the heliport for the part to belong to it.
            if (heliport && Gap(plan, part.At.x, part.At.z) > JoinM) return Translations.Mark("This is too far from the heliport.");
            int n = 0;
            foreach (AirportPart p in plan.Parts) n += HeliportCatalog.IsHeliKind(p.Kind) ? 1 : 0;
            // TRANSLATORS: Refusal of the heliport tools: the heliport already has the most pads, stands, chargers and other parts it can have.
            return n >= MaxParts ? Translations.Mark("There are as many parts as a heliport can have.") : null;
        }

        /// <summary>A roof pad's stands and chargers are within this many metres of its safety area: its deck reaches out to them, over whatever is below.</summary>
        public const float DeckReachM = 40f;

        /// <summary>Why a part of a plan may not stand on the deck of its roof pad (untranslated), or null: the deck does not reach that far.</summary>
        public static string DeckRefusal(AirportPlan plan, AirportPart part)
        {
            if (part == null || (part.Kind != AirportPartKind.HeliStand && part.Kind != AirportPartKind.HeliCharger)) return null;
            AirportPart pad = PadOf(plan, part);
            if (pad == null || !HeliportDesign.IsElevated(pad) || Gap(pad, part.At.x, part.At.z) <= DeckReachM) return null;
            // TRANSLATORS: Refusal of the heliport tools: a parking stand or a charger goes on the same deck as the landing pad on the roof, and the click is too far from it.
            return Translations.Mark("This is too far from the pad on the roof.");
        }

        /// <summary>The headings of a pad's paths: the first as given, the others spread evenly to the one opposite it (as the presets lay them, <see cref="HeliportPresets.Build"/>).</summary>
        public static List<float> PathHeadings(float headingDeg, int paths)
        {
            var list = new List<float>();
            int n = Math.Max(1, Math.Min(HeliportDesign.MaxPaths, paths));
            for (int k = 0; k < n; k++) list.Add(AirportRunway.NormaliseDegrees(headingDeg + (n > 1 ? 180f * k / (n - 1) : 0f)));
            return list;
        }

        /// <summary>
        /// Adds <paramref name="part"/> to a plan with what comes with it: a pad its
        /// <paramref name="paths"/> approach paths, and a pad on a roof the fire cover of its category
        /// when the rules refuse one without and the plan's is lower (decision AH4); a path the pad it
        /// serves (its <see cref="AirportPart.Value"/>, or the nearest when 0). Each is priced
        /// and opens after its own time (<paramref name="today"/> <see cref="long.MinValue"/>: at once).
        /// Returns the parts added, the asked one first; empty when a path has no pad to go to.
        /// </summary>
        public static List<AirportPart> Add(AirportPlan plan, AirportPart part, int paths, long today = long.MinValue, HeliportRules rules = null)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (part == null) throw new ArgumentNullException(nameof(part));
            HeliportRules r = rules ?? AerodromeRules.Current.Heliport;
            var added = new List<AirportPart>();
            void Put(AirportPart p)
            {
                p.CostCents = AirportPartCatalog.PriceCents(p);
                p.OpensDay = today == long.MinValue ? long.MinValue : today + AirportPartCatalog.BuildDays(p);
                added.Add(plan.Add(p));
            }

            AirportPart real = part.Clone();
            real.HeadingDeg = AirportRunway.NormaliseDegrees(real.HeadingDeg);
            if (real.Kind == AirportPartKind.HeliApproach)
            {
                AirportPart pad = real.Value > 0 ? plan.Find(real.Value) : NearestPad(plan, real.At.x, real.At.z);
                if (pad == null || pad.Kind != AirportPartKind.HeliPad) return added;
                real.Value = pad.Id;
                real.Points.Clear();
                real.Points.Add(pad.At);
                Put(real);
                return added;
            }

            Put(real);
            if (real.Kind != AirportPartKind.HeliPad) return added;
            foreach (float heading in PathHeadings(real.HeadingDeg, paths))
            {
                var path = new AirportPart { Kind = AirportPartKind.HeliApproach, Value = real.Id, HeadingDeg = heading };
                path.Points.Add(real.At);
                Put(path);
            }

            if (HeliportDesign.IsElevated(real) && r.FireElevated == RuleLevel.Refuse)
            {
                double d = HeliportDesign.DOf(real, r);
                int need = HeliportDesign.FireCategoryFor(d, r), have = -1;
                foreach (AirportPart f in plan.Of(AirportPartKind.HeliFireCover)) have = Math.Max(have, f.Value);
                if (have < need)
                {
                    // At the deck's edge, to the left of the first approach: the foam monitors there.
                    double yaw = real.HeadingDeg * Math.PI / 180.0, off = HeliportDesign.Size(d, r).Site * 0.5 + 1.0;
                    var fire = new AirportPart { Kind = AirportPartKind.HeliFireCover, Value = need, HeadingDeg = real.HeadingDeg };
                    fire.Points.Add(((float)(real.At.x - Math.Cos(yaw) * off), (float)(real.At.z + Math.Sin(yaw) * off)));
                    Put(fire);
                }
            }

            return added;
        }

        /// <summary>
        /// Takes a part out of a plan with what hangs on it: a pad's approach paths go with it, and
        /// the stands that served it, or the chargers of a stand taken out, serve whichever is
        /// near. Returns how many parts went; 0 when it is not there or not a heliport's.
        /// </summary>
        public static int Remove(AirportPlan plan, int partId)
        {
            AirportPart part = plan?.Find(partId);
            if (part == null || !HeliportCatalog.IsHeliKind(part.Kind)) return 0;
            int gone = 1;
            if (part.Kind == AirportPartKind.HeliPad)
            {
                foreach (AirportPart path in HeliportDesign.Paths(plan, part))
                {
                    plan.Remove(path.Id);
                    gone++;
                }

                foreach (AirportPart s in plan.Of(AirportPartKind.HeliStand))
                {
                    if (s.Value == partId) s.Value = 0;
                }
            }
            else if (part.Kind == AirportPartKind.HeliStand)
            {
                foreach (AirportPart c in plan.Of(AirportPartKind.HeliCharger))
                {
                    if (c.Count == partId) c.Count = 0;
                }
            }

            plan.Remove(partId);
            return gone;
        }

        static HashSet<(string, int)> Found(AirportPlan plan, IReadOnlyList<(float x, float z, float top, float radius)> obstacles, AerodromeRules rules)
        {
            var set = new HashSet<(string, int)>();
            if (plan == null) return set;
            foreach (AirportFinding f in HeliportReview.Check(plan, null, rules, obstacles)) set.Add((f.Message, f.PartId));
            return set;
        }

        /// <summary>
        /// The first refusal (untranslated) of a plan after a change that it did not have before it
        /// (<paramref name="before"/> null: a new heliport), or null. The buildings round it are asked of both.
        /// </summary>
        public static string Refusal(AirportPlan before, AirportPlan after, IReadOnlyList<(float x, float z, float top, float radius)> obstacles = null, AerodromeRules rules = null)
        {
            if (after == null || after.Count(AirportPartKind.HeliPad) == 0) return Translations.Mark("A heliport needs a pad.");
            HashSet<(string, int)> old = Found(before, obstacles, rules);
            foreach (AirportFinding f in HeliportReview.Check(after, null, rules, obstacles))
            {
                if (f.Level == FindingLevel.Refuse && !old.Contains((f.Message, f.PartId))) return f.English;
            }

            return null;
        }

        /// <summary>The warnings a change brings that were not there before it, for the tool to show beside the price.</summary>
        public static List<AirportFinding> Warnings(AirportPlan before, AirportPlan after, IReadOnlyList<(float x, float z, float top, float radius)> obstacles = null, AerodromeRules rules = null)
        {
            HashSet<(string, int)> old = Found(before, obstacles, rules);
            var list = new List<AirportFinding>();
            foreach (AirportFinding f in HeliportReview.Check(after, null, rules, obstacles))
            {
                if (f.Level == FindingLevel.Warn && !old.Contains((f.Message, f.PartId))) list.Add(f);
            }

            return list;
        }

        /// <summary>
        /// Why a heliport part may not stand where it is on an airport's own field (untranslated), or null: a
        /// pad's site or another part on a runway, a taxiway, an apron road, an aircraft stand or a building
        /// of <paramref name="airfield"/>. A pad on a terminal's roof, with what serves it, is over the buildings.
        /// </summary>
        public static string AirfieldRefusal(AirportPlan airfield, AirportPlan after, AirportPart part)
        {
            if (airfield == null || part == null || part.Kind == AirportPartKind.HeliApproach) return null;
            (float w, float d) = HeliportCatalog.Size(part);
            double half = Math.Max(w, d) * 0.5;
            AirportPart pad = PadOf(after ?? airfield, part);
            bool up = pad != null && HeliportDesign.IsElevated(pad);
            foreach (AirportPart p in airfield.Parts)
            {
                if (HeliportCatalog.IsHeliKind(p.Kind) || p.Kind == AirportPartKind.Apron) continue;
                if (p.Kind == AirportPartKind.Runway || p.Kind == AirportPartKind.Taxiway || p.Kind == AirportPartKind.ServiceRoad)
                {
                    double reach = half + (p.Kind == AirportPartKind.ServiceRoad ? AirportPartCatalog.ServiceRoadWidth(p) : AirportPartCatalog.WidthOf(p)) * 0.5;
                    for (int i = 1; i < p.Points.Count; i++)
                    {
                        // TRANSLATORS: Why a helicopter pad or one of its parts cannot be placed on an airport.
                        if (ToSegment(part.At, p.Points[i - 1], p.Points[i]) < reach) return Translations.Mark("It is on a runway, a taxiway or an apron road.");
                    }

                    continue;
                }

                if (!up && OnBuilding(p, part.At, half)) return Translations.Mark("Something else stands here.");
            }

            return null;
        }

        /// <summary>
        /// Why a part of an airport may not be built where one of its heliport parts is (untranslated), or null: the same check
        /// as <see cref="AirfieldRefusal"/>, asked from the other side. <paramref name="plan"/> is the airport's, with or without <paramref name="added"/>.
        /// </summary>
        public static string OverRefusal(AirportPlan plan, AirportPart added)
        {
            if (plan == null || added == null || HeliportCatalog.IsHeliKind(added.Kind)) return null;
            var alone = new AirportPlan();
            alone.Add(added.Clone());
            foreach (AirportPart p in plan.Parts)
            {
                if (HeliportCatalog.IsHeliKind(p.Kind) && AirfieldRefusal(alone, plan, p) != null) return Translations.Mark("Something else stands here.");
            }

            return null;
        }

        /// <summary>
        /// Whether ground a building takes (its middle, half its longer side) is on something an airport has there: a runway, a taxiway,
        /// a road, an apron, a stand or a building. For what stands inside an airport and is not its part: a seaplane base's shore.
        /// </summary>
        public static bool OnField(AirportPlan airfield, (float x, float z) at, double half)
        {
            if (airfield == null) return false;
            foreach (AirportPart p in airfield.Parts)
            {
                switch (p.Kind)
                {
                    case AirportPartKind.Runway:
                    case AirportPartKind.Taxiway:
                        if (OnLine(p, at, half + AirportPartCatalog.WidthOf(p) * 0.5)) return true;
                        break;
                    case AirportPartKind.ServiceRoad:
                        if (OnLine(p, at, half + AirportPartCatalog.ServiceRoadWidth(p) * 0.5)) return true;
                        break;
                    case AirportPartKind.Apron:
                        if (p.Points.Count < 3) break;
                        if (AirportReview.InsidePolygon(p.Points, at) || OnLine(p, at, half) || ToSegment(at, p.Points[p.Points.Count - 1], p.Points[0]) < half) return true;
                        break;
                    default:
                        if (!HeliportCatalog.IsHeliKind(p.Kind) && OnBuilding(p, at, half)) return true;
                        break;
                }
            }

            return false;
        }

        static bool OnLine(AirportPart p, (float x, float z) at, double reach)
        {
            for (int i = 1; i < p.Points.Count; i++)
            {
                if (ToSegment(at, p.Points[i - 1], p.Points[i]) < reach) return true;
            }

            return false;
        }

        /// <summary>Whether ground (its middle, half its side) is on a stand or a building of an airport, a pier or a walkway along its whole length; never on what is under the ground.</summary>
        static bool OnBuilding(AirportPart p, (float x, float z) at, double half)
        {
            if (p.Kind == AirportPartKind.Pier || p.Kind == AirportPartKind.Connector)
            {
                return !(p.Kind == AirportPartKind.Connector && p.Has(AirportPart.Tunnel)) && OnLine(p, at, half + Math.Max(6f, p.WidthM) * 0.5);
            }

            if (p.Points.Count != 1 || p.Kind == AirportPartKind.Windsock || p.Kind == AirportPartKind.RailHub) return false;
            (float sx, float sz) = p.Kind == AirportPartKind.Stand ? AirportPartCatalog.StandSize(p) : AirportPartCatalog.Size(p);
            if (sx <= 0f || sz <= 0f) return false;
            double yaw = p.HeadingDeg * Math.PI / 180.0, dx = at.x - p.At.x, dz = at.z - p.At.z;
            double along = Math.Abs(dx * Math.Sin(yaw) + dz * Math.Cos(yaw)), across = Math.Abs(dx * Math.Cos(yaw) - dz * Math.Sin(yaw));
            return along < sz * 0.5 + half && across < sx * 0.5 + half;
        }

        static double ToSegment((float x, float z) p, (float x, float z) a, (float x, float z) b)
        {
            double abx = b.x - a.x, abz = b.z - a.z, sq = abx * abx + abz * abz;
            double t = sq < 1e-9 ? 0 : Math.Max(0, Math.Min(1, ((p.x - a.x) * abx + (p.z - a.z) * abz) / sq));
            return Dist(p, ((float)(a.x + abx * t), (float)(a.z + abz * t)));
        }

        /// <summary>The pad nearest a point (the first of two as near), or null.</summary>
        public static AirportPart NearestPad(AirportPlan plan, float x, float z)
        {
            AirportPart best = null;
            double least = double.MaxValue;
            if (plan == null) return null;
            foreach (AirportPart p in plan.Of(AirportPartKind.HeliPad))
            {
                double d = Dist(p.At, (x, z));
                if (d < least)
                {
                    least = d;
                    best = p;
                }
            }

            return best;
        }

        /// <summary>How far a point is from the ground a part takes (0: on it), metres.</summary>
        public static double Gap(AirportPart p, float x, float z)
        {
            (float w, float d) = HeliportCatalog.Size(p);
            return Math.Max(0, Dist(p.At, (x, z)) - Math.Max(w, d) * 0.5);
        }

        /// <summary>How far a point is from a plan's heliport parts, metres (<see cref="double.MaxValue"/>: it has none).</summary>
        public static double Gap(AirportPlan plan, float x, float z)
        {
            double best = double.MaxValue;
            if (plan == null) return best;
            foreach (AirportPart p in plan.Parts)
            {
                if (HeliportCatalog.IsHeliKind(p.Kind)) best = Math.Min(best, Gap(p, x, z));
            }

            return best;
        }

        /// <summary>The heliport a part drawn at a point joins: the nearest within <paramref name="reach"/> metres (the older of two as near), or null.</summary>
        public static Heliport Nearest(HeliportBook book, float x, float z, float reach = JoinM)
        {
            Heliport best = null;
            double least = reach;
            if (book == null) return null;
            foreach (Heliport h in book.All)
            {
                double d = Gap(h.Plan, x, z);
                if (d < least || (d <= least && best == null))
                {
                    least = d;
                    best = h;
                }
            }

            return best;
        }

        /// <summary>
        /// The heliport part under a point, for taking it out: the smallest whose ground holds it (with
        /// <paramref name="slack"/> metres round it), else the approach path of a pad that runs under it
        /// just outside the pad; null for none.
        /// </summary>
        public static AirportPart PartAt(AirportPlan plan, float x, float z, float slack = 2f)
        {
            AirportPart best = null;
            double least = double.MaxValue;
            if (plan == null) return null;
            foreach (AirportPart p in plan.Parts)
            {
                if (!HeliportCatalog.IsHeliKind(p.Kind) || p.Kind == AirportPartKind.HeliApproach) continue;
                (float w, float d) = HeliportCatalog.Size(p);
                if (Gap(p, x, z) <= slack && w * d < least)
                {
                    least = w * d;
                    best = p;
                }
            }

            if (best != null) return best;
            least = PathPickM;
            foreach (AirportPart path in plan.Of(AirportPartKind.HeliApproach))
            {
                AirportPart pad = plan.Find(path.Value);
                if (pad == null) continue;
                double yaw = path.HeadingDeg * Math.PI / 180.0, dx = x - pad.At.x, dz = z - pad.At.z;
                double along = dx * Math.Sin(yaw) + dz * Math.Cos(yaw), across = Math.Abs(dx * Math.Cos(yaw) - dz * Math.Sin(yaw));
                double half = HeliportDesign.Size(pad).Site * 0.5;
                if (along < half || along > half + PathPickOutM || across >= least) continue;
                least = across;
                best = path;
            }

            return best;
        }

        /// <summary>
        /// The pad whose level a part stands at: a pad itself; a stand its own pad's, else the nearest;
        /// a charger its stand's; the fire cover the nearest pad's. Null when the plan has no pad.
        /// </summary>
        public static AirportPart PadOf(AirportPlan plan, AirportPart part)
        {
            if (plan == null || part == null) return null;
            switch (part.Kind)
            {
                case AirportPartKind.HeliPad: return part;
                case AirportPartKind.HeliApproach:
                case AirportPartKind.HeliStand:
                {
                    AirportPart own = part.Value > 0 ? plan.Find(part.Value) : null;
                    return own != null && own.Kind == AirportPartKind.HeliPad ? own : NearestPad(plan, part.At.x, part.At.z);
                }

                case AirportPartKind.HeliCharger:
                {
                    AirportPart stand = part.Count > 0 ? plan.Find(part.Count) : null;
                    return stand != null && stand.Kind == AirportPartKind.HeliStand ? PadOf(plan, stand) : NearestPad(plan, part.At.x, part.At.z);
                }

                default: return NearestPad(plan, part.At.x, part.At.z);
            }
        }

        static double Dist((float x, float z) a, (float x, float z) b)
        {
            double dx = a.x - b.x, dz = a.z - b.z;
            return Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
