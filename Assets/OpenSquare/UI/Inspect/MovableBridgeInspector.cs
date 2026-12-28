using System;
using System.Collections.Generic;
using OpenSquare.Commands;
using OpenSquare.Core.Localization;
using OpenSquare.Core.Roads.Bridges;
using OpenSquare.Core.Setup;
using OpenSquare.Simulation.Roads;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// Inspects a movable bridge (#39, #564): a click on its span shows where
    /// it is in its cycle and what its openings have cost the traffic, and
    /// sets its opening rules (<see cref="OpeningRules"/>) through
    /// <see cref="SetMovableBridgeRulesCommand"/>: whether it opens on a
    /// boat's request, whether a waiting train and an emergency vehicle hold
    /// an opening back, and for how long at most (5 minutes by default).
    /// Bans and timetables stay with the console (<c>movable &lt;id&gt; …</c>).
    /// </summary>
    public sealed class MovableBridgeInspector : IInspector
    {
        public static readonly MovableBridgeInspector Instance = new MovableBridgeInspector();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => InspectPanel.Register(Instance);

        /// <summary>How far past the span's ends and its sides a click still picks it, metres.</summary>
        const float PickAlong = 6f, PickAcross = 2f;

        /// <summary>The longest holds offered for priority traffic, seconds.</summary>
        static readonly int[] Holds = { 60, 120, 300, 600 };

        public bool TryPick(EntityManager em, Ray ray, float groundDistance, out InspectTarget target, out float distance)
        {
            target = default;
            distance = float.MaxValue;
            bool found = false;
            foreach (MovableBridge b in MovableBridgeSession.Bridges.All)
            {
                MovableBridgeSite s = b.Site;
                // Where the ray crosses the deck's height, else where it meets the ground (the water under the span).
                float t = Math.Abs(ray.direction.y) > 1e-4f ? (s.Y - ray.origin.y) / ray.direction.y : -1f;
                if (t <= 0f || (!float.IsInfinity(groundDistance) && groundDistance > 0f && t > groundDistance + 1f)) t = groundDistance;
                if (float.IsInfinity(t) || t <= 0f || t >= distance) continue;
                Vector3 p = ray.GetPoint(t);
                (float ax, float az) = s.Along;
                float dx = p.x - s.X, dz = p.z - s.Z;
                float along = dx * ax + dz * az, across = dx * az - dz * ax;
                if (Math.Abs(along) > s.Span * 0.5f + PickAlong || Math.Abs(across) > s.Width * 0.5f + PickAcross) continue;
                distance = t;
                target = new InspectTarget(Entity.Null, b.Id);
                found = true;
            }

            return found;
        }

        public bool Exists(EntityManager em, in InspectTarget target) => MovableBridgeSession.Bridges.Find((int)target.Id) != null;

        public void Fill(EntityManager em, in InspectTarget target, InspectView view)
        {
            MovableBridge b = MovableBridgeSession.Bridges.Find((int)target.Id);
            if (b == null) return;
            view.Title(IconKind.Road, KindName(b.Site.Kind), PhaseText(b));
            // TRANSLATORS: A row in a panel in the movable bridge inspector, beside the water icon. {0} is a height; {1} is a height
            view.Row(IconKind.Water, Translations.T("Clearance {0} shut, {1} open", DisplayUnits.Height(b.Site.ClosedClearance), DisplayUnits.Height(b.Site.OpenClearance)));
            // TRANSLATORS: A row in a panel in the movable bridge inspector, beside the clock icon. {0} is the openings; {1} is the stopped seconds
            view.Row(IconKind.Clock, Translations.T("{0} openings; traffic stopped {1} minutes in all", b.Openings, b.StoppedSeconds / 60),
                // TRANSLATORS: A row in a panel in the movable bridge inspector, beside the clock icon. {0} is the boats passed; {1} is the peak held
                Translations.T("Boats through: {0}. Most vehicles held at once: {1}.", b.BoatsPassed, b.PeakHeld));
            float3 at = new float3(b.Site.X, b.Site.Y, b.Site.Z);
            if (b.ManualRequest)
            {
                view.Note(Translations.T("An opening has been asked for: it opens once the span is clear and its rules allow."));
            }
            else
            {
                // TRANSLATORS: A button label in the movable bridge inspector. Short text: keep the translation short too
                // One opening now, as the bridge-keeper would for a boat (#617).
                Button open = Ui.Button("Open now", () => CommandQueue.Enqueue(new OpenMovableBridgeCommand(at)));
                open.tooltip = Translations.T("Open once: the barriers come down, it opens when its span is clear and its rules allow, and shuts again");
                view.Add(open);
            }

            BridgeOperations.Bridge whole = BridgeOperations.Find(em, at, OrderBridgeWorksCommand.Radius);
            if (whole != null)
            {
                long day = BridgeOperations.Today(em);
                BridgeCell state = BridgeOperations.StateOf(whole, day);
                double age = BridgeUpkeep.PartYears(state, BridgeParts.Machinery, day), life = BridgeUpkeep.Current.MachineryYears;
                VisualElement row = view.Row(IconKind.Settings,
                    // TRANSLATORS: A row on a movable bridge's card. {0} is the age of its machinery in years; {1} is how many years it lasts
                    Translations.T("Machinery {0} years old, lasts {1}", age.ToString("0", System.Globalization.CultureInfo.InvariantCulture), life.ToString("0", System.Globalization.CultureInfo.InvariantCulture)),
                    // TRANSLATORS: A tooltip on a movable bridge's card. {0} is a number
                    Translations.T("Of 1,000 openings it sticks at about {0}", DisplayUnits.Number(BridgeUpkeep.Current.StuckShare(age) * 1000.0, "0")), age >= life ? FactTone.Bad : FactTone.Normal);
                if (state.Shut == BridgeShut.Machinery) view.Note(Translations.T("Closed: its movable span is stuck."));
                Entity on = whole.First;
                foreach (BridgeOperations.Piece p in whole.Pieces)
                {
                    if (p.MovableSpan) on = p.Segment;
                }

                // TRANSLATORS: A link on a movable bridge's card to the card of the whole bridge. Short text: keep the translation short too
                row.Add(NetworkPieceCard.Link(Translations.T("The bridge"), Translations.T("Its condition, works and limits"), RoadInspector.Instance, new InspectTarget(on)));
            }

            view.Section(IconKind.Clock, Translations.T("When it opens"));
            OpeningRules rules = b.Rules;
            // TRANSLATORS: A row in a panel in the movable bridge inspector, beside the water icon. Short text: keep the translation short too
            view.Row(IconKind.Water, Translations.T("For boats")).Add(Ui.ToggleGroup(
                new List<(bool, string)> { (true, "When a boat asks"), (false, "Only at its timetable") },
                () => rules.OnRequest, on => Send(at, rules, r => r.OnRequest = on)));
            view.Row(IconKind.Train, Translations.T("A waiting train holds an opening back")).Add(Ui.ToggleGroup(
                // TRANSLATORS: "Yes": A row in a panel in the movable bridge inspector, beside the train icon. Short text: keep the translation short too | "No": A row in a panel in the movable bridge inspector, beside the train icon. Short text: keep the translation short too
                new List<(bool, string)> { (true, "Yes"), (false, "No") },
                () => rules.TrainPriority, on => Send(at, rules, r => r.TrainPriority = on)));
            view.Row(IconKind.Hospital, Translations.T("An emergency vehicle holds an opening back")).Add(Ui.ToggleGroup(
                // TRANSLATORS: "Yes": A row in a panel in the movable bridge inspector, beside the hospital icon. Short text: keep the translation short too | "No": A row in a panel in the movable bridge inspector, beside the hospital icon. Short text: keep the translation short too
                new List<(bool, string)> { (true, "Yes"), (false, "No") },
                () => rules.EmergencyPriority, on => Send(at, rules, r => r.EmergencyPriority = on)));
            view.Row(IconKind.Clock, Translations.T("Held back at most")).Add(Ui.ToggleGroup(
                // TRANSLATORS: "1 min": A row in a panel in the movable bridge inspector, beside the clock icon. Short text: keep the translation short too | "2 min": A row in a panel in the movable bridge inspector, beside the clock icon. Short text: keep the translation short too | "5 min": A row in a panel in the movable bridge inspector, beside the clock icon. Short text: keep the translation short too | "10 min": A row in a panel in the movable bridge inspector, beside the clock icon. Short text: keep the translation short too
                new List<(int, string)> { (Holds[0], "1 min"), (Holds[1], "2 min"), (Holds[2], "5 min"), (Holds[3], "10 min") },
                () => NearestHold(rules.MaxPriorityHoldSeconds), s => Send(at, rules, r => r.MaxPriorityHoldSeconds = s)));
            if (rules.Bans.Count > 0 || rules.Timetable.Count > 0)
            {
                // TRANSLATORS: A text in the movable bridge inspector. {0} is the count; {1} is the count
                view.Note(Translations.T("It has {0} bans and {1} timetabled openings a day; the console's movable command changes them.", rules.Bans.Count, rules.Timetable.Count));
            }
        }

        /// <summary>The bridge's rules with one change, sent as a command (it is applied at the next tick, on every machine).</summary>
        static void Send(float3 at, OpeningRules current, Action<OpeningRules> change)
        {
            OpeningRules next = current.Clone();
            change(next);
            CommandQueue.Enqueue(new SetMovableBridgeRulesCommand(at, next));
        }

        static int NearestHold(int seconds)
        {
            int best = Holds[0];
            foreach (int h in Holds)
            {
                if (Math.Abs(h - seconds) < Math.Abs(best - seconds)) best = h;
            }

            return best;
        }

        static string KindName(MovableKind kind) => kind switch
        {
            // TRANSLATORS: A text in the movable bridge inspector. Short text: keep the translation short too
            MovableKind.Bascule => Translations.T("Bascule bridge"),
            // TRANSLATORS: A text in the movable bridge inspector. Short text: keep the translation short too
            MovableKind.Swing => Translations.T("Swing bridge"),
            MovableKind.VerticalLift => Translations.T("Vertical lift bridge"),
            // TRANSLATORS: A text in the movable bridge inspector. Short text: keep the translation short too
            _ => Translations.T("Movable bridge"),
        };

        static string PhaseText(MovableBridge b) => b.Phase switch
        {
            MovablePhase.Closed => Translations.T("Shut, carrying traffic"),
            MovablePhase.Warning => Translations.T("Barriers down: the span is clearing"),
            // TRANSLATORS: A text in the movable bridge inspector. Short text: keep the translation short too
            MovablePhase.Opening => Translations.T("Opening"),
            MovablePhase.Open => Translations.T("Open for boats"),
            // TRANSLATORS: A text in the movable bridge inspector. Short text: keep the translation short too
            _ => Translations.T("Closing"),
        };
    }
}
