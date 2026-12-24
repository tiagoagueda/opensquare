using OpenSquare.Core.Saving;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Pins the drawn platform a line calls at at one of its stops (#1392, A1): <see cref="Call"/> is the stop's place in
    /// the line (from 0), <see cref="Platform"/> the platform's persistent id (0 takes the pin away, and the game picks
    /// again), <see cref="Back"/> the way back of a line there and back. Refused where the platform is not at that stop
    /// or does not take the line's trains (<see cref="LinePlatforms.Pin"/>). A line the state runs is the state's.
    /// </summary>
    public sealed class PinLinePlatformCommand : ISimCommand, IValidatedCommand
    {
        public readonly int Number;
        public readonly int Call;
        public readonly long Platform;
        public readonly bool Back;

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public PinLinePlatformCommand(int number, int call, long platform, bool back = false)
        {
            Number = number;
            Call = call;
            Platform = platform;
            Back = back;
        }

        public string Validate() => CommandLimits.First(CommandLimits.Range("Call", Call, 0, 100000), CommandLimits.Range("Platform", Platform, 0, long.MaxValue));

        public void Apply(EntityManager em, ulong tick)
        {
            Reason = TransportEditor.StateLineReason(em, Number);
            if (Reason != null) return;
            Entity line = TransportEditor.FindLine(em, Number);
            Entity platform = Entity.Null;
            if (Platform != 0)
            {
                foreach (Entity p in StationQueries.Platforms(em))
                {
                    if ((long)PersistentIds.Of(em, p) == Platform) platform = p;
                }

                if (platform == Entity.Null)
                {
                    Reason = Core.Localization.Translations.Mark("There is no such platform.");
                    return;
                }
            }

            Reason = LinePlatforms.Pin(em, line, Call, platform, Back);
        }
    }
}
