using OpenSquare.Commands;
using OpenSquare.Core;
using OpenSquare.Core.Draw;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// The whole price of a roundabout and of a rebuild on the card by the cursor (M13 wave 2, after
    /// issue #886): the ring or the new lanes with their earthworks, wider deck and walls
    /// (<see cref="RoadBills"/>), the same sum the command checks the balance against, so "Can't
    /// afford it" shows before the click. Shift while rebuilding prices the whole street. Worked out
    /// again only when the plan, the road under the cursor, the lanes or the network change.
    /// </summary>
    public sealed partial class RoadTool
    {
        RoundaboutPlan m_PricedRoundabout;
        long m_RoundaboutBill;

        Entity m_PricedSegment = Entity.Null;
        CrossSection m_PricedSection;
        bool m_PricedStreet;
        uint m_PricedVersion;
        ulong m_PricedWoods;
        bool m_PricedClosed;
        long m_RebuildBill;
        int m_RebuildTunnelDays;
        string m_RebuildTunnelRefusal;
        System.Collections.Generic.List<InTheWay> m_RebuildBlocking;

        /// <summary>The wood a widening fells, on the card, and the permit it lacks (#1823).</summary>
        string m_RebuildWoodNote, m_RebuildWoodLocked;

        /// <summary>The card says that the rebuild under the cursor needs the permit, so the road is drawn as refused.</summary>
        bool RebuildShowsRefused { get; set; }

        /// <summary>
        /// The upgrade tool and the lane editor close the road for its works: sooner and cheaper, with
        /// the traffic sent round. Otherwise (the default) a lane stays open (issue #730).
        /// </summary>
        public static bool CloseRoadForWorks { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetWorksChoice() => CloseRoadForWorks = false;

        /// <summary>What the roundabout under the cursor costs the city in all, cents (0: nothing, or not the city's).</summary>
        long RoundaboutBill()
        {
            RoundaboutPlan plan = m_RoundaboutPlan;
            if (plan == null || !plan.Valid) return 0;
            if (!ReferenceEquals(plan, m_PricedRoundabout))
            {
                m_PricedRoundabout = plan;
                m_RoundaboutBill = ActsAsState ? 0 : RoadBills.RoundaboutCents(plan, GameSession.TerraformContext);
            }

            return m_RoundaboutBill;
        }

        /// <summary>Puts the roundabout's whole price on the card by the cursor (in the roundabout mode, after it is planned).</summary>
        void ShowRoundaboutPrice()
        {
            RoundaboutPlan plan = m_RoundaboutPlan;
            if (plan == null || !plan.Valid || RoundaboutStateRefusal(plan) != null || RoundaboutAsksTheState(plan)) return;
            long bill = RoundaboutBill();
            if (bill <= 0) return;
            CostPreview.Show(new CostQuote { CostCents = bill, UpkeepPerYearCents = plan.UpkeepPerYearCents }, Time.frameCount);
        }

        /// <summary>Puts the rebuild's whole price on the card by the cursor: the road under it, or its whole street with Shift.</summary>
        void ShowRebuildPrice(EntityManager em, Keyboard keyboard)
        {
            RebuildShowsRefused = false;
            if (m_HoverSegment == Entity.Null || !em.Exists(m_HoverSegment) || PickingLanes || (keyboard != null && keyboard.ctrlKey.isPressed)) return;
            bool street = KeyInput.Shift(keyboard);
            CrossSection chosen = Section;
            uint version = RoadNetworkEditor.GetDrawnVersion(em);
            if (m_HoverSegment != m_PricedSegment || !ReferenceEquals(chosen, m_PricedSection) || street != m_PricedStreet || version != m_PricedVersion || WoodsVersion() != m_PricedWoods || CloseRoadForWorks != m_PricedClosed)
            {
                m_PricedSegment = m_HoverSegment;
                m_PricedSection = chosen;
                m_PricedStreet = street;
                m_PricedVersion = version;
                m_PricedWoods = WoodsVersion();
                m_PricedClosed = CloseRoadForWorks;
                m_RebuildBill = 0;
                var wood = new System.Collections.Generic.List<Core.Forestry.ForestStands.Felling>();
                TerraformContext context = GameSession.TerraformContext;
                // In a tunnel (#1758): lanes that need wider bores are works that close it for days, or cannot be. Each
                // tunnel of the street pays its set-up once, as the commands charge it piece after piece.
                var tunnels = new RoadBills.TunnelRebuild();
                foreach (Entity piece in street ? StreetPieces(em, m_HoverSegment) : new System.Collections.Generic.List<Entity> { m_HoverSegment })
                {
                    CrossSection old = SegmentCrossSection.Read(em, piece);
                    CrossSection next = KeepingPaint(old, RoadNetworkEditor.ForSegment(em, piece, chosen));
                    if (LaneDraft.Same(old, next) || RebuildAsksTheState(old, next)) continue;   // nothing to do, or the state's to pay
                    m_RebuildBill += RoadBills.PieceCents(em, piece, next, context, ActsAsState, CloseRoadForWorks, tunnels);
                    if (context == TerraformContext.ScenarioEditor || RoadCosts.OwnerOf(next) != Core.Transport.TransportOwner.Municipal || next.HalfWidth <= old.HalfWidth + 0.01f) continue;
                    Core.Forestry.ForestStands.Felling felled = Simulation.Zoning.WoodlandWorks.OfSegments(em, new[] { piece }, next.HalfWidth);
                    wood.Add(felled);
                }

                m_RebuildWoodLocked = FellingPermit.Refusal(Core.Politics.GovernanceSession.LocalPlayer, wood.ToArray());   // the whole street is one work
                m_RebuildBill -= Simulation.Zoning.WoodlandWorks.SharedCents(wood);   // felled once where its pieces meet
                m_RebuildWoodNote = Simulation.Zoning.WoodlandWorks.Note(Simulation.Zoning.WoodlandWorks.Together(wood));

                m_RebuildTunnelDays = tunnels.Days;
                m_RebuildTunnelRefusal = tunnels.Problem;
                m_RebuildBlocking = tunnels.Blocking;
            }

            RebuildShowsRefused = m_RebuildTunnelRefusal == null && m_RebuildWoodLocked != null;
            if (m_RebuildTunnelRefusal != null) CostPreview.Show(new CostQuote { Refusal = Translations.T(m_RebuildTunnelRefusal) }, Time.frameCount);
            else if (m_RebuildWoodLocked != null) CostPreview.Show(new CostQuote { Refusal = Translations.T(m_RebuildWoodLocked) }, Time.frameCount);
            else if (m_RebuildBill > 0) CostPreview.Show(new CostQuote { CostCents = m_RebuildBill, BuildDays = m_RebuildTunnelDays, Note = m_RebuildWoodNote }, Time.frameCount);
        }
    }
}
