using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// The mayor asks the state to run a line on its railways (issue #893): from a depot of the state's, through
    /// stations of the state's in order, of a kind of line the state runs, with a train every
    /// <see cref="HeadwayMinutes"/>. <see cref="Replaces"/> names a line the state already runs, to change its stops or
    /// frequency (0: a new line). Checked when sent: the depot and the stations stand and are the state's, and a train
    /// of the kind gets round them along the track (<see cref="TransportEditor.StateLineCheck"/>). The state decides at
    /// its quarterly review, paying from its national transport programme; granted, the national operator runs it
    /// (<see cref="StateLineCommand"/>). The town offers no share: the state pays and keeps the fares.
    /// </summary>
    public sealed class AskStateLineCommand : ISimCommand, IIssuedCommand, IValidatedCommand
    {
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public readonly float3 Depot;
        public readonly float3[] Stations;
        public readonly TransitMode Kind;
        public readonly int HeadwayMinutes;
        public readonly int Replaces;

        /// <summary>Why it was not asked, in English for the UI to translate; null once asked.</summary>
        public string Reason { get; private set; }

        public AskStateLineCommand(float3 depot, IEnumerable<float3> stations, TransitMode kind, int headwayMinutes, int replaces = 0)
        {
            Depot = depot;
            Stations = stations?.ToArray() ?? new float3[0];
            Kind = kind;
            HeadwayMinutes = headwayMinutes;
            Replaces = replaces;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Count("Stations", Stations, StateLinePlan.MaxStations, nullable: false),
            CommandLimits.Range("HeadwayMinutes", HeadwayMinutes, 1, 240),
            CommandLimits.Range("Replaces", Replaces, 0, int.MaxValue),
            Enum.IsDefined(typeof(TransitMode), Kind) ? null : "Kind is not one the game knows");

        public void Apply(EntityManager entityManager, ulong tick)
        {
            PoliticsWorld w = PoliticsSession.Current;
            if (w == null)
            {
                Reason = Translations.Mark("Only the mayor's office lobbies the state.");
                return;
            }

            Reason = Ask(entityManager, w);
            if (Reason != null && Issuer == GovernanceSession.LocalPlayer)
            {
                using EntityQuery q = entityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
                long now = q.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
                NotificationFeed.Post(now, NotificationArea.Politics, Importance.Info, Translations.T(Reason), source: "politics");
            }
        }

        string Ask(EntityManager em, PoliticsWorld w)
        {
            string reason = TransportEditor.StateLineCheck(em, Depot, Stations, Kind, HeadwayMinutes, Replaces, out _, out List<Entity> stations, out TransitVehicleType train);
            if (reason != null) return reason;
            if (Replaces > 0 && w.Lobbies.Any(r => r.IsWaiting && r.Payload is StateLineCommand c && c.Replaces == Replaces))
            {
                return Translations.Mark("The state already has a request to change this line.");
            }

            var at = new List<(float x, float z)>();
            foreach (Entity s in stations)
            {
                float3 p = em.GetComponentData<TransportFacility>(s).Position;
                at.Add((p.x, p.z));
            }

            (float x, float z) first = at[0], last = at[at.Count - 1];
            var spec = new LobbySpec
            {
                Kind = LobbyKind.Line,
                Title = Replaces > 0
                    ? new LocalText("A change to line {0}, run by the state", Replaces)
                    : new LocalText("Trains run by the state: {0}", new LocalText(LineKinds.Name(Kind))),
                Target = StateLinePlan.Target(TransitSystems.Of(Kind).Id, HeadwayMinutes, at),
                CostCents = StateLinePlan.CostCents(StateLinePlan.Estimate(train, at, HeadwayMinutes)),
                CityShareBp = 0,
                HasLocation = true,
                Location = new MapPoint((int)math.round((first.x + last.x) * 0.5f), (int)math.round((first.z + last.z) * 0.5f)),
                Payload = new StateLineCommand(Depot, Stations, Kind, HeadwayMinutes, Replaces),
            };
            return w.RequestFromState(spec, Issuer == GovernanceActors.Ai, out string refusal) == null ? refusal : null;
        }
    }

    /// <summary>
    /// The national operator opens (or changes) a line the state granted (issue #893): through the stations, with
    /// trains that fit the track, at the frequency asked (<see cref="TransportEditor.OpenStateLine"/>). It buys the
    /// trains, pays to run them and keeps the fares; what that costs settles the request. Only the rules (a granted
    /// request) issue it. Kept in saved games while the request waits (payload <c>state.line</c>).
    /// </summary>
    public sealed class StateLineCommand : ISimCommand, IGovernedCommand, IProposalPayload, IStateWork
    {
        [Net.NotSent] public int RequestId { get; set; }

        public readonly float3 Depot;
        public readonly float3[] Stations;
        public readonly TransitMode Kind;
        public readonly int HeadwayMinutes;
        public readonly int Replaces;

        /// <summary>The line the national operator runs, once opened; 0 before or when it could not.</summary>
        public int Number { get; private set; }

        /// <summary>Why it could not open the line, in English, or null.</summary>
        public string Reason { get; private set; }

        public StateLineCommand(float3 depot, float3[] stations, TransitMode kind, int headwayMinutes, int replaces)
        {
            Depot = depot;
            Stations = stations ?? new float3[0];
            Kind = kind;
            HeadwayMinutes = headwayMinutes;
            Replaces = replaces;
        }

        public string Permission => Permissions.StateRail;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Number = TransportEditor.OpenStateLine(entityManager, Depot, Stations, Kind, HeadwayMinutes, Replaces, out string reason, out long cost);
            Reason = Number > 0 ? null : reason ?? Translations.Mark("The state could not run the line.");
            if (Reason != null)
            {
                using EntityQuery q = entityManager.CreateEntityQuery(ComponentType.ReadOnly<SimClock>());
                long now = q.TryGetSingleton(out SimClock clock) ? clock.CalendarMs : 0;
                NotificationFeed.Post(now, NotificationArea.Politics, Importance.Warning, Translations.T("The state could not run the line it granted"),
                    Translations.T(Reason), source: "politics");
                return;
            }

            PoliticsSession.Current?.RecordStateLine(RequestId, Number);
            StateWorks.Settle(RequestId, cost);
        }

        public string PayloadId => "state.line";

        public void WritePayload(BinaryWriter o)
        {
            o.Write(Depot.x);
            o.Write(Depot.y);
            o.Write(Depot.z);
            o.Write(Stations.Length);
            foreach (float3 p in Stations)
            {
                o.Write(p.x);
                o.Write(p.y);
                o.Write(p.z);
            }

            o.Write((byte)Kind);
            o.Write(HeadwayMinutes);
            o.Write(Replaces);
        }

        [ProposalPayloadReader("state.line")]
        static StateLineCommand ReadPayload(BinaryReader i)
        {
            var depot = new float3(i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
            var stations = new float3[BoundedRead.Count(i, 12, StateLinePlan.MaxStations, "a state line's stations")];
            for (int k = 0; k < stations.Length; k++) stations[k] = new float3(i.ReadSingle(), i.ReadSingle(), i.ReadSingle());
            var kind = (TransitMode)i.ReadByte();
            int headway = i.ReadInt32();
            return new StateLineCommand(depot, stations, kind, headway, i.ReadInt32());
        }
    }
}
