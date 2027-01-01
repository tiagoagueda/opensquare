using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Builds one road along a curve. Snapping and junctions are decided by the
    /// simulation, which also grades the ground under the road through layer 1,
    /// priced in the command's context (free in the scenario editor). The road
    /// itself (paving, supplements) is priced by <see cref="RoadCosts"/> and paid,
    /// with its earthworks and viaducts, by its owner: the municipality, or the
    /// state for trunk roads and motorways, which only the central government
    /// (god mode) may build.
    /// </summary>
    public sealed class BuildRoadCommand : ISimCommand, IGovernedCommand, IIssuedCommand, IValidatedCommand
    {
        /// <summary>Highest or lowest a road's control point may sit, in metres (issue #1076): far past any ground or tunnel.</summary>
        public const float MaxHeight = 10_000f;

        /// <summary>
        /// How far past the map's edge a control point may sit, in metres (issue #1076):
        /// the road tool draws on the map, so its curves stay within it.
        /// </summary>
        public const float MapMargin = 10f;

        /// <summary>
        /// A curve no map can hold is refused before it is sent or applied
        /// (issue #1076): finite points no further out than the largest map.
        /// </summary>
        public string Validate()
        {
            foreach (float3 p in new[] { Curve.A, Curve.B, Curve.C, Curve.D })
            {
                string problem = CommandLimits.Range("Curve x", p.x, -MapDefinition.MaxSide, MapDefinition.MaxSide)
                                 ?? CommandLimits.Range("Curve y", p.y, -MaxHeight, MaxHeight)
                                 ?? CommandLimits.Range("Curve z", p.z, -MapDefinition.MaxSide, MapDefinition.MaxSide);
                if (problem != null) return problem;
            }

            return null;
        }

        /// <summary>
        /// Whether every control point lies on the map, within <see cref="MapMargin"/>
        /// (issue #1076). A cubic curve stays inside its control points, so this
        /// bounds its length by what the road tool can draw. True with no map.
        /// </summary>
        public static bool OnMap(in Bezier3 curve)
        {
            if (!MapSession.HasMap) return true;
            MapDefinition d = MapSession.Current.Definition;
            float2 lo = d.Min - MapMargin, hi = d.Max + MapMargin;
            foreach (float3 p in new[] { curve.A, curve.B, curve.C, curve.D })
            {
                if (!math.all(math.isfinite(p)) || math.any(p.xz < lo) || math.any(p.xz > hi)) return false;
            }

            return true;
        }

        public readonly Bezier3 Curve;
        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        /// <summary>The road's cross-section (a preset, maybe edited); null for the default preset.</summary>
        public readonly CrossSection Section;

        /// <summary>Whether the road follows the ground or keeps a constant slope, graded or on structures.</summary>
        public readonly RoadVerticalMode Vertical;

        /// <summary>How its tunnels are dug, or null for the method the ground suggests.</summary>
        public readonly DigMethod? Dig;

        /// <summary>How its tunnels' bores are laid out: as the rules suggest, one bore, or one per direction.</summary>
        public readonly TunnelLayout Layout;

        /// <summary>The bridge type asked for, and how high new ends stand above the ground.</summary>
        public readonly RoadShape Shape;

        /// <summary>Segments the road was split into when applied; 0 if it was rejected.</summary>
        public int SegmentsCreated { get; private set; }

        /// <summary>Earth moved to grade the road, and its price.</summary>
        public TerraformResult Grading { get; private set; }

        /// <summary>Bridges built for the road, and their price.</summary>
        public RoadGrading.StructureResult Structures { get; private set; }

        /// <summary>What the road itself cost its owner (paving and supplements), in cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>Its bridges, tunnels and walls, cents (#1765): paid on top of <see cref="CostCents"/>, and given back with it.</summary>
        public long StructureCents { get; private set; }

        /// <summary>Why it was not built, or null: marked English, or for a refused plan the translated sentence the road tool shows (#1181).</summary>
        public string Reason { get; private set; }

        /// <summary>The plan's problem when it was refused (<see cref="RoadNetworkEditor.LastRefusal"/>), else None.</summary>
        public RoadPlan.Problem Problem { get; private set; }

        /// <summary>The numbers behind <see cref="Problem"/> in developer English (<see cref="RoadNetworkEditor.LastRefusalDetail"/>), or null.</summary>
        public string ProblemDetail { get; private set; }

        /// <summary>Points on each new segment, for undo (issue #484, <see cref="UndoCapture.PointsOn"/>); empty when nothing was built.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        /// <summary>Where it split an older road, for undo to join it again (#1604).</summary>
        public float3[] UndoSplits { get; private set; } = System.Array.Empty<float3>();

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Built by the state for a request it granted (issue #829, a street grid): the state pays, whoever owns the road. Never sent.</summary>
        [Net.NotSent] public bool StatePays { get; set; }

        /// <summary>Built as drawn even over more hills than one curve can follow (#1345): a piece of a blueprint or preset, or a grid's street, which its crossings cut. Never sent: the command it is part of sets it.</summary>
        [Net.NotSent] public bool KeepWhole { get; set; }

        /// <summary>State roads need the central government's permission (state railways <c>state.rail</c>); the rest the municipality's.</summary>
        public string Permission => RoadCosts.PermissionFor(Section ?? RoadNetworkEditor.DefaultCrossSection(), Permissions.RoadsBuild);

        public BuildRoadCommand(Bezier3 curve) : this(curve, GameSession.TerraformContext)
        {
        }

        public BuildRoadCommand(Bezier3 curve, TerraformContext context, CrossSection section = null,
            RoadVerticalMode vertical = RoadVerticalMode.FollowTerrain, DigMethod? dig = null, TunnelLayout layout = TunnelLayout.Auto,
            RoadShape shape = default)
        {
            Curve = curve;
            Context = context;
            Section = section?.Clone();
            Vertical = vertical;
            Dig = dig;
            Layout = layout;
            Shape = shape;
        }

        public BuildRoadCommand(Bezier3 curve, CrossSection section, RoadVerticalMode vertical = RoadVerticalMode.FollowTerrain, DigMethod? dig = null,
            TunnelLayout layout = TunnelLayout.Auto, RoadShape shape = default)
            : this(curve, GameSession.TerraformContext, section, vertical, dig, layout, shape)
        {
        }

        public static BuildRoadCommand Straight(float3 from, float3 to) => new BuildRoadCommand(Bezier3.Line(from, to));

        /// <summary>
        /// Why a road or track along <paramref name="curve"/> may not be built
        /// because it would cross water while the scenario keeps bridges locked
        /// (<see cref="Core.Rules.Features.Bridge"/>, #652; English, marked for
        /// translation), or null. Never in the scenario editor or for the rules'
        /// own roads (<paramref name="editor"/>). The road tool asks it before the click.
        /// </summary>
        public static string BridgeRefusal(EntityManager em, in Bezier3 curve, bool editor)
        {
            if (!MapSession.HasMap || Core.Rules.FeatureGate.Refusal(em, Core.Rules.Features.Bridge, editor) == null)
            {
                return null;
            }

            TerrainMap map = MapSession.Current;
            Bezier3 line = curve;
            bool wet = Core.Rules.BridgeLock.CrossesWater(t =>
            {
                float3 p = line.Position((float)t);
                return (p.x, p.z);
            }, line.Length(), (x, z) => map.IsWater(new float2((float)x, (float)z)));
            return !wet ? null : Core.Rules.FeatureGate.ModifierReason(Core.Rules.Features.Bridge)
                ?? Translations.Mark("Bridges over water are not unlocked yet in this scenario.");
        }

        /// <summary>Why a motorway may not be built (<see cref="Core.Rules.Features.Motorway"/>, #654), or null: any other road may. Never in the scenario editor, whose works the rules' own roads are too.</summary>
        public static string MotorwayRefusal(EntityManager em, CrossSection section, bool editor) =>
            section == null || section.Class != RoadClass.Motorway || section.Network != TrackNetwork.Road
                ? null
                : Core.Rules.FeatureGate.Refusal(em, Core.Rules.Features.Motorway, editor);

        public static BuildRoadCommand Curved(float3 from, float3 control, float3 to) =>
            new BuildRoadCommand(Bezier3.FromQuadratic(from, control, to));

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!OnMap(Curve))
            {
                Reason = Translations.Mark("The road runs off the map.");   // issue #1076
                return;
            }

            // A scenario may keep bridges over water locked (#652, the island): no line may cross water then.
            if (BridgeRefusal(entityManager, Curve, Context == TerraformContext.ScenarioEditor) is string bridge)
            {
                Reason = bridge;
                return;
            }

            if (MotorwayRefusal(entityManager, Section, Context == TerraformContext.ScenarioEditor) is string motorway) // #654
            {
                Reason = motorway;
                return;
            }

            // The lines its tunnels are to carry need room in the bores, and some may not lie beside the traffic
            // (#1745); nor may a bridge carry every line (#1765): refused as the road tool says before the click. Planned
            // once more, only for a road with lines that may have a tunnel or a bridge.
            if (Vertical.Elevates() && Section != null && Section.Modules.Count > 0)
            {
                RoadPlan carrying = RoadNetworkEditor.Plan(entityManager, Curve, Section, Vertical, Context, Dig, Layout, Shape);
                if (carrying.Issue == RoadPlan.Problem.Tunnel && OpenSquare.Simulation.Underground.TunnelOperationsSystem.LinesRefusal(carrying, Section) != null)
                {
                    Reason = RoadPlanText.Why(carrying, Section);
                    Problem = RoadPlan.Problem.Tunnel;
                    return;
                }

                if (carrying.Issue == RoadPlan.Problem.Bridge && carrying.BridgeIssue.Kind == OpenSquare.Core.Roads.Bridges.BridgeIssueKind.Lines)
                {
                    Reason = RoadPlanText.Why(carrying, Section);
                    Problem = RoadPlan.Problem.Bridge;
                    return;
                }
            }

            using Simulation.Zoning.WoodlandWorks.StatePaying felling = Simulation.Zoning.WoodlandWorks.PaidByState(StatePays);   // the state fells what it pays for (#1823)
            CrossSection section = Section ?? RoadNetworkEditor.DefaultCrossSection();
            TransportOwner owner = StatePays ? TransportOwner.State : RoadCosts.OwnerOf(section);
            bool free = Context == TerraformContext.ScenarioEditor;
            if (!free)
            {
                // The whole bill, as the tool shows it (#619): the earthworks, bridges and tunnels are paid after
                // the road is built, and a street over a valley once overdrew a town of 5 million by 13.
                Core.Forestry.ForestStands.Felling wood = null;
                long cents = owner == TransportOwner.Municipal
                    ? RoadBills.RoadCents(entityManager, Curve, section, Vertical, Context, out wood, Dig, Layout, Shape)
                    : RoadBills.StreetCents(null, section, Curve);
                if (FellingPermit.Refuse(Issuer, wood) is string permit)   // #1823
                {
                    Reason = permit;
                    return;
                }

                if (!RoadCharges.CanAfford(owner, cents))
                {
                    Reason = RoadCharges.Refuse(entityManager, Issuer, Translations.Mark("The city cannot afford this road."));
                    return;
                }
            }

            long switchCents = free ? 0 : RoadNetworkEditor.TrackSwitchCents(entityManager, Curve, section, Vertical, Shape); // #1147, before the build joins it
            ulong firstId = Core.Saving.PersistentIds.PeekNext(entityManager);
            var created = new List<Entity>();
            SegmentsCreated = RoadNetworkEditor.BuildRoad(entityManager, Curve, Section?.WithMappedTracks(false) /* a copied imported street's track is the player's, #1319 */, Vertical, Context,
                out TerraformResult grading, out RoadGrading.StructureResult structures, Dig, Layout, Shape, created);
            Grading = grading;
            Structures = structures;
            if (SegmentsCreated == 0)
            {
                // The sentence the road tool shows for the problem, with the way's own noun (#1181; #632).
                Reason = RoadPlanText.Why(RoadNetworkEditor.LastRefusedPlan, section);
                Problem = RoadNetworkEditor.LastRefusal;
                ProblemDetail = RoadNetworkEditor.LastRefusalDetail;
            }

            if (!free)
            {
                long cents = 0;
                foreach (Entity segment in created)
                {
                    RoadSegment built = entityManager.GetComponentData<RoadSegment>(segment);
                    long paid = OpenSquare.Simulation.Utilities.UtilityEditor.RoadBuildCost(section, built.Curve, built.Length).Total;
                    RoadCharges.RecordPaid(entityManager, segment, StatePays ? 0 : paid); // refunds come from what was paid (issue #543)
                    cents += paid;
                }

                cents += SegmentsCreated > 0 ? switchCents : 0;
                CostCents = cents;
                RoadCharges.Pay(owner, cents, section, new ProjectSite(null, (Curve.A.x + Curve.D.x) * 0.5f, (Curve.A.z + Curve.D.z) * 0.5f));

                // A new municipal road keeps the promise of one (issue #316): not bare track, not the state's roads.
                if (SegmentsCreated > 0)
                {
                    PoliticsSession.Current?.ReportBuilt(PromiseTags.ForRoad(section.Has(LaneType.Driving), owner == TransportOwner.Municipal));
                }
            }

            if (!free && !StatePays) RoadCharges.RecordStructures(entityManager, created, structures); // #1765
            StructureCents = (long)math.round(structures.Cost * 100.0);
            RoadCharges.PayGrading(owner, grading.Cost);
            RoadCharges.PayStructures(owner, structures.Cost, section, RoadCharges.SiteAt((Curve.A + Curve.D) * 0.5f));

            // Once it is graded and paid for, so neither changes: a long road over hills in pieces whose curves keep near the ground (#1345).
            if (!KeepWhole) SegmentsCreated += RoadNetworkEditor.CutAtCrests(entityManager, created);
            UndoPoints = UndoCapture.LinesOn(entityManager, created);
            UndoSplits = UndoCapture.SplitsOn(entityManager, created, firstId);
        }
    }

    /// <summary>
    /// Books road spending to the road's owner: the municipal budget for the
    /// municipality's roads (construction:roads, refunds as refund:roads), a
    /// running total for everyone else's, the state's above all (the state's
    /// own budget is not modelled).
    /// </summary>
    static partial class RoadCharges
    {
        public static bool CanAfford(TransportOwner owner, long cents)
        {
            if (cents <= 0 || owner != TransportOwner.Municipal)
            {
                return true;
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            return budget == null || budget.CanAfford(cents);
        }

        /// <summary>
        /// Pays <paramref name="cents"/> (or receives them back when negative) for roads.
        /// <paramref name="section"/>, when given, says whether it carries tram or
        /// railway track, which grants for transit count too.
        /// </summary>
        public static void Pay(TransportOwner owner, long cents, CrossSection section = null, ProjectSite site = default)
        {
            if (cents == 0)
            {
                return;
            }

            if (owner != TransportOwner.Municipal)
            {
                GameSession.StateRoadSpent += cents / 100.0;
                return;
            }

            GameSession.RoadSpent += cents / 100.0;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget == null)
            {
                return;
            }

            if (cents > 0)
            {
                budget.Pay("construction:roads", cents);
                budget.ReportProject(cents, site, ProjectTags.ForRoad(HasTrack(section)));   // where, for the debrief's replay (#829)
            }
            else
            {
                budget.Refund("refund:roads", -cents, ProjectTags.ForRoad(HasTrack(section)));   // off what grants counted (#1786)
            }
        }

        /// <summary>Earthworks: the municipality's go through terraforming spending (construction:ground); the state's to its total.</summary>
        public static void PayGrading(TransportOwner owner, double cost)
        {
            if (owner != TransportOwner.Municipal)
            {
                GameSession.StateRoadSpent += cost;
            }
            else
            {
                GameSession.TerraformSpent += cost;
            }
        }

        /// <summary>Tram or railway track in the cross-section.</summary>
        static bool HasTrack(CrossSection section) =>
            section != null && (section.Has(LaneType.LightRail) || section.Has(LaneType.Rail));

        /// <summary>Viaducts, as road construction (and as transit for track, as in <see cref="Pay"/>).</summary>
        public static void PayStructures(TransportOwner owner, double cost, CrossSection section = null, ProjectSite site = default)
        {
            if (cost <= 0.0)
            {
                return;
            }

            if (owner == TransportOwner.Municipal)
            {
                GameSession.RoadStructureSpent += cost;
            }

            long cents = (long)math.round(cost * 100.0);
            if (owner != TransportOwner.Municipal)
            {
                GameSession.StateRoadSpent += cost;
                return;
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget != null)
            {
                budget.Pay("construction:roads", cents);
                budget.ReportProject(cents, site, ProjectTags.ForRoad(HasTrack(section)));   // where, for the debrief's replay (#829)
            }
        }

        /// <summary>Where a road project is, for the debrief's replay (#829): a point in world metres.</summary>
        public static ProjectSite SiteAt(float3 at) => new ProjectSite(null, at.x, at.z);

        /// <summary>Tells the issuer, if it is the local player, why a road command did nothing. Returns the reason.</summary>
        public static string Refuse(EntityManager em, int issuer, string reason)
        {
            if (issuer == GovernanceSession.LocalPlayer)
            {
                using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
                long now = q.CalculateEntityCount() == 1 ? q.GetSingleton<SimClock>().CalendarMs : 0;
                NotificationFeed.Post(now, NotificationArea.Finance, Importance.Info, Translations.T(reason), null, null, "finance");
            }

            return reason;
        }

        /// <summary>
        /// Notes on a new segment what its owner paid for it (issue #543), so a
        /// refund gives back that, not the price list's figure: a road built free
        /// has nothing to give back. <paramref name="add"/>: on top of what was
        /// paid before (a rebuild), over its current length. Only dated (new) segments.
        /// </summary>
        public static void RecordPaid(EntityManager em, Entity segment, long cents, bool add = false)
        {
            if (!em.HasComponent<RoadBuilt>(segment) || !em.HasComponent<RoadSegment>(segment))
            {
                return;
            }

            RoadBuilt built = em.GetComponentData<RoadBuilt>(segment);
            float length = em.GetComponentData<RoadSegment>(segment).Length;
            long before = add ? built.PaidFor(length) : 0;
            if (before < 0)
            {
                return; // not known (an older save): it keeps being priced as built
            }

            built.PaidCents = before + math.max(0, cents);
            built.PaidMetres = length;
            em.SetComponentData(segment, built);
        }

        /// <summary>What a segment's owner paid for it (its share, for a piece of a split road): 0 for one built free, -1 when not known.</summary>
        public static long PaidCents(EntityManager em, Entity segment) =>
            em.HasComponent<RoadBuilt>(segment) && em.HasComponent<RoadSegment>(segment)
                ? em.GetComponentData<RoadBuilt>(segment).PaidFor(em.GetComponentData<RoadSegment>(segment).Length)
                : -1;

        /// <summary>How long ago a segment was built, in calendar ms; -1 when unknown (old roads, no clock).</summary>
        public static long AgeMs(EntityManager em, Entity segment)
        {
            if (!em.HasComponent<RoadBuilt>(segment))
            {
                return -1;
            }

            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            return q.CalculateEntityCount() == 1 ? q.GetSingleton<SimClock>().CalendarMs - em.GetComponentData<RoadBuilt>(segment).CalendarMs : -1;
        }

        /// <summary>The permission changing or removing the segment near a point needs, given what it is and what it becomes.</summary>
        public static string PermissionAt(EntityManager em, float3 point, float radius, string municipal, CrossSection becomes = null)
        {
            // The state's railways need state.rail, its roads state.roads (issue #329).
            Entity segment = RoadNetworkEditor.FindSegment(em, point, radius, out _);
            CrossSection now = segment != Entity.Null ? SegmentCrossSection.Read(em, segment) : null;
            if (now != null && RoadCosts.IsState(now)) return RoadCosts.StatePermission(now);
            if (becomes != null && RoadCosts.IsState(becomes)) return RoadCosts.StatePermission(becomes);
            return municipal;
        }
    }

    /// <summary>
    /// Changes the cross-section of the road segment nearest to a point, in place:
    /// lanes, sidewalks, surfaces, speed limit and underground utility lines.
    /// Addressed by position so replays do not depend on entity ids. The
    /// owner pays what grows (<see cref="RoadCosts.Upgrade"/>); changing a
    /// state road, or making a road one, is the central government's. Another
    /// level's line buried under the road (issue #818) stays where it is, and
    /// none is added (<see cref="OpenSquare.Simulation.Utilities.UtilityEditor.KeepStateModules"/>),
    /// unless done as the state (<see cref="AsState"/>, with <c>state.grid</c>)
    /// or in the scenario editor.
    /// </summary>
    public sealed class SetCrossSectionCommand : ISimCommand, IWorldGovernedCommand, IMultiGovernedCommand, IIssuedCommand
    {
        /// <summary>Done as the state: the buried lines are as sent, with <c>state.grid</c> where one of the state's changes.</summary>
        public bool AsState { get; set; }

        /// <summary>The road's permission, and <c>state.grid</c> when done as the state it changes a line of the state's.</summary>
        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            yield return PermissionIn(em);
            if (!AsState || Context == TerraformContext.ScenarioEditor || Section == null) yield break;
            Entity segment = RoadNetworkEditor.FindSegment(em, Point, RoadSpec.SnapRadius, out _);
            if (segment == Entity.Null) yield break;
            if (OpenSquare.Simulation.Utilities.UtilityEditor.KeepStateModules(SegmentCrossSection.Read(em, segment), Section) != Section)
            {
                yield return Permissions.StateGrid;
            }
        }

        public readonly float3 Point;
        public readonly CrossSection Section;
        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        /// <summary>The road is closed for the works, which are done sooner and cheaper; otherwise half of it stays open at a time (issue #730).</summary>
        public bool CloseRoad { get; set; }

        public bool Applied { get; private set; }

        /// <summary>Extra grading when the road got wider, and its price.</summary>
        public TerraformResult Grading { get; private set; }

        /// <summary>What rebuilding the road cost its owner (paving and supplements, and the works of its tunnel), in cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>The wider deck of its bridge, cents (#1765): paid on top of <see cref="CostCents"/>.</summary>
        public long StructureCents { get; private set; }

        /// <summary>Of <see cref="CostCents"/>, the works of the tunnel the road runs in (#1758), and the days they close it; 0 for none.</summary>
        public long TunnelWorksCents { get; private set; }
        public int TunnelWorksDays { get; private set; }

        public string Reason { get; private set; }

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Rebuilt by the state for a request it granted (issue #829): the state pays. Never sent.</summary>
        [Net.NotSent] public bool StatePays { get; set; }

        public string PermissionIn(EntityManager em) =>
            RoadCharges.PermissionAt(em, Point, RoadSpec.SnapRadius, Permissions.RoadsBuild, Section);

        public SetCrossSectionCommand(float3 point, CrossSection section) : this(point, section, GameSession.TerraformContext)
        {
        }

        public SetCrossSectionCommand(float3 point, CrossSection section, TerraformContext context)
        {
            Point = point;
            Section = section?.Clone();
            Context = context;
        }

        /// <summary>The wood the wider road fells at the city's cost (#1823), or null where the state pays or nothing is billed.</summary>
        internal Core.Forestry.ForestStands.Felling WoodIn(EntityManager em)
        {
            if (Section == null || StatePays || Context == TerraformContext.ScenarioEditor || RoadCosts.OwnerOf(Section) != TransportOwner.Municipal) return null;
            Entity segment = RoadNetworkEditor.FindSegment(em, Point, RoadSpec.SnapRadius, out _);
            if (segment == Entity.Null) return null;
            CrossSection becomes = AsState ? Section : OpenSquare.Simulation.Utilities.UtilityEditor.KeepStateModules(SegmentCrossSection.Read(em, segment), Section);
            return Simulation.Zoning.WoodlandWorks.OfSegments(em, new[] { segment }, becomes.HalfWidth);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity segment = RoadNetworkEditor.FindSegment(entityManager, Point, RoadSpec.SnapRadius, out _);
            if (segment == Entity.Null || Section == null)
            {
                Reason = Translations.Mark("There is no road there.");
                return;
            }

            using Simulation.Zoning.WoodlandWorks.StatePaying felling = Simulation.Zoning.WoodlandWorks.PaidByState(StatePays);   // #1823
            TransportOwner owner = StatePays ? TransportOwner.State : RoadCosts.OwnerOf(Section);
            bool free = Context == TerraformContext.ScenarioEditor;
            CrossSection old = SegmentCrossSection.Read(entityManager, segment);
            CrossSection becomes = free || AsState ? Section : OpenSquare.Simulation.Utilities.UtilityEditor.KeepStateModules(old, Section);
            becomes = becomes.WithMappedTracksOf(old); // track added to an imported street follows the tram grade limit (#1319)
            // A motorway already there may still be changed; no road becomes one (#654).
            if (old.Class != RoadClass.Motorway && BuildRoadCommand.MotorwayRefusal(entityManager, Section, free) is string motorway)
            {
                Reason = motorway;
                return;
            }

            // A separate path keeps to walking and cycling (#1759): the road tool's upgrade makes it a street.
            if (LaneStripChoices.PathRefusal(old, becomes) is string path)
            {
                Reason = path;
                return;
            }

            // No glass-topped vacuum tube in a tunnel (#1179), as the track tool refuses to lay one there.
            if (RailSections.RailOf(becomes) is Core.Rail.RailCrossSection { Glazed: true } &&
                OpenSquare.Simulation.Underground.UndergroundTunnels.IsInTunnel(entityManager, segment))
            {
                Reason = Core.Rail.TubeView.GlazedUnderground;
                return;
            }

            // A line is laid through a standing tunnel, or taken out, from the tunnel's card: that is works which close it (#1745),
            // not part of a rebuild of the road. So a rebuild leaves the tunnel's lines as they are; one that asks for
            // nothing else is told where to go.
            if (!free && OpenSquare.Simulation.Underground.UndergroundTunnels.IsInTunnel(entityManager, segment))
            {
                CrossSection asked = becomes;
                becomes = OpenSquare.Simulation.Underground.TunnelOperationsSystem.KeepLines(old, becomes, out bool otherLines);
                if (otherLines && RoadWorksSystem.ReworkedWidth(old, becomes) <= 0f && RoadWorksSystem.ReworkedWidth(old, asked) <= 0f)
                {
                    Reason = OpenSquare.Core.Underground.TunnelLaneChanges.LinesOnCard;
                    return;
                }
            }

            // On a bridge the same: its lines are laid and taken out from its card (#1765).
            if (!free && BridgeOperations.IsBridged(entityManager, segment))
            {
                CrossSection asked = becomes;
                becomes = BridgeOperations.KeepLines(entityManager, segment, old, becomes, out bool otherLines);
                if (otherLines && RoadWorksSystem.ReworkedWidth(old, becomes) <= 0f && RoadWorksSystem.ReworkedWidth(old, asked) <= 0f)
                {
                    Reason = OpenSquare.Core.Roads.Bridges.BridgeLines.OnCard;
                    return;
                }
            }

            // Lines added under a road or track in a tunnel need room in its bores, and some may not lie beside its traffic (#1745).
            if (OpenSquare.Simulation.Underground.TunnelOperationsSystem.LinesRefusal(entityManager, segment, old, becomes) is string lines)
            {
                Reason = lines;
                return;
            }

            // In a tunnel that stands: lanes its bores hold, or tunnel works at their own price, or not at all (#1758).
            OpenSquare.Simulation.Underground.TunnelLanePlan tunnel =
                OpenSquare.Simulation.Underground.TunnelOperationsSystem.PlanLanes(entityManager, segment, old, becomes, Context);
            if (tunnel.Problem != null)
            {
                Reason = tunnel.Problem;
                return;
            }

            // Track under a drawn platform (#1388, A8, X2): the edit that would break it is refused; remove the platform first.
            if ((OpenSquare.Simulation.Stations.PlatformGuard.SectionRefusal(entityManager, segment, becomes) ??
                 OpenSquare.Simulation.Freight.FreightGuard.SectionRefusal(entityManager, segment, becomes) ??  // #1363: or beside a loading place
                 RoadNetworkEditor.AirportWideningRefusal(entityManager, segment, becomes) ??  // #1703: or beside an airport
                 RoadNetworkEditor.BridgeSectionRefusal(entityManager, segment, becomes)) is string platform)  // #1765: or under a bridge, or on one
            {
                Reason = platform;
                return;
            }

            // A drawn street stop keeps its lane, track and kerb (#1401), or the edit is refused in the same way.
            if (OpenSquare.Simulation.Transport.TransportEditor.StopSectionRefusal(entityManager, segment, becomes) is string stop)
            {
                Reason = stop;
                return;
            }

            long cents = free ? 0 : RoadCosts.Upgrade(old, becomes, entityManager.GetComponentData<RoadSegment>(segment).Length).Total;
            // Tunnel works close the tunnel, half at a time where they can: no lane is kept open at a price.
            long traffic = free || tunnel.Works ? 0 : RoadBills.TrafficManagementCents(entityManager, old, becomes, cents, Context, CloseRoad); // #730
            long works = free ? 0 : tunnel.Cents;

            // The whole bill (issue #886): the extra earthworks, the wider deck and the walls are paid after the
            // rebuild, so they are checked with it.
            long bill = !free && owner == TransportOwner.Municipal ? RoadBills.RebuildCents(entityManager, segment, Section, Context, AsState, CloseRoad) : cents + traffic + works;

            if (!RoadCharges.CanAfford(owner, bill))
            {
                Reason = RoadCharges.Refuse(entityManager, Issuer, Translations.Mark("The city cannot afford to rebuild this road."));
                return;
            }

            if (!free && owner == TransportOwner.Municipal && FellingPermit.Refuse(Issuer, Simulation.Zoning.WoodlandWorks.OfSegments(entityManager, new[] { segment }, becomes.HalfWidth)) is string permit)   // #1823
            {
                Reason = permit;
                return;
            }

            Applied = RoadNetworkEditor.SetCrossSection(entityManager, segment, becomes, Context, out TerraformResult grading,
                out RoadGrading.StructureResult structures, CloseRoad);
            if (Applied)
            {
                Grading = grading;
                CostCents = cents + traffic + works;
                TunnelWorksCents = works;
                TunnelWorksDays = tunnel.Works ? tunnel.Days : 0;
                // The traffic management is spent on the works, not part of the road: no refund gives it back. Nor the tunnel's works.
                StructureCents = (long)math.round((structures.Cost - structures.Walls) * 100.0);
                RoadCharges.RecordPaid(entityManager, segment, StatePays ? 0 : cents + StructureCents, add: true); // a recent road's rebuild comes back with it (issue #543)
                RoadCharges.Pay(owner, cents + traffic + works, becomes, RoadCharges.SiteAt(Point));
                RoadCharges.PayGrading(owner, grading.Cost);
                RoadCharges.PayStructures(owner, structures.Cost, becomes, RoadCharges.SiteAt(Point));
            }
            else
            {
                // RoadNetworkEditor.SetCrossSection refuses only these two (issue #632); what a tunnel or bridge refuses was told above.
                Reason = becomes.Validate().Count > 0
                    ? Translations.Mark("This cross-section is not valid.")
                    : Translations.Mark("A railway of another kind cannot join the lines at this road's ends.");
            }
        }
    }

    /// <summary>
    /// Paints a speed limit over an area (issue #734): every road the brush
    /// takes (<see cref="SpeedZones.Covers"/>) is signed at the limit, or, with
    /// 0, back at its preset's usual one under the ruleset. It changes the
    /// municipality's streets only: the state's roads, motorways, footways,
    /// tracks and a landmark's deck keep their limits. Free: only signs change.
    /// </summary>
    public sealed class SetSpeedZoneCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Radius", Radius, 1f, SpeedZones.MaxRadius),
            Limit == 0f ? null : CommandLimits.Range("Limit", Limit, SpeedZones.MinLimit, SpeedZones.MaxLimit));

        public readonly float2 Centre;
        public readonly float Radius;

        /// <summary>The limit, m/s; 0 for each road's usual one.</summary>
        public readonly float Limit;

        /// <summary>Roads signed anew when applied.</summary>
        public int RoadsChanged { get; private set; }

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public SetSpeedZoneCommand(float2 centre, float radius, float limit)
        {
            Centre = centre;
            Radius = math.clamp(radius, 1f, SpeedZones.MaxRadius);
            Limit = limit <= 0f ? 0f : math.clamp(limit, SpeedZones.MinLimit, SpeedZones.MaxLimit);
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            var changes = new List<(Entity segment, float limit)>();
            Find(entityManager, Centre, Radius, Limit, changes, out int kept);
            RoadNetworkEditor.SetSpeedLimits(entityManager, changes);
            RoadsChanged = changes.Count;
            if (RoadsChanged == 0 && kept > 0)
            {
                Reason = Translations.Mark("The state's roads, motorways, footways and tracks keep their own speed limits.");
            }
        }

        /// <summary>
        /// The roads the brush would sign anew and the limit each would get;
        /// <paramref name="kept"/> counts the ways it takes but may not change.
        /// The command applies it and the tool previews it.
        /// </summary>
        public static void Find(EntityManager em, float2 centre, float radius, float limit, List<(Entity segment, float limit)> changes, out int kept)
        {
            changes.Clear();
            kept = 0;
            using EntityQuery query = em.CreateEntityQuery(typeof(RoadSegment));
            using Unity.Collections.NativeArray<Entity> entities = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity segment in entities)
            {
                RoadSegment data = em.GetComponentData<RoadSegment>(segment);
                float halfWidth = SegmentCrossSection.HalfWidth(em, segment);
                // The curve lies within its control points: far roads cost four comparisons.
                float reach = radius + halfWidth;
                float2 lo = math.min(math.min(data.Curve.A.xz, data.Curve.B.xz), math.min(data.Curve.C.xz, data.Curve.D.xz)) - reach;
                float2 hi = math.max(math.max(data.Curve.A.xz, data.Curve.B.xz), math.max(data.Curve.C.xz, data.Curve.D.xz)) + reach;
                if (math.any(centre < lo) || math.any(centre > hi)) continue;

                int pieces = math.clamp((int)math.ceil(data.Length / 4f), 2, 2000);
                float toRoad = float.MaxValue;
                float2 previous = data.Curve.Position(0f).xz;
                for (int k = 1; k <= pieces; k++)
                {
                    float2 next = data.Curve.Position(k / (float)pieces).xz;
                    float2 along = next - previous;
                    float t = math.saturate(math.dot(centre - previous, along) / math.max(1e-6f, math.lengthsq(along)));
                    toRoad = math.min(toRoad, math.distance(centre, previous + along * t));
                    previous = next;
                }

                if (!SpeedZones.Covers(radius, math.distance(centre, data.Curve.Position(0.5f).xz), toRoad, halfWidth)) continue;

                CrossSection section = SegmentCrossSection.Read(em, segment);
                if (section == null || section.Network != TrackNetwork.Road || section.Class == RoadClass.Motorway ||
                    section.Class == RoadClass.Footway || RoadCosts.IsState(section) || RoadNetworkEditor.IsLandmarkDeck(em, segment))
                {
                    kept++;
                    continue;
                }

                float target = limit > 0f ? limit : UsualLimit(section);
                if (target > 0f && !RoadSpeedSteps.Same(target, section.SpeedLimit))
                {
                    changes.Add((segment, target));
                }
            }
        }

        /// <summary>A road's usual limit, m/s: its preset's under the ruleset, else its kind's.</summary>
        static float UsualLimit(CrossSection section)
        {
            CrossSection preset = string.IsNullOrEmpty(section.Id) ? null : RoadPresets.Get(section.Id);
            if (preset != null) return preset.SpeedLimit;
            int kmh = RoadSpeedRules.BuiltInLimitKmh(section.Class);
            return kmh <= 0 ? 0f : RoadSpeedRules.Current?.LimitFor(section.Class, kmh / 3.6f) ?? kmh / 3.6f;
        }
    }

    /// <summary>
    /// Builds a roundabout at a point: on the junction there, on the road there, or
    /// on open ground. Roads that reach the ring are cut and join it. The ring's
    /// ground is graded like any road, priced in the command's context.
    /// The ring is priced and paid like road by its owner; building one that takes
    /// in or becomes a state road is the central government's. One that would
    /// destroy another level's line under the roads it takes in (issue #818) is
    /// refused unless done as the state (<see cref="AsState"/>) or in the editor.
    /// Inside a roundabout the game built it redesigns that one in place (issue #737):
    /// the new ring is paid, and the old one given back or taken down as a demolition is.
    /// Addressed by position so replays do not depend on entity ids.
    /// </summary>
    public sealed class BuildRoundaboutCommand : ISimCommand, IWorldGovernedCommand, IMultiGovernedCommand, IIssuedCommand, IValidatedCommand
    {
        /// <summary>Done as the state: needs <c>state.grid</c> when a line of the state's would go.</summary>
        public bool AsState { get; set; }

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            yield return PermissionIn(em);
            if (AsState && Context != TerraformContext.ScenarioEditor && RoadNetworkEditor.PlanRoundabout(em, Point, Size, Depth).StateLineRefusal != null)
            {
                yield return Permissions.StateGrid;
            }
        }

        public readonly float3 Point;
        public readonly RoundaboutSize Size;

        /// <summary>Metres under the surface for a ring below ground (#1679), on a tunnel at about that depth or anew; 0 to go by the road or junction there.</summary>
        public readonly float Depth;

        /// <summary>The deepest a ring may be asked for, metres.</summary>
        public const float MaxDepth = 1000f;

        public string Validate() => CommandLimits.Range("Depth", Depth, 0f, MaxDepth);
        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        public bool Built { get; private set; }

        /// <summary>What was planned, and why it was refused if it was.</summary>
        public RoundaboutPlan Plan { get; private set; }

        public TerraformResult Grading { get; private set; }

        /// <summary>What the ring cost its owner (paving and supplements), in cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>What the ring it took the place of gave its owner back (positive) or cost to take down (negative), in cents (issue #737).</summary>
        public long OldRingCents { get; private set; }

        /// <summary>Why it was not built, in English, or null.</summary>
        public string Reason { get; private set; }

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Built by the state for a request it granted (issue #829): the state pays, whoever the ring's owner. Never sent.</summary>
        [Net.NotSent] public bool StatePays { get; set; }

        public string PermissionIn(EntityManager em) =>
            RoadNetworkEditor.PlanRoundabout(em, Point, Size, Depth).StateRoad ? Permissions.StateRoads : Permissions.RoadsBuild;

        public BuildRoundaboutCommand(float3 point, RoundaboutSize size) : this(point, size, GameSession.TerraformContext)
        {
        }

        /// <summary>
        /// The ring's price shared over its segments by length, the last taking
        /// what rounding leaves, so a demolition refunds what was paid (issue #543).
        /// </summary>
        static void RecordRingPaid(EntityManager em, RoundaboutPlan plan, long cents)
        {
            double total = 0;
            foreach (Entity s in plan.RingSegments)
            {
                if (em.Exists(s) && em.HasComponent<RoadSegment>(s)) total += em.GetComponentData<RoadSegment>(s).Length;
            }

            long left = cents;
            for (int i = 0; i < plan.RingSegments.Count; i++)
            {
                Entity s = plan.RingSegments[i];
                if (!em.Exists(s) || !em.HasComponent<RoadSegment>(s)) continue;
                long share = i == plan.RingSegments.Count - 1 || total <= 0 ? left
                    : (long)math.round(cents * (em.GetComponentData<RoadSegment>(s).Length / total));
                share = math.min(share, left);
                RoadCharges.RecordPaid(em, s, share);
                left -= share;
            }
        }

        public BuildRoundaboutCommand(float3 point, RoundaboutSize size, TerraformContext context, float depth = 0f)
        {
            Depth = depth;
            Point = point;
            Size = size;
            Context = context;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Plan = RoadNetworkEditor.PlanRoundabout(entityManager, Point, Size, Depth);
            if (!Plan.Valid)
            {
                Reason = JunctionArms.RoundaboutProblem(Plan);   // issue #632
                return;
            }

            if (Context != TerraformContext.ScenarioEditor && !AsState && Plan.StateLineRefusal != null)
            {
                Reason = Plan.StateLineRefusal;   // issue #818
                return;
            }

            using Simulation.Zoning.WoodlandWorks.StatePaying felling = Simulation.Zoning.WoodlandWorks.PaidByState(StatePays);   // #1823
            TransportOwner owner = StatePays ? TransportOwner.State : RoadCosts.OwnerOf(Plan.Ring);
            long cents = Context == TerraformContext.ScenarioEditor ? 0 : Plan.Construction.Total + Plan.TunnelCents;

            // The whole bill (issue #886): the ring's earthworks are paid after it is built, so they are checked with it.
            long bill = owner == TransportOwner.Municipal ? RoadBills.RoundaboutCents(Plan, Context) : cents;

            if (!RoadCharges.CanAfford(owner, bill))
            {
                Reason = RoadCharges.Refuse(entityManager, Issuer, Translations.Mark("The city cannot afford this roundabout."));
                return;
            }

            Built = RoadNetworkEditor.BuildRoundabout(entityManager, Point, Size, Depth, Context, out RoundaboutPlan plan, out TerraformResult grading);
            if (!Built)
            {
                return;
            }

            Plan = plan;
            Grading = grading;
            CostCents = cents;
            RecordRingPaid(entityManager, plan, StatePays ? 0 : cents); // the state's money is not the city's to get back
            RoadCharges.Pay(owner, cents, null, RoadCharges.SiteAt(Point));
            RoadCharges.PayGrading(owner, grading.Cost);
            if (plan.Replaces != null && Context != TerraformContext.ScenarioEditor && !StatePays)
            {
                OldRingCents = plan.OldRingCents;
                RoadCharges.Pay(RoadCosts.OwnerOf(plan.Replaces.Section), -OldRingCents, plan.Replaces.Section);
            }

            if (plan.SettingsDropped)   // #1653
            {
                Core.Notifications.NotificationFeed.Post(RulesCommandUtil.CalendarMs(entityManager), Core.Notifications.NotificationArea.Transport, Core.Notifications.Importance.Info,
                    // TRANSLATORS: A notification: a roundabout was rebuilt with another design, and some of what the player had set at its old junctions (crossings, lane connections, turn bans, signal stages) was dropped
                    new Core.Politics.LocalText("Some junction settings did not fit the new roundabout"), location: plan.Centre, source: "roundabout");
            }
        }
    }

    /// <summary>
    /// Removes the road segment nearest to a point. Addressed by position so
    /// replays do not depend on entity ids. The owner gets back what it paid
    /// for the road (issue #543: nothing for a road built free) if it was
    /// built within the ruleset's refund days, and otherwise
    /// pays for the demolition (<see cref="RoadCostRules.DemolitionCents"/>);
    /// free in the scenario editor. State roads are the central government's.
    /// A road with another level's line buried under it (issue #818) is removed
    /// only as the state (<see cref="AsState"/>, with <c>state.grid</c>) or in
    /// the editor.
    /// </summary>
    public sealed class BulldozeRoadCommand : ISimCommand, IWorldGovernedCommand, IMultiGovernedCommand
    {
        /// <summary>Done as the state: needs <c>state.grid</c> when a line of the state's would go with the road.</summary>
        public bool AsState { get; set; }

        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            yield return PermissionIn(em);
            if (!AsState || Editor) yield break;
            Entity segment = RoadNetworkEditor.FindSegment(em, Point, Radius, out _);
            if (segment != Entity.Null &&
                OpenSquare.Simulation.Utilities.UtilityEditor.RoadRemovalRefusal(SegmentCrossSection.Read(em, segment)) != null)
            {
                yield return Permissions.StateGrid;
            }
        }

        public readonly float3 Point;
        public readonly float Radius;

        public bool Removed { get; private set; }

        /// <summary>The landmark whose deck the road is (issue #591), when it was refused: remove the landmark instead; null otherwise.</summary>
        public string RefusedLandmark { get; private set; }

        /// <summary>A bridge that is taken down over some days (#1765): its road goes when the works end. 0 when it went at once.</summary>
        public int WorksDays { get; private set; }

        /// <summary>Why nothing was removed (translatable), or null.</summary>
        public string Reason { get; private set; }

        /// <summary>Money back to the owner (positive) or the demolition's price (negative), in cents.</summary>
        public long RefundCents { get; private set; }

        /// <summary>True in the scenario editor, where removing roads is free.</summary>
        [Net.RulesOnly] public readonly bool Editor = GameSession.IsScenarioEditor;

        public string PermissionIn(EntityManager em) => RoadCharges.PermissionAt(em, Point, Radius, Permissions.RoadsDemolish);

        public BulldozeRoadCommand(float3 point, float radius = RoadSpec.HalfWidth)
        {
            Point = point;
            Radius = radius;
        }

        /// <summary>
        /// What bulldozing this road would give back (positive) or cost (negative), in cents, as <see cref="Apply"/> will work it out:
        /// for the label by the cursor (issue #463). Nothing in the scenario editor.
        /// </summary>
        public static long PreviewRefundCents(EntityManager entityManager, Entity segment) => PreviewRefundCents(entityManager, segment, out _);

        /// <summary>As <see cref="PreviewRefundCents(EntityManager, Entity)"/>, with the days its bridge is closed while it is taken down; 0 when it goes at once (#1765).</summary>
        public static long PreviewRefundCents(EntityManager entityManager, Entity segment, out int bridgeDays)
        {
            bridgeDays = 0;
            if (GameSession.IsScenarioEditor || segment == Entity.Null || !entityManager.Exists(segment) || !entityManager.HasComponent<RoadSegment>(segment)) return 0;
            CrossSection section = SegmentCrossSection.Read(entityManager, segment);
            long price = RoadCosts.Build(section, entityManager.GetComponentData<RoadSegment>(segment).Length).Total;
            long refund = RoadCostRules.Current.DemolitionCents(price, RoadCharges.AgeMs(entityManager, segment), RoadCharges.PaidCents(entityManager, segment));
            refund -= RoadCharges.BridgeRemoval(entityManager, segment, out int days); // #1765
            RoadWorksSystem.Schedule(entityManager, TerraformContext.Game, days, out _, out bridgeDays);
            if (entityManager.HasComponent<Core.Saving.PersistentId>(segment))
            {
                refund += OpenSquare.Simulation.Utilities.WaterworksSession.RoadWallDemolitionCents(
                    entityManager.GetComponentData<Core.Saving.PersistentId>(segment).Value, WaterworksCommandRules.NowMs(entityManager));
            }

            return refund;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity segment = RoadNetworkEditor.FindSegment(entityManager, Point, Radius, out _);
            if (segment == Entity.Null)
            {
                Reason = Translations.Mark("There is no road there.");
                return;
            }

            // A landmark's own deck (#591) goes only with the landmark.
            if (RoadNetworkEditor.IsLandmarkDeck(entityManager, segment))
            {
                RefusedLandmark = RoadNetworkEditor.LandmarkNameOf(entityManager, segment);
                // TRANSLATORS: A text in the bulldoze road command. {0} is the refused landmark
                Reason = Translations.T("Part of {0}: remove the landmark to remove its road.", RefusedLandmark);
                return;
            }

            CrossSection section = SegmentCrossSection.Read(entityManager, segment);
            if (!Editor && !AsState && OpenSquare.Simulation.Utilities.UtilityEditor.RoadRemovalRefusal(section) is string states)
            {
                Reason = states;
                return;
            }

            // Track beside a drawn platform (#1388, A8): remove the platform first.
            if ((OpenSquare.Simulation.Stations.PlatformGuard.RemovalRefusal(entityManager, segment) ??
                 OpenSquare.Simulation.Freight.FreightGuard.RemovalRefusal(entityManager, segment)) is string platform) // #1363: or beside a loading place
            {
                Reason = platform;
                return;
            }

            // The structure under another deck, and a bridge that is being taken down already (#1765).
            if (BridgeOperations.RemovalRefusal(entityManager, segment) is string carries)
            {
                Reason = carries;
                return;
            }

            long price = RoadCosts.Build(section, entityManager.GetComponentData<RoadSegment>(segment).Length).Total;
            long refund = Editor ? 0 : RoadCostRules.Current.DemolitionCents(price, RoadCharges.AgeMs(entityManager, segment), RoadCharges.PaidCents(entityManager, segment));

            // Its retaining walls (#571) come down with it, by the same rules.
            if (!Editor && entityManager.HasComponent<Core.Saving.PersistentId>(segment))
            {
                refund += OpenSquare.Simulation.Utilities.WaterworksSession.RoadWallDemolitionCents(
                    entityManager.GetComponentData<Core.Saving.PersistentId>(segment).Value, WaterworksCommandRules.NowMs(entityManager));
            }

            // A bridge past its days of refund is taken down by works, priced and timed by its deck (#1765).
            int days = 0;
            long bridge = Editor ? 0 : RoadCharges.BridgeRemoval(entityManager, segment, out days);
            refund -= bridge;
            if (bridge > 0 && refund < 0 && !RoadCharges.CanAfford(RoadCosts.OwnerOf(section), -refund))
            {
                Reason = Translations.Mark("The city cannot afford to take this bridge down.");
                return;
            }

            if (BridgeOperations.StartDemolition(entityManager, segment, days)) WorksDays = days;
            else Removed = RoadNetworkEditor.Bulldoze(entityManager, Point, Radius);
            if (Removed || WorksDays > 0)
            {
                RefundCents = refund;
                RoadCharges.Pay(RoadCosts.OwnerOf(section), -refund, section);
            }
        }
    }

    /// <summary>
    /// Builds a grid of streets (issue #686): the grid tool's rectangle of
    /// blocks (<see cref="StreetGrid"/>), each street built, priced and paid
    /// like one drawn with the road tool (<see cref="BuildRoadCommand"/>),
    /// following the ground. The streets round the rectangle may be another
    /// road. The whole grid is refused when the city cannot pay for its roads;
    /// a street that cannot be built where it runs (water, off the map) is
    /// left out, with <see cref="Reason"/> saying how many.
    ///
    /// The short constructor makes the test city of the console, the developer
    /// switches and benchmarks: a square grid of the default road, free. That
    /// is never sent: a player's copy is always priced.
    /// </summary>
    public sealed class BuildRoadGridCommand : ISimCommand, IValidatedCommand, IIssuedCommand, IMultiGovernedCommand
    {
        /// <summary>The most blocks a side.</summary>
        public const int MaxBlocks = StreetGrid.MaxBlocks;

        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.First(CommandLimits.Range("Blocks", Blocks, 1, MaxBlocks),
            CommandLimits.Range("Rows", Rows, 1, MaxBlocks),
            CommandLimits.Range("BlockSize", BlockSize, StreetGrid.MinBlockSize, StreetGrid.MaxBlockSize),
            CommandLimits.Range("BlockDepth", BlockDepth, StreetGrid.MinBlockSize, StreetGrid.MaxBlockSize),
            CommandLimits.Range("Angle", Angle, -2f * math.PI, 2f * math.PI));

        public readonly float3 Centre;

        /// <summary>Blocks along the first side.</summary>
        public readonly int Blocks;

        /// <summary>Blocks across.</summary>
        public readonly int Rows;

        /// <summary>A block's length along the first side, metres.</summary>
        public readonly float BlockSize;

        /// <summary>A block's depth across, metres (issue #828: oblong blocks); equal to <see cref="BlockSize"/> for square ones.</summary>
        public readonly float BlockDepth;

        /// <summary>Radians from the map's +x towards +z of the first side.</summary>
        public readonly float Angle;

        /// <summary>The streets' cross-section, or null for the default preset.</summary>
        public readonly CrossSection Section;

        /// <summary>The cross-section of the four streets round the grid, or null for <see cref="Section"/>.</summary>
        public readonly CrossSection EdgeSection;

        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        /// <summary>The free test city (see the class); a decoded command never is one.</summary>
        [Net.RulesOnly] public readonly bool TestCity;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Built by the state for a request it granted (issue #828): the state pays for every street. Never sent.</summary>
        [Net.NotSent] public bool StatePays { get; set; }

        public int SegmentsCreated { get; private set; }

        /// <summary>Streets of the grid that could not be built.</summary>
        public int StreetsRefused { get; private set; }

        /// <summary>What the roads cost their owners, cents; and their bridges and walls on top (#1765).</summary>
        public long CostCents { get; private set; }
        public long StructureCents { get; private set; }

        /// <summary>Why it was not built, or not all of it (translatable or translated), or null.</summary>
        public string Reason { get; private set; }

        /// <summary>Points on each new segment of its streets, for undo (issue #484); empty for the free test city.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        /// <summary>Where it split an older road, for undo to join it again (#1604).</summary>
        public float3[] UndoSplits { get; private set; } = System.Array.Empty<float3>();

        public BuildRoadGridCommand(float3 centre, int blocks, float blockSize)
        {
            Centre = centre;
            Blocks = blocks;
            Rows = blocks;
            BlockSize = blockSize;
            BlockDepth = blockSize;
            Context = TerraformContext.ScenarioEditor;
            TestCity = true;
        }

        public BuildRoadGridCommand(in StreetGrid grid, CrossSection section, CrossSection edgeSection = null)
            : this(grid, section, edgeSection, GameSession.TerraformContext)
        {
        }

        public BuildRoadGridCommand(in StreetGrid grid, CrossSection section, CrossSection edgeSection, TerraformContext context)
        {
            Centre = new float3(grid.CentreX, 0f, grid.CentreZ);
            Blocks = grid.Columns;
            Rows = grid.Rows;
            BlockSize = grid.BlockSize;
            BlockDepth = grid.BlockDepth;
            Angle = grid.Angle;
            Section = section?.Clone();
            EdgeSection = edgeSection?.Clone();
            Context = context;
        }

        public StreetGrid Grid => new StreetGrid(Centre.x, Centre.z, Angle, Blocks, Rows, BlockSize, BlockDepth);

        /// <summary>A street of a grid as the curve to build, at height <paramref name="y"/>.</summary>
        public static Bezier3 CurveOf(in StreetGrid.Street street, float y = 0f) =>
            Bezier3.Line(new float3(street.X0, y, street.Z0), new float3(street.X1, y, street.Z1));

        /// <summary>The state's roads need the state's permission, as drawn one by one.</summary>
        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            string inner = RoadCosts.PermissionFor(Section ?? RoadNetworkEditor.DefaultCrossSection(), Permissions.RoadsBuild);
            yield return inner;
            if (EdgeSection != null)
            {
                string edge = RoadCosts.PermissionFor(EdgeSection, Permissions.RoadsBuild);
                if (edge != inner) yield return edge;
            }
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            List<StreetGrid.Street> streets = Grid.Streets();
            if (TestCity)
            {
                foreach (StreetGrid.Street street in streets)
                {
                    SegmentsCreated += RoadNetworkEditor.BuildRoad(entityManager, CurveOf(street, Centre.y));
                }

                return;
            }

            CrossSection inner = Section ?? RoadNetworkEditor.DefaultCrossSection();
            CrossSection outer = EdgeSection ?? inner;
            if (Context != TerraformContext.ScenarioEditor && !StatePays)
            {
                // The whole grid's bill, as the tool shows it (issue #886): each street's road, earthworks, bridges
                // and tunnels, so that half of one is never built for want of money. Streets that cannot be built
                // there are left out, and cost nothing.
                var wood = new List<Core.Forestry.ForestStands.Felling>();
                long municipal = RoadBills.GridCents(entityManager, Grid, Section, EdgeSection, Context, wood);
                if (FellingPermit.Refuse(Issuer, wood.ToArray()) is string permit)   // the whole grid is one work (#1823)
                {
                    Reason = permit;
                    return;
                }

                if (!RoadCharges.CanAfford(TransportOwner.Municipal, municipal))
                {
                    Reason = RoadCharges.Refuse(entityManager, Issuer, Translations.Mark("The city cannot afford this grid."));
                    return;
                }
            }

            var undoPoints = new List<float3>();
            var undoSplits = new List<float3>();
            foreach (StreetGrid.Street street in streets)
            {
                var road = new BuildRoadCommand(CurveOf(street), Context, street.Edge ? outer : inner) { Issuer = Issuer, StatePays = StatePays, KeepWhole = true };
                road.Apply(entityManager, tick);
                SegmentsCreated += road.SegmentsCreated;
                CostCents += road.CostCents;
                StructureCents += road.StructureCents;
                undoPoints.AddRange(road.UndoPoints);
                undoSplits.AddRange(road.UndoSplits);
                if (road.SegmentsCreated == 0) StreetsRefused++;
            }

            UndoPoints = undoPoints.ToArray();
            UndoSplits = undoSplits.ToArray();

            if (StreetsRefused > 0)
            {
                Reason = SegmentsCreated == 0
                    ? Translations.Mark("None of the grid's streets can be built there.")
                    // TRANSLATORS: A text in the build road grid command. {0} is the streets refused; {1} is the count
                    : Translations.T("{0} of the grid's {1} streets could not be built there.", StreetsRefused, streets.Count);
            }
        }
    }
}
