using OpenSquare.Core.Saving;

namespace OpenSquare.Simulation.Transport
{
    /// <summary>
    /// Car shuttles (#1197): whether the game had any to save, then the queues at their terminals,
    /// the vehicles on each train's carriers and their totals (<see cref="Core.Transit.CarShuttles.Write"/>).
    /// Read after the lines in motion (530), whose runs the trains are. The lines themselves are
    /// the rail lines, saved with them: a line read here is kept while they are built again. A
    /// save without it opens with no vehicles booked.
    /// </summary>
    [SaveSection]
    public sealed class CarShuttleSaveSection : SaveSection
    {
        public override string Id => "transport.car_shuttles";
        public override int Version => 1;

        /// <summary>After the traffic and the lines in motion.</summary>
        public override int Order => 533;

        public override void Write(SaveWriter w)
        {
            CarShuttleSystem system = CarShuttleSystem.Of(w.EntityManager.World);
            w.Out.Write(system != null);
            system?.Shuttles.Write(w.Out);
        }

        public override void Read(SaveReader r)
        {
            CarShuttleSystem system = CarShuttleSystem.Of(r.EntityManager.World);
            if (!r.In.ReadBoolean())
            {
                system?.Shuttles.Clear();
                return;
            }

            var shuttles = system?.Shuttles ?? new Core.Transit.CarShuttles();
            shuttles.Read(r.In, 0);
            system?.Loaded();
        }

        public override void ReadMissing(SaveReader r)
        {
            CarShuttleSystem.Of(r.EntityManager.World)?.Shuttles.Clear();
        }
    }
}
