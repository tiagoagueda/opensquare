using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The air traffic control and navigation-aid parts (issue #1418, decisions
    /// AC8, AX2; docs/AVIATION.md "Air traffic control"): what each costs, how long
    /// it takes, its posts, its model, its footprint and height, and which runway
    /// end it serves. <see cref="AirportPartCatalog"/> hands these kinds here.
    /// Prices are the research's game prices [E], scaled to the €260 M
    /// international airport. Pure arithmetic in whole cents.
    /// </summary>
    /// <summary>How much control and navigation kit a preset lays out (issue #1418; its <c>navaids</c> key: none, rnav, cat1, cat2, cat3).</summary>
    public enum AtcKitLevel : byte
    {
        None = 0,
        Rnav = 1,
        Cat1 = 2,
        Cat2 = 3,
        Cat3 = 4,
    }

    public static class AtcParts
    {
        /// <summary>Flags of these kinds (<see cref="AirportPart.Flags"/>): the part serves end B of its runway (else end A); a radar's wind-turbine mitigation is bought.</summary>
        public const byte EndB = 128, Mitigated = 1;

        /// <summary>Approach light grades (<see cref="AirportPart.Value"/>).</summary>
        public const int SimpleLights = 1, CatILights = 2, CatIILights = 3;

        /// <summary>Whether a kind is one of this file's.</summary>
        public static bool Is(AirportPartKind kind) => kind >= AirportPartKind.AfisUnit && kind <= AirportPartKind.Vor;

        /// <summary>Whether a kind serves one runway end (it keeps the runway's id and the end).</summary>
        public static bool ServesEnd(AirportPartKind kind) =>
            kind == AirportPartKind.Ils || kind == AirportPartKind.RnavProcedure || kind == AirportPartKind.ApproachLights ||
            kind == AirportPartKind.Papi || kind == AirportPartKind.RvrSensors;

        /// <summary>The runway end a part serves: 0 for A, 1 for B.</summary>
        public static int EndOf(AirportPart p) => p.Has(EndB) ? 1 : 0;

        /// <summary>Whether a part serves runway part <paramref name="runway"/>'s end <paramref name="end"/> (a part naming no runway serves the plan's first).</summary>
        public static bool Serves(AirportPart p, AirportPart runway, int end, AirportPlan plan)
        {
            if (!ServesEnd(p.Kind) || runway == null || EndOf(p) != end) return false;
            if (p.Count > 0) return p.Count == runway.Id;
            return plan?.First(AirportPartKind.Runway) == runway;
        }

        /// <summary>The runway a part serves (its <see cref="AirportPart.Count"/>, else the first), or null.</summary>
        public static AirportPart RunwayOf(AirportPart p, AirportPlan plan)
        {
            if (plan == null) return null;
            if (p.Count > 0)
            {
                AirportPart r = plan.Find(p.Count);
                if (r != null && r.Kind == AirportPartKind.Runway) return r;
            }

            return plan.First(AirportPartKind.Runway);
        }

        /// <summary>A runway part as a frame (its ends; heights <paramref name="elevation"/>), for the runway-end parts of a runway that is not the layout's first.</summary>
        public static AirportRunway FrameOf(AirportPart runway, float elevation)
        {
            if (runway == null || runway.Points.Count < 2) return default;
            (float ax, float az) = runway.Points[0];
            (float bx, float bz) = runway.Points[runway.Points.Count - 1];
            float dx = bx - ax, dz = bz - az;
            float length = (float)Math.Sqrt(dx * dx + dz * dz);
            float heading = AirportRunway.NormaliseDegrees((float)(Math.Atan2(dx, dz) * 180.0 / Math.PI));
            return new AirportRunway((ax + bx) * 0.5f, (az + bz) * 0.5f, heading, length, Math.Max(18f, runway.WidthM), elevation, elevation);
        }

        /// <summary>The model a kind is drawn with (core.europe-airports, #1425), empty for none (an RNAV procedure is not drawn; the GBAS station is #1443's).</summary>
        public static string DefaultAsset(AirportPart p)
        {
            string pack = AirportPartCatalog.Pack;
            switch (p.Kind)
            {
                case AirportPartKind.AfisUnit: return pack + "afis-hut";
                case AirportPartKind.RemoteTowerMast: return pack + "remote-tower-mast";
                case AirportPartKind.Ils: return pack + "ils-localiser";
                case AirportPartKind.ApproachLights: return pack + "approach-lights";
                case AirportPartKind.Papi: return pack + "papi";
                case AirportPartKind.MetStation: return pack + "met-station";
                case AirportPartKind.RvrSensors: return pack + "rvr-sensor";
                case AirportPartKind.SurveillanceRadar: return pack + "surveillance-radar";
                case AirportPartKind.AdsbMlat: return pack + "adsb-mlat-mast";
                case AirportPartKind.GroundRadar: return pack + "ground-radar";
                case AirportPartKind.Vor: return pack + "vor-beacon";
                case AirportPartKind.Gbas: return pack + "gbas-station";
                default: return string.Empty;
            }
        }

        /// <summary>The glide path's model (the second point of an ILS) and the lit windsock on its mast.</summary>
        public static string GlidePathAsset => AirportPartCatalog.Pack + "ils-glide-path";

        public static string LitWindsockAsset => AirportPartCatalog.Pack + "windsock-mast";

        /// <summary>The models' footprints, metres (across their front, deep): #1425's sizes; a GBAS station a 20 m plot [E] (#1443).</summary>
        public static (float x, float z) Size(AirportPart p) => p.Kind switch
        {
            AirportPartKind.AfisUnit => (8f, 11f),
            AirportPartKind.RemoteTowerMast => (8.4f, 3.6f),
            AirportPartKind.Ils => (36.3f, 3.3f),
            AirportPartKind.Gbas => (20f, 20f),
            AirportPartKind.ApproachLights => (60f, 19f),
            AirportPartKind.Papi => (28.4f, 1.06f),
            AirportPartKind.MetStation => (8f, 8f),
            AirportPartKind.RvrSensors => (15.7f, 2.7f),
            AirportPartKind.SurveillanceRadar => (10f, 6.05f),
            AirportPartKind.AdsbMlat => (2.7f, 2f),
            AirportPartKind.GroundRadar => (6.2f, 3f),
            AirportPartKind.Vor => (29.74f, 35.47f),
            _ => (0f, 0f),
        };

        /// <summary>A part's height for the height and view checks, metres (the models'; an AFIS unit or mast its own).</summary>
        public static float HeightOf(AirportPart p) => p.Kind switch
        {
            AirportPartKind.AfisUnit => EyeOf(p) + 3f,
            AirportPartKind.RemoteTowerMast => EyeOf(p) + 1f,
            AirportPartKind.Ils => 2.5f,
            AirportPartKind.Gbas => 3f,
            AirportPartKind.ApproachLights => 1.6f,
            AirportPartKind.Papi => 2.1f,
            AirportPartKind.MetStation => 10.5f,
            AirportPartKind.RvrSensors => 3f,
            AirportPartKind.SurveillanceRadar => 24.5f,
            AirportPartKind.AdsbMlat => 14.5f,
            AirportPartKind.GroundRadar => 17.5f,
            AirportPartKind.Vor => 3.8f,
            _ => 0f,
        };

        /// <summary>Where the controller's eye is, metres above the ground: a tower 3 m under its top, an AFIS unit's cab (8 m by default), a remote mast's cameras (22 m by default).</summary>
        public static float EyeOf(AirportPart p) => p.Kind switch
        {
            AirportPartKind.Tower => Math.Max(10, p.Value) - 3f,
            AirportPartKind.AfisUnit => p.Value > 0 ? p.Value : 8f,
            AirportPartKind.RemoteTowerMast => p.Value > 0 ? p.Value : 22f,
            _ => 0f,
        };

        /// <summary>Whether a part may stand on the strip or in the runway end safety area: the low, frangible kit beside the runway (Annex 14 §9.9).</summary>
        public static bool Frangible(AirportPart p) =>
            p.Kind == AirportPartKind.Ils || p.Kind == AirportPartKind.ApproachLights || p.Kind == AirportPartKind.Papi ||
            p.Kind == AirportPartKind.RvrSensors || p.Kind == AirportPartKind.RnavProcedure;

        /// <summary>Whether a part is a building for the taxiway clearance and the soft height layer (the masts and huts, not the kit on the ground).</summary>
        public static bool IsBuilding(AirportPart p) =>
            p.Kind == AirportPartKind.AfisUnit || p.Kind == AirportPartKind.RemoteTowerMast || p.Kind == AirportPartKind.MetStation ||
            p.Kind == AirportPartKind.SurveillanceRadar || p.Kind == AirportPartKind.AdsbMlat || p.Kind == AirportPartKind.GroundRadar ||
            p.Kind == AirportPartKind.Gbas || p.Kind == AirportPartKind.Vor;

        /// <summary>Whether a part stands far out (radar, VOR, GBAS): left out of the airport's own ground, so it does not stretch the fence round the field.</summary>
        public static bool Remote(AirportPart p) =>
            p.Kind == AirportPartKind.SurveillanceRadar || p.Kind == AirportPartKind.Vor || p.Kind == AirportPartKind.Gbas || p.Kind == AirportPartKind.RnavProcedure;

        /// <summary>
        /// What a part costs, cents [E, research-atc §7.1]: an AFIS unit €1 M, a
        /// remote tower mast €3 M and a quarter of a €15 M centre, an ILS €4 M, a
        /// GBAS station €5 M, an RNAV procedure €0.3 M, approach lights €1 / €3 / €6 M
        /// by grade, PAPI €0.2 M, a met station €0.5 M, RVR sensors €0.3 M each, a
        /// surveillance radar €12 M (and its turbine mitigation), ADS-B/MLAT €3 M, a
        /// ground radar €4 M, a VOR/DME €2 M; a lit windsock on its mast €40 000.
        /// </summary>
        public static long PriceCents(AirportPart p, AtcRules rules = null)
        {
            const long euro = 100;
            AtcRules r = rules ?? AerodromeRules.Current.Atc;
            switch (p.Kind)
            {
                case AirportPartKind.AfisUnit: return 1_000_000 * euro;
                case AirportPartKind.RemoteTowerMast: return (3_000_000 + 3_750_000) * euro;
                case AirportPartKind.Ils: return 4_000_000 * euro;
                case AirportPartKind.Gbas: return 5_000_000 * euro;
                case AirportPartKind.RnavProcedure: return 300_000 * euro;
                case AirportPartKind.ApproachLights: return (p.Value >= CatIILights ? 6_000_000 : p.Value >= CatILights ? 3_000_000 : 1_000_000) * euro;
                case AirportPartKind.Papi: return 200_000 * euro;
                case AirportPartKind.MetStation: return 500_000 * euro;
                case AirportPartKind.RvrSensors: return 300_000L * Math.Max(1, Math.Min(3, p.Value)) * euro;
                case AirportPartKind.SurveillanceRadar: return 12_000_000 * euro + (p.Has(Mitigated) ? r.RadarMitigationCents : 0);
                case AirportPartKind.AdsbMlat: return 3_000_000 * euro;
                case AirportPartKind.GroundRadar: return 4_000_000 * euro;
                case AirportPartKind.Vor: return 2_000_000 * euro;
                default: return 0;
            }
        }

        /// <summary>Days a part takes [E]: an AFIS unit 120, a remote mast 180, an ILS 180 (with its flight check), GBAS 120, an RNAV procedure 90 (design and survey), approach lights 90, PAPI 30, a met station 30, RVR sensors 30, a radar 300, ADS-B/MLAT 120, a ground radar 150, a VOR 150.</summary>
        public static int BuildDays(AirportPart p) => p.Kind switch
        {
            AirportPartKind.AfisUnit => 120,
            AirportPartKind.RemoteTowerMast => 180,
            AirportPartKind.Ils => 180,
            AirportPartKind.Gbas => 120,
            AirportPartKind.RnavProcedure => 90,
            AirportPartKind.ApproachLights => 90,
            AirportPartKind.Papi => 30,
            AirportPartKind.MetStation => 30,
            AirportPartKind.RvrSensors => 30,
            AirportPartKind.SurveillanceRadar => 300,
            AirportPartKind.AdsbMlat => 120,
            AirportPartKind.GroundRadar => 150,
            AirportPartKind.Vor => 150,
            _ => 30,
        };

        /// <summary>Whether a part's upkeep is a mechanical system's: every navigation aid and radar is (electronics); the AFIS unit is a building.</summary>
        public static bool Mechanical(AirportPart p) => Is(p.Kind) && p.Kind != AirportPartKind.AfisUnit && p.Kind != AirportPartKind.RnavProcedure;

        /// <summary>A part's posts [E]: an AFIS unit 5 officers, a remote mast 6 controllers at its centre (both ATC), a radar 2 and the other electronics 1 technician (ATC); the lights, procedures and sensors none.</summary>
        public static void AddPosts(AirportPart p, Dictionary<AirportEmployer, int> into)
        {
            int n;
            switch (p.Kind)
            {
                case AirportPartKind.AfisUnit: n = 5; break;
                case AirportPartKind.RemoteTowerMast: n = 6; break;
                case AirportPartKind.SurveillanceRadar: n = 2; break;
                case AirportPartKind.Ils:
                case AirportPartKind.Gbas:
                case AirportPartKind.AdsbMlat:
                case AirportPartKind.GroundRadar:
                case AirportPartKind.Vor:
                    n = 1;
                    break;
                default: return;
            }

            into.TryGetValue(AirportEmployer.Atc, out int had);
            into[AirportEmployer.Atc] = had + n;
        }

        // ---------------------------------------------------------------- where they stand

        /// <summary>
        /// Where a runway-end part goes by default, in its runway's frame (along
        /// from the middle towards end B, right): an ILS's localiser 300 m beyond
        /// the far end on the centre line and its glide path 300 m in from the
        /// threshold, 150 m to the side; approach lights from the threshold outward;
        /// PAPI 300 m in, 30 m to the left (the usual side); RVR sensors 300 m in,
        /// 120 m to the side; an RNAV procedure at the threshold.
        /// <paramref name="side"/> is the side away from the buildings (+1 right).
        /// </summary>
        public static List<(float along, float right)> DefaultPoints(AirportPartKind kind, float runwayLengthM, int end, int side)
        {
            float half = runwayLengthM * 0.5f;
            float toward = end == 0 ? 1f : -1f;   // from the threshold into the runway
            float threshold = end == 0 ? -half : half;
            int s = side < 0 ? -1 : 1;
            var list = new List<(float, float)>();
            switch (kind)
            {
                case AirportPartKind.Ils:
                    list.Add((-threshold + toward * 300f, 0f));
                    list.Add((threshold + toward * 300f, 150f * s));
                    break;
                case AirportPartKind.ApproachLights:
                    list.Add((threshold, 0f));
                    break;
                case AirportPartKind.Papi:
                    list.Add((threshold + toward * 300f, -30f * toward));
                    break;
                case AirportPartKind.RvrSensors:
                    list.Add((threshold + toward * 300f, 120f * s));
                    break;
                default:
                    list.Add((threshold, 0f));
                    break;
            }

            return list;
        }

        // ---------------------------------------------------------------- the presets' kit

        /// <summary>
        /// Adds a preset's or a converted old airport's control and navigation kit
        /// round runway part <paramref name="runway"/> (laid out as <paramref name="rw"/>,
        /// its buildings on <paramref name="side"/>), each part through
        /// <paramref name="add"/> (which prices and schedules it): a lit windsock
        /// by the tower's tiers; for <paramref name="level"/> a weather station and
        /// PAPI at both ends with RNAV procedures (rnav: simple lights at end A), an
        /// ILS and CAT I lights at end A (cat1), ILSs, CAT II/III lights and two RVR
        /// sensors at both ends (cat2), three and a ground radar (cat3);
        /// <paramref name="radar"/> a surveillance radar and ADS-B/MLAT.
        /// <paramref name="groundRadarAt"/> is where a ground radar goes (beside the tower).
        /// </summary>
        public static void AddKit(AtcKitLevel level, bool radar, in AirportRunway rw, AirportPart runway, int side, (float x, float z) groundRadarAt,
            Func<AirportPart, AirportPart> add)
        {
            int s = side < 0 ? -1 : 1;
            int code = AerodromeCode.NumberOfLength(rw.LengthM);
            float strip = AerodromeCode.StripHalfWidth(code, runway.BestApproach);
            float half = rw.LengthM * 0.5f;
            AirportRunway frame = rw;
            AirportPart Place(AirportPartKind kind, int end, int value, float along, float right)
            {
                var p = new AirportPart { Kind = kind, Value = value, Count = runway.Id, HeadingDeg = frame.HeadingFrom(end) };
                if (end == 1) p.Set(EndB, true);
                frame.ToWorld(along, right, out float x, out float z);
                p.Points.Add((x, z));
                return add(p);
            }

            AirportPart AtEnd(AirportPartKind kind, int end, int value)
            {
                List<(float along, float right)> at = DefaultPoints(kind, frame.LengthM, end, -s);
                var p = new AirportPart { Kind = kind, Value = value, Count = runway.Id, HeadingDeg = frame.HeadingFrom(end) };
                if (end == 1) p.Set(EndB, true);
                foreach ((float a, float r) in at)
                {
                    frame.ToWorld(a, r, out float x, out float z);
                    p.Points.Add((x, z));
                }

                return add(p);
            }

            if (level == AtcKitLevel.None && !radar) return;
            if (level != AtcKitLevel.None)
            {
                Place(AirportPartKind.MetStation, 0, 0, -half + 400f, -s * (strip + 40f));
                for (int end = 0; end < 2; end++) AtEnd(AirportPartKind.Papi, end, 0);
            }

            switch (level)
            {
                case AtcKitLevel.Rnav:
                    for (int end = 0; end < 2; end++) AtEnd(AirportPartKind.RnavProcedure, end, 0);
                    AtEnd(AirportPartKind.ApproachLights, 0, SimpleLights);
                    break;
                case AtcKitLevel.Cat1:
                    AtEnd(AirportPartKind.Ils, 0, 0);
                    AtEnd(AirportPartKind.ApproachLights, 0, CatILights);
                    AtEnd(AirportPartKind.RnavProcedure, 1, 0);
                    break;
                case AtcKitLevel.Cat2:
                case AtcKitLevel.Cat3:
                    for (int end = 0; end < 2; end++)
                    {
                        AtEnd(AirportPartKind.Ils, end, 0);
                        AtEnd(AirportPartKind.ApproachLights, end, CatIILights);
                        AtEnd(AirportPartKind.RvrSensors, end, level == AtcKitLevel.Cat3 ? 3 : 2);
                    }

                    if (level == AtcKitLevel.Cat3)
                    {
                        var g = new AirportPart { Kind = AirportPartKind.GroundRadar, HeadingDeg = rw.HeadingDeg };
                        g.Points.Add(groundRadarAt);
                        add(g);
                    }

                    break;
            }

            if (radar)
            {
                Place(AirportPartKind.SurveillanceRadar, 0, 0, half * 0.5f, -s * (strip + 600f));
                Place(AirportPartKind.AdsbMlat, 0, 0, -half * 0.5f, -s * (strip + 200f));
            }
        }

        /// <summary>How far approach lights of a grade run out from the threshold, metres (simple 420, CAT I and II/III 900 [S/P]).</summary>
        public static float LightsLengthM(int grade) => grade >= CatILights ? 900f : 420f;
    }
}
