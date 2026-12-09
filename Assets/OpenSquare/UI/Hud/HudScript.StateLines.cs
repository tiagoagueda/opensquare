using System.Collections;
using System.Collections.Generic;
using System.Linq;
using OpenSquare.Core.Transit;
using OpenSquare.Simulation.Transport;
using Unity.Entities;
using UnityEngine;

namespace OpenSquare.UI
{
    /// <summary>
    /// <c>expect-state-line [s]</c> (issue #893): waits (real time, at most s seconds, 300 by default) until a line the
    /// national operator runs at the town's request has called at a station, today or yesterday. Fails saying how many
    /// lines the state runs and why the first one does not run, if it is cut.
    /// </summary>
    public sealed partial class HudScript
    {
        static IEnumerator ExpectStateLine(float seconds, Outcome outcome)
        {
            float until = Time.realtimeSinceStartup + seconds;
            string why = "the state runs no line";
            while (Time.realtimeSinceStartup < until)
            {
                World world = World.DefaultGameObjectInjectionWorld;
                BusService buses = world != null && world.IsCreated ? TransportSystem.Of(world)?.Buses : null;
                if (buses != null)
                {
                    List<BusLine> state = TransportEditor.Lines(world.EntityManager).Select(l => l.line).Where(l => TransportEditor.IsStateLine(l)).ToList();
                    foreach (BusLine line in state)
                    {
                        int calls = Calls(buses.Book.Today, line.Number) + Calls(buses.Book.Yesterday, line.Number);
                        if (calls > 0)
                        {
                            outcome.Detail = $"line {line.Number} run by the state: {line.Buses} trains, {calls} calls today and yesterday";
                            yield break;
                        }
                    }

                    string cut = state.Count == 0 ? null : buses.LineByNumber(state[0].Number)?.CutReason;
                    why = state.Count == 0 ? "the state runs no line" : $"the state runs {state.Count} line(s), none has called yet" + (cut == null ? "" : ": " + cut);
                }

                s_Progress = why;
                yield return new WaitForSecondsRealtime(0.5f);
            }

            outcome.Fail($"{why} after {seconds:0} s");
        }

        static int Calls(IReadOnlyDictionary<int, LineDayStats> day, int number) =>
            day != null && day.TryGetValue(number, out LineDayStats s) ? s.Calls.Sum() : 0;
    }
}
