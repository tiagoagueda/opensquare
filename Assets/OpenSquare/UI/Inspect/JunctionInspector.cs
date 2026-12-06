using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Core.Setup;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a junction or a road's end (issue #411): who goes first there
    /// and whether the player or the game chose it, the signal timing or the
    /// toll, who owns it, and the roads that meet, each a link to its own
    /// card. Edit takes the junction tool with this junction picked (#412).
    /// A click within a junction's own area picks it rather than one of its
    /// roads; a bend between two roads is left to the road.
    /// </summary>
    public sealed class JunctionInspector : IInspector
    {
        public static readonly JunctionInspector Instance = new JunctionInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            if (float.IsInfinity(groundDistance) || groundDistance <= 0f) return false;
            Vector3 p = ray.GetPoint(groundDistance);
            Entity node = RoadTool.NodeAt(em, new float3(p.x, p.y, p.z), ends: true);
            if (node == Entity.Null) return false;
            target = new InspectTarget(node);
            // Behind what stands on it, but in front of the road under it (RoadInspector's 0.5).
            distance = groundDistance + 0.25f;
            return true;
        }

        public bool Exists(EntityManager em, in InspectTarget target) =>
            target.Entity != Entity.Null && em.Exists(target.Entity) && em.HasComponent<RoadNode>(target.Entity) && em.HasBuffer<NodeSegment>(target.Entity);

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            Entity node = target.Entity;
            float3 at = em.GetComponentData<RoadNode>(node).Position;
            var arms = new List<Entity>();
            foreach (NodeSegment s in em.GetBuffer<NodeSegment>(node, isReadOnly: true)) arms.Add(s.Segment);

            var names = new List<string>();
            bool rail = false, road = false;
            foreach (Entity arm in arms)
            {
                CrossSection section = SegmentCrossSection.Read(em, arm);
                if (section.Network == TrackNetwork.Rail) rail = true;
                else road = true;
                string name = StreetNameEditor.Get(em, arm);
                if (name.Length > 0 && !names.Contains(name)) names.Add(name);
            }

            JunctionSettings settings = JunctionEditor.Get(em, node);
            IntersectionControl control = ControlInForce(em, node, settings);
            if (arms.Count == 1)
            {
                view.Title(IconKind.Road, names.Count > 0 ? Translations.T("End of {0}", names[0]) : Translations.T("A road's end"));
            }
            else
            {
                view.Title(control == IntersectionControl.Roundabout ? IconKind.Roundabout : IconKind.Junction,
                    names.Count > 0 ? string.Join(" / ", names) : Translations.T("Junction"),
                    ControlName(control));
            }

            view.GoTo(at);
            view.Lens("traffic");
            view.Edit("road.junction", () => RoadTool.EditJunction(at, node));   // its edit window (#412)
            view.Role("road.junction");

            if (arms.Count > 1)
            {
                view.Row(IconKind.Junction, Translations.T("{0} roads meet here", arms.Count));
                view.Row(IconKind.Traffic, ControlName(control),
                    settings.Override ? Translations.T("Set by you, with the junction tool.") : Translations.T("The game chose it from the roads that meet."));
            }

            if (control == IntersectionControl.Signal)
            {
                view.Row(IconKind.Clock, settings.GreenMs > 0
                    ? Translations.T("Green for {0} s at each stage", DisplayUnits.Number(settings.GreenMs / 1000.0, "0"))
                    : Translations.T("Green as long as the game times it"));
            }

            if (settings.IsToll)
            {
                view.Row(IconKind.Money, Translations.T("Toll: {0} a vehicle", DisplayUnits.Money(settings.TollCents / 100.0, "#,0.00")));
            }

            if (rail && road) view.Row(IconKind.Train, Translations.T("A level crossing: road and railway cross here."));

            // How long it holds the traffic up (#411): the mean wait since the roads last changed.
            if (arms.Count > 1 && MeanWait(em, node, out float wait, out int vehicles) && vehicles > 0)
            {
                view.Row(IconKind.Clock, Translations.T("Vehicles wait {0} s here on average", DisplayUnits.Number(wait, "0")),
                    Translations.T("Over the {0} vehicles through since the roads last changed", vehicles),
                    wait >= 60f ? FactTone.Bad : wait >= 30f ? FactTone.Warning : FactTone.Normal);
            }

            string needs = JunctionArms.NodePermission(em, node);
            NetworkPieceCard.OwnerRow(view, needs != Core.Politics.Permissions.RoadsTraffic,
                Translations.T("A state road or railway meets here: the state decides how it is run."));

            view.Section(IconKind.Road, Translations.T("Roads"));
            var links = Ui.Box("os-row", "os-inspect-row");
            links.style.flexWrap = UnityEngine.UIElements.Wrap.Wrap;
            foreach (Entity arm in arms)
            {
                string name = StreetNameEditor.Get(em, arm);
                CrossSection section = SegmentCrossSection.Read(em, arm);
                string shown = name.Length > 0 ? name : Translations.T(section.Name ?? "Road");
                links.Add(NetworkPieceCard.Link(shown, Translations.T("Open this road's card"), RoadInspector.Instance, new InspectTarget(arm)));
            }

            view.Add(links);
            NetworkPieceCard.FillPages(NetworkPiece.Junction, em, target, view);
        }

        /// <summary>The control in force: the one the lane network was built with, or what the player set.</summary>
        internal static IntersectionControl ControlInForce(EntityManager em, Entity node, JunctionSettings settings)
        {
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            if (lanes?.Nodes != null && lanes.Network != null)
            {
                int j = System.Array.IndexOf(lanes.Nodes, node);
                if (j >= 0 && j < lanes.Network.Junctions.Length) return lanes.Network.Junctions[j].Control;
            }

            return settings.Override ? settings.Control : IntersectionControl.None;
        }

        /// <summary>
        /// The mean wait of every road user let through at the node (trams,
        /// buses and the rest together) since the traffic was last rebuilt,
        /// seconds, and how many; false when the traffic does not follow the
        /// roads or the node is not a junction of the lane network.
        /// </summary>
        internal static bool MeanWait(EntityManager em, Entity node, out float seconds, out int vehicles)
        {
            seconds = 0f;
            vehicles = 0;
            Simulation.Traffic.TrafficSystem traffic = em.World?.GetExistingSystemManaged<Simulation.Traffic.TrafficSystem>();
            LaneNetworkSingleton lanes = LaneNetworkSystem.Get(em);
            int j = lanes?.Nodes == null ? -1 : System.Array.IndexOf(lanes.Nodes, node);
            if (traffic == null || !traffic.FollowsRoads || j < 0 || j >= traffic.Sim.Network.Intersections.Count) return false;
            double total = 0;
            foreach (Core.Traffic.DelayGroup group in new[] { Core.Traffic.DelayGroup.Tram, Core.Traffic.DelayGroup.Bus, Core.Traffic.DelayGroup.General })
            {
                (int count, float mean) = traffic.Sim.Delays.At(j, group);
                vehicles += count;
                total += (double)count * mean;
            }

            seconds = vehicles > 0 ? (float)(total / vehicles) : 0f;
            return true;
        }

        /// <summary>The name of a control, translated.</summary>
        internal static string ControlName(IntersectionControl control) => control switch
        {
            IntersectionControl.Uncontrolled => Translations.T("No signs"),
            IntersectionControl.Priority => Translations.T("Priority road"),
            IntersectionControl.AllWayStop => Translations.T("Stop on every road"),
            IntersectionControl.Signal => Translations.T("Traffic lights"),
            IntersectionControl.Roundabout => Translations.T("Roundabout"),
            IntersectionControl.TollBarrier => Translations.T("Toll barrier"),
            IntersectionControl.TollGantry => Translations.T("Electronic toll"),
            _ => Translations.T("No crossing traffic"),
        };
    }
}
