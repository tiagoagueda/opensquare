using System;
using System.Collections.Generic;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Networks;
using OpenSquare.Core.Politics;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Rebuilds a whole street at once (issue #1823): each of its pieces as by <see cref="SetCrossSectionCommand"/>, with its
    /// price, works and rules, but as one work: the wood all of them fell counts together against the hectare that needs
    /// the state's permit (<see cref="FellingPermit"/>), and without it no piece is rebuilt. A piece refused for a reason of
    /// its own stays as it is, and <see cref="Reason"/> tells the first. Roads dragged over one by one are works of their own.
    /// </summary>
    public sealed class RebuildStreetCommand : ISimCommand, IMultiGovernedCommand, IIssuedCommand, IValidatedCommand, Core.Notifications.ICommandOutcome
    {
        /// <summary>The most pieces in one command; a longer street is sent as several (<see cref="Of"/>).</summary>
        public const int MaxPieces = NetworkRuns.MaxPieces;

        public readonly SetCrossSectionCommand[] Pieces;

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>Pieces rebuilt.</summary>
        public int Changed { get; private set; }

        /// <summary>What it cost their owner, cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>It was carried out, whether or not anything could be rebuilt.</summary>
        public bool Done { get; private set; }

        /// <summary>The first refusal, marked for translation; null when every piece was rebuilt.</summary>
        public string Reason { get; private set; }

        public bool DidSomething => Changed > 0;

        public RebuildStreetCommand(SetCrossSectionCommand[] pieces) => Pieces = pieces ?? Array.Empty<SetCrossSectionCommand>();

        /// <summary>The commands that rebuild these pieces: one, unless there are more than a command holds.</summary>
        public static List<RebuildStreetCommand> Of(List<SetCrossSectionCommand> pieces)
        {
            var commands = new List<RebuildStreetCommand>();
            for (int i = 0; i < pieces.Count; i += MaxPieces) commands.Add(new RebuildStreetCommand(pieces.GetRange(i, Math.Min(MaxPieces, pieces.Count - i)).ToArray()));
            return commands;
        }

        public string Validate()
        {
            if (CommandLimits.Count("Pieces", Pieces, MaxPieces, nullable: false) is string problem) return problem;
            foreach (SetCrossSectionCommand piece in Pieces)
            {
                if (piece == null) return "a piece of the street is missing";
                if (CommandLimits.Problem(piece) is string bad) return bad;
            }

            return null;
        }

        /// <summary>Every permission a piece needs, once each.</summary>
        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            var seen = new List<string>();
            foreach (SetCrossSectionCommand piece in Pieces ?? Array.Empty<SetCrossSectionCommand>())
            {
                if (piece == null) continue;
                foreach (string permission in piece.PermissionsIn(em))
                {
                    if (!seen.Contains(permission)) seen.Add(permission);
                }
            }

            if (seen.Count == 0) seen.Add(Permissions.RoadsBuild);
            return seen;
        }

        /// <summary>Where it builds, for the municipalities' check (<see cref="LandPlaces"/>).</summary>
        public IEnumerable<float2> Places()
        {
            foreach (SetCrossSectionCommand piece in Pieces ?? Array.Empty<SetCrossSectionCommand>())
            {
                if (piece != null) yield return piece.Point.xz;
            }
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Done = true;
            Reason = Validate();
            if (Reason != null) return;
            Reason = FellingPermit.Refuse(Issuer, WoodOf(entityManager, Pieces));
            if (Reason != null) return;
            foreach (SetCrossSectionCommand piece in Pieces)
            {
                piece.Issuer = Issuer;
                piece.Apply(entityManager, tick);
                if (piece.Applied)
                {
                    Changed++;
                    CostCents += piece.CostCents;
                }
                else Reason ??= piece.Reason;
            }
        }

        /// <summary>The wood rebuilding these pieces fells at the city's cost, piece by piece.</summary>
        public static ForestStands.Felling[] WoodOf(EntityManager em, IEnumerable<SetCrossSectionCommand> pieces)
        {
            var wood = new List<ForestStands.Felling>();
            foreach (SetCrossSectionCommand piece in pieces)
            {
                if (piece.WoodIn(em) is { } felled) wood.Add(felled);
            }

            return wood.ToArray();
        }
    }
}
