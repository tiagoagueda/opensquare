using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Big transport the state's national transport programme pays (issue
    /// #887): the depots and stations of trams, metros and railways, which
    /// cost many times what a town has. The mayor asks for one at a place,
    /// offering a share of its cost; granted at the state's quarterly review,
    /// it is built (<see cref="StateTransportCommand"/>) as its type's owner
    /// runs it (the city's tram depot, the state's railway station) and the
    /// city pays its share.
    /// </summary>
    public static class BigTransport
    {
        /// <summary>Whether a kind of facility is big transport the programme pays: tram and rail depots, rail and metro stations.</summary>
        public static bool IsBig(TransportFacilityType type) =>
            type != null && (type.Kind == TransportFacilityKind.TramDepot || type.Kind == TransportFacilityKind.RailDepot || type.Kind == TransportFacilityKind.RailStation);
    }

    /// <summary>The mayor asks the national transport programme for a depot or station at a place (issue #887).</summary>
    public sealed class LobbyForTransportCommand : PoliticsCommand
    {
        public readonly string Type;
        public readonly float3 Position;
        public readonly float Yaw;
        public readonly int Levels;
        public readonly Core.Underground.GroundMitigation Mitigation;

        /// <summary>What it is expected to cost (the tool's price at the place), in cents.</summary>
        public readonly long EstimateCents;

        /// <summary>The share of the cost the city offers to pay, in basis points.</summary>
        public readonly int CityShareBp;

        public LobbyForTransportCommand(string type, float3 position, float yaw, int levels, Core.Underground.GroundMitigation mitigation, long estimateCents, int cityShareBp = 0)
        {
            Type = type ?? string.Empty;
            Position = position;
            Yaw = yaw;
            Levels = math.clamp(levels, 0, TransportCatalog.MaxUndergroundLevels);
            Mitigation = Core.Underground.GroundMitigations.IsKnown(mitigation) ? mitigation : Core.Underground.GroundMitigation.Auto;
            EstimateCents = estimateCents;
            CityShareBp = cityShareBp;
        }

        protected override string Act(PoliticsWorld w)
        {
            TransportFacilityType type = TransportCatalog.Type(Type);
            if (!BigTransport.IsBig(type))
            {
                return Translations.Mark("The national transport programme pays for depots and stations of trams, metros and railways.");
            }

            var spec = new LobbySpec
            {
                Kind = LobbyKind.Transport,
                Title = new LocalText(type.Name),
                Target = type.Id,
                CostCents = Math.Max(1, EstimateCents),
                CityShareBp = CityShareBp,
                HasLocation = true,
                Location = new MapPoint((int)math.round(Position.x), (int)math.round(Position.z)),
                Payload = new StateTransportCommand(Type, Position, Yaw, Levels, Mitigation),
            };
            return w.RequestFromState(spec, Issuer == GovernanceActors.Ai, out string refusal) == null ? refusal : null;
        }
    }

    /// <summary>
    /// Builds a depot or station the national transport programme granted
    /// (issue #887): placed with the state's hand (never charged to the city,
    /// whoever then runs it). Only the rules (a granted request) issue it. Kept
    /// in saved games while the request waits (payload <c>state.transport</c>).
    /// </summary>
    public sealed class StateTransportCommand : ISimCommand, IGovernedCommand, IProposalPayload, IStateWork
    {
        [Net.NotSent] public int RequestId { get; set; }

        public readonly string Type;
        public readonly float3 Position;
        public readonly float Yaw;
        public readonly int Levels;
        public readonly Core.Underground.GroundMitigation Mitigation;

        /// <summary>Why it could not be built, in English, or null.</summary>
        public string Reason { get; private set; }

        public StateTransportCommand(string type, float3 position, float yaw, int levels, Core.Underground.GroundMitigation mitigation)
        {
            Type = type ?? string.Empty;
            Position = position;
            Yaw = yaw;
            Levels = math.clamp(levels, 0, TransportCatalog.MaxUndergroundLevels);
            Mitigation = Core.Underground.GroundMitigations.IsKnown(mitigation) ? mitigation : Core.Underground.GroundMitigation.Auto;
        }

        public string Permission => Permissions.StateRail;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            TransportFacilityType type = TransportCatalog.Type(Type);
            long estimate = type != null ? TransportEditor.CostCents(entityManager, type, Position, Yaw, Levels, Mitigation) : 0;
            var place = new PlaceTransportFacilityCommand(Type, Position, Yaw, Levels, true, Mitigation);
            place.Apply(entityManager, tick);
            Reason = place.Placed != Entity.Null ? null : place.Reason ?? Translations.Mark("The state could not build there.");
            if (Reason == null)
            {
                // What it really cost (issue #579): the type's price at the place, as built.
                StateWorks.Settle(RequestId, place.CostCents > 0 ? place.CostCents : estimate);
                return;
            }

            Warn(entityManager, Reason);
        }

        /// <summary>Tells the player the state could not build big transport it granted, and why (English).</summary>
        internal static void Warn(EntityManager entityManager, string reason)
        {
            using EntityQuery q = entityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
            long now = q.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
            NotificationFeed.Post(now, NotificationArea.Politics, Importance.Warning, Translations.T("The state could not build the transport it granted"),
                Translations.T(reason), source: "politics");
        }

        public string PayloadId => "state.transport";

        public void WritePayload(BinaryWriter o)
        {
            o.Write(Type);
            o.Write(Position.x);
            o.Write(Position.y);
            o.Write(Position.z);
            o.Write(Yaw);
            o.Write(Levels);
            o.Write((byte)Mitigation);
        }

        [ProposalPayloadReader("state.transport")]
        static StateTransportCommand ReadPayload(BinaryReader i)
        {
            string type = i.ReadString();
            var position = new float3(i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
            float yaw = i.ReadSingle();
            int levels = i.ReadInt32();
            return new StateTransportCommand(type, position, yaw, levels, (Core.Underground.GroundMitigation)i.ReadByte());
        }
    }

    /// <summary>The mayor asks the national transport programme for a monorail line through points in order (issue #887).</summary>
    public sealed class LobbyForMonorailCommand : PoliticsCommand, IValidatedCommand
    {
        public readonly string Type;
        public readonly float3[] Points;
        public readonly bool[] Stations;
        public readonly long EstimateCents;
        public readonly int CityShareBp;

        /// <summary>Where it goes into the ground, and what was picked for its tunnels (#1763), as <see cref="AddMonorailLineCommand"/> has them.</summary>
        [Net.AllowNonFinite] public readonly float[] Depths, StationDepths;
        public readonly LineTunnelWish Tunnels;

        public LobbyForMonorailCommand(string type, IEnumerable<float3> points, IEnumerable<bool> stations, long estimateCents, int cityShareBp = 0,
            IEnumerable<float> depths = null, IEnumerable<float> stationDepths = null, LineTunnelWish tunnels = default)
        {
            Depths = depths?.ToArray() ?? new float[0];
            StationDepths = stationDepths?.ToArray() ?? new float[0];
            Tunnels = tunnels;
            Type = type ?? string.Empty;
            Points = points?.ToArray() ?? new float3[0];
            Stations = stations?.ToArray();
            EstimateCents = estimateCents;
            CityShareBp = cityShareBp;
        }

        public string Validate() => AddMonorailLineCommand.Limits(Points, Depths, StationDepths, Tunnels);

        protected override string Act(PoliticsWorld w)
        {
            MonorailType type = MonorailCatalog.Type(Type);
            if (type == null || Points.Length < 2 || Validate() != null)
            {
                return Translations.Mark("There is nothing to ask for.");
            }

            float3 middle = Points.Length == 2 ? (Points[0] + Points[1]) * 0.5f : Points[Points.Length / 2];   // as the tool's draft says it is
            var spec = new LobbySpec
            {
                Kind = LobbyKind.Transport,
                Title = new LocalText(type.Name),
                Target = type.Id,
                CostCents = Math.Max(1, EstimateCents),
                CityShareBp = CityShareBp,
                HasLocation = true,
                Location = new MapPoint((int)math.round(middle.x), (int)math.round(middle.z)),
                Payload = new StateMonorailCommand(Type, Points, Stations, Depths, StationDepths, Tunnels),
            };
            return w.RequestFromState(spec, Issuer == GovernanceActors.Ai, out string refusal) == null ? refusal : null;
        }
    }

    /// <summary>Builds a monorail line the national transport programme granted (issue #887), with the state's hand; the city runs it. Payload <c>state.monorail</c>.</summary>
    public sealed class StateMonorailCommand : ISimCommand, IGovernedCommand, IProposalPayload, IStateWork
    {
        [Net.NotSent] public int RequestId { get; set; }

        public readonly string Type;
        public readonly float3[] Points;
        public readonly bool[] Stations;
        [Net.AllowNonFinite] public readonly float[] Depths, StationDepths;
        public readonly LineTunnelWish Tunnels;

        public string Reason { get; private set; }

        public StateMonorailCommand(string type, float3[] points, bool[] stations, float[] depths = null, float[] stationDepths = null, LineTunnelWish tunnels = default)
        {
            Depths = depths ?? new float[0];
            StationDepths = stationDepths ?? new float[0];
            Tunnels = tunnels;
            Type = type ?? string.Empty;
            Points = points ?? new float3[0];
            Stations = stations;
        }

        public string Permission => Permissions.StateRail;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            MonorailType type = MonorailCatalog.Type(Type);
            long estimate = 0;
            if (type != null)
            {
                MonorailLayout layout = MonorailEditor.Plan(entityManager, type, Points, Stations, Depths, StationDepths, Tunnels);
                if (layout.Ok) estimate = layout.BuildCents(type, MonorailEditor.TrainsFor(type, layout.SectionMetres, 0));
            }

            var add = new AddMonorailLineCommand(Type, Points, Stations, Depths, 0, true, StationDepths, Tunnels);
            add.Apply(entityManager, tick);
            Reason = add.Line != Entity.Null ? null : add.Reason ?? Translations.Mark("The state could not build there.");
            if (Reason == null)
            {
                StateWorks.Settle(RequestId, estimate);
                return;
            }

            StateTransportCommand.Warn(entityManager, Reason);
        }

        public string PayloadId => "state.monorail";

        public void WritePayload(BinaryWriter o)
        {
            o.Write(Type);
            o.Write(Points.Length);
            foreach (float3 p in Points)
            {
                o.Write(p.x);
                o.Write(p.y);
                o.Write(p.z);
            }

            o.Write(Stations != null);
            if (Stations != null)
            {
                o.Write(Stations.Length);
                foreach (bool b in Stations) o.Write(b);
            }

            // Its tunnels (#1763): nothing for a line above ground, as before them.
            if (Depths.Length == 0 && StationDepths.Length == 0) return;
            foreach (float[] depths in new[] { Depths, StationDepths })
            {
                o.Write(depths.Length);
                foreach (float d in depths) o.Write(d);
            }

            Tunnels.Write(o);
        }

        [ProposalPayloadReader("state.monorail")]
        static StateMonorailCommand ReadPayload(BinaryReader i)
        {
            string type = i.ReadString();
            var points = new float3[BoundedRead.Count(i, 12, what: "a monorail's points")];
            for (int k = 0; k < points.Length; k++) points[k] = new float3(i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
            bool[] stations = null;
            if (i.ReadBoolean())
            {
                stations = new bool[BoundedRead.Count(i, 1, what: "a monorail's stations")];
                for (int k = 0; k < stations.Length; k++) stations[k] = i.ReadBoolean();
            }

            if (i.BaseStream.Position >= i.BaseStream.Length) return new StateMonorailCommand(type, points, stations);
            var depths = new float[2][];
            for (int d = 0; d < 2; d++)
            {
                depths[d] = new float[BoundedRead.Count(i, 4, what: "a monorail's depths")];
                for (int k = 0; k < depths[d].Length; k++) depths[d][k] = i.ReadSingle();
            }

            return new StateMonorailCommand(type, points, stations, depths[0], depths[1], LineTunnelWish.Read(i));
        }
    }

    /// <summary>The mayor asks the national transport programme for an airport (issue #887): its runway's middle, heading and length, and the terminal's side.</summary>
    public sealed class LobbyForAirportCommand : PoliticsCommand, IValidatedCommand
    {
        public readonly string Type;
        public readonly float2 Centre;
        public readonly float HeadingDeg;
        public readonly float LengthM;
        public readonly int Side;
        public readonly long EstimateCents;
        public readonly int CityShareBp;

        public LobbyForAirportCommand(string type, float2 centre, float headingDeg, float lengthM, int side, long estimateCents, int cityShareBp = 0)
        {
            Type = type ?? string.Empty;
            Centre = centre;
            HeadingDeg = headingDeg;
            LengthM = lengthM;
            Side = side < 0 ? -1 : 1;
            EstimateCents = estimateCents;
            CityShareBp = cityShareBp;
        }

        /// <summary>A place a map can have, for it is rounded to whole metres, and a cost whose shares do not overflow (issue #1458).</summary>
        public string Validate() => CommandLimits.First(
            AirCommandLimits.Placed(Type, Centre, HeadingDeg, LengthM, Side),
            CommandLimits.Range("Estimate", EstimateCents, 0, AirCommandLimits.MaxEstimateCents),
            CommandLimits.Range("City share", CityShareBp, 0, 10_000));

        protected override string Act(PoliticsWorld w)
        {
            AirportType type = Airports.Type(Type);
            if (type == null)
            {
                return Translations.Mark("There is nothing to ask for.");
            }

            var spec = new LobbySpec
            {
                Kind = LobbyKind.Transport,
                Title = new LocalText(type.Name),
                Target = type.Id,
                CostCents = Math.Max(1, EstimateCents),
                CityShareBp = CityShareBp,
                HasLocation = true,
                Location = new MapPoint((int)math.round(Centre.x), (int)math.round(Centre.y)),
                Payload = new StateAirportCommand(Type, Centre, HeadingDeg, LengthM, Side),
            };
            return w.RequestFromState(spec, Issuer == GovernanceActors.Ai, out string refusal) == null ? refusal : null;
        }
    }

    /// <summary>Builds an airport the national transport programme granted (issue #887), with the state's hand; the city runs it. Payload <c>state.airport</c>.</summary>
    public sealed class StateAirportCommand : ISimCommand, IGovernedCommand, IProposalPayload, IStateWork, IValidatedCommand
    {
        [Net.NotSent] public int RequestId { get; set; }

        public readonly string Type;
        public readonly float2 Centre;
        public readonly float HeadingDeg;
        public readonly float LengthM;
        public readonly int Side;

        public string Reason { get; private set; }

        public StateAirportCommand(string type, float2 centre, float headingDeg, float lengthM, int side)
        {
            Type = type ?? string.Empty;
            Centre = centre;
            HeadingDeg = headingDeg;
            LengthM = lengthM;
            Side = side < 0 ? -1 : 1;
        }

        public string Validate() => AirCommandLimits.Placed(Type, Centre, HeadingDeg, LengthM, Side);

        public string Permission => Permissions.StateRail;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            AirportType type = Airports.Type(Type);
            long estimate = type != null ? AirportEditor.CostCents(entityManager, type, Centre, HeadingDeg, LengthM, Side) : 0;
            var place = new PlaceAirportCommand(Type, Centre, HeadingDeg, LengthM, Side, true);
            place.Apply(entityManager, tick);
            Reason = place.Placed != 0 ? null : place.Reason ?? Translations.Mark("The state could not build there.");
            if (Reason == null)
            {
                StateWorks.Settle(RequestId, estimate);
                return;
            }

            StateTransportCommand.Warn(entityManager, Reason);
        }

        public string PayloadId => "state.airport";

        public void WritePayload(BinaryWriter o)
        {
            o.Write(Type);
            o.Write(Centre.x);
            o.Write(Centre.y);
            o.Write(HeadingDeg);
            o.Write(LengthM);
            o.Write(Side);
        }

        [ProposalPayloadReader("state.airport")]
        static StateAirportCommand ReadPayload(BinaryReader i) =>
            new StateAirportCommand(i.ReadString(), new float2(i.ReadSingle(), i.ReadSingle()), i.ReadSingle(), i.ReadSingle(), i.ReadInt32());
    }
}
