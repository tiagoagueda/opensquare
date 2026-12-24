using System;
using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Utilities;
using OpenSquare.Core.Zoning;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Air traffic control round the city's airports (issue #1418, docs/AVIATION.md
    /// "Air traffic control"): the restricted areas drawn over the map, the
    /// survey of what the city does to each airport of parts (buildings hiding
    /// stands from the tower, buildings under the approaches raising the minima,
    /// wind turbines cluttering the radar), the share of the contract tower's
    /// posts filled, and the flights' gate (<see cref="AtcGate"/>) with each
    /// airport's control. Surveyed again each game day and whenever the airports
    /// change; an airport whose survey or staffing changes what it can do is
    /// touched so the flights read it again.
    /// </summary>
    public sealed partial class AirportSystem
    {
        /// <summary>Height and reach of a wind turbine for the radar, metres (hub and blade of a 3 MW machine).</summary>
        const float TurbineHeightM = 150f, TurbineRadiusM = 60f;

        /// <summary>Staffing is followed in twentieths, so a worker more or less each day does not rebuild the flights.</summary>
        const double StaffingStep = 0.05;

        /// <summary>The prohibited, restricted and danger areas drawn over the map (decision AX3). Saved by <see cref="RestrictedAreaSaveSection"/>.</summary>
        public RestrictedAreaSet Restricted { get; } = new RestrictedAreaSet();

        /// <summary>The flights' gate: each airport of parts' control, the weather and the night (set by the <see cref="AirTrafficSystem"/>).</summary>
        public AtcGate Gate { get; } = new AtcGate();

        long m_AtcDay = long.MinValue;
        uint m_AtcRevision = uint.MaxValue;
        int m_AtcStaff = -1;

        /// <summary>Surveys the airports again when a day starts or they changed, follows their staffing and sets the gate.</summary>
        void UpdateAtc(EconomyWorld economy, long day)
        {
            int staff = economy?.PublicStaff.Version ?? 0;
            bool changed = Book.Revision != m_AtcRevision, newDay = day != m_AtcDay;
            if (!changed && !newDay && staff == m_AtcStaff) return;
            m_AtcDay = day;
            m_AtcStaff = staff;
            AtcObstacleList city = changed || newDay ? Obstacles(EntityManager) : null;
            var touch = new List<Airport>();
            foreach (Airport a in Book.All)
            {
                if (a.Plan == null)
                {
                    Gate.Set(a.Number, null);
                    continue;
                }

                bool differs = false;
                if (city != null)
                {
                    AtcSurvey survey = AtcSiting.Survey(a.Layout, city, a.Today);
                    differs = a.AtcSurvey == null ? HasEffect(survey) : !survey.SameEffect(a.AtcSurvey);
                    a.AtcSurvey = survey;
                }

                double staffing = Staffing(economy?.PublicStaff, a);
                if (Math.Abs(staffing - a.AtcStaffing) > 1e-9)
                {
                    a.AtcStaffing = staffing;
                    differs = true;
                }

                if (differs) touch.Add(a);
            }

            foreach (Airport a in touch) Book.Touch(a);
            foreach (Airport a in Book.All)
            {
                if (a.Plan != null) Gate.Set(a.Number, a.Atc, FlightRunwayIds(a));
            }

            m_AtcRevision = Book.Revision;
        }

        /// <summary>The part ids of an airport's runways in the order the flights have them (<see cref="Airport.ToAirfield"/>: the first, then the others once open).</summary>
        static int[] FlightRunwayIds(Airport a)
        {
            var ids = new List<int>();
            AirportLayout layout = a.Layout;
            if (layout == null) return null;
            foreach (LaidRunway r in layout.Runways)
            {
                if (r.Primary || r.Open) ids.Add(r.PartId);
            }

            return ids.ToArray();
        }

        static bool HasEffect(AtcSurvey s) => !s.SameEffect(new AtcSurvey());

        /// <summary>
        /// The share of the tower's posts filled: a contract tower's are the city's
        /// posts (<see cref="AirportCharges.PostId"/>, shared with its other staff);
        /// the state's air navigation service staffs its own towers in full.
        /// </summary>
        static double Staffing(PublicStaff staff, Airport a)
        {
            if (staff == null || a.Plan == null || !a.Plan.ContractTower) return 1;
            PublicEmployer e = staff.Find(AirportCharges.PostId(a.Number));
            if (e == null || e.PostsTotal <= 0) return 1;
            double share = Math.Max(0, Math.Min(1, e.Workers / (double)e.PostsTotal));
            return Math.Round(share / StaffingStep) * StaffingStep;
        }

        /// <summary>The city's buildings and wind turbines as the survey sees them, for the tool that places a tower or a navigation aid (issues #1428, #1448).</summary>
        public static IAtcObstacles CityObstacles(EntityManager em) => Obstacles(em);

        /// <summary>The city's buildings and wind turbines, for the survey.</summary>
        static AtcObstacleList Obstacles(EntityManager em)
        {
            var list = new AtcObstacleList();
            using (EntityQuery buildings = em.CreateEntityQuery(ComponentType.ReadOnly<Building>()))
            {
                using NativeArray<Building> all = buildings.ToComponentDataArray<Building>(Allocator.Temp);
                foreach (Building b in all)
                {
                    float radius = Math.Max(2f, Math.Min(b.Footprint.HalfSize.x, b.Footprint.HalfSize.y));
                    list.All.Add(new AtcObstacle(b.Footprint.Centre.x, b.Footprint.Centre.y, b.Height, radius, AtcObstacleKind.Building, (long)b.PlotKey));
                }
            }

            using (EntityQuery utilities = em.CreateEntityQuery(ComponentType.ReadOnly<UtilityFacility>()))
            {
                using NativeArray<UtilityFacility> all = utilities.ToComponentDataArray<UtilityFacility>(Allocator.Temp);
                foreach (UtilityFacility u in all)
                {
                    if (UtilityCatalog.Facility(u.Type.ToString())?.Output != OutputProfile.Wind) continue;
                    list.All.Add(new AtcObstacle(u.Position.x, u.Position.z, TurbineHeightM, TurbineRadiusM, AtcObstacleKind.WindTurbine));
                }
            }

            // In one order whatever order the queries gave, so every machine surveys the same.
            list.All.Sort((p, q) => p.X != q.X ? p.X.CompareTo(q.X) : p.Z != q.Z ? p.Z.CompareTo(q.Z) : p.HeightM.CompareTo(q.HeightM));
            return list;
        }

        /// <summary>Every runway of the airports, and the water aerodromes (#1438), as sites for the airspace checks and the overlay.</summary>
        public List<AtcAirspace.Site> AirspaceSites()
        {
            List<AtcAirspace.Site> sites = AtcAirspace.SitesOf(Book.All);
            SeaplaneSystem.AddAirspaceSites(World, sites);
            return sites;
        }

        /// <summary>Forgets the survey and the gate (a new or loaded game).</summary>
        void ResetAtc()
        {
            Gate.Clear();
            m_AtcDay = long.MinValue;
            m_AtcRevision = uint.MaxValue;
            m_AtcStaff = -1;
        }
    }

    /// <summary>
    /// The airspace checks of an airport being placed or changed (issue #1418,
    /// <see cref="AtcAirspace.Check"/>): against the other airports and the
    /// restricted areas. Warnings for the tool; a refusal when its final
    /// approach crosses another airport's too low.
    /// </summary>
    public static class AirportAirspace
    {
        /// <summary>The findings for an airport laid out as <paramref name="layout"/> (<paramref name="self"/>: the airport it replaces, or null).</summary>
        public static List<AirportFinding> Check(EntityManager em, AirportLayout layout, Airport self)
        {
            var found = new List<AirportFinding>();
            AirportSystem system = AirportSystem.Of(em.World);
            if (layout == null || system == null) return found;
            var others = new List<AtcAirspace.Site>();
            foreach (Airport a in system.Book.All)
            {
                if (a != self) others.Add(new AtcAirspace.Site(a.Number, a.Runway));
            }

            SeaplaneSystem.AddAirspaceSites(em.World, others, self); // water aerodromes (#1438)

            AtcAirspace.Check(new AtcAirspace.Site(self?.Number ?? 0, layout.Runway), others, system.Restricted, found);
            return found;
        }

        /// <summary>Why the airspace refuses it (English, translated when shown), or null.</summary>
        public static string Refusal(EntityManager em, AirportLayout layout, Airport self)
        {
            foreach (AirportFinding f in Check(em, layout, self))
            {
                if (f.Level == FindingLevel.Refuse) return f.Message;
            }

            return null;
        }
    }

    /// <summary>
    /// The restricted areas drawn over the map in saved games (issue #1418,
    /// <see cref="RestrictedAreaSet.Write"/>): the next number, then each area's
    /// number, kind, middle, radius, floor, ceiling and name. A save without it
    /// had none.
    /// </summary>
    [SaveSection]
    public sealed class RestrictedAreaSaveSection : SaveSection
    {
        public override string Id => "air.restricted";
        public override int Version => RestrictedAreaSet.SaveVersion;

        /// <summary>After the airports (164).</summary>
        public override int Order => 165;

        public override void Write(SaveWriter w)
        {
            (AirportSystem.Of(w.EntityManager.World)?.Restricted ?? new RestrictedAreaSet()).Write(w.Out);
        }

        public override void Read(SaveReader r)
        {
            AirportSystem system = AirportSystem.Of(r.EntityManager.World);
            (system?.Restricted ?? new RestrictedAreaSet()).Read(r.In, r.Version);
        }

        public override void ReadMissing(SaveReader r)
        {
            AirportSystem.Of(r.EntityManager.World)?.Restricted.Clear();
        }
    }
}
