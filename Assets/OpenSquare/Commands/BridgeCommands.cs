using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// An order for the bridge nearest a point (#1765): close it for works or open it, inspect it, repair it, renew its worn
    /// parts now or on a day, put a limit on it, guard its piers against ships, or build another in its place. The whole
    /// bridge, over all its segments and second decks, as <see cref="BridgeOperations.Quote"/> prices it first. Addressed by
    /// position, with the deck's height, so replays do not depend on entity ids.
    /// </summary>
    public sealed class OrderBridgeWorksCommand : ISimCommand, IMultiGovernedCommand, IValidatedCommand, IIssuedCommand
    {
        /// <summary>How far from a bridge its point may be, metres.</summary>
        public const float Radius = 12f;

        /// <summary>The longest closure and the latest planned renewal, days.</summary>
        public const int MaxDays = 3_650;

        public readonly float3 Point;
        public readonly BridgeOrderKind Kind;
        public readonly BridgeWorksWay Way;
        public readonly int Days;
        public readonly BridgeParts Parts;
        public readonly BridgeLimit Limit;
        public readonly BridgeStyle Style;
        public readonly BridgeForm Form;
        public readonly BridgePierForm Piers;

        public bool Applied { get; private set; }

        /// <summary>Why the command did nothing, in English for the UI to translate; null when applied.</summary>
        public string Refusal { get; private set; }

        /// <summary>What it cost the city and the state, cents, below 0 when it gave money back, and the days its works take.</summary>
        public long CostCents { get; private set; }
        public int WorksDays { get; private set; }

        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        public OrderBridgeWorksCommand(float3 point, in BridgeOrder order)
        {
            Point = point;
            Kind = order.Kind;
            Way = order.Way;
            Days = math.clamp(order.Days, -1, MaxDays);
            Parts = order.Parts;
            Limit = order.Limit;
            Style = order.Style;
            Form = order.Form;
            Piers = order.Piers;
        }

        /// <summary>The limits its constructor keeps to, checked again for a peer's copy, which none made (issue #500).</summary>
        public string Validate() => CommandLimits.First(
            CommandLimits.Range("Kind", (int)Kind, 0, (int)BridgeOrderKind.Cancel),
            CommandLimits.Range("Way", (int)Way, 0, (int)BridgeWorksWay.Nights),
            CommandLimits.Range("Days", Days, -1, MaxDays),
            CommandLimits.Range("Parts", (int)Parts, 0, (int)BridgeParts.All),
            CommandLimits.Range("Limit", (int)Limit, 0, (int)BridgeLimit.Closed),
            System.Enum.IsDefined(typeof(BridgeStyle), Style) ? null : "Style is not a bridge's",
            System.Enum.IsDefined(typeof(BridgeForm), Form) ? null : "Form is not a bridge design",
            System.Enum.IsDefined(typeof(BridgePierForm), Piers) ? null : "Piers is not a form of pier");

        /// <summary>The city's permission for its decks, and the state's for each kind of way of the state's on the bridge: it pays for those.</summary>
        public IEnumerable<string> PermissionsIn(EntityManager em)
        {
            string municipal = Kind == BridgeOrderKind.Limit ? Permissions.RoadsTraffic : Permissions.RoadsBuild;
            BridgeOperations.Bridge bridge = MapSession.HasMap ? BridgeOperations.Find(em, Point, Radius) : null;
            var needs = new List<string>();
            foreach (BridgeOperations.Piece p in bridge?.Pieces ?? new List<BridgeOperations.Piece>())
            {
                string one = p.Section != null && RoadCosts.IsState(p.Section) ? RoadCosts.StatePermission(p.Section) : municipal;
                if (!needs.Contains(one)) needs.Add(one);
            }

            if (needs.Count == 0) needs.Add(municipal);
            return needs;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            BridgeOperations.Bridge bridge = MapSession.HasMap ? BridgeOperations.Find(em, Point, Radius) : null;
            if (bridge == null)
            {
                Refusal = Translations.Mark("There is no bridge there.");
                return;
            }

            var order = new BridgeOrder { Kind = Kind, Way = Way, Days = Days, Parts = Parts, Limit = Limit, Style = Style, Form = Form, Piers = Piers };
            Refusal = BridgeOperations.Place(em, bridge, order, EconomySession.Current?.Budget, out BridgeQuote quote);
            Applied = Refusal == null;
            if (!Applied) return;
            WorksDays = quote.Days;
            CostCents = Kind == BridgeOrderKind.Renew && Days != 0 ? 0 : quote.Cost.Total;
        }
    }
}
