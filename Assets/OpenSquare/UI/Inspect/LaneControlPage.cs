using System.Collections.Generic;
using System.Text;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads;
using OpenSquare.Core.Roads.Lanes;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The Lane directions page of a road's card (issue #926): a button making the road one lane
    /// taken in turns, a clock button for each lane for general traffic making it reversible, a
    /// button choosing a moveable barrier or lane signals, and one taking them all off. Under them,
    /// the player's hours of each reversible lane (<see cref="LaneHoursControl.Hours"/>: a bar of the
    /// day and each way's start and end) or the road's green each way
    /// (<see cref="LaneHoursControl.Greens"/>). A change sends <see cref="SetLaneControlCommand"/> for
    /// the stretches the scope row takes (<see cref="NetworkEditScope"/>). The same controls are in
    /// the lane editor for a road about to be built (<see cref="LaneEditorLaneControls"/>). The page is
    /// kept across refreshes (<see cref="KeptPage"/>) and built again when the controls change.
    /// </summary>
    static class LaneControlPage
    {
        /// <summary>The page's name on the card (English, translated when shown).</summary>
        internal const string Page = "Lane directions";

        static SetLaneControlCommand s_Sent;
        static Entity s_SentFor;

        static KeptPage s_Page;
        static Entity s_Segment;
        static float3[] s_Middles = System.Array.Empty<float3>();
        static List<LaneControlEntry> s_Now = new List<LaneControlEntry>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => NetworkPieceCard.AddPage(NetworkPiece.Segment, Page, Fill, Shows);

        static bool Shows(EntityManager em, InspectTarget target)
        {
            if (!em.HasComponent<RoadSegment>(target.Entity)) return false;
            var strips = LaneControlEditor.Strips(SegmentCrossSection.Read(em, target.Entity));
            if (LaneControlRules.CanAlternate(strips)) return true;
            foreach ((LaneType type, LaneDirection direction) in strips)
            {
                if (LaneControlRules.CanReverse(type, direction)) return true;
            }

            return false;
        }

        static void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            Entity segment = target.Entity;
            var strips = LaneControlEditor.Strips(SegmentCrossSection.Read(em, segment));

            NetworkEditScope.For(em, segment);
            s_Segment = segment;
            s_Middles = NetworkEditScope.Middles(em);
            s_Now = LaneControlEditor.Get(em, segment);

            var lanes = new List<int>();
            for (int i = 0; i < strips.Count; i++)
            {
                if (LaneControlRules.CanReverse(strips[i].Type, strips[i].Direction)) lanes.Add(i);
            }

            bool canTurns = LaneControlRules.CanAlternate(strips);
            s_Page ??= new KeptPage();
            if (s_Page.Reshape(Shape(segment, canTurns, lanes)))
            {
                Build(s_Page.Body, canTurns, lanes);
            }

            string note = s_Sent != null && s_SentFor == segment && SentCommands.Result(s_Sent) is SetLaneControlCommand result && result.Refusal != null
                ? Translations.T(result.Refusal) : null;
            s_Page.Show(em, view, note);
        }

        /// <summary>What the page shows, as text: it is built again when this changes.</summary>
        static string Shape(Entity segment, bool canTurns, List<int> lanes)
        {
            var b = new StringBuilder();
            b.Append(segment.Index).Append('.').Append(segment.Version).Append(':').Append(canTurns).Append(':').Append(string.Join(",", lanes));
            foreach (LaneControlEntry e in s_Now)
            {
                b.Append('|').Append((int)e.Kind).Append(',').Append(e.Strip).Append(',').Append((int)e.Gear).Append(',').Append(e.From).Append(',').Append(e.To)
                    .Append(',').Append(e.DrawnFrom).Append(',').Append(e.DrawnTo).Append(',').Append(e.GreenForward).Append(',').Append(e.GreenBackward);
            }

            return b.ToString();
        }

        static void Build(VisualElement body, bool canTurns, List<int> lanes)
        {
            LaneControlEntry? turns = null;
            var reversible = new Dictionary<int, LaneControlEntry>();
            ReversibleGear gear = ReversibleGear.Signals;
            foreach (LaneControlEntry e in s_Now)
            {
                if (e.Kind == LaneControlKind.Alternating) turns = e;
                if (e.Kind != LaneControlKind.Reversible) continue;
                reversible[e.Strip] = e;
                gear = e.Gear;
            }

            var row = Ui.Box("os-row", "os-inspect-row");
            if (canTurns)
            {
                bool on = turns.HasValue;
                Button button = Ui.IconButton(IconKind.LineTwoWay, null, () =>
                    Send(on ? LaneControlKind.None : LaneControlKind.Alternating, -1, gear, default, default, 0, 0));
                button.EnableInClassList("os-on", on);
                button.tooltip = on
                    ? Translations.T("One lane taken in turns: signals at each end let each way through in turn. Click to give each way its own lane again")
                    : Translations.T("Make the road one lane taken in turns, with signals at each end");
                row.Add(button);
            }

            int number = 0;
            foreach (int strip in lanes)
            {
                number++;
                int s = strip;
                bool on = reversible.ContainsKey(s);
                var button = new Button(() =>
                {
                    if (on) Send(LaneControlKind.None, s, gear, default, default, 0, 0);
                    else Send(LaneControlKind.Reversible, s, gear, LaneControlSpec.FirstOtherWay, default, 0, 0);
                });
                button.Add(new Icon(IconKind.Clock).Classes("os-icon-md", "os-lead-sm"));
                button.Add(Ui.Raw(number.ToString()));
                button.EnableInClassList("os-on", on);
                button.tooltip = on
                    // TRANSLATORS: A tooltip in the lane control page. {0} is the number
                    ? Translations.T("Lane {0} is reversible. Click to make it run one way all day", number)
                    // TRANSLATORS: A tooltip in the lane control page. {0} is the number
                    : Translations.T("Lane {0}: click to make it reversible, then set its hours each way", number);
                row.Add(button);
            }

            if (reversible.Count > 0)
            {
                Button gearButton = Ui.IconButton(IconKind.Construction, null, () =>
                {
                    foreach (KeyValuePair<int, LaneControlEntry> lane in reversible)
                    {
                        // Every reversible lane of a road shares its gear: setting one sets them all.
                        ReversibleGear to = gear == ReversibleGear.Barrier ? ReversibleGear.Signals : ReversibleGear.Barrier;
                        Send(LaneControlKind.Reversible, lane.Key, to, lane.Value.Window, lane.Value.DrawnWindow, 0, 0);
                        return;
                    }
                });
                gearButton.EnableInClassList("os-on", gear == ReversibleGear.Barrier);
                gearButton.tooltip = gear == ReversibleGear.Barrier
                    ? Translations.T("A moveable barrier between the two ways, moved across when a lane changes. Click for lane signals instead")
                    : Translations.T("Signals over each reversible lane. Click for a moveable barrier instead");
                row.Add(gearButton);
            }

            if (turns.HasValue || reversible.Count > 0)
            {
                Button clear = Ui.IconButton(IconKind.Close, null, () => Send(LaneControlKind.None, -1, gear, default, default, 0, 0));
                clear.tooltip = Translations.T("Every lane back to its own way");
                row.Add(clear);
            }

            body.Add(row);

            // The player's greens of a road taken in turns, and the hours of each reversible lane.
            if (turns is LaneControlEntry t)
            {
                body.Add(LaneHoursControl.Greens(t.GreenForwardSeconds, t.GreenBackwardSeconds,
                    (forward, backward) => Send(LaneControlKind.Alternating, -1, gear, default, default, forward, backward)));
            }

            number = 0;
            foreach (int strip in lanes)
            {
                number++;
                if (!reversible.TryGetValue(strip, out LaneControlEntry e)) continue;
                int s = strip;
                var lane = Ui.Box("os-col");
                // TRANSLATORS: A text in the lane control page (element os-dim). {0} is the number
                lane.Add(Ui.Raw(Translations.T("Lane {0}", number), "os-dim"));
                lane.Add(LaneHoursControl.Hours(e.DrawnWindow, e.Window,
                    (drawnWay, otherWay) => Send(LaneControlKind.Reversible, s, gear, otherWay, drawnWay, 0, 0)));
                body.Add(lane);
            }
        }

        static void Send(LaneControlKind kind, int strip, ReversibleGear gear, LaneWindow otherWay, LaneWindow drawnWay, int greenForward, int greenBackward)
        {
            if (s_Middles.Length == 0) return;
            var also = new float3[s_Middles.Length - 1];
            System.Array.Copy(s_Middles, 1, also, 0, also.Length);
            // The command names strips as laid out for the map (#1729).
            World world = World.DefaultGameObjectInjectionWorld;
            if (strip >= 0 && world != null && world.IsCreated && world.EntityManager.Exists(s_Segment) && SegmentSides.LaidOtherWay(world.EntityManager, s_Segment))
            {
                strip = SegmentCrossSection.Read(world.EntityManager, s_Segment).Lanes.Count - 1 - strip;
            }

            s_Sent = new SetLaneControlCommand(s_Middles[0], kind, strip, gear, otherWay.From, otherWay.To, also,
                drawnWay.From, drawnWay.To, greenForward, greenBackward);
            s_SentFor = s_Segment;
            SentCommands.Send(s_Sent);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Sent = null;
            s_SentFor = Entity.Null;
            s_Page = null;
            s_Segment = Entity.Null;
            s_Middles = System.Array.Empty<float3>();
            s_Now = new List<LaneControlEntry>();
        }
    }
}
