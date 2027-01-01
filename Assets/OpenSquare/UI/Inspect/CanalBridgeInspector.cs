using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Underground;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Shipping;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The selected card of a canal bridge (#1765): its design, the boats it takes, its upkeep, its works or its damage, and
    /// the button that shuts its stop gates and drains it. Picked where a click's ray meets its trough.
    /// <see cref="InspectTarget.Id"/> is its number.
    /// </summary>
    public sealed class CanalBridgeInspector : IInspector
    {
        public static readonly CanalBridgeInspector Instance = new CanalBridgeInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>The number of the canal bridge nearest a place on the map, no more than <paramref name="within"/> metres from its line; 0 for none.</summary>
        internal static int At(EntityManager em, float2 p, float within)
        {
            int number = 0;
            foreach (CanalBridgeShape s in CanalBridgeLines.Shapes(em))
            {
                float d = FunicularLines.DistanceToSegment(p, s.Path.PositionAt(s.From).xz, s.Path.PositionAt(s.To).xz);
                if (d >= within) continue;
                within = d;
                number = s.Number;
            }

            return number;
        }

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            foreach (CanalBridgeShape s in CanalBridgeLines.Shapes(em))
            {
                // Where the ray meets the water's plane.
                float d = (s.Level - ray.origin.y) / ray.direction.y;
                if (d <= 0f || d >= distance) continue;
                Vector3 p = ray.GetPoint(d);
                if (FunicularLines.DistanceToSegment(new float2(p.x, p.z), s.Path.PositionAt(s.From).xz, s.Path.PositionAt(s.To).xz) > s.HalfWidth) continue;
                if (!float.IsInfinity(groundDistance) && groundDistance > 0f && d > groundDistance + 1f) continue;
                target = new InspectTarget(CanalBridgeLines.Find(em, s.Number), s.Number);
                distance = d;
            }

            return distance < float.MaxValue;
        }

        public bool Exists(EntityManager em, in InspectTarget target) => target.Entity != Entity.Null && em.Exists(target.Entity) && em.HasComponent<CanalBridge>(target.Entity);

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            if (!Exists(em, target)) return;
            Entity e = target.Entity;
            CanalBridge b = em.GetComponentData<CanalBridge>(e);
            if (CanalBridgeLines.Shape(em, e) is not CanalBridgeShape s) return;
            CanalBoatSize boat = TunnelLineProfiles.CanalBoats[b.Boat];
            // TRANSLATORS: The heading of the card of a bridge that carries a canal. {0} is its number
            view.Title(IconKind.Ferry, Translations.T("Canal bridge {0}", b.Number), BuildProblemText.BridgeFormName(BridgeType.Girder, b.Form));
            view.GoTo(s.Path.PositionAt((s.From + s.To) * 0.5f));
            float longest = 0f;
            foreach (BridgeSpan span in s.Spans) longest = math.max(longest, span.Length);
            // TRANSLATORS: A row in the card of a bridge that carries a canal. {0} is its length; {1} is its longest span
            view.Row(IconKind.Ruler, Translations.T("{0} long, longest span {1}", DisplayUnits.Length(s.To - s.From), DisplayUnits.Length(longest)));
            // TRANSLATORS: A row in the card of a bridge that carries a canal: the largest boats that fit. {0} is their width; {1} is how deep they lie in the water
            view.Row(IconKind.Ferry, Translations.T("Boats up to {0} wide, {1} deep", DisplayUnits.Height(boat.Beam), DisplayUnits.Height(boat.Draught)),
                b.TwoWay ? Translations.T("Boats pass each other on it.") : Translations.T("Boats take turns: there is room for one."));
            // TRANSLATORS: A row in the card of a bridge that carries a canal. {0} is a depth
            view.Row(IconKind.Water, Translations.T("Water {0} deep", DisplayUnits.Height(s.Section.Depth)));
            if (b.UnderConstruction)
            {
                long left = b.WorksStartMs / Core.Calendar.GameCalendar.MsPerDay + b.WorksDays - BridgeOperations.Today(em);
                // TRANSLATORS: A row in the card of a bridge that carries a canal. {0} is a number of days
                view.Row(IconKind.Construction, Translations.T("Being built: {0} days left", math.max(1L, left)));
                return;
            }

            if (b.ComingDown)
            {
                long left = b.WorksStartMs / Core.Calendar.GameCalendar.MsPerDay + b.WorksDays - BridgeOperations.Today(em);
                view.Row(IconKind.Construction, Translations.T("{0}: {1} days left", Translations.T(ProblemFacts.RoadWorks(RoadWorksKind.BridgeDemolition)), math.max(1L, left)), null, FactTone.Warning);
                return;
            }

            // TRANSLATORS: A row in the card of a bridge that carries a canal. {0} is an amount of money
            view.Row(IconKind.Money, Translations.T("Upkeep {0} a year", DisplayUnits.Money(CanalBridgeLines.YearCents(em, e, BridgeOperations.Today(em)) / 100.0)));
            if (CanalBridgeLines.Broken(em, e))
            {
                view.Row(IconKind.Critical, Translations.T("Broken: the trough ran dry"), Translations.T("The stop gates at its ends keep the water in the canal. Boats cross again when it is repaired."), FactTone.Bad);
                return;
            }

            if (DisasterDamage.RecordOf(em, e) != null) view.Row(IconKind.Warning, Translations.T("Damaged, being repaired"), null, FactTone.Warning);
            if (b.Shut) view.Row(IconKind.Ban, Translations.T("Drained: no boat crosses"), Translations.T("The stop gates at its ends keep the water in the canal."), FactTone.Warning);
            // TRANSLATORS: A row on a canal bridge's card, with the button that shuts or opens the gates at its ends that hold the canal's water back. Short text: keep the translation short too
            VisualElement row = view.Row(IconKind.Water, Translations.T("Stop gates"), Translations.T("Shut, they keep the canal's water in while the trough is empty."));
            row.Add(Ui.Box("os-grow"));
            bool shut = !b.Shut;
            int number = b.Number;
            // TRANSLATORS: "Drain": a button on the card of a bridge that carries a canal: shuts its gates and lets its water out | "Fill": a button on the same card: opens the gates again. Short texts: keep the translations short too
            row.Add(Ui.Plain(new Button(() => SentCommands.Send(new SetCanalBridgeGatesCommand(number, shut))) { text = shut ? Translations.T("Drain") : Translations.T("Fill") }));
        }
    }
}
