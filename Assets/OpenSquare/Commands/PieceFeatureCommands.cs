using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Adds a feature to stretches of road or track, or takes it away (issue
    /// #435), from a piece's card: street lamps along it, noise walls along both edges, or a pipe,
    /// cable or duct in the trench under it (<see cref="RoadSupplements"/>,
    /// the road tool's own supplements). Each stretch is aimed at by its middle
    /// (<see cref="Points"/>): one piece, its run, or a stretch the player
    /// dragged along. Lamps and noise walls are rebuilt like any change of
    /// cross-section (<see cref="SetCrossSectionCommand"/>, the owner pays);
    /// a line under it is laid like <see cref="LayRoadUtilityCommand"/>, the
    /// utility's operator paying for the line, and the state's lines are the
    /// state's. A stretch that has it already, or where it is refused, is
    /// left as it is; <see cref="Reason"/> tells the first refusal.
    /// </summary>
    public sealed class SetPieceFeatureCommand : ISimCommand, IWorldGovernedCommand, IMultiGovernedCommand, IIssuedCommand, IValidatedCommand, Core.Notifications.ICommandOutcome
    {
        public readonly float3[] Points;
        public readonly RoadSupplement Feature;
        public readonly bool On;
        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        /// <summary>Done as the state (see <see cref="SetCrossSectionCommand.AsState"/>).</summary>
        public bool AsState { get; set; }

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Stretches changed.</summary>
        public int Changed { get; private set; }

        public long CostCents { get; private set; }
        public string Reason { get; private set; }

        public bool DidSomething => Changed > 0;

        /// <summary>What it rebuilt, stretch by stretch, for its undo (<see cref="NetworkEditUndo"/>).</summary>
        [Net.NotSent] public List<SectionEdit> Edits { get; private set; } = new List<SectionEdit>();

        public SetPieceFeatureCommand(float3[] points, RoadSupplement feature, bool on) : this(points, feature, on, GameSession.TerraformContext)
        {
        }

        public SetPieceFeatureCommand(float3[] points, RoadSupplement feature, bool on, TerraformContext context)
        {
            Points = points ?? System.Array.Empty<float3>();
            Feature = feature;
            On = on;
            Context = context;
        }

        /// <summary>The features a piece's card offers: street lighting, noise walls and the lines under a road, as the road tool's supplements.</summary>
        public static bool Offered(RoadSupplement feature) =>
            feature == RoadSupplement.StreetLights || feature == RoadSupplement.NoiseWalls || RoadSupplements.Module(feature).kind != UtilityKind.None;

        public string Validate() => CommandLimits.First(
            CommandLimits.Count("Points", Points, NetworkRuns.MaxPieces, nullable: false),
            Offered(Feature) ? null : $"{Feature} is not a feature of a piece");

        bool Free => Context == TerraformContext.ScenarioEditor;

        bool Line => RoadSupplements.Module(Feature).kind != UtilityKind.None;

        public string PermissionIn(EntityManager em)
        {
            foreach (string permission in PermissionsIn(em)) return permission;
            return Permissions.RoadsBuild;
        }

        /// <summary>Noise walls: the road's or railway's own permission at each stretch. A line: the utilities', or <c>state.grid</c> for one of the state's.</summary>
        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            var seen = new List<string>();
            foreach (float3 p in Points ?? System.Array.Empty<float3>())
            {
                string permission = Line ? LinePermission(em, p) : RoadCharges.PermissionAt(em, p, RoadSpec.SnapRadius, Permissions.RoadsBuild);
                if (!seen.Contains(permission)) seen.Add(permission);
            }

            if (seen.Count == 0) seen.Add(Line ? Permissions.UtilitiesBuild : Permissions.RoadsBuild);
            return seen;
        }

        string LinePermission(EntityManager em, float3 p)
        {
            (UtilityKind kind, ushort rating) = RoadSupplements.Module(Feature);
            foreach (LineType type in UtilityEditor.RoadModuleTypes(em, p, kind, rating, On))
            {
                if (Transmission.IsStateWork(UtilityRules.Current, AsState, Free, type)) return Permissions.StateGrid;
            }

            return Permissions.UtilitiesBuild;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Edits = new List<SectionEdit>();
            if (Validate() != null) return;
            var done = new HashSet<Entity>();
            foreach (float3 p in Points)
            {
                Entity segment = RoadNetworkEditor.FindSegment(entityManager, p, RoadSpec.SnapRadius, out _);
                if (segment == Entity.Null)
                {
                    Reason ??= Translations.Mark("There is no road there.");
                    continue;
                }

                if (!done.Add(segment)) continue;
                CrossSection was = SegmentCrossSection.Read(entityManager, segment);
                if (RoadSupplements.Has(was, Feature) == On || !RoadSupplements.AppliesTo(was, Feature)) continue;
                if (Line) LayLine(entityManager, segment, p, was);
                else Rebuild(entityManager, tick, p, was);
            }

            if (Changed == 0 && Reason == null)
            {
                Reason = Translations.Mark("It has that already.");
            }
        }

        // Noise walls and street lamps are the road's own: its cross-section changes, paid as road work.
        void Rebuild(EntityManager em, ulong tick, float3 p, CrossSection was)
        {
            var rebuild = new SetCrossSectionCommand(p, RoadSupplements.Apply(was, Feature, On), Context) { AsState = AsState, Issuer = Issuer };
            rebuild.Apply(em, tick);
            if (!rebuild.Applied)
            {
                Reason ??= rebuild.Reason;
                return;
            }

            Changed++;
            CostCents += rebuild.CostCents;
            Entity after = RoadNetworkEditor.FindSegment(em, p, RoadSpec.SnapRadius, out _);
            Edits.Add(new SectionEdit(p, was, after != Entity.Null ? SegmentCrossSection.Read(em, after) : rebuild.Section, rebuild.CostCents, 0));
        }

        void LayLine(EntityManager em, Entity segment, float3 p, CrossSection was)
        {
            (UtilityKind kind, ushort rating) = RoadSupplements.Module(Feature);
            if (UtilityEditor.CheckRoadModule(em, p, kind, rating, On, Free, AsState) is string refusal)
            {
                Reason ??= refusal;
                return;
            }

            LineType type = UtilityCatalog.ForModule(kind, rating);
            bool free = Free || Transmission.IsStateWork(UtilityRules.Current, AsState, Free, type);
            RoadSegment road = em.GetComponentData<RoadSegment>(segment);
            long cost = On ? UtilityEditor.LineCostCents(type, road.Curve, road.Length) : 0;
            if (PlaceUtilityFacilityCommand.CannotAfford(em, type.Layer, cost, free) is string poor)
            {
                Reason ??= poor;
                return;
            }

            CrossSection becomes = RoadSupplements.Apply(was, Feature, On);
            if (!RoadNetworkEditor.SetCrossSection(em, segment, becomes, Context, out _))
            {
                Reason ??= Translations.Mark("This cross-section is not valid.");
                return;
            }

            // The utility networks solve again with the line under the road, as after the utility tool.
            Entity networks = UtilityEditor.GetOrCreateNetworks(em);
            UtilityNetworks n = em.GetComponentData<UtilityNetworks>(networks);
            n.Version++;
            em.SetComponentData(networks, n);

            long paid = PlaceUtilityFacilityCommand.Charge(em, type.Layer, cost, free, RoadCharges.SiteAt(p));
            Changed++;
            CostCents += paid;
            Edits.Add(new SectionEdit(p, was, SegmentCrossSection.Read(em, segment), 0, paid));
        }
    }
}

namespace OpenSquare.Commands
{
    /// <summary>
    /// Sets the street lamps of stretches of road (issue #1146): the whole way, none, or automatic
    /// (lit through towns, near junctions and in tunnels; <see cref="LampCoverage"/>). Each stretch is
    /// aimed at by its middle (<see cref="Points"/>), as <see cref="SetPieceFeatureCommand"/>: one
    /// piece, its run, or a stretch the player dragged along. The road is rebuilt like any change of
    /// cross-section (<see cref="SetCrossSectionCommand"/>, the road's owner deciding); changing lamps
    /// is no road work, so it costs nothing. A stretch already so, or not a road, is left as it is;
    /// <see cref="Reason"/> tells the first refusal. Undone within the undo minute (<see cref="NetworkEditUndo"/>).
    /// </summary>
    public sealed class SetLampChoiceCommand : ISimCommand, IWorldGovernedCommand, IMultiGovernedCommand, IIssuedCommand, IValidatedCommand, Core.Notifications.ICommandOutcome
    {
        public readonly float3[] Points;
        public readonly LampChoice Lamps;
        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        /// <summary>Done as the state (see <see cref="SetCrossSectionCommand.AsState"/>).</summary>
        public bool AsState { get; set; }

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Stretches changed.</summary>
        public int Changed { get; private set; }

        public string Reason { get; private set; }

        public bool DidSomething => Changed > 0;

        /// <summary>What it rebuilt, stretch by stretch, for its undo (<see cref="NetworkEditUndo"/>).</summary>
        [Net.NotSent] public List<SectionEdit> Edits { get; private set; } = new List<SectionEdit>();

        public SetLampChoiceCommand(float3[] points, LampChoice lamps) : this(points, lamps, GameSession.TerraformContext)
        {
        }

        public SetLampChoiceCommand(float3[] points, LampChoice lamps, TerraformContext context)
        {
            Points = points ?? System.Array.Empty<float3>();
            Lamps = lamps;
            Context = context;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Count("Points", Points, NetworkRuns.MaxPieces, nullable: false),
            Lamps <= LampChoice.Auto ? null : $"{Lamps} is not a choice of street lamps");

        public string PermissionIn(EntityManager em)
        {
            foreach (string permission in PermissionsIn(em)) return permission;
            return Permissions.RoadsBuild;
        }

        /// <summary>The road's own permission at each stretch: the state's roads need the state's.</summary>
        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            var seen = new List<string>();
            foreach (float3 p in Points ?? System.Array.Empty<float3>())
            {
                string permission = RoadCharges.PermissionAt(em, p, RoadSpec.SnapRadius, Permissions.RoadsBuild);
                if (!seen.Contains(permission)) seen.Add(permission);
            }

            if (seen.Count == 0) seen.Add(Permissions.RoadsBuild);
            return seen;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Edits = new List<SectionEdit>();
            if (Validate() != null) return;
            var done = new HashSet<Entity>();
            foreach (float3 p in Points)
            {
                Entity segment = RoadNetworkEditor.FindSegment(entityManager, p, RoadSpec.SnapRadius, out _);
                if (segment == Entity.Null)
                {
                    Reason ??= Translations.Mark("There is no road there.");
                    continue;
                }

                if (!done.Add(segment)) continue;
                CrossSection was = SegmentCrossSection.Read(entityManager, segment);
                if (was.Lamps == Lamps || !RoadSupplements.AppliesTo(was, RoadSupplement.StreetLights)) continue;
                var rebuild = new SetCrossSectionCommand(p, was.WithLamps(Lamps), Context) { AsState = AsState, Issuer = Issuer };
                rebuild.Apply(entityManager, tick);
                if (!rebuild.Applied)
                {
                    Reason ??= rebuild.Reason;
                    continue;
                }

                Changed++;
                Entity after = RoadNetworkEditor.FindSegment(entityManager, p, RoadSpec.SnapRadius, out _);
                Edits.Add(new SectionEdit(p, was, after != Entity.Null ? SegmentCrossSection.Read(entityManager, after) : rebuild.Section, rebuild.CostCents, 0));
            }

            if (Changed == 0 && Reason == null)
            {
                Reason = Translations.Mark("It has that already.");
            }
        }
    }

    /// <summary>
    /// Gives every road of the city the street lamps its kind gets today (issue #1146, <see cref="LampRules"/>):
    /// the one-click change for a city saved before roads had automatic lamps, where every road is lit
    /// the whole way. Roads whose lamps differ from their kind's default change; nothing else does, and
    /// it costs nothing (lamps are no road work). It writes the choice onto each road at once, with no
    /// rebuild, and the views and the simulation's street lighting follow from the network's new version.
    /// </summary>
    public sealed class ApplyLampDefaultsCommand : ISimCommand, IWorldGovernedCommand
    {
        [Net.RulesOnly(TerraformContext.Game)] public readonly TerraformContext Context;

        /// <summary>Roads changed.</summary>
        public int Changed { get; private set; }

        public string Reason { get; private set; }

        public ApplyLampDefaultsCommand() : this(GameSession.TerraformContext)
        {
        }

        public ApplyLampDefaultsCommand(TerraformContext context)
        {
            Context = context;
        }

        public string PermissionIn(EntityManager em) => Permissions.RoadsBuild;

        /// <summary>How many roads have lamps other than their kind's default: what the command would change.</summary>
        public static int Differing(EntityManager em)
        {
            int count = 0;
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadCrossSectionInfo>());
            using Unity.Collections.NativeArray<Entity> entities = q.ToEntityArray(Unity.Collections.Allocator.Temp);
            foreach (Entity e in entities)
            {
                if (Wants(em, e, out _)) count++;
            }

            return count;
        }

        /// <summary>Whether a road's lamps differ from its kind's default, and that default.</summary>
        static bool Wants(EntityManager em, Entity segment, out LampChoice lamps)
        {
            lamps = LampChoice.Lit;
            if (RoadNetworkEditor.IsLandmarkDeck(em, segment)) return false;
            CrossSection section = SegmentCrossSection.Read(em, segment);
            if (section == null || !RoadSupplements.AppliesTo(section, RoadSupplement.StreetLights)) return false;
            lamps = LampRules.DefaultFor(section.Class);
            return section.Lamps != lamps;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            using (EntityQuery q = entityManager.CreateEntityQuery(ComponentType.ReadOnly<RoadSegment>(), ComponentType.ReadOnly<RoadCrossSectionInfo>()))
            using (Unity.Collections.NativeArray<Entity> entities = q.ToEntityArray(Unity.Collections.Allocator.Temp))
            {
                foreach (Entity segment in entities)
                {
                    if (!Wants(entityManager, segment, out LampChoice lamps)) continue;
                    RoadCrossSectionInfo info = entityManager.GetComponentData<RoadCrossSectionInfo>(segment);
                    info.Lamps = lamps;
                    entityManager.SetComponentData(segment, info);
                    Changed++;
                }
            }

            if (Changed == 0)
            {
                Reason = Translations.Mark("Every road has its lamps as its kind's default already.");
                return;
            }

            // A new network version: the lamps drawn and the street lighting the simulation reads follow.
            RoadNetworkEditor.Touch(entityManager, new HashSet<Entity>());
        }
    }
}
