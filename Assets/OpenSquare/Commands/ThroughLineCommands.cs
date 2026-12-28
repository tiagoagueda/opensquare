using System.Collections.Generic;
using System.IO;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Opens a railway line with both ends beyond the map (issue #1414, <see cref="ThroughLines"/>): in by the railway end at the
    /// map edge nearest <see cref="Near"/>, through the stations at <see cref="Stops"/> (none is fine) and out by the one
    /// nearest <see cref="Far"/>, and back; passenger trains, or goods trains with a locomotive and wagons
    /// (<see cref="TransportEditor.AddThroughLine"/>). While politics runs it goes through it first, as a line from a depot
    /// does (<see cref="AddBusLineCommand"/>, decision kind <c>transit_line</c>).
    /// </summary>
    public sealed class AddThroughLineCommand : ISimCommand, IProposalPayload, IIssuedCommand, IRegionalNetworkCommand, IValidatedCommand
    {
        /// <summary>The limits a peer's copy must keep to (issue #500).</summary>
        public string Validate() => CommandLimits.First(
            math.all(math.isfinite(Near)) && math.all(math.isfinite(Far)) ? null : "an end is not a number",
            CommandLimits.Count("Stops", Stops, AddBusLineCommand.MaxStops, nullable: false),
            VehicleType == null || VehicleType.Length <= MaxTypeId ? null : "VehicleType is too long",
            string.IsNullOrEmpty(Locomotive) || FreightTrains.ValidId(Locomotive) ? null : "Locomotive is too long",
            string.IsNullOrEmpty(Wagons) || FreightTrains.ValidId(Wagons) ? null : "Wagons is too long",
            string.IsNullOrEmpty(Locomotive) == string.IsNullOrEmpty(Wagons) ? null : "Locomotive and Wagons go together",
            CommandLimits.Range("Trains", Trains, 1, ThroughLines.MaxTrains));

        /// <summary>The longest train id a line keeps, characters.</summary>
        const int MaxTypeId = 29;

        /// <summary>A line of trains where the rules give the region the railway (issue #1408).</summary>
        public bool OnRegionalNetwork(EntityManager em) => RegionalNetworks.IsRegional(TransportCatalog.Type(TransportEditor.TrainDepotType));

        /// <summary>Who issued it (set by ApplyCommandsSystem): its proposal, when it goes to politics, is their party's (issue #546).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>A point near each railway end at the map edge: where the trains come in, and where they go out.</summary>
        public readonly float3 Near;
        public readonly float3 Far;

        public readonly float3[] Stops;

        /// <summary>The kind of line: commuter, intercity, high-speed..., or goods (<see cref="TransitMode.Freight"/>).</summary>
        public readonly TransitMode Kind;

        /// <summary>A passenger line's train, or null for the first on sale that can run it.</summary>
        public readonly string VehicleType;

        /// <summary>A goods line's locomotive and wagons, asset ids; both empty for the container train.</summary>
        public readonly string Locomotive;
        public readonly string Wagons;

        public readonly int Trains;

        /// <summary>Kilometres to the towns beyond the two ends; 0 for the usual distance.</summary>
        public readonly int NearKm;
        public readonly int FarKm;

        public readonly float Radius;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Already approved by politics: open without asking.</summary>
        [Net.RulesOnly] public readonly bool Approved;

        public Entity Line { get; private set; }
        public int Number { get; private set; }
        public string Reason { get; private set; }

        /// <summary>Politics took it as a proposal: no line yet; <see cref="Reason"/> says so.</summary>
        public bool Proposed { get; private set; }

        public AddThroughLineCommand(float3 near, float3 far, IEnumerable<float3> stops, TransitMode kind, int trains, int nearKm = 0, int farKm = 0, string vehicleType = null,
            string locomotive = null, string wagons = null, float radius = 15f)
            : this(near, far, stops, kind, trains, nearKm, farKm, vehicleType, locomotive, wagons, radius, GameSession.IsScenarioEditor)
        {
        }

        /// <summary>With <paramref name="editor"/>, as the scenario editor: whoever owns the network.</summary>
        public AddThroughLineCommand(float3 near, float3 far, IEnumerable<float3> stops, TransitMode kind, int trains, int nearKm, int farKm, string vehicleType,
            string locomotive, string wagons, float radius, bool editor, bool approved = false)
        {
            Near = near;
            Far = far;
            Stops = new List<float3>(stops ?? System.Array.Empty<float3>()).ToArray();
            Kind = kind;
            VehicleType = string.IsNullOrEmpty(vehicleType) ? null : vehicleType;
            Locomotive = locomotive ?? string.Empty;
            Wagons = wagons ?? string.Empty;
            Trains = trains;
            NearKm = nearKm;
            FarKm = farKm;
            Radius = radius;
            Editor = editor;
            Approved = approved;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            if (!Approved && !Editor && PoliticsSession.Current != null && !PoliticalGate.ThroughLine(this))
            {
                Proposed = true;
                Reason = Translations.Mark("Proposed: the line opens once it is approved.");
                return;
            }

            Line = TransportEditor.AddThroughLine(entityManager, Near, Far, Stops, Kind, VehicleType, Locomotive, Wagons, Trains, NearKm, FarKm, Radius, Editor, out string reason);
            Reason = reason;
            Number = Line == Entity.Null ? 0 : entityManager.GetComponentData<BusLine>(Line).Number;
            if (Line != Entity.Null && !Editor && Stops.Length > 0)
            {
                // A new line people here can take keeps the promise of one (issue #316).
                PoliticsSession.Current?.ReportBuilt(PromiseTags.Transit);
            }

            if (Approved && reason != null)
            {
                // Approved some time ago: the player is no longer at the tool to read why it could not open.
                NotificationFeed.Post(RulesCommandUtil.CalendarMs(entityManager), NotificationArea.Politics, Importance.Warning,
                    Translations.T("The approved transit line could not open"), Translations.T(reason), source: "politics");
            }
        }

        public AddThroughLineCommand AsApproved() =>
            new AddThroughLineCommand(Near, Far, Stops, Kind, Trains, NearKm, FarKm, VehicleType, Locomotive, Wagons, Radius, Editor, approved: true);

        // Kept in saved games while its proposal is open (PoliticalGate.ThroughLine).
        public string PayloadId => "transport.through_line";

        public void WritePayload(BinaryWriter o)
        {
            WritePoint(o, Near);
            WritePoint(o, Far);
            o.Write(Stops.Length);
            foreach (float3 s in Stops) WritePoint(o, s);
            o.Write(TransitSystems.Of(Kind).Id); // by its system: a package's has no fixed number (issue #434)
            o.Write(VehicleType ?? string.Empty);
            o.Write(Locomotive);
            o.Write(Wagons);
            o.Write(Trains);
            o.Write(NearKm);
            o.Write(FarKm);
            o.Write(Radius);
            o.Write(Editor);
            o.Write(Approved);
        }

        [ProposalPayloadReader("transport.through_line")]
        static AddThroughLineCommand ReadPayload(BinaryReader i)
        {
            float3 near = ReadPoint(i), far = ReadPoint(i);
            var stops = new float3[global::OpenSquare.Core.Saving.BoundedRead.Count(i, 12, what: "a line's stops")];
            for (int k = 0; k < stops.Length; k++) stops[k] = ReadPoint(i);
            TransitMode kind = TransitSystems.Find(global::OpenSquare.Core.Saving.BoundedRead.String(i, 64))?.Mode ?? TransitMode.HeavyRail;
            string type = global::OpenSquare.Core.Saving.BoundedRead.String(i, 256);
            string locomotive = global::OpenSquare.Core.Saving.BoundedRead.String(i, 1024), wagons = global::OpenSquare.Core.Saving.BoundedRead.String(i, 1024);
            int trains = i.ReadInt32(), nearKm = i.ReadInt32(), farKm = i.ReadInt32();
            float radius = i.ReadSingle();
            bool editor = i.ReadBoolean(), approved = i.ReadBoolean();
            return new AddThroughLineCommand(near, far, stops, kind, trains, nearKm, farKm, type, locomotive, wagons, radius, editor, approved);
        }

        static void WritePoint(BinaryWriter o, float3 p)
        {
            o.Write(p.x);
            o.Write(p.y);
            o.Write(p.z);
        }

        static float3 ReadPoint(BinaryReader i) => new float3(i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
    }
}
