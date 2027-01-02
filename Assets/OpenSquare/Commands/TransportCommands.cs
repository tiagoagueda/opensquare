using System.Collections.Generic;
using System.IO;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using OpenSquare.Core.Transit;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Places a car park, a bus depot or a bus stop (stops snap beside the
    /// nearest road). The municipality pays the ruleset's price; refused, with
    /// <see cref="Reason"/>, where another level owns it, the city cannot
    /// afford it, or the ground is taken. <see cref="Levels"/> is the number of
    /// basement levels of an underground car park (0: the default);
    /// <see cref="Mitigation"/> how an underground car park or station is kept
    /// dry below the water table, the player's choice (issue #572), with its
    /// premium on the price.
    /// </summary>
    public sealed class PlaceTransportFacilityCommand : ISimCommand, IValidatedCommand, IRegionalNetworkCommand, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): whether they need the state's permit to fell a wood (#1823).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>A facility type the rules give the region (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.IsRegional(TransportCatalog.Type(Type));

        /// <summary>The limits its constructor keeps to, checked again for a peer's copy (issue #500).</summary>
        public string Validate() => CommandLimits.First(CommandLimits.Range("Levels", Levels, 0, TransportCatalog.MaxUndergroundLevels),
            Core.Underground.GroundMitigations.IsKnown(Mitigation) ? null : "Mitigation is not one the game knows");

        public readonly string Type;
        public readonly float3 Position;
        public readonly float Yaw;
        public readonly int Levels;
        public readonly Core.Underground.GroundMitigation Mitigation;
        [Net.RulesOnly] public readonly bool Editor;

        public Entity Placed { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>Set by an undo that puts back what a bulldoze took: it is built for nothing, as undo is free within the minute (M13 wave 2). Never sent.</summary>
        [Net.NotSent] public bool Free { get; set; }

        /// <summary>With <see cref="Free"/>: the drawing of a street stop put back (#1552, <see cref="StreetStopDrawings"/>), kept by this machine as it went. Never sent.</summary>
        [Net.NotSent] public byte[] Drawing { get; set; }

        /// <summary>Where it stands as placed, for undo (issue #902); empty when nothing was placed.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public PlaceTransportFacilityCommand(string type, float3 position, float yaw = 0f, int levels = 0,
            Core.Underground.GroundMitigation mitigation = Core.Underground.GroundMitigation.Auto)
            : this(type, position, yaw, levels, GameSession.IsScenarioEditor, mitigation)
        {
        }

        public PlaceTransportFacilityCommand(string type, float3 position, float yaw, int levels, bool editor,
            Core.Underground.GroundMitigation mitigation = Core.Underground.GroundMitigation.Auto)
        {
            Type = type;
            Position = position;
            Yaw = yaw;
            Levels = math.clamp(levels, 0, TransportCatalog.MaxUndergroundLevels);
            Editor = editor;
            Mitigation = Core.Underground.GroundMitigations.IsKnown(mitigation) ? mitigation : Core.Underground.GroundMitigation.Auto;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            TransportFacilityType type = TransportCatalog.Type(Type);
            if (Free && Drawing != null && type != null)
            {
                // As it was drawn; where its street has gone or changed, an ordinary stop beside it, below.
                Placed = StreetStopDrawings.PutBack(entityManager, Drawing, Type, Position, Yaw);
                if (Placed != Entity.Null)
                {
                    UndoPoints = new[] { Position };
                    return;
                }
            }

            if (type != null && Core.Terrain.MapSession.HasMap)
            {
                // Protected areas (issue #118): stops go anywhere; the scenario editor may build anywhere.
                var building = type.Kind == TransportFacilityKind.BusStop ? Core.Terrain.Layers.ProtectedBuilding.Stop : Core.Terrain.Layers.ProtectedBuilding.Transport;
                Reason = Core.Terrain.Layers.ProtectedAreas.BuildingRefusal(Core.Terrain.MapSession.Current, Position.xz, building, Editor);
                if (Reason != null) return;
            }

            Core.Forestry.ForestStands.Felling wood = Simulation.Zoning.WoodlandWorks.OfTransport(type, Position.xz, Yaw); // #1823
            if (type != null && !Editor && !Free)
            {
                long estimate = TransportEditor.CostCents(entityManager, type, Position, Yaw, Levels, Mitigation) + Simulation.Zoning.WoodlandWorks.FeeCents(wood);
                MunicipalBudget budget = EconomySession.Current?.Budget;
                if (budget != null && !budget.CanAfford(estimate))
                {
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }

                if ((Reason = FellingPermit.Refuse(Issuer, wood)) != null) return; // #1823
            }

            Placed = TransportEditor.Place(entityManager, type, Position, Yaw, Levels, Editor, out string reason, out long cost, Mitigation);
            Reason = reason;
            if (Placed != Entity.Null) Simulation.Zoning.WoodlandWorks.FellForCity(wood, Editor || Free);
            if (Placed != Entity.Null && cost > 0 && !Free)
            {
                CostCents = cost;
                MunicipalBudget budget = EconomySession.Current?.Budget;
                if (budget != null)
                {
                    budget.Pay("construction:transport", cost);
                    budget.ReportProject(cost, new ProjectSite(type.Name, Position.x, Position.z), ProjectTags.ForTransport(type.Kind));
                }
            }

            if (Placed != Entity.Null)
            {
                Core.Networks.NetworkBuilt.Stamp(entityManager, Placed, CostCents); // its build day and price, for undo (#902)
                UndoPoints = new[] { entityManager.GetComponentData<TransportFacility>(Placed).Position };
            }
        }
    }

    /// <summary>Removes the car park, depot or stop at a point, with the lines that can no longer run. Addressed by position so replays do not depend on entity ids.</summary>
    public sealed class RemoveTransportFacilityCommand : ISimCommand, IRegionalNetworkCommand, IOwnedCommand
    {
        /// <summary>The company whose terminal it is (issue #1414), if one's.</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Facility(em, Point, Radius);

        /// <summary>A facility of the region's (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.FacilityIsRegional(em, Point, Radius);

        public readonly float3 Point;
        public readonly float Radius;

        /// <summary>Type id of what was removed, or null.</summary>
        public string Removed { get; private set; }

        /// <summary>
        /// What builds it again as it stood (as the area bulldoze's undo does), or
        /// null when nothing was removed: the proof its undo needs (issue #1070, <see cref="UndoLedger"/>).
        /// </summary>
        public PlaceTransportFacilityCommand Remake { get; private set; }

        /// <summary>The drawing of a drawn street stop that went (#1552), which its undo puts back; null for any other.</summary>
        public byte[] Drawing { get; private set; }

        public RemoveTransportFacilityCommand(float3 point, float radius = 4f)
        {
            Point = point;
            Radius = radius;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity e = Simulation.Freight.YardConversion.FindStanding(entityManager, Point, Radius); // #1363: a terminal goes by its parts
            TransportFacility f = e != Entity.Null ? entityManager.GetComponentData<TransportFacility>(e) : default;
            byte[] drawing = StreetStopDrawings.Write(entityManager, e);
            bool company = InfrastructureOwners.OwnerOf(entityManager, e) != null;
            Removed = TransportEditor.Remove(entityManager, e);
            Drawing = Removed != null ? drawing : null;
            // A company's terminal is not built again by undo: it would come back as the town's (#1414).
            Remake = Removed != null && !company ? new PlaceTransportFacilityCommand(f.Type.ToString(), f.Position, f.Yaw, f.Levels) : null;
        }
    }

    /// <summary>
    /// Opens a bus line from the depot at one point through the stops at
    /// others, in order and back round to the first, with a number of buses
    /// from the depot. <see cref="Kind"/> is the kind of line the player chose
    /// in the line tool (metro, commuter rail, intercity, high-speed...), null
    /// for automatic (<see cref="LineKinds"/>).
    ///
    /// While politics runs, a player's new line goes through it first
    /// (decision kind <c>transit_line</c>): where the ruleset wants a vote, the
    /// command becomes a proposal (<see cref="Proposed"/>) and its approved
    /// copy opens the line once enacted. The scenario editor and approved
    /// copies open it at once.
    ///
    /// The line wizard's lines (issue #715) run there and back
    /// (<see cref="ThereAndBack"/>), with their own stops for the way back
    /// (<see cref="Return"/>), and bring the stops they need
    /// (<see cref="NewStops"/>): all of it is built and paid for, or none.
    /// </summary>
    public sealed class AddBusLineCommand : ISimCommand, IProposalPayload, IIssuedCommand, IRegionalNetworkCommand, IValidatedCommand, IMultiGovernedCommand
    {
        /// <summary>The most stops one line names each way, and the most new ones it brings.</summary>
        public const int MaxStops = 1024, MaxNewStops = 2 * LineWizard.MaxStops;

        /// <summary>The limits a peer's copy must keep to (issue #500).</summary>
        public string Validate() => CommandLimits.First(
            CommandLimits.Count("Stops", Stops, MaxStops, nullable: false),
            CommandLimits.Count("Return", Return, MaxStops),
            CommandLimits.Count("NewStops", NewStops, MaxNewStops),
            ThereAndBack || (Return?.Length ?? 0) + (NewStops?.Length ?? 0) == 0 ? null : "only a line there and back has a way back or new stops",
            NewStopsProblem());

        /// <summary>Why the new stops are not each a stop of the line of their own, or null: one that is no place of it would be built and never called at.</summary>
        string NewStopsProblem()
        {
            if ((NewStops?.Length ?? 0) != (NewStopAt?.Length ?? 0)) return "NewStops and NewStopAt differ in length";
            int places = Stops.Length + (Return?.Length ?? 0);
            var seen = new HashSet<int>();
            foreach (int at in NewStopAt ?? System.Array.Empty<int>())
            {
                if (at < 0 || at >= places) return $"NewStopAt {at} is not a stop of the line";
                if (!seen.Add(at)) return $"NewStopAt {at} is named twice";
            }

            return null;
        }

        /// <summary>Opening a line, and placing stops when it brings its own: the region's say where it is the region's network (issue #1408).</summary>
        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            yield return CommandPermissions.For(this, em);
            if (NewStops != null && NewStops.Length > 0)
                yield return RegionalNetworks.Route(Permissions.TransportFacilities, () => RegionalNetworks.IsRegional(TransportCatalog.Type(NewStopType)));
        }

        /// <summary>A line from a depot of the region's (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.FacilityIsRegional(em, Depot, Radius, t => t.IsDepot);

        /// <summary>Who issued it (set by ApplyCommandsSystem): its proposal, when it goes to politics, is their party's (issue #546).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly float3 Depot;
        public readonly float3[] Stops;
        public readonly int Buses;
        public readonly float Radius;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Already approved by politics: open without asking.</summary>
        [Net.RulesOnly] public readonly bool Approved;

        /// <summary>The kind of line chosen, or null for automatic (the depot's usual kind, or what the track takes).</summary>
        public readonly TransitMode? Kind;

        /// <summary>The line runs there and back whatever its system's usual shape (issue #715); refused where its vehicles cannot turn back.</summary>
        public readonly bool ThereAndBack;

        /// <summary>Its own stops for the way back, from the far end to the first stop (<see cref="TransportEditor.SetLineReturnStops"/>); empty to find them.</summary>
        public readonly float3[] Return;

        /// <summary>The type of the stops it brings, the points they snap from, and which point of the line each is: a place in <see cref="Stops"/>, then in <see cref="Return"/>.</summary>
        public readonly string NewStopType;
        public readonly float3[] NewStops;
        public readonly int[] NewStopAt;

        /// <summary>Where the stops it brought stand, and what they cost, for undo; empty when it brought none.</summary>
        public float3[] PlacedStops { get; private set; } = System.Array.Empty<float3>();
        public long CostCents { get; private set; }

        public Entity Line { get; private set; }
        public int Number { get; private set; }
        public string Reason { get; private set; }

        /// <summary>Politics took it as a proposal: no line yet; <see cref="Reason"/> says so.</summary>
        public bool Proposed { get; private set; }

        public AddBusLineCommand(float3 depot, IEnumerable<float3> stops, int buses, float radius = 15f, TransitMode? kind = null)
            : this(depot, stops, buses, radius, GameSession.IsScenarioEditor, kind: kind)
        {
        }

        /// <summary>With <paramref name="editor"/>, as the scenario editor: whoever owns the network.</summary>
        public AddBusLineCommand(float3 depot, IEnumerable<float3> stops, int buses, float radius, bool editor, bool approved = false, TransitMode? kind = null)
        {
            Depot = depot;
            Stops = new List<float3>(stops).ToArray();
            Buses = buses;
            Radius = radius;
            Editor = editor;
            Approved = approved;
            Kind = kind;
            Return = System.Array.Empty<float3>();
            NewStops = System.Array.Empty<float3>();
            NewStopAt = System.Array.Empty<int>();
        }

        /// <summary>A line there and back with its own way back and new stops (issue #715): see <see cref="NewStopAt"/>.</summary>
        public AddBusLineCommand(float3 depot, IEnumerable<float3> stops, IEnumerable<float3> back, string newStopType, IEnumerable<float3> newStops, IEnumerable<int> newStopAt,
            int buses, float radius, bool editor, bool approved = false, TransitMode? kind = null)
            : this(depot, stops, buses, radius, editor, approved, kind)
        {
            ThereAndBack = true;
            Return = new List<float3>(back ?? System.Array.Empty<float3>()).ToArray();
            NewStopType = newStopType;
            NewStops = new List<float3>(newStops ?? System.Array.Empty<float3>()).ToArray();
            NewStopAt = new List<int>(newStopAt ?? System.Array.Empty<int>()).ToArray();
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!Approved && !Editor && PoliticsSession.Current != null && !PoliticalGate.TransitLine(this, out Proposal answer))
            {
                Proposed = PoliticsSession.StandsProposed(answer, out string why);
                Reason = why ?? Translations.Mark("Proposed: the line opens once it is approved.");
                return;
            }

            Line = Open(entityManager, out string reason);
            Reason = reason;
            Number = Line == Entity.Null ? 0 : entityManager.GetComponentData<BusLine>(Line).Number;
            if (Line != Entity.Null && !Editor)
            {
                // A new line keeps the promise of one (issue #316).
                PoliticsSession.Current?.ReportBuilt(PromiseTags.Transit);
            }

            if (Approved && reason != null)
            {
                // Approved some time ago: the player is no longer at the tool to read why it could not open.
                NotificationFeed.Post(RulesCommandUtil.CalendarMs(entityManager), NotificationArea.Politics, Importance.Warning,
                    Translations.T("The approved transit line could not open"), Translations.T(reason), source: "politics");
            }
        }

        /// <summary>How near its points the wizard's stops are looked for: they stand where it says.</summary>
        const float WizardRadius = 4f;

        /// <summary>The line the wizard proposed (<see cref="TransportEditor.PlanLine"/>, issue #715), or null when it cannot be built.</summary>
        public static AddBusLineCommand FromPlan(WizardPlan plan, bool editor)
        {
            if (plan == null || !plan.Ready) return null;
            var stops = new List<float3>();
            var back = new List<float3>();
            var added = new List<float3>();
            var at = new List<int>();
            foreach (WizardStop s in plan.Stops.Out)
            {
                if (s.IsNew)
                {
                    added.Add(s.Cursor);
                    at.Add(stops.Count);
                }

                stops.Add(s.At);
            }

            foreach (WizardStop s in plan.Stops.Back)
            {
                // A platform between the tracks serves both ways: built once.
                if (s.IsNew && !plan.Stops.Out.Exists(o => LineWizard.Same(o, s)))
                {
                    added.Add(s.Cursor);
                    at.Add(stops.Count + back.Count);
                }

                back.Add(s.At);
            }

            return new AddBusLineCommand(plan.DepotAt, stops, back, plan.StopType, added, at, plan.Figures.Vehicles, WizardRadius, editor, kind: plan.Mode);
        }

        /// <summary>Places the stops it brings, opens the line and pays: or leaves the city as it was, with the reason.</summary>
        Entity Open(EntityManager em, out string reason)
        {
            int count = NewStops?.Length ?? 0;
            var stops = (float3[])Stops.Clone();
            var back = (float3[])(Return ?? System.Array.Empty<float3>()).Clone();
            var placed = new List<(Entity stop, long cents)>();
            Entity Refuse()
            {
                foreach ((Entity stop, long _) in placed) TransportEditor.Remove(em, stop);
                return Entity.Null;
            }

            TransportFacilityType type = count > 0 ? TransportCatalog.Type(NewStopType) : null;
            if (count > 0 && type?.Kind != TransportFacilityKind.BusStop)
            {
                reason = Translations.Mark("Unknown facility type.");
                return Entity.Null;
            }

            long total = 0;
            for (int i = 0; i < count; i++)
            {
                if (Core.Terrain.MapSession.HasMap)
                {
                    reason = Core.Terrain.Layers.ProtectedAreas.BuildingRefusal(Core.Terrain.MapSession.Current, NewStops[i].xz, Core.Terrain.Layers.ProtectedBuilding.Stop, Editor);
                    if (reason != null) return Refuse();
                }

                Entity stop = TransportEditor.Place(em, type, NewStops[i], 0f, 0, Editor, out reason, out long cents, tramTrack: Kind.HasValue && TransitSystems.Of(Kind.Value).StreetTrack);
                if (stop == Entity.Null) return Refuse();
                placed.Add((stop, cents));
                total += cents;
                float3 at = em.GetComponentData<TransportFacility>(stop).Position;
                int place = NewStopAt[i];
                if (place >= 0 && place < stops.Length) stops[place] = at;
                else if (place >= stops.Length && place < stops.Length + back.Length) back[place - stops.Length] = at;
            }

            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (total > 0 && budget != null && !budget.CanAfford(total))
            {
                reason = Translations.Mark("The city cannot afford it.");
                return Refuse();
            }

            Entity line = TransportEditor.AddLine(em, Depot, stops, Buses, Radius, Editor, out reason, Kind, ThereAndBack);
            if (line == Entity.Null) return Refuse();
            if (back.Length > 0)
            {
                int number = em.GetComponentData<BusLine>(line).Number;
                reason = TransportEditor.SetLineReturnStops(em, number, back, Radius);
                if (reason != null)
                {
                    TransportEditor.RemoveLine(em, number);
                    return Refuse();
                }
            }

            PlacedStops = new float3[placed.Count];
            for (int i = 0; i < placed.Count; i++)
            {
                Core.Networks.NetworkBuilt.Stamp(em, placed[i].stop, placed[i].cents); // its build day and price, for undo (#902)
                PlacedStops[i] = em.GetComponentData<TransportFacility>(placed[i].stop).Position;
            }

            CostCents = total;
            if (total > 0 && budget != null)
            {
                budget.Pay("construction:transport", total);
                budget.ReportProject(total, new ProjectSite(type.Name, PlacedStops[0].x, PlacedStops[0].z), ProjectTags.ForTransport(type.Kind));
            }

            return line;
        }

        public AddBusLineCommand AsApproved() => ThereAndBack
            ? new AddBusLineCommand(Depot, Stops, Return, NewStopType, NewStops, NewStopAt, Buses, Radius, Editor, approved: true, kind: Kind) { Issuer = Issuer }
            : new AddBusLineCommand(Depot, Stops, Buses, Radius, Editor, approved: true, kind: Kind) { Issuer = Issuer };

        // Kept in saved games while its proposal is open (PoliticalGate.TransitLine): bus, tram and train lines alike.
        public string PayloadId => "transport.line";

        public void WritePayload(BinaryWriter o)
        {
            WritePoint(o, Depot);
            o.Write(Stops.Length);
            foreach (float3 s in Stops) WritePoint(o, s);
            o.Write(Buses);
            o.Write(Radius);
            o.Write(Editor);
            o.Write(Approved);
            // Layout 3 (issue #434): a mark, then the kind's transit system id, empty for automatic: a package's
            // system has no fixed number. Layout 2 wrote the kind's number + 1 (0 for automatic); layout 1 ends before it.
            o.Write(SystemIdMark);
            o.Write(Kind.HasValue ? TransitSystems.Of(Kind.Value).Id : string.Empty);
            // Layout 4 (issue #715): a line there and back, with its own way back and new stops. Any other line ends as in layout 3.
            if (!ThereAndBack) return;
            WritePoints(o, Return);
            o.Write(NewStopType ?? string.Empty);
            WritePoints(o, NewStops);
            foreach (int at in NewStopAt ?? System.Array.Empty<int>()) o.Write(at);
        }

        static void WritePoints(BinaryWriter o, float3[] points)
        {
            o.Write(points?.Length ?? 0);
            foreach (float3 p in points ?? System.Array.Empty<float3>()) WritePoint(o, p);
        }

        static float3[] ReadPoints(BinaryReader i, int extra, string what)
        {
            var points = new float3[global::OpenSquare.Core.Saving.BoundedRead.Count(i, 12 + extra, what: what)];
            for (int k = 0; k < points.Length; k++) points[k] = ReadPoint(i);
            return points;
        }

        /// <summary>The byte before the system id in layout 3; layout 2's kind byte is never it (it is at most 18 for a built-in kind).</summary>
        const byte SystemIdMark = 0xFF;

        [ProposalPayloadReader("transport.line")]
        static AddBusLineCommand ReadPayload(BinaryReader i)
        {
            float3 depot = ReadPoint(i);
            var stops = new float3[global::OpenSquare.Core.Saving.BoundedRead.Count(i, 12, what: "a line's stops")];
            for (int k = 0; k < stops.Length; k++) stops[k] = ReadPoint(i);
            int buses = i.ReadInt32();
            float radius = i.ReadSingle();
            bool editor = i.ReadBoolean(), approved = i.ReadBoolean();
            // Saved before line kinds: no kind byte, an automatic line.
            byte kind = i.BaseStream.Position < i.BaseStream.Length ? i.ReadByte() : (byte)0;
            TransitMode? mode = kind == SystemIdMark ? KindOf(global::OpenSquare.Core.Saving.BoundedRead.String(i, 64))
                : kind == 0 ? null : (TransitMode?)(kind - 1); // layout 2: a built-in kind's number, the same system today
            if (kind != SystemIdMark || i.BaseStream.Position >= i.BaseStream.Length) return new AddBusLineCommand(depot, stops, buses, radius, editor, approved, mode);
            float3[] back = ReadPoints(i, 0, "a line's way back");
            string type = global::OpenSquare.Core.Saving.BoundedRead.String(i, 64);
            float3[] added = ReadPoints(i, 4, "a line's new stops");
            var at = new int[added.Length];
            for (int k = 0; k < at.Length; k++) at[k] = i.ReadInt32();
            return new AddBusLineCommand(depot, stops, back, type, added, at, buses, radius, editor, approved, mode);
        }

        /// <summary>The kind of line a saved system id names: automatic for none, or for a system no loaded package has any more.</summary>
        static TransitMode? KindOf(string systemId) => string.IsNullOrEmpty(systemId) ? null : TransitSystems.Find(systemId)?.Mode;

        static void WritePoint(BinaryWriter o, float3 p)
        {
            o.Write(p.x);
            o.Write(p.y);
            o.Write(p.z);
        }

        static float3 ReadPoint(BinaryReader i) => new float3(i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
    }

    /// <summary>Sets how many buses a line runs.</summary>
    public sealed class SetBusLineBusesCommand : ISimCommand, IRegionalNetworkCommand, IOwnedCommand
    {
        /// <summary>A line of the region's (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.LineIsRegional(em, Number);

        /// <summary>The line's operator (issue #1410): a company's offices run their own lines.</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Line(em, Number);

        public readonly int Number;
        public readonly int Buses;

        public string Reason { get; private set; }

        public SetBusLineBusesCommand(int number, int buses)
        {
            Number = number;
            Buses = buses;
        }

        public void Apply(EntityManager entityManager, ulong tick) =>
            Reason = TransportEditor.StateLineReason(entityManager, Number)   // #893: the state's lines are asked of it
                     ?? LineContracts.Change(entityManager, Number, null, Buses, () => TransportEditor.SetLineBuses(entityManager, Number, Buses)); // #1412: a played concessionaire keeps to its contract
    }

    /// <summary>
    /// Changes how a bus line runs: its shape (loop or there and back), bus
    /// type, operator and timetable (minutes between buses at peak and
    /// off-peak; both 0 for the standard one) and its colour on the map
    /// (0xRRGGBB; 0 for its number's). Null leaves a setting alone.
    /// </summary>
    public sealed class SetBusLineServiceCommand : ISimCommand, IRegionalNetworkCommand, IOwnedCommand
    {
        /// <summary>A line of the region's (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.LineIsRegional(em, Number);

        /// <summary>
        /// The line's operator (issue #1410). Handing the line to another operator is the town's choice (its
        /// tender), not the operator's: a change of operator names no owner, so only the town's offices make it. So is a
        /// concession's shape, part of the route it was contracted to run (<see cref="CommandOwners.Route"/>, issue #1412).
        /// </summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em)
        {
            IReadOnlyList<string> line = Shape.HasValue ? CommandOwners.Route(em, Number) : CommandOwners.Line(em, Number);
            return Operator == null || (line.Count == 1 && line[0] == Core.Politics.Owners.TransitOperator(Operator)) ? line : System.Array.Empty<string>();
        }

        public readonly int Number;
        public readonly LineShape? Shape;
        public readonly string VehicleType;
        public readonly string Operator;
        public readonly int? PeakMinutes;
        public readonly int? OffPeakMinutes;
        public readonly int? Colour;

        public string Reason { get; private set; }

        public SetBusLineServiceCommand(int number, LineShape? shape = null, string vehicleType = null, string operatorId = null, int? peakMinutes = null, int? offPeakMinutes = null,
            int? colour = null)
        {
            Number = number;
            Shape = shape;
            VehicleType = vehicleType;
            Operator = operatorId;
            PeakMinutes = peakMinutes;
            OffPeakMinutes = offPeakMinutes;
            Colour = colour;
        }

        public void Apply(EntityManager entityManager, ulong tick) =>
            Reason = TransportEditor.OperatorReason(Operator)   // #893: the state's lines are asked of it; their colour stays the town's to choose
                     ?? (Shape.HasValue || VehicleType != null || Operator != null || PeakMinutes.HasValue || OffPeakMinutes.HasValue ? TransportEditor.StateLineReason(entityManager, Number) : null)
                     ?? ((PeakMinutes.HasValue || OffPeakMinutes.HasValue) && !ChangesHands(entityManager)
                         ? LineContracts.Change(entityManager, Number, line => LineContracts.With(line, PeakMinutes, OffPeakMinutes), null, () => Set(entityManager))
                         : Set(entityManager));

        string Set(EntityManager em)
        {
            bool handed = ChangesHands(em);
            if (handed && !GameSession.IsScenarioEditor)
            {
                // A line a company runs on its own account was never the town's to tender again while a person plays the company (#1414).
                string now = em.GetComponentData<BusLine>(TransportEditor.FindLine(em, Number)).OperatorId;
                if (TransitRules.Current.Operator(now)?.Kind == OperatorKind.Commercial && Simulation.Economy.CompanyBooks.IsPlayed(Simulation.Economy.CompanyBooks.OfOperator(now)))
                {
                    // TRANSLATORS: why a railway line is not handed to another operator. {0} is the name of the company that runs it on its own account
                    return Translations.T("This line is {0}'s own.", InfrastructureOwners.NameOf(now));
                }
            }

            string reason = TransportEditor.SetLineService(em, Number, Shape, VehicleType, Operator, PeakMinutes, OffPeakMinutes, Colour);
            // The town's tender: what an earlier operator agreed is over, and the line as it runs now is the new contract (issue #1412).
            if (reason == null && handed) Core.Politics.CompanyTerms.Current.ForgetLine(Number);
            return reason;
        }

        bool ChangesHands(EntityManager em)
        {
            Entity line = Operator == null ? Entity.Null : TransportEditor.FindLine(em, Number);
            return line != Entity.Null && em.GetComponentData<BusLine>(line).OperatorId != Operator;
        }
    }

    /// <summary>
    /// Turns headway holding on or off for a line, by its number (#718,
    /// <see cref="TransportEditor.SetLineHeadwayHolding"/>): on, its vehicles are
    /// held a little at stops to spread out; off, each runs on its own. On for
    /// new lines and those of older saves. A line the state runs is the state's.
    /// </summary>
    public sealed class SetLineHeadwayHoldingCommand : ISimCommand, IRegionalNetworkCommand, IOwnedCommand
    {
        /// <summary>A line of the region's (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.LineIsRegional(em, Number);

        /// <summary>The line's operator (issue #1410): a company's offices run their own lines.</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Line(em, Number);

        public readonly int Number;
        public readonly bool On;

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public SetLineHeadwayHoldingCommand(int number, bool on)
        {
            Number = number;
            On = on;
        }

        public void Apply(EntityManager entityManager, ulong tick) =>
            Reason = TransportEditor.StateLineReason(entityManager, Number) ?? TransportEditor.SetLineHeadwayHolding(entityManager, Number, On);
    }

    /// <summary>
    /// Sets where a line's fares are checked, by its number (#1549, <see cref="LineFares.SetLineFare"/>): through gates at
    /// its stations, at validators at its stops, or on board, past the driver at the front door or at every door. New
    /// lines take their mode's default in the region; lines of older saves keep today's behaviour until it is set. A line
    /// the state runs is the state's.
    /// </summary>
    public sealed class SetLineFareCheckCommand : ISimCommand, IValidatedCommand
    {
        public readonly int Number;
        public readonly StationFare Mode;
        public readonly FareBoarding Boarding;

        /// <summary>Why nothing changed (English, marked for translation), or null.</summary>
        public string Reason { get; private set; }

        public SetLineFareCheckCommand(int number, StationFare mode, FareBoarding boarding = FareBoarding.Unset)
        {
            Number = number;
            Mode = mode;
            Boarding = boarding;
        }

        public SetLineFareCheckCommand(int number, in LineFareCheck check) : this(number, check.Mode, check.Boarding)
        {
        }

        public string Validate() => CommandLimits.First(
            Mode > StationFare.Unset && Mode <= StationFare.OnBoard ? null : "Mode is not one the game knows",
            Boarding <= FareBoarding.AllDoors ? null : "Boarding is not one the game knows");

        public void Apply(EntityManager entityManager, ulong tick) =>
            Reason = TransportEditor.StateLineReason(entityManager, Number) ?? LineFares.SetLineFare(entityManager, Number, new LineFareCheck(Mode, Boarding));
    }

    /// <summary>
    /// Names a line (issue #721): a bus, tram, metro or train line, a
    /// monorail, or a ferry, cable car, funicular or helicopter shuttle line
    /// (#828), by its number; an empty name takes it off. The name is shown
    /// on stops, the map and the line's card, and is cleaned like a street's
    /// (<see cref="Core.Roads.StreetNames.Clean"/>: control characters
    /// dropped, at most <see cref="Core.Roads.StreetNames.MaxChars"/>
    /// characters). A line's colour has its own commands
    /// (<see cref="SetBusLineServiceCommand"/>, <c>SetMonorailColourCommand</c>).
    /// </summary>
    public sealed class SetTransitLineNameCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>Longest name a command may carry before it is cleaned, characters (a peer's copy is checked again).</summary>
        public const int MaxSentChars = 256;

        public readonly NamedLineKind Kind;
        public readonly int Number;
        public readonly string Name;

        /// <summary>Why it did nothing, in English for the UI to translate; null when applied.</summary>
        public string Reason { get; private set; }

        public SetTransitLineNameCommand(NamedLineKind kind, int number, string name)
        {
            Kind = kind;
            Number = number;
            Name = Core.Roads.StreetNames.Clean(name);
        }

        public string Validate() => CommandLimits.First(
            Kind <= NamedLineKind.Seaplane ? null : "Kind is not one the game knows",
            Name != null && Name.Length <= MaxSentChars ? null : "Name is missing or too long",
            Name == Core.Roads.StreetNames.Clean(Name) ? null : "Name has characters a line name may not");

        public void Apply(EntityManager entityManager, ulong tick) => Reason = TransitLineNames.Rename(entityManager, Kind, Number, Name);
    }

    /// <summary>
    /// Gives a line its own timetable, period by period for weekdays,
    /// Saturdays and Sundays (null: back to the standard one). The command
    /// keeps its own copy, so later edits to the caller's timetable do not
    /// change what it does.
    /// </summary>
    public sealed class SetBusLineTimetableCommand : ISimCommand, IRegionalNetworkCommand, IOwnedCommand
    {
        /// <summary>A line of the region's (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.LineIsRegional(em, Number);

        /// <summary>The line's operator (issue #1410): a company's offices run their own lines.</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Line(em, Number);

        public readonly int Number;
        public readonly Timetable Timetable;

        public string Reason { get; private set; }

        public SetBusLineTimetableCommand(int number, Timetable timetable)
        {
            Number = number;
            Timetable = timetable?.Clone();
        }

        public void Apply(EntityManager entityManager, ulong tick) =>
            Reason = TransportEditor.StateLineReason(entityManager, Number) // #893
                     ?? TransportEditor.TimetableProblem(Timetable)
                     ?? LineContracts.Change(entityManager, Number, line => Timetable ?? LineContracts.With(line, 0, 0), null,
                         () => TransportEditor.SetLineTimetable(entityManager, Number, Timetable)); // #1412
    }

    /// <summary>
    /// Gives a line a mixed fleet (issue #190): besides its own vehicle type,
    /// these types and how many of each (empty: all of its own). Its own type
    /// runs the rest of its vehicles. See <see cref="TransportEditor.SetLineMix"/>.
    /// </summary>
    public sealed class SetBusLineMixCommand : ISimCommand, IRegionalNetworkCommand, IOwnedCommand
    {
        /// <summary>A line of the region's (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.LineIsRegional(em, Number);

        /// <summary>The line's operator (issue #1410): a company's offices run their own lines.</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Line(em, Number);

        public readonly int Number;
        public readonly (string type, int count)[] Mix;

        public string Reason { get; private set; }

        public SetBusLineMixCommand(int number, IEnumerable<(string type, int count)> mix)
        {
            Number = number;
            Mix = mix == null ? new (string, int)[0] : new List<(string, int)>(mix).ToArray();
        }

        public void Apply(EntityManager entityManager, ulong tick) =>
            Reason = TransportEditor.StateLineReason(entityManager, Number) ?? TransportEditor.SetLineMix(entityManager, Number, Mix); // #893
    }

    /// <summary>Gives a line a new list of stops, in order, by position: to add, drop or reorder stops.</summary>
    public sealed class SetBusLineStopsCommand : ISimCommand, IRegionalNetworkCommand, IOwnedCommand
    {
        /// <summary>A line of the region's (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.LineIsRegional(em, Number);

        /// <summary>The line's operator (issue #1410), but a concession's route is the town's (issue #1412).</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Route(em, Number);

        public readonly int Number;
        public readonly float3[] Stops;
        public readonly float Radius;

        public string Reason { get; private set; }

        public SetBusLineStopsCommand(int number, IEnumerable<float3> stops, float radius = 4f)
        {
            Number = number;
            Stops = new List<float3>(stops).ToArray();
            Radius = radius;
        }

        public void Apply(EntityManager entityManager, ulong tick) =>
            Reason = TransportEditor.StateLineReason(entityManager, Number) ?? TransportEditor.SetLineStops(entityManager, Number, Stops, Radius); // #893
    }

    /// <summary>
    /// Sends a coach line out of the map by the road end at the map edge
    /// nearest <see cref="At"/>, to a town <see cref="DistanceKm"/> beyond (0:
    /// the line's, or the default); null <see cref="At"/> keeps it in town (#185).
    /// <see cref="Near"/> is for the end a line through the map comes in by (#1414).
    /// </summary>
    public sealed class SetBusLineOutsideCommand : ISimCommand, IRegionalNetworkCommand, IOwnedCommand
    {
        /// <summary>A line of the region's (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.LineIsRegional(em, Number);

        /// <summary>The line's operator (issue #1410), but a concession's route is the town's (issue #1412).</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Route(em, Number);

        public readonly int Number;
        public readonly float3? At;
        public readonly int DistanceKm;

        /// <summary>The first of the two ends of a line through the map (#1414), not the far one.</summary>
        public readonly bool Near;

        public string Reason { get; private set; }

        public SetBusLineOutsideCommand(int number, float3? at, int distanceKm = 0, bool near = false)
        {
            Near = near;
            Number = number;
            At = at;
            DistanceKm = distanceKm;
        }

        public void Apply(EntityManager entityManager, ulong tick) =>
            Reason = TransportEditor.StateLineReason(entityManager, Number) ?? TransportEditor.SetLineOutside(entityManager, Number, At, DistanceKm, Near); // #893
    }

    /// <summary>
    /// Splits a line whose way is cut in two, each part run from a depot that reaches it, until its way is whole again
    /// (#1816, <see cref="TransportEditor.SplitLineInTwo"/>). Refused, with <see cref="Reason"/>, where no depots do.
    /// </summary>
    public sealed class SplitBusLineCommand : ISimCommand, IRegionalNetworkCommand, IOwnedCommand
    {
        /// <summary>A line of the region's (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.LineIsRegional(em, Number);

        /// <summary>The line's operator (issue #1410), but a concession's route is the town's (issue #1412).</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Route(em, Number);

        public readonly int Number;

        public string Reason { get; private set; }

        public SplitBusLineCommand(int number) => Number = number;

        public void Apply(EntityManager entityManager, ulong tick) =>
            Reason = TransportEditor.StateLineReason(entityManager, Number) ?? TransportEditor.SplitLineInTwo(entityManager, Number);
    }

    /// <summary>Closes a bus line; its buses finish the leg they are on and go no further.</summary>
    public sealed class RemoveBusLineCommand : ISimCommand, IRegionalNetworkCommand, IOwnedCommand
    {
        /// <summary>A line of the region's (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.LineIsRegional(em, Number);

        /// <summary>The line's operator (issue #1410), but a concession's route is the town's (issue #1412).</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Route(em, Number);

        public readonly int Number;

        public bool Removed { get; private set; }

        public RemoveBusLineCommand(int number)
        {
            Number = number;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Removed = TransportEditor.StateLineReason(entityManager, Number) == null && TransportEditor.RemoveLine(entityManager, Number); // #893: the state closes its own
            if (Removed) Core.Politics.CompanyTerms.Current.ForgetLine(Number); // #1412
        }
    }

    /// <summary>
    /// Buys transit vehicles of one type for an operator's fleet (the
    /// municipal company's by default), idle until a line of that type needs
    /// them (issue #188). Lines also buy what they lack on their own; this is
    /// for stocking up. Refused, with <see cref="Reason"/>, when the vehicle is
    /// not on sale or the city cannot afford it.
    /// </summary>
    public sealed class BuyTransitVehiclesCommand : ISimCommand, IOwnedCommand
    {
        /// <summary>The operator whose fleet it stocks (issue #1410).</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Operator(Operator);

        public readonly string VehicleType;
        public readonly string Operator;
        public readonly int Count;

        public string Reason { get; private set; }

        public BuyTransitVehiclesCommand(string vehicleType, int count = 1, string operatorId = null)
        {
            VehicleType = vehicleType;
            Count = count;
            Operator = operatorId;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            TransportSystem transport = TransportSystem.Of(entityManager.World);
            Reason = transport == null ? Translations.Mark("There is no transport here.") : transport.BuyVehicles(VehicleType, Operator, Count);
        }
    }

    /// <summary>
    /// Sells fleet vehicles by fleet number (issue #188); the city is paid what
    /// its own are worth. A line that loses one buys a new one in its place, so
    /// selling an old vehicle in service replaces it.
    /// </summary>
    public sealed class SellTransitVehiclesCommand : ISimCommand, IOwnedCommand
    {
        /// <summary>The operators of the vehicles sold (issue #1410).</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Vehicles(em, Vehicles);

        public readonly int[] Vehicles;

        public int Sold { get; private set; }
        public long Cents { get; private set; }

        public SellTransitVehiclesCommand(IEnumerable<int> vehicles)
        {
            Vehicles = new List<int>(vehicles).ToArray();
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            TransportSystem transport = TransportSystem.Of(entityManager.World);
            if (transport != null)
            {
                (int sold, long cents) = transport.SellVehicles(Vehicles);
                Sold = sold;
                Cents = cents;
            }
        }
    }

    /// <summary>
    /// Auto-replace (issue #719): from the next day on, the worn vehicles of
    /// <see cref="From"/> of <see cref="Operator"/>'s fleet (the city's own
    /// company's when null; a concessionaire's since issue #1412) are sold and <see cref="To"/> (the same
    /// type, or another that fits its lines) bought in their place; a null or
    /// empty <see cref="To"/> keeps them. Refused, with <see cref="Reason"/>,
    /// when the model does not fit or is not on sale.
    /// </summary>
    public sealed class SetFleetRenewalCommand : ISimCommand, IValidatedCommand, IOwnedCommand
    {
        /// <summary>The operator whose fleet it renews (issue #1410).</summary>
        public IReadOnlyList<string> OwnersIn(EntityManager em) => CommandOwners.Operator(Operator);

        /// <summary>The longest vehicle type id a command may carry.</summary>
        public const int MaxIdChars = 128;

        public readonly string From;
        public readonly string To;

        /// <summary>The operator whose worn vehicles they are; null for the municipal company.</summary>
        public readonly string Operator;

        public string Reason { get; private set; }

        public SetFleetRenewalCommand(string from, string to, string operatorId = null)
        {
            From = from;
            To = to;
            Operator = operatorId;
        }

        public string Validate() => CommandLimits.First(
            From != null && From.Length <= MaxIdChars ? null : "From is missing or too long",
            To == null || To.Length <= MaxIdChars ? null : "To is too long",
            Operator == null || Operator.Length <= MaxIdChars ? null : "Operator is too long");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            TransportSystem transport = TransportSystem.Of(entityManager.World);
            Reason = transport == null ? Translations.Mark("There is no transport here.") : transport.SetRenewal(From, To, Operator);
        }
    }

    /// <summary>
    /// Chooses the train a freight yard sends out (issue #919): a freight
    /// locomotive and the wagons it hauls, by full asset id, from the loaded
    /// stock on sale that fits the yard's gauge and power
    /// (<see cref="FreightTrains.Refusal"/>); both empty puts back the container
    /// train. The yard is the one at <see cref="Point"/>. The freight services
    /// are made again with it. Refused, with <see cref="Reason"/>, when there is
    /// no yard there or the stock does not fit.
    /// </summary>
    public sealed class SetFreightYardTrainCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>How near the yard's footprint <see cref="Point"/> must be, metres.</summary>
        public const float Reach = 5f;

        public readonly float2 Point;
        public readonly string Locomotive;
        public readonly string Wagons;

        public string Reason { get; private set; }

        /// <summary>The yard changed; null when refused.</summary>
        public Entity Yard { get; private set; }

        public SetFreightYardTrainCommand(float2 point, string locomotive, string wagons)
        {
            Point = point;
            Locomotive = locomotive ?? string.Empty;
            Wagons = wagons ?? string.Empty;
        }

        public string Validate() => CommandLimits.First(
            math.all(math.isfinite(Point)) ? null : "Point is not a number",
            Locomotive == null || Locomotive.Length == 0 || FreightTrains.ValidId(Locomotive) ? null : "Locomotive is too long",
            Wagons == null || Wagons.Length == 0 || FreightTrains.ValidId(Wagons) ? null : "Wagons is too long",
            string.IsNullOrEmpty(Locomotive) == string.IsNullOrEmpty(Wagons) ? null : "Locomotive and Wagons go together");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity yard = Simulation.Freight.YardConversion.FindStanding(entityManager, new float3(Point.x, 0f, Point.y), Reach, t => t.IsFreightYard);
            if (yard == Entity.Null)
            {
                Reason = Translations.Mark("There is no freight yard there.");
                return;
            }

            YardTrack track = TransportSystem.TrackOf(entityManager, yard, Simulation.Traffic.TrafficSystem.Of(entityManager.World));
            long? today = AssetCalendar.TryNow(entityManager, out long calendarMs) && calendarMs > 0 ? calendarMs : (long?)null;
            Reason = FreightTrains.Refusal(Core.Assets.AssetCatalog.Current, Locomotive, Wagons, track, today);
            if (Reason != null)
            {
                return;
            }

            if (string.IsNullOrEmpty(Locomotive))
            {
                if (entityManager.HasComponent<FreightYardTrain>(yard)) entityManager.RemoveComponent<FreightYardTrain>(yard);
            }
            else
            {
                var train = new FreightYardTrain { Locomotive = Locomotive, Wagons = Wagons };
                if (entityManager.HasComponent<FreightYardTrain>(yard)) entityManager.SetComponentData(yard, train);
                else entityManager.AddComponentData(yard, train);
            }

            Yard = yard;
            TransportEditor.Touch(entityManager);
        }
    }

    /// <summary>
    /// Sets the gauge and power a freight yard's trains work on (#919), or
    /// gives it back the track nearest it (<see cref="Nearest"/>). A gauge the
    /// rules do not know is refused. A train the yard sends out that no longer
    /// fits is cleared (<see cref="ClearedTrain"/>): it sends the container train.
    /// </summary>
    public sealed class SetFreightYardTrackCommand : ISimCommand, IValidatedCommand
    {
        public readonly float2 Point;

        /// <summary>Back to the track nearest the yard; the rest is then not read.</summary>
        public readonly bool Nearest;

        public readonly int GaugeMm;
        public readonly bool Wired;
        public readonly bool ThirdRail;

        public string Reason { get; private set; }

        /// <summary>The yard changed; null when refused.</summary>
        public Entity Yard { get; private set; }

        /// <summary>Whether the yard's chosen train no longer fitted and was cleared.</summary>
        public bool ClearedTrain { get; private set; }

        public SetFreightYardTrackCommand(float2 point, bool nearest, int gaugeMm, bool wired, bool thirdRail)
        {
            Point = point;
            Nearest = nearest;
            GaugeMm = gaugeMm;
            Wired = wired;
            ThirdRail = thirdRail;
        }

        /// <summary>Back to the track nearest the yard at <paramref name="point"/>.</summary>
        public static SetFreightYardTrackCommand ToNearest(float2 point) => new SetFreightYardTrackCommand(point, true, 0, false, false);

        public string Validate() => CommandLimits.First(
            math.all(math.isfinite(Point)) ? null : "Point is not a number",
            Nearest || (GaugeMm >= YardTrack.MinGaugeMm && GaugeMm <= YardTrack.MaxGaugeMm) ? null : "GaugeMm is out of range");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity yard = Simulation.Freight.YardConversion.FindStanding(entityManager, new float3(Point.x, 0f, Point.y), SetFreightYardTrainCommand.Reach, t => t.IsFreightYard);
            if (yard == Entity.Null)
            {
                Reason = Translations.Mark("There is no freight yard there.");
                return;
            }

            if (!Nearest && !FreightTrains.YardGauges(Core.Rail.RailRules.Current).Contains(GaugeMm))
            {
                Reason = Translations.Mark("The rules have no railways of that gauge.");
                return;
            }

            if (Nearest)
            {
                if (entityManager.HasComponent<FreightYardTrack>(yard)) entityManager.RemoveComponent<FreightYardTrack>(yard);
            }
            else
            {
                var set = new FreightYardTrack { GaugeMm = GaugeMm, Wired = Wired, ThirdRail = ThirdRail };
                if (entityManager.HasComponent<FreightYardTrack>(yard)) entityManager.SetComponentData(yard, set);
                else entityManager.AddComponentData(yard, set);
            }

            // A train that no longer fits the yard's track is cleared; one only off sale now stays.
            if (entityManager.HasComponent<FreightYardTrain>(yard))
            {
                FreightYardTrain train = entityManager.GetComponentData<FreightYardTrain>(yard);
                YardTrack track = TransportSystem.TrackOf(entityManager, yard, Simulation.Traffic.TrafficSystem.Of(entityManager.World));
                if (!FreightTrains.StillFits(Core.Assets.AssetCatalog.Current, train.Locomotive.ToString(), train.Wagons.ToString(), track))
                {
                    entityManager.RemoveComponent<FreightYardTrain>(yard);
                    ClearedTrain = true;
                }
            }

            Yard = yard;
            TransportEditor.Touch(entityManager);
        }
    }
}
