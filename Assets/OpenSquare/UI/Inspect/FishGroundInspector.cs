using System;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Farming;
using OpenSquare.Core.Fishing;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Simulation.Zoning;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// A fishing ground's selected card (issue #681): with the Food and timber
    /// map mode on its fish view and nothing in hand, a click on water shows
    /// the stock against what the water holds at most, how hard it is fished,
    /// whether it is a reserve and the fleets that fish it. Read only.
    /// <see cref="InspectTarget.Id"/> is the ground's cell (<see cref="IdOf"/>).
    /// </summary>
    public sealed class FishGroundInspector : IInspector
    {
        public static readonly FishGroundInspector Instance = new FishGroundInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>The cell of the ground under a point, packed; -1 for none.</summary>
        static long IdOf(FishingGrounds grounds, float x, float z)
        {
            if (grounds == null || !grounds.TryGetAt(x, z, out Ground g) || g.Kind == GroundKind.None) return -1;
            int i = (int)Math.Floor((x - grounds.OriginX) / FishingGrounds.CellMetres);
            int j = (int)Math.Floor((z - grounds.OriginZ) / FishingGrounds.CellMetres);
            return ((long)i << 32) | (uint)j;
        }

        static bool TryGet(long id, out FishingGrounds grounds, out Ground ground, out int i, out int j)
        {
            grounds = FishingSession.Current;
            i = (int)(id >> 32);
            j = (int)(id & 0xffffffffL);
            ground = default;
            return grounds != null && grounds.TryGet(i, j, out ground) && ground.Kind != GroundKind.None;
        }

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            if (!MapSession.HasMap || float.IsInfinity(groundDistance) || groundDistance <= 0f) return false;
            if (!HarvestOverlay.IsUp || HarvestOverlay.View != HarvestView.Fish) return false;
            Vector3 hit = ray.GetPoint(groundDistance);
            long id = IdOf(FishingSession.Current, hit.x, hit.z);
            if (id < 0) return false;
            target = new InspectTarget(Entity.Null, id);
            // The water itself: a boat or a pier on it wins.
            distance = groundDistance + 0.5f;
            return true;
        }

        public bool Exists(EntityManager em, in InspectTarget target) => MapSession.HasMap && TryGet(target.Id, out _, out _, out _, out _);

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            if (!TryGet(target.Id, out FishingGrounds grounds, out Ground g, out int i, out int j)) return;
            float x = grounds.CentreX(i), z = grounds.CentreZ(j);
            view.Title(IconKind.Water, HarvestText.Ground(g.Kind), State(g));
            view.GoTo(new float3(x, MapSession.Current.HeightAt(new float2(x, z)), z));
            view.Lens(HarvestOverlay.Id);

            float share = HarvestLens.StockShare(g);
            int permille = (int)Math.Round(share * 1000f);
            // TRANSLATORS: A text in the fish ground inspector, beside the water icon. Short text: keep the translation short too
            view.Section(IconKind.Water, Translations.T("Stock"));
            // TRANSLATORS: A row in a panel in the fish ground inspector, beside the water icon. {0} is a mass; {1} is a mass
            view.Row(IconKind.Water, Translations.T("{0} of {1}", DisplayUnits.Mass(g.StockTonnes, "#,0"), DisplayUnits.Mass(g.CapacityTonnes, "#,0")),
                Translations.T("Fish in this water now, and the most it holds. Stock grows back each week while it is not fished too hard."),
                g.Reserve || share >= HarvestLens.HealthyShare ? FactTone.Good : share >= HarvestLens.CollapsingShare ? FactTone.Warning : FactTone.Bad);
            // TRANSLATORS: A text in the fish ground inspector. {0} is a percentage
            view.Add(HarvestCards.Bar(permille, Translations.T("Stock against what the water holds: {0}", DisplayUnits.Permille(permille))));
            // TRANSLATORS: A row in a panel in the fish ground inspector, beside the ruler icon. {0} is a length
            view.Row(IconKind.Ruler, Translations.T("{0} deep", DisplayUnits.Length(g.DepthMetres)), Translations.T("The mean depth of the water in this cell."));

            if (g.Reserve) view.Note(Translations.T("A marine reserve: nobody fishes here, so the stock can recover and spread."));
            else if (share < FishingGrounds.ClosedShare) view.Note(Translations.T("Too little is left: the fleets leave this ground alone until it recovers."));

            Fleets(x, z, g.Reserve, view);
        }

        static string State(in Ground g)
        {
            switch (HarvestLens.ClassOf(g))
            {
                // TRANSLATORS: A text in the fish ground inspector. Short text: keep the translation short too
                case HarvestLens.FishClass.Reserve: return Translations.T("Marine reserve");
                // TRANSLATORS: A text in the fish ground inspector. Short text: keep the translation short too
                case HarvestLens.FishClass.Healthy: return Translations.T("Healthy stock");
                // TRANSLATORS: A text in the fish ground inspector. Short text: keep the translation short too
                case HarvestLens.FishClass.FishedHard: return Translations.T("Fished hard");
                // TRANSLATORS: A text in the fish ground inspector. Short text: keep the translation short too
                default: return Translations.T("Collapsing");
            }
        }

        /// <summary>The fleets (firms that fish) a day's steaming from the ground.</summary>
        static void Fleets(float x, float z, bool reserve, InspectView view)
        {
            EconomyWorld world = EconomySession.Current;
            if (world == null || reserve) return;
            view.Section(IconKind.Shop, Translations.T("Fleets that fish it"));
            int count = 0;
            foreach (Firm firm in world.ActiveFirms)
            {
                if (firm.Industry == null || firm.Industry.Resource != FishingGrounds.Resource) continue;
                if (!HarvestLens.FleetReaches(firm.Position.X, firm.Position.Z, x, z)) continue;
                count++;
                // TRANSLATORS: A row in a panel in the fish ground inspector, beside the shop icon. {0} is the count
                if (count <= 4) view.Row(IconKind.Shop, Translations.T(firm.Industry.Name), Translations.N(firm.Workers, "{0} worker", "{0} workers"));
            }

            if (count == 0) view.Note(Translations.T("No fleet reaches it: a fishing firm must land its catch within a day's sailing."));
            // TRANSLATORS: A text in the fish ground inspector. {0} is the count
            else if (count > 4) view.Note(Translations.N(count - 4, "and {0} more fleet", "and {0} more fleets"));
        }
    }
}
