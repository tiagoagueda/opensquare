using System.Collections.Generic;
using OpenSquare.Core.Underground;
using Unity.Mathematics;
using UnityEngine;

namespace OpenSquare.Presentation.Terrain
{
    /// <summary>
    /// The stretches of tunnel bore cut out of the drawn ground (#1679), only those near the camera: the tunnel presenter
    /// keeps the list, <see cref="TerrainRenderer"/> draws the chunks they lie in with them open. The values go to
    /// TunnelHoles.hlsl, which a chamber's walls use too.
    /// </summary>
    public static class GroundHoles
    {
        public const string Keyword = "_OS_GROUND_HOLES";

        /// <summary>As many as the shader takes in one draw; more in one chunk leave the furthest from the camera closed.</summary>
        public const int Most = 16;

        public struct Hole
        {
            public HolePiece Piece;

            /// <summary>The area it covers: (min.x, min.z, max.x, max.z).</summary>
            public float4 Bounds;
        }

        static readonly int s_A = Shader.PropertyToID("_OsHoleA"), s_B = Shader.PropertyToID("_OsHoleB"), s_C = Shader.PropertyToID("_OsHoleC"), s_D = Shader.PropertyToID("_OsHoleD"), s_Count = Shader.PropertyToID("_OsHoleCount");
        static readonly Vector4[] s_ValuesA = new Vector4[Most], s_ValuesB = new Vector4[Most], s_ValuesC = new Vector4[Most], s_ValuesD = new Vector4[Most];
        static readonly List<Hole> s_All = new List<Hole>();

        /// <summary>In the order they are to be kept when there are too many: the nearest mouth's first.</summary>
        public static IReadOnlyList<Hole> All => s_All;

        /// <summary>Changes with the list.</summary>
        public static uint Version { get; private set; }

        /// <summary>The ground's own material with holes, for earth laid over a tunnel's crown; null before there is ground.</summary>
        public static Material Material { get; internal set; }

        public static void Replace(IEnumerable<HolePiece> pieces)
        {
            s_All.Clear();
            foreach (HolePiece p in pieces)
            {
                float side = p.Outline.HalfWidth, x = p.Start.X + p.Way.X * p.Length, z = p.Start.Z + p.Way.Y * p.Length;
                s_All.Add(new Hole
                {
                    Piece = p,
                    Bounds = new float4(math.min(p.Start.X, x) - side, math.min(p.Start.Z, z) - side, math.max(p.Start.X, x) + side, math.max(p.Start.Z, z) + side),
                });
            }

            Version++;
        }

        /// <summary>Sets the pieces to cut in one draw.</summary>
        public static void Set(MaterialPropertyBlock block, IReadOnlyList<HolePiece> pieces)
        {
            int count = Mathf.Min(Most, pieces.Count);
            for (int i = 0; i < Most; i++)
            {
                if (i >= count)
                {
                    s_ValuesA[i] = s_ValuesB[i] = s_ValuesC[i] = s_ValuesD[i] = Vector4.zero;
                    continue;
                }

                HolePiece p = pieces[i];
                s_ValuesA[i] = new Vector4(p.Start.X, p.Start.Y, p.Start.Z, p.Outline.HalfWidth);
                s_ValuesB[i] = new Vector4(p.Way.X, p.Way.Y, p.Slope, p.Length);
                s_ValuesC[i] = new Vector4(p.Outline.SpringTop, p.Outline.RoofRise, p.Outline.SpringBottom, p.Outline.FloorSag);
                s_ValuesD[i] = new Vector4(p.Least, 0f, 0f, 0f);
            }

            block.SetVectorArray(s_A, s_ValuesA);
            block.SetVectorArray(s_B, s_ValuesB);
            block.SetVectorArray(s_C, s_ValuesC);
            block.SetVectorArray(s_D, s_ValuesD);
            block.SetFloat(s_Count, count);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_All.Clear();
            Version = 0;
            Material = null;
        }
    }
}
