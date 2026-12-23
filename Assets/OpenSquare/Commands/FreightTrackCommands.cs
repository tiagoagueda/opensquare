using OpenSquare.Core.Freight;
using OpenSquare.Simulation.Freight;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Lays parallel freight tracks at once (#1363): the first along the curve <see cref="Start"/>, <see cref="Control"/>,
    /// <see cref="End"/>, the others <see cref="Spacing"/> metres apart on <see cref="Side"/> (+1 right, -1 left), one for
    /// each of <see cref="Roles"/> (<see cref="FreightTrackRole"/>). Checked and priced by <see cref="YardPlanner"/>; free
    /// in the scenario editor. Not built yet: <see cref="Reason"/> says so.
    /// </summary>
    public sealed class LayYardCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The most tracks one drag lays.</summary>
        public const int MaxTracks = 12;

        public readonly float3 Start;
        public readonly float3 Control;
        public readonly float3 End;
        public readonly float Spacing;
        public readonly byte[] Roles;
        public readonly sbyte Side;

        /// <summary>The scenario editor: built for nothing.</summary>
        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }

        /// <summary>What the city paid, cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>The middle of each track as built, for undo; empty when nothing was.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public LayYardCommand(float3 start, float3 control, float3 end, float spacing, byte[] roles, sbyte side)
            : this(start, control, end, spacing, roles, side, Core.GameSession.IsScenarioEditor)
        {
        }

        public LayYardCommand(float3 start, float3 control, float3 end, float spacing, byte[] roles, sbyte side, bool editor)
        {
            Start = start;
            Control = control;
            End = end;
            Spacing = spacing;
            Roles = roles;
            Side = side;
            Editor = editor;
        }

        public string Validate()
        {
            string problem = FreightLimits.Place("yard start", Start) ?? FreightLimits.Place("yard control point", Control) ?? FreightLimits.Place("yard end", End) ??
                             CommandLimits.Range("yard track spacing", Spacing, 1f, 100f) ?? CommandLimits.Count("yard tracks", Roles, MaxTracks, nullable: false) ??
                             (Side == 1 || Side == -1 ? null : $"yard side {Side} is not 1 or -1");
            if (problem != null) return problem;
            if (Roles.Length == 0) return "yard tracks are missing";
            foreach (byte role in Roles)
            {
                if (!FreightTrackRoles.IsValid((FreightTrackRole)role)) return $"yard track role {role} is unknown";
            }

            return null;
        }

        public void Apply(EntityManager entityManager, ulong tick) => Reason = FreightEditor.NotBuilt;
    }

    /// <summary>Gives the tracks nearest <see cref="TrackPoints"/> a freight role (#1363), or takes it away (<see cref="FreightTrackRole.None"/>). One drag over tracks is one command. Not built yet.</summary>
    public sealed class SetTrackRoleCommand : ISimCommand, IValidatedCommand
    {
        public const int MaxTracks = 256;

        public readonly float3[] TrackPoints;
        public readonly FreightTrackRole Role;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>The middle of each track whose role changed, for undo.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public SetTrackRoleCommand(float3[] trackPoints, FreightTrackRole role)
            : this(trackPoints, role, Core.GameSession.IsScenarioEditor)
        {
        }

        public SetTrackRoleCommand(float3[] trackPoints, FreightTrackRole role, bool editor)
        {
            TrackPoints = trackPoints;
            Role = role;
            Editor = editor;
        }

        public string Validate()
        {
            string problem = CommandLimits.Count("track points", TrackPoints, MaxTracks, nullable: false) ?? (FreightTrackRoles.IsValid(Role) ? null : $"track role {(byte)Role} is unknown");
            if (problem != null) return problem;
            if (TrackPoints.Length == 0) return "track points are missing";
            foreach (float3 p in TrackPoints)
            {
                if (FreightLimits.Place("track point", p) is string place) return place;
            }

            return null;
        }

        public void Apply(EntityManager entityManager, ulong tick) => Reason = FreightEditor.NotBuilt;
    }

    /// <summary>What the freight commands (#1363) accept from another player's game: places on a map, sizes that could be built, and nothing the rules set themselves.</summary>
    static class FreightLimits
    {
        /// <summary>The marks a player may put on a place or a store; the others are the game's.</summary>
        public const PlaceFlags Chosen = PlaceFlags.Reefer | PlaceFlags.DangerousGoods | PlaceFlags.FoodGrade;

        public const float MaxLength = 100_000f, MaxSize = 5_000f;

        public static string Place(string what, float3 p) => math.all(math.isfinite(p)) && math.all(math.abs(p) < 1e7f) ? null : what + " is not a place";

        public static string Place(string what, float2 p) => math.all(math.isfinite(p)) && math.all(math.abs(p) < 1e7f) ? null : what + " is not a place";

        public static string Yaw(float yaw) => CommandLimits.Range("yaw", yaw, -360f, 360f);

        public static string Size(string what, float2 size) => CommandLimits.Range(what + " length", size.x, 1f, MaxSize) ?? CommandLimits.Range(what + " depth", size.y, 1f, MaxSize);

        public static string Flags(PlaceFlags flags) => (flags & ~Chosen) == 0 ? null : $"flags {(byte)flags} are not the player's to set";

        public static string Product(TankProduct product) => product <= TankProduct.Gas ? null : $"tank product {(byte)product} is unknown";

        public static string Terminal(int number) => CommandLimits.Range("terminal number", (long)number, 1, FreightRouting.MaxTerminalNumber);
    }
}
