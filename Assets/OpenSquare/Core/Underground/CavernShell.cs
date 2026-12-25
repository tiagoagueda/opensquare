using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>
    /// The shell of a mined cavern as the underground view draws it (#1538): floor, side walls up to the springing, end
    /// walls up to the arch, and the arched roof in ribs across it, open between them so that the platforms and trains
    /// inside show. The arch is the volume's own (<see cref="UndergroundVolume.RoofAt"/>), the one clashes are checked
    /// against. Unity-free.
    /// </summary>
    public static class CavernShell
    {
        /// <summary>Straight pieces the arch is drawn in.</summary>
        public const int ArchPieces = 12;

        /// <summary>A rib's length along the cavern and how far apart ribs stand, middle to middle, metres.</summary>
        public const float Rib = 1.5f, RibSpacing = 6f;

        /// <summary>A face by its corners in order round it: X along the axis from the cavern's middle, Y to the right of it, Z up from the axis.</summary>
        public readonly struct Quad
        {
            public readonly Vector3 A, B, C, D;

            public Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                A = a;
                B = b;
                C = c;
                D = d;
            }
        }

        public static void Faces(in UndergroundVolume v, List<Quad> into)
        {
            float l = Math.Max(0.01f, v.Length * 0.5f), w = v.HalfWidth, floor = -v.HalfHeight, springing = v.RoofAt(w);
            into.Add(new Quad(new Vector3(-l, -w, floor), new Vector3(-l, w, floor), new Vector3(l, w, floor), new Vector3(l, -w, floor)));
            foreach (float s in new[] { -w, w })
            {
                into.Add(new Quad(new Vector3(-l, s, floor), new Vector3(l, s, floor), new Vector3(l, s, springing), new Vector3(-l, s, springing)));
            }

            int ribs = Math.Max(2, (int)Math.Round((2f * l - Rib) / RibSpacing) + 1);
            float rib = Math.Min(Rib, l);
            for (int i = 0; i < ArchPieces; i++)
            {
                // Even steps round the arch, so it is as smooth at the walls as at the crown.
                float y0 = Across(w, i), y1 = Across(w, i + 1), z0 = v.RoofAt(y0), z1 = v.RoofAt(y1);
                foreach (float x in new[] { -l, l })
                {
                    into.Add(new Quad(new Vector3(x, y0, floor), new Vector3(x, y1, floor), new Vector3(x, y1, z1), new Vector3(x, y0, z0)));
                }

                for (int k = 0; k < ribs; k++)
                {
                    float from = -l + (2f * l - rib) * k / (ribs - 1);
                    into.Add(new Quad(new Vector3(from, y0, z0), new Vector3(from, y1, z1), new Vector3(from + rib, y1, z1), new Vector3(from + rib, y0, z0)));
                }
            }
        }

        static float Across(float halfWidth, int i) =>
            i == 0 ? -halfWidth : i == ArchPieces ? halfWidth : -halfWidth * (float)Math.Cos(Math.PI * i / ArchPieces);
    }
}
