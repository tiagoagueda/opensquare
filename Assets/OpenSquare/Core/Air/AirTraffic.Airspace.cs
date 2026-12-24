using System;
using System.Collections.Generic;

namespace OpenSquare.Core.Air
{
    /// <summary>
    /// The planes and the airspace between airports (issue #955): approaches
    /// and climbs flown at the height levels of the <see cref="AirspaceBook"/>,
    /// every plane in the air or about to be booking its slots at the timed
    /// crossings each step, a departure waiting at the holding point and an
    /// arrival at the map's edge until another airport's planes are clear of
    /// them.
    /// </summary>
    public sealed partial class AirTraffic
    {
        /// <summary>The airspace between the airports of the last step (derived, never saved).</summary>
        public AirspaceBook Airspace { get; } = new AirspaceBook();

        /// <summary>Builds the book again when an airport changed, and books every plane's slots afresh, by id.</summary>
        void BookAirspace(IReadOnlyList<Airfield> airfields)
        {
            UpdateAirspace(airfields, m_Bounds);
            Airspace.ClearSlots();
            foreach (Aircraft a in m_Aircraft) BookSlots(a);
        }

        readonly List<AirspacePathKey> m_Flown = new List<AirspacePathKey>();

        /// <summary>
        /// Builds the book again when it is due: for the airports' approaches as they
        /// are flown now, and for those of planes still on one the airport no longer
        /// gives (issue #1449: its kit changed while they were on their way).
        /// </summary>
        public void UpdateAirspace(IReadOnlyList<Airfield> airfields, FlightBounds bounds)
        {
            m_Flown.Clear();
            foreach (Aircraft a in m_Aircraft)
            {
                if (a.Phase != FlightPhase.Approach || airfields == null) continue;
                foreach (Airfield f in airfields)
                {
                    if (f == null || f.Id != a.AirfieldId || a.Runway < 0 || a.Runway >= f.Runways.Count || f.ProcedureOf(a.Runway, a.FromA) == a.Procedure) continue;
                    AirspacePathKey key = AirspacePathKey.Of(a);
                    if (!m_Flown.Contains(key)) m_Flown.Add(key);
                }
            }

            Airspace.Update(airfields, bounds, m_Flown);
        }

        /// <summary>The path of a plane's phase; an approach or a climb at its height levels.</summary>
        FlightPath PathOf(Aircraft a, Airfield f)
        {
            FlightPath raw = FlightPlans.PathFor(a, f, m_Bounds, BayM(a));
            if (raw == null || !a.Airborne || a.Phase == FlightPhase.Diverting || a.Type == null) return raw;
            AirspacePath p = Airspace.Find(AirspacePathKey.Of(a));
            return p == null ? raw : p.Levelled(raw, AirspaceBook.LiftOffR(a.Type));
        }

        /// <summary>Seconds until a departing plane lifts off, from where it is now (an estimate: lining up at walking pace, then the take-off run).</summary>
        double SecondsToLiftOff(Aircraft a)
        {
            AircraftType t = a.Type;
            double roll = (t.RotationSpeed - (a.Phase == FlightPhase.TakeOffRoll ? a.Agent.Speed : 0)) / Math.Max(0.5, t.Acceleration);
            if (a.Phase == FlightPhase.TakeOffRoll) return Math.Max(0, roll);
            double lineUp = FlightPlans.LineUpM + FlightPlans.LineUpRunM + FlightPlans.HoldingOffsetM + 30;
            FlightPath path = a.Phase == FlightPhase.LineUp ? a.Path : LineUpOf(a);
            if (path != null) lineUp = Math.Max(0, path.Length - (a.Phase == FlightPhase.LineUp ? a.Agent.Distance : 0));
            return lineUp / FlightPlans.LineUpSpeed(path) + 5 + roll;
        }

        /// <summary>The way a plane at the holding position will line up over a taxiway network (issue #1427); null at an airport of the old layout.</summary>
        FlightPath LineUpOf(Aircraft a)
        {
            Airfield f = AirfieldOf(a.AirfieldId);
            return f?.Router?.PathFor(FlightPhase.LineUp, a.Runway, a.FromA, a.Type, f.StandIndex(a.Stand));
        }

        /// <summary>Books a plane's slots at the timed crossings ahead of it: on the approach, about to take off, or climbing.</summary>
        void BookSlots(Aircraft a)
        {
            if (a.Type == null) return;
            AirspacePathKey key = AirspacePathKey.Of(a);
            switch (a.Phase)
            {
                case FlightPhase.Approach:
                    if (a.Path != null) Airspace.Clear(key, Clock, a.Path.Length - a.Agent.Distance, a.Agent.Speed, a.Type, a.Id);
                    break;
                case FlightPhase.LineUp:
                case FlightPhase.TakeOffRoll:
                    Airspace.Clear(key, Clock + SecondsToLiftOff(a), AirspaceBook.LiftOffR(a.Type), a.Type.RotationSpeed, a.Type, a.Id);
                    break;
                case FlightPhase.Climb:
                    Airspace.Clear(key, Clock, AirspaceBook.LiftOffR(a.Type) + a.Agent.Distance, Math.Max(a.Agent.Speed, a.Type.RotationSpeed), a.Type, a.Id);
                    break;
            }
        }

        /// <summary>Whether a plane at the holding point finds its climb's timed crossings free; when it does, it books them.</summary>
        bool DepartureAirspaceClear(Aircraft a)
        {
            if (a.Type == null) return true;
            var key = new AirspacePathKey(a.AirfieldId, a.Runway, a.FromA, true, a.RouteBearing);
            double liftOff = Clock + SecondsToLiftOff(a);
            if (!Airspace.DepartureClear(key, liftOff, a.Type)) return false;
            Airspace.Clear(key, liftOff, AirspaceBook.LiftOffR(a.Type), a.Type.RotationSpeed, a.Type, a.Id);
            return true;
        }

        /// <summary>Whether a new arrival (its approach path built) finds its timed crossings free.</summary>
        bool ArrivalAirspaceClear(Aircraft a) =>
            a.Type == null || a.Path == null || Airspace.ArrivalClear(AirspacePathKey.Of(a), Clock, a.Path.Length, a.Type);
    }
}
