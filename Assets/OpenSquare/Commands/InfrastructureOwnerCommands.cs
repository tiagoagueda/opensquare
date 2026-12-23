using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Economy;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Hands the terminal, or the railway tunnel, at a point to a transit operator's company, or back
    /// (issue #1414, <see cref="InfrastructureOwners"/>). From then on its upkeep is the company's. It is
    /// the choice of whoever has the thing by the rules: the town's for a terminal, the state's for a
    /// tunnel of the state's railways. Free, as handing over a line is. While a person plays the
    /// company that has it, it is not taken back. Addressed by position so replays do not depend on entity ids.
    /// </summary>
    public sealed class SetInfrastructureOwnerCommand : ISimCommand, IValidatedCommand, IWorldGovernedCommand
    {
        /// <summary>How near the point the thing is looked for, metres.</summary>
        public const float Radius = 30f;

        public readonly float3 Point;

        /// <summary>The railway tunnel under the point, whole; false for the terminal there.</summary>
        public readonly bool Tunnel;

        /// <summary>The <see cref="TransitOperator.Id"/> that gets it; empty for whoever the rules say.</summary>
        public readonly string Operator;

        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>How many facilities or tunnel segments changed hands.</summary>
        public int Changed { get; private set; }

        /// <summary>Why nothing changed (translatable), or null.</summary>
        public string Reason { get; private set; }

        public SetInfrastructureOwnerCommand(float3 point, bool tunnel, string operatorId)
        {
            Point = point;
            Tunnel = tunnel;
            Operator = operatorId ?? string.Empty;
            Editor = GameSession.IsScenarioEditor;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Given("Operator", Operator),
            CommandLimits.Range("Operator.Length", Operator?.Length ?? 0, 0, InfrastructureOwners.MaxIdLength),
            CommandLimits.Range("Point.x", Point.x, -1e6f, 1e6f), CommandLimits.Range("Point.z", Point.z, -1e6f, 1e6f));

        public string PermissionIn(EntityManager em)
        {
            if (!Tunnel) return Permissions.TransportFacilities;
            List<Entity> tunnel = InfrastructureOwners.RailTunnelAt(em, Point, Radius);
            return tunnel.Count == 0 ? Permissions.RoadsBuild : RoadCosts.PermissionFor(SegmentCrossSection.Read(em, tunnel[0]), Permissions.RoadsBuild);
        }

        public void Apply(EntityManager em, ulong tick)
        {
            Changed = 0;
            List<Entity> things = Find(em);
            if (things.Count == 0)
            {
                Reason = Tunnel ? Translations.Mark("There is no main-line railway tunnel there.") : Translations.Mark("There is no terminal there that a company can own.");
                return;
            }

            foreach (Entity e in things)
            {
                string now = InfrastructureOwners.OwnerOf(em, e);
                if (Editor || now == null || now == Operator || !CompanyBooks.IsPlayed(CompanyBooks.OfOperator(now))) continue;
                // TRANSLATORS: why a terminal or a tunnel is not taken from a company. {0} is the company's name
                Reason = Translations.T("This belongs to {0}, and its team runs it.", InfrastructureOwners.NameOf(now));
                return;
            }

            OrganisationDefinition company = CompanyBooks.OfOperator(Operator);
            if (Operator.Length > 0)
            {
                TransitOperator op = TransitRules.Current.Operator(Operator);
                if (op == null || (op.Kind != OperatorKind.Commercial && op.Kind != OperatorKind.Concession) || (company == null && !Editor))
                {
                    Reason = Translations.Mark("There is no such company to own it.");
                    return;
                }
            }

            foreach (Entity e in things)
            {
                if ((InfrastructureOwners.OwnerOf(em, e) ?? string.Empty) == Operator) continue;
                InfrastructureOwners.Give(em, e, Operator);
                Changed++;
            }

            if (Changed == 0) return;
            InfrastructureOwners.Changed(em, things);
            // Its books open now, so its first month's upkeep is booked even before a train runs.
            if (company != null) CompanyAccounts.Current.Open(company.Id, company.CapitalCents, CompanyBooks.Month(em));
        }

        List<Entity> Find(EntityManager em)
        {
            if (Tunnel) return InfrastructureOwners.RailTunnelAt(em, Point, Radius);
            Entity terminal = TransportEditor.FindFacility(em, Point, Radius, InfrastructureOwners.CanBeOwned);
            return terminal == Entity.Null ? new List<Entity>() : new List<Entity> { terminal };
        }
    }
}
