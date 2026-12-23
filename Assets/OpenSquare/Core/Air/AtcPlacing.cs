using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>A navigation aid or control unit the tool places (issue #1448): its kind, its grades and whether it serves one runway end.</summary>
    public sealed class AtcAid
    {
        /// <summary>The end of its tool's id: <c>transport.airport.&lt;id&gt;</c>.</summary>
        public readonly string Id;
        public readonly AirportPartKind Kind;

        /// <summary>Its grades, least first (approach lights 1 to 3, RVR sensors 1 to 3); empty for none.</summary>
        public readonly int[] Grades;

        internal AtcAid(string id, AirportPartKind kind, params int[] grades)
        {
            Id = id;
            Kind = kind;
            Grades = grades;
        }

        /// <summary>Whether it serves the runway end nearest the cursor and stands where that end's rules put it.</summary>
        public bool AtRunwayEnd => AtcParts.ServesEnd(Kind);
    }

    /// <summary>
    /// Placing navigation aids by hand (issue #1448; docs/AVIATION.md "Air traffic
    /// control"): the runway end a click is for, the aid laid out where its rules
    /// put it, and the zones the tool draws round it (an ILS's critical area and
    /// glide path, a VOR's and a radar's protected circles, the approach of a
    /// procedure, what a tower looks at). Plain geometry; the command builds it.
    /// </summary>
    public static class AtcPlacing
    {
        /// <summary>How far from an airport's runway an aid may be placed for it, metres [E: an en-route radar or VOR serves an airport from some 30 km].</summary>
        public const float ReachM = 30_000f;

        const int CircleCorners = 72;

        /// <summary>The aids the tool places, in the order of their pictures (decision AX2: the full kit).</summary>
        public static readonly IReadOnlyList<AtcAid> Aids = new[]
        {
            new AtcAid("ils", AirportPartKind.Ils),
            new AtcAid("lights", AirportPartKind.ApproachLights, AtcParts.SimpleLights, AtcParts.CatILights, AtcParts.CatIILights),
            new AtcAid("papi", AirportPartKind.Papi),
            new AtcAid("rvr", AirportPartKind.RvrSensors, 1, 2, 3),
            new AtcAid("rnav", AirportPartKind.RnavProcedure),
            new AtcAid("gbas", AirportPartKind.Gbas),
            new AtcAid("vor", AirportPartKind.Vor),
            new AtcAid("radar", AirportPartKind.SurveillanceRadar),
            new AtcAid("mlat", AirportPartKind.AdsbMlat),
            new AtcAid("groundradar", AirportPartKind.GroundRadar),
            new AtcAid("metstation", AirportPartKind.MetStation),
            new AtcAid("afis", AirportPartKind.AfisUnit),
            new AtcAid("remotetower", AirportPartKind.RemoteTowerMast),
        };

        public static AtcAid Aid(string id)
        {
            foreach (AtcAid a in Aids)
            {
                if (a.Id == id) return a;
            }

            return null;
        }

        /// <summary>The runway end whose threshold is nearest a point.</summary>
        public static RunwayEnd NearestEnd(AirportLayout layout, float x, float z)
        {
            RunwayEnd best = default;
            double bestD = double.MaxValue;
            foreach (RunwayEnd e in layout.RunwayEnds)
            {
                double d = (e.X - x) * (double)(e.X - x) + (e.Z - z) * (double)(e.Z - z);
                if (d >= bestD) continue;
                best = e;
                bestD = d;
            }

            return best;
        }

        /// <summary>
        /// An aid at a click: one for a runway end laid out for the nearest end
        /// (<see cref="AtcParts.DefaultPoints"/>) with what stands beside the runway on
        /// the click's side; another on the click, facing the second point, or the
        /// nearest runway when there is none.
        /// </summary>
        public static AirportPart Place(AirportLayout layout, AtcAid aid, int grade, IReadOnlyList<(float x, float z)> points)
        {
            (float x, float z) = points[0];
            var p = new AirportPart { Kind = aid.Kind, Value = grade };
            if (!aid.AtRunwayEnd) return AirportPlacing.Place(layout, p, points);
            RunwayEnd end = NearestEnd(layout, x, z);
            AirportRunway rw = layout.RunwayOf(end.PartId).Geometry;
            rw.ToLocal(x, z, out float _, out float right);
            p.Count = end.PartId;
            p.HeadingDeg = rw.HeadingFrom(end.End);
            if (end.End == 1) p.Set(AtcParts.EndB, true);
            foreach ((float along, float across) in AtcParts.DefaultPoints(aid.Kind, rw.LengthM, end.End, right < 0f ? -1 : 1))
            {
                rw.ToWorld(along, across, out float px, out float pz);
                p.Points.Add((px, pz));
            }

            return p;
        }

        /// <summary>The most RVR sensors of a runway end that count (<see cref="RunwayEndAtc.RvrSensors"/>): CAT III asks three.</summary>
        public const int MostRvrSensors = 3;

        /// <summary>
        /// Whether the runway end a part serves has one of its kind already, as good or better: an aid bought twice
        /// would do nothing. RVR sensors add up, so more are refused only once the end has <see cref="MostRvrSensors"/>.
        /// </summary>
        public static bool HasAlready(AirportPlan plan, AirportPart part)
        {
            if (plan == null || !AtcParts.ServesEnd(part.Kind)) return false;
            AirportPart runway = AtcParts.RunwayOf(part, plan);
            int sensors = 0;
            foreach (AirportPart p in plan.Parts)
            {
                if (p.Kind != part.Kind || !AtcParts.Serves(p, runway, AtcParts.EndOf(part), plan)) continue;
                if (p.Kind != AirportPartKind.RvrSensors)
                {
                    if (p.Value >= part.Value) return true;
                    continue;
                }

                sensors += Math.Max(1, p.Value);
                if (sensors >= MostRvrSensors) return true;
            }

            return false;
        }

        /// <summary>Whether an ILS or RNAV procedure serves a runway end declared for less (decision AC10): it would not be used.</summary>
        public static bool Unused(AirportPlan plan, AirportPart part)
        {
            ApproachKind needs = part.Kind == AirportPartKind.Ils ? ApproachKind.Precision : part.Kind == AirportPartKind.RnavProcedure ? ApproachKind.NonPrecision : ApproachKind.Visual;
            AirportPart runway = needs == ApproachKind.Visual ? null : AtcParts.RunwayOf(part, plan);
            return runway != null && runway.Approach(AtcParts.EndOf(part)) < needs;
        }

        // ---------------------------------------------------------------- the zones

        /// <summary>Half the width the zones' lines are drawn with, metres: wide for the zones many kilometres across, so they show from far out.</summary>
        public static float LineHalfWidth(AirportPartKind kind) =>
            kind == AirportPartKind.SurveillanceRadar ? 40f : kind == AirportPartKind.Vor ? 12f : kind == AirportPartKind.RnavProcedure || kind == AirportPartKind.Ils ? 5f : 1f;

        /// <summary>The lines of a part's zones on the map, with its own plot.</summary>
        public static List<PlacingLine> Zones(AirportLayout layout, AirportPart p, AerodromeRules rules = null)
        {
            var lines = new List<PlacingLine>();
            if (p.Points.Count == 0) return lines;
            AtcRules r = (rules ?? AerodromeRules.Current).Atc;
            (float x, float z) = p.At;
            if (!AtcParts.ServesEnd(p.Kind))
            {
                lines.AddRange(AirportPlacing.PlotLines(p));
                switch (p.Kind)
                {
                    case AirportPartKind.Vor:
                        Circle(lines, x, z, r.VorProtectM);
                        break;
                    case AirportPartKind.SurveillanceRadar:
                        Circle(lines, x, z, r.RadarProtectM);
                        Circle(lines, x, z, r.RadarTurbineM);
                        break;
                    case AirportPartKind.Tower:
                    case AirportPartKind.AfisUnit:
                    case AirportPartKind.RemoteTowerMast:
                        // What it has to look at: every runway end.
                        foreach (RunwayEnd e in layout.RunwayEnds) lines.Add(new PlacingLine(x, z, e.X, e.Z));
                        break;
                }

                return lines;
            }

            AirportRunway rw = layout.RunwayOf(p.Count).Geometry;
            int end = AtcParts.EndOf(p);
            // t metres in from the end's threshold (out when negative), right as the runway has it.
            float toward = end == 0 ? 1f : -1f, threshold = -toward * rw.LengthM * 0.5f;
            void Line(double t0, double r0, double t1, double r1)
            {
                rw.ToWorld(threshold + toward * (float)t0, (float)r0, out float x0, out float z0);
                rw.ToWorld(threshold + toward * (float)t1, (float)r1, out float x1, out float z1);
                lines.Add(new PlacingLine(x0, z0, x1, z1));
            }

            void Box(double t0, double t1, double r0, double r1)
            {
                Line(t0, r0, t1, r0);
                Line(t1, r0, t1, r1);
                Line(t1, r1, t0, r1);
                Line(t0, r1, t0, r0);
            }

            void Approach(double length)
            {
                Line(0, 0, -length, 0);
                Line(0, 0, -length, length * 0.05);
                Line(0, 0, -length, -length * 0.05);
                Line(-length, length * 0.05, -length, -length * 0.05);
            }

            switch (p.Kind)
            {
                case AirportPartKind.Ils:
                {
                    // The localiser's critical area runs from it back towards the runway.
                    rw.ToLocal(x, z, out float la, out float _);
                    double at = (la - threshold) * toward;
                    Box(at, at - r.LocaliserCriticalLengthM, -r.LocaliserCriticalHalfM, r.LocaliserCriticalHalfM);
                    if (p.Points.Count > 1)
                    {
                        rw.ToLocal(p.Points[1].x, p.Points[1].z, out float ga, out float gr);
                        double s = gr < 0 ? -1 : 1, g = (ga - threshold) * toward;
                        Box(r.GlidePathInMinM, r.GlidePathInMaxM, s * r.GlidePathSideMinM, s * r.GlidePathSideMaxM);
                        Line(g - 10, gr, g + 10, gr);
                        Line(g, gr - 10, g, gr + 10);
                    }

                    Approach(FlightPlans.FinalApproachM);
                    break;
                }

                case AirportPartKind.RnavProcedure:
                    Approach(FlightPlans.FinalApproachM);
                    break;
                case AirportPartKind.ApproachLights:
                    Box(0, -AtcParts.LightsLengthM(p.Value), -30, 30);
                    for (int d = 60; d <= AtcParts.LightsLengthM(p.Value); d += 60) Line(-d, -10, -d, 10);
                    break;
                default:
                {
                    (float w, float d) = AtcParts.Size(p);
                    rw.ToLocal(x, z, out float a, out float c);
                    double t = (a - threshold) * toward, hw = Math.Max(3, w * 0.5), hd = Math.Max(3, d * 0.5);
                    Box(t - hd, t + hd, c - hw, c + hw);
                    break;
                }
            }

            return lines;
        }

        /// <summary>A circle on the map, as lines.</summary>
        public static void Circle(List<PlacingLine> into, float x, float z, double radius)
        {
            float px = x, pz = z + (float)radius;
            for (int i = 1; i <= CircleCorners; i++)
            {
                double t = i * 2 * Math.PI / CircleCorners;
                float qx = x + (float)(radius * Math.Sin(t)), qz = z + (float)(radius * Math.Cos(t));
                into.Add(new PlacingLine(px, pz, qx, qz));
                px = qx;
                pz = qz;
            }
        }
    }
}
