using OpenSquare.Core.Freight;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Freight;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Draws a loading place (#1363). With <see cref="Host"/> <see cref="LoadingHost.Track"/> or <see cref="LoadingHost.Platform"/>
    /// it lies beside the track nearest <see cref="TrackPoint"/>, or on the drawn platform there, from <see cref="From"/> to
    /// <see cref="To"/> metres along it on <see cref="Side"/> (+1 right, -1 left, 0 both: a trailer transfer),
    /// <see cref="Width"/> wide; with <see cref="LoadingHost.Ground"/> it is a rectangle by a road. Free in the scenario editor.
    /// Not built yet: <see cref="Reason"/> says so.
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

        public void Apply(EntityManager entityManager, ulong tick) => Reason = FreightEditor.NotBuilt;
    }

    /// <summary>Moves the ends or the width of the loading place at <see cref="Point"/> (#1363), checked again as it would stand; a bigger one costs the difference, a smaller one gives nothing back. Not built yet.</summary>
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
            FreightLimits.Place("loading place point", Point) ?? CommandLimits.Range("loading place start", From, 0f, FreightLimits.MaxLength) ??
            CommandLimits.Range("loading place end", To, 0f, FreightLimits.MaxLength) ?? CommandLimits.Range("loading place width", Width, 0f, FreightLimits.MaxSize);

        public void Apply(EntityManager entityManager, ulong tick) => Reason = FreightEditor.NotBuilt;
    }

    /// <summary>Takes away the loading place at <see cref="Point"/> (#1363). Not built yet.</summary>
    public sealed class RemoveLoadingPlaceCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 Point;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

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

        public void Apply(EntityManager entityManager, ulong tick) => Reason = FreightEditor.NotBuilt;
    }

    /// <summary>
    /// Builds a place where goods wait (#1363): a stack, a pile, a shed of <see cref="Size"/>, or a silo or tank of
    /// <see cref="Step"/> tonnes or cubic metres. It joins the terminal beside it. Not built yet.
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

        public void Apply(EntityManager entityManager, ulong tick) => Reason = FreightEditor.NotBuilt;
    }

    /// <summary>Takes away the freight store at <see cref="Point"/> (#1363). Not built yet.</summary>
    public sealed class RemoveFreightStorageCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 Point;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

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

        public void Apply(EntityManager entityManager, ulong tick) => Reason = FreightEditor.NotBuilt;
    }

    /// <summary>Builds another part of a freight terminal (#1363): its lorry gate, with <see cref="Lanes"/> lanes. Not built yet.</summary>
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

        public void Apply(EntityManager entityManager, ulong tick) => Reason = FreightEditor.NotBuilt;
    }

    /// <summary>Takes away the terminal part at <see cref="Point"/> (#1363). Not built yet.</summary>
    public sealed class RemoveTerminalPartCommand : ISimCommand, IValidatedCommand
    {
        public readonly float3 Point;

        [Net.RulesOnly] public readonly bool Editor;

        public string Reason { get; private set; }
        public long CostCents { get; private set; }
        public float3[] UndoPoints { get; private set; } = System.Array.Empty<float3>();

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

        public void Apply(EntityManager entityManager, ulong tick) => Reason = FreightEditor.NotBuilt;
    }

    /// <summary>How the points to the line of the terminal numbered <see cref="Terminal"/> are worked (#1363): by hand at a ground frame, which holds the line, or from the signal box. A dearer one costs the difference. Not built yet.</summary>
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
            FreightLimits.Terminal(Terminal) ?? (Connection <= YardConnection.Signalled ? null : $"terminal connection {(byte)Connection} is unknown");

        public void Apply(EntityManager entityManager, ulong tick) => Reason = FreightEditor.NotBuilt;
    }

    /// <summary>
    /// The train a terminal sends and when it is open (#1363): <see cref="Loco"/> and <see cref="Wagon"/> by their full ids, both
    /// empty for the train the game picks; <see cref="Days"/> has a bit for each day of the week, Monday the first. Not built yet.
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
            CommandLimits.Range("opening minute", (long)OpenMinute, 0, 1_440) ?? CommandLimits.Range("closing minute", (long)CloseMinute, 0, 1_440) ??
            CommandLimits.Range("open days", (long)Days, 1, 127);

        public void Apply(EntityManager entityManager, ulong tick) => Reason = FreightEditor.NotBuilt;
    }

    /// <summary>Gives the terminal numbered <see cref="Terminal"/> a name (#1363). Not built yet.</summary>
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

        public void Apply(EntityManager entityManager, ulong tick) => Reason = FreightEditor.NotBuilt;
    }

    /// <summary>Puts down a ready-made freight terminal (#1363, <see cref="TerminalLayouts.Preset"/>): the tracks, places and stores of the facility type <see cref="FacilityType"/> at their true sizes, each checked as if drawn. Not built yet.</summary>
    public sealed class PlaceTerminalPresetCommand : ISimCommand, IValidatedCommand
    {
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

        public void Apply(EntityManager entityManager, ulong tick) => Reason = FreightEditor.NotBuilt;
    }
}
