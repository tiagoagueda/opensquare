using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Places a utility facility: a plant, a substation, a reservoir, a pump, or
    /// an outside connection (a request to the national or regional operator,
    /// which builds it). Refused, with <see cref="Reason"/>, where the ruleset
    /// does not let the municipality build that layer, off the map, on another
    /// facility, or away from the water an intake needs. A substation or
    /// line of a power layer the ruleset gives the state (the 150 to 400 kV
    /// grid, issue #249) is built by the state when <see cref="AsState"/>:
    /// that needs <c>state.grid</c> (god mode) and costs the city nothing.
    /// A facility the ruleset lists as a contested project (issue #315, a
    /// coal or nuclear plant, a large sewage works: <see cref="ContestedProjects"/>)
    /// goes to politics first and is built from its approved copy once
    /// enacted; the scenario editor, the state's work and god mode skip it.
    /// </summary>
    public sealed class PlaceUtilityFacilityCommand : ISimCommand, IWorldGovernedCommand, IProposalPayload, IIssuedCommand, IRegionalNetworkCommand, IOwnedCommand
    {
        /// <summary>A facility of a layer the rules give the region (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => UtilityCatalog.Facility(Type) is FacilityType f && RegionalNetworks.IsRegional(f.Layer);

        /// <summary>Its layer's concessionaire while one runs it (issue #1410): a company builds on its own network.</summary>
        public System.Collections.Generic.IReadOnlyList<string> OwnersIn(EntityManager em) =>
            UtilityCatalog.Facility(Type) is FacilityType t ? CommandOwners.UtilityLayer(em, t.Layer) : System.Array.Empty<string>();

        /// <summary>Who issued it (set by ApplyCommandsSystem): its proposal, when it goes to politics, is their party's (issue #546).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly string Type;
        public readonly float3 Position;
        public readonly float Yaw;
        [Net.RulesOnly] public readonly bool Editor;
        [Net.RulesOnly] public readonly long CapacityOverride;

        /// <summary>Politics approved it (the copy carried out once enacted): no consent asked again.</summary>
        [Net.RulesOnly] public readonly bool Approved;

        /// <summary>Politics took it as a contested project: nothing is built until it is approved.</summary>
        public bool Proposed { get; private set; }

        public Entity Placed { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>Where the facility stands as placed, for undo (issue #902); empty when nothing was placed.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        /// <summary>
        /// Asked of the state (issue #249): where the ruleset gives the layer to
        /// the state (<see cref="Transmission.StateBuilds(UtilityRules, FacilityType)"/>),
        /// the state builds and pays, and the issuer needs <c>state.grid</c>.
        /// Without it such work is refused, as the municipality's to build it is not.
        /// </summary>
        public bool AsState { get; set; }

        /// <summary>Whether this is the state's work: asked of the state, on a power or gas layer the ruleset gives it.</summary>
        internal static bool StateWork(bool asState, bool editor, FacilityType type) =>
            Transmission.IsStateWork(UtilityRules.Current, asState, editor, type);

        /// <summary><c>state.grid</c> for the state's grid, <c>state.telecom</c> for its telecom backbone (issue #1413), when asked of the state; else <c>utilities.build</c>.</summary>
        public string PermissionIn(EntityManager em)
        {
            FacilityType type = UtilityCatalog.Facility(Type);
            return StateWork(AsState, Editor, type) ? Transmission.StatePermission(type) : Permissions.UtilitiesBuild;
        }

        public PlaceUtilityFacilityCommand(string type, float3 position, float yaw = 0f, long capacityOverride = 0)
            : this(type, position, yaw, GameSession.IsScenarioEditor, capacityOverride)
        {
        }

        public PlaceUtilityFacilityCommand(string type, float3 position, float yaw, bool editor, long capacityOverride = 0, bool approved = false)
        {
            Type = type;
            Position = position;
            Yaw = yaw;
            Editor = editor;
            CapacityOverride = capacityOverride;
            Approved = approved;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            FacilityType type = UtilityCatalog.Facility(Type);
            if (type != null && type.SolarSite)
            {
                Reason = Translations.Mark("A solar power plant is built by drawing its site.");   // BuildSolarPlantCommand (issue #42)
                return;
            }

            // The year binds the state too (issue #1756).
            if ((Reason = UtilityEditor.NotYet(entityManager, type, Editor)) != null)
            {
                return;
            }

            if (type != null && Core.Terrain.MapSession.HasMap &&
                (Reason = Core.Terrain.Layers.ProtectedAreas.BuildingRefusal(Core.Terrain.MapSession.Current, Position.xz, Core.Terrain.Layers.ProtectedBuilding.Utility, Editor)) != null)
            {
                return;
            }

            // The state's work skips the municipality's checks and budget, like the editor's.
            bool free = Editor || StateWork(AsState, Editor, type);
            Core.Forestry.ForestStands.Felling wood = Simulation.Zoning.WoodlandWorks.OfUtility(type, Position.xz, Yaw); // #1823
            long felling = free ? 0 : WoodCost(entityManager, type, wood);
            if (type != null && (Reason = CannotAfford(entityManager, type.Layer, type.CostCents + felling, free)) != null)
            {
                return;
            }

            // Above a hectare of wood the state's permit comes first (#1823): nothing goes to a vote that could not be built then.
            if (!free && (Reason = FellingRefusal(entityManager, type, wood, Issuer, refuse: true)) != null)
            {
                return;
            }

            // A contested project (issue #315) needs consent first; only a site it could be built on is put to the vote.
            if (type != null && !free && !Approved && !GameSetup.Current.Has(Cheats.GodModeGovernment))
            {
                string project = ContestedProjects.OfUtility(type.Id);
                if (ContestedProjects.Listed(project))
                {
                    if ((Reason = UtilityEditor.CheckFacility(entityManager, type, Position, free)) != null)
                    {
                        return;
                    }

                    int radius = (int)math.max(1_000f, type.Size * 10f);
                    if (!ContestedProjects.Consent(project, () => ContestedProjects.Request(CommandSponsor.Of(this), project, type.Name,
                            type.CostCents, Position.x, Position.z, radius, AsApproved()), out Proposal contested))
                    {
                        Proposed = PoliticsSession.StandsProposed(contested, out string why);
                        Reason = why ?? Translations.Mark("Proposed: a contested project, it is built once it is approved.");
                        return;
                    }
                }
                else if (type.CostCents > 0 && UtilityEditor.OperatorOf(entityManager, type.Layer) != UtilityOperator.Concession &&
                         !PublicWorks.MayorsOwn(type.CostCents, CommandSponsor.Of(this)))
                {
                    // Public works over the mayor's own tier (issue #323): the ruleset's `works` approvals, by what the city pays.
                    if ((Reason = UtilityEditor.CheckFacility(entityManager, type, Position, free)) != null)
                    {
                        return;
                    }

                    if (!PublicWorks.Consent(type.CostCents, CommandSponsor.Of(this), () => PublicWorks.Request(CommandSponsor.Of(this), type.Name, type.CostCents,
                            Position.x, Position.z, (int)math.max(300f, type.Size * 3f), AsApproved()), out Proposal works))
                    {
                        Proposed = PoliticsSession.StandsProposed(works, out string why);
                        Reason = why ?? Translations.Mark("Proposed: public works above the mayor's limit, built once approved.");
                        return;
                    }
                }
            }

            Placed = UtilityEditor.PlaceFacility(entityManager, type, Position, Yaw, free, CapacityOverride, out string reason, out long cost);
            Reason = reason;
            if (Placed != Entity.Null)
            {
                // Whoever pays the fee has the timber: the city, or the state or the concessionaire that builds it.
                Simulation.Zoning.WoodlandWorks.Fell(wood, citySells: felling > 0, felling);
                CostCents = Charge(entityManager, type.Layer, cost, free, new ProjectSite(type.EnglishName, Position.x, Position.z));
                NetworkBuilt.Stamp(entityManager, Placed, CostCents); // its build day and price, for undo (#902)
                UndoPoints = new[] { entityManager.GetComponentData<UtilityFacility>(Placed).Position };
            }
        }

        /// <summary>What felling the wood on a facility's ground costs the city, cents (issue #1823): nothing where a concessionaire builds.</summary>
        public static long WoodCost(EntityManager em, FacilityType type, Core.Forestry.ForestStands.Felling wood) =>
            type == null || wood == null || !wood.Any || UtilityEditor.OperatorOf(em, type.Layer) == UtilityOperator.Concession ? 0 : Simulation.Zoning.WoodlandWorks.FeeCents(wood);

        /// <summary>
        /// Why <paramref name="issuer"/> may not fell the wood on a facility's ground (<see cref="FellingPermit"/>), or null: the
        /// city's own work needs the state's permit above a hectare, a concessionaire has its own. <paramref name="refuse"/>:
        /// for the command that applies.
        /// </summary>
        public static string FellingRefusal(EntityManager em, FacilityType type, Core.Forestry.ForestStands.Felling wood, int issuer, bool refuse = false) =>
            WoodCost(em, type, wood) <= 0 ? null : refuse ? FellingPermit.Refuse(issuer, wood) : FellingPermit.Refusal(issuer, wood);

        /// <summary>The copy politics carries out once it approves the facility.</summary>
        public PlaceUtilityFacilityCommand AsApproved() => new PlaceUtilityFacilityCommand(Type, Position, Yaw, Editor, CapacityOverride, approved: true) { Issuer = Issuer };

        // Kept in saved games while its proposal is open.
        public string PayloadId => "utilities.facility";

        public void WritePayload(System.IO.BinaryWriter o)
        {
            o.Write(Type ?? string.Empty);
            o.Write(Position.x);
            o.Write(Position.y);
            o.Write(Position.z);
            o.Write(Yaw);
            o.Write(Editor);
            o.Write(CapacityOverride);
        }

        [ProposalPayloadReader("utilities.facility")]
        static PlaceUtilityFacilityCommand ReadPayload(System.IO.BinaryReader i)
        {
            string type = i.ReadString();
            var position = new float3(i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
            float yaw = i.ReadSingle();
            bool editor = i.ReadBoolean();
            return new PlaceUtilityFacilityCommand(type, position, yaw, editor, i.ReadInt64(), approved: true);
        }

        /// <summary>
        /// Books a building cost to the city, or to the concessionaire when one
        /// runs the layer. Returns what the city pays. <paramref name="site"/>
        /// says what was built and where, for its opening ceremony (#762).
        /// </summary>
        internal static long Charge(EntityManager em, UtilityLayer layer, long cents, bool editor, ProjectSite site = default)
        {
            if (editor || cents <= 0)
            {
                return 0;
            }

            if (UtilityEditor.OperatorOf(em, layer) == UtilityOperator.Concession)
            {
                GameSession.ConcessionSpent += cents / 100.0;
                // The concessionaire builds it: in its company's own books (issue #1411).
                Simulation.Economy.CompanyBooks.Book(Simulation.Economy.CompanyBooks.OfLayer(layer), Simulation.Economy.CompanyBooks.Month(em), Core.Politics.CompanyMoney.Works, cents);
                return 0;
            }

            GameSession.UtilitySpent += cents / 100.0;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (budget != null)
            {
                budget.Pay("construction:utilities", cents);
                budget.ReportProject(cents, site, ProjectTags.ForUtility(layer));
            }

            return cents;
        }

        /// <summary>Why the city cannot pay for this now (it runs the layer itself and the budget is short), or null.</summary>
        internal static string CannotAfford(EntityManager em, UtilityLayer layer, long cents, bool editor)
        {
            if (editor || cents <= 0)
            {
                return null;
            }

            if (UtilityEditor.OperatorOf(em, layer) == UtilityOperator.Concession)
            {
                // Its concessionaire pays: out of its own cash, played or not (issue #1411).
                return Simulation.Economy.CompanyBooks.CannotAfford(Simulation.Economy.CompanyBooks.OfLayer(layer), cents);
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            return budget == null || budget.CanAfford(cents) ? null : Translations.Mark("The city cannot afford it.");
        }
    }

    /// <summary>
    /// Draws a power line, cable or water main from one point to another. Each
    /// end joins an existing point of the same network within the snap radius
    /// (same voltage for power), or a road junction, or becomes a new pole or
    /// joint. A line of a power layer the ruleset gives the state (150 to
    /// 400 kV, issue #249) is the state's to build when <see cref="AsState"/>,
    /// with <c>state.grid</c>, at no cost to the city.
    /// </summary>
    public sealed class BuildUtilityLineCommand : ISimCommand, IWorldGovernedCommand, IRegionalNetworkCommand, IOwnedCommand
    {
        /// <summary>A line of a layer the rules give the region (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => UtilityCatalog.Line(Type) is LineType l && RegionalNetworks.IsRegional(l.Layer);

        /// <summary>Its layer's concessionaire while one runs it (issue #1410).</summary>
        public System.Collections.Generic.IReadOnlyList<string> OwnersIn(EntityManager em) =>
            UtilityCatalog.Line(Type) is LineType t ? CommandOwners.UtilityLayer(em, t.Layer) : System.Array.Empty<string>();

        public readonly string Type;
        public readonly float3 From;
        public readonly float3 To;
        [Net.RulesOnly] public readonly bool Editor;

        public Entity Built { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>The line's two ends as built, for undo (issue #902); empty when nothing was built.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        /// <summary>Asked of the state (see <see cref="PlaceUtilityFacilityCommand.AsState"/>).</summary>
        public bool AsState { get; set; }

        bool StateWork(LineType type) => Transmission.IsStateWork(UtilityRules.Current, AsState, Editor, type);

        public string PermissionIn(EntityManager em) => StateWork(UtilityCatalog.Line(Type)) ? Permissions.StateGrid : Permissions.UtilitiesBuild;

        public BuildUtilityLineCommand(string type, float3 from, float3 to) : this(type, from, to, GameSession.IsScenarioEditor)
        {
        }

        public BuildUtilityLineCommand(string type, float3 from, float3 to, bool editor)
        {
            Type = type;
            From = from;
            To = to;
            Editor = editor;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            LineType type = UtilityCatalog.Line(Type);
            if ((Reason = UtilityEditor.NotYet(entityManager, type, Editor)) != null)
            {
                return;   // for the state as well (issue #1756)
            }

            bool free = Editor || StateWork(type);
            long estimate = UtilityEditor.LineCostCents(type, From, To);
            if (type != null && (Reason = PlaceUtilityFacilityCommand.CannotAfford(entityManager, type.Layer, estimate, free)) != null)
            {
                return;
            }

            Built = UtilityEditor.BuildLine(entityManager, type, From, To, free, out string reason, out long cost);
            Reason = reason;
            if (Built != Entity.Null)
            {
                CostCents = PlaceUtilityFacilityCommand.Charge(entityManager, type.Layer, cost, free,
                    new ProjectSite(type.EnglishName, (From.x + To.x) * 0.5f, (From.z + To.z) * 0.5f));
                NetworkBuilt.Stamp(entityManager, Built, CostCents); // its build day and price, for undo (#902)
                UtilityLine line = entityManager.GetComponentData<UtilityLine>(Built);
                UndoPoints = new[] { entityManager.GetComponentData<UtilityPoint>(line.A).Position, entityManager.GetComponentData<UtilityPoint>(line.B).Position };
            }
        }
    }

    /// <summary>
    /// Removes the utility facility at a point, or else the line nearest it.
    /// Addressed by position so replays do not depend on entity ids. A line or
    /// facility the municipality may not build (another level's,
    /// <see cref="Transmission.StateOwns(UtilityRules, LineType)"/>) it may not
    /// remove either (issue #818): only the scenario editor, or the state
    /// (<see cref="AsState"/>, with <c>state.grid</c>). Taking out the town's
    /// own facility leaves the state's lines joined to it in place. A facility
    /// under a project concession is bought back first, which is the ruleset's
    /// <c>concession</c> decision like any buying back (issue #1792): the
    /// approved copy names the facility, so nothing put up there since goes.
    /// </summary>
    public sealed class RemoveUtilityCommand : ISimCommand, IWorldGovernedCommand, IOwnedCommand, IProposalPayload, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): its proposal, when it goes to politics, is their party's (issue #546).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Politics approved buying the facility back and removing it (the copy a proposal carries).</summary>
        [Net.RulesOnly] public readonly bool Approved;

        /// <summary>The conceded facility's persistent id the approval was for; 0 for whatever is at <see cref="Point"/>.</summary>
        public readonly ulong Facility;

        /// <summary>Politics took it as a proposal: nothing is removed until it is approved.</summary>
        public bool Proposed { get; private set; }

        /// <summary>The telecom company whose it is (issue #1412), or the concessionaire of what it takes, while one runs its layer (issue #1410).</summary>
        public System.Collections.Generic.IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.UtilityAt(em, Point, Radius);

        public readonly float3 Point;
        public readonly float Radius;
        [Net.RulesOnly] public readonly bool Editor = GameSession.IsScenarioEditor;

        /// <summary>Type id of what was removed, or null.</summary>
        public string Removed { get; private set; }

        /// <summary>Why nothing was removed (translatable), or null.</summary>
        public string Reason { get; private set; }

        /// <summary>Done as the state: needs <c>state.grid</c> when anything of the state's would go.</summary>
        public bool AsState { get; set; }

        /// <summary>What the city paid to buy back the project concession of the facility removed first (M13 wave 2), cents.</summary>
        public long BuyOutCents { get; private set; }

        public string PermissionIn(EntityManager em) =>
            AsState && !Editor && UtilityEditor.RemovalTouchesState(em, Point, Radius, out _) ? Permissions.StateGrid : Permissions.UtilitiesRemove;

        public RemoveUtilityCommand(float3 point, float radius = 8f)
        {
            Point = point;
            Radius = radius;
        }

        RemoveUtilityCommand(float3 point, float radius, ulong facility) : this(point, radius)
        {
            Approved = true;
            Facility = facility;
            Editor = false;
        }

        // Kept in saved games while its proposal is open.
        public string PayloadId => "utilities.remove_conceded";

        public void WritePayload(System.IO.BinaryWriter o)
        {
            o.Write(Point.x);
            o.Write(Point.y);
            o.Write(Point.z);
            o.Write(Radius);
            o.Write(Facility);
            o.Write(AsState);
        }

        [ProposalPayloadReader("utilities.remove_conceded")]
        static RemoveUtilityCommand ReadPayload(System.IO.BinaryReader i)
        {
            var point = new float3(i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
            float radius = i.ReadSingle();
            ulong facility = i.ReadUInt64();
            return new RemoveUtilityCommand(point, radius, facility) { AsState = i.ReadBoolean() };
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Carry(entityManager);
            ConcessionVotes.Tell(entityManager, Issuer, Reason, Proposed, Approved);
        }

        void Carry(EntityManager entityManager)
        {
            if (Approved && ConcessionVotes.FacilityAt(entityManager, Point, Radius) != Facility)
            {
                Reason = Translations.Mark("The facility is no longer there.");
                return;
            }

            Reason = UtilityEditor.CheckRemove(entityManager, Point, Radius, Editor, AsState);
            // A facility under a project concession is bought back first (M13 wave 2): refused when the city cannot pay.
            if (Reason == null) Reason = ProjectRemoval.Refusal(entityManager, Point, Radius, Editor, out _);
            if (Reason == null && ConcessionVotes.Asks(Editor, Approved))
            {
                long price = ConcessionContracts.BuyOutBeforeRemoval(entityManager, Point, Radius, false, out ConcessionContract c);
                if (c.IsProject && !PoliticsSession.Gate(ConcessionRequests.BuyBack(CommandSponsor.Of(this), ConcessionVotes.NameOf(entityManager, c), price,
                        new RemoveUtilityCommand(Point, Radius, c.Facility) { AsState = AsState }, c.Facility), out Proposal answer))
                {
                    Proposed = ConcessionVotes.Answered(entityManager, answer, Issuer, out string said);
                    Reason = said;
                }
            }

            if (Reason == null)
            {
                BuyOutCents = ProjectRemoval.BuyOut(entityManager, Point, Radius, Editor);
                Removed = UtilityEditor.Remove(entityManager, Point, Radius, takeStateLines: Editor || AsState, takeCompanyLines: Editor);
                if (Removed == null)
                {
                    // Nothing there, or a landmark's own pipe or cable bridge, which goes only with the landmark (issue #632).
                    Entity line = UtilityEditor.FindLine(entityManager, Point, Radius);
                    Reason = line != Entity.Null && entityManager.HasComponent<Simulation.Roads.LandmarkUtilityRun>(line)
                        ? Translations.Mark("This line belongs to a landmark: it goes only with the landmark.")
                        : Translations.Mark("There is no utility line or facility there.");
                }
            }
        }
    }

    /// <summary>
    /// Lays (or takes out) a power cable or water main under the road nearest a
    /// point. The road's cross-section gains or loses the module through the
    /// roads' own edit; this command adds what utilities decide: whether the
    /// ruleset and scenario let the municipality build it, and who pays. On a
    /// layer the ruleset gives the state (<see cref="Transmission.StateBuilds(UtilityRules, LineType)"/>:
    /// power and gas) it is the state's work when <see cref="AsState"/>, with
    /// <c>state.grid</c>, at no cost to the city, as for a drawn line. What
    /// already lies under the road is checked too: replacing or taking out the
    /// state's module needs the same, whatever rating is sent.
    /// </summary>
    public sealed class LayRoadUtilityCommand : ISimCommand, IWorldGovernedCommand
    {
        public readonly float3 Point;
        public readonly UtilityKind Kind;
        public readonly ushort Rating;
        public readonly bool Add;
        [Net.RulesOnly] public readonly bool Editor;

        public bool Changed { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>Asked of the state (see <see cref="PlaceUtilityFacilityCommand.AsState"/>).</summary>
        public bool AsState { get; set; }

        bool StateWork(LineType type) => Transmission.IsStateWork(UtilityRules.Current, AsState, Editor, type);

        /// <summary><c>state.grid</c> when asked of the state and anything laid, replaced or taken out is the state's.</summary>
        public string PermissionIn(EntityManager em)
        {
            foreach (LineType type in UtilityEditor.RoadModuleTypes(em, Point, Kind, Rating, Add))
            {
                if (StateWork(type))
                {
                    return Permissions.StateGrid;
                }
            }

            return Permissions.UtilitiesBuild;
        }

        public LayRoadUtilityCommand(float3 point, UtilityKind kind, ushort rating, bool add = true)
        {
            Point = point;
            Kind = kind;
            Rating = rating;
            Add = add;
            Editor = GameSession.IsScenarioEditor;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (UtilityEditor.CheckRoadModule(entityManager, Point, Kind, Rating, Add, Editor, AsState) != null)
            {
                return;
            }

            LineType type = UtilityCatalog.ForModule(Kind, Rating);
            bool free = Editor || StateWork(type);

            Changed = UtilityEditor.SetRoadModule(entityManager, Point, Kind, Rating, Add, GameSession.TerraformContext, out long cost);
            if (Changed)
            {
                CostCents = PlaceUtilityFacilityCommand.Charge(entityManager, type.Layer, cost, free, RoadCharges.SiteAt(Point));
            }
        }
    }

    /// <summary>
    /// Runs a municipal utility layer directly or hands it to a concessionaire,
    /// as the ruleset allows. Handing it over signs a contract under the
    /// ruleset's terms; taking it back before the term ends pays the
    /// concessionaire compensation, unless it is in default (issue #243).
    /// In a game both are the ruleset's <c>concession</c> decision (issue
    /// #1792): where it wants a vote the command becomes a proposal, and its
    /// approved copy, kept in saved games, does it once enacted, with the
    /// price and the money looked at again then.
    /// </summary>
    public sealed class SetUtilityOperatorCommand : ISimCommand, IRegionalNetworkCommand, IProposalPayload, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): its proposal is their party's (issue #546).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Who runs a layer the rules give the region (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.IsRegional(Layer);

        public readonly UtilityLayer Layer;
        public readonly UtilityOperator Operator;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Politics approved it (the copy a proposal carries).</summary>
        [Net.RulesOnly] public readonly bool Approved;

        public string Reason { get; private set; }

        /// <summary>Politics took it as a proposal: nothing changed yet.</summary>
        public bool Proposed { get; private set; }

        /// <summary>What the city paid to end a contract early, cents.</summary>
        public long CompensationCents { get; private set; }

        public SetUtilityOperatorCommand(UtilityLayer layer, UtilityOperator op) : this(layer, op, GameSession.IsScenarioEditor)
        {
        }

        public SetUtilityOperatorCommand(UtilityLayer layer, UtilityOperator op, bool editor, bool approved = false)
        {
            Layer = layer;
            Operator = op;
            Editor = editor;
            Approved = approved;
        }

        // Kept in saved games while its proposal is open.
        public string PayloadId => "utilities.operator";

        public void WritePayload(System.IO.BinaryWriter o)
        {
            o.Write((int)Layer);
            o.Write((int)Operator);
            o.Write(Editor);
        }

        [ProposalPayloadReader("utilities.operator")]
        static SetUtilityOperatorCommand ReadPayload(System.IO.BinaryReader i) =>
            new SetUtilityOperatorCommand((UtilityLayer)i.ReadInt32(), (UtilityOperator)i.ReadInt32(), i.ReadBoolean(), approved: true);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Carry(entityManager);
            ConcessionVotes.Tell(entityManager, Issuer, Reason, Proposed, Approved);
        }

        void Carry(EntityManager entityManager)
        {
            UtilityOperator before = UtilityEditor.OperatorOf(entityManager, Layer);
            if (!Editor && before != Operator && Operator == UtilityOperator.Concession &&
                (Reason = Simulation.Economy.CompanyBooks.OutRefusal(Simulation.Economy.CompanyBooks.OfLayer(Layer))) != null)
            {
                return; // the company that would run it failed (issue #1786)
            }

            long? now = ConcessionContracts.Now(entityManager);
            long due = 0;
            MunicipalBudget budget = Editor ? null : EconomySession.Current?.Budget;
            if (before == UtilityOperator.Concession && Operator == UtilityOperator.Direct && now.HasValue && budget != null)
            {
                due = ConcessionContracts.CompensationDue(entityManager, Layer, now.Value);
                if (due > 0 && !budget.CanAfford(due))
                {
                    Reason = Translations.Mark("The city cannot afford to buy out the concession.");
                    return;
                }
            }

            bool signed = ConcessionContracts.TryGet(entityManager, Layer, out ConcessionContract contract);
            if ((Reason = UtilityEditor.CheckOperator(Layer, Operator)) != null || before == Operator)
            {
                return;
            }

            var approved = new SetUtilityOperatorCommand(Layer, Operator, Editor, approved: true);
            int sponsor = CommandSponsor.Of(this);
            if (ConcessionVotes.Asks(Editor, Approved) && !PoliticsSession.Gate(Operator == UtilityOperator.Concession
                    ? ConcessionRequests.Network(sponsor, Layer, approved)
                    : ConcessionRequests.BuyBack(sponsor, ConcessionRequests.Name(Layer), due, approved), out Proposal answer))
            {
                Proposed = ConcessionVotes.Answered(entityManager, answer, Issuer, out string said);
                Reason = said;
                return;
            }

            Reason = UtilityEditor.SetOperator(entityManager, Layer, Operator);
            if (Reason != null || before == Operator)
            {
                return;
            }

            if (Operator == UtilityOperator.Concession)
            {
                if (now.HasValue) ConcessionContracts.Sign(entityManager, Layer, now.Value);
                return;
            }

            ConcessionContracts.End(entityManager, Layer);
            if (due > 0)
            {
                budget.Pay(UtilityConcessionSystem.CompensationLine, due);
                if (signed) ConcessionContracts.PayCompany(entityManager, contract, due); // its side of it (issue #1412)
                CompensationCents = due;
            }
        }
    }
}
