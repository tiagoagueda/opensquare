using OpenSquare.Commands;
using OpenSquare.Core.Forestry;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Presentation.Tools
{
    /// <summary>
    /// What a tool says before a click of the wood it would fell (issue #1823): the fee and a note for the card by the
    /// cursor, or that the state has to permit it first. The default says nothing.
    /// </summary>
    public struct WoodOnClick
    {
        public long FeeCents;

        /// <summary>For the card, translated; null for no wood.</summary>
        public string Note;

        /// <summary>Why it is refused, marked for translation; null when it may be built.</summary>
        public string Locked;

        float2[] m_NeedPermit;

        /// <summary>For a work the city pays for.</summary>
        public static WoodOnClick Of(params ForestStands.Felling[] works)
        {
            ForestStands.Felling wood = works.Length == 1 ? works[0] : WoodlandWorks.Together(works);
            if (wood == null || !wood.Any) return default;
            string locked = FellingPermit.Refusal(GovernanceSession.LocalPlayer, wood);
            return new WoodOnClick
            {
                FeeCents = WoodlandWorks.FeeCents(wood),
                Note = WoodlandWorks.Note(wood),
                Locked = locked,
                m_NeedPermit = locked == null ? null : FellingPermit.Stands(wood),
            };
        }

        /// <summary>For a utility facility: a concessionaire that builds it fells and pays for itself.</summary>
        public static WoodOnClick Of(ForestStands.Felling wood, EntityManager em, FacilityType type) =>
            PlaceUtilityFacilityCommand.WoodCost(em, type, wood) > 0 ? Of(wood) : default;

        /// <summary>A click on what is refused: the button by the tool's hint asks the state for the permit.</summary>
        public void Ask(object owner)
        {
            if (Locked != null) StateAsks.OfferFelling(owner, m_NeedPermit);
        }
    }
}
