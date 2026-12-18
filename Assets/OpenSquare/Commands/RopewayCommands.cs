using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Builds a cable car line (issue #196) through stations at the given
    /// points, in order, and the bends <see cref="Bends"/> marks among them
    /// (issue #1144: a tower turning the line, or an angle station without
    /// passengers where the turn is larger); the towers go where the ground
    /// needs them (<see cref="RopewayLayout"/>). The municipality pays for it;
    /// refused, with <see cref="Reason"/>, when it cannot afford it or the
    /// line cannot be laid out there.
    /// </summary>
    public sealed class AddCableCarLineCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The most points (stations and bends) a line may have.</summary>
        public const int MaxPoints = 64;

        public readonly string Type;
        public readonly float3[] Stations;

        /// <summary>Which of <see cref="Stations"/> are bends, not stations (issue #1144); null or shorter: the rest are stations.</summary>
        public readonly bool[] Bends;

        [Net.RulesOnly] public readonly bool Editor;

        public Entity Line { get; private set; }
        public int Number { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        public AddCableCarLineCommand(string type, IEnumerable<float3> stations)
            : this(type, stations, GameSession.IsScenarioEditor)
        {
        }

        public AddCableCarLineCommand(string type, IEnumerable<float3> stations, bool editor)
            : this(type, stations, null, editor)
        {
        }

        public AddCableCarLineCommand(string type, IEnumerable<float3> points, IEnumerable<bool> bends, bool editor)
        {
            Type = type;
            Stations = new List<float3>(points).ToArray();
            Bends = bends == null ? new bool[0] : new List<bool>(bends).ToArray();
            Editor = editor;
        }

        public string Validate() => CommandLimits.First(
            CommandLimits.Count("Stations", Stations, MaxPoints),
            CommandLimits.Count("Bends", Bends, MaxPoints));

        /// <summary>Whether each point is a station (false: a bend).</summary>
        public bool[] IsStation()
        {
            var stations = new bool[Stations?.Length ?? 0];
            for (int i = 0; i < stations.Length; i++) stations[i] = Bends == null || i >= Bends.Length || !Bends[i];
            return stations;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            RopewayType type = RopewayCatalog.Type(Type);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (type != null && !Editor && budget != null)
            {
                RopewayLayout layout = RopewayEditor.Plan(type, Stations, IsStation());
                if (layout.Ok && !budget.CanAfford(layout.BuildCents(type)))
                {
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }
            }

            Line = RopewayEditor.AddLine(entityManager, Type, Stations ?? new float3[0], IsStation(), Editor, out string reason, out long cost);
            Reason = reason;
            if (Line == Entity.Null)
            {
                return;
            }

            Number = entityManager.GetComponentData<CableCarLine>(Line).Number;
            CostCents = cost;
            if (cost > 0)
            {
                budget?.Pay("construction:transport", cost);
            }

            // A cable car is a transit line too, for promises (issue #316).
            if (!Editor)
            {
                Core.Politics.PoliticsSession.Current?.ReportBuilt(Core.Politics.PromiseTags.Transit);
            }
        }
    }

    /// <summary>Takes down a cable car line, by number.</summary>
    public sealed class RemoveCableCarLineCommand : ISimCommand
    {
        public readonly int Number;

        public bool Removed { get; private set; }

        public RemoveCableCarLineCommand(int number)
        {
            Number = number;
        }

        public void Apply(EntityManager entityManager, ulong tick) => Removed = RopewayEditor.RemoveLine(entityManager, Number);
    }

    /// <summary>Sets a cable car line's colour on the map (0xRRGGBB; 0 for its number's).</summary>
    public sealed class SetCableCarColourCommand : ISimCommand
    {
        public readonly int Number;
        public readonly int Colour;

        public bool Done { get; private set; }

        public SetCableCarColourCommand(int number, int colour)
        {
            Number = number;
            Colour = colour;
        }

        public void Apply(EntityManager entityManager, ulong tick) => Done = RopewayEditor.SetColour(entityManager, Number, Colour);
    }
}
