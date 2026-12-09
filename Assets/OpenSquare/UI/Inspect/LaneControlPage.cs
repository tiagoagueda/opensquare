using System.Collections.Generic;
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
    /// taken in turns, a clock button for each lane for general traffic that steps it through the
    /// hours it runs the other way (none, 06:00–10:00, 15:00–19:00, 06:00–12:00), a button
    /// choosing a moveable barrier or lane signals for the road's reversible lanes, and one taking
    /// them all off. What each does is on mouse-over. A click sends
    /// <see cref="SetLaneControlCommand"/> for the stretches the scope row takes
    /// (<see cref="NetworkEditScope"/>). The page is kept across refreshes (<see cref="KeptPage"/>).
    /// </summary>
    static class LaneControlPage
    {
        /// <summary>The page's name on the card (English, translated when shown).</summary>
        internal const string Page = "Lane directions";

        /// <summary>The hours a click steps a reversible lane through, the other way; the first is "not reversible".</summary>
        static readonly LaneWindow[] s_Windows =
        {
            default,
            new LaneWindow(6 * 60, 10 * 60),
            new LaneWindow(15 * 60, 19 * 60),
            new LaneWindow(6 * 60, 12 * 60),
        };

        static SetLaneControlCommand s_Sent;
        static Entity s_SentFor;

        static KeptPage s_Page;
        static Button s_Turns, s_Gear, s_Clear;
        static readonly List<(int strip, Button button, Label hours)> s_Lanes = new List<(int, Button, Label)>();
        static Entity s_Segment;
        static float3[] s_Middles = System.Array.Empty<float3>();
        static ReversibleGear s_GearNow;
        static bool s_TurnsNow;
        static readonly Dictionary<int, LaneWindow> s_WindowNow = new Dictionary<int, LaneWindow>();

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

            var lanes = new List<int>();
            for (int i = 0; i < strips.Count; i++)
            {
                if (LaneControlRules.CanReverse(strips[i].Type, strips[i].Direction)) lanes.Add(i);
            }

            bool canTurns = LaneControlRules.CanAlternate(strips);
            s_Page ??= new KeptPage();
            if (s_Page.Reshape(segment.Index + "." + segment.Version + ":" + canTurns + ":" + string.Join(",", lanes)))
            {
                s_Lanes.Clear();
                var row = Ui.Box("os-row", "os-inspect-row");
                s_Turns = null;
                if (canTurns)
                {
                    s_Turns = Ui.IconButton(IconKind.LineTwoWay, null, ToggleTurns);
                    row.Add(s_Turns);
                }

                foreach (int strip in lanes)
                {
                    int s = strip;
                    var button = new Button(() => StepLane(s));
                    button.Add(new Icon(IconKind.Clock).Classes("os-icon-md", "os-lead-sm"));
                    var hours = Ui.Raw("");
                    button.Add(hours);
                    row.Add(button);
                    s_Lanes.Add((s, button, hours));
                }

                s_Gear = Ui.IconButton(IconKind.Construction, null, ToggleGear);
                s_Clear = Ui.IconButton(IconKind.Close, null, ClearAll);
                row.Add(s_Gear);
                row.Add(s_Clear);
                s_Page.Body.Add(row);
            }

            // Update in place: what each button shows now.
            s_TurnsNow = LaneControlEditor.IsAlternating(em, segment);
            s_WindowNow.Clear();
            s_GearNow = ReversibleGear.Signals;
            foreach (LaneControlEntry e in LaneControlEditor.Get(em, segment))
            {
                if (e.Kind != LaneControlKind.Reversible) continue;
                s_WindowNow[e.Strip] = e.Window;
                s_GearNow = e.Gear;
            }

            if (s_Turns != null)
            {
                s_Turns.EnableInClassList("os-on", s_TurnsNow);
                s_Turns.tooltip = s_TurnsNow
                    ? Translations.T("One lane taken in turns: signals at each end let each way through in turn. Click to give each way its own lane again")
                    : Translations.T("Make the road one lane taken in turns, with signals at each end");
            }

            int number = 0;
            foreach ((int strip, Button button, Label hours) in s_Lanes)
            {
                number++;
                bool reversible = s_WindowNow.TryGetValue(strip, out LaneWindow window);
                button.EnableInClassList("os-on", reversible);
                hours.text = reversible ? FirmFacts.Clock(window.From) + "–" + FirmFacts.Clock(window.To) : "";
                button.tooltip = reversible
                    ? Translations.T("Lane {0} is reversible: it runs the other way {1}. Click for other hours", number, hours.text)
                    : Translations.T("Lane {0}: click to make it reversible, running the other way at rush hour", number);
            }

            bool any = s_TurnsNow || s_WindowNow.Count > 0;
            s_Gear.style.display = s_WindowNow.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            s_Gear.EnableInClassList("os-on", s_GearNow == ReversibleGear.Barrier);
            s_Gear.tooltip = s_GearNow == ReversibleGear.Barrier
                ? Translations.T("A moveable barrier between the two ways, moved across when a lane changes. Click for lane signals instead")
                : Translations.T("Signals over each reversible lane. Click for a moveable barrier instead");
            s_Clear.style.display = any ? DisplayStyle.Flex : DisplayStyle.None;
            s_Clear.tooltip = Translations.T("Every lane back to its own way");

            string note = s_Sent != null && s_SentFor == segment && SentCommands.Result(s_Sent) is SetLaneControlCommand result && result.Refusal != null
                ? Translations.T(result.Refusal) : null;
            s_Page.Show(em, view, note);
        }

        static void ToggleTurns() =>
            Send(s_TurnsNow ? LaneControlKind.None : LaneControlKind.Alternating, -1, s_GearNow, default);

        static void StepLane(int strip)
        {
            int at = 0;
            if (s_WindowNow.TryGetValue(strip, out LaneWindow now))
            {
                at = System.Array.IndexOf(s_Windows, now);
                if (at < 0) at = 0;
            }

            LaneWindow next = s_Windows[(at + 1) % s_Windows.Length];
            if (next.IsEmpty) Send(LaneControlKind.None, strip, s_GearNow, default);
            else Send(LaneControlKind.Reversible, strip, s_GearNow, next);
        }

        static void ToggleGear()
        {
            // Every reversible lane of a road shares its gear: setting one sets them all.
            foreach (KeyValuePair<int, LaneWindow> lane in s_WindowNow)
            {
                ReversibleGear to = s_GearNow == ReversibleGear.Barrier ? ReversibleGear.Signals : ReversibleGear.Barrier;
                Send(LaneControlKind.Reversible, lane.Key, to, lane.Value);
                return;
            }
        }

        static void ClearAll() => Send(LaneControlKind.None, -1, s_GearNow, default);

        static void Send(LaneControlKind kind, int strip, ReversibleGear gear, LaneWindow window)
        {
            if (s_Middles.Length == 0) return;
            var also = new float3[s_Middles.Length - 1];
            System.Array.Copy(s_Middles, 1, also, 0, also.Length);
            s_Sent = new SetLaneControlCommand(s_Middles[0], kind, strip, gear, window.From, window.To, also);
            s_SentFor = s_Segment;
            SentCommands.Send(s_Sent);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Sent = null;
            s_SentFor = Entity.Null;
            s_Page = null;
            s_Turns = s_Gear = s_Clear = null;
            s_Lanes.Clear();
            s_Segment = Entity.Null;
            s_Middles = System.Array.Empty<float3>();
            s_GearNow = ReversibleGear.Signals;
            s_TurnsNow = false;
            s_WindowNow.Clear();
        }
    }
}
