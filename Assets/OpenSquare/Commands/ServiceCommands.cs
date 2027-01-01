using System.IO;
using OpenSquare.Core;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Services;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Services;
using OpenSquare.Simulation.Underground;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>Who puts a service building up (#1868): the town through an office's command, the state for a project it granted, or the company that runs a private service.</summary>
    public enum ServiceBuilder : byte
    {
        Town,
        State,
        Company,
    }

    /// <summary>
    /// Puts up a public service building (docs/design/SERVICES.md): a type
    /// from <see cref="ServiceRegistry"/>, named by its id or by one of its
    /// assets ("package/asset"), at a map position (x, z) with a heading in
    /// degrees clockwise from north. The municipality pays the type's build
    /// cost (not in the scenario editor); its upkeep goes on the budget from
    /// the next tick. Refused, with <see cref="Reason"/>, for an unknown
    /// service, a point off the map, a place that is not free or fit for it
    /// (<see cref="ServiceSiteCheck"/>, #1868; not in the scenario editor,
    /// which builds anywhere), a tunnel or the like where its
    /// basements would be (issue #1688, for everybody) or a city that cannot
    /// afford it; pipes and cables in its way are moved at a price. The
    /// placement tool (issue #278) issues this. Needs
    /// <c>services.build</c>, or <c>state.services</c> for a service the
    /// ruleset gives the state (<see cref="ServiceOwnership"/>, issue #282).
    /// A service the ruleset lists as a contested project (issue #315, a
    /// landfill: <see cref="ContestedProjects"/>) goes to politics first and
    /// is built from its approved copy once enacted; the scenario editor and
    /// god mode skip it. Any other building the city pays for is public works
    /// (issue #323, <see cref="PublicWorks"/>): above the ruleset's tier for
    /// the mayor alone it is proposed the same way, by its cost.
    /// </summary>
    public sealed class PlaceServiceBuildingCommand : ISimCommand, IGovernedCommand, IProposalPayload, IPlacedCommand, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): its proposal, when it goes to politics, is their party's (issue #546).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>A service type id, or an asset's full id.</summary>
        public readonly string Service;
        public readonly float2 Position;
        public readonly float Yaw;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Politics approved it (the copy carried out once enacted): no consent asked again.</summary>
        [Net.RulesOnly] public readonly bool Approved;

        /// <summary>
        /// Whose hand builds it: the state's and a company's are no office's, so who runs the service, the town's money and
        /// its consent do not count, but the site does as for the town (#1868). Set by their own commands, never sent.
        /// </summary>
        [Net.NotSent] public ServiceBuilder Builder { get; set; }

        /// <summary>Politics took it as a contested project: nothing is built until it is approved.</summary>
        public bool Proposed { get; private set; }

        /// <summary>The new building's id, 0 when refused.</summary>
        public int Placed { get; private set; }

        /// <summary>Why it was refused (translatable, <see cref="Translations.Mark"/>), or null.</summary>
        public string Reason { get; private set; }

        /// <summary>What it cost the city, cents, with <see cref="LineCents"/>.</summary>
        public long CostCents { get; private set; }

        /// <summary>What of that was for moving the pipes and cables in the way below ground (#1688); 0 for none, and in the scenario editor.</summary>
        public long LineCents { get; private set; }

        public PlaceServiceBuildingCommand(string service, float2 position, float yaw = 0f)
            : this(service, position, yaw, GameSession.IsScenarioEditor)
        {
        }

        public PlaceServiceBuildingCommand(string service, float2 position, float yaw, bool editor, bool approved = false)
        {
            Service = service;
            Position = math.round(position * 100f) / 100f;
            Yaw = yaw;
            Editor = editor;
            Approved = approved;
        }

        /// <summary>Where it goes: a territorial office builds only inside its district (issue #327).</summary>
        public System.Collections.Generic.IEnumerable<float2> PlacesIn(EntityManager em) => new[] { Position };

        /// <summary>The copy politics carries out once it approves the building.</summary>
        public PlaceServiceBuildingCommand AsApproved() => new PlaceServiceBuildingCommand(Service, Position, Yaw, Editor, approved: true) { Issuer = Issuer };

        // Kept in saved games while its proposal is open.
        public string PayloadId => "services.building";

        public void WritePayload(System.IO.BinaryWriter o)
        {
            o.Write(Service ?? string.Empty);
            o.Write(Position.x);
            o.Write(Position.y);
            o.Write(Yaw);
            o.Write(Editor);
        }

        [ProposalPayloadReader("services.building")]
        static PlaceServiceBuildingCommand ReadPayload(System.IO.BinaryReader i)
        {
            string service = i.ReadString();
            var position = new float2(i.ReadSingle(), i.ReadSingle());
            float yaw = i.ReadSingle();
            return new PlaceServiceBuildingCommand(service, position, yaw, i.ReadBoolean(), approved: true);
        }

        /// <summary>Works approved long after they were asked for have no tool left to say that their place was taken since (#1868): the timeline does.</summary>
        void TellApproved(EntityManager em, ServiceType type)
        {
            using EntityQuery q = em.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            NotificationFeed.Post(q.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0, NotificationArea.Politics, Importance.Warning,
                // TRANSLATORS: A notification: works the council approved cannot start, because something was built there since. {0} is what was to be built, such as a school
                Translations.T("Approved, but there is no room for it any more: {0}", type.Name), Translations.T(Reason), source: "politics");
        }

        /// <summary>The model a type is put up as: the asset named, else the type's first.</summary>
        internal CatalogAsset ModelOf(ServiceType type)
        {
            CatalogAsset asset = AssetCatalog.Current?.Find(Service);
            if (asset == null && type.AssetIds.Count > 0) asset = AssetCatalog.Current?.Find(type.AssetIds[0]);
            return asset;
        }

        /// <summary>Stand-in size of a type with no model, metres (as the service tool's <c>ServicePlacement.StandInSize</c>).</summary>
        const float StandInSize = 20f, StandInHeight = 8f;

        /// <summary>
        /// Why a service building of this model may not stand here for its
        /// height (issue #573): above a height limit, or too tall under a
        /// bridge, standing on the lowest ground under its corners as the
        /// service tool does; null when it fits.
        /// </summary>
        public static string HeightRefusal(EntityManager em, CatalogAsset asset, float2 position, float yawDegrees)
        {
            AssetDefinition d = asset?.Definition;
            bool sized = d != null && d.WidthMetres > 0 && d.DepthMetres > 0;
            float width = sized ? (float)d.WidthMetres : StandInSize, depth = sized ? (float)d.DepthMetres : StandInSize;
            float height = sized ? (float)math.max(3.0, d.HeightMetres) : StandInHeight;
            float yaw = math.radians(yawDegrees);
            var forward = new float2(math.sin(yaw), math.cos(yaw));
            var right = new float2(forward.y, -forward.x);
            var footprint = new Core.Zoning.Rect2(position, forward, new float2(width, depth) * 0.5f);
            float low = MapSession.GroundHeight(position.x, position.y);
            for (int c = 0; c < 4; c++)
            {
                float2 corner = position + right * (c % 2 == 0 ? -0.5f : 0.5f) * width + forward * (c < 2 ? -0.5f : 0.5f) * depth;
                low = math.min(low, MapSession.GroundHeight(corner.x, corner.y));
            }

            return Simulation.Roads.OverheadStructures.BuildingRefusal(em, footprint, low, height);
        }

        /// <summary>
        /// What is below ground where a service building of this model would keep its basements (issue #1688,
        /// <see cref="PlacingUnderground"/>): what refuses it, and the lines it moves; null when it keeps nothing there. The
        /// command, the service tool and the mayor's office ask here. <paramref name="underground"/> is one already read, for who asks of many places.
        /// </summary>
        public static SitingVerdict Below(EntityManager em, CatalogAsset asset, float2 position, float yawDegrees, PlacingUnderground underground = null)
        {
            if (!AssetUnderground.TakesRoom(asset?.Definition)) return null;
            var rooms = new System.Collections.Generic.List<UndergroundVolume>();
            PlacingUnderground.AddRooms(asset.Definition, position, yawDegrees, PlacementFrame.Identity, 1f, PlacingUnderground.Ground, rooms);
            return (underground ?? new PlacingUnderground(em)).Check(rooms);
        }

        /// <summary>What moving the lines in the way costs the city, cents: its share, as of the building itself (<see cref="ServiceOwnership.CityCost"/>).</summary>
        public static long LineCost(ServiceType type, SitingVerdict below) =>
            type == null || below == null || below.Blocked || below.RelocateCents <= 0 ? 0 : ServiceOwnership.CityCost(type.CategoryId, below.RelocateCents);

        /// <summary>What felling the wood on its ground costs the city, cents (issue #1823): its share, as of the building itself.</summary>
        public static long WoodCost(ServiceType type, Core.Forestry.ForestStands.Felling wood) =>
            type == null || wood == null || !wood.Any ? 0 : ServiceOwnership.CityCost(type.CategoryId, Simulation.Zoning.WoodlandWorks.FeeCents(wood));

        /// <summary>The wood on the ground of a service's model at a place.</summary>
        public static Core.Forestry.ForestStands.Felling WoodAt(CatalogAsset model, float2 position, float yaw) =>
            Simulation.Zoning.WoodlandWorks.OfAsset(model, position, yaw);

        public string Permission => ServiceOwnership.BuildPermission(ServiceRegistry.Current.Find(Service) ?? ServiceRegistry.Current.ForAsset(Service));

        public void Apply(EntityManager entityManager, ulong tick)
        {
            ServiceRegistry registry = ServiceRegistry.Current;
            ServiceType type = registry.Find(Service) ?? registry.ForAsset(Service);
            if (type == null)
            {
                Reason = Translations.Mark("There is no such public service.");
                return;
            }

            bool town = Builder == ServiceBuilder.Town;
            if (!Editor && town && !ServiceOwnership.PlayerRuns(type.CategoryId))
            {
                Reason = ServiceOwnership.NotTheTowns(type.CategoryId);
                return;
            }

            if (MapSession.HasMap)
            {
                float2 min = MapSession.Current.Definition.Min, max = MapSession.Current.Definition.Max;
                if (Position.x < min.x || Position.y < min.y || Position.x > max.x || Position.y > max.y)
                {
                    Reason = Translations.Mark("That is off the map.");
                    return;
                }

                // Height limits and bridges overhead (issues #119, #573): the model's own height, in the scenario editor too;
                // for everybody else the site check below asks it with the rest.
                if (Editor) Reason = HeightRefusal(entityManager, ModelOf(type), Position, Yaw);
                if (Reason != null) return;
            }

            // The site, as the service tool checks it (#1868), so a command from a script, a peer, the console or the state
            // puts nothing on a house, a road or water. The scenario editor builds anywhere. Only the tool wants a road at the door.
            if (!Editor)
            {
                Reason = ServiceSiteCheck.Refusal(entityManager, ModelOf(type), Position, Yaw);
                if (Reason != null)
                {
                    if (Approved && town) TellApproved(entityManager, type);
                    return;
                }
            }

            // Its basements meet nothing below ground (#1688), whoever builds it; the lines there are moved.
            SitingVerdict below = Below(entityManager, ModelOf(type), Position, Yaw);
            Reason = PlacingUnderground.Reason(entityManager, below);
            if (Reason != null) return;

            MunicipalBudget budget = EconomySession.Current?.Budget;
            // The city pays its share only: nothing for a state-run or private service (god mode too).
            bool free = Editor || !town;
            long lines = free ? 0 : LineCost(type, below);
            Core.Forestry.ForestStands.Felling wood = WoodAt(ModelOf(type), Position, Yaw);
            long cost = free ? 0 : ServiceOwnership.CityCost(type.CategoryId, type.BuildCostCents) + lines + WoodCost(type, wood);
            if (budget != null && cost > 0 && !budget.CanAfford(cost))
            {
                Reason = Translations.Mark("The city cannot afford it.");
                return;
            }

            // A contested project (issue #315) needs consent first; it is built from the approved copy once enacted.
            if (!free && !Approved && !GameSetup.Current.Has(Cheats.GodModeGovernment))
            {
                string project = ContestedProjects.OfService(type.Id);
                if (!ContestedProjects.Consent(project, () => ContestedProjects.Request(CommandSponsor.Of(this), project, type.Name,
                        type.BuildCostCents + lines, Position.x, Position.y, 1_000, AsApproved()), out Proposal contested))
                {
                    Proposed = PoliticsSession.StandsProposed(contested, out string why);
                    Reason = why ?? Translations.Mark("Proposed: a contested project, it is built once it is approved.");
                    return;
                }
            }

            // Public works over the mayor's own tier (issue #323): the ruleset's `works` approvals, by what the city pays.
            if (!free && !Approved && cost > 0 && !GameSetup.Current.Has(Cheats.GodModeGovernment) &&
                !ContestedProjects.Listed(ContestedProjects.OfService(type.Id)) &&
                !PublicWorks.Consent(cost, CommandSponsor.Of(this), () => PublicWorks.Request(CommandSponsor.Of(this), type.Name, cost, Position.x, Position.y, 300, AsApproved()), out Proposal works))
            {
                Proposed = PoliticsSession.StandsProposed(works, out string why);
                Reason = why ?? Translations.Mark("Proposed: public works above the mayor's limit, built once approved.");
                return;
            }

            CatalogAsset asset = AssetCatalog.Current?.Find(Service);
            if (asset == null && type.AssetIds.Count > 0) asset = AssetCatalog.Current?.Find(type.AssetIds[0]);
            using (EntityQuery q = entityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>()))
            {
                int today = q.TryGetSingleton(out SimClock clock) ? (int)clock.DayNumber : 0;
                Placed = ServiceBuildings.Place(entityManager, type, asset?.Key ?? 0u, Position, Yaw, today);
            }

            // Whoever pays the fee sells the timber; both by themselves, so that an undo gives them back exactly (#1823).
            long felling = free ? 0 : WoodCost(type, wood);
            cost -= felling;
            if (Placed > 0) Simulation.Zoning.WoodlandWorks.Fell(wood, citySells: felling > 0, felling);

            if (budget != null && cost > 0)
            {
                CostCents = cost;
                LineCents = lines;
                budget.Pay("construction:services", cost);
                budget.ReportProject(cost, new ProjectSite(type.Name, Position.x, Position.y), ProjectTags.ForService(type.CategoryId));
            }

            // A private service is its company's to pay, whoever puts it up (#1868): god mode builds none for nothing.
            if (Placed > 0 && !Editor && Builder != ServiceBuilder.State && ServiceOwnership.PrivateRun(type.CategoryId)) PrivateServices.Paid(entityManager, type);

            // A park or a school the city builds keeps the promise of one (issue #316); the editor's do not count.
            if (Placed > 0 && !free)
            {
                Core.Politics.PoliticsSession.Current?.ReportBuilt(Core.Politics.PromiseTags.ForService(type.CategoryId),
                    new Core.Economy.MapPoint((int)System.Math.Round(Position.x), (int)System.Math.Round(Position.y)));
            }
        }
    }

    /// <summary>
    /// Pulls down a service building, by its id. Its clients go unserved until
    /// the next month's assignment. Needs <c>services.build</c> (<c>state.services</c>
    /// for a state-run service).
    /// </summary>
    public sealed class RemoveServiceBuildingCommand : ISimCommand, IWorldGovernedCommand, IPlacedCommand
    {
        public readonly int Id;

        public bool Removed { get; private set; }

        /// <summary>Why it still stands (translatable), or null.</summary>
        public string Reason { get; private set; }

        public RemoveServiceBuildingCommand(int id) => Id = id;

        public string PermissionIn(EntityManager em) => ServiceOwnership.BuildPermission(ServiceCommandTypes.Of(em, Id));

        public System.Collections.Generic.IEnumerable<float2> PlacesIn(EntityManager em) => ServiceCommandTypes.PlaceOf(em, Id);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!ServiceCommandTypes.PlayerRuns(entityManager, Id))
            {
                Reason = Translations.Mark("The state runs this service.");   // issue #632
                return;
            }

            Removed = ServiceBuildings.Remove(entityManager, Id);
        }
    }

    /// <summary>
    /// Extends a service building in place (issue #740, docs/design/SERVICES.md
    /// "Extending a building"): one more wing adds half its type's capacity,
    /// staff, beds and upkeep, for <see cref="ServiceGrowth.WingCostBp"/> of the
    /// build cost, up to <see cref="ServiceGrowth.MaxWings"/> times. Needs
    /// <c>services.build</c> (<c>state.services</c> for a state-run service).
    /// Refused, with <see cref="Reason"/>, when the type cannot grow, it is
    /// as big as it gets or the city cannot afford it. Public works
    /// (<see cref="PublicWorks"/>, issue #1786) judged by the whole building's
    /// cost so far with the new wing: above the mayor's tier it is proposed, and
    /// built from the approved copy, so a big building cannot be put up in slices.
    /// </summary>
    public sealed class ExpandServiceBuildingCommand : ISimCommand, IWorldGovernedCommand, IPlacedCommand, IProposalPayload, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): its proposal, when it goes to politics, is their party's (issue #546).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly int Id;

        /// <summary>Politics approved it (the copy carried out once enacted): no consent asked again.</summary>
        [Net.RulesOnly] public readonly bool Approved;

        /// <summary>It went to politics: nothing is built until it is approved.</summary>
        public bool Proposed { get; private set; }

        public bool Done { get; private set; }

        /// <summary>Why it was refused (translatable, <see cref="Translations.Mark"/>), or null.</summary>
        public string Reason { get; private set; }

        public long CostCents { get; private set; }

        public ExpandServiceBuildingCommand(int id) : this(id, false)
        {
        }

        public ExpandServiceBuildingCommand(int id, bool approved)
        {
            Id = id;
            Approved = approved;
        }

        /// <summary>The copy politics carries out once it approves the extension.</summary>
        public ExpandServiceBuildingCommand AsApproved() => new ExpandServiceBuildingCommand(Id, approved: true) { Issuer = Issuer };

        // Kept in saved games while its proposal is open.
        public string PayloadId => "services.extension";

        public void WritePayload(System.IO.BinaryWriter o) => o.Write(Id);

        [ProposalPayloadReader("services.extension")]
        static ExpandServiceBuildingCommand ReadPayload(System.IO.BinaryReader i) => new ExpandServiceBuildingCommand(i.ReadInt32(), approved: true);

        /// <summary>Whether an extension of this building is already before the council.</summary>
        static bool Waiting(int id)
        {
            PoliticsWorld w = PoliticsSession.Current;
            if (w == null) return false;
            foreach (Proposal p in w.Proposals)
            {
                if (p.IsOpen && p.Payload is ExpandServiceBuildingCommand e && e.Id == id) return true;
            }

            return false;
        }

        public string PermissionIn(EntityManager em) => ServiceOwnership.BuildPermission(ServiceCommandTypes.Of(em, Id));

        public System.Collections.Generic.IEnumerable<float2> PlacesIn(EntityManager em) => ServiceCommandTypes.PlaceOf(em, Id);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!ServiceBuildings.TryFind(entityManager, Id, out _, out ServiceBuilding b))
            {
                Reason = Translations.Mark("There is no such building.");
                return;
            }

            if (!ServiceCommandTypes.PlayerRuns(entityManager, Id))
            {
                Reason = Translations.Mark("The state runs this service.");
                return;
            }

            ServiceType type = ServiceRegistry.Current.Find(b.TypeKey);
            Reason = ServiceGrowth.Refusal(type, b.Wings) ?? ServiceExtensionSite.Refusal(entityManager, b);
            if (Reason != null) return;
            MunicipalBudget budget = EconomySession.Current?.Budget;
            long cost = GameSession.IsScenarioEditor ? 0 : ServiceOwnership.CityCost(type.CategoryId, ServiceGrowth.CostCents(type));
            if (budget != null && cost > 0 && !budget.CanAfford(cost))
            {
                Reason = Translations.Mark("The city cannot afford it.");
                return;
            }

            // Public works (issue #323), by what the whole building will have cost the city (issue #1786).
            if (cost > 0 && !Approved && !GameSetup.Current.Has(Cheats.GodModeGovernment))
            {
                long total = ServiceOwnership.CityCost(type.CategoryId, ServiceGrowth.TotalCents(type, b.Wings + 1));
                int sponsor = CommandSponsor.Of(this);
                if (!PublicWorks.MayorsOwn(total, sponsor) && Waiting(Id))
                {
                    Reason = Translations.Mark("An extension of it is already proposed.");
                    return;
                }

                ProposalRequest Ask()
                {
                    ProposalRequest r = PublicWorks.Request(sponsor, type.Name, cost, b.Position.x, b.Position.y, 300, AsApproved(), total);
                    r.Matter = ProposalMatter.Building("extension", r.Location); // turned down, neither another building beside it nor that one's extension waits (issue #1789)
                    return r;
                }

                if (!PublicWorks.Consent(total, sponsor, Ask, out Proposal answer))
                {
                    Proposed = PoliticsSession.StandsProposed(answer, out string why);
                    Reason = why ?? Translations.Mark("Proposed: with this the building is above the mayor's limit, it is built once approved.");
                    return;
                }
            }

            Done = ServiceBuildings.AddWing(entityManager, Id);
            if (Done && budget != null && cost > 0)
            {
                CostCents = cost;
                budget.Pay("construction:services", cost);
                budget.ReportProject(cost, new ProjectSite(type.Name, b.Position.x, b.Position.y), ProjectTags.ForService(type.CategoryId));
            }
        }
    }

    /// <summary>
    /// Takes the last extension off a service building (issue #740): its room,
    /// staff and running cost go back, and the city gets
    /// <see cref="ServiceGrowth.RefundBp"/> of what the extension cost.
    /// Needs <c>services.build</c> (<c>state.services</c> for a state-run service).
    /// </summary>
    public sealed class RemoveServiceWingCommand : ISimCommand, IWorldGovernedCommand, IPlacedCommand
    {
        public readonly int Id;

        public bool Done { get; private set; }

        /// <summary>Why it was refused (translatable, <see cref="Translations.Mark"/>), or null.</summary>
        public string Reason { get; private set; }

        public long RefundCents { get; private set; }

        public RemoveServiceWingCommand(int id) => Id = id;

        public string PermissionIn(EntityManager em) => ServiceOwnership.BuildPermission(ServiceCommandTypes.Of(em, Id));

        public System.Collections.Generic.IEnumerable<float2> PlacesIn(EntityManager em) => ServiceCommandTypes.PlaceOf(em, Id);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!ServiceBuildings.TryFind(entityManager, Id, out _, out ServiceBuilding b))
            {
                Reason = Translations.Mark("There is no such building.");
                return;
            }

            if (!ServiceCommandTypes.PlayerRuns(entityManager, Id))
            {
                Reason = Translations.Mark("The state runs this service.");
                return;
            }

            ServiceType type = ServiceRegistry.Current.Find(b.TypeKey);
            Reason = ServiceGrowth.RemovalRefusal(type, b.Wings);
            if (Reason != null) return;
            Done = ServiceBuildings.RemoveWing(entityManager, Id);
            long refund = GameSession.IsScenarioEditor ? 0 : ServiceOwnership.CityCost(type.CategoryId, ServiceGrowth.RefundCents(type));
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (Done && budget != null && refund > 0)
            {
                RefundCents = refund;
                budget.Refund("refund:services", refund, ProjectTags.ForService(type.CategoryId));
            }
        }
    }

    /// <summary>
    /// Opens or closes a service building, by its id. A closed one serves
    /// nobody and costs nothing. Running a service: needs <c>services.level</c>
    /// (<c>state.services</c> for a state-run service).
    /// </summary>
    public sealed class SetServiceBuildingOpenCommand : ISimCommand, IWorldGovernedCommand, IPlacedCommand
    {
        public readonly int Id;
        public readonly bool Open;

        public bool Done { get; private set; }

        public SetServiceBuildingOpenCommand(int id, bool open)
        {
            Id = id;
            Open = open;
        }

        public string PermissionIn(EntityManager em) => ServiceOwnership.LevelPermission(ServiceCommandTypes.Of(em, Id)?.CategoryId);

        /// <summary>The building's place: a parish president opens and closes only their parish's (issue #327).</summary>
        public System.Collections.Generic.IEnumerable<float2> PlacesIn(EntityManager em) => ServiceCommandTypes.PlaceOf(em, Id);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!ServiceCommandTypes.PlayerRuns(entityManager, Id)) return;
            Done = ServiceBuildings.SetOpen(entityManager, Id, Open);
        }
    }

    /// <summary>
    /// Sets a service category's service level (issue #282): the share of
    /// its buildings' staff the city pays for, 0 to 10 000 basis points
    /// (10 000, full service, by default). It scales the category's upkeep
    /// at once and its buildings' staffing, so their capacity and effects;
    /// the department's budget level applies on top. Needs
    /// <c>services.level</c>, or <c>state.services</c> for a state-run
    /// service. Refused, with <see cref="Reason"/>, for an unknown category.
    /// Where the ruleset wants a vote on a municipal service's level (decision
    /// kind <c>service_level</c>, issue #1796), the change becomes a proposal
    /// and its approved copy applies once enacted.
    /// </summary>
    public sealed class SetServiceLevelCommand : ISimCommand, IGovernedCommand, IValidatedCommand, IProposalPayload, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): its proposal, when it goes to politics, is their party's (issue #546).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.Range("LevelBp", LevelBp, 0, ServiceLevels.FullBp);

        public readonly string Category;
        public readonly int LevelBp;

        /// <summary>Already approved (by politics), or made in the scenario editor: apply without asking.</summary>
        [Net.RulesOnly] public readonly bool Approved;

        public bool Done { get; private set; }

        /// <summary>Politics took it as a proposal: nothing changed yet, and an approved copy is carried out once it is enacted.</summary>
        public bool Proposed { get; private set; }

        /// <summary>Why it was refused (translatable, <see cref="Translations.Mark"/>), or null.</summary>
        public string Reason { get; private set; }

        public SetServiceLevelCommand(string category, int levelBp) : this(category, levelBp, GameSession.IsScenarioEditor)
        {
        }

        public SetServiceLevelCommand(string category, int levelBp, bool approved)
        {
            Category = category;
            LevelBp = math.clamp(levelBp, 0, ServiceLevels.FullBp);
            Approved = approved;
        }

        public string Permission => ServiceOwnership.LevelPermission(Category);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            ServiceCategory category = ServiceRegistry.Current.FindCategory(Category);
            if (category == null)
            {
                Reason = Translations.Mark("There is no such public service.");
                return;
            }

            if (!ServiceOwnership.PlayerRuns(Category))
            {
                Reason = Translations.Mark("The state runs this service.");
                return;
            }

            // A municipal service's level may need a vote; the state's own, in god mode, is no matter for the council.
            int now = ServiceLevelStore.Of(entityManager).LevelBp(Category);
            if (!Approved && now != LevelBp && PoliticsSession.Current != null && !ServiceOwnership.StateRun(Category))
            {
                if (PoliticalGate.ServiceLevelPending(Category))
                {
                    Reason = Translations.Mark("The council is already deciding this service's level.");
                    return;
                }

                if (!PoliticalGate.ServiceLevel(this, category.Name, now, out Proposal answer))
                {
                    Proposed = PoliticsSession.StandsProposed(answer, out string why);
                    if (why != null) Reason = why;
                    PoliticalGate.TellTurnedDown(entityManager, Issuer, NotificationArea.Finance, "finance", why);
                    return;
                }
            }

            ServiceLevelStore.Set(entityManager, Category, LevelBp);
            Done = true;
        }

        public SetServiceLevelCommand AsApproved() => new SetServiceLevelCommand(Category, LevelBp, approved: true) { Issuer = Issuer };

        // Kept in saved games while its proposal is open (PoliticalGate.ServiceLevel).
        public string PayloadId => "services.level";

        public void WritePayload(BinaryWriter o)
        {
            o.Write(Category);
            o.Write(LevelBp);
            o.Write(Approved);
        }

        [ProposalPayloadReader("services.level")]
        static SetServiceLevelCommand ReadPayload(BinaryReader i) => new SetServiceLevelCommand(i.ReadString(), i.ReadInt32(), i.ReadBoolean());
    }

    /// <summary>What the service commands acting on a building by id look up.</summary>
    static class ServiceCommandTypes
    {
        /// <summary>The type of the building with that id, or null.</summary>
        public static ServiceType Of(EntityManager em, int id) =>
            ServiceBuildings.TryFind(em, id, out _, out ServiceBuilding b) ? ServiceRegistry.Current.Find(b.TypeKey) : null;

        /// <summary>False for a state-run service outside god mode (checked even without governance).</summary>
        public static bool PlayerRuns(EntityManager em, int id) => GameSession.IsScenarioEditor || ServiceOwnership.PlayerRuns(Of(em, id)?.CategoryId);

        /// <summary>The building's position, or nothing when there is no such building (the command then acts nowhere: city-wide for the permission check).</summary>
        public static float2[] PlaceOf(EntityManager em, int id) =>
            ServiceBuildings.TryFind(em, id, out _, out ServiceBuilding b) ? new[] { b.Position } : System.Array.Empty<float2>();
    }
}
