using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Stations;
using Unity.Collections;
using Unity.Entities;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// A line's fare check (#1549, <see cref="LineFareCheck"/>), on the <see cref="BusLine"/>'s entity: through gates, at
    /// validators at the stop, or on board past the driver or at every door. A new line takes its mode's default in the
    /// region (<see cref="FareChecks.Default"/>); the player changes it in the lines panel (<c>SetLineFareCheckCommand</c>).
    /// Absent on a line of a save from before it: that line runs as it always did. Saved by <see cref="LineFareSaveSection"/>.
    /// </summary>
    public struct TransitLineFare : IComponentData
    {
        /// <summary>A <see cref="StationFare"/>, never Unset.</summary>
        public byte Mode;

        /// <summary>A <see cref="FareBoarding"/> (on board only).</summary>
        public byte Boarding;

        public readonly LineFareCheck Check => LineFareCheck.FromBytes(Mode, Boarding);

        public static TransitLineFare Of(in LineFareCheck check) => new TransitLineFare { Mode = (byte)check.Mode, Boarding = (byte)check.Boarding };
    }

    /// <summary>Reads and sets lines' fare checks and what stations offer them (#1549); only commands change them.</summary>
    public static class LineFares
    {
        /// <summary>A line's check; <see cref="LineFareCheck.Legacy"/> for one of an older save (or no line).</summary>
        public static LineFareCheck Get(EntityManager em, Entity line) =>
            line != Entity.Null && em.Exists(line) && em.HasComponent<TransitLineFare>(line) ? em.GetComponentData<TransitLineFare>(line).Check : LineFareCheck.Legacy;

        /// <summary>Sets a line's check (an unset one is ignored). Returns whether anything changed.</summary>
        public static bool Set(EntityManager em, Entity line, in LineFareCheck check)
        {
            if (line == Entity.Null || !em.Exists(line) || !check.IsSet) return false;
            TransitLineFare value = TransitLineFare.Of(check);
            if (em.HasComponent<TransitLineFare>(line))
            {
                TransitLineFare was = em.GetComponentData<TransitLineFare>(line);
                if (was.Mode == value.Mode && was.Boarding == value.Boarding) return false;
                em.SetComponentData(line, value);
            }
            else
            {
                em.AddComponentData(line, value);
            }

            return true;
        }

        /// <summary>A new line's check: its mode's default in the game's region.</summary>
        public static void SetDefault(EntityManager em, Entity line, TransitMode mode)
        {
            LineFareCheck check = FareChecks.Default(mode);
            TransitVehicleType type = em.HasComponent<BusLine>(line) ? TransitVehicleCatalog.Type(em.GetComponentData<BusLine>(line).VehicleTypeId) : null;
            // Driverless vehicles have nobody at the front door: they board at every door.
            if (FareChecks.Refusal(check, type) == FareChecks.NoDriver) check = LineFareCheck.AllDoors;
            Set(em, line, check);
        }

        /// <summary>
        /// A line changed to another vehicle: riders checked past the driver are checked at every door when the new vehicle has
        /// none, as a new line's default is. Every other check stays, and a line of an older save stays without one.
        /// </summary>
        public static void FollowVehicle(EntityManager em, Entity line)
        {
            if (line == Entity.Null || !em.Exists(line) || !em.HasComponent<BusLine>(line)) return;
            TransitVehicleType type = TransitVehicleCatalog.Type(em.GetComponentData<BusLine>(line).VehicleTypeId);
            if (FareChecks.Refusal(Get(em, line), type) == FareChecks.NoDriver) Set(em, line, LineFareCheck.AllDoors);
        }

        /// <summary>Sets the check of the line of this number and tells the views. Returns null, or why not (English, marked).</summary>
        public static string SetLineFare(EntityManager em, int number, in LineFareCheck check)
        {
            Entity e = TransportEditor.FindLine(em, number);
            if (e == Entity.Null) return Translations.Mark("There is no such line.");
            TransitVehicleType type = TransitVehicleCatalog.Type(em.GetComponentData<BusLine>(e).VehicleTypeId);
            string why = FareChecks.Refusal(check, type);
            if (why != null) return why;
            if (Set(em, e, check)) TransportEditor.Touch(em);
            return null;
        }

        /// <summary>
        /// What a station offers <paramref name="line"/>'s check (#1549): a drawn station (or an old one rebuilt from parts)
        /// its gates and validators, whether its gates are checked (staffed, D5) and the line's mode set at this station
        /// (<see cref="StationLineFare"/>); an old station not rebuilt is not known (taken as fitted), with that mode.
        /// </summary>
        public static StopFareEquipment Equipment(EntityManager em, Entity station, Entity line)
        {
            if (station == Entity.Null || !em.Exists(station) || !em.HasComponent<Station>(station)) return StopFareEquipment.Unknown;
            StationFare set = StationFare.Unset;
            if (line != Entity.Null && em.HasBuffer<StationLineFare>(station))
            {
                foreach (StationLineFare f in em.GetBuffer<StationLineFare>(station, true))
                {
                    if (f.Line == line) set = f.Mode;
                }
            }

            Station s = em.GetComponentData<Station>(station);
            if (s.Facility != Entity.Null && !LegacyStations.IsConverted(em, station)) return StopFareEquipment.Unknown.WithOverride(set);
            bool gates = false, validators = false;
            foreach (Entity part in StationQueries.PartsOf(em, station))
            {
                StationPartKind kind = em.GetComponentData<StationPart>(part).Kind;
                gates |= kind == StationPartKind.TicketGate;
                validators |= kind == StationPartKind.Validator;
            }

            // The state kept on the station (saved), not the staff book: a load builds the lines before the book is worked out.
            return new StopFareEquipment(gates, validators, StationStaffing.GatesChecked((StationStaffState)s.Staffing), set);
        }

        /// <summary>
        /// What a stop of <paramref name="line"/> offers its check: its station's parts (<see cref="Equipment"/>), a drawn
        /// street stop's validators (#1557), and nothing known of an old street stop (taken as fitted).
        /// </summary>
        public static StopFareEquipment EquipmentAtStop(EntityManager em, Entity stop, Entity line, Dictionary<Entity, Entity> byFacility)
        {
            Entity station = StationOfStop(em, stop, byFacility);
            if (station == Entity.Null && TransportEditor.IsDrawnStreetStop(em, stop))
            {
                return StopFareEquipment.AtStreetStop(Get(em, line), em.GetComponentData<StreetStop>(stop).HasValidators);
            }

            return Equipment(em, station, line);
        }

        /// <summary>Old stations by the facility they stand for (their legacy platforms' <see cref="Station"/>).</summary>
        public static Dictionary<Entity, Entity> StationsByFacility(EntityManager em)
        {
            var map = new Dictionary<Entity, Entity>();
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<Station>());
            using NativeArray<Entity> all = q.ToEntityArray(Allocator.Temp);
            using NativeArray<Station> data = q.ToComponentDataArray<Station>(Allocator.Temp);
            for (int i = 0; i < all.Length; i++)
            {
                if (data[i].Facility != Entity.Null) map[data[i].Facility] = all[i];
            }

            return map;
        }

        /// <summary>The station a stop of a line is: itself for a drawn station, the old station of a facility, else null.</summary>
        public static Entity StationOfStop(EntityManager em, Entity stop, Dictionary<Entity, Entity> byFacility)
        {
            if (stop == Entity.Null || !em.Exists(stop)) return Entity.Null;
            if (em.HasComponent<Station>(stop)) return stop;
            return byFacility != null && byFacility.TryGetValue(stop, out Entity s) ? s : Entity.Null;
        }

        /// <summary>
        /// How <paramref name="line"/>'s riders are checked at <paramref name="stop"/> (a facility or a drawn station), for the
        /// station card: by the line's check and the station's equipment, a bus rapid transit station's own gates counting.
        /// </summary>
        public static FareCheckAt AtStop(EntityManager em, Entity line, Entity stop, Dictionary<Entity, Entity> byFacility = null)
        {
            LineFareCheck check = Get(em, line);
            if (!check.IsSet) return FareCheckAt.Legacy;
            byFacility ??= StationsByFacility(em);
            bool offBoard = false;
            if (em.HasComponent<TransportFacility>(stop))
            {
                Core.Transport.TransportFacilityType type = Core.Transport.TransportCatalog.Type(em.GetComponentData<TransportFacility>(stop).Type.ToString());
                offBoard = type != null && type.Kind == Core.Transport.TransportFacilityKind.BusStop && Core.Transport.StopBerths.Of(type).Boarding.OffBoardFares;
            }

            return FareChecks.At(check, EquipmentAtStop(em, stop, line, byFacility), offBoard);
        }

        /// <summary>
        /// The stops of <paramref name="line"/> that lack the gates or validators it needs, so its riders go
        /// unchecked there: each one's place in the line's calling order (from 0) and its station, or the stop itself for a
        /// drawn street stop (#1557).
        /// </summary>
        public static List<(int index, Entity station)> UncheckedStops(EntityManager em, Entity line)
        {
            var found = new List<(int, Entity)>();
            if (!Get(em, line).IsSet || !em.HasBuffer<BusLineStop>(line)) return found;
            Dictionary<Entity, Entity> byFacility = StationsByFacility(em);
            var stops = new List<Entity>();
            foreach (BusLineStop s in em.GetBuffer<BusLineStop>(line, true)) stops.Add(s.Stop);
            for (int i = 0; i < stops.Count; i++)
            {
                if (AtStop(em, line, stops[i], byFacility) != FareCheckAt.Unchecked) continue;
                Entity station = StationOfStop(em, stops[i], byFacility);
                found.Add((i, station != Entity.Null ? station : stops[i]));
            }

            return found;
        }
    }

    /// <summary>
    /// Lines' fare checks (#1549, <see cref="TransitLineFare"/>): each line's persistent id, its mode and its boarding, a
    /// byte each. A save from before it has none: its lines keep today's behaviour (no evasion, no validators).
    /// </summary>
    [SaveSection]
    public sealed class LineFareSaveSection : SaveSection
    {
        public override string Id => "transport.line-fares";
        public override int Version => 1;

        /// <summary>
        /// After the lines (transport facilities, 160), the stations (165 to 167) and the street stops (168), and before the
        /// traffic (520), whose read builds the running lines (<see cref="TransportSystem.Refresh"/>) with these checks:
        /// read later, a loaded city would run its lines without them until the next edit.
        /// </summary>
        public override int Order => 169;

        public override void Write(SaveWriter w)
        {
            EntityManager em = w.EntityManager;
            var lines = new List<(long id, TransitLineFare fare)>();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<TransitLineFare>(), ComponentType.ReadOnly<BusLine>(), ComponentType.ReadOnly<PersistentId>())) // monorails and the like have their own section (#1554)
            using (NativeArray<Entity> all = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity line in all) lines.Add(((long)em.GetComponentData<PersistentId>(line).Value, em.GetComponentData<TransitLineFare>(line)));
            }

            lines.Sort((a, b) => a.id.CompareTo(b.id));
            w.Out.Write(lines.Count);
            foreach ((long id, TransitLineFare fare) in lines)
            {
                w.Out.Write(id);
                w.Out.Write(fare.Mode);
                w.Out.Write(fare.Boarding);
            }
        }

        public override void Read(SaveReader r)
        {
            EntityManager em = r.EntityManager;
            int count = r.ReadCount(8 + 1 + 1, 1 << 20, "lines' fare checks");
            var byId = new Dictionary<long, Entity>();
            using (EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<BusLine>(), ComponentType.ReadOnly<PersistentId>()))
            using (NativeArray<Entity> all = query.ToEntityArray(Allocator.Temp))
            {
                foreach (Entity e in all) byId[(long)em.GetComponentData<PersistentId>(e).Value] = e;
            }

            for (int i = 0; i < count; i++)
            {
                long id = r.In.ReadInt64();
                byte mode = r.In.ReadByte();
                byte boarding = r.In.ReadByte();
                LineFareCheck check = LineFareCheck.FromBytes(mode, boarding);
                if (byId.TryGetValue(id, out Entity line)) LineFares.Set(em, line, check);
            }
        }
    }
}
