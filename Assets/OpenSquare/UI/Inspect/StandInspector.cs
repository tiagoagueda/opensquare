using System;
using OpenSquare.Core.Economy;
using OpenSquare.Core.Farming;
using OpenSquare.Core.Forestry;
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
    /// A stand of trees' selected card (issue #681): with the Food and timber
    /// map mode on its woods view and nothing in hand, a click on woods shows
    /// the kind of trees, their age against the age they are felled at, the
    /// timber standing and the yards that can fell it. Read only.
    /// <see cref="InspectTarget.Id"/> is the stand's cell (<see cref="IdOf"/>).
    /// </summary>
    public sealed class StandInspector : IInspector
    {
        public static readonly StandInspector Instance = new StandInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>The cell of the stand under a point, packed; -1 for none.</summary>
        static long IdOf(ForestStands stands, float x, float z)
        {
            if (stands == null || !stands.TryGetAt(x, z, out _)) return -1;
            int i = (int)Math.Floor((x - stands.OriginX) / ForestStands.CellMetres);
            int j = (int)Math.Floor((z - stands.OriginZ) / ForestStands.CellMetres);
            return ((long)i << 32) | (uint)j;
        }

        static bool TryGet(long id, out ForestStands stands, out Stand stand, out int i, out int j)
        {
            stands = ForestrySession.Current;
            i = (int)(id >> 32);
            j = (int)(id & 0xffffffffL);
            stand = default;
            return stands != null && stands.TryGet(i, j, out stand);
        }

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            if (!MapSession.HasMap || float.IsInfinity(groundDistance) || groundDistance <= 0f) return false;
            if (!HarvestOverlay.IsUp || HarvestOverlay.View != HarvestView.Woods) return false;
            Vector3 hit = ray.GetPoint(groundDistance);
            long id = IdOf(ForestrySession.Current, hit.x, hit.z);
            if (id < 0) return false;
            target = new InspectTarget(Entity.Null, id);
            // The ground itself: anything standing on it wins.
            distance = groundDistance + 0.5f;
            return true;
        }

        public bool Exists(EntityManager em, in InspectTarget target) => MapSession.HasMap && TryGet(target.Id, out _, out _, out _, out _);

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            if (!TryGet(target.Id, out ForestStands stands, out Stand s, out int i, out int j)) return;
            float x = stands.CentreX(i), z = stands.CentreZ(j);
            string use = s.Use == StandUse.Reserve ? Translations.T("A reserve: it is never felled")
                : s.Use == StandUse.Planned ? Translations.T("On land planned for something else: it stands until something is built there") : Translations.T("Managed: felled once it is old enough");
            view.Title(IconKind.Trees, HarvestText.Kind(s.Kind), use);
            view.GoTo(new float3(x, MapSession.Current.HeightAt(new float2(x, z)), z));
            view.Lens(HarvestOverlay.Id);

            int age = (int)Math.Round(s.AgeYears);
            // TRANSLATORS: A text in the stand inspector, beside the trees icon. Short text: keep the translation short too
            view.Section(IconKind.Trees, Translations.T("Growth"));
            // TRANSLATORS: A row in a panel in the stand inspector, beside the calendar icon. {0} is the count
            view.Row(IconKind.Calendar, Translations.N(age, "{0} year old", "{0} years old"), Translations.T("Years since it was planted, or began to grow back after a felling or a fire."));
            if (s.Use == StandUse.Managed)
            {
                float rotation = TreeKinds.RotationYears(s.Kind);
                bool ready = ForestStands.IsMature(s);
                view.Row(ready ? IconKind.Check : IconKind.Clock,
                    // TRANSLATORS: "Ready to fell, from {0} years": A row in a panel in the stand inspector, beside the check icon. {0} is a value | "Felled from {0} years": A row in a panel in the stand inspector, beside the check icon. {0} is a value
                    ready ? Translations.T("Ready to fell, from {0} years", (int)rotation) : Translations.T("Felled from {0} years", (int)rotation),
                    Translations.T("Yards fell a stand once it reaches the age where the wood grows most a year."), ready ? FactTone.Good : FactTone.Normal);
                view.Add(HarvestCards.Bar((int)Math.Round(Math.Min(1f, HarvestLens.RotationShare(s)) * 1000f),
                    // TRANSLATORS: A text in the stand inspector. {0} is a percentage
                    Translations.T("How near it is to the age it is felled at: {0}", DisplayUnits.Permille((int)Math.Round(Math.Min(1f, HarvestLens.RotationShare(s)) * 1000f)))));
            }

            // TRANSLATORS: A text in the stand inspector, beside the resources icon. Short text: keep the translation short too
            view.Section(IconKind.Resources, Translations.T("Timber"));
            // TRANSLATORS: A row in a panel in the stand inspector, beside the resources icon. {0} is a mass
            view.Row(IconKind.Resources, Translations.T("{0} standing here", DisplayUnits.Mass(HarvestLens.StandTonnes(s), "#,0")),
                // TRANSLATORS: A row in a panel in the stand inspector, beside the resources icon. {0} is a volume; {1} is an area
                Translations.T("{0} a hectare, on {1}", DisplayUnits.Volume(s.VolumePerHa), DisplayUnits.Area(s.Hectares * 10_000.0)));
            if (s.Standing < 0.995f)
            {
                // TRANSLATORS: A row in a panel in the stand inspector, beside the route icon. {0} is a percentage
                view.Row(IconKind.Road, Translations.T("{0} built over", DisplayUnits.Permille((int)Math.Round((1f - s.Standing) * 1000f))),
                    Translations.T("Roads, buildings and other works took this part of it. Trees grow back where they are removed from natural land."));
            }

            if (s.VolumePerHa <= 0f) view.Note(Translations.T("Nothing is standing: it was felled or burnt, and the trees are growing back."));

            Yards(x, z, view);
        }

        /// <summary>The yards (firms that work forest) whose reach covers the stand.</summary>
        static void Yards(float x, float z, InspectView view)
        {
            EconomyWorld world = EconomySession.Current;
            if (world == null) return;
            view.Section(IconKind.Factory, Translations.T("Yards that can fell it"));
            int count = 0;
            foreach (Firm firm in world.ActiveFirms)
            {
                if (firm.Industry == null || firm.Industry.Resource != ForestStands.Resource) continue;
                if (!HarvestLens.YardReaches(firm.Position.X, firm.Position.Z, firm.FloorAreaM2, x, z)) continue;
                count++;
                // TRANSLATORS: A row in a panel in the stand inspector, beside the factory icon. {0} is the count
                if (count <= 4) view.Row(IconKind.Factory, Translations.T(firm.Industry.Name), Translations.N(firm.Workers, "{0} worker", "{0} workers"));
            }

            if (count == 0) view.Note(Translations.T("No yard reaches it: a sawmill or a timber yard must stand within reach of the wood."));
            // TRANSLATORS: A text in the stand inspector. {0} is the count
            else if (count > 4) view.Note(Translations.N(count - 4, "and {0} more yard", "and {0} more yards"));
        }
    }
}
