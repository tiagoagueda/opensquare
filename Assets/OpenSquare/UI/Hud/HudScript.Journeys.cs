using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using OpenSquare.Core.Transit;
using OpenSquare.Presentation.Tools;
using OpenSquare.Simulation.Transport;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>Script steps of the journey planner (#717) and the network diagram (#675); docs/UI.md, "Checks in a running game".</summary>
    public sealed partial class HudScript
    {
        /// <summary><c>journey point point [mode]</c>: plans a trip in the journey planner; fails when there is no answer, or the way named is not to be had.</summary>
        static void PlanJourney(float3 from, float3 to, string mode, Outcome outcome)
        {
            JourneyPlannerTool tool = UnityEngine.Object.FindAnyObjectByType<JourneyPlannerTool>();
            if (tool == null)
            {
                outcome.Fail("no journey planner");
                return;
            }

            if (!tool.Armed) tool.Arm(true);
            tool.Plan(from, to);
            QuotedTrip quote = tool.Quote;
            if (quote == null)
            {
                outcome.Fail("no answer: no city is running");
                return;
            }

            var rows = new List<string>();
            foreach (JourneyRow r in quote.Rows)
            {
                rows.Add(r.Available ? FormattableString.Invariant($"{r.Mode} {r.Seconds / 60f:0.#} min {r.Cents} c {r.Share:P0}") : r.Mode + " " + r.Refusal);
            }

            outcome.Detail = string.Join(", ", rows);
            if (mode == null) return;
            if (!Enum.TryParse(mode, true, out TripMode wanted))
            {
                outcome.Fail("no such way of travelling: " + mode);
                return;
            }

            tool.Point(wanted);
            if (tool.Drawn != wanted) outcome.Fail(mode + " is not to be had: " + outcome.Detail);
        }

        /// <summary><c>expect-diagram n [s]</c>: opens the network diagram and waits until it shows n stations or more.</summary>
        static IEnumerator ExpectDiagram(int stations, float seconds, Outcome outcome)
        {
            NetworkDiagramPanel.Open();
            float until = Time.realtimeSinceStartup + seconds;
            int shown = 0;
            while (Time.realtimeSinceStartup < until)
            {
                shown = NetworkDiagramPanel.Shown?.Stations.Count ?? 0;
                if (shown >= stations)
                {
                    outcome.Detail = shown.ToString(CultureInfo.InvariantCulture) + " stations";
                    yield break;
                }

                outcome.Waiting = "the diagram shows " + shown.ToString(CultureInfo.InvariantCulture) + " stations";
                yield return null;
            }

            outcome.Fail(FormattableString.Invariant($"the diagram shows {shown} stations after {seconds:0} s, {stations} wanted"));
        }
    }
}
