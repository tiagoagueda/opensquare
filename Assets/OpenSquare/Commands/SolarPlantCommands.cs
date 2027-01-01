using OpenSquare.Core;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Politics;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Utilities;
using OpenSquare.Simulation.Utilities;
using Unity.Entities;
using Unity.Mathematics;

namespace OpenSquare.Commands
{
    /// <summary>
    /// Builds a solar power plant from a drawn outline (issue #42), or redraws
    /// the site of the plant whose site holds <see cref="Existing"/>, which
    /// lays its panels out again. The game lays the panels out
    /// (<see cref="SolarFarm"/>) and puts the service building with the
    /// transformer at the edge nearest a road. Refused, with <see cref="Reason"/>,
    /// where the ruleset or scenario does not let the municipality build
    /// power plants, on a protected area, with no road near, with no room for
    /// panels, or when the city cannot pay: the plant and its panels, or the
    /// panels a redrawn site adds. What the city pays for is public works
    /// (<see cref="PublicWorks"/>, issue #1786), judged by the whole plant with
    /// the panels added: above the mayor's tier, or a contested project of the
    /// ruleset, it is proposed and built from the approved copy.
    /// </summary>
    public sealed class BuildSolarPlantCommand : ISimCommand, IProposalPayload, IIssuedCommand
    {
        /// <summary>Who issued it (set by ApplyCommandsSystem): its proposal, when it goes to politics, is their party's (issue #546).</summary>
        [Net.NotSent] public int Issuer { get; set; } = GovernanceActors.LocalPlayer;

        /// <summary>The site's corners, metres east and north, in drawing order.</summary>
        public readonly float2[] Outline;

        /// <summary>A point inside the site of the plant to redraw, or null for a new plant.</summary>
        public readonly float2? Existing;

        [Net.RulesOnly] public readonly bool Editor;

        /// <summary>Politics approved it (the copy carried out once enacted): no consent asked again.</summary>
        [Net.RulesOnly] public readonly bool Approved;

        /// <summary>It went to politics: nothing is built until it is approved.</summary>
        public bool Proposed { get; private set; }

        public Entity Built { get; private set; }
        public string Reason { get; private set; }
        public long CostCents { get; private set; }

        /// <summary>Panels laid out, once built.</summary>
        public int Panels { get; private set; }

        public BuildSolarPlantCommand(float2[] outline, float2? existing = null) : this(outline, existing, GameSession.IsScenarioEditor)
        {
        }

        public BuildSolarPlantCommand(float2[] outline, float2? existing, bool editor, bool approved = false)
        {
            Outline = outline != null ? (float2[])outline.Clone() : null;
            Existing = existing;
            Editor = editor;
            Approved = approved;
        }

        /// <summary>The copy politics carries out once it approves the plant.</summary>
        public BuildSolarPlantCommand AsApproved() => new BuildSolarPlantCommand(Outline, Existing, Editor, approved: true) { Issuer = Issuer };

        // Kept in saved games while its proposal is open.
        public string PayloadId => "utilities.solar_plant";

        public void WritePayload(System.IO.BinaryWriter o)
        {
            o.Write(Outline?.Length ?? 0);
            if (Outline != null)
            {
                foreach (float2 c in Outline)
                {
                    o.Write(c.x);
                    o.Write(c.y);
                }
            }

            o.Write(Existing.HasValue);
            if (Existing.HasValue)
            {
                o.Write(Existing.Value.x);
                o.Write(Existing.Value.y);
            }

            o.Write(Editor);
        }

        [ProposalPayloadReader("utilities.solar_plant")]
        static BuildSolarPlantCommand ReadPayload(System.IO.BinaryReader i)
        {
            var outline = new float2[global::OpenSquare.Core.Saving.BoundedRead.Count(i, 8, what: "the solar plant's outline")];
            for (int k = 0; k < outline.Length; k++) outline[k] = new float2(i.ReadSingle(), i.ReadSingle());
            float2? existing = i.ReadBoolean() ? new float2(i.ReadSingle(), i.ReadSingle()) : (float2?)null;
            return new BuildSolarPlantCommand(outline, existing, i.ReadBoolean(), approved: true);
        }

        /// <summary>Whether the city may build <paramref name="plan"/> now; else it went to politics or was turned down not long ago, and <see cref="Reason"/> says which.</summary>
        bool Consented(EntityManager em, UtilityLayer layer, SolarPlan plan)
        {
            if (Editor || Approved || plan.CostCents <= 0 || GameSetup.Current.Has(Cheats.GodModeGovernment) ||
                UtilityEditor.OperatorOf(em, layer) == UtilityOperator.Concession)
            {
                return true;
            }

            FacilityType type = SolarPlants.Type;
            int sponsor = CommandSponsor.Of(this);
            string project = ContestedProjects.OfUtility(type.Id);
            bool consent;
            Proposal answer;
            string proposed;
            if (ContestedProjects.Listed(project))
            {
                consent = ContestedProjects.Consent(project, () => ContestedProjects.Request(sponsor, project, type.Name,
                    plan.CostCents, plan.Service.x, plan.Service.z, 1_000, AsApproved()), out answer);
                proposed = Translations.Mark("Proposed: a contested project, it is built once it is approved.");
            }
            else
            {
                long total = SolarFarm.CostCents(plan.Layout.Panels);
                consent = PublicWorks.Consent(total, sponsor, () => PublicWorks.Request(sponsor, type.Name, plan.CostCents,
                    plan.Service.x, plan.Service.z, 300, AsApproved(), total), out answer);
                proposed = Translations.Mark("Proposed: public works above the mayor's limit, built once approved.");
            }

            if (consent) return true;
            Proposed = PoliticsSession.StandsProposed(answer, out string why);
            Reason = why ?? proposed;
            return false;
        }

        public void Apply(EntityManager entityManager, ulong tick)
        {
            Entity plant = Entity.Null;
            if (Existing.HasValue && (plant = SolarPlants.FindAt(entityManager, Existing.Value)) == Entity.Null)
            {
                Reason = Translations.Mark("No solar plant there.");
                return;
            }

            SolarPlan plan = SolarPlants.Plan(entityManager, Outline, plant, Editor);
            if ((Reason = plan.Reason) != null)
            {
                return;
            }

            UtilityLayer layer = SolarPlants.Type.Layer;
            Core.Forestry.ForestStands.Felling wood = Simulation.Zoning.WoodlandWorks.OfSolar(Outline, plan); // #1823
            long felling = Editor ? 0 : PlaceUtilityFacilityCommand.WoodCost(entityManager, SolarPlants.Type, wood);
            if ((Reason = PlaceUtilityFacilityCommand.CannotAfford(entityManager, layer, plan.CostCents + felling, Editor)) != null)
            {
                return;
            }

            if (!Editor && (Reason = PlaceUtilityFacilityCommand.FellingRefusal(entityManager, SolarPlants.Type, wood, Issuer, refuse: true)) != null)
            {
                return;
            }

            if (!Consented(entityManager, layer, plan))
            {
                return;
            }

            Built = SolarPlants.Apply(entityManager, plant, plan, Editor, out string reason, out long cost);
            Reason = reason;
            if (Built != Entity.Null)
            {
                Panels = plan.Layout.Panels;
                Simulation.Zoning.WoodlandWorks.Fell(wood, citySells: felling > 0, felling);
                CostCents = PlaceUtilityFacilityCommand.Charge(entityManager, layer, cost, Editor, RoadCharges.SiteAt(plan.Service));
            }
        }
    }
}
