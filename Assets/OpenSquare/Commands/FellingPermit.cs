using System;
using System.Collections.Generic;
using System.IO;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    // The state's permit to fell the wood a work of the city takes (issue #1823), above WoodlandFelling.PermitHectares:
    // roads and railways, and what the utility and transport tools build. Service buildings, airports and dams have
    // approvals of their own. The municipality asks for it before it builds (LobbyForFellingCommand); the state, granting
    // it, marks the stands (StateAllowFellingCommand), and nothing is felled until the work is built, which pays the fee.

    /// <summary>Whether a work may fell the wood it takes.</summary>
    public static class FellingPermit
    {
        /// <summary>What these permits' requests are for (<see cref="LobbySpec.Target"/>).</summary>
        public const string Target = PoliticsWorld.FellingPermitTarget;

        /// <summary>The most stands one permit names; a road across the whole map crosses far fewer.</summary>
        public const int MaxStands = 2_000;

        /// <summary>
        /// Why <paramref name="issuer"/> may not fell the wood of one work (marked for translation), or null. The wood of all
        /// its parts counts together. No permit where no politics runs, nor for whoever holds the state's say.
        /// </summary>
        public static string Refusal(int issuer, params ForestStands.Felling[] wood)
        {
            if (PoliticsSession.Current == null || wood == null) return null;
            double hectares = wood.Length == 1 ? wood[0]?.UnpermittedHectares ?? 0 : WoodlandWorks.Together(wood).UnpermittedHectares;
            if (!WoodlandFelling.NeedsPermit(hectares) || GovernanceSession.Allows(issuer, Permissions.StateOversight)) return null;
            return Translations.Mark("It would fell more than a hectare of wood: that needs a permit from the state.");
        }

        /// <summary>
        /// The same for a command that is applying: when it refuses, <see cref="Refused"/> tells this machine's tools which
        /// stands need the permit, so that the player can ask for it.
        /// </summary>
        public static string Refuse(int issuer, params ForestStands.Felling[] wood)
        {
            string why = Refusal(issuer, wood);
            if (why != null) Refused?.Invoke(issuer, Stands(wood));
            return why;
        }

        /// <summary>A work was refused for want of a permit: its issuer and the stands. For the interface only; never changes the simulation.</summary>
        public static event Action<int, float2[]> Refused;

        /// <summary>The stands the wood of a work still needs a permit for, each once, by a point in it.</summary>
        public static float2[] Stands(params ForestStands.Felling[] wood)
        {
            var points = new List<float2>();
            var seen = new HashSet<(float, float)>();
            if (wood != null)
            {
                foreach (ForestStands.Felling f in wood)
                {
                    if (f == null) continue;
                    foreach ((float x, float z) p in f.NeedPermit)
                    {
                        if (seen.Add(p)) points.Add(new float2(p.x, p.z));
                    }
                }
            }

            return points.ToArray();
        }

        /// <summary>Whether any of these stands still needs the permit: not once it was granted or the wood has gone.</summary>
        public static bool Waits(float2[] stands)
        {
            ForestStands forest = ForestrySession.Current;
            if (forest == null) return false;
            foreach (float2 p in stands)
            {
                if (forest.WaitsForPermit(p.x, p.y)) return true;
            }

            return false;
        }

        /// <summary>The limits the stands' points keep to (issue #500).</summary>
        public static string Check(float2[] stands)
        {
            if (CommandLimits.Count("Stands", stands, MaxStands, nullable: false) is string problem) return problem;
            if (stands.Length == 0) return "Stands is empty";
            const float Edge = Core.Terrain.MapDefinition.MaxSide; // a map's corner may lie anywhere, but no farther than the largest is wide
            foreach (float2 p in stands)
            {
                problem = CommandLimits.First(CommandLimits.Range("Stands", p.x, -Edge, Edge), CommandLimits.Range("Stands", p.y, -Edge, Edge));
                if (problem != null) return problem;
            }

            return null;
        }
    }

    /// <summary>The mayor asks the state for a permit to fell the wood in some stands, for a work there.</summary>
    public sealed class LobbyForFellingCommand : PoliticsCommand, IValidatedCommand
    {
        public readonly float2[] Stands;

        public LobbyForFellingCommand(float2[] stands) => Stands = stands ?? Array.Empty<float2>();

        public string Validate() => FellingPermit.Check(Stands);

        protected override string Act(PoliticsWorld w)
        {
            float2 middle = Stands[Stands.Length / 2];
            var spec = new LobbySpec
            {
                Kind = LobbyKind.Works,
                Title = new LocalText("A permit to fell wood for the city's works"),
                Target = FellingPermit.Target,
                CostCents = 1, // the permit costs nothing: the fee is part of the work's price
                CityPaysAll = true,
                HasLocation = true,
                Location = new MapPoint((int)Math.Round(middle.x), (int)Math.Round(middle.y)),
                Payload = new StateAllowFellingCommand(Stands),
            };
            return w.RequestFromState(spec, out string refused) == null ? refused : null;
        }
    }

    /// <summary>The state allows the wood in some stands to be felled for a work. Payload <c>state.felling</c>.</summary>
    public sealed class StateAllowFellingCommand : ISimCommand, IGovernedCommand, IProposalPayload, IStateWork, IValidatedCommand
    {
        public readonly float2[] Stands;

        [Net.NotSent] public int RequestId { get; set; }

        /// <summary>Stands allowed that were not before.</summary>
        public int Allowed { get; private set; }

        public string Reason { get; private set; }

        public StateAllowFellingCommand(float2[] stands) => Stands = stands ?? Array.Empty<float2>();

        public string Validate() => FellingPermit.Check(Stands);

        /// <summary>The state's own: only the rules (a granted request) or the state's office issue it.</summary>
        public string Permission => Permissions.StateOversight;

        public void Apply(EntityManager entityManager, ulong tick)
        {
            ForestStands stands = ForestrySession.Current;
            if (stands != null)
            {
                foreach (float2 p in Stands)
                {
                    if (stands.Permit(p.x, p.y)) Allowed++;
                }
            }

            // Nothing left to allow is no failure: the wood may have gone while the state decided.
            RoadStateAsks.Finish(entityManager, RequestId, Reason, 0, -1, Translations.Mark("the permit to fell wood"));
        }

        public string PayloadId => "state.felling";

        public void WritePayload(BinaryWriter o)
        {
            o.Write(Stands.Length);
            foreach (float2 p in Stands)
            {
                o.Write(p.x);
                o.Write(p.y);
            }
        }

        [ProposalPayloadReader("state.felling")]
        static StateAllowFellingCommand ReadPayload(BinaryReader i)
        {
            int count = i.ReadInt32();
            if (count < 0 || count > FellingPermit.MaxStands) throw new InvalidDataException("A felling permit names too many stands.");
            var stands = new float2[count];
            for (int k = 0; k < count; k++) stands[k] = new float2(i.ReadSingle(), i.ReadSingle());
            return new StateAllowFellingCommand(stands);
        }
    }
}
