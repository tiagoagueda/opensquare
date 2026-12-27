using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>What takes a piece of an airport's ground (<see cref="TakenGround"/>).</summary>
    public enum GroundUse : byte
    {
        /// <summary>A runway with its strip.</summary>
        Runway,

        /// <summary>A taxiway or an apron road.</summary>
        Taxiway,

        Apron,
        Stand,

        /// <summary>A building, or a yard, pad or car park with a footprint of its own.</summary>
        Building,
    }

    /// <summary>
    /// A piece of ground an airport really uses (issue #1703, docs/AVIATION.md "What an airport takes"): its runways with
    /// their strips, taxiways, aprons, stands and buildings, landside ones and truck docks included. The rest inside the
    /// airport's outline (<see cref="AirportLayout.Area"/>) is empty. A road may cross that, and what does not stop it
    /// (<see cref="StopsRoads"/>). What lies under the ground (rail hubs, walkway tunnels, fuel pipes), what planes may roll
    /// over (windsocks, lights) and the kerb, which is the edge of a road, take none.
    /// </summary>
    public readonly struct TakenGround
    {
        public readonly GroundUse Use;

        /// <summary>The part it belongs to (an old airport's: of the parts it would become); 0 for a taxiway's fillet.</summary>
        public readonly int PartId;

        /// <summary>How tall it stands over the ground, metres; 0 for ground level.</summary>
        public readonly float HeightM;

        /// <summary>The outline of an area, or (<see cref="HalfM"/> above 0) the middle line of a strip. A building's corners go back left, back right, front right, front left.</summary>
        public readonly IReadOnlyList<(float x, float z)> Points;

        /// <summary>Half the width of a strip along a line; 0 for an area.</summary>
        public readonly float HalfM;

        /// <summary>
        /// Whether no surface road may run over it (issue #1728): a runway with its strip, a taxiway or a building. One may
        /// cross an apron, a stand, an apron road and what is only paved (<see cref="IsPaving"/>).
        /// </summary>
        public readonly bool StopsRoads;

        /// <summary>Its bounds on the map.</summary>
        public readonly float MinX, MinZ, MaxX, MaxZ;

        TakenGround(GroundUse use, int partId, IReadOnlyList<(float x, float z)> points, float halfM, float heightM, bool paving = false)
        {
            Use = use;
            PartId = partId;
            Points = points;
            HalfM = halfM;
            HeightM = heightM;
            StopsRoads = !paving && use != GroundUse.Apron && use != GroundUse.Stand;
            MinX = MinZ = float.MaxValue;
            MaxX = MaxZ = float.MinValue;
            foreach ((float x, float z) in points)
            {
                MinX = Math.Min(MinX, x - halfM);
                MinZ = Math.Min(MinZ, z - halfM);
                MaxX = Math.Max(MaxX, x + halfM);
                MaxZ = Math.Max(MaxZ, z + halfM);
            }
        }

        /// <summary>How far a point is from it, metres; 0 on it.</summary>
        public float DistanceTo(float x, float z)
        {
            if (HalfM <= 0f && AirportReview.InsidePolygon(Points, (x, z))) return 0f;
            float best = float.MaxValue;
            for (int i = HalfM > 0f ? 1 : 0; i < Points.Count; i++)
            {
                (float x, float z) from = Points[i == 0 ? Points.Count - 1 : i - 1];
                best = Math.Min(best, TaxiNetwork.Distance((x, z), from, Points[i], out float _));
            }

            return Math.Max(0f, best - HalfM);
        }

        /// <summary>Whether something <paramref name="reach"/> metres round a point touches it.</summary>
        public bool Reaches(float x, float z, float reach) =>
            x + reach >= MinX && x - reach <= MaxX && z + reach >= MinZ && z - reach <= MaxZ && DistanceTo(x, z) < reach;

        /// <summary>
        /// All an airport takes, laid out as <paramref name="layout"/>, in part order; an old airport's as the parts it
        /// would be converted to (<see cref="AirportPresets.FromLegacy"/>). With <paramref name="partId"/> one part's only.
        /// </summary>
        public static List<TakenGround> Of(AirportLayout layout, int partId = 0)
        {
            var list = new List<TakenGround>();
            if (layout == null) return list;
            if (layout.Plan == null) layout = new AirportLayout(layout.Type, layout.Runway, AirportPresets.FromLegacy(layout));
            foreach (LaidRunway r in layout.Runways)
            {
                if (partId != 0 && r.PartId != partId) continue;
                AirportRunway g = r.Geometry;
                int code = AerodromeCode.NumberOfLength(g.LengthM);
                float along = g.LengthM * 0.5f + AerodromeCode.StripEnd(code, r.BestApproach), across = AerodromeCode.StripHalfWidth(code, r.BestApproach);
                (float x, float z) At(float a, float b)
                {
                    g.ToWorld(a, b, out float x, out float z);
                    return (x, z);
                }

                list.Add(new TakenGround(GroundUse.Runway, r.PartId, new[] { At(-along, -across), At(-along, across), At(along, across), At(along, -across) }, 0f, 0f));
            }

            foreach (AirportPart p in layout.Plan.Parts)
            {
                if (partId == 0 || p.Id == partId) Add(list, p);
            }

            if (partId == 0)
            {
                foreach (List<(float x, float z)> fillet in layout.Network.Fillets) list.Add(new TakenGround(GroundUse.Taxiway, 0, fillet, FilletHalfM, 0f));
            }

            return list;
        }

        /// <summary>The ground under what planes may roll over (a windsock, landing aids, approach lights), which takes none from a road later but is not put in a street or a house either; null for any other part.</summary>
        public static TakenGround? RolledOver(AirportPart p)
        {
            if (p.Points.Count == 0 || p.Kind == AirportPartKind.RnavProcedure || !(p.Kind == AirportPartKind.Windsock || AtcParts.Frangible(p))) return null;
            if (AirportLayout.AtcFarPoint(p) is (float x, float z) far) return new TakenGround(GroundUse.Building, p.Id, new[] { p.At, far }, 5f, 0f);
            (float wide, float deep) = AirportPartCatalog.Size(p);
            return new TakenGround(GroundUse.Building, p.Id, Corners(p.At, p.HeadingDeg, Math.Max(1f, wide), Math.Max(1f, deep)), 0f, 0f);
        }

        /// <summary>Half the paved width of a taxiway's fillet, as drawn (<see cref="AirportLayout"/>).</summary>
        const float FilletHalfM = AirportLayout.TaxiwayHalfM * 0.7f;

        /// <summary>Half the width of a passenger walkway between buildings, metres.</summary>
        const float WalkwayHalfM = 5f;

        static void Add(List<TakenGround> list, AirportPart p)
        {
            switch (p.Kind)
            {
                case AirportPartKind.Runway: return;
                case AirportPartKind.Taxiway:
                    if (p.Points.Count >= 2) list.Add(new TakenGround(GroundUse.Taxiway, p.Id, p.Points.ToArray(), AirportPartCatalog.PavedWidthOf(p) * 0.5f, 0f));
                    return;
                case AirportPartKind.ServiceRoad:
                    if (p.Points.Count >= 2) list.Add(new TakenGround(GroundUse.Taxiway, p.Id, p.Points.ToArray(), AirportPartCatalog.ServiceRoadWidth(p) * 0.5f, 0f, true));
                    return;
                case AirportPartKind.Apron:
                    if (p.Points.Count >= 3) list.Add(new TakenGround(GroundUse.Apron, p.Id, p.Points.ToArray(), 0f, 0f));
                    return;
                case AirportPartKind.Stand:
                {
                    (float w, float d) = AirportPartCatalog.StandSize(p);
                    list.Add(new TakenGround(GroundUse.Stand, p.Id, Corners(p.At, p.HeadingDeg, w, d), 0f, 0f));
                    return;
                }

                case AirportPartKind.Pier:
                case AirportPartKind.Connector:
                {
                    float height = AirportReview.HeightOf(p);
                    if (height <= 0f) return;   // a tunnel under the apron
                    float half = p.Kind == AirportPartKind.Pier ? AirportTerminals.PierWidth(p) * 0.5f : WalkwayHalfM;
                    for (int i = 1; i < p.Points.Count; i++)
                    {
                        // Each straight as a building of its own, so a bridge finds its roof.
                        (float x0, float z0) = p.Points[i - 1];
                        (float x1, float z1) = p.Points[i];
                        float dx = x1 - x0, dz = z1 - z0, length = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (length < 0.1f) continue;
                        list.Add(new TakenGround(GroundUse.Building, p.Id, Corners(((x0 + x1) * 0.5f, (z0 + z1) * 0.5f), (float)(Math.Atan2(dx, dz) * 180 / Math.PI), half * 2f, length), 0f, height));
                    }

                    return;
                }
            }

            // A high-bay store stands in its shed.
            if (!AirportReview.IsBuilding(p) || p.Kind == AirportPartKind.HighBay || p.Points.Count == 0) return;
            (float wide, float deep) = AirportPartCatalog.Size(p);
            if (wide > 0f && deep > 0f) list.Add(new TakenGround(GroundUse.Building, p.Id, Corners(p.At, p.HeadingDeg, wide, deep), 0f, AirportReview.HeightOf(p), IsPaving(p)));
        }

        /// <summary>Whether a part with a footprint of its own is ground paved for vehicles, with nothing standing on it: a lorry yard, a de-icing pad, a car park of one level.</summary>
        static bool IsPaving(AirportPart p) =>
            p.Kind == AirportPartKind.LorryYard || p.Kind == AirportPartKind.DeIcingPad || (p.Kind == AirportPartKind.CarPark && AirportTerminals.Levels(p) <= 1);

        static (float x, float z)[] Corners((float x, float z) at, float headingDeg, float wide, float deep)
        {
            double h = headingDeg * Math.PI / 180;
            float fx = (float)Math.Sin(h) * deep * 0.5f, fz = (float)Math.Cos(h) * deep * 0.5f, rx = (float)Math.Cos(h) * wide * 0.5f, rz = -(float)Math.Sin(h) * wide * 0.5f;
            return new[]
            {
                (at.x - rx - fx, at.z - rz - fz), (at.x + rx - fx, at.z + rz - fz), (at.x + rx + fx, at.z + rz + fz), (at.x - rx + fx, at.z - rz + fz),
            };
        }
    }
}
