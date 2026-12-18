using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Signs a speed restriction on the stretch of railway nearest a point
    /// (#1002), as over a bridge, through a station or past a junction: every
    /// track of the segment at <see cref="Kmh"/>, in steps of
    /// <see cref="RailSpeedLimits.StepKmh"/> and below the line speed its track
    /// and curves allow (<see cref="TrackRestrictions"/>); 0, or the line speed
    /// or more, lifts it. Free: only signs change. The roads office decides
    /// (<see cref="Permissions.RoadsTraffic"/>), and the state on its own
    /// railways. Addressed by position so replays do not depend on entity ids.
    /// </summary>
    public sealed class SetTrackRestrictionCommand : ISimCommand, IWorldGovernedCommand, IValidatedCommand
    {
        public readonly float3 Point;

        /// <summary>The restriction, km/h; 0 for none.</summary>
        public readonly int Kmh;

        /// <summary>The restriction the track got, km/h (0: none); -1 when nothing changed.</summary>
        public int Applied { get; private set; } = -1;

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public SetTrackRestrictionCommand(float3 point, int kmh)
        {
            Point = point;
            Kmh = math.clamp(kmh, 0, RailSpeedLimits.MaxTopSpeedKmh);
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Kmh", Kmh, 0, RailSpeedLimits.MaxTopSpeedKmh),
            CommandLimits.Range("Point.x", Point.x, -1e6f, 1e6f), CommandLimits.Range("Point.z", Point.z, -1e6f, 1e6f));

        public string PermissionIn(EntityManager em) => RoadCharges.PermissionAt(em, Point, RoadSpec.SnapRadius, Permissions.RoadsTraffic);

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = -1;
            Reason = null;
            Entity segment = RoadNetworkEditor.FindSegment(em, Point, RoadSpec.SnapRadius, out _, TrackNetwork.Rail);
            CrossSection section = segment == Entity.Null ? null : SegmentCrossSection.Read(em, segment);
            if (section == null || section.Network != TrackNetwork.Rail)
            {
                Reason = Translations.Mark("There is no railway there.");
                return;
            }

            int restricted = RailSpeedLimits.Restriction(TrackRestrictions.LineKmh(section), Kmh);
            if (restricted == TrackRestrictions.Of(section))
            {
                Reason = restricted == 0
                    ? Translations.Mark("The track already runs at its line speed: a restriction is below it.")
                    : Translations.Mark("The track is already restricted to that speed.");
                return;
            }

            RoadNetworkEditor.SetTrackRestrictions(em, new[] { (segment, restricted) });
            Applied = restricted;
        }
    }

    /// <summary>
    /// Sets a train line's top speed, by its number (#1002): its trains run no
    /// faster, wherever track and stock would let them, in steps of
    /// <see cref="RailSpeedLimits.StepKmh"/> below their own top speed; 0, or as
    /// fast as they go, takes it away (<see cref="TransportEditor.SetLineTopSpeed"/>).
    /// A line the state runs is the state's.
    /// </summary>
    public sealed class SetLineTopSpeedCommand : ISimCommand, IValidatedCommand
    {
        public readonly int Number;

        /// <summary>The top speed, km/h; 0 for none.</summary>
        public readonly int Kmh;

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public SetLineTopSpeedCommand(int number, int kmh)
        {
            Number = number;
            Kmh = math.clamp(kmh, 0, RailSpeedLimits.MaxTopSpeedKmh);
        }

        public string Validate() => CommandLimits.Range("Kmh", Kmh, 0, RailSpeedLimits.MaxTopSpeedKmh);

        public void Apply(EntityManager em, ulong tick) =>
            Reason = TransportEditor.StateLineReason(em, Number) ?? TransportEditor.SetLineTopSpeed(em, Number, Kmh);
    }
}
