using System;
using System.Collections.Generic;
using OpenSquare.Core.Localization;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// Placing an airport's cargo parts by hand (issue #1421; docs/AVIATION.md
    /// "Air cargo"): cargo buildings on whole bays with their front to the apron,
    /// truck docks along a building's back, a lorry yard beside them, a high-bay store
    /// on its shed's bays; what goes when a building goes; and why a part may not stand
    /// inside the fence or on a slope. Works parts out; the command
    /// (<c>AddAirportPartCommand</c>) builds them with its own checks.
    /// </summary>
    public static class AirportCargoPlacing
    {
        /// <summary>The steepest ground a cargo building may stand on, and truck docks or a lorry yard, percent.</summary>
        public const double BuildingSlopePct = 3, YardSlopePct = 5;

        /// <summary>How far the ground may lie off its own even slope under a cargo part, metres.</summary>
        public const float UnevenM = 1.5f;

        /// <summary>How far a click may be from a cargo building for docks to go to it, and from docks for a yard to turn with them, metres.</summary>
        public const float DocksReachM = 80f, YardTurnReachM = 80f;

        /// <summary>A yard is this many rows deep at most.</summary>
        const int MaxYardRows = 8;

        // ---------------------------------------------------------------- buildings

        /// <summary>
        /// A cargo building drawn by the two ends of its front, then its depth: whole bays
        /// each way (decision AC15), its front away from the depth's point. With one point
        /// its usual size, facing the nearest runway; with two the least depth, away from the
        /// runway. It is moved one step of the airport's grid ahead or back when that puts
        /// more of its front on an apron.
        /// </summary>
        public static AirportPart Draw(AirportLayout layout, AirportPart part, IReadOnlyList<(float x, float z)> points)
        {
            if (points.Count < 2) return Place(layout, part, points);
            AirportPart p = part.Clone();
            const float bay = AirportCargo.BayM;
            (float ax, float az) = points[0];
            (float bx, float bz) = points[1];
            float front = AirportPlacing.SnapHeading(layout, ax, az, (float)(Math.Atan2(bx - ax, bz - az) * 180 / Math.PI));
            double h = front * Math.PI / 180, ux = Math.Sin(h), uz = Math.Cos(h);
            double wide = Math.Max(bay, Math.Round(((bx - ax) * ux + (bz - az) * uz) / bay) * bay);
            double nx = uz, nz = -ux, deep = AirportCargo.MinDepthM, side;   // n: to the right of the front's line
            if (points.Count > 2)
            {
                double off = (points[2].x - ax) * nx + (points[2].z - az) * nz;
                side = off < 0 ? -1 : 1;
                deep = Math.Max(deep, Math.Round(Math.Abs(off) / bay) * bay);
            }
            else
            {
                double r = AirportPlacing.FacingRunway(layout, ax, az) * Math.PI / 180;
                side = Math.Sin(r) * nx + Math.Cos(r) * nz > 0 ? -1 : 1;
            }

            p.SizeX = (float)wide;
            p.SizeZ = (float)deep;
            p.HeadingDeg = AirportRunway.NormaliseDegrees((float)(Math.Atan2(-nx * side, -nz * side) * 180 / Math.PI));
            p.Points.Clear();
            p.Points.Add(((float)(ax + ux * wide * 0.5 + nx * side * deep * 0.5), (float)(az + uz * wide * 0.5 + nz * side * deep * 0.5)));
            AirportPlacing.SnapToBays(layout, p);
            return ToApron(layout, p);
        }

        /// <summary>A cargo building of its kind's own size (a sort hub, a mail centre) at a click, facing the second point or the nearest runway.</summary>
        public static AirportPart Place(AirportLayout layout, AirportPart part, IReadOnlyList<(float x, float z)> points)
        {
            AirportPart p = part.Clone();
            (p.SizeX, p.SizeZ) = AirportCargo.DefaultSize(p);
            return ToApron(layout, AirportPlacing.Place(layout, p, points));
        }

        /// <summary>The grid moves a front by up to half a step: one step ahead or back when more of it is on an apron there.</summary>
        static AirportPart ToApron(AirportLayout layout, AirportPart p)
        {
            if (layout?.Plan == null) return p;
            (float x, float z) at = p.At, best = at;
            int most = AirportCargo.AirsideFaceM(layout.Plan, p);
            foreach (float step in new[] { AirportPlacing.BayM, -AirportPlacing.BayM })
            {
                p.Points[0] = at;
                p.Points[0] = AirportTerminals.World(p, 0f, step);
                int face = AirportCargo.AirsideFaceM(layout.Plan, p);
                if (face <= most) continue;
                most = face;
                best = p.Points[0];
            }

            p.Points[0] = best;
            return p;
        }

        // ---------------------------------------------------------------- docks, yard, high-bay

        /// <summary>The cargo building nearest a point (0 m inside it) within <paramref name="reachM"/>, or null; the first in part order on a tie.</summary>
        public static AirportPart BuildingNear(AirportPlan plan, float x, float z, float reachM)
        {
            AirportPart best = null;
            double bestD = reachM;
            if (plan == null) return null;
            foreach (AirportPart b in plan.Parts)
            {
                if (!AirportCargo.IsBuilding(b.Kind)) continue;
                double d = Distance(b, (x, z));
                if (d > bestD || (best != null && d == bestD)) continue;
                best = b;
                bestD = d;
            }

            return best;
        }

        /// <summary>
        /// A row of docks at the back of the cargo building nearest a point: its doors in whole
        /// steps along the wall, at the free place nearest the point. <paramref name="doors"/> 0:
        /// as many as the building still wants (<see cref="AirportCargo.AdvisedDocks"/>). Null with
        /// no cargo building near, or no room left at its back.
        /// </summary>
        public static AirportPart Docks(AirportPlan plan, float x, float z, int doors, AerodromeRules rules = null)
        {
            AirportPart b = BuildingNear(plan, x, z, DocksReachM);
            return b == null ? null : DocksAt(plan, b, AirportTerminals.Local(b, (x, z)).across, doors, rules);
        }

        /// <summary>The same at one building, its middle nearest <paramref name="across"/> metres along the wall; fewer doors where no longer row is free.</summary>
        public static AirportPart DocksAt(AirportPlan plan, AirportPart building, float across, int doors, AerodromeRules rules = null)
        {
            const float pitch = AirportCargo.DockPitchM;
            int most = Math.Min(AirportCargo.MostDocks(building), AirportCargo.MaxDocks);
            var taken = new bool[most];
            float left = -AirportPartCatalog.Size(building).x * 0.5f;
            foreach (AirportPart d in plan.Of(AirportPartKind.TruckDocks))
            {
                if (AirportCargo.BuildingOfDocks(plan, d) != building) continue;
                float middle = AirportTerminals.Local(building, d.At).across, half = AirportCargo.DocksOf(d) * pitch * 0.5f;
                for (int i = 0; i < most; i++) taken[i] |= left + (i + 1) * pitch > middle - half + 0.05f && left + i * pitch < middle + half - 0.05f;
            }

            if (doors <= 0) doors = Math.Max(1, AirportCargo.AdvisedDocks(building, rules) - AirportCargo.DocksAt(plan, building));
            for (int n = Math.Min(doors, most); n >= 1; n--)
            {
                int at = -1;
                float best = float.MaxValue;
                for (int i = 0; i + n <= most; i++)
                {
                    bool free = true;
                    for (int k = i; k < i + n && free; k++) free = !taken[k];
                    float off = Math.Abs(left + (i + n * 0.5f) * pitch - across);
                    if (!free || off >= best) continue;
                    best = off;
                    at = i;
                }

                if (at < 0) continue;
                var docks = new AirportPart { Kind = AirportPartKind.TruckDocks, Count = n };
                return AirportCargo.PlaceDocks(docks, building, left + (at + n * 0.5f) * pitch) ? docks : null;
            }

            return null;
        }

        /// <summary>The rows a yard of so many bays is laid in, so that it is at most about twice as wide as it is deep.</summary>
        public static int YardRows(int bays)
        {
            for (int rows = 1; rows < MaxYardRows; rows++)
            {
                if (bays * AirportCargo.YardM2PerBay / (rows * AirportCargo.YardDepthM) <= 2.4f * rows * AirportCargo.YardDepthM) return rows;
            }

            return MaxYardRows;
        }

        /// <summary>A lorry yard at a click: facing the second point, else as the truck docks near it face, else the nearest runway.</summary>
        public static AirportPart Yard(AirportLayout layout, int bays, IReadOnlyList<(float x, float z)> points)
        {
            bays = Math.Max(1, Math.Min(AirportCargo.MaxBays, bays));
            float deep = YardRows(bays) * AirportCargo.YardDepthM;
            var p = new AirportPart { Kind = AirportPartKind.LorryYard, Count = bays, SizeX = (float)Math.Ceiling(bays * AirportCargo.YardM2PerBay / deep), SizeZ = deep };
            if (points.Count > 1 || layout.Plan == null) return AirportPlacing.Place(layout, p, points);
            AirportPart docks = null;
            double near = YardTurnReachM;
            foreach (AirportPart d in layout.Plan.Of(AirportPartKind.TruckDocks))
            {
                double off = Distance(d, points[0]);
                if (off >= near) continue;
                near = off;
                docks = d;
            }

            if (docks == null) return AirportPlacing.Place(layout, p, points);
            double h = docks.HeadingDeg * Math.PI / 180;
            return AirportPlacing.Place(layout, p, new[] { points[0], (points[0].x + (float)Math.Sin(h) * 10f, points[0].z + (float)Math.Cos(h) * 10f) });
        }

        /// <summary>
        /// A high-bay store on its shed's bays, from the bay under the first point to the one
        /// under the last; its shed's grade and heading. Null with no shed under the first point.
        /// </summary>
        public static AirportPart HighBay(AirportPlan plan, IReadOnlyList<(float x, float z)> points)
        {
            if (plan == null || points.Count == 0) return null;
            var p = new AirportPart { Kind = AirportPartKind.HighBay };
            p.Points.Add(points[0]);
            AirportPart shed = AirportCargo.ShedOf(plan, p);
            if (shed == null) return null;
            const float bay = AirportCargo.BayM;
            (float w, float d) = AirportPartCatalog.Size(shed);
            int across = Math.Max(1, (int)Math.Round(w / bay)), deep = Math.Max(1, (int)Math.Round(d / bay));
            int Bay(float metres, float size, int bays) => Math.Max(0, Math.Min(bays - 1, (int)Math.Floor((metres + size * 0.5f) / bay)));
            (float ax, float az) = AirportTerminals.Local(shed, points[0]);
            (float bx, float bz) = AirportTerminals.Local(shed, points[points.Count - 1]);
            int a0 = Bay(Math.Min(ax, bx), w, across), a1 = Bay(Math.Max(ax, bx), w, across);
            int f0 = Bay(Math.Min(az, bz), d, deep), f1 = Bay(Math.Max(az, bz), d, deep);
            p.Points[0] = AirportTerminals.World(shed, (a0 + a1 + 1) * 0.5f * bay - w * 0.5f, (f0 + f1 + 1) * 0.5f * bay - d * 0.5f);
            p.SizeX = (a1 - a0 + 1) * bay;
            p.SizeZ = (f1 - f0 + 1) * bay;
            p.HeadingDeg = shed.HeadingDeg;
            p.Value = (int)AirportCargo.GradeOf(shed);
            return p;
        }

        /// <summary>A freighter stand: contact at a shed, or remote; no passenger bridges.</summary>
        public static AirportPart FreighterStand(CodeLetter letter, bool remote, float x, float z, float headingDeg)
        {
            var p = new AirportPart { Kind = AirportPartKind.Stand, Stand = remote ? StandKind.Remote : StandKind.Contact, Letter = letter, HeadingDeg = AirportRunway.NormaliseDegrees(headingDeg) };
            p.Set(AirportPart.Freighter, true);
            p.Points.Add((x, z));
            return p;
        }

        /// <summary>The airport whose truck docks or lorry yard a point lies on, or null: they stand outside the airport's own ground.</summary>
        public static Airport LandsideAt(AirportBook book, float x, float z)
        {
            if (book == null) return null;
            foreach (Airport a in book.All)
            {
                if (a.Plan == null) continue;
                foreach (AirportPart p in a.Plan.Parts)
                {
                    if (AirportCargo.IsLandside(p.Kind) && Distance(p, (x, z)) <= 0) return a;
                }
            }

            return null;
        }

        // ---------------------------------------------------------------- what hangs on a building

        /// <summary>The parts that cannot stand without a cargo building: a shed's rooms and high-bay stores, the docks at its back; in part order, none for another part.</summary>
        public static List<AirportPart> HangingOn(AirportPlan plan, AirportPart building)
        {
            var list = new List<AirportPart>();
            if (plan == null || building == null || !AirportCargo.IsBuilding(building.Kind)) return list;
            foreach (AirportPart p in plan.Parts)
            {
                bool inside = AirportCargo.IsRoom(p.Kind) || p.Kind == AirportPartKind.HighBay;
                if (inside ? AirportCargo.ShedOf(plan, p) == building : p.Kind == AirportPartKind.TruckDocks && AirportCargo.BuildingOfDocks(plan, p) == building) list.Add(p);
            }

            return list;
        }

        /// <summary>The m² of one kind of room in a shed, built or being built.</summary>
        public static int RoomM2(AirportPlan plan, AirportPart shed, AirportPartKind room)
        {
            int m2 = 0;
            foreach (AirportPart p in HangingOn(plan, shed))
            {
                if (p.Kind == room) m2 += Math.Max(0, p.Count);
            }

            return m2;
        }

        /// <summary>What a shed with its high-bay stores costs more at another grade, cents; 0 for the same or a cheaper one.</summary>
        public static long GradeCents(AirportPlan plan, AirportPart shed, CargoGrade grade, AerodromeRules rules = null)
        {
            if (shed == null || shed.Kind != AirportPartKind.CargoShed) return 0;
            long more = Change(shed, grade, rules);
            foreach (AirportPart p in HangingOn(plan, shed))
            {
                if (p.Kind == AirportPartKind.HighBay) more += Change(p, grade, rules);
            }

            return Math.Max(0, more);
        }

        static long Change(AirportPart p, CargoGrade grade, AerodromeRules rules)
        {
            AirportPart then = p.Clone();
            then.Value = (int)grade;
            return AirportCargo.PriceCents(then, rules) - AirportCargo.PriceCents(p, rules);
        }

        // ---------------------------------------------------------------- the first shed, the first freighter stand

        /// <summary>Whether ordering a part leads to what an airport's first cargo shed changes for good (decision T11): none has worked yet.</summary>
        public static bool FirstShed(AirportPlan plan, AirportPart part) => plan != null && part != null && part.Kind == AirportPartKind.CargoShed && !plan.Cargo.ShedOpened;

        /// <summary>The same for the first freighter stand (decision T13).</summary>
        public static bool FirstFreighterStand(AirportPlan plan, AirportPart part) => plan != null && AirportCargo.IsFreighterStand(part) && !plan.Cargo.FreighterStandOpened;

        // ---------------------------------------------------------------- the fence and the ground

        /// <summary>
        /// Why <paramref name="added"/> may not stand where it is because truck docks and
        /// lorry yards lie outside the fence (untranslated), or null: one of them on an
        /// apron, taxiway, apron road or runway strip, or one of those laid over them.
        /// </summary>
        public static string FenceRefusal(AirportLayout layout, AirportPart added)
        {
            if (layout?.Plan == null || added == null) return null;
            if (AirportCargo.IsLandside(added.Kind))
            {
                foreach (AirportPart p in layout.Plan.Parts)
                {
                    // TRANSLATORS: A refusal of the airport tool: truck docks or a lorry yard would stand on an apron, a taxiway or another place inside the airport's fence.
                    if (Airside(p.Kind) && OnAirside(layout, p, added)) return Translations.Mark("Lorries stay outside the fence: not on an apron, a taxiway or a runway's strip.");
                }

                return null;
            }

            if (!Airside(added.Kind)) return null;
            foreach (AirportPart p in layout.Plan.Parts)
            {
                // TRANSLATORS: A refusal of the airport tool: an apron, taxiway or other airside ground would be laid over the cargo sheds' truck docks or lorry yard.
                if (AirportCargo.IsLandside(p.Kind) && OnAirside(layout, added, p)) return Translations.Mark("Truck docks or a lorry yard are in the way.");
            }

            return null;
        }

        static bool Airside(AirportPartKind k) => k == AirportPartKind.Apron || k == AirportPartKind.Taxiway || k == AirportPartKind.ServiceRoad || k == AirportPartKind.Runway;

        /// <summary>Whether a footprint lies on airside ground, looked at every 5 m or closer. An edge that only touches it is beside it.</summary>
        static bool OnAirside(AirportLayout layout, AirportPart airside, AirportPart footprint)
        {
            float half = 0f, length = 0f;
            AirportRunway runway = default;
            switch (airside.Kind)
            {
                case AirportPartKind.Apron:
                    if (airside.Points.Count < 3) return false;
                    break;
                case AirportPartKind.Taxiway: half = AirportPartCatalog.PavedWidthOf(airside) * 0.5f; break;
                case AirportPartKind.ServiceRoad: half = AirportPartCatalog.ServiceRoadWidth(airside) * 0.5f; break;
                default:
                    foreach (LaidRunway r in layout.Runways)
                    {
                        if (r.PartId != airside.Id) continue;
                        runway = r.Geometry;
                        length = runway.LengthM * 0.5f + 60f;
                        half = AerodromeCode.StripHalfWidth(AerodromeCode.NumberOfLength(runway.LengthM), airside.BestApproach);
                    }

                    break;
            }

            foreach ((float x, float z) q in Samples(footprint, 5f, 0.5f))
            {
                switch (airside.Kind)
                {
                    case AirportPartKind.Apron:
                        if (AirportReview.InsidePolygon(airside.Points, q)) return true;
                        break;
                    case AirportPartKind.Runway:
                        if (length <= 0f) return false;
                        runway.ToLocal(q.x, q.z, out float along, out float right);
                        if (Math.Abs(right) < half && Math.Abs(along) < length) return true;
                        break;
                    default:
                        for (int i = 1; i < airside.Points.Count; i++)
                        {
                            if (TaxiNetwork.Distance(q, airside.Points[i - 1], airside.Points[i], out float _) < half) return true;
                        }

                        break;
                }
            }

            return false;
        }

        /// <summary>Points over a part's footprint, its edges among them (drawn in by <paramref name="inset"/>), at most <paramref name="stepM"/> apart.</summary>
        public static IEnumerable<(float x, float z)> Samples(AirportPart p, float stepM, float inset = 0f)
        {
            (float w, float d) = AirportPartCatalog.Size(p);
            w = Math.Max(0f, w - 2f * inset);
            d = Math.Max(0f, d - 2f * inset);
            int across = Math.Max(1, (int)Math.Ceiling(w / stepM)), deep = Math.Max(1, (int)Math.Ceiling(d / stepM));
            for (int j = 0; j <= deep; j++)
            {
                for (int i = 0; i <= across; i++) yield return AirportTerminals.World(p, w * ((float)i / across - 0.5f), d * ((float)j / deep - 0.5f));
            }
        }

        /// <summary>The steepest ground a cargo part may stand on, percent; 0 for one with no ground of its own (a room, a high-bay store) and for other parts.</summary>
        public static double SlopeLimitPct(AirportPartKind kind) => AirportCargo.IsBuilding(kind) ? BuildingSlopePct : AirportCargo.IsLandside(kind) ? YardSlopePct : 0;

        /// <summary>Whether the ground is too steep or too uneven under a cargo part (<see cref="AirportGradients"/> asks it).</summary>
        public static bool TooSteep(AirportPart p, Func<float, float, float> ground)
        {
            double limit = SlopeLimitPct(p.Kind);
            if (limit <= 0 || ground == null) return false;
            (float w, float d) = AirportPartCatalog.Size(p);
            GroundPlane plane = GroundPlane.Fit(p.At.x, p.At.z, p.HeadingDeg, w, d, ground);
            if (plane.SlopePct > limit + 1e-3) return true;
            foreach ((float x, float z) in Samples(p, 20f))
            {
                if (Math.Abs(ground(x, z) - plane.HeightAt(x, z)) > UnevenM) return true;
            }

            return false;
        }

        /// <summary>How far a point is from a part's footprint, metres (0 inside).</summary>
        static double Distance(AirportPart b, (float x, float z) q)
        {
            (float w, float d) = AirportPartCatalog.Size(b);
            (float across, float ahead) = AirportTerminals.Local(b, q);
            double dx = Math.Max(0, Math.Abs(across) - w * 0.5f), dz = Math.Max(0, Math.Abs(ahead) - d * 0.5f);
            return Math.Sqrt(dx * dx + dz * dz);
        }
    }
}
