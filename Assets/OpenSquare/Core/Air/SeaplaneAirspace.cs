using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// Seaplane bases in the airspace, the air traffic control tiers and the noise contours (issue
    /// #1438; docs/AVIATION.md "Water aerodromes in the airspace"). A base is an aerodrome like
    /// an airport: its longest waterlane is its runway for the control zone and the checks between
    /// aerodromes (<see cref="SiteOf"/>); its windsock, AFIS unit or tower give its tier and the movements
    /// an hour it may take (<see cref="Control"/>); its craft are heard along the lane
    /// (<see cref="NoiseOf"/>); and a line goes round the prohibited and restricted areas (<see cref="Route"/>).
    /// </summary>
    public static class SeaplaneAirspace
    {
        /// <summary>A base's id among the airports' in the airspace checks and the noise: its number over this.</summary>
        public const long SiteIdBase = 1L << 40;

        /// <summary>The base's longest waterlane, or null.</summary>
        public static AirportPart LongestLane(SeaplaneBase b)
        {
            AirportPart best = null;
            foreach (AirportPart p in b.Waterlanes)
            {
                if (p.Points.Count >= 2 && (best == null || p.Length > best.Length)) best = p;
            }

            return best;
        }

        /// <summary>A waterlane as a runway (its two ends, at height 0).</summary>
        public static AirportRunway RunwayOf(AirportPart lane, SeaplaneRules rules = null)
        {
            (float ax, float az) = lane.Points[0];
            (float bx, float bz) = lane.Points[lane.Points.Count - 1];
            double dx = bx - ax, dz = bz - az;
            float heading = AirportRunway.NormaliseDegrees((float)(Math.Atan2(dx, dz) * 180 / Math.PI));
            float width = lane.WidthM > 0f ? lane.WidthM : (rules ?? SeaplaneRules.Current).WidthPreferredM;
            return new AirportRunway((ax + bx) * 0.5f, (az + bz) * 0.5f, heading, (float)Math.Sqrt(dx * dx + dz * dz), width, 0f, 0f);
        }

        /// <summary>The base as the airspace checks and the overlay see it; false for one without a waterlane.</summary>
        public static bool SiteOf(SeaplaneBase b, out AtcAirspace.Site site)
        {
            AirportPart lane = LongestLane(b);
            site = lane == null ? default : new AtcAirspace.Site(SiteIdBase + b.Id, RunwayOf(lane));
            return lane != null;
        }

        /// <summary>The base's air traffic control on a day: its tier from the windsock, AFIS unit or tower open then (as an airport's, <see cref="AtcStatus.Of"/>).</summary>
        public static AtcStatus Control(SeaplaneBase b, long day) => AtcStatus.Of(b.Plan, day);

        /// <summary>Whether the sky lets seaplanes fly by sight there now: the tier's visibility and ceiling.</summary>
        public static bool Flyable(AtcStatus control, in AtcWeather weather) => control.Weather(0, 0, weather, false) == RunwayWeather.Open;

        // ---------------------------------------------------------------- the way between two bases

        /// <summary>Metres a way keeps from a restricted area it goes round.</summary>
        public const float ClearM = 300f;

        /// <summary>
        /// The way a line flies between two bases: straight, or round the prohibited and restricted
        /// areas in between (danger areas only announce a hazard); not <see cref="HeliRoute.Ok"/>,
        /// with why, when a base lies inside one or no way round is found.
        /// </summary>
        public static HeliRoute Route(in HeliPad from, in HeliPad to, IEnumerable<RestrictedArea> areas)
        {
            HeliRoute route = HeliRoute.Straight(from, to);
            var closed = new List<RestrictedArea>();
            if (areas != null)
            {
                foreach (RestrictedArea a in areas)
                {
                    if (a.Kind == RestrictedAreaKind.Danger) continue;
                    if (a.Covers(from.X, from.Z) || a.Covers(to.X, to.Z))
                    {
                        // TRANSLATORS: Why a seaplane line cannot be opened: one of its bases lies inside a no-fly area drawn on the map.
                        return Refuse(route, Translations.Mark("A base lies inside a restricted area."));
                    }

                    closed.Add(a);
                }
            }

            if (closed.Count == 0) return route;
            for (int pass = 0; pass < HeliRoute.MaxPoints - 2; pass++)
            {
                int leg = -1;
                RestrictedArea blocks = null;
                for (int i = 1; i < route.Points.Count && blocks == null; i++)
                {
                    foreach (RestrictedArea a in closed)
                    {
                        (float x0, float z0) = route.Points[i - 1];
                        (float x1, float z1) = route.Points[i];
                        if (SeaplaneReview.DistanceToSegment(a.X, a.Z, x0, z0, x1, z1) >= a.RadiusM) continue;
                        leg = i;
                        blocks = a;
                        break;
                    }
                }

                if (blocks == null)
                {
                    double metres = 0;
                    for (int i = 1; i < route.Points.Count; i++)
                    {
                        double dx = route.Points[i].x - route.Points[i - 1].x, dz = route.Points[i].z - route.Points[i - 1].z;
                        metres += Math.Sqrt(dx * dx + dz * dz);
                    }

                    route.Km = metres / 1000;
                    return route;
                }

                route.Points.Insert(leg, Beside(route.Points[leg - 1], route.Points[leg], blocks));
            }

            // TRANSLATORS: Why a seaplane line cannot be opened: the no-fly areas drawn on the map leave no way between its bases.
            return Refuse(route, Translations.Mark("The restricted areas leave no way between these bases."));
        }

        static HeliRoute Refuse(HeliRoute route, string why)
        {
            route.Ok = false;
            route.Refusal = why;
            return route;
        }

        /// <summary>A point just outside an area, on the side the leg passes nearer (the right of it when it goes over the middle).</summary>
        static (float x, float z) Beside((float x, float z) a, (float x, float z) b, RestrictedArea area)
        {
            double dx = b.x - a.x, dz = b.z - a.z, len = Math.Max(1e-3, Math.Sqrt(dx * dx + dz * dz));
            double nx = dz / len, nz = -dx / len;   // right of the leg
            double t = Math.Max(0, Math.Min(1, ((area.X - a.x) * dx + (area.Z - a.z) * dz) / (len * len)));
            double qx = a.x + dx * t - area.X, qz = a.z + dz * t - area.Z, q = Math.Sqrt(qx * qx + qz * qz);
            if (q > 1)
            {
                nx = qx / q;
                nz = qz / q;
            }

            double r = area.RadiusM * 1.1 + ClearM;
            return ((float)(area.X + nx * r), (float)(area.Z + nz * r));
        }

        // ---------------------------------------------------------------- noise

        /// <summary>From a level at 150 m (a seaplane service's <c>noise_db</c>) to the aircraft types' level at 7.5 m, dB.</summary>
        static readonly double From150 = 10 * Math.Log10(4 * Math.PI * 150 * 150) - AircraftType.PowerFromLevelAt7m5;

        /// <summary>
        /// A service's movements at a base as a source of the airport noise contours (issue #1438): its
        /// craft on the base's longest waterlane, <paramref name="movementsPerHour"/> take-offs and landings
        /// in each hour of the day. Null without a waterlane or a movement.
        /// </summary>
        public static AirportNoiseSource NoiseOf(SeaplaneBase b, SeaplaneServiceType type, double[] movementsPerHour, double spanM, double lengthM)
        {
            AirportPart lane = LongestLane(b);
            double sum = 0;
            for (int h = 0; movementsPerHour != null && h < movementsPerHour.Length; h++) sum += movementsPerHour[h];
            if (lane == null || type == null || !(sum > 0)) return null;
            AirportRunway rw = RunwayOf(lane);
            var craft = new AircraftType
            {
                FullId = type.VehicleAsset ?? string.Empty, Wingspan = spanM > 0 ? spanM : 15, Length = lengthM > 0 ? lengthM : 12,
                TopSpeed = type.CruiseSpeedMs, Seats = type.Seats, NoiseDb = type.NoiseDb + From150,
            };

            // The contours' tracks are an airport's: a lane shorter than they need is drawn out to them, about its middle.
            float half = (float)Math.Max(rw.LengthM, craft.RunwayNeeded + 1) * 0.5f;
            rw.ToWorld(-half, 0f, out float x0, out float z0);
            rw.ToWorld(half, 0f, out float x1, out float z1);
            var field = new Airfield(SiteIdBase + b.Id);
            field.Runways.Add(new Runway(x0, z0, x1, z1, 0, rw.WidthM));
            return new AirportNoiseSource { Field = field, Types = new[] { craft }, MovementsPerHour = movementsPerHour };
        }
    }
}
