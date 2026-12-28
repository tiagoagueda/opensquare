using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Core.Underground;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Lays a utility line over the standing bridge nearest a point, from end to end of the deck there, or takes it out
    /// (#1765), as <see cref="SetTunnelLineCommand"/> does through a tunnel: the deck must have room for it, and it may need
    /// an open or a large bridge (<see cref="Core.Roads.Bridges.BridgeLines"/>). Its owner pays. It is works of days with one
    /// lane of the deck closed; a line being laid carries nothing until they end, and one taken out stops carrying at once
    /// (<see cref="BridgeOperations.SetLine"/>). Addressed by position, with the deck's height.
    /// </summary>
    public sealed class SetBridgeLineCommand : ISimCommand, IWorldGovernedCommand, IValidatedCommand
    {
        public readonly float3 Point;
        public readonly BoreLine Line;
        public readonly bool On;
        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Asked of the state (see <see cref="PlaceUtilityFacilityCommand.AsState"/>).</summary>
        public bool AsState { get; set; }

        public bool Applied { get; private set; }

        /// <summary>What its owner paid, in cents.</summary>
        public long CostCents { get; private set; }

        /// <summary>The days of works it started; 0 where it was done at once.</summary>
        public int Days { get; private set; }

        /// <summary>Why the command did nothing, in English for the UI to translate or translated; null when applied.</summary>
        public string Refusal { get; private set; }

        public SetBridgeLineCommand(float3 point, BoreLine line, bool on)
        {
            Point = point;
            Line = line;
            On = on;
            Editor = GameSession.IsScenarioEditor;
        }

        /// <summary>A line this game knows, checked again for a peer's copy (issue #500).</summary>
        public string Validate() => CommandLimits.Range("Line", (long)Line, 0, BoreLines.All.Length - 1);

        /// <summary><c>state.grid</c> for the state's line asked of the state; else the permission of the road or railway on the bridge.</summary>
        public string PermissionIn(EntityManager em)
        {
            if (Transmission.IsStateWork(UtilityRules.Current, AsState, Editor, SetTunnelLineCommand.TypeOf(Line))) return Permissions.StateGrid;
            Entity deck = Entity.Null;
            if (MapSession.HasMap) BridgeOperations.Find(em, Point, OrderBridgeWorksCommand.Radius, out deck);
            CrossSection section = deck == Entity.Null ? null : SegmentCrossSection.Read(em, deck);
            return section != null && RoadCosts.IsState(section) ? RoadCosts.StatePermission(section) : Permissions.RoadsBuild;
        }

        /// <summary>
        /// What the command would answer for a deck of a bridge, changing nothing: why it cannot be, for the UI to translate,
        /// or null with what the deck's owner pays (nothing in the scenario editor, or for the state's own work) and the days
        /// of works (none in the scenario editor). The card and the console ask it, so they show what the command will do.
        /// </summary>
        public static string Check(EntityManager em, BridgeOperations.Bridge bridge, IReadOnlyList<BridgeOperations.Piece> deck, BoreLine line, bool on, bool editor, bool asState,
            out long cents, out int days)
        {
            cents = 0;
            days = 0;
            // TRANSLATORS: Why a utility line cannot be laid over a bridge: the game's data has no pipe or cable of that kind. On the bridge's card and in the console
            if (!System.Enum.IsDefined(typeof(BoreLine), line)) return Translations.Mark("No such pipe or cable can be laid in this game.");
            if (SetTunnelLineCommand.NotOurs(em, line, on, editor, asState) is string notOurs) return notOurs;
            string refusal = BridgeOperations.PriceLine(em, bridge, deck, line, on, out cents, out days);
            if (editor || Transmission.IsStateWork(UtilityRules.Current, asState, editor, SetTunnelLineCommand.TypeOf(line))) cents = 0;
            if (editor) days = 0;
            return refusal;
        }

        public void Apply(EntityManager em, ulong tick)
        {
            Applied = false;
            CostCents = 0;
            Days = 0;
            Entity on = Entity.Null;
            BridgeOperations.Bridge bridge = MapSession.HasMap ? BridgeOperations.Find(em, Point, OrderBridgeWorksCommand.Radius, out on) : null;
            if (bridge == null)
            {
                Refusal = Translations.Mark("There is no bridge there.");
                return;
            }

            List<BridgeOperations.Piece> deck = BridgeOperations.DeckOf(em, bridge, on);
            Refusal = Check(em, bridge, deck, Line, On, Editor, AsState, out long cents, out int days);
            if (Refusal != null) return;
            CrossSection section = SegmentCrossSection.Read(em, on);
            TransportOwner owner = RoadCosts.OwnerOf(section);
            if (!RoadCharges.CanAfford(owner, cents))
            {
                Refusal = Translations.Mark("The city cannot pay for that.");
                return;
            }

            float3 at = em.GetComponentData<RoadSegment>(on).Curve.Position(0.5f);
            if (!BridgeOperations.SetLine(em, deck, Line, On, days, Editor ? TerraformContext.ScenarioEditor : TerraformContext.Game))
            {
                // TRANSLATORS: Why a utility line cannot be laid over a bridge: the road or track on it is too narrow for one more line. On the bridge's card and in the console
                Refusal = Translations.Mark("The road or track on the bridge has no place for that line.");
                return;
            }

            RoadCharges.Pay(owner, cents, section, RoadCharges.SiteAt(at));
            // The lane closes for the works.
            RoadNetworkEditor.Touch(em, em.GetComponentData<RoadSegment>(on).Start);
            CostCents = cents;
            Days = days;
            Applied = true;
        }
    }
}
