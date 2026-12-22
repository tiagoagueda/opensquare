using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Stations;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Draws a platform beside the track nearest <see cref="TrackPoint"/> (#1388): from <see cref="From"/> to
    /// <see cref="To"/> metres along its segment, on <see cref="Side"/> (+1 right of the segment's direction, −1 left),
    /// <see cref="Width"/> wide, tapering to <see cref="EndWidth"/> (0: the rules' end width), at
    /// <see cref="HeightMm"/> (0: the kind's). Checked with <see cref="StationQueries.Check"/>; refused, with
    /// <see cref="Reason"/>, when a check refuses. The plain command the base lane gives tests and later lanes: no price
    /// and no undo yet (the platform tool's own command adds them).
    /// </summary>
    public sealed class DrawPlatformCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 TrackPoint;
        public readonly float From;
        public readonly float To;
        public readonly sbyte Side;
        public readonly float Width;
        public readonly float EndWidth;
        public readonly ushort HeightMm;

        /// <summary>The platform drawn, or <see cref="Entity.Null"/>.</summary>
        public Entity Platform { get; private set; }

        public string Reason { get; private set; }

        public DrawPlatformCommand(float3 trackPoint, float from, float to, sbyte side, float width, float endWidth = 0f, ushort heightMm = 0)
        {
            TrackPoint = trackPoint;
            From = from;
            To = to;
            Side = side;
            Width = width;
            EndWidth = endWidth;
            HeightMm = heightMm;
        }

        public string Validate() =>
            CommandLimits.Range("platform start", From, 0f, 100000f) ??
            CommandLimits.Range("platform end", To, 0f, 100000f) ??
            CommandLimits.Range("platform width", Width, 0.5f, 100f) ??
            CommandLimits.Range("platform end width", EndWidth, 0f, 100f) ??
            (math.all(math.isfinite(TrackPoint)) && math.all(math.abs(TrackPoint) < 1e7f) ? null : "track point is not a place") ??
            (Side == 1 || Side == -1 ? null : $"platform side {Side} is not 1 or -1");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity segment = RoadNetworkEditor.FindSegment(entityManager, TrackPoint, RoadSpec.SnapRadius, out _);
            if (segment == Entity.Null)
            {
                Reason = PlatformPlan.NoTrack;
                return;
            }

            var options = new PlatformOptions { EndWidth = EndWidth, HeightMm = HeightMm };
            PlatformPlan plan = StationQueries.Check(entityManager, segment, From, To, Side, Width, options);
            if (!plan.Allowed)
            {
                Reason = plan.Reason;
                return;
            }

            Platform = StationEditor.CreatePlatform(entityManager, segment, plan.From, plan.To, plan.Side, plan.Width, plan.Kind, options);
        }
    }

    /// <summary>Removes the platform nearest <see cref="Point"/> within <see cref="Radius"/> metres, with the parts on it (#1388); a station left with none goes too.</summary>
    public sealed class RemovePlatformCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly float Radius;

        public bool Removed { get; private set; }
        public string Reason { get; private set; }

        public RemovePlatformCommand(float3 point, float radius = 4f)
        {
            Point = point;
            Radius = radius;
        }

        public string Validate() =>
            CommandLimits.Range("radius", Radius, 0f, 100f) ??
            (math.all(math.isfinite(Point)) && math.all(math.abs(Point) < 1e7f) ? null : "point is not a place");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity platform = StationQueries.PlatformAt(entityManager, Point, Radius);
            if (platform == Entity.Null)
            {
                Reason = Translations.Mark("There is no platform there.");
                return;
            }

            StationEditor.RemovePlatform(entityManager, platform);
            Removed = true;
        }
    }
}
