using System.Collections.Generic;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Freight;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Freight;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Draws a loading place (#1363). With <see cref="Host"/> <see cref="LoadingHost.Track"/> or <see cref="LoadingHost.Platform"/>
    /// it lies beside the track nearest <see cref="TrackPoint"/>, or on the drawn platform there, from <see cref="From"/> to
    /// <see cref="To"/> metres along it on <see cref="Side"/> (+1 right, -1 left, 0 both: a trailer transfer),
    /// <see cref="Width"/> wide; with <see cref="LoadingHost.Ground"/> it is a rectangle by a road. Free in the scenario editor.
    /// </summary>
    public sealed class DrawLoadingPlaceCommand : ISimCommand, IValidatedCommand
    {
        public readonly LoadingHost Host;
        public readonly float3 TrackPoint;
        public readonly float From;
        public readonly float To;
        public readonly sbyte Side;
        public readonly float Width;

        /// <summary>On the ground: its centre, its front and depth, and its yaw in degrees.</summary>
        public readonly float2 Centre;
        public readonly float2 Size;
        public readonly float Yaw;
        public readonly LoadingPlaceKind Kind;
        public readonly PlaceFlags Flags;
        public readonly TankProduct Product;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>Where it stands as built, for undo; empty when nothing was built.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        /// <summary>What its undo needs when it made several terminals one (#2123), kept with the undo's proof (<see cref="UndoLedger"/>); null otherwise.</summary>
        [Net.NotSent] public byte[] Joined { get; private set; }

        /// <summary>Beside a track; a parcel platform on the drawn platform beside it, whose width it takes.</summary>
        public DrawLoadingPlaceCommand(float3 trackPoint, float from, float to, sbyte side, float width, LoadingPlaceKind kind, PlaceFlags flags, TankProduct product)
            : this(kind == LoadingPlaceKind.ParcelPlatform ? LoadingHost.Platform : LoadingHost.Track, trackPoint, from, to, side, width, float2.zero, float2.zero, 0f, kind, flags, product,
                Core.GameSession.IsScenarioEditor)
        {
        }

        /// <summary>On the ground by a road.</summary>
        public DrawLoadingPlaceCommand(float2 centre, float2 size, float yaw, LoadingPlaceKind kind, PlaceFlags flags)
            : this(LoadingHost.Ground, float3.zero, 0f, 0f, 0, 0f, centre, size, yaw, kind, flags, TankProduct.None, Core.GameSession.IsScenarioEditor)
        {
        }

        public DrawLoadingPlaceCommand(LoadingHost host, float3 trackPoint, float from, float to, sbyte side, float width, float2 centre, float2 size, float yaw, LoadingPlaceKind kind, PlaceFlags flags, TankProduct product, bool editor)
        {
            Host = host;
            TrackPoint = trackPoint;
            From = from;
            To = to;
            Side = side;
            Width = width;
            Centre = centre;
            Size = size;
            Yaw = yaw;
            Kind = kind;
            Flags = flags;
            Product = product;
            Editor = editor;
        }

        public string Validate() =>
            (System.Array.IndexOf(LoadingPlaceKinds.Drawn, Kind) >= 0 ? null : $"loading place kind {(byte)Kind} cannot be drawn") ?? FreightLimits.Flags(Flags) ?? FreightLimits.Product(Product) ??
            FreightLimits.Place("track point", TrackPoint) ?? CommandLimits.Range("loading place start", From, 0f, FreightLimits.MaxLength) ??
            CommandLimits.Range("loading place end", To, 0f, FreightLimits.MaxLength) ?? (Side >= -1 && Side <= 1 ? null : $"loading place side {Side} is not -1, 0 or 1") ??
            CommandLimits.Range("loading place width", Width, 0f, FreightLimits.MaxSize) ?? FreightLimits.Place("loading place centre", Centre) ?? FreightLimits.Yaw(Yaw) ??
            (Host == LoadingHost.Ground ? FreightLimits.Size("loading place", Size)
                : Host == LoadingHost.Track || Host == LoadingHost.Platform ? FreightLimits.Place("loading place size", Size) : $"loading place host {(byte)Host} cannot be drawn on");

        /// <summary>What this asks for, as the tool asks it (<see cref="FreightQueries.Check"/>, <see cref="FreightQueries.CheckGround"/>).</summary>
        public LoadingPlaceRequest Request => new LoadingPlaceRequest
        {
            Kind = Kind, Flags = Flags, Product = Product, Host = Host, From = From, To = To, Side = Side, Width = Width, Ground = FreightQueries.GroundOf(Centre, Size, Yaw),
        };

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity segment = Entity.Null;
            if (Host != LoadingHost.Ground)
            {
                segment = RoadNetworkEditor.FindSegment(entityManager, TrackPoint, RoadSpec.SnapRadius, out _, TrackNetwork.Rail);
                if (segment == Entity.Null)
                {
                    Reason = FreightQueries.NoTrack;
                    return;
                }
            }

            LoadingPlacePlan plan = Host == LoadingHost.Ground ? FreightQueries.CheckGround(entityManager, Request)
                : Host == LoadingHost.Platform ? FreightQueries.CheckPlatform(entityManager, segment, Request) : FreightQueries.Check(entityManager, segment, Request);
            Core.Forestry.ForestStands.Felling wood = FreightQueries.WoodOf(entityManager, segment, plan); // #1823
            Reason = plan.Allowed ? FreightCharges.Refusal(plan.CostCents + Simulation.Zoning.WoodlandWorks.FeeCents(wood), Editor) : plan.Reason;
            if (Reason != null) return;
            long paid = EconomySession.Current?.Budget != null && !Editor ? plan.CostCents : 0;
            Entity place = FreightEditor.AddPlace(entityManager, segment, plan, FreightQueries.ValueOf(plan), paid, plan.FirmBuilding, out byte[] joined);
            if (place == Entity.Null) return;
            Joined = joined;
            Simulation.Zoning.WoodlandWorks.FellForCity(wood, Editor);
            float3 middle = FreightQueries.Middle(entityManager, place);
            CostCents = FreightCharges.Pay(plan.CostCents, Editor, ProjectName, middle);
            Core.Networks.NetworkBuilt.Stamp(entityManager, place, CostCents);
            UndoPoints = new[] { middle };
            if (joined != null) FreightEditor.RunNow(entityManager);
        }

        // TRANSLATORS: What a place where goods change between train and lorry is called in the city's list of projects.
        internal static readonly string ProjectName = Translations.Mark("Loading place");
    }

    /// <summary>Moves the ends or the width of the loading place at <see cref="Point"/> (#1363), checked again as it would stand; a bigger one costs the difference, a smaller one gives nothing back.</summary>
    public sealed class ResizeLoadingPlaceCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly float From;
        public readonly float To;
        public readonly float Width;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>Where it stands after the change, twice (two points: a resize's undo), or empty.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public ResizeLoadingPlaceCommand(float3 point, float from, float to, float width)
            : this(point, from, to, width, Core.GameSession.IsScenarioEditor)
        {
        }

        public ResizeLoadingPlaceCommand(float3 point, float from, float to, float width, bool editor)
        {
            Point = point;
            From = from;
            To = to;
            Width = width;
            Editor = editor;
        }

        public string Validate() =>
            // On the ground they are from its present left end, which may move out; CheckResize refuses it beside a track.
            FreightLimits.Place("loading place point", Point) ?? CommandLimits.Range("loading place start", From, -FreightLimits.MaxLength, FreightLimits.MaxLength) ??
            CommandLimits.Range("loading place end", To, -FreightLimits.MaxLength, FreightLimits.MaxLength) ?? CommandLimits.Range("loading place width", Width, 0f, FreightLimits.MaxSize);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity place = FreightQueries.At<LoadingPlace>(entityManager, Point, FreightLimits.Reach);
            if (place == Entity.Null)
            {
                Reason = RemoveLoadingPlaceCommand.NoPlace;
                return;
            }

            LoadingPlacePlan plan = FreightQueries.CheckResize(entityManager, place, From, To, Width);
            Core.Forestry.ForestStands.Felling wood = FreightQueries.WoodOf(entityManager, entityManager.GetComponentData<LoadingPlace>(place).Segment, plan); // #1823
            Reason = plan.Allowed ? FreightCharges.Refusal(plan.CostCents + Simulation.Zoning.WoodlandWorks.FeeCents(wood), Editor) : plan.Reason;
            if (Reason != null) return;
            LoadingPlace before = entityManager.GetComponentData<LoadingPlace>(place);
            long paid = EconomySession.Current?.Budget != null && !Editor ? plan.CostCents : 0;
            FreightEditor.Reshape(entityManager, place, plan, FreightQueries.ValueOf(plan), before.PaidCents + paid);
            Simulation.Zoning.WoodlandWorks.FellForCity(wood, Editor);
            float3 middle = FreightQueries.Middle(entityManager, place);
            CostCents = FreightCharges.Pay(plan.CostCents, Editor, DrawLoadingPlaceCommand.ProjectName, middle);
            FreightBuilds.Note(entityManager, place, new FreightPlaceResize { CalendarMs = Simulation.Stations.PlatformBuilds.CalendarMs(entityManager), PaidCents = CostCents, Before = before });
            UndoPoints = new[] { middle, middle };
        }
    }

    /// <summary>Takes away the loading place at <see cref="Point"/> (#1363).</summary>
    public sealed class RemoveLoadingPlaceCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 Point;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        /// <summary>What puts it back as it stood, or null when nothing was removed: the proof its undo needs (<see cref="UndoLedger"/>).</summary>
        [Net.NotSent] public RestoreAreaFreightCommand Remake { get; private set; }

        public RemoveLoadingPlaceCommand(float3 point)
            : this(point, Core.GameSession.IsScenarioEditor)
        {
        }

        public RemoveLoadingPlaceCommand(float3 point, bool editor)
        {
            Point = point;
            Editor = editor;
        }

        public string Validate() =>
            FreightLimits.Place("loading place point", Point);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity found = FreightQueries.At<LoadingPlace>(entityManager, Point, FreightLimits.Reach);
            if (found == Entity.Null) Reason = NoPlace;
            else
            {
                Remake = RestoreAreaFreightCommand.Of(entityManager, found);
                FreightEditor.Remove(entityManager, found);
            }
        }

        // TRANSLATORS: why nothing was removed or resized: the player pointed where no goods are loaded.
        internal static readonly string NoPlace = Translations.Mark("There is no loading place there.");
    }

    /// <summary>
    /// Builds a place where goods wait (#1363): a stack, a pile, a shed of <see cref="Size"/>, or a silo or tank of
    /// <see cref="Step"/> tonnes or cubic metres. It joins the terminal beside it.
    /// </summary>
    public sealed class PlaceFreightStorageCommand : ISimCommand, IValidatedCommand
    {
        public readonly float2 Centre;
        public readonly float2 Size;
        public readonly float Yaw;
        public readonly FreightStorageKind Kind;
        public readonly int Step;
        public readonly TankProduct Product;
        public readonly PlaceFlags Flags;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        /// <summary>What its undo needs when it made several terminals one (#2123), kept with the undo's proof (<see cref="UndoLedger"/>); null otherwise.</summary>
        [Net.NotSent] public byte[] Joined { get; private set; }

        public PlaceFreightStorageCommand(float2 centre, float2 size, float yaw, FreightStorageKind kind, int step, TankProduct product, PlaceFlags flags)
            : this(centre, size, yaw, kind, step, product, flags, Core.GameSession.IsScenarioEditor)
        {
        }

        public PlaceFreightStorageCommand(float2 centre, float2 size, float yaw, FreightStorageKind kind, int step, TankProduct product, PlaceFlags flags, bool editor)
        {
            Centre = centre;
            Size = size;
            Yaw = yaw;
            Kind = kind;
            Step = step;
            Product = product;
            Flags = flags;
            Editor = editor;
        }

        public string Validate() =>
            (Kind != FreightStorageKind.None && FreightStorageKinds.IsValid(Kind) ? null : $"freight storage kind {(byte)Kind} is unknown") ?? FreightLimits.Place("freight storage centre", Centre) ??
            FreightLimits.Size("freight storage", Size) ?? FreightLimits.Yaw(Yaw) ?? CommandLimits.Range("freight storage step", (long)Step, 0, 1_000_000) ??
            FreightLimits.Product(Product) ?? FreightLimits.Flags(Flags);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            FreightPartPlan plan = FreightQueries.CheckStorage(entityManager, new StorageRequest { Kind = Kind, Flags = Flags, Product = Product, Step = Step, Ground = FreightQueries.GroundOf(Centre, Size, Yaw) });
            Core.Forestry.ForestStands.Felling wood = FreightQueries.WoodOf(plan); // #1823
            Reason = plan.Allowed ? FreightCharges.Refusal(plan.CostCents + Simulation.Zoning.WoodlandWorks.FeeCents(wood), Editor) : plan.Reason;
            if (Reason != null) return;
            long paid = EconomySession.Current?.Budget != null && !Editor ? plan.CostCents : 0;
            Entity store = FreightEditor.AddStorage(entityManager, new FreightStorage
            {
                Kind = Kind, Flags = Flags, Product = Product, Centre = plan.Ground.Centre, Size = plan.Ground.HalfSize * 2f, Yaw = Yaw, Step = Step, ValueCents = plan.ValueCents, PaidCents = paid,
            }, out byte[] joined);
            if (store == Entity.Null) return;
            Joined = joined;
            Simulation.Zoning.WoodlandWorks.FellForCity(wood, Editor);
            float3 middle = FreightQueries.Middle(entityManager, store);
            // TRANSLATORS: What a store at a goods terminal (a container stack, a silo, a tank, a shed) is called in the city's list of projects.
            CostCents = FreightCharges.Pay(plan.CostCents, Editor, Translations.Mark("Goods store"), middle);
            Core.Networks.NetworkBuilt.Stamp(entityManager, store, CostCents);
            UndoPoints = new[] { middle };
            if (joined != null) FreightEditor.RunNow(entityManager);
        }
    }

    /// <summary>Takes away the freight store at <see cref="Point"/> (#1363).</summary>
    public sealed class RemoveFreightStorageCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 Point;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        /// <summary>What puts it back as it stood, or null when nothing was removed: the proof its undo needs (<see cref="UndoLedger"/>).</summary>
        [Net.NotSent] public RestoreAreaFreightCommand Remake { get; private set; }

        public RemoveFreightStorageCommand(float3 point)
            : this(point, Core.GameSession.IsScenarioEditor)
        {
        }

        public RemoveFreightStorageCommand(float3 point, bool editor)
        {
            Point = point;
            Editor = editor;
        }

        public string Validate() =>
            FreightLimits.Place("freight storage point", Point);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity found = FreightQueries.At<FreightStorage>(entityManager, Point, FreightLimits.Reach);
            if (found == Entity.Null) Reason = NoStore;
            else
            {
                Remake = RestoreAreaFreightCommand.Of(entityManager, found);
                FreightEditor.Remove(entityManager, found);
            }
        }

        // TRANSLATORS: why nothing was removed: the player pointed where there is no store (stack, silo, tank, shed) of a goods terminal.
        internal static readonly string NoStore = Translations.Mark("No goods are stored there.");
    }

    /// <summary>Builds another part of a freight terminal (#1363): its lorry gate, with <see cref="Lanes"/> lanes.</summary>
    public sealed class PlaceTerminalPartCommand : ISimCommand, IValidatedCommand
    {
        public readonly float2 Centre;
        public readonly float Yaw;
        public readonly TerminalPartKind Kind;
        public readonly int Lanes;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        /// <summary>What its undo needs when it made several terminals one (#2123), kept with the undo's proof (<see cref="UndoLedger"/>); null otherwise.</summary>
        [Net.NotSent] public byte[] Joined { get; private set; }

        public PlaceTerminalPartCommand(float2 centre, float yaw, TerminalPartKind kind, int lanes)
            : this(centre, yaw, kind, lanes, Core.GameSession.IsScenarioEditor)
        {
        }

        public PlaceTerminalPartCommand(float2 centre, float yaw, TerminalPartKind kind, int lanes, bool editor)
        {
            Centre = centre;
            Yaw = yaw;
            Kind = kind;
            Lanes = lanes;
            Editor = editor;
        }

        public string Validate() =>
            (Kind == TerminalPartKind.Gate ? null : $"terminal part kind {(byte)Kind} cannot be built") ?? FreightLimits.Place("terminal part centre", Centre) ??
            FreightLimits.Yaw(Yaw) ?? CommandLimits.Range("gate lanes", (long)Lanes, 1, 32);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            FreightPartPlan plan = FreightQueries.CheckGate(entityManager, Centre, Yaw, Lanes);
            Core.Forestry.ForestStands.Felling wood = FreightQueries.WoodOf(plan); // #1823
            Reason = plan.Allowed ? FreightCharges.Refusal(plan.CostCents + Simulation.Zoning.WoodlandWorks.FeeCents(wood), Editor) : plan.Reason;
            if (Reason != null) return;
            long paid = EconomySession.Current?.Budget != null && !Editor ? plan.CostCents : 0;
            Entity gate = FreightEditor.AddPart(entityManager, new TerminalPart { Kind = Kind, Centre = Centre, Yaw = Yaw, Lanes = (byte)Lanes, ValueCents = plan.ValueCents, PaidCents = paid }, out byte[] joined);
            if (gate == Entity.Null) return;
            Joined = joined;
            Simulation.Zoning.WoodlandWorks.FellForCity(wood, Editor);
            float3 middle = FreightQueries.Middle(entityManager, gate);
            // TRANSLATORS: What the gate for lorries at a goods terminal is called in the city's list of projects.
            CostCents = FreightCharges.Pay(plan.CostCents, Editor, Translations.Mark("Lorry gate"), middle);
            Core.Networks.NetworkBuilt.Stamp(entityManager, gate, CostCents);
            UndoPoints = new[] { middle };
            if (joined != null) FreightEditor.RunNow(entityManager);
        }
    }

    /// <summary>Takes away the terminal part at <see cref="Point"/> (#1363).</summary>
    public sealed class RemoveTerminalPartCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 Point;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        /// <summary>What puts it back as it stood, or null when nothing was removed: the proof its undo needs (<see cref="UndoLedger"/>).</summary>
        [Net.NotSent] public RestoreAreaFreightCommand Remake { get; private set; }

        public RemoveTerminalPartCommand(float3 point)
            : this(point, Core.GameSession.IsScenarioEditor)
        {
        }

        public RemoveTerminalPartCommand(float3 point, bool editor)
        {
            Point = point;
            Editor = editor;
        }

        public string Validate() =>
            FreightLimits.Place("terminal part point", Point);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity found = FreightQueries.At<TerminalPart>(entityManager, Point, FreightLimits.Reach);
            if (found == Entity.Null) Reason = NoPart;
            else
            {
                Remake = RestoreAreaFreightCommand.Of(entityManager, found);
                FreightEditor.Remove(entityManager, found);
            }
        }

        // TRANSLATORS: why nothing was removed: the player pointed where there is no gate for a goods terminal's lorries.
        internal static readonly string NoPart = Translations.Mark("There is no lorry gate there.");
    }

    /// <summary>How the points to the line of the terminal numbered <see cref="Terminal"/> are worked (#1363): by hand at a ground frame, which holds the line, or from the signal box. A dearer one costs the difference.</summary>
    public sealed class SetTerminalConnectionCommand : ISimCommand, IValidatedCommand
    {
        public readonly int Terminal;
        public readonly YardConnection Connection;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public SetTerminalConnectionCommand(int terminal, YardConnection connection)
            : this(terminal, connection, Core.GameSession.IsScenarioEditor)
        {
        }

        public SetTerminalConnectionCommand(int terminal, YardConnection connection, bool editor)
        {
            Terminal = terminal;
            Connection = connection;
            Editor = editor;
        }

        public string Validate() =>
            FreightLimits.Terminal(Terminal) ?? (Connection == YardConnection.GroundFrame || Connection == YardConnection.Signalled ? null : $"terminal connection {(byte)Connection} cannot be chosen");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity terminal = FreightQueries.TerminalByNumber(entityManager, Terminal);
            if (terminal == Entity.Null)
            {
                Reason = NoTerminal;
                return;
            }

            FreightTerminal t = entityManager.GetComponentData<FreightTerminal>(terminal);
            if (t.Connection == Connection) return;
            if (FreightQueries.IsParcels(entityManager, terminal))
            {
                Reason = NoPoints;
                return;
            }

            long cost = FreightPartChecks.ConnectionChangeCents(t.Connection, Connection);
            Reason = FreightCharges.Refusal(cost, Editor);
            if (Reason != null) return;
            // TRANSLATORS: What the points and signals between a goods terminal and the railway line are called in the city's list of projects.
            CostCents = FreightCharges.Pay(cost, Editor, Translations.Mark("Connection to the line"), new float3(t.GateX, 0f, t.GateZ));
            FreightEditor.SetConnection(entityManager, terminal, Connection);
        }

        // TRANSLATORS: why a goods terminal's settings were not changed: it was removed in the meantime.
        internal static readonly string NoTerminal = Translations.Mark("That goods terminal is gone.");
        // TRANSLATORS: why a terminal for parcels was given no points (where a track leaves the line): its trains stop at a station platform, on the line itself.
        public static readonly string NoPoints = Translations.Mark("Parcel trains stop on the line itself: there are no points to work");
    }

    /// <summary>
    /// Whether the terminal numbered <see cref="Terminal"/> takes dangerous goods (#1695): the mark is put on each of its loading
    /// places and stores that can have it and stands far enough from buildings, public roads and other parts, or taken off all.
    /// Free, as the mark is when a part is drawn.
    /// </summary>
    public sealed class SetDangerousGoodsCommand : ISimCommand, IValidatedCommand
    {
        public readonly int Terminal;
        public readonly bool Takes;

        public string Reason { get; private set; }

        /// <summary>Where each part changed stands, for undo; empty when none was.</summary>
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public SetDangerousGoodsCommand(int terminal, bool takes)
        {
            Terminal = terminal;
            Takes = takes;
        }

        public string Validate() => FreightLimits.Terminal(Terminal);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity terminal = FreightQueries.TerminalByNumber(entityManager, Terminal);
            if (terminal == Entity.Null)
            {
                Reason = SetTerminalConnectionCommand.NoTerminal;
                return;
            }

            List<Entity> changed = FreightEditor.SetDangerousGoods(entityManager, terminal, Takes, out string reason);
            Reason = reason;
            UndoPoints = changed.ConvertAll(e => FreightQueries.Middle(entityManager, e)).ToArray();
        }
    }

    /// <summary>
    /// The train a terminal sends and when it is open (#1363): <see cref="Loco"/> and <see cref="Wagon"/> by their full ids, both
    /// empty for the train the game picks; <see cref="Days"/> has a bit for each day of the week, Monday the first.
    /// </summary>
    public sealed class SetTerminalTrainCommand : ISimCommand, IValidatedCommand
    {
        public readonly int Terminal;
        public readonly string Loco;
        public readonly string Wagon;
        public readonly int OpenMinute;
        public readonly int CloseMinute;
        public readonly byte Days;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public SetTerminalTrainCommand(int terminal, string loco, string wagon, int openMinute, int closeMinute, byte days)
            : this(terminal, loco, wagon, openMinute, closeMinute, days, Core.GameSession.IsScenarioEditor)
        {
        }

        public SetTerminalTrainCommand(int terminal, string loco, string wagon, int openMinute, int closeMinute, byte days, bool editor)
        {
            Terminal = terminal;
            Loco = loco;
            Wagon = wagon;
            OpenMinute = openMinute;
            CloseMinute = closeMinute;
            Days = days;
            Editor = editor;
        }

        public string Validate() =>
            FreightLimits.Terminal(Terminal) ??
            (string.IsNullOrEmpty(Loco) && string.IsNullOrEmpty(Wagon) || FreightTrains.ValidId(Loco) && FreightTrains.ValidId(Wagon) ? null : "terminal train needs a locomotive and a wagon, or neither") ??
            (System.Text.Encoding.UTF8.GetByteCount((Loco ?? string.Empty) + (Wagon ?? string.Empty)) < FreightEditor.MaxTrainBytes ? null : "terminal train's names are too long") ??
            CommandLimits.Range("opening minute", (long)OpenMinute, 0, 1_439) ?? (OpenMinute == CloseMinute && OpenMinute != 0 ? "a terminal cannot close when it opens" : null) ?? CommandLimits.Range("closing minute", (long)CloseMinute, 0, 1_440) ??
            CommandLimits.Range("open days", (long)Days, 1, 127);

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity terminal = FreightQueries.TerminalByNumber(entityManager, Terminal);
            if (terminal == Entity.Null)
            {
                Reason = SetTerminalConnectionCommand.NoTerminal;
                return;
            }

            // The train it has already may stay, though its stock is no longer sold: then only the hours change.
            bool kept = false;
            if (!string.IsNullOrEmpty(Loco) && entityManager.HasComponent<FreightTerminalTrain>(terminal))
            {
                FreightTerminalTrain has = entityManager.GetComponentData<FreightTerminalTrain>(terminal);
                kept = has.Automatic == 0 && has.Train.ToString() == Loco + "|" + Wagon;
            }

            if (!kept)
            {
                long? today = AssetCalendar.TryNow(entityManager, out long calendarMs) && calendarMs > 0 ? calendarMs : (long?)null;
                Reason = FreightTrains.Refusal(Core.Assets.AssetCatalog.Current, Loco, Wagon, FreightQueries.TrackOf(entityManager, terminal), today);
                if (Reason != null) return;
            }

            FreightEditor.SetTrain(entityManager, terminal, Loco, Wagon);
            FreightEditor.SetHours(entityManager, terminal, new Core.Economy.OpeningHours(OpenMinute, CloseMinute, Days));
        }
    }

    /// <summary>Gives the terminal numbered <see cref="Terminal"/> a name (#1363).</summary>
    public sealed class RenameTerminalCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The longest name, UTF-8: what <see cref="FreightTerminal.Name"/> holds.</summary>
        public const int MaxNameBytes = 61;

        public readonly int Terminal;
        public readonly string Name;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public RenameTerminalCommand(int terminal, string name)
            : this(terminal, name, Core.GameSession.IsScenarioEditor)
        {
        }

        public RenameTerminalCommand(int terminal, string name, bool editor)
        {
            Terminal = terminal;
            Name = name;
            Editor = editor;
        }

        public string Validate() =>
            FreightLimits.Terminal(Terminal) ??
            (!string.IsNullOrWhiteSpace(Name) && System.Text.Encoding.UTF8.GetByteCount(Name) <= MaxNameBytes ? null : "terminal name is empty or too long");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity terminal = FreightQueries.TerminalByNumber(entityManager, Terminal);
            if (terminal == Entity.Null) Reason = SetTerminalConnectionCommand.NoTerminal;
            else FreightEditor.Rename(entityManager, terminal, Name.Trim());
        }
    }

    /// <summary>Puts down a ready-made freight terminal (#1363, <see cref="TerminalLayouts.Preset"/>): the tracks, places and stores of the facility type <see cref="FacilityType"/> at their true sizes, each checked as if drawn (<see cref="FreightQueries.CheckPreset"/>). Its front, the side of its tracks, looks along <see cref="Yaw"/>, in degrees. Joining it to the line is the player's.</summary>
    public sealed class PlaceTerminalPresetCommand : ISimCommand, IValidatedCommand, IIssuedCommand
    {
        /// <summary>Who builds it: whether they need the state's permit to fell its wood (#1823).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly string FacilityType;
        public readonly float2 At;
        public readonly float Yaw;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

        public PlaceTerminalPresetCommand(string facilityType, float2 at, float yaw)
            : this(facilityType, at, yaw, Core.GameSession.IsScenarioEditor)
        {
        }

        public PlaceTerminalPresetCommand(string facilityType, float2 at, float yaw, bool editor)
        {
            FacilityType = facilityType;
            At = at;
            Yaw = yaw;
            Editor = editor;
        }

        public string Validate() =>
            (!string.IsNullOrEmpty(FacilityType) && FacilityType.Length <= 128 ? null : "terminal preset has no type") ?? FreightLimits.Place("terminal preset", At) ?? FreightLimits.Yaw(Yaw);

        /// <summary>The tracks, places, stores and gates it made, for the undo button.</summary>
        [Net.NotSent] public int Pieces { get; private set; }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            TerraformContext context = Editor ? TerraformContext.ScenarioEditor : TerraformContext.Game;
            PresetOffer offer = FreightQueries.CheckPreset(entityManager, FacilityType, At, Yaw, context);
            Reason = offer.Allowed ? (Editor ? null : FellingPermit.Refuse(Issuer, offer.Wood)) ?? FreightCharges.Refusal(offer.CostCents + offer.WoodCents, Editor) : offer.Reason; // with its wood (#1823)
            if (Reason != null) return;
            bool pays = EconomySession.Current?.Budget != null && !Editor;
            List<(Entity part, long paidCents)> parts = FreightEditor.PlacePreset(entityManager, offer, context, pays, out List<Entity> tracks, out string refused);
            if (parts == null)
            {
                Reason = refused;
                return;
            }

            // The tracks' wood is felled; what is left of the parts' goes now.
            Simulation.Zoning.WoodlandWorks.FellForCity(Simulation.Zoning.WoodlandWorks.OfRects(offer.Parts.ConvertAll(part => part.Ground)), Editor);

            // TRANSLATORS: What a ready-made railway goods terminal is called in the city's list of projects.
            CostCents = FreightCharges.Pay(offer.CostCents, Editor, Translations.Mark("Freight terminal"), new float3(At.x, 0f, At.y));
            FreightCharges.ShareOver(entityManager, tracks, pays ? offer.Tracks.CostCents : 0);
            var points = new List<float3>();
            foreach ((Entity part, long paidCents) in parts)
            {
                Core.Networks.NetworkBuilt.Stamp(entityManager, part, paidCents);
                points.Add(FreightQueries.Middle(entityManager, part));
            }

            points.AddRange(UndoCapture.PointsOn(entityManager, tracks));
            UndoPoints = points.ToArray();
            Pieces = parts.Count + offer.Tracks.Plan.Tracks.Count;
        }
    }
}
