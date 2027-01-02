using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Commands;
using OpenSquare.Core.Disasters;
using OpenSquare.Core.Notifications;
using OpenSquare.Core.People;
using OpenSquare.Core.Terrain;
using OpenSquare.Core.Transport;
using OpenSquare.Simulation.Disasters;
using OpenSquare.Simulation.People;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace OpenSquare.UI
{
    /// <summary>
    /// The steps of the checks in a running game (M13 wave 2, lane R; issues #597, #824 and #829): questions about the
    /// open city that a script asks, and fails on when the answer is wrong. They are played by
    /// <c>Tools/hudrun/screens.ps1</c> from <c>Tools/hudrun/checks/</c>, and docs/UI.md, "Checks in a running game", lists them.
    /// </summary>
    public sealed partial class HudScript
    {
        /// <summary>The steps of the checks. False when the word is not one of them.</summary>
        bool TryCheckStep(string[] w, Outcome outcome, out IEnumerator step)
        {
            step = null;
            switch (w[0])
            {
                case "expect-shown":
                    if (Find(w[1]) == null) outcome.Fail("not shown");
                    return true;
                case "expect-hidden":
                    if (Find(w[1]) != null) outcome.Fail("still shown");
                    return true;
                case "expect-paused":
                    if (!OpenSquare.Simulation.GameSpeed.Paused) outcome.Fail("the game runs");
                    return true;
                case "expect-modal":
                    ExpectModal(outcome);
                    return true;
                case "key-until":
                    step = KeyUntil(w[1], w[2], w.Length > 3 ? int.Parse(w[3], CultureInfo.InvariantCulture) : 3, outcome);
                    return true;
                case "expect-stop":
                    ExpectStop(w, outcome);
                    return true;
                case "expect-bus-calls":
                    step = ExpectBusStat(false, int.Parse(w[1], CultureInfo.InvariantCulture), w.Length > 2 ? F(w[2]) : 300f, outcome);
                    return true;
                case "expect-bus-riders":
                    step = ExpectBusStat(true, int.Parse(w[1], CultureInfo.InvariantCulture), w.Length > 2 ? F(w[2]) : 300f, outcome);
                    return true;
                case "expect-bus-journey":
                    step = ExpectBusJourney(w, outcome);
                    return true;
                case "expect-deck-walk":
                    step = ExpectDeckWalk(w, outcome);
                    return true;
                case "expect-state-line":
                    step = ExpectStateLine(w.Length > 1 ? F(w[1]) : 300f, outcome); // #893: a line the state runs at the town's request
                    return true;
                case "journey": // #717
                {
                    int at = 1;
                    float3 from = Point(w, ref at);
                    float3 to = Point(w, ref at);
                    PlanJourney(from, to, at < w.Length ? w[at] : null, outcome);
                    return true;
                }
                case "expect-diagram": // #675
                    step = ExpectDiagram(int.Parse(w[1], CultureInfo.InvariantCulture), w.Length > 2 ? F(w[2]) : 30f, outcome);
                    return true;
                case "disaster":
                    step = StartDisaster(w, outcome);
                    return true;
                case "expect-evacuate":
                    step = ExpectEvacuate(w[1], w.Length > 2 ? F(w[2]) : 120f, outcome);
                    return true;
                case "expect-notices-placed":
                    step = ExpectNoticesPlaced(w[1], w.Length > 2 ? F(w[2]) : 120f, outcome);
                    return true;
                default:
                    return false;
            }
        }

        // ---------- #597: the dialogs ----------

        /// <summary>
        /// The dialog in the modal layer is centred, inside the screen, and clear of the toolbar: what
        /// <c>TutorialExitLayoutTests</c> asks in Play Mode, asked of the player that is running (#597).
        /// </summary>
        static void ExpectModal(Outcome outcome)
        {
            VisualElement root = HudLayout.ModalRoot();
            VisualElement dialog = root.Query<VisualElement>(className: "os-modal").ToList().FirstOrDefault(Shown);
            if (dialog == null || root.panel == null)
            {
                outcome.Fail("no dialog is shown in the modal layer");
                return;
            }

            Rect screen = root.panel.visualTree.worldBound;
            Rect box = dialog.worldBound;
            if (box.width <= 0f || box.height <= 0f)
            {
                outcome.Fail("the dialog has no size");
                return;
            }

            float off = Vector2.Distance(box.center, screen.center);
            if (off > 3f)
            {
                outcome.Fail(FormattableString.Invariant($"the dialog is {off:0} px off the centre of the screen (dialog {box}, screen {screen})"));
                return;
            }

            if (box.xMin < screen.xMin - 0.5f || box.yMin < screen.yMin - 0.5f || box.xMax > screen.xMax + 0.5f || box.yMax > screen.yMax + 0.5f)
            {
                outcome.Fail($"the dialog is not inside the screen (dialog {box}, screen {screen})");
                return;
            }

            // The toolbar is in the HUD's own document; the dialog must not touch it.
            string toolbar = "no toolbar shown";
            foreach (UIDocument doc in UnityEngine.Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                VisualElement strip = doc.rootVisualElement?.Query<VisualElement>(className: "os-toolbar").ToList().FirstOrDefault(Shown);
                if (strip == null) continue;
                toolbar = "clear of the toolbar";
                if (strip.worldBound.Overlaps(box))
                {
                    outcome.Fail($"the dialog overlaps the toolbar (dialog {box}, toolbar {strip.worldBound})");
                    return;
                }
            }

            outcome.Detail = "centred, on screen, " + toolbar;
        }

        /// <summary>Presses a key, up to <paramref name="max"/> times, until the named element (or .class) is shown: Esc to the pause menu, whatever Esc closes first.</summary>
        IEnumerator KeyUntil(string key, string name, int max, Outcome outcome)
        {
            for (int i = 0; i < max; i++)
            {
                if (Find(name) != null)
                {
                    outcome.Detail = $"shown after {i} press(es)";
                    yield break;
                }

                yield return Key(key, outcome);
                if (outcome.Status != "ok") yield break;
            }

            if (Find(name) != null) outcome.Detail = $"shown after {max} press(es)";
            else outcome.Fail($"not shown after {max} press(es) of {key}");
        }

        // ---------- #824: bus stops ----------

        /// <summary>
        /// <c>expect-stop point [height h] allowed|refused [on-deck] [text]</c>: asks where a bus stop would go for a
        /// cursor at the point (<c>h</c> metres above the ground, to be on a deck), as the stop tool asks it at the
        /// cursor: <see cref="TransportEditor.SnapStop(EntityManager, TransportFacilityType, float3, out float3, out float)"/>
        /// then <see cref="TransportEditor.Check"/>. Fails when the answer is the other one, when the refusal does not say
        /// <c>text</c>, or when <c>on-deck</c> is asked and the stop stands on the ground.
        /// </summary>
        void ExpectStop(string[] w, Outcome outcome)
        {
            int at = 1;
            float3 cursor = Point(w, ref at);
            if (at < w.Length && w[at] == "height")
            {
                cursor.y += F(w[at + 1]);
                at += 2;
            }

            string verdict = w[at++];
            bool onDeck = at < w.Length && w[at] == "on-deck";
            if (onDeck) at++;
            string text = string.Join(" ", w.Skip(at));
            if (verdict != "allowed" && verdict != "refused")
            {
                outcome.Fail("use: expect-stop <point> [height h] allowed|refused [on-deck] [text]");
                return;
            }

            World world = World.DefaultGameObjectInjectionWorld;
            TransportFacilityType type = TransportCatalog.Type("bus.stop");
            if (world == null || !world.IsCreated || type == null)
            {
                outcome.Fail("no city is open, or no bus stop type");
                return;
            }

            EntityManager em = world.EntityManager;
            if (!TransportEditor.SnapStop(em, type, cursor, out float3 position, out float yaw))
            {
                outcome.Fail($"no road within {TransportEditor.StopSnapRadius:0} m of the point{At(cursor)}");
                return;
            }

            string why = TransportEditor.Check(em, type, position, yaw, false);
            float ground = MapSession.HasMap ? MapSession.GroundHeight(position.x, position.z) : 0f;
            bool water = MapSession.HasMap && MapSession.Current.IsWater(position.xz);
            bool deck = BusStopRules.OffGround(position.y, ground, water);
            string where = FormattableString.Invariant($"stop at {position.y:0.0} m, ground {ground:0.0} m{(water ? ", water below" : string.Empty)}{(deck ? ", off the ground" : string.Empty)}");
            if (verdict == "allowed" && why != null) outcome.Fail($"refused: {why} ({where})");
            else if (verdict == "refused" && why == null) outcome.Fail($"accepted, expected a refusal ({where})");
            else if (verdict == "refused" && text.Length > 0 && why.IndexOf(text, StringComparison.OrdinalIgnoreCase) < 0) outcome.Fail($"refused with \"{why}\", expected it to say \"{text}\"");
            else if (onDeck && !deck) outcome.Fail($"stands on the ground, expected a deck ({where})");
            else outcome.Detail = (why ?? "accepted") + " (" + where + ")";
        }

        /// <summary>
        /// <c>expect-bus-calls n [s]</c> and <c>expect-bus-riders n [s]</c>: waits (real time, at most s seconds) until buses
        /// have pulled in at stops n times, or n riders have reached the stop they asked for. The statistics are the whole
        /// city's, so a check that is about one stop runs in a city with no other line.
        /// </summary>
        static IEnumerator ExpectBusStat(bool riders, int n, float seconds, Outcome outcome)
        {
            float until = Time.realtimeSinceStartup + seconds;
            int have = 0;
            while (Time.realtimeSinceStartup < until)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                BusStats stats = world != null && world.IsCreated ? TransportSystem.Of(world)?.Buses?.Stats : null;
                have = stats == null ? 0 : riders ? stats.RidersArrived : stats.StopCalls;
                s_Progress = $"{have} of {n} {(riders ? "riders arrived" : "stop calls")}";
                if (have >= n)
                {
                    outcome.Detail = $"{have} {(riders ? "riders arrived" : "stop calls")}";
                    yield break;
                }

                yield return new WaitForSecondsRealtime(0.5f);
            }

            outcome.Fail($"{have} {(riders ? "riders arrived" : "stop calls")} after {seconds:0} s, expected at least {n}");
        }

        /// <summary>
        /// <c>expect-bus-journey x1 z1 x2 z2 [s]</c>: waits (real time, at most s seconds) until the trip planner, asked as a
        /// person's trip is, gives a journey by a line from the first point to the second that gets off at a stop on a deck
        /// or in a tunnel (#824): passengers can reach it, whatever the city's demand. The points are the script's, metres
        /// from the start point, as every other step's; a second point where a stop would stand on a deck or in a tunnel
        /// is asked at that stop's height, as a door there is. The failure says what the planner gave and how the counts stand.
        /// </summary>
        IEnumerator ExpectBusJourney(string[] w, Outcome outcome)
        {
            int at = 1;
            float3 from = Point(w, ref at);
            float3 to = Point(w, ref at);
            float seconds = at < w.Length ? F(w[at]) : 60f;
            float until = Time.realtimeSinceStartup + seconds;
            string why = "no line is running";
            while (Time.realtimeSinceStartup < until)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                BusService buses = world != null && world.IsCreated ? TransportSystem.Of(world)?.Buses : null;
                TransitDemandSystem demand = world != null && world.IsCreated ? world.GetExistingSystemManaged<TransitDemandSystem>() : null;
                if (buses != null && demand != null && buses.Graph != null)
                {
                    // The end at a deck stop is walked to from the deck's pavement, as a person going there would be.
                    TransportFacilityType type = TransportCatalog.Type("bus.stop");
                    float toHeight = type != null && TransportEditor.SnapStop(world.EntityManager, type, to, out float3 stopAt, out _) && TransportEditor.StopOffGround(stopAt)
                        ? stopAt.y
                        : float.NaN;
                    var journey = demand.ProbeJourney(from.x, from.z, to.x, to.z, float.NaN, toHeight);
                    if (journey == null) why = $"the best way from{At(from)} to{At(to)} rides nothing: on foot all the way, or no way to a stop";
                    else
                    {
                        long last = journey.AlightStops[journey.AlightStops.Count - 1];
                        var stop = buses.Graph.StopOf(last);
                        if (stop != null && !float.IsNaN(stop.Height))
                        {
                            outcome.Detail = $"by line, off at a stop {stop.Height:0.#} m up, {journey.TotalSeconds:0} s ({journey.AccessSeconds:0} s on foot to it, {journey.EgressSeconds:0} s from it)";
                            yield break;
                        }

                        why = "the journey gets off at a stop on the ground";
                    }
                }

                yield return new WaitForSecondsRealtime(1f);
            }

            outcome.Fail($"no journey to a deck stop after {seconds:0} s: {why}");
        }

        /// <summary>
        /// <c>expect-deck-walk point [s]</c>: waits (real time, at most s seconds) until the walk from the bus stop a cursor at
        /// the point would place, on a deck or in a tunnel, over the streets and the decks' pavements (as the stop tool
        /// and the journey planner walk from it), comes down to a walkway on the ground: the link of the walking network
        /// from the ground to the deck (#824). The failure says how many walkway nodes the walk reached and how high.
        /// </summary>
        IEnumerator ExpectDeckWalk(string[] w, Outcome outcome)
        {
            int at = 1;
            float3 cursor = Point(w, ref at);
            float seconds = at < w.Length ? F(w[at]) : 30f;
            float until = Time.realtimeSinceStartup + seconds;
            string why = "no city is open";
            while (Time.realtimeSinceStartup < until)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                TransportFacilityType type = TransportCatalog.Type("bus.stop");
                if (world != null && world.IsCreated && type != null && MapSession.HasMap)
                {
                    Simulation.Traffic.TrafficSystem traffic = world.GetExistingSystemManaged<Simulation.Traffic.TrafficSystem>();
                    Core.Traffic.TrafficNetwork network = traffic != null && !traffic.DemoActive ? traffic.Sim?.Network : null;
                    Core.Accessibility.TravelGraph graph = Simulation.Accessibility.AccessGraphBuilder.Build(network, Core.Accessibility.AccessMode.Walk);
                    if (graph == null) why = "no walking network yet";
                    else if (!TransportEditor.SnapStop(world.EntityManager, type, cursor, out float3 position, out _)) why = $"no road within {TransportEditor.StopSnapRadius:0} m of the point{At(cursor)}";
                    else if (!TransportEditor.StopOffGround(position)) why = $"the stop stands on the ground ({position.y:0.0} m)";
                    else
                    {
                        float reach = Core.Transit.TransitModes.WalkReachMetres(Core.Transit.TransitMode.Bus);
                        Core.Transit.StopWalks.Walk walk = new Core.Transit.StopWalks(graph).From(position.x, position.z, reach, position.y);
                        if (walk == null) why = "no walkway near the stop";
                        else
                        {
                            int onGround = 0;
                            float highest = float.MinValue;
                            foreach (int n in walk.Nodes)
                            {
                                float y = graph.Y(n);
                                highest = Mathf.Max(highest, y);
                                if (Mathf.Abs(y - MapSession.GroundHeight(graph.X(n), graph.Z(n))) <= 1.5f) onGround++;
                            }

                            if (onGround > 0)
                            {
                                outcome.Detail = $"stop at {position.y:0.0} m: the walk reaches {walk.Nodes.Length} walkway nodes, {onGround} on the ground";
                                yield break;
                            }

                            why = $"the walk from the stop at {position.y:0.0} m reaches {walk.Nodes.Length} walkway nodes, none on the ground (highest {highest:0.0} m)";
                        }
                    }
                }

                yield return new WaitForSecondsRealtime(1f);
            }

            outcome.Fail($"no way down from the deck stop after {seconds:0} s: {why}");
        }

        // ---------- #829: disaster notices ----------

        /// <summary>The last <c>disaster</c> step could not set its disaster off (this map cannot have it): the <c>expect-evacuate</c> after it is skipped.</summary>
        static bool s_DisasterSkipped;

        /// <summary><c>disaster kind [severity] [point]</c>: sets a disaster off now, as god mode does (the script's own, so it needs no cheat).</summary>
        IEnumerator StartDisaster(string[] w, Outcome outcome)
        {
            double severity = double.NaN;
            int at = 2;
            if (w.Length > 2 && double.TryParse(w[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double s))
            {
                severity = s;
                at = 3;
            }

            float2? place = null;
            if (w.Length > at)
            {
                float3 p = Point(w, ref at);
                place = new float2(p.x, p.z);
            }

            s_DisasterSkipped = false;
            // The warning of the disaster before paused the game (auto-pause, #709), and a paused game applies no command:
            // run again, at the pace it had (run 401: tsunami and meteor were never applied after the landslide's warning).
            if (OpenSquare.Simulation.GameSpeed.Paused && OpenSquare.Simulation.AutoPause.MayPause)
                OpenSquare.Simulation.GameSpeed.Set(false, OpenSquare.Simulation.GameSpeed.Multiplier);
            var command = new TriggerDisasterCommand(w[1], severity, place) { Scripted = true };
            CommandQueue.Enqueue(command);
            float until = Time.realtimeSinceStartup + 20f;
            while (!command.Done && Time.realtimeSinceStartup < until) yield return null;
            if (!command.Done) outcome.Fail("the command was not applied in 20 s (is the game paused?)");
            else if (command.Reason != null)
            {
                // A kind this map cannot have is not a fault of the game: SKIPPED, which the checks list but do not fail on.
                s_DisasterSkipped = true;
                outcome.Fail(command.Reason, "SKIPPED");
            }
            else outcome.Detail = $"disaster {command.DisasterId}";
        }

        /// <summary>
        /// <c>expect-evacuate kind [s]</c>: waits for the city's warning of that hazard kind (<c>volcano</c>, <c>landslide</c>,
        /// <c>tsunami</c>, <c>meteor</c>), then fails unless a warning-level notice lies within
        /// <see cref="EvacuationNotices.SamePlaceM"/> of it, so that its Evacuate button shows (#615, #829). The report
        /// gives how far the nearest notice lay.
        /// </summary>
        static IEnumerator ExpectEvacuate(string kind, float seconds, Outcome outcome)
        {
            if (s_DisasterSkipped)
            {
                outcome.Fail("its disaster was not set off", "SKIPPED");
                yield break;
            }

            float until = Time.realtimeSinceStartup + seconds;
            float seenAt = -1f;
            float nearest = float.MaxValue;
            int noticeCount = 0;
            DisasterWarning warning = null;
            while (Time.realtimeSinceStartup < until)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                IReadOnlyList<DisasterWarning> active = WarningSession.Centre.Active;
                warning = active.FirstOrDefault(x => x != null && x.Kind == kind && x.Stage != WarningStage.Over);
                if (warning != null && world != null && world.IsCreated)
                {
                    if (seenAt < 0f) seenAt = Time.realtimeSinceStartup;
                    EvacuationLedger ledger = EvacuationSystem.Of(world);
                    nearest = float.MaxValue;
                    noticeCount = 0;
                    foreach (Notification n in NotificationFeed.Items)
                    {
                        if (n.Importance < Importance.Warning || !n.HasLocation) continue;
                        noticeCount++;
                        nearest = Mathf.Min(nearest, Vector2.Distance(new Vector2(n.Location.x, n.Location.z), new Vector2(warning.X, warning.Z)));
                        NoticeEvacuation action = EvacuationNotices.For(active, ledger, n.Location.x, n.Location.z);
                        // Only a notice at this warning's own place counts: one far away that offers Lift is about another order (#829, run 454).
                        float away = Vector2.Distance(new Vector2(n.Location.x, n.Location.z), new Vector2(warning.X, warning.Z));
                        if (away <= EvacuationNotices.SamePlaceM && action.Kind != NoticeEvacuationKind.None && (action.Warning == warning || action.Zone != null))
                        {
                            outcome.Detail = $"warning {warning.Id} {kind}: a notice {Vector2.Distance(new Vector2(n.Location.x, n.Location.z), new Vector2(warning.X, warning.Z)):0} m from it offers {action.Kind}";
                            yield break;
                        }
                    }

                    // Its notices are posted with the warning; a few seconds on, none near means the button will not show.
                    if (Time.realtimeSinceStartup - seenAt > 10f) break;
                }

                s_Progress = warning == null ? $"waiting for a {kind} warning" : $"{kind} warning {warning.Id} out, looking at its notices";
                yield return new WaitForSecondsRealtime(0.5f);
            }

            if (warning == null)
            {
                outcome.Fail($"no {kind} warning in {seconds:0} s");
                yield break;
            }

            string far = noticeCount == 0 ? "no warning-level notice has a place"
                : FormattableString.Invariant($"the nearest of {noticeCount} notices is {nearest:0} m from it (the limit is {EvacuationNotices.SamePlaceM:0} m)");
            outcome.Fail($"warning {warning.Id} {kind} at {warning.X:0} {warning.Z:0}: no Evacuate button; {far}");
        }
    }
}
