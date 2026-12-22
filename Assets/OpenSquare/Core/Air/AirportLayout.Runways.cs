using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// One runway of a laid-out airport (issue #1419): its part (null for an old
    /// airport's), where it lies on the map, whether it is the airport's first
    /// (<see cref="Airport.Runway"/>, the frame everything else is laid out in),
    /// whether it is open on the layout's day, and its use.
    /// </summary>
    public readonly struct LaidRunway
    {
        public readonly AirportPart Part;
        public readonly AirportRunway Geometry;
        public readonly bool Primary, Open;

        public LaidRunway(AirportPart part, in AirportRunway geometry, bool primary, bool open)
        {
            Part = part;
            Geometry = geometry;
            Primary = primary;
            Open = open;
        }

        /// <summary>Its part's id (0 for an old airport's runway).</summary>
        public int PartId => Part?.Id ?? 0;

        public RunwayUse Use => Part?.Use ?? RunwayUse.Mixed;

        /// <summary>The best approach of its two ends (an old airport's: by its type, given by the caller).</summary>
        public ApproachKind BestApproach => Part?.BestApproach ?? ApproachKind.Visual;

        /// <summary>The runway as the flights see it: end A to end B at its elevation, its use, and its part id for life.</summary>
        public Runway ToFlightRunway()
        {
            Runway r = Geometry.ToFlightRunway();
            r.Use = Use;
            r.Id = PartId;
            return r;
        }
    }

    /// <summary>The runways of a laid-out airport (issue #1419; docs/AVIATION.md "Several runways").</summary>
    public sealed partial class AirportLayout
    {
        readonly List<LaidRunway> m_Runways = new List<LaidRunway>();
        readonly List<RunwayEnd> m_Ends = new List<RunwayEnd>();

        /// <summary>Every runway in plan order, the first one (<see cref="Runway"/>) first; those still being built are marked not open. An old airport has its one.</summary>
        public IReadOnlyList<LaidRunway> Runways => m_Runways;

        /// <summary>Each runway's two ends, in the order of <see cref="Runways"/>, end A first.</summary>
        public IReadOnlyList<RunwayEnd> RunwayEnds => m_Ends;

        /// <summary>The open runways as the flights see them, in the order of <see cref="Runways"/>.</summary>
        public List<Runway> FlightRunways()
        {
            var list = new List<Runway>();
            foreach (LaidRunway r in m_Runways)
            {
                if (r.Open) list.Add(r.ToFlightRunway());
            }

            return list;
        }

        /// <summary>The runway a part is, or the first one when none is.</summary>
        public LaidRunway RunwayOf(int partId)
        {
            foreach (LaidRunway r in m_Runways)
            {
                if (r.PartId == partId) return r;
            }

            return m_Runways[0];
        }

        /// <summary>The height of a runway piece on its runway's grade (an old airport's, and the first runway's, on <see cref="Runway"/>).</summary>
        public float RunwayHeightAt(in AirportPiece piece)
        {
            AirportRunway rw = RunwayOf(piece.PartId).Geometry;
            rw.ToLocal(piece.X, piece.Z, out float along, out float _);
            return rw.HeightAt(along);
        }

        /// <summary>The runway nearest a map point (its centre line), among the open ones; the first when there is none.</summary>
        public LaidRunway NearestRunway(float x, float z)
        {
            LaidRunway best = m_Runways[0];
            float bestD = float.MaxValue;
            foreach (LaidRunway r in m_Runways)
            {
                if (!r.Open) continue;
                float d = r.Geometry.DistanceToCentreLine(x, z);
                if (d < bestD - 1e-3f)
                {
                    bestD = d;
                    best = r;
                }
            }

            return best;
        }

        /// <summary>An old airport's one runway.</summary>
        void LegacyRunways(ApproachKind approach)
        {
            m_Runways.Add(new LaidRunway(null, Runway, true, true));
            string[,] names = RunwayLayout.Designators(new[] { Runway });
            for (int end = 0; end < 2; end++) AddEnd(0, Runway, end, names[0, end], approach);
        }

        /// <summary>The plan's runways: the first on <see cref="Runway"/>, the others from their parts (their surveyed heights, else the aerodrome's elevation).</summary>
        void PlanRunways(AirportPlan plan, Func<AirportPart, bool> open)
        {
            AirportPart first = plan.First(AirportPartKind.Runway);
            m_Runways.Add(new LaidRunway(first, Runway, true, first == null || open(first)));
            foreach (AirportPart p in plan.Of(AirportPartKind.Runway))
            {
                if (p == first) continue;
                AirportRunway? g = p.RunwayGeometry(Runway.Elevation);
                if (g.HasValue) m_Runways.Add(new LaidRunway(p, g.Value, false, open(p)));
            }

            var geometry = new List<AirportRunway>();
            foreach (LaidRunway r in m_Runways) geometry.Add(r.Geometry);
            string[,] names = RunwayLayout.Designators(geometry);
            for (int i = 0; i < m_Runways.Count; i++)
            {
                for (int end = 0; end < 2; end++)
                {
                    AirportPart part = m_Runways[i].Part;
                    AddEnd(m_Runways[i].PartId, m_Runways[i].Geometry, end, names[i, end], part?.Approach(end) ?? ApproachKind.Visual);
                }
            }
        }

        void AddEnd(int partId, in AirportRunway rw, int end, string name, ApproachKind approach)
        {
            rw.End(end, out float x, out float z, out float _);
            m_Ends.Add(new RunwayEnd(partId, end, x, z, rw.HeadingFrom(end), name, approach));
        }

        /// <summary>The other open runways with their holding distances, for the taxiway network.</summary>
        List<(AirportRunway runway, float holdingM)> OtherRunwaysForNetwork()
        {
            var list = new List<(AirportRunway runway, float holdingM)>();
            for (int i = 1; i < m_Runways.Count; i++)
            {
                LaidRunway r = m_Runways[i];
                if (!r.Open) continue;
                list.Add((r.Geometry, AerodromeCode.HoldingPosition(AerodromeCode.NumberOfLength(r.Geometry.LengthM), r.BestApproach)));
            }

            return list;
        }

        /// <summary>
        /// The taxi line the flights use for the runway of part <paramref name="partId"/>,
        /// other than the first (issue #1419): from near
        /// its end A over the network to the apron (the point of the flights'
        /// taxiway nearest the stands) and on to near its end B, each end cut at
        /// its holding distance; empty when the network has nothing for it (the
        /// flights then keep to <see cref="Spine"/>).
        /// </summary>
        public List<(float x, float z)> RunwayTaxiLine(int partId)
        {
            var line = new List<(float x, float z)>();
            LaidRunway r = RunwayOf(partId);
            if (r.Primary || m_Spine.Count < 2 || Network.EdgeCount <= 1) return line;
            float hold = AerodromeCode.HoldingPosition(AerodromeCode.NumberOfLength(r.Geometry.LengthM), r.BestApproach);
            // The apron: the spine's point nearest the stands' middle.
            float sx = 0f, sz = 0f;
            foreach (AirportStand s in m_Stands)
            {
                sx += s.StopX;
                sz += s.StopZ;
            }

            (float x, float z) apron = m_Stands.Count > 0 ? (sx / m_Stands.Count, sz / m_Stands.Count) : m_Spine[m_Spine.Count / 2];
            float best = float.MaxValue;
            (float x, float z) hub = m_Spine[0];
            for (int i = 0; i + 1 < m_Spine.Count; i++)
            {
                float d = TaxiNetwork.Distance(apron, m_Spine[i], m_Spine[i + 1], out float t);
                if (d < best)
                {
                    best = d;
                    hub = (m_Spine[i].x + (m_Spine[i + 1].x - m_Spine[i].x) * t, m_Spine[i].z + (m_Spine[i + 1].z - m_Spine[i].z) * t);
                }
            }

            AirportRunway g = r.Geometry;
            List<(float x, float z)> Leg(int end)
            {
                g.End(end, out float ex, out float ez, out float _);
                List<(float x, float z)> leg = Network.Route(hub, (ex, ez));
                // Cut where it comes within the holding distance of this runway.
                for (int i = 1; i < leg.Count; i++)
                {
                    float off = g.DistanceToCentreLine(leg[i].x, leg[i].z), before = g.DistanceToCentreLine(leg[i - 1].x, leg[i - 1].z);
                    if (off >= hold - 0.5f) continue;
                    float t = Math.Abs(before - off) > 1e-4f ? Math.Max(0f, Math.Min(1f, (before - hold) / (before - off))) : 0f;
                    var cut = leg.GetRange(0, i);
                    cut.Add((leg[i - 1].x + (leg[i].x - leg[i - 1].x) * t, leg[i - 1].z + (leg[i].z - leg[i - 1].z) * t));
                    return cut;
                }

                return leg;
            }

            List<(float x, float z)> toA = Leg(0), toB = Leg(1);
            if (toA.Count < 2 || toB.Count < 2) return line;
            for (int i = toA.Count - 1; i >= 0; i--) line.Add(toA[i]);
            for (int i = 1; i < toB.Count; i++) line.Add(toB[i]);
            return line;
        }
    }
}
