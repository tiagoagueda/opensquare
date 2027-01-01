using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Transit;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Builds a monorail line (issue #199) through points in order: stations,
    /// and bends the beam curves round (<see cref="MonorailLayout"/>). The
    /// municipality pays for the beam, the piers, the stations and the trains;
    /// refused, with <see cref="Reason"/>, when it cannot afford it or the line
    /// cannot be laid out there. A first (or last) point on another line of
    /// the same type starts it there (issue #1145): at one of its stations,
    /// sharing the platforms, or at a switch on its beam, sharing the beam
    /// back to the station behind (<see cref="MonorailEditor.FindJoin"/>).
    /// </summary>
    public sealed class AddMonorailLineCommand : ISimCommand, IValidatedCommand
    {
        /// <summary>The most points a line may have, and the depths with them.</summary>
        public const int MaxPoints = 1024;

        public readonly string Type;
        public readonly float3[] Points;

        /// <summary>Whether each point is a station (false: a bend).</summary>
        public readonly bool[] Stations;

        /// <summary>Trains to buy for it; 0 for the default for its length.</summary>
        public readonly int Trains;

        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>
        /// Where it goes into the ground (#1679), for each pair of stations, the last for the rest: NaN stays above, 0 goes straight on
        /// through a hill, more dives so many metres under the lowest ground between them. Empty for a line with no tunnels.
        /// </summary>
        [Net.AllowNonFinite] public readonly float[] Depths;

        /// <summary>For each station (#1679), the last for the rest: NaN above ground, else metres below it. Empty for all above ground.</summary>
        [Net.AllowNonFinite] public readonly float[] StationDepths;

        /// <summary>What was picked for its tunnels (#1763).</summary>
        public readonly LineTunnelWish Tunnels;

        /// <summary>The design and piers of the bridges it needs (#1765); <see cref="Core.Roads.Bridges.BridgeStyle.Auto"/> for the game's own pick.</summary>
        public readonly Core.Roads.Bridges.BridgeStyle BridgeStyle;
        public readonly Core.Roads.Bridges.BridgeForm BridgeForm;
        public readonly Core.Roads.Bridges.BridgePierForm BridgePiers;

        Core.Roads.Bridges.BridgeAsk Bridges => new Core.Roads.Bridges.BridgeAsk(BridgeStyle, BridgeForm, BridgePiers);

        public Entity Line { get; private set; }
        public int Number { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        public AddMonorailLineCommand(string type, IEnumerable<float3> points, IEnumerable<bool> stations, int trains = 0)
            : this(type, points, stations, trains, GameSession.IsScenarioEditor)
        {
        }

        public AddMonorailLineCommand(string type, IEnumerable<float3> points, IEnumerable<bool> stations, int trains, bool editor)
            : this(type, points, stations, null, trains, editor)
        {
        }

        /// <summary>A line that may go into the ground (#1679).</summary>
        public AddMonorailLineCommand(string type, IEnumerable<float3> points, IEnumerable<bool> stations, IEnumerable<float> depths, int trains, bool editor,
            IEnumerable<float> stationDepths = null, LineTunnelWish tunnels = default, Core.Roads.Bridges.BridgeAsk bridges = default)
        {
            BridgeStyle = bridges.Style;
            BridgeForm = bridges.Form;
            BridgePiers = bridges.Pier;
            Tunnels = tunnels;
            StationDepths = stationDepths == null ? new float[0] : new List<float>(stationDepths).ToArray();
            Depths = depths == null ? new float[0] : new List<float>(depths).ToArray();
            Type = type;
            Points = new List<float3>(points).ToArray();
            Stations = stations == null ? null : new List<bool>(stations).ToArray();
            Trains = trains;
            Editor = editor;
        }

        public string Validate() => Limits(Points, Depths, StationDepths, Tunnels) ?? Bridges.Wrong();

        /// <summary>What is wrong with a line's points and tunnels whatever the ground, or null; the request to the state asks it too.</summary>
        internal static string Limits(float3[] points, float[] depths, float[] stationDepths, in LineTunnelWish tunnels) =>
            CommandLimits.First(
                CommandLimits.Count("Points", points, MaxPoints),
                CommandLimits.Count("Depths", depths, MaxPoints),
                CommandLimits.Count("StationDepths", stationDepths, MaxPoints),
                tunnels.Known ? null : "Tunnels")
            ?? Deep("Depths", depths) ?? Deep("StationDepths", stationDepths);

        /// <summary>A depth is NaN, above ground, or metres below it.</summary>
        static string Deep(string field, float[] depths)
        {
            string wrong = null;
            for (int i = 0; wrong == null && depths != null && i < depths.Length; i++)
            {
                if (!float.IsNaN(depths[i])) wrong = CommandLimits.Range(field, depths[i], 0f, 2_000f);
            }

            return wrong;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            MonorailType type = MonorailCatalog.Type(Type);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (type != null && !Editor && budget != null)
            {
                MonorailLayout layout = MonorailEditor.Plan(entityManager, type, Points, Stations, Depths, StationDepths, Tunnels, Bridges, Editor);
                if (layout.Ok && !budget.CanAfford(layout.BuildCents(type, MonorailEditor.TrainsFor(entityManager, type, layout, Trains))))
                {
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }
            }

            Line = MonorailEditor.AddLine(entityManager, Type, Points, Stations, Depths, Trains, Editor, out string reason, out long cost, StationDepths, Tunnels, Bridges);
            Reason = reason;
            if (Line == Entity.Null)
            {
                return;
            }

            Number = entityManager.GetComponentData<MonorailLine>(Line).Number;
            CostCents = cost;
            if (cost > 0 && budget != null)
            {
                budget.Pay("construction:transport", cost);
                budget.ReportProject(cost, new ProjectSite(type.Name, Points[0].x, Points[0].z), ProjectTags.Transport, ProjectTags.Transit);   // its first station (#762)
            }

            // A monorail is a transit line too, for promises (issue #316).
            if (!Editor)
            {
                PoliticsSession.Current?.ReportBuilt(PromiseTags.Transit);
            }
        }
    }

    /// <summary>
    /// Builds a monorail depot (issue #1145): its switch where <see cref="Click"/> is on a
    /// line's beam, its yard toward <see cref="Yard"/> (<see cref="MonorailDepots.Plan"/>).
    /// The municipality pays for the switch, the access beam and its piers and the depot;
    /// refused, with <see cref="Reason"/>, when it cannot afford it or the depot cannot be
    /// built there.
    /// </summary>
    public sealed class AddMonorailDepotCommand : ISimCommand, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): whether they need the state's permit to fell a wood (#1823).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>The monorail type it must serve, or null for the line's.</summary>
        public readonly string Type;
        public readonly float3 Click;
        public readonly float3 Yard;

        [Net.RulesOnly] public readonly bool Editor;

        public int Number { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        public AddMonorailDepotCommand(string type, float3 click, float3 yard)
            : this(type, click, yard, GameSession.IsScenarioEditor)
        {
        }

        public AddMonorailDepotCommand(string type, float3 click, float3 yard, bool editor)
        {
            Type = type;
            Click = click;
            Yard = yard;
            Editor = editor;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            MunicipalBudget budget = EconomySession.Current?.Budget;
            MonorailDepotLayout layout = MonorailDepotEditor.Plan(entityManager, Click, Yard, out int _, out MonorailType type);
            Core.Forestry.ForestStands.Felling wood = Simulation.Zoning.WoodlandWorks.OfYard(layout); // #1823
            if (!Editor)
            {
                if (budget != null && layout.Ok && type != null && !budget.CanAfford(layout.BuildCents(type) + Simulation.Zoning.WoodlandWorks.FeeCents(wood)))
                {
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }

                if ((Reason = FellingPermit.Refuse(Issuer, wood)) != null) return;
            }

            Entity e = MonorailDepotEditor.AddDepot(entityManager, Type, Click, Yard, Editor, out string reason, out long cost);
            Reason = reason;
            if (e == Entity.Null)
            {
                return;
            }

            Simulation.Zoning.WoodlandWorks.FellForCity(wood, Editor);
            MonorailDepot depot = entityManager.GetComponentData<MonorailDepot>(e);
            Number = depot.Number;
            CostCents = cost;
            if (cost > 0 && budget != null)
            {
                budget.Pay("construction:transport", cost);
                string name = MonorailCatalog.Type(depot.TypeId)?.Name ?? depot.TypeId;
                budget.ReportProject(cost, new ProjectSite(name, depot.Yard.x, depot.Yard.z), ProjectTags.Transport, ProjectTags.Transit);
            }
        }
    }

    /// <summary>Takes down a monorail depot, by number (issue #1145); the lines it served run only the trains other depots have room for.</summary>
    public sealed class RemoveMonorailDepotCommand : ISimCommand
    {
        public readonly int Number;

        public bool Removed { get; private set; }

        public RemoveMonorailDepotCommand(int number)
        {
            Number = number;
        }

        public void Apply(EntityManager entityManager, ulong tick) => Removed = MonorailDepotEditor.RemoveDepot(entityManager, Number);
    }

    /// <summary>Takes down a monorail line, by number; refused, with <see cref="Reason"/>, while another starts on its beams (issue #1145).</summary>
    public sealed class RemoveMonorailLineCommand : ISimCommand
    {
        public readonly int Number;

        public bool Removed { get; private set; }

        public string Reason { get; private set; }

        public RemoveMonorailLineCommand(int number)
        {
            Number = number;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Removed = MonorailEditor.RemoveLine(entityManager, Number, out string reason);
            Reason = reason;
        }
    }

    /// <summary>
    /// Sets how many trains a monorail line runs (between one and what its
    /// signalling allows). New trains are bought (refused, with
    /// <see cref="Reason"/>, when the city cannot afford them); trains taken
    /// off bring nothing back.
    /// </summary>
    public sealed class SetMonorailTrainsCommand : ISimCommand
    {
        public readonly int Number;
        public readonly int Trains;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>The trains the line has now (0: no such line).</summary>
        public int Result { get; private set; }

        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        public SetMonorailTrainsCommand(int number, int trains)
            : this(number, trains, GameSession.IsScenarioEditor)
        {
        }

        public SetMonorailTrainsCommand(int number, int trains, bool editor)
        {
            Number = number;
            Trains = trains;
            Editor = editor;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity e = MonorailEditor.FindLine(entityManager, Number);
            if (e == Entity.Null)
            {
                Reason = Translations.Mark("There is no such monorail.");
                return;
            }

            MonorailLine line = entityManager.GetComponentData<MonorailLine>(e);
            MonorailType type = MonorailCatalog.Type(line.TypeId);
            MunicipalBudget budget = EconomySession.Current?.Budget;
            if (type != null && !Editor && budget != null)
            {
                int wanted = MonorailEditor.TrainsFor(entityManager, type, MonorailEditor.Built(entityManager, e), math.max(1, Trains), Number);
                long price = math.max(0, wanted - line.Trains) * type.TrainCents;
                if (price > 0 && !budget.CanAfford(price))
                {
                    Reason = Translations.Mark("The city cannot afford it.");
                    return;
                }
            }

            Result = MonorailEditor.SetTrains(entityManager, Number, Trains, out int bought);
            if (type != null && bought > 0 && !Editor)
            {
                CostCents = bought * type.TrainCents;
                budget?.Pay("construction:transport", CostCents);
            }
        }
    }

    /// <summary>Sets a monorail line's colour on the map (0xRRGGBB; 0 for its number's).</summary>
    public sealed class SetMonorailColourCommand : ISimCommand
    {
        public readonly int Number;
        public readonly int Colour;

        public bool Done { get; private set; }

        public SetMonorailColourCommand(int number, int colour)
        {
            Number = number;
            Colour = colour;
        }

        public void Apply(EntityManager entityManager, ulong tick) => Done = MonorailEditor.SetColour(entityManager, Number, Colour);
    }
}
