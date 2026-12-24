using System.Collections.Generic;
using OpenSquare.Core;
using OpenSquare.Core.Air;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// The card of a seaplane base (issue #1437), opened by a click on it or by its chip in the
    /// lines panel: its water now (waves and current, #1439), its waterlane and berths, its air
    /// traffic control and the airport it feeds (#1438), its lines, and what the checks find.
    /// <see cref="InspectTarget.Id"/> is the base's number.
    /// </summary>
    public sealed class SeaplaneBaseInspector : IInspector
    {
        public static readonly SeaplaneBaseInspector Instance = new SeaplaneBaseInspector();

        /// <summary>Seconds the checks and the water stand before they are worked out again.</summary>
        const float KeepSeconds = 3f;

        int m_For;
        uint m_Revision;
        float m_At = float.NegativeInfinity;
        List<AirportFinding> m_Found = new List<AirportFinding>();
        SeaplaneSea m_Sea;
        SeaplaneShut m_Shut;
        AtcStatus m_Control;
        bool m_Open;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>Opens the card on a base.</summary>
        public static void Open(int number)
        {
            InspectPanel panel = Object.FindAnyObjectByType<InspectPanel>();
            if (panel != null) panel.Show(Instance, new InspectTarget(Entity.Null, number));
        }

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            SeaplaneSystem system = SeaplaneSystem.Of(em.World);
            if (system == null || system.Book.Count == 0 || !MapSession.HasMap || float.IsInfinity(groundDistance) || groundDistance <= 0f) return false;
            Vector3 hit = ray.GetPoint(groundDistance);
            float along = groundDistance;
            // On the water's surface, not the bed under it.
            float surface = MapSession.Current.WaterSurfaceAt(new float2(hit.x, hit.z));
            if (!float.IsNaN(surface) && ray.direction.y < -1e-3f)
            {
                along = math.min(along, math.max(0.1f, (surface - ray.origin.y) / ray.direction.y));
                hit = ray.GetPoint(along);
            }

            if (!SeaplaneParts.PartAt(system.Book, hit.x, hit.z, 0f, out SeaplaneBase b, out _)) return false;
            target = new InspectTarget(Entity.Null, b.Id);
            // The water itself: a boat or a craft on it wins.
            distance = along + 0.5f;
            return true;
        }

        public bool Exists(EntityManager em, in InspectTarget target) => SeaplaneSystem.Of(em.World)?.Book.Find((int)target.Id) != null;

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            SeaplaneSystem system = SeaplaneSystem.Of(em.World);
            SeaplaneBase b = system?.Book.Find((int)target.Id);
            if (b == null) return;
            if (m_Control == null || m_For != b.Id || m_Revision != system.Book.Revision || Time.unscaledTime - m_At > KeepSeconds)
            {
                m_For = b.Id;
                m_Revision = system.Book.Revision;
                m_At = Time.unscaledTime;
                m_Found = SeaplaneSystem.Findings(em, b);
                m_Shut = SeaplaneSystem.WaterNow(em, b, out m_Sea, out m_Control, out m_Open);
            }

            // TRANSLATORS: The line under a seaplane base's name in its card. Short text: keep the translation short too
            view.Title(IconKind.Water, PathToolsHud.SeaBaseName(b), Translations.T("Seaplane base"));
            (float x, float z) = b.Middle;
            view.GoTo(new float3(x, MapSession.GroundHeight(x, z), z));

            // TRANSLATORS: In a seaplane base's card: it has no finished waterlane with a berth or ramp for its seaplane. Short text: keep the translation short too
            string why = m_Open ? SeaplaneWater.Describe(m_Shut) : Translations.Mark("Not open");
            // TRANSLATORS: In a seaplane base's card: its water and weather let seaplanes fly now. Short text: keep the translation short too
            view.Row(why == null ? IconKind.Check : IconKind.Warning, why == null ? Translations.T("Open now") : Translations.T(why),
                // TRANSLATORS: Mouse-over in a seaplane base's card, over "Open now" or what stops the flights.
                Translations.T("Whether the water and the weather let seaplanes land here now."), why == null ? FactTone.Good : FactTone.Warning);
            // TRANSLATORS: In a seaplane base's card. {0} is the height of the waves; {1} is the speed of the current
            view.Row(IconKind.Wind, Translations.T("Waves {0}, current {1}", DisplayUnits.Height(m_Sea.WaveM), DisplayUnits.Speed(m_Sea.CurrentKt * 1.852)),
                // TRANSLATORS: Mouse-over in a seaplane base's card, over its waves and current.
                Translations.T("The wind over open water raises the waves; the tide and the rivers drive the current."));
            // TRANSLATORS: In a seaplane base's card. {0} is the waterlane's length; {1} is how many berths
            view.Row(IconKind.Ruler, Translations.T("Waterlane {0}, {1} berths", DisplayUnits.Length(b.LongestLaneM), b.Berths));
            view.Row(IconKind.Eye, ControlName(m_Control.Tier),
                // TRANSLATORS: Mouse-over in a seaplane base's card, over its air traffic control. {0} is a number
                m_Control.TierCap > 0 ? Translations.T("Air traffic control: up to {0} take-offs and landings an hour.", m_Control.TierCap) : null);
            // TRANSLATORS: In a seaplane base's card: its waterlanes are lit. Short text: keep the translation short too
            if (b.NightOps) view.Row(IconKind.Moon, Translations.T("Flights by night"));
            if (SeaplaneSystem.AirportOf(em.World, b) is Airport airport)
            {
                // TRANSLATORS: In a seaplane base's card: the airport whose passengers change planes there. {0} is the airport's number
                view.Row(IconKind.Departures, Translations.T("Part of airport {0}", airport.Number),
                    // TRANSLATORS: Mouse-over in a seaplane base's card, over the airport it lies in.
                    Translations.T("Passengers change here between the airport's flights and the seaplanes."));
            }

            // TRANSLATORS: A heading in a seaplane base's card: the lines that fly from it. Short text: keep the translation short too
            view.Section(IconKind.Departures, Translations.T("Lines"));
            int lines = 0;
            foreach (SeaplaneLine l in system.Lines.Lines)
            {
                if (l.FromBase != b.Id && l.ToBase != b.Id) continue;
                lines++;
                SeaplaneBase other = system.Book.Find(l.FromBase == b.Id ? l.ToBase : l.FromBase);
                HeliShuttleDay day = l.Stats.LastDay;
                // TRANSLATORS: A line in a seaplane base's card. {0} is the line's number; {1} is the name of the base at its other end
                view.Row(IconKind.Departures, Translations.T("{0}: to {1}", l.Number, other != null ? PathToolsHud.SeaBaseName(other) : string.Empty),
                    // TRANSLATORS: Mouse-over of a seaplane line in a base's card. {0} is a number of flights; {1} is a number of passengers
                    Translations.T("Last day: {0} flights, {1} passengers.", day.Departures, DisplayUnits.Count(day.Passengers)), l.Flying ? FactTone.Normal : FactTone.Warning);
            }

            // TRANSLATORS: In a seaplane base's card, in place of its lines.
            if (lines == 0) view.Note(Translations.T("No line flies from here yet."));
            if (m_Found.Count == 0) return;
            // TRANSLATORS: A heading in a seaplane base's card: what its checks found. Short text: keep the translation short too
            view.Section(IconKind.Info, Translations.T("Checks"));
            foreach (AirportFinding f in m_Found)
            {
                view.Row(f.Level == FindingLevel.Refuse ? IconKind.Critical : IconKind.Notable, Translations.T(f.Message, f.Args), null, f.Level == FindingLevel.Refuse ? FactTone.Bad : FactTone.Warning);
            }
        }

        static string ControlName(AtcTier t) => t switch
        {
            // TRANSLATORS: A seaplane base's air traffic control: only a windsock, nobody in charge. Short text: keep the translation short too
            AtcTier.Windsock => Translations.T("Windsock only"),
            // TRANSLATORS: A seaplane base's air traffic control: a flight information office. Short text: keep the translation short too
            AtcTier.Afis => Translations.T("AFIS"),
            // TRANSLATORS: A seaplane base's air traffic control. Short text: keep the translation short too
            _ => Translations.T("Control tower"),
        };
    }
}
