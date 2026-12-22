using OpenSquare.Core.Farming;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Saving;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Sky;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Zoning;
using OpenSquare.Simulation.Zoning;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// A field's selected card (issue #681): with the Food and timber map mode
    /// on its fields view and nothing in hand, a click on a field shows its
    /// crop and stage, the last harvest against what is expected, its water,
    /// the crop's health, and a link to the farm. Read only.
    /// <see cref="InspectTarget.Id"/> is the field's id.
    /// </summary>
    public sealed class FieldInspector : IInspector
    {
        public static readonly FieldInspector Instance = new FieldInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            if (!MapSession.HasMap || float.IsInfinity(groundDistance) || groundDistance <= 0f) return false;
            if (!HarvestOverlay.IsUp || HarvestOverlay.View != HarvestView.Fields) return false;
            Vector3 hit = ray.GetPoint(groundDistance);
            if (!FarmingSession.Current.TryGetAt(hit.x, hit.z, out FarmField field)) return false;
            target = new InspectTarget(Entity.Null, (long)field.Id);
            // The ground itself: a farmhouse or a tree standing on the field wins.
            distance = groundDistance + 0.5f;
            return true;
        }

        public bool Exists(EntityManager em, in InspectTarget target) => MapSession.HasMap && TryFind(target.Id, out _);

        static bool TryFind(long id, out FarmField field)
        {
            foreach (FarmField f in FarmingSession.Current.FieldsOf((ulong)id / 4UL))
            {
                if (f.Id != (ulong)id) continue;
                field = f;
                return true;
            }

            field = default;
            return false;
        }

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            if (!TryFind(target.Id, out FarmField f)) return;
            view.Title(IconKind.Farm, HarvestText.Crop(f), HarvestText.Stage(f.Stage));
            view.GoTo(new Unity.Mathematics.float3(f.X, MapSession.Current.HeightAt(new Unity.Mathematics.float2(f.X, f.Z)), f.Z));
            view.Lens(HarvestOverlay.Id);

            // The last harvest against what this soil and climate give in an ordinary year.
            NumberLayer soil = SoilFertilitySession.Layer();
            int expected = FarmingSession.Current.Expected(f, SkySession.Climate, soil?.Mean(f.Bounds) ?? SoilFertility.Prime);
            // TRANSLATORS: A text in the field inspector, beside the farm icon. Short text: keep the translation short too
            view.Section(IconKind.Farm, Translations.T("Harvest"));
            if (f.Harvests > 0)
            {
                bool poor = HarvestLens.IsPoor(f);
                // TRANSLATORS: A row in a panel in the field inspector, beside the warning icon. {0} is a percentage
                view.Row(poor ? IconKind.Warning : IconKind.Check, Translations.T("Last harvest: {0} of the best farmland's", DisplayUnits.Permille(f.LastYieldPermille)),
                    Translations.T("Against the best farmland in a good year. A poor harvest comes from drought, frost, a wet year or worn soil."),
                    poor ? FactTone.Bad : FactTone.Normal);
            }
            else
            {
                view.Row(IconKind.Clock, Translations.T("Not harvested yet"), Translations.T("The first harvest sets the farm's output."));
            }

            // TRANSLATORS: A row in a panel in the field inspector, beside the statistics icon. {0} is a percentage
            view.Row(IconKind.Statistics, Translations.T("Expected in an ordinary year: {0}", DisplayUnits.Permille(expected)),
                Translations.T("What this soil and climate give this crop, against the best farmland in a good year."));
            // TRANSLATORS: A text in the field inspector. {0} is a percentage
            if (f.Stage != FieldStage.Bare) view.Add(HarvestCards.Bar(f.ConditionPermille, Translations.T("The crop's health: {0}. Frost, drought and downpours take from it.", DisplayUnits.Permille(f.ConditionPermille))));

            // TRANSLATORS: A text in the field inspector, beside the water icon. Short text: keep the translation short too
            view.Section(IconKind.Water, Translations.T("Water"));
            if (f.Irrigated)
            {
                // TRANSLATORS: A row in a panel in the field inspector, beside the water icon. {0} is a percentage
                view.Row(IconKind.Water, Translations.T("Irrigated: {0} of its need watered", DisplayUnits.Permille(f.WaterPermille)),
                    Translations.T("Yesterday's share of what the crop needed, from its irrigation scheme."), f.WaterPermille < FarmFields.WateredPermille ? FactTone.Warning : FactTone.Good);
            }
            else
            {
                // TRANSLATORS: "Rain-fed: {0} warm dry day in ": A row in a panel in the field inspector, beside the rain icon. {0} is the count | "Rain-fed": A row in a panel in the field inspector, beside the rain icon. Short text: keep the translation short too
                view.Row(IconKind.Rain, f.DryDays > 0 ? Translations.N(f.DryDays, "Rain-fed: {0} warm dry day in a row", "Rain-fed: {0} warm dry days in a row") : Translations.T("Rain-fed"),
                    Translations.T("Only the rain waters it."));
            }

            if (HarvestCards.TryFindBuilding(em, f.FarmId, out Entity farm))
            {
                // TRANSLATORS: A row in a panel in the field inspector, beside the building icon. Short text: keep the translation short too
                VisualElement row = view.Row(IconKind.Building, Translations.T("The farm"), Translations.T("Open the farm's card"));
                HarvestCards.Link(row, () => HarvestCards.OpenBuilding(farm));
            }
        }
    }

    /// <summary>
    /// The pieces the field, stand and fishing ground cards share, and the fields' list on a farm building's card.
    /// </summary>
    public static class HarvestCards
    {
        /// <summary>A bar of <paramref name="permille"/> (0 to 1000): green from 700 up, amber from 400, else red.</summary>
        public static VisualElement Bar(int permille, string tooltip)
        {
            var track = Ui.Box("os-politics-bar");
            var fill = Ui.Box("os-politics-bar-fill", permille >= 700 ? "os-politics-good" : permille >= 400 ? "os-politics-mid" : "os-politics-bad");
            fill.style.width = Length.Percent(Mathf.Clamp(permille / 10f, 0f, 100f));
            track.Add(fill);
            track.tooltip = tooltip;
            return track;
        }

        /// <summary>The building with the persistent id <paramref name="id"/>; looked up on a click or a card refresh, not every frame.</summary>
        public static bool TryFindBuilding(EntityManager em, ulong id, out Entity building)
        {
            using EntityQuery query = em.CreateEntityQuery(ComponentType.ReadOnly<Building>(), ComponentType.ReadOnly<PersistentId>());
            using NativeArray<Entity> entities = query.ToEntityArray(Allocator.Temp);
            using NativeArray<PersistentId> ids = query.ToComponentDataArray<PersistentId>(Allocator.Temp);
            for (int i = 0; i < ids.Length; i++)
            {
                if (ids[i].Value != id) continue;
                building = entities[i];
                return true;
            }

            building = Entity.Null;
            return false;
        }

        public static void OpenBuilding(Entity building)
        {
            InspectPanel panel = Object.FindAnyObjectByType<InspectPanel>();
            if (panel != null) panel.Show(BuildingInspector.Instance, new InspectTarget(building));
        }

        public static void OpenField(ulong fieldId)
        {
            InspectPanel panel = Object.FindAnyObjectByType<InspectPanel>();
            if (panel != null) panel.Show(FieldInspector.Instance, new InspectTarget(Entity.Null, (long)fieldId));
        }

        /// <summary>Makes a row a link: an arrow, and a click that runs <paramref name="open"/>.</summary>
        public static void Link(VisualElement row, System.Action open)
        {
            row.Add(new Icon(IconKind.Next).Classes("os-lead-sm"));
            row.RegisterCallback<ClickEvent>(_ => open());
        }

        /// <summary>
        /// A farm building's fields, each a row with its crop and stage that opens the field's card (issue #681);
        /// nothing for a building with no fields. Called from <see cref="BuildingInspector"/>.
        /// </summary>
        public static void FieldsOfFarm(EntityManager em, Entity building, InspectView view)
        {
            if (!MapSession.HasMap || !em.HasComponent<PersistentId>(building)) return;
            ulong id = em.GetComponentData<PersistentId>(building).Value;
            FarmFields fields = FarmingSession.Current;
            if (!fields.HasFields(id)) return;
            // TRANSLATORS: A text in the harvest cards, beside the farm icon. Short text: keep the translation short too
            view.Section(IconKind.Farm, Translations.T("Fields"));
            foreach (FarmField f in fields.FieldsOf(id))
            {
                ulong fieldId = f.Id;
                // TRANSLATORS: A row in a panel in the harvest cards, beside the farm icon. {0} is the crop; {1} is the stage
                VisualElement row = view.Row(IconKind.Farm, Translations.T("{0}, {1}", HarvestText.Crop(f), HarvestText.Stage(f.Stage)),
                    Translations.T("Open the field's card"), HarvestLens.IsPoor(f) ? FactTone.Bad : FactTone.Normal);
                Link(row, () => OpenField(fieldId));
            }
        }
    }
}
