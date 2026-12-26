using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using OpenSquare.Core.Modding;

namespace OpenSquare.Core.Assets
{
    /// <summary>
    /// One foundation of an asset (issue #1686), an entry of <c>[underground] foundations</c>: a box below a pier, a
    /// tower, an anchorage or an abutment of a bridge, from the ground (the river or sea bed, in water) down to
    /// <see cref="Depth"/>. New works below ground are refused in it and may pass between two
    /// (<see cref="Underground.AssetUnderground"/>).
    /// <code>
    /// [underground]
    /// # [x, z, half_x, half_z, depth_m], and a heading in degrees when it is turned
    /// foundations = [[0.0, -39.65, 15.25, 10.65, 8.0], [0.0, 39.65, 15.25, 10.65, 8.0, 12.0]]
    /// </code>
    /// The axes are the model's (glTF's, as <c>[clearance] solids</c>): the game mirrors x, and the heading with it.
    /// Without the key nothing is said, and a structure with decks keeps nothing clear; an empty list says that nothing
    /// of it is below ground (a floating bridge).
    /// </summary>
    public readonly struct AssetFoundation : IEquatable<AssetFoundation>
    {
        public const string Key = "foundations";

        /// <summary>Most foundations a list may give, as many as solids (an asset file is untrusted content).</summary>
        public const int Max = ClearanceSpec.MaxSolids;

        /// <summary>Largest half size and depth that make sense, metres: the asset checks refuse more.</summary>
        public const double MaxHalfMetres = 125, MaxDepthMetres = 150;

        /// <summary>How far beyond the asset's own box one may reach before the asset checks warn, metres: an anchorage may well stand clear of the deck.</summary>
        public const double MaxReachMetres = 60;

        /// <summary>Its middle, metres in the model's axes.</summary>
        public readonly double X, Z;

        /// <summary>Half its size across (x) and along (z), before it is turned.</summary>
        public readonly double HalfX, HalfZ;

        /// <summary>How deep it goes below the ground, or the river or sea bed, there, metres.</summary>
        public readonly double Depth;

        /// <summary>How far it is turned about its middle, degrees: its long axis z swings from the model's +z towards its +x (clockwise on a plan with x to the right and z up). 0 for most.</summary>
        public readonly double Heading;

        public AssetFoundation(double x, double z, double halfX, double halfZ, double depth, double heading = 0)
        {
            X = x;
            Z = z;
            HalfX = halfX;
            HalfZ = halfZ;
            Depth = depth;
            Heading = heading;
        }

        /// <summary>Half the extent it takes along the model's x and z, turned as it is.</summary>
        public (double X, double Z) Reach
        {
            get
            {
                double a = Heading * Math.PI / 180.0, s = Math.Abs(Math.Sin(a)), c = Math.Abs(Math.Cos(a));
                return (HalfX * c + HalfZ * s, HalfX * s + HalfZ * c);
            }
        }

        /// <summary>Its numbers as the file lists them: six when it is turned, else five.</summary>
        public double[] ToRow() => Heading == 0 ? new[] { X, Z, HalfX, HalfZ, Depth } : new[] { X, Z, HalfX, HalfZ, Depth, Heading };

        /// <summary>Why numbers are no foundation (English, for a file's error), or null with the foundation they are.</summary>
        static string FromRow(IReadOnlyList<double> n, out AssetFoundation f)
        {
            f = default;
            if (n.Count != 5 && n.Count != 6) return "entries are lists of 5 or 6 numbers: x, z, half_x, half_z, depth_m and a heading";
            foreach (double v in n)
            {
                if (double.IsNaN(v) || double.IsInfinity(v) || Math.Abs(v) > 100_000) return "numbers must be finite and within 100 km";
            }

            if (n[2] <= 0 || n[3] <= 0 || n[4] <= 0) return "need positive half sizes and a positive depth";
            f = new AssetFoundation(n[0], n[1], n[2], n[3], n[4], n.Count == 6 ? n[5] : 0);
            return null;
        }

        /// <summary>The list of an asset's <c>[underground]</c> table; null when it has none. Throws <see cref="ModException"/> when it is wrong.</summary>
        public static List<AssetFoundation> Read(string id, Dictionary<string, object> underground)
        {
            if (underground == null || !underground.TryGetValue(Key, out object o)) return null;
            if (!(o is List<object> rows)) throw new ModException($"{id}: [underground] {Key} must be a list");
            if (rows.Count > Max) throw new ModException($"{id}: [underground] {Key} has more than {Max} entries");
            var list = new List<AssetFoundation>(rows.Count);
            foreach (object row in rows)
            {
                if (!(row is List<object> l) || !l.TrueForAll(v => v is long || v is double))
                {
                    throw new ModException($"{id}: [underground] {Key} entries are lists of 5 or 6 numbers");
                }

                string wrong = FromRow(l.ConvertAll(v => Convert.ToDouble(v, CultureInfo.InvariantCulture)), out AssetFoundation f);
                if (wrong != null) throw new ModException($"{id}: [underground] {Key} {wrong}");
                list.Add(f);
            }

            return list;
        }

        /// <summary>What stands for an empty list in the asset editor's text: nothing of the asset is below ground.</summary>
        public const string NothingText = "-";

        /// <summary>A list as the asset editor's text: one foundation a line, <see cref="NothingText"/> for an empty list, nothing for none (null).</summary>
        public static string ToText(List<AssetFoundation> list) => list == null ? string.Empty
            : list.Count == 0 ? NothingText
            : string.Join("\n", list.Select(f => string.Join(", ", f.ToRow().Select(Text))));

        /// <summary>Reads <see cref="ToText"/>'s text back into <paramref name="list"/>; false (and no change) while a line is not a foundation yet.</summary>
        public static bool TryParse(string text, ref List<AssetFoundation> list)
        {
            string[] lines = (text ?? string.Empty).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
            if (lines.Length == 0 || (lines.Length == 1 && lines[0] == NothingText))
            {
                list = lines.Length == 0 ? null : new List<AssetFoundation>();
                return true;
            }

            if (lines.Length > Max) return false;
            var read = new List<AssetFoundation>(lines.Length);
            foreach (string line in lines)
            {
                var numbers = new List<double>();
                foreach (string part in line.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (!double.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) return false;
                    numbers.Add(AssetDefinition.Round(v));
                }

                if (FromRow(numbers, out AssetFoundation f) != null) return false;
                read.Add(f);
            }

            list = read;
            return true;
        }

        static string Text(double v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        public bool Equals(AssetFoundation o) =>
            X == o.X && Z == o.Z && HalfX == o.HalfX && HalfZ == o.HalfZ && Depth == o.Depth && Heading == o.Heading;

        public override bool Equals(object obj) => obj is AssetFoundation f && Equals(f);

        public override int GetHashCode() => HashCode.Combine(X, Z, HalfX, HalfZ, Depth, Heading);

        public override string ToString() => "[" + string.Join(", ", ToRow().Select(Text)) + "]";
    }
}
