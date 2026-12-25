using System;
using System.Collections.Generic;
using System.IO;

namespace OpenSquare.Core.Air
{
    /// <summary>Which planes a stand is for (issue #1421, decision T13).</summary>
    public enum StandUse : byte
    {
        /// <summary>Any plane: an old airport's stand, and one for passengers until the airport's first freighter stand has opened.</summary>
        Any = 0,

        /// <summary>Everything but freighters.</summary>
        Passengers = 1,

        /// <summary>Freighters only.</summary>
        Freighters = 2,
    }

    public static class StandUses
    {
        /// <summary>Whether a stand of a use is for a type.</summary>
        public static bool Takes(StandUse use, AircraftType type) =>
            use == StandUse.Any || (type?.Design?.Freighter ?? false) == (use == StandUse.Freighters);
    }

    /// <summary>Where a flight's goods are (issue #1421). Part of the save format (by value).</summary>
    public enum CargoStage : byte
    {
        /// <summary>On its way in, with what it brings.</summary>
        Inbound = 0,

        /// <summary>At its stand, unloaded, not loaded yet.</summary>
        Unloaded = 1,

        /// <summary>Loaded: what it has aboard leaves with it.</summary>
        Outbound = 2,
    }

    /// <summary>
    /// A flight's class and its goods (issue #1421). The goods themselves are the
    /// air trade's (<see cref="IAirFreight"/>, by the plane's id); here are their
    /// kilograms, for the turnaround and the pictures.
    /// </summary>
    public sealed class FlightCargo
    {
        public MovementClass Class;
        public CargoStage Stage;

        /// <summary>The real flights the plane stands for (<see cref="AirFlight.StandsFor"/>), as when it was drawn.</summary>
        public int StandsFor = 1;

        /// <summary>What is aboard now, real kilograms of all the flights it stands for.</summary>
        public readonly AirCargoLoad Load = new AirCargoLoad();

        /// <summary>What came off at its stand, kilograms.</summary>
        public long UnloadedKg;

        /// <summary>The tonnes one flight brought in and takes out, once it has been worked.</summary>
        public double InT => (Stage == CargoStage.Inbound ? Load.TotalKg : UnloadedKg) / 1_000.0 / Math.Max(1, StandsFor);

        public double OutT => Stage == CargoStage.Outbound ? Load.TotalKg / 1_000.0 / Math.Max(1, StandsFor) : 0;
    }

    /// <summary>What an airport's freighters and its night wave fly (issue #1421), filled by <see cref="Airport.ToAirfield"/>.</summary>
    public sealed partial class Airfield
    {
        /// <summary>The most take-offs and landings an hour of freighters on stands of their own, both together, beside <see cref="MovementsPerHour"/>: they come only as goods wait. 0: none.</summary>
        public double FreighterMovementsPerHour;

        /// <summary>
        /// Whether freighters below code D come (issue #1421). Not to an airport of the city's until its first cargo shed or freighter
        /// stand has opened: one without cargo parts has the planes it always had, large freighters among them.
        /// </summary>
        public bool NarrowFreighters = true;

        /// <summary>Whether it has stands for freighters only.</summary>
        public bool HasFreighterStands => Stands.Exists(s => s.Use == StandUse.Freighters);

        /// <summary>What <see cref="FreighterMovementsPerHour"/> and the wave can carry a day, kilograms both ways (for the share of it flown, <see cref="AirportMovements"/>).</summary>
        public long FreighterKgPerDay;

        /// <summary>An integrator's night wave: take-offs and landings an hour, both together, in each hour of the wave (<see cref="AirportIntegrator.InWave"/>). 0: none.</summary>
        public double NightWavePerHour;

        /// <summary>How long a freighter keeps its stand, seconds: its type, the stand's id, the other planes turning round, the freighters among them, and its goods. Null (an airport without cargo parts): as <see cref="TurnaroundSeconds"/>. Pure, not saved.</summary>
        public Func<AircraftType, int, int, int, FlightCargo, double> FreighterTurnSeconds;
    }

    /// <summary>
    /// The freight of the flights (issue #1421; docs/AVIATION.md "Air cargo"):
    /// freighters come to stands of their own as goods wait, an integrator's
    /// night wave comes every night, and every plane with a hold is offered to
    /// the air trade (<see cref="AirFreight.Current"/>) when it is drawn, at its
    /// stand and when it leaves. Their chances are draws of their own, so an
    /// airport without freighter stands flies as before.
    /// </summary>
    public sealed partial class AirTraffic
    {
        /// <summary>An airport with no passenger flights is looked at again after this long, seconds: a stand for them may have opened.</summary>
        const double NoPassengersLookS = 600;

        /// <summary>
        /// The real flights a drawn plane stands for: calendar seconds in a second
        /// of the movement clock (<see cref="AirFlight.StandsFor"/>). Not saved: whoever
        /// steps the traffic sets it; each plane keeps the one it was drawn with.
        /// </summary>
        public int StandsFor = 1;

        /// <summary>A number from 0 (inclusive) to 1 (exclusive) for this airport's next draw about freighters: never one of the other planes' (<see cref="Draw"/>).</summary>
        double DrawFreight(AirfieldState s)
        {
            s.FreightDraws++;
            unchecked
            {
                ulong z = (ulong)s.Id * 0x9E3779B97F4A7C15UL ^ s.FreightDraws * 0xD6E8FEB86659FD93UL ^ Seed * 0x94D049BB133111EBUL ^ 0x1421_4652_4549_4748UL;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                z ^= z >> 31;
                return (z >> 11) * (1.0 / (1UL << 53));
            }
        }

        // ---------------------------------------------------------------- who comes

        /// <summary>
        /// Brings in an airport's freighters. The scheduled ones are looked for as often as
        /// its freighter stands turn round, slower in the quiet hours and not in banned ones
        /// (<see cref="ArrivalShare"/>); each comes with the chance that one
        /// flight's load is there. A night wave's come in its hours whatever waits: most of their
        /// parcels only change planes here and are no goods of the city's.
        /// </summary>
        void StepFreighters(AirfieldState s, Airfield f, double seconds)
        {
            if (f.FreighterMovementsPerHour > 0)
            {
                double share = IsShut(s.Id) ? 0 : Math.Max(0, Math.Min(1, ArrivalShare?.Invoke(s.Id) ?? 1));
                s.FreightDue -= seconds * share;
                if (share > 0 && s.FreightDue <= 0) s.FreightDue = TryFreighter(s, f, MovementClass.Scheduled, 7200 / f.FreighterMovementsPerHour);
            }

            if (f.NightWavePerHour > 0 && AirportIntegrator.InWave(HourOfDay) && !IsShut(s.Id, MovementClass.NightWave))
            {
                s.WaveDue -= seconds;
                if (s.WaveDue <= 0) s.WaveDue = TryFreighter(s, f, MovementClass.NightWave, 7200 / f.NightWavePerHour);
            }
        }

        /// <summary>Looks for a freighter to bring in now; the seconds until the next is looked for.</summary>
        double TryFreighter(AirfieldState s, Airfield f, MovementClass kind, double interval)
        {
            // None comes at night where the airport does not work then (issue #1418).
            if (WeatherAt(f.Id, f.LongestRunway, s.Runways[f.LongestRunway].FromA) == RunwayWeather.Night) return 60;
            for (int k = 0; k < f.Stands.Count; k++)
            {
                if (f.Stands[k].Use != StandUse.Freighters || !StandFree(f.Id, f.StandId(k))) continue;
                foreach (int r in ArrivalRunways(s, f, null).ToArray())
                {
                    List<AircraftType> types = Candidates(f, r, f.Stands[k]);
                    if (types.Count == 0) continue;
                    AircraftType type = types[(int)(DrawFreight(s) * types.Count) % types.Count];
                    // Too few goods for it now: looked at again sooner than a plane would have been, for more come in the meantime.
                    if (kind == MovementClass.Scheduled && DrawFreight(s) >= LoadShare(f.Id, type)) return interval * 0.5 * (0.6 + 0.8 * DrawFreight(s));
                    double again = BringIn(s, f, k, r, type, kind, true);
                    if (double.IsNaN(again)) break;
                    return again > 0 ? again : interval * (0.6 + 0.8 * DrawFreight(s));
                }
            }

            return 60;   // every stand taken
        }

        /// <summary>
        /// The share of one flight's load that waits for a freighter, 0 to 1: the larger of the goods beyond the map bound for the airport
        /// and those in its sheds, less what the freighters already there or on their way will take. Not of the loads of all the flights
        /// a drawn plane stands for: a small airport's goods would never be as many before they are sent on by road.
        /// </summary>
        double LoadShare(long airfieldId, AircraftType type)
        {
            long load = AirportCargo.HoldKg(type.Design);
            if (load <= 0 || airfieldId <= 0 || airfieldId > int.MaxValue) return 0;
            long outbound = AirFreight.Current.Waiting((int)airfieldId, false, AirCargoOffer.Freighter)?.TotalKg ?? 0;
            foreach (Aircraft a in m_Aircraft)
            {
                if (a.AirfieldId != airfieldId || a.Cargo.Stage == CargoStage.Outbound || a.Type == null || !a.Type.Design.Freighter) continue;
                outbound -= AirportCargo.HoldKg(a.Type.Design) * Math.Max(1, a.Cargo.StandsFor);
            }

            long inbound = AirFreight.Current.Waiting((int)airfieldId, true, AirCargoOffer.Freighter)?.TotalKg ?? 0;
            return Math.Max(0, Math.Min(1, Math.Max(inbound, outbound) / (double)load));
        }

        /// <summary>The freighters of an airport at their stands, other than <paramref name="except"/>.</summary>
        int FreightersTurning(long airfield, Aircraft except)
        {
            int n = 0;
            foreach (Aircraft a in m_Aircraft)
            {
                if (a.AirfieldId == airfield && a.Phase == FlightPhase.AtStand && !ReferenceEquals(a, except) && a.Type != null && a.Type.Design.Freighter) n++;
            }

            return n;
        }

        // ---------------------------------------------------------------- its goods

        /// <summary>The plane as the freight sees it; false for one with no hold, or at an airport that is none of the city's.</summary>
        static bool FlightOf(Aircraft a, out AirFlight flight)
        {
            flight = default;
            if (a.Type == null || a.AirfieldId <= 0 || a.AirfieldId > int.MaxValue) return false;
            long hold = AirportCargo.HoldKg(a.Type.Design);
            if (hold <= 0) return false;
            flight = new AirFlight
            {
                PlaneId = a.Id, Airport = (int)a.AirfieldId, Freighter = a.Type.Design.Freighter, Class = a.Cargo.Class, HoldKg = hold, StandsFor = Math.Max(1, a.Cargo.StandsFor),
            };
            return true;
        }

        static void Take(Aircraft a, in AirFlight flight, bool inbound)
        {
            a.Cargo.Load.Clear();
            a.Cargo.Load.Add(AirFreight.Current.Board(flight, inbound));
        }

        /// <summary>A plane just drawn takes the goods it brings.</summary>
        void BoardInbound(Aircraft a)
        {
            if (FlightOf(a, out AirFlight flight)) Take(a, flight, true);
        }

        /// <summary>At its stand: what it brought comes off, and what waits goes on. Once a visit.</summary>
        void WorkCargo(Aircraft a)
        {
            FlightCargo c = a.Cargo;
            if (c.Load.IsEmpty && c.UnloadedKg == 0) c.StandsFor = Math.Max(1, StandsFor);   // an older save's plane does not know
            bool carries = FlightOf(a, out AirFlight flight);
            if (c.Stage == CargoStage.Inbound)
            {
                c.UnloadedKg = c.Load.TotalKg;
                if (carries && !c.Load.IsEmpty) AirFreight.Current.Unload(flight);
                c.Load.Clear();
                c.Stage = CargoStage.Unloaded;
            }

            if (c.Stage != CargoStage.Unloaded) return;
            c.Stage = CargoStage.Outbound;
            if (carries) Take(a, flight, false);
        }

        /// <summary>A plane goes: with its outbound goods off the map (<paramref name="left"/>), or otherwise, and what it had aboard waits again.</summary>
        static void EndCargo(Aircraft a, bool left)
        {
            if (a.Cargo.Load.IsEmpty) return;
            if (left && a.Cargo.Stage == CargoStage.Outbound && FlightOf(a, out AirFlight flight)) AirFreight.Current.Depart(flight);
            else AirFreight.Current.Lost(a.Id);
            a.Cargo.Load.Clear();
        }

        // ---------------------------------------------------------------- saving (version 6)

        void WriteFreight(BinaryWriter w)
        {
            foreach (AirfieldState s in m_States.Values)
            {
                w.Write(s.FreightDue);
                w.Write(s.WaveDue);
                w.Write(s.FreightDraws);
                w.Write(s.FreightFlown);
                foreach (RunwayState rs in s.Runways)
                {
                    rs.WaveLog.Write(w);
                    rs.WaveLogged.Write(w);
                }
            }

            foreach (Aircraft a in m_Aircraft)
            {
                w.Write((byte)a.Cargo.Class);
                w.Write((byte)a.Cargo.Stage);
                w.Write(a.Cargo.StandsFor);
                w.Write(a.Cargo.UnloadedKg);
                a.Cargo.Load.Write(w);
            }
        }

        void ReadFreight(BinaryReader r)
        {
            foreach (AirfieldState s in m_States.Values)
            {
                s.FreightDue = r.ReadDouble();
                s.WaveDue = r.ReadDouble();
                s.FreightDraws = r.ReadUInt64();
                s.FreightFlown = r.ReadDouble();
                foreach (RunwayState rs in s.Runways)
                {
                    rs.WaveLog.Read(r);
                    rs.WaveLogged.Read(r);
                }
            }

            foreach (Aircraft a in m_Aircraft)
            {
                FlightCargo c = a.Cargo;
                c.Class = (MovementClass)r.ReadByte();
                c.Stage = (CargoStage)r.ReadByte();
                if (c.Class > MovementClass.NightWave || c.Stage > CargoStage.Outbound) throw new InvalidDataException("The save is damaged (a flight's class or goods).");
                c.StandsFor = Math.Max(1, r.ReadInt32());
                c.UnloadedKg = Math.Max(0, r.ReadInt64());
                c.Load.Clear();
                c.Load.Add(AirCargoLoad.Read(r));
            }
        }

        /// <summary>Planes of a save before version 6 have nothing aboard: those not at their stands yet, and those still there, load when they are worked.</summary>
        void OldCargo()
        {
            foreach (Aircraft a in m_Aircraft)
            {
                bool leaving = a.Phase == FlightPhase.Pushback || a.Phase == FlightPhase.TaxiOut || a.Phase == FlightPhase.Holding ||
                               a.Phase == FlightPhase.LineUp || a.Phase == FlightPhase.TakeOffRoll || a.Phase == FlightPhase.Climb;
                a.Cargo.Stage = leaving ? CargoStage.Outbound : a.Phase == FlightPhase.AtStand ? CargoStage.Unloaded : CargoStage.Inbound;
            }
        }
    }
}
