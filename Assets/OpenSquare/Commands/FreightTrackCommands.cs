using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Rail;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Undo;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Lays parallel freight tracks at once (#1363): the first along the curve <see cref="Start"/>, <see cref="Control"/>,
    /// <see cref="End"/>, the others <see cref="Spacing"/> metres apart on <see cref="Side"/> (+1 right, -1 left), one for
    /// each of <see cref="Roles"/> (<see cref="FreightTrackRole"/>). Checked and priced by <see cref="YardPlanner"/>; free
    /// in the scenario editor.
    /// </summary>
    public sealed class LayYardCommand : ISimCommand, IValidatedCommand, IIssuedCommand
    {
        /// <summary>Who builds it: whether they need the state's permit to fell its wood (#1823).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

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

        /// <summary>The yard as this lays it: what the tool shows (<see cref="FreightQueries.CheckYard"/>).</summary>
        public YardRequest Request => new YardRequest
        {
            First = Bezier3.FromQuadratic(Start, Control, End), Kind = RailKind.Heavy, Spacing = Spacing, Side = Side, Roles = System.Array.ConvertAll(Roles, r => (FreightTrackRole)r),
        };

        public void Apply(EntityManager entityManager, ulong tick)
        {
            TerraformContext context = Editor ? TerraformContext.ScenarioEditor : TerraformContext.Game;
            YardOffer offer = FreightQueries.CheckYard(entityManager, Request, context);
            if (!offer.Allowed)
            {
                Reason = offer.Reason;
                return;
            }

            Reason = (Editor ? null : FellingPermit.Refuse(Issuer, offer.Wood)) ?? FreightCharges.Refusal(offer.CostCents + offer.WoodCents, Editor); // with its wood (#1823)
            if (Reason != null) return;
            FreightEditor.FollowOldYards(entityManager);
            List<Entity> tracks = FreightEditor.LayYard(entityManager, offer, context, out string refused);
            if (tracks.Count == 0)
            {
                Reason = refused;
                return;
            }

            float3 middle = offer.Plan.Tracks[0].Curve.Position(0.5f);
            // TRANSLATORS: What parallel freight tracks laid at once are called in the city's list of projects.
            CostCents = FreightCharges.Pay(offer.CostCents, Editor, Translations.Mark("Freight yard"), middle);

            FreightCharges.ShareOver(entityManager, tracks, CostCents);
            UndoPoints = UndoCapture.PointsOn(entityManager, tracks);
            FreightEditor.FollowYards(entityManager);
        }
    }

    /// <summary>Gives the tracks nearest <see cref="TrackPoints"/> a freight role (#1363), or takes it away (<see cref="FreightTrackRole.None"/>). One drag over tracks is one command.</summary>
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

        /// <summary>The tracks at points, each once, whose role is not <paramref name="role"/> already; null when a point has no track.</summary>
        public static List<Entity> TracksAt(EntityManager em, IReadOnlyList<float3> points, FreightTrackRole role)
        {
            var tracks = new List<Entity>();
            var seen = new HashSet<Entity>();
            foreach (float3 p in points)
            {
                Entity e = Simulation.Stations.PlatformBuilds.FindTrack(em, p, RoadSpec.SnapRadius);
                if (e == Entity.Null) return null;
                if (seen.Add(e) && FreightQueries.RoleOf(em, e) != role) tracks.Add(e);
            }

            return tracks;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            List<Entity> tracks = TracksAt(entityManager, TrackPoints, Role);
            if (tracks == null)
            {
                Reason = FreightQueries.NoTrack;
                return;
            }

            foreach (Entity e in tracks)
            {
                Judgement judged = FreightQueries.CheckRole(entityManager, e, Role);
                if (!judged.IsRefused) continue;
                Reason = judged.Reason;
                return;
            }

            if (tracks.Count == 0)
            {
                // TRANSLATORS: why giving railway tracks a use (loading, sorting...) did nothing: they have that use already.
                Reason = Translations.Mark("These tracks already have that use.");
                return;
            }

            long cost = Editor ? 0 : FreightQueries.RoleCents(entityManager, tracks, Role);
            Reason = FreightCharges.Refusal(cost, Editor);
            if (Reason != null) return;
            // TRANSLATORS: What the equipment of tracks for sorting wagons is called in the city's list of projects.
            CostCents = FreightCharges.Pay(cost, Editor, Translations.Mark("Freight track equipment"), entityManager.GetComponentData<RoadSegment>(tracks[0]).Curve.Position(0.5f));
            FreightEditor.FollowOldYards(entityManager);
            long now = Simulation.Stations.PlatformBuilds.CalendarMs(entityManager);
            for (int i = 0; i < tracks.Count; i++)
            {
                FreightBuilds.Note(entityManager, tracks[i], new FreightRoleChange { CalendarMs = now, PaidCents = i == 0 ? CostCents : 0, Former = FreightQueries.RoleOf(entityManager, tracks[i]) });
                FreightEditor.SetRole(entityManager, tracks[i], Role, out _);
            }

            UndoPoints = UndoCapture.PointsOn(entityManager, tracks);
            FreightEditor.FollowYards(entityManager);
        }
    }

    /// <summary>How the freight commands (#1363) charge the city: with its transport works, all or nothing.</summary>
    static class FreightCharges
    {
        /// <summary>What its works count as towards grants; an undo takes off the same.</summary>
        public static string[] Tags => ProjectTags.ForTransport(TransportFacilityKind.RailStation);

        /// <summary>Why the city cannot pay, or null.</summary>
        public static string Refusal(long cents, bool editor)
        {
            MunicipalBudget budget = EconomySession.Current?.Budget;
            return !editor && cents > 0 && budget != null && !budget.CanAfford(cents) ? Translations.Mark("The city cannot afford it.") : null;
        }

        /// <summary>Pays, and returns what was paid: nothing in the scenario editor or without a city's budget.</summary>
        public static long Pay(long cents, bool editor, string what, float3 at)
        {
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (editor || cents <= 0 || budget == null) return 0;
            budget.Pay("construction:transport", cents);
            budget.ReportProject(cents, new ProjectSite(what, at.x, at.z), Tags);
            return cents;
        }

        /// <summary>Each track remembers its share of what was paid for them together, by its length, for undo and the bulldozer's refund.</summary>
        public static void ShareOver(EntityManager em, List<Entity> tracks, long cents)
        {
            float length = 0f, done = 0f;
            foreach (Entity e in tracks) length += em.GetComponentData<RoadSegment>(e).Length;
            long given = 0;
            foreach (Entity e in tracks)
            {
                done += em.GetComponentData<RoadSegment>(e).Length;
                long upTo = e == tracks[tracks.Count - 1] ? cents : (long)(cents * (double)(done / math.max(1f, length)));
                RoadCharges.RecordPaid(em, e, upTo - given);
                given = upTo;
            }
        }
    }

    /// <summary>What the freight commands (#1363) accept from another player's game: places on a map, sizes that could be built, and nothing the rules set themselves.</summary>
    static class FreightLimits
    {
        /// <summary>The marks a player may put on a place or a store; the others are the game's.</summary>
        public const PlaceFlags Chosen = PlaceFlags.Reefer | PlaceFlags.DangerousGoods | PlaceFlags.FoodGrade;

        /// <summary>How near a point a place, a store or a gate is looked for, metres.</summary>
        public const float Reach = Core.Transit.PlatformDrawing.HandleReach;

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
