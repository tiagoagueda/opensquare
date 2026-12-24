using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;

namespace OpenSquare.Core.Air
{
    /// <summary>What stands round an airport, as the tower's view, the navaid zones and the soft height layer see it (issue #1418).</summary>
    public enum AtcObstacleKind : byte
    {
        Building = 0,

        /// <summary>A wind turbine: clutters a radar that sees it (decision AX5).</summary>
        WindTurbine = 1,
    }

    /// <summary>One obstacle: where it stands, how tall above the ground and how wide, metres; its id in the city (a building's, 0 for none) for the message.</summary>
    public readonly struct AtcObstacle
    {
        public readonly float X, Z, HeightM, RadiusM;
        public readonly AtcObstacleKind Kind;
        public readonly long Id;

        public AtcObstacle(float x, float z, float heightM, float radiusM, AtcObstacleKind kind = AtcObstacleKind.Building, long id = 0)
        {
            X = x;
            Z = z;
            HeightM = heightM;
            RadiusM = radiusM;
            Kind = kind;
            Id = id;
        }
    }

    /// <summary>The city's obstacles near a point, for the survey (the simulation gives the buildings and wind turbines; a test a list).</summary>
    public interface IAtcObstacles
    {
        /// <summary>Adds every obstacle within <paramref name="radius"/> metres of (<paramref name="x"/>, <paramref name="z"/>), in a fixed order.</summary>
        void Near(float x, float z, float radius, List<AtcObstacle> into);
    }

    /// <summary>A fixed list of obstacles (tests, the console).</summary>
    public sealed class AtcObstacleList : IAtcObstacles
    {
        public readonly List<AtcObstacle> All = new List<AtcObstacle>();

        public void Near(float x, float z, float radius, List<AtcObstacle> into)
        {
            foreach (AtcObstacle o in All)
            {
                double dx = o.X - x, dz = o.Z - z, r = radius + o.RadiusM;
                if (dx * dx + dz * dz <= r * r) into.Add(o);
            }
        }
    }

    /// <summary>
    /// What the city round an airport does to its air traffic control (issue
    /// #1418; decisions AC5, AX5, AX8), surveyed by <see cref="AtcSiting.Survey"/>:
    /// the stands the tower cannot see (their turns are slower), how far the
    /// buildings rising through the soft layer raise each runway end's minima,
    /// whether wind turbines clutter the radar, and the warnings. Not saved: the
    /// simulation surveys again when the airport or the city round it changes.
    /// </summary>
    public sealed class AtcSurvey
    {
        public readonly HashSet<int> HiddenStands = new HashSet<int>();
        readonly Dictionary<(int runway, int end), double> m_Raise = new Dictionary<(int, int), double>();
        public bool TurbinesNearRadar;
        public readonly List<AirportFinding> Findings = new List<AirportFinding>();

        /// <summary>How much buildings raise runway <paramref name="runwayId"/>'s end <paramref name="end"/>'s decision height, metres.</summary>
        public double RaiseOf(int runwayId, int end) => m_Raise.TryGetValue((runwayId, end), out double v) ? v : 0;

        internal void Raise(int runwayId, int end, double metres)
        {
            if (!(metres > 0)) return;
            m_Raise[(runwayId, end)] = Math.Max(RaiseOf(runwayId, end), metres);
        }

        /// <summary>Whether two surveys change the same things (hidden stands, raises, clutter), so a new one need not be told to the flights.</summary>
        public bool SameEffect(AtcSurvey other)
        {
            if (other == null) return HiddenStands.Count == 0 && m_Raise.Count == 0 && !TurbinesNearRadar;
            if (other.TurbinesNearRadar != TurbinesNearRadar || !other.HiddenStands.SetEquals(HiddenStands) || other.m_Raise.Count != m_Raise.Count) return false;
            foreach (KeyValuePair<(int, int), double> kv in m_Raise)
            {
                if (!other.m_Raise.TryGetValue(kv.Key, out double v) || Math.Abs(v - kv.Value) > 0.5) return false;
            }

            return true;
        }
    }

    /// <summary>
    /// Where the control and navigation parts stand (issue #1418; docs/AVIATION.md
    /// "Air traffic control"): <see cref="Check"/> goes through the parts alone
    /// (called by <see cref="AirportReview.Check"/>), <see cref="Survey"/> through
    /// the city round them. Preferred values warn; only the strip refuses (AC9).
    /// Plain arithmetic in the runway's frame.
    /// </summary>
    public static class AtcSiting
    {
        /// <summary>The soft approach layer (decision AC5): from 60 m before the threshold, rising this steep, half this wide at its start and widening 15 % a side, out to this far [E: under the hard 2 % approach cone, as PANS-OPS surfaces lie].</summary>
        public const double SoftApproachSlope = 0.016, SoftApproachHalfM = 150, SoftApproachDivergence = 0.15, SoftApproachLengthM = 10_000;

        /// <summary>A target counts as seen when the line to it passes this high over what stands between, metres (the ground under a stand or runway end is not an obstacle).</summary>
        const float TargetHeightM = 2f;

        /// <summary>The control unit whose eye sees the field: the tower, else the remote mast, else the AFIS unit (null: none).</summary>
        public static AirportPart ViewPoint(AirportPlan plan, long day = long.MinValue)
        {
            AirportPart best = null;
            int rank = 0;
            foreach (AirportPart p in plan.Parts)
            {
                if (day != long.MinValue && !p.IsOpenOn(day)) continue;
                int r = p.Kind == AirportPartKind.Tower ? 3 : p.Kind == AirportPartKind.RemoteTowerMast ? 2 : p.Kind == AirportPartKind.AfisUnit ? 1 : 0;
                if (r > rank)
                {
                    best = p;
                    rank = r;
                }
            }

            return best;
        }

        /// <summary>
        /// The parts' own checks, added to <paramref name="found"/>: the tier (an
        /// uncontrolled field; no lit windsock for the night), the view of the
        /// runway ends at <see cref="AtcRules.TowerViewDeg"/> (a tall tower warns,
        /// never refused), each runway end's declared approach against its kit, the
        /// glide path's and localiser's places, the airport's own buildings in an
        /// ILS's critical area or a VOR's or radar's protected zone, and the radar's
        /// turbine mitigation (nothing to mitigate is not checked here).
        /// </summary>
        public static void Check(AirportLayout layout, AerodromeRules rules, List<AirportFinding> found)
        {
            if (layout?.Plan == null) return;
            AirportPlan plan = layout.Plan;
            AtcRules r = (rules ?? AerodromeRules.Current).Atc;
            void Warn(string m, int id, params object[] args) => found.Add(new AirportFinding(FindingLevel.Warn, m, id, args));
            AtcStatus status = AtcStatus.Of(plan, long.MinValue, null, r);

            // ---- the tier
            AirportPart eye = ViewPoint(plan);
            if (eye == null)
            {
                // TRANSLATORS: A check of the airport tool: without a control tower the airport handles few flights.
                Warn(Translations.Mark("No control tower: few flights an hour."), 0);
            }
            else
            {
                double far = 0;
                foreach (AirportPart runway in plan.Of(AirportPartKind.Runway))
                {
                    foreach ((float x, float z) q in runway.Points) far = Math.Max(far, Distance(eye.At, q));
                }

                if (AtcParts.EyeOf(eye) < far * Math.Tan(r.TowerViewDeg * Math.PI / 180))
                {
                    // TRANSLATORS: A check of the airport tool: the control tower is too low to see the far end of the runway well.
                    Warn(Translations.Mark("The tower is too low to see the far end of the runway."), eye.Id);
                }
            }

            bool nightTier = status.Tier == AtcTier.Tower || status.Tier == AtcTier.RemoteTower || (status.Tier == AtcTier.Afis && r.AfisNight);
            if (nightTier)
            {
                // TRANSLATORS: A check of the airport tool: flights at night need a lit windsock on a mast.
                if (!status.LitWindsock) Warn(Translations.Mark("No lit windsock: no flights at night."), 0);
            }

            // ---- each runway end's approach against its kit
            foreach (RunwayEndAtc e in status.Ends)
            {
                if (e.Missing.Length > 0) Warn(e.Missing, e.PartId);
            }

            // ---- the runway-end kit's places
            foreach (AirportPart p in plan.Parts)
            {
                if (!AtcParts.ServesEnd(p.Kind)) continue;
                AirportPart runway = AtcParts.RunwayOf(p, plan);
                if (runway == null) continue;
                AirportRunway rw = runway == plan.First(AirportPartKind.Runway) ? layout.Runway : AtcParts.FrameOf(runway, layout.Runway.Elevation);
                int end = AtcParts.EndOf(p);
                float half = rw.LengthM * 0.5f, toward = end == 0 ? 1f : -1f, threshold = end == 0 ? -half : half;
                if (p.Kind == AirportPartKind.Ils)
                {
                    rw.ToLocal(p.At.x, p.At.z, out float la, out float lr);
                    // The localiser beyond the far end, on the centre line.
                    if (Math.Abs(lr) > 15f || (la - -threshold) * toward < 0f)
                    {
                        // TRANSLATORS: A check of the airport tool: an ILS localiser belongs on the runway's centre line beyond its far end.
                        Warn(Translations.Mark("The localiser should stand on the centre line beyond the far end."), p.Id);
                    }

                    if (p.Points.Count >= 2)
                    {
                        rw.ToLocal(p.Points[1].x, p.Points[1].z, out float ga, out float gr);
                        double inward = (ga - threshold) * toward, side = Math.Abs(gr);
                        if (inward < r.GlidePathInMinM || inward > r.GlidePathInMaxM || side < r.GlidePathSideMinM || side > r.GlidePathSideMaxM)
                        {
                            // TRANSLATORS: A check of the airport tool: the ILS glide path aerial is too far from where planes touch down; {0}–{1} and {2}–{3} are distances with their units.
                            Warn(Translations.Mark("The glide path should stand {0}–{1} in from the threshold and {2}–{3} to the side."), p.Id,
                                DisplayUnits.Length(r.GlidePathInMinM), DisplayUnits.Length(r.GlidePathInMaxM), DisplayUnits.Length(r.GlidePathSideMinM), DisplayUnits.Length(r.GlidePathSideMaxM));
                        }
                    }

                    // The localiser's critical area: nothing solid of the airport's own in it.
                    foreach (AirportPart b in plan.Parts)
                    {
                        if (b == p || !SolidForZones(b)) continue;
                        if (InLocaliserArea(rw, p.At, end, b.At, r))
                        {
                            // TRANSLATORS: A check of the airport tool: something solid stands in an ILS localiser's critical area, where it would bend the beam.
                            Warn(Translations.Mark("It stands in the localiser's critical area."), b.Id);
                        }
                    }
                }
            }

            // ---- the protected zones round VORs and radars (decision AX5), for the airport's own buildings
            foreach (AirportPart z in plan.Parts)
            {
                if (z.Kind != AirportPartKind.Vor && z.Kind != AirportPartKind.SurveillanceRadar) continue;
                double radius = z.Kind == AirportPartKind.Vor ? r.VorProtectM : r.RadarProtectM, slope = Math.Tan((z.Kind == AirportPartKind.Vor ? r.VorProtectDeg : r.RadarProtectDeg) * Math.PI / 180);
                foreach (AirportPart b in plan.Parts)
                {
                    if (b == z || !SolidForZones(b)) continue;
                    double d = Distance(z.At, b.At);
                    if (d < radius && HeightOf(b) > d * slope + 1)
                    {
                        // TRANSLATORS: A check of the airport tool: a building rises into the protected zone round a VOR beacon or a radar.
                        Warn(Translations.Mark("It rises into a navigation aid's protected zone."), b.Id);
                    }
                }
            }
        }

        /// <summary>
        /// Surveys the city round an airport of parts open on <paramref name="day"/>
        /// (decisions AC5, AX5, AX8): the stands and runway ends the control unit
        /// cannot see past the buildings (the airport's and the city's), the soft
        /// layers' obstacles raising each end's minima, the obstacles in the
        /// localisers' critical areas and in the VORs' and radars' zones, and wind
        /// turbines near a radar.
        /// </summary>
        public static AtcSurvey Survey(AirportLayout layout, IAtcObstacles obstacles, long day = long.MinValue, AerodromeRules rules = null)
        {
            var s = new AtcSurvey();
            if (layout?.Plan == null) return s;
            AerodromeRules ar = rules ?? AerodromeRules.Current;
            AtcRules r = ar.Atc;
            AirportPlan plan = layout.Plan;
            bool Open(AirportPart p) => day == long.MinValue || p.IsOpenOn(day);
            void Warn(string m, int id, params object[] args) => s.Findings.Add(new AirportFinding(FindingLevel.Warn, m, id, args));
            var near = new List<AtcObstacle>();
            AirportRunway rw = layout.Runway;

            // The airport's own buildings block the view too.
            var own = new List<AtcObstacle>();
            foreach (AirportPart p in plan.Parts)
            {
                if (!Open(p)) continue;
                float h = HeightOf(p);
                if (h <= 0f || p.Kind == AirportPartKind.Stand) continue;
                (float w, float d) = AirportPartCatalog.Size(p);
                own.Add(new AtcObstacle(p.At.x, p.At.z, h, Math.Max(2f, Math.Min(w, d) * 0.5f), AtcObstacleKind.Building, -p.Id));
            }

            // ---- the tower's view (AX8)
            AirportPart eye = ViewPoint(plan, day);
            if (eye != null)
            {
                float eyeH = AtcParts.EyeOf(eye);
                var hidden = new List<int>();
                foreach (AirportPart stand in plan.Stands())
                {
                    if (!Open(stand)) continue;
                    if (Blocked(eye, eyeH, stand.At, own, obstacles, near, out long by)) s.HiddenStands.Add(stand.Id);
                }

                foreach (int id in s.HiddenStands)
                {
                    // TRANSLATORS: A check of the airport tool: a building hides an aircraft stand from the control tower, so its turns are slower (a follow-me car leads the planes).
                    Warn(Translations.Mark("The tower cannot see this stand: its turns are slower."), id);
                }

                foreach (AirportPart runway in plan.Of(AirportPartKind.Runway))
                {
                    foreach ((float x, float z) q in runway.Points)
                    {
                        if (Blocked(eye, eyeH, q, own, obstacles, near, out long _))
                        {
                            // TRANSLATORS: A check of the airport tool: a building hides a runway end from the control tower; a remote tower mast placed elsewhere can see it.
                            Warn(Translations.Mark("The tower cannot see a runway end: a remote tower mast would."), runway.Id);
                        }
                    }
                }
            }

            // ---- the soft layer raises the minima (AC5): the approach layer for the city's buildings, the transitional surface for the airport's own
            if (obstacles != null)
            {
                foreach (AirportPart runway in plan.Of(AirportPartKind.Runway))
                {
                    if (!Open(runway)) continue;
                    AirportRunway frame = runway == plan.First(AirportPartKind.Runway) ? rw : AtcParts.FrameOf(runway, rw.Elevation);
                    for (int end = 0; end < 2; end++)
                    {
                        if (runway.Approach(end) == ApproachKind.Visual) continue;
                        frame.End(end, out float tx, out float tz, out float _);
                        float outward = end == 0 ? -1f : 1f;
                        frame.ToWorld(outward * (frame.LengthM * 0.5f + (float)SoftApproachLengthM * 0.5f), 0f, out float mx, out float mz);
                        near.Clear();
                        obstacles.Near(mx, mz, (float)(SoftApproachLengthM * 0.5 + SoftApproachHalfM + SoftApproachLengthM * SoftApproachDivergence), near);
                        double worst = 0;
                        foreach (AtcObstacle o in near)
                        {
                            frame.ToLocal(o.X, o.Z, out float a, out float lr);
                            double from = (a - (end == 0 ? -frame.LengthM * 0.5f : frame.LengthM * 0.5f)) * outward + 60;
                            if (from < 0 || from > SoftApproachLengthM) continue;
                            if (Math.Abs(lr) - o.RadiusM > SoftApproachHalfM + from * SoftApproachDivergence) continue;
                            double excess = o.HeightM - from * SoftApproachSlope;
                            if (excess > worst) worst = excess;
                        }

                        if (worst > 0)
                        {
                            s.Raise(runway.Id, end, worst + r.ObstacleMarginM);
                            // TRANSLATORS: A check of the airport tool: a building under the approach raises how low planes may come down in bad weather; {0} is a height with its unit.
                            Warn(Translations.Mark("A building under the approach raises the minima by {0}."), runway.Id, DisplayUnits.Height(worst + r.ObstacleMarginM));
                        }
                    }
                }
            }

            // The airport's own buildings through the transitional surface (phase 1's warning) raise both ends' minima.
            {
                AirportPart first = plan.First(AirportPartKind.Runway);
                if (first != null)
                {
                    int code = AerodromeCode.NumberOfLength(rw.LengthM);
                    float strip = AerodromeCode.StripHalfWidth(code, first.BestApproach, ar);
                    float half = rw.LengthM * 0.5f;
                    double worst = 0;
                    foreach (AirportPart b in plan.Parts)
                    {
                        if (!Open(b)) continue;
                        float height = HeightOf(b);
                        if (height <= 0f || b.Kind == AirportPartKind.Windsock || AtcParts.Frangible(b)) continue;   // a glide path has to stand there (#1448)
                        float nearest = float.MaxValue;
                        foreach ((float a, float rr) in AirportReview.Outline(rw, b))
                        {
                            if (a >= -half && a <= half) nearest = Math.Min(nearest, Math.Abs(rr));
                        }

                        if (nearest == float.MaxValue || nearest < strip) continue;
                        worst = Math.Max(worst, height - (nearest - strip) * AirportReview.TransitionalSlope);
                    }

                    if (worst > 0)
                    {
                        for (int end = 0; end < 2; end++) s.Raise(first.Id, end, worst + r.ObstacleMarginM);
                    }
                }
            }

            // ---- the localisers' critical areas and the VORs' and radars' zones, for the city's obstacles (AX5)
            if (obstacles != null)
            {
                foreach (AirportPart p in plan.Parts)
                {
                    if (!Open(p)) continue;
                    if (p.Kind == AirportPartKind.Ils)
                    {
                        AirportPart runway = AtcParts.RunwayOf(p, plan);
                        AirportRunway frame = runway == plan.First(AirportPartKind.Runway) ? rw : AtcParts.FrameOf(runway, rw.Elevation);
                        near.Clear();
                        obstacles.Near(p.At.x, p.At.z, (float)(r.LocaliserCriticalLengthM + r.LocaliserCriticalHalfM), near);
                        foreach (AtcObstacle o in near)
                        {
                            if (o.HeightM > 0f && InLocaliserArea(frame, p.At, AtcParts.EndOf(p), (o.X, o.Z), r))
                            {
                                Warn(Translations.Mark("It stands in the localiser's critical area."), p.Id);
                                break;
                            }
                        }
                    }
                    else if (p.Kind == AirportPartKind.Vor || p.Kind == AirportPartKind.SurveillanceRadar)
                    {
                        bool radar = p.Kind == AirportPartKind.SurveillanceRadar;
                        double radius = radar ? r.RadarProtectM : r.VorProtectM, slope = Math.Tan((radar ? r.RadarProtectDeg : r.VorProtectDeg) * Math.PI / 180);
                        near.Clear();
                        obstacles.Near(p.At.x, p.At.z, (float)Math.Max(radius, radar ? r.RadarTurbineM : 0), near);
                        bool zone = false;
                        foreach (AtcObstacle o in near)
                        {
                            double d = Distance(p.At, (o.X, o.Z));
                            if (radar && o.Kind == AtcObstacleKind.WindTurbine && d <= r.RadarTurbineM) s.TurbinesNearRadar = true;
                            if (d < radius && o.HeightM > d * slope + 1) zone = true;
                        }

                        if (zone)
                        {
                            // TRANSLATORS: A check of the airport tool: buildings of the city rise into the protected zone round a VOR beacon or a radar.
                            Warn(Translations.Mark("Buildings rise into this navigation aid's protected zone."), p.Id);
                        }

                        if (radar && s.TurbinesNearRadar && !p.Has(AtcParts.Mitigated))
                        {
                            // TRANSLATORS: A check of the airport tool: wind turbines near the radar clutter its picture, so arrivals are spaced further apart until the mitigation is bought.
                            Warn(Translations.Mark("Wind turbines clutter the radar: buy the mitigation."), p.Id);
                        }
                    }
                }
            }

            s.Findings.Sort((x, y) => x.PartId.CompareTo(y.PartId));
            return s;
        }

        /// <summary>Whether the line from the control unit's eye to a point on the ground passes under an obstacle (the airport's or the city's).</summary>
        static bool Blocked(AirportPart eye, float eyeH, (float x, float z) target, List<AtcObstacle> own, IAtcObstacles city, List<AtcObstacle> near, out long by)
        {
            by = 0;
            double length = Distance(eye.At, target);
            if (length < 1) return false;
            near.Clear();
            near.AddRange(own);
            city?.Near((eye.At.x + target.x) * 0.5f, (eye.At.z + target.z) * 0.5f, (float)(length * 0.5), near);
            foreach (AtcObstacle o in near)
            {
                if (o.Id == -eye.Id) continue;
                float dist = TaxiNetwork.Distance((o.X, o.Z), eye.At, target, out float t);
                if (dist > o.RadiusM || t <= 0.02f || t >= 0.98f) continue;
                // The line's height there: from the eye down to just over the target.
                double line = eyeH + (TargetHeightM - eyeH) * t;
                if (o.HeightM > line)
                {
                    by = o.Id;
                    return true;
                }
            }

            return false;
        }

        /// <summary>Whether a point lies in a localiser's critical area: within <see cref="AtcRules.LocaliserCriticalHalfM"/> of the centre line, from the localiser towards the runway for <see cref="AtcRules.LocaliserCriticalLengthM"/>.</summary>
        static bool InLocaliserArea(in AirportRunway rw, (float x, float z) localiser, int end, (float x, float z) p, AtcRules r)
        {
            rw.ToLocal(localiser.x, localiser.z, out float la, out float _);
            rw.ToLocal(p.x, p.z, out float pa, out float pr);
            // The localiser of end A stands beyond end B: its area runs back towards A (−along).
            double back = (la - pa) * (end == 0 ? 1 : -1);
            return back >= -10 && back <= r.LocaliserCriticalLengthM && Math.Abs(pr) <= r.LocaliserCriticalHalfM;
        }

        /// <summary>Whether a part counts in the navaid zones and critical areas: anything standing up, not the kit on the ground or the pavement.</summary>
        static bool SolidForZones(AirportPart p) => HeightOf(p) > 3f && !AtcParts.Frangible(p);

        static float HeightOf(AirportPart p) => AirportReview.HeightOf(p);

        static double Distance((float x, float z) a, (float x, float z) b)
        {
            double dx = a.x - b.x, dz = a.z - b.z;
            return Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
