using OpenSquare.Core.Localization;
using OpenSquare.Core.Zoning;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The building whose card is open (<see cref="InspectPanel"/>), for the managers that act on one building
    /// (issues #488, #490): listing it as heritage, expropriating it, taking it into social housing. The managers
    /// send the console's commands at the building's middle, as the console sends them where the camera looks.
    /// </summary>
    public static class SelectedBuilding
    {
        /// <summary>The selected building, or <see cref="Entity.Null"/> when no building's card is open.</summary>
        public static Entity Get(out EntityManager em)
        {
            em = default;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return Entity.Null;
            InspectPanel panel = Object.FindAnyObjectByType<InspectPanel>();
            if (panel == null || !panel.IsOpen) return Entity.Null;
            Entity e = panel.Target.Entity;
            em = world.EntityManager;
            return e != Entity.Null && em.Exists(e) && em.HasComponent<Building>(e) ? e : Entity.Null;
        }

        /// <summary>The middle of the building's footprint, where the commands are sent.</summary>
        public static float2 Point(EntityManager em, Entity building) => em.GetComponentData<Building>(building).Footprint.Centre;

        /// <summary>The building's address, or a plain name when no named street is near.</summary>
        public static string Name(EntityManager em, Entity building)
        {
            Building b = em.GetComponentData<Building>(building);
            float2 front = b.Footprint.Point(new float2(0f, b.Footprint.HalfSize.y));
            float2 centre = b.Footprint.Centre;
            return Addresses.Of(em, new float3(front.x, b.GroundLevel, front.y), new float3(centre.x, b.GroundLevel, centre.y))
                   ?? Translations.T("The selected building");
        }

        /// <summary>The line that says to pick a building first, with the building's picture glyph.</summary>
        public static VisualElement Hint([Localised] string english)
        {
            var row = Ui.Box("os-row");
            row.Add(new Icon(IconKind.Building).Classes("os-lead-sm"));
            Label text = Ui.Text(english, "os-small", "os-dim", "os-wrap");
            text.AddToClassList("os-grow");
            text.AddToClassList("os-shrink"); // wraps rather than running past the panel (#1993)
            row.Add(text);
            return row;
        }
    }
}
