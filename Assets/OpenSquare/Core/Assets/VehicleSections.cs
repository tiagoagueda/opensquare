using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// The body sections of an articulated vehicle that is one model (#1330): a
    /// multi-section tram, a bendy bus, a lorry and its semi-trailer. The model holds
    /// each section in a glTF node of its own, <c>section-1</c> at the front,
    /// <c>section-2</c>..., with everything that belongs to it inside (body, wheels,
    /// doors, lamps, mirrors, pantograph), modelled straight, and the bellows between
    /// sections 1 and 2 in <c>bellows-1</c>. Where the joints are and what carries each
    /// section is asset.toml's <c>[vehicle_sections]</c> table; docs/ASSETS.md "Body sections".
    /// <code>
    /// [vehicle_sections]
    /// joints_m = [9.0, 2.5, -2.5, -9.0]              # z of each joint, front to back
    /// carried_m = [[12.0], [], [0.0], [], [-12.0]]   # each section's bogies or axles, z; [] hangs between its neighbours
    /// </code>
    /// All places are metres along the model's z axis, the front +z, so each list falls
    /// from front to back. To the simulation it stays one vehicle; only how it is drawn
    /// changes (SectionPlacement). On rails every carried point follows the track; on the
    /// road the front axle follows the lane and everything behind it trails. A vehicle in
    /// one piece may have the table too, with no joints and one section: a rail vehicle
    /// whose two bogies are then kept on the track.
    /// </summary>
    public sealed class VehicleSections
    {
        public const string Table = "vehicle_sections";
        public const string JointsKey = "joints_m", CarriedKey = "carried_m";

        /// <summary>Most sections a vehicle may have, and most bogies or axles under one (an asset file is untrusted content). The longest trams have nine sections.</summary>
        public const int MaxSections = 16, MaxCarried = 8;

        /// <summary>The joints' places, front to back; one fewer than the sections.</summary>
        public readonly double[] Joints;

        /// <summary>What carries each section, front to back: the places of its bogies' centres or its axles; empty for a section hung between its neighbours.</summary>
        public readonly double[][] Carried;

        public int Count => Carried.Length;

        public VehicleSections(double[] joints, double[][] carried)
        {
            Joints = joints ?? throw new ArgumentNullException(nameof(joints));
            Carried = carried ?? throw new ArgumentNullException(nameof(carried));
            if (carried.Length < 1 || joints.Length != carried.Length - 1) throw new ArgumentException("There is one joint fewer than there are sections.");
        }

        public bool IsHung(int section) => Carried[section].Length == 0;

        /// <summary>The section a place along the body is in, 0 at the front: a lamp's halo, a mesh outside every section.</summary>
        public int SectionAt(double z)
        {
            int s = 0;
            while (s < Joints.Length && z < Joints[s]) s++;
            return s;
        }

        // ---- node names ----

        /// <summary>The section a node holds, 1 at the front: <c>section-1</c>, also with a suffix (<c>section-1.001</c>); 0 for any other name.</summary>
        public static int SectionNumber(string node) => Number(node, "section-");

        /// <summary>The joint a node's bellows bridge, 1 between sections 1 and 2: <c>bellows-1</c>, <c>bellows-1.3</c> (one ring of them); 0 for any other name.</summary>
        public static int BellowsNumber(string node) => Number(node, "bellows-");

        static int Number(string node, string stem)
        {
            if (string.IsNullOrEmpty(node)) return 0;
            string n = node.Trim();
            if (!n.StartsWith(stem, StringComparison.OrdinalIgnoreCase)) return 0;
            int i = stem.Length, value = 0;
            while (i < n.Length && i - stem.Length < 3 && n[i] >= '0' && n[i] <= '9') value = value * 10 + (n[i++] - '0');
            if (i == stem.Length || (i < n.Length && ".-_ ".IndexOf(n[i]) < 0)) return 0;
            return value;
        }

        // ---- reading and writing ----

        /// <summary>
        /// Reads an asset's <c>[vehicle_sections]</c> table; null when it has none. Throws
        /// <see cref="ModException"/> when it is malformed or a section would have nothing to
        /// stand on (<see cref="Problem"/>); whether it fits its model is for <see cref="AssetChecks"/>.
        /// </summary>
        public static VehicleSections Read(string id, Dictionary<string, object> asset, VehicleMode mode)
        {
            if (asset == null || !asset.TryGetValue(Table, out object o)) return null;
            if (!(o is Dictionary<string, object> t)) throw new ModException($"{id}: [{Table}] must be a table");
            foreach (string key in t.Keys)
            {
                if (key != JointsKey && key != CarriedKey) throw new ModException($"{id}: [{Table}] has no key '{key}' ({JointsKey}, {CarriedKey})");
            }

            double[] joints = t.TryGetValue(JointsKey, out object j) ? Numbers(id, JointsKey, j, MaxSections - 1) : Array.Empty<double>();
            if (!t.TryGetValue(CarriedKey, out object c) || !(c is List<object> rows) || rows.Count == 0 || rows.Count > MaxSections)
            {
                throw new ModException($"{id}: [{Table}] {CarriedKey} must list what carries each section, up to {MaxSections} of them, such as [[5.0], [], [-5.0]]");
            }

            if (joints.Length != rows.Count - 1)
            {
                throw new ModException($"{id}: [{Table}] {rows.Count} sections have {rows.Count - 1} joints between them, not {joints.Length}");
            }

            var sections = new VehicleSections(joints, rows.Select(r => Numbers(id, CarriedKey, r, MaxCarried)).ToArray());
            string problem = sections.Problem(mode);
            return problem == null ? sections : throw new ModException($"{id}: [{Table}] {problem}");
        }

        /// <summary>A section in front of another needs its bogie or axle at least this far behind the joint it is drawn by, metres, to say which way it points.</summary>
        public const double ShortestLever = 0.5;

        /// <summary>
        /// Why these sections cannot stand on their wheels, in English, or null when they can:
        /// the first and the last are carried, and so is a neighbour on each side of a hung
        /// one; on the road every section has an axle and the first has two, as nothing
        /// there but the front axle follows a line; and a carried section joined straight to
        /// the one in front has a bogie or axle behind that joint.
        /// </summary>
        public string Problem(VehicleMode mode)
        {
            if (mode != VehicleMode.Rail && mode != VehicleMode.Road) return "is for road and rail vehicles";
            bool road = mode == VehicleMode.Road;
            if (road && Carried[0].Length < 2) return "the first section of a road vehicle needs its front axle and one behind it in " + CarriedKey;
            if (Count == 1) return Carried[0].Length < 2 ? "a vehicle in one piece needs two bogies or axles in " + CarriedKey : null;
            for (int s = 0; s < Count; s++)
            {
                if (IsHung(s))
                {
                    if (road) return $"section {s + 1} of a road vehicle needs an axle in {CarriedKey}: only a rail vehicle's section hangs between its neighbours";
                    if (s == 0 || s == Count - 1) return $"section {s + 1} is at an end, so it needs a bogie or axle in {CarriedKey}";
                    if (IsHung(s - 1)) return $"sections {s} and {s + 1} both hang: a hung section needs carried ones on both sides";
                }
                else if (s > 0 && !IsHung(s - 1) && Joints[s - 1] - Carried[s][Carried[s].Length - 1] < ShortestLever)
                {
                    return $"section {s + 1} needs a bogie or axle behind its front joint in {CarriedKey}; one it shares with section {s} at the joint is listed for both, and so is the one at its back";
                }
            }

            return null;
        }

        static double[] Numbers(string id, string key, object value, int most)
        {
            if (!(value is List<object> list) || list.Count > most || !list.TrueForAll(v => v is long || v is double))
            {
                throw new ModException($"{id}: [{Table}] {key} takes lists of at most {most} numbers");
            }

            double[] numbers = list.Select(v => Convert.ToDouble(v, CultureInfo.InvariantCulture)).ToArray();
            if (numbers.Any(d => double.IsNaN(d) || Math.Abs(d) > 1000)) throw new ModException($"{id}: [{Table}] {key} holds places along the vehicle, in metres");
            for (int i = 1; i < numbers.Length; i++)
            {
                if (numbers[i] >= numbers[i - 1]) throw new ModException($"{id}: [{Table}] {key} runs from the front (+z) to the back, each place behind the last");
            }

            return numbers;
        }

        internal void Write(TomlWriter w)
        {
            w.Table(Table);
            w.Set(JointsKey, Joints.Select(d => Math.Round(d, 3)));
            w.Set(CarriedKey, Carried.Select(row => row.Select(d => Math.Round(d, 3)).ToArray()));
        }
    }
}
