using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using OpenSquare.Core.Assets;
using OpenSquare.Core.Underground;

namespace OpenSquare.Core.Shipping
{
    /// <summary>
    /// A part of a blueprint's canal that runs on a bridge or in a tunnel: an entry of <c>stretches</c> in the canal's own
    /// object (docs/design/BLUEPRINTS.md, section 7.7), and the way from it to what the game builds. The canal's width and
    /// depth say for which boats.
    /// </summary>
    public struct CanalStretch
    {
        /// <summary>The names of the two kinds in a file.</summary>
        public const string Aqueduct = "aqueduct", Tunnel = "tunnel";

        /// <summary>Most stretches a canal of a file may have, as many as it may have points.</summary>
        public const int Most = 512;

        /// <summary>Metres along the canal's line.</summary>
        public float From, To;

        public bool InTunnel;

        /// <summary>The model it has instead of the game's own drawing; null for none.</summary>
        public string Asset;

        /// <summary>The stretches of a canal's object, those that cannot be read left out with a sentence in <paramref name="problems"/>.</summary>
        public static List<CanalStretch> Read(Dictionary<string, object> canal, List<string> problems)
        {
            var read = new List<CanalStretch>();
            List<object> list = JsonLite.Arr(canal, "stretches");
            if (list == null) return read;
            if (list.Count > Most)
            {
                problems?.Add("a canal has too many stretches");
                return read;
            }

            foreach (object o in list)
            {
                double? from = JsonLite.Num(o, "from"), to = JsonLite.Num(o, "to");
                string kind = JsonLite.Str(o, "kind");
                if (from == null || to == null || !(from >= 0) || !(to > from) || (kind != Aqueduct && kind != Tunnel))
                {
                    problems?.Add("a canal's stretch needs from, to and a kind, aqueduct or tunnel");
                    continue;
                }

                read.Add(new CanalStretch { From = (float)from.Value, To = (float)to.Value, InTunnel = kind == Tunnel, Asset = JsonLite.Str(o, "asset") });
            }

            return read;
        }

        /// <summary>The stretch as a file has it.</summary>
        public readonly string Write()
        {
            var text = new StringBuilder("{\"from\": ").Append(From.ToString("0.###", CultureInfo.InvariantCulture)).Append(", \"to\": ").Append(To.ToString("0.###", CultureInfo.InvariantCulture))
                .Append(", \"kind\": \"").Append(InTunnel ? Tunnel : Aqueduct).Append('"');
            if (!string.IsNullOrEmpty(Asset)) text.Append(", \"asset\": \"").Append(Asset.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"');
            return text.Append('}').ToString();
        }

        /// <summary>Its ends on the canal's line. False where it runs past the line's end, or bends, which a canal bridge does not.</summary>
        public readonly bool Ends(IReadOnlyList<Vector2> line, out Vector2 a, out Vector2 b)
        {
            a = b = default;
            float along = 0f;
            bool started = false, straight = true;
            var bends = new List<Vector2>();
            for (int i = 1; i < line.Count; i++)
            {
                float length = Vector2.Distance(line[i - 1], line[i]);
                if (length < 1e-3f) continue;
                if (!started && From <= along + length)
                {
                    a = Vector2.Lerp(line[i - 1], line[i], (From - along) / length);
                    started = true;
                }

                if (started && To <= along + length + 0.01f)
                {
                    b = Vector2.Lerp(line[i - 1], line[i], Math.Min(1f, (To - along) / length));
                    Vector2 d = Vector2.Normalize(b - a);
                    foreach (Vector2 p in bends) straight &= Math.Abs((p.X - a.X) * d.Y - (p.Y - a.Y) * d.X) <= 0.5f;
                    return InTunnel || straight;
                }

                if (started) bends.Add(line[i]);
                along += length;
            }

            return false;
        }

        /// <summary>The largest class of boats a canal this wide and deep is for, and whether two of them pass in it; -1 where it is too small for any.</summary>
        public static int BoatsFor(float widthM, float depthM, out bool twoWay)
        {
            twoWay = false;
            for (int boat = TunnelLineProfiles.CanalBoats.Length - 1; boat >= CanalBridges.FirstClass; boat--)
            {
                CanalBoatSize b = TunnelLineProfiles.CanalBoats[boat];
                if (TunnelLineProfiles.CanalDepth(b) > depthM + 1e-3f || TunnelLineProfiles.CanalWaterWidth(b, false) > widthM + 1e-3f) continue;
                twoWay = TunnelLineProfiles.CanalWaterWidth(b, true) <= widthM + 1e-3f;
                return boat;
            }

            return -1;
        }
    }
}
