using System.Collections.Generic;
using System.IO;
using OpenSquare.Core.Saving;
using OpenSquare.Simulation.Traffic;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Car shuttles (#1197): whether the game had any to save, then the queues at their terminals,
    /// the vehicles on each train's carriers and their totals (<see cref="Core.Transit.CarShuttles.Write"/>).
    /// Version 2 adds, after them, whether the journeys' vehicles are on the saved traffic, the
    /// journeys (<see cref="CarShuttleJourneys.Write"/>: car trips, lorries and coaches driving to
    /// and from the terminals or booked), and the coaches of lines on their way by shuttle (each by
    /// line and run: its phase, shuttle, end and the terminal's road gate; then the shuttle each
    /// booked coach is on). Version 3 has each lorry's good and its loads, each a
    /// shipment and its kilograms (#1695); an older save's lorry has one shipment and one real lorry's load. Version 4 has
    /// whose goods each lorry has, where it set off and how long its way is by road (#1694), for the lorries that may share its
    /// place; nobody joins an older save's. It also has the seconds each load takes to load and to unload, where before they were
    /// one sum; those of an older save share it alike. Read after the lines in motion (530), whose runs the trains and coaches
    /// are. The lines themselves are the rail lines, saved with them: a line read here is kept
    /// while they are built again. A version 1 save reads with no journeys (its bookings have no
    /// tickets); a save without it opens with no vehicles booked. Version 5 adds the vehicles that do not
    /// make up a place yet and the journeys without a place of their own (#1581), each line's fares, the season and the through traffic (#1414).
    /// </summary>
    [SaveSection]
    public sealed class CarShuttleSaveSection : SaveSection
    {
        public override string Id => "transport.car_shuttles";
        public override int Version => 5;

        /// <summary>After the traffic and the lines in motion.</summary>
        public override int Order => 533;

        public override void Write(SaveWriter w)
        {
            World world = w.EntityManager.World;
            CarShuttleSystem system = CarShuttleSystem.Of(world);
            w.Out.Write(system != null);
            if (system == null) return;
            system.Shuttles.Write(w.Out);
            TrafficSim current = CarShuttleSystem.TrafficOf(world);
            w.Out.Write(current != null && system.Journeys.Bound == current);
            system.Journeys.Write(w);

            BusService buses = TransportSystem.Of(world)?.Buses;
            IReadOnlyDictionary<(int line, int run), BusService.CoachShuttleLeg> legs = buses?.CoachLegs;
            w.Out.Write(legs?.Count ?? 0);
            if (legs != null)
            {
                foreach (KeyValuePair<(int line, int run), BusService.CoachShuttleLeg> kv in legs)
                {
                    w.Out.Write(kv.Key.line);
                    w.Out.Write(kv.Key.run);
                    w.Out.Write(kv.Value.Phase);
                    w.Out.Write(kv.Value.Shuttle);
                    w.Out.Write(kv.Value.End);
                    w.Out.Write(kv.Value.Gate.x);
                    w.Out.Write(kv.Value.Gate.y);
                }
            }

            var on = new List<KeyValuePair<(int line, int run), int>>(system.CoachesOn);
            on.Sort((a, b) => a.Key.CompareTo(b.Key));
            w.Out.Write(on.Count);
            foreach (KeyValuePair<(int line, int run), int> kv in on)
            {
                w.Out.Write(kv.Key.line);
                w.Out.Write(kv.Key.run);
                w.Out.Write(kv.Value);
            }
        }

        public override void Read(SaveReader r)
        {
            World world = r.EntityManager.World;
            CarShuttleSystem system = CarShuttleSystem.Of(world);
            if (!r.In.ReadBoolean())
            {
                system?.Clear();
                return;
            }

            var shuttles = system?.Shuttles ?? new Core.Transit.CarShuttles();
            shuttles.Read(r.In, 0);
            var journeys = system?.Journeys ?? new CarShuttleJourneys();
            journeys.Clear();
            bool onTraffic = false;
            var legs = new List<((int line, int run) coach, BusService.CoachShuttleLeg leg)>();
            var on = new List<((int line, int run) coach, int shuttle)>();
            if (r.Version >= 2)
            {
                onTraffic = r.In.ReadBoolean();
                journeys.Read(r);
                int count = r.ReadCount(4 + 4 + 1 + 4 + 1 + 8, what: "the coaches on car shuttles");
                for (int i = 0; i < count; i++)
                {
                    int line = r.In.ReadInt32(), run = r.In.ReadInt32();
                    var leg = new BusService.CoachShuttleLeg { Phase = r.In.ReadByte(), Shuttle = r.In.ReadInt32(), End = r.In.ReadByte() };
                    leg.Gate = new float2(r.In.ReadSingle(), r.In.ReadSingle());
                    if (leg.Phase < 1 || leg.Phase > 2 || leg.End > 1) throw new InvalidDataException("The save is damaged (a coach on a car shuttle).");
                    legs.Add(((line, run), leg));
                }

                int booked = r.ReadCount(12, what: "the coaches booked on car shuttles");
                for (int i = 0; i < booked; i++)
                {
                    int line = r.In.ReadInt32(), run = r.In.ReadInt32(), shuttle = r.In.ReadInt32();
                    on.Add(((line, run), shuttle));
                }
            }

            if (system == null) return;
            system.RestoreCoaches(on);
            TransportSystem.Of(world)?.Buses?.RestoreCoachLegs(legs);
            TrafficSystem traffic = world.GetExistingSystemManaged<TrafficSystem>();
            journeys.Adopt(CarShuttleSystem.TrafficOf(world), onTraffic, traffic?.Tick ?? 0);
            system.Loaded();
        }

        public override void ReadMissing(SaveReader r)
        {
            CarShuttleSystem.Of(r.EntityManager.World)?.Clear();
            TransportSystem.Of(r.EntityManager.World)?.Buses?.RestoreCoachLegs(new List<((int line, int run) coach, BusService.CoachShuttleLeg leg)>());
        }
    }
}
