using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using OpenSquare.Core;
using OpenSquare.Core.Traffic;
using UnityEngine;

namespace OpenSquare.Simulation.Traffic
{
    /// <summary>
    /// The two-machine check of the traffic step in Burst (#565; docs/PERFORMANCE.md, "Traffic step"). A built
    /// player started with
    ///
    ///   OpenSquare.exe -batchmode -nographics -osstatehashtrace 3000 C:\trace\pegasus.txt -logFile C:\trace\pegasus.log
    ///
    /// builds the test grids with no window, runs each for the given ticks with car following and admission in
    /// Burst, writes every tick's state hash to the file, and quits (0: done; 1: the arguments or a run failed;
    /// 2: done, but the same grid run with the managed step differed). Two machines' files must be byte-identical:
    /// the file holds nothing of the machine (its processor and the times go to the log). In the editor the same
    /// runs from <c>-executeMethod OpenSquare.Simulation.Traffic.TrafficStateTrace.RunInEditor -quit</c>, with the same
    /// <c>-osstatehashtrace ticks file</c> (the result is then in the log, not the exit code).
    /// </summary>
    public static class TrafficStateTrace
    {
        public const string Switch = "-osstatehashtrace";

        const string LogPrefix = "OpenSquare: state-hash trace: ";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), Switch) < 0)
            {
                return;
            }

            Application.Quit(RunFromCommandLine());
        }

        /// <summary>For <c>-executeMethod</c> in the editor (batch mode): <see cref="RunFromCommandLine"/>.</summary>
        public static void RunInEditor() => RunFromCommandLine();

        /// <summary>Reads <c>-osstatehashtrace ticks file</c> from the command line and runs the trace; returns the exit code.</summary>
        public static int RunFromCommandLine()
        {
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, Switch);
            if (at < 0 || at + 2 >= args.Length || !int.TryParse(args[at + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int ticks) || ticks < 1)
            {
                Debug.LogError(LogPrefix + $"usage: {Switch} <ticks> <file>");
                return 1;
            }

            try
            {
                return Run(ticks, args[at + 2]);
            }
            catch (Exception e)
            {
                Debug.LogError(LogPrefix + "failed: " + e);
                return 1;
            }
        }

        /// <summary>Runs every grid for <paramref name="ticks"/> ticks and writes the trace to <paramref name="path"/>; returns the exit code.</summary>
        public static int Run(int ticks, string path)
        {
            var started = System.Diagnostics.Stopwatch.StartNew();
            Debug.Log(LogPrefix + $"{ticks} ticks to {path}; {SystemInfo.processorType} ({SystemInfo.processorCount} threads), {SystemInfo.operatingSystem}; "
                + $"Burst compiler enabled: {Unity.Burst.BurstCompiler.IsEnabled}");
            string full = Path.GetFullPath(path);
            string folder = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            int code = 0;
            using (var w = new StreamWriter(full, false, new UTF8Encoding(false)) { NewLine = "\n" })
            {
                w.WriteLine($"OpenSquare traffic state-hash trace (#565): {ticks} ticks a grid; car following and admission in Burst; FNV-1a of every agent on the network each tick");
                w.WriteLine("columns: grid tick agents hash " + string.Join(" ", PartNames) + " (#981: the parts say which part of the step first differs between two machines)");
                foreach (TraceGrid grid in Grids)
                {
                    code = Math.Max(code, Trace(grid, ticks, w));
                }

                w.WriteLine(code == 0 ? "end: every grid identical to the managed step" : "end: a grid differed from the managed step");
            }

            Debug.Log(LogPrefix + $"written in {started.Elapsed.TotalSeconds:0.0} s (code {code}).");
            return code;
        }

        /// <summary>A test grid and its trips (seeded, so every machine makes the same).</summary>
        sealed class TraceGrid
        {
            public string Name;
            public GridNetwork.Options Options;
            public int Trips;
            public uint Seed;
            public bool Mixed;
        }

        static readonly TraceGrid[] Grids =
        {
            // The benchmark's busy grid (TrafficBurstBenchmarks): 12 x 12 signalled blocks, 2000 car trips in the first minute.
            new TraceGrid { Name = "busy", Options = new GridNetwork.Options { Columns = 12, Rows = 12 }, Trips = 2000, Seed = 378 },

            // Two lanes each way: lane changes, buses' long tails on turns, motorcycles and people on foot.
            new TraceGrid { Name = "mixed", Options = new GridNetwork.Options { Columns = 8, Rows = 8, TwoLanesEachWay = true }, Trips = 1600, Seed = 2565, Mixed = true },

            // Roundabouts: vehicles on the ring follow those on the turns ahead.
            new TraceGrid { Name = "roundabouts", Options = new GridNetwork.Options { Columns = 6, Rows = 6, FourWayControl = IntersectionControl.Roundabout }, Trips = 700, Seed = 77, Mixed = true },
        };

        /// <summary>Runs one grid with Burst and managed; writes the Burst run's hashes and whether the managed run matched.</summary>
        static int Trace(TraceGrid grid, int ticks, StreamWriter w)
        {
            TrafficSim burst = Make(grid, true);
            TrafficSim managed = Make(grid, false);
            ulong firstDifferent = 0;
            var parts = new ulong[PartNames.Length];
            for (ulong tick = 1; tick <= (ulong)ticks; tick++)
            {
                burst.Step(tick);
                managed.Step(tick);
                ulong hash = StateHash(burst, parts);
                if (firstDifferent == 0 && hash != StateHash(managed, null))
                {
                    firstDifferent = tick;
                }

                w.WriteLine(TickLine(grid.Name, tick, burst.ActiveCount, hash, parts));
                if (tick % 500 == 0 || tick == (ulong)ticks)
                {
                    w.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0} save {1} {2:x16}", grid.Name, tick, SaveHash(burst)));
                }
            }

            bool same = firstDifferent == 0 && SaveHash(burst) == SaveHash(managed);
            w.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0} end: {1} arrived, {2} lane changes, {3} gridlock removals; managed step {4}",
                grid.Name, burst.Stats.Arrived, burst.Stats.LaneChanges, burst.Stats.GridlockRemovals,
                same ? "identical every tick" : firstDifferent > 0 ? $"first differs at tick {firstDifferent}" : "differs in the saved bytes"));
            Debug.Log(LogPrefix + $"{grid.Name}: {burst.CarsFromJob} accelerations from the car job ({burst.CarsLeftManaged} left managed), "
                + $"{burst.TailsFromJob} conflict checks from the admission job ({burst.TailsLeftManaged} managed); managed step {(same ? "identical" : "DIFFERENT")}");
            return same ? 0 : 2;
        }

        static TrafficSim Make(TraceGrid grid, bool burst)
        {
            var sim = new TrafficSim(GridNetwork.Build(grid.Options)) { BurstMovement = burst, BurstAdmission = burst };
            var driving = new List<int>();
            var walking = new List<int>();
            foreach (Lane lane in sim.Network.Lanes)
            {
                (lane.IsWalkway ? walking : driving).Add(lane.Id);
            }

            var random = new Unity.Mathematics.Random(grid.Seed);
            int departBy = 60 * SimConstants.TicksPerSecond;
            for (int i = 0; i < grid.Trips; i++)
            {
                bool walk = grid.Mixed && i % 5 == 4;
                List<int> lanes = walk ? walking : driving;
                int from = lanes[random.NextInt(lanes.Count)], to = lanes[random.NextInt(lanes.Count)];
                TravelMode mode = walk ? TravelMode.Walk : grid.Mixed && i % 7 == 3 ? TravelMode.Bus : TravelMode.Car;
                AgentProfile profile = grid.Mixed && mode == TravelMode.Car && i % 3 == 0 ? AgentProfile.Motorcycle : null;
                sim.AddTrip(mode, from, sim.Network.Lanes[from].Length * 0.4f, to, sim.Network.Lanes[to].Length * 0.6f,
                    (ulong)random.NextInt(1, departBy), profile);
            }

            return sim;
        }

        static ulong Fnv(ulong h, int x)
        {
            unchecked
            {
                for (int b = 0; b < 4; b++)
                {
                    h ^= (byte)(x >> (8 * b));
                    h *= 1099511628211UL;
                }
            }

            return h;
        }

        /// <summary>
        /// The parts of each agent's state hashed on their own as well (#981), named after the part of the step
        /// that writes them (docs/PERFORMANCE.md, "Round 4"): place and step (moving), speed (car following),
        /// the turn asked for (requests), let through and why it waits (admission).
        /// </summary>
        public static readonly string[] PartNames = { "place", "speed", "step", "turn", "admission" };

        /// <summary>One tick's line: grid, tick, agents, the whole hash (16 hex digits), then each part's hash folded to 8.</summary>
        public static string TickLine(string grid, ulong tick, int agents, ulong hash, ulong[] parts)
        {
            var line = new StringBuilder(grid.Length + 80);
            line.Append(grid).Append(' ').Append(tick.ToString(CultureInfo.InvariantCulture)).Append(' ')
                .Append(agents.ToString(CultureInfo.InvariantCulture)).Append(' ')
                .Append(hash.ToString("x16", CultureInfo.InvariantCulture));
            foreach (ulong part in parts)
            {
                line.Append(' ').Append(((uint)(part ^ (part >> 32))).ToString("x8", CultureInfo.InvariantCulture));
            }

            return line.ToString();
        }

        /// <summary>
        /// Every agent on the network: its id, place and speed as bits, step, the turn it asked for, whether it was
        /// let through, and why it waits. When <paramref name="parts"/> is given, each of <see cref="PartNames"/>
        /// is hashed into it as well (with the agent's id, so an agent that only moved in the list shows too).
        /// </summary>
        static ulong StateHash(TrafficSim sim, ulong[] parts)
        {
            const ulong Basis = 14695981039346656037UL;
            ulong h = Basis;
            if (parts != null)
            {
                for (int p = 0; p < parts.Length; p++)
                {
                    parts[p] = Basis;
                }
            }

            foreach (int id in sim.Active)
            {
                TrafficAgent a = sim.Agents[id];
                int place = BitConverter.SingleToInt32Bits(a.Distance), speed = BitConverter.SingleToInt32Bits(a.Speed);
                h = Fnv(h, id);
                h = Fnv(h, place);
                h = Fnv(h, speed);
                h = Fnv(h, a.Step);
                h = Fnv(h, a.RequestedTurn);
                h = Fnv(h, a.Granted ? 1 : 0);
                h = Fnv(h, (int)a.Waiting);
                if (parts != null)
                {
                    parts[0] = Fnv(Fnv(parts[0], id), place);
                    parts[1] = Fnv(Fnv(parts[1], id), speed);
                    parts[2] = Fnv(Fnv(parts[2], id), a.Step);
                    parts[3] = Fnv(Fnv(parts[3], id), a.RequestedTurn);
                    parts[4] = Fnv(Fnv(Fnv(parts[4], id), a.Granted ? 1 : 0), (int)a.Waiting);
                }
            }

            return h;
        }

        /// <summary>The traffic's saved bytes (<see cref="TrafficSim.WriteState(BinaryWriter)"/>), hashed.</summary>
        static ulong SaveHash(TrafficSim sim)
        {
            using var stream = new MemoryStream();
            using (var w = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                sim.WriteState(w);
            }

            ulong h = 14695981039346656037UL;
            foreach (byte b in stream.ToArray())
            {
                unchecked
                {
                    h ^= b;
                    h *= 1099511628211UL;
                }
            }

            return h;
        }
    }
}
