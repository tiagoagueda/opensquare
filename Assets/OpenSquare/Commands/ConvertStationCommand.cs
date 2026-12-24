using OpenSquare.Core.Localization;
using OpenSquare.Simulation.Stations;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// "Convert to preset" for the old station nearest <see cref="Point"/> within <see cref="Radius"/> metres (#1396, A4,
    /// X3): free, once a preset rebuilds its type (#1381). Its legacy platforms are replaced by the preset's platforms and
    /// parts (<see cref="LegacyStations.Convert"/>); lines keep calling there. Not undone. Refused, with <see cref="Reason"/>,
    /// where no preset stands for the type or a platform does not fit its track.
    /// </summary>
    public sealed class ConvertStationCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly float Radius;

        public bool Converted { get; private set; }
        public string Reason { get; private set; }

        public ConvertStationCommand(float3 point, float radius = 6f)
        {
            Point = point;
            Radius = radius;
        }

        public string Validate() =>
            CommandLimits.Range("radius", Radius, 0f, 100f) ??
            (math.all(math.isfinite(Point)) && math.all(math.abs(Point) < 1e7f) ? null : "point is not a place");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity facility = TransportEditor.FindFacility(entityManager, Point, Radius, (e, t) => t.Kind == Core.Transport.TransportFacilityKind.RailStation);
            if (facility == Entity.Null)
            {
                Reason = Translations.Mark("There is no old station there.");
                return;
            }

            Converted = LegacyStations.Convert(entityManager, facility, out string reason) != Entity.Null;
            Reason = Converted ? null : reason;
        }
    }
}
