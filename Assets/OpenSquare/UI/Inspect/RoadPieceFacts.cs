using System.Collections.Generic;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Setup;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Terrain.Layers;
using OpenSquare.Core.Traffic;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Roads;
using OpenSquare.Simulation.Traffic;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// What the road and junction cards both say (#411): the district a piece is in, the
    /// incidents near it, the wear on a road's surface, and the transit lines that use it.
    /// </summary>
    static class RoadPieceFacts
    {
        /// <summary>Metres from a road's centre line, or a junction's centre, an incident still counts for it.</summary>
        internal const float RoadAccidentRadius = 12f, JunctionAccidentRadius = 25f;

        /// <summary>The district at a point, as a row; nothing outside districts.</summary>
        internal static void District(InspectView view, float3 at)
        {
            TerrainMap map = MapSession.HasMap ? MapSession.Current : null;
            string name = map?.Districts.Find(DistrictLayer.At(map, at.xz))?.Name;
            if (string.IsNullOrEmpty(name)) return;
            VisualElement row = view.Row(IconKind.District, name, Translations.T("The district it is in"));
            // A player's text, shown as typed.
            foreach (Label label in row.Query<Label>().ToList()) label.enableRichText = false;
        }

        /// <summary>The incidents remembered within <paramref name="radius"/> of any of <paramref name="points"/>, as a row; nothing when none.</summary>
        internal static void Accidents(EntityManager em, InspectView view, IReadOnlyList<(float x, float z)> points, float radius)
        {
            TrafficSim sim = TrafficSystem.Of(em.World);
            if (sim == null) return;
            AccidentsNear near = AccidentsNear.Of(sim.Incidents.History.Records, points, radius);
            if (near.Count == 0) return;
            // TRANSLATORS: A text in the road piece facts. {0} is the crashes; {1} is the with injuries; {2} is the fatal
            string tip = near.Fatal > 0 ? Translations.T("{0} crashes, {1} with people hurt, {2} deadly", near.Crashes, near.WithInjuries, near.Fatal)
                // TRANSLATORS: A text in the road piece facts. {0} is the crashes; {1} is the with injuries
                : near.WithInjuries > 0 ? Translations.T("{0} crashes, {1} with people hurt", near.Crashes, near.WithInjuries)
                // TRANSLATORS: A text in the road piece facts. {0} is the crashes
                : Translations.T("{0} crashes; the rest, vehicles stalled in floods", near.Crashes);
            // TRANSLATORS: A row in a panel in the road piece facts, beside the warning icon. {0} is the count
            view.Row(IconKind.Warning, Translations.T("{0} incidents here lately", near.Count), tip,
                AccidentHistory.LevelOf(near.Count) == AccidentSpotLevel.Blackspot || near.Fatal > 0 ? FactTone.Bad
                : AccidentHistory.LevelOf(near.Count) == AccidentSpotLevel.Repeated ? FactTone.Warning : FactTone.Normal);
        }

        /// <summary>A road's surface: its condition, and the repair under way or due.</summary>
        internal static void Wear(InspectView view, Entity segment)
        {
            RoadWearCell cell = RoadWearSession.CellOf(segment);
            float condition = RoadWear.Condition(cell);
            // TRANSLATORS: A text in the road piece facts. {0} is a number
            string value = Translations.T("Surface {0} % sound", DisplayUnits.Number(math.round(condition * 100f), "0"));
            if (cell.Repairing)
            {
                view.Row(IconKind.Construction, value, Translations.T("Being resurfaced: its lanes close while the works last."), FactTone.Warning);
                return;
            }

            int loss = RoadWearSession.SpeedLossPermilleOf(segment);
            // TRANSLATORS: A text in the road piece facts. {0} is a number
            string tip = loss > 0 ? Translations.T("Worn: traffic goes {0} % slower on it", DisplayUnits.Number(loss / 10.0, "0")) : null;
            if (RoadWear.NeedsRepair(cell)) tip = (tip != null ? tip + "\n" : string.Empty) + Translations.T("Due for resurfacing by the roads department.");
            view.Row(IconKind.Road, value, tip, RoadWear.NeedsRepair(cell) ? FactTone.Bad : loss > 0 ? FactTone.Warning : FactTone.Normal);
        }

        /// <summary>
        /// The transit lines whose vehicles take any of <paramref name="traversables"/> (a road's
        /// lanes, a junction's turns), as their badges; nothing when none.
        /// </summary>
        internal static void Lines(EntityManager em, InspectView view, ICollection<int> traversables)
        {
            BusService service = TransportSystem.Of(em.World)?.Buses;
            if (service == null || traversables.Count == 0) return;
            List<int> numbers = service.LinesThrough(traversables);
            if (numbers.Count == 0) return;
            var byNumber = new Dictionary<int, (Entity e, BusLine line)>();
            foreach ((Entity e, BusLine line) in TransportEditor.Lines(em)) byNumber[line.Number] = (e, line);

            view.Section(IconKind.BusLine, Translations.T("Lines using it"));
            var badges = Ui.Box("os-row", "os-inspect-row");
            badges.style.flexWrap = Wrap.Wrap;
            foreach (int number in numbers)
            {
                if (!byNumber.TryGetValue(number, out (Entity e, BusLine line) found)) continue;
                string name = TransitLineNames.Get(em, found.e);
                (float r, float g, float b) = LineColours.Rgb(found.line.ColourRgb);
                Label chip = Ui.Raw(LineLabels.Of(number.ToString(Translations.Culture), name), "os-line-badge");
                chip.enableRichText = false; // a player's text, shown as typed
                chip.style.backgroundColor = UiColours.FromFloats(r, g, b);
                chip.style.color = UiColours.OnGround(LineColours.Dark(found.line.ColourRgb));
                // TRANSLATORS: A tooltip in the road piece facts. {0} is the to string
                chip.tooltip = string.IsNullOrEmpty(name) ? Translations.T("Line {0}", number.ToString(Translations.Culture)) : name;
                badges.Add(chip);
            }

            if (badges.childCount > 0) view.Add(badges);
        }

        /// <summary>The lanes of the running traffic that belong to a road segment.</summary>
        internal static HashSet<int> LanesOf(EntityManager em, Entity segment)
        {
            var lanes = new HashSet<int>();
            TrafficSystem traffic = em.World?.GetExistingSystemManaged<TrafficSystem>();
            if (traffic?.Sim == null || !traffic.FollowsRoads) return lanes;
            int count = traffic.Sim.Network.Lanes.Count;
            for (int lane = 0; lane < count; lane++)
            {
                if (traffic.SegmentOfLane(lane) == segment) lanes.Add(lane);
            }

            return lanes;
        }

        /// <summary>Points every few metres along a road, for what happened on it.</summary>
        internal static List<(float x, float z)> Along(in RoadSegment data)
        {
            int steps = math.clamp((int)math.ceil(data.Length / 10f), 1, 64);
            var points = new List<(float x, float z)>(steps + 1);
            for (int i = 0; i <= steps; i++)
            {
                float3 p = data.Curve.Position(i / (float)steps);
                points.Add((p.x, p.z));
            }

            return points;
        }
    }
}
