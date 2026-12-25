using System;
using System.Collections.Generic;
using System.Numerics;

namespace OpenSquare.Core.Underground
{
    /// <summary>The bores of a funicular, monorail or canal as the tunnel view draws them (#1679).</summary>
    public static class LineTunnelBores
    {
        /// <summary>One <see cref="TunnelBore"/> per tube of a tunnel piece whose running surface is <paramref name="route"/>.</summary>
        /// <param name="tunnel">Number shared by bores that come out side by side; 0 for a single one.</param>
        public static void Add(TunnelUse use, in TunnelSection section, DigMethod method, IReadOnlyList<Vector3> route, TunnelPortalKind start, TunnelPortalKind end,
            long tunnel, List<TunnelBore> into)
        {
            for (int bore = 0; bore < Math.Max(1, section.Bores); bore++)
            {
                BoreOutline outline = BoreOutline.Of(section);
                var made = new TunnelBore
                {
                    Path = Beside(route, section.BoreOffset(bore)), Use = use, Outline = outline, Lining = section.Lining, Tunnel = tunnel,
                    Start = start != TunnelPortalKind.Auto ? TunnelMouth.Opens(start) : default,
                    End = end != TunnelPortalKind.Auto ? TunnelMouth.Opens(end) : default,
                    RingLength = method == DigMethod.TunnelBoring ? 1.5f : 0f,
                };
                switch (use)
                {
                    case TunnelUse.Funicular:
                        made.FloorLevel = Math.Max(outline.Floor, -0.3f);
                        made.WalkwayRight = true;   // the stairs
                        made.WalkwayWidth = TunnelLineProfiles.FunicularStairs;
                        made.WalkwayHeight = 0f;
                        break;
                    case TunnelUse.Monorail:
                        made.FloorLevel = outline.Floor + 0.1f;
                        made.WalkwayRight = true;
                        made.WalkwayWidth = TunnelLineProfiles.MonorailWalkway;
                        // At the train's floor: a straddle one's is near the beam's top, a hanging one's just over the bore's own.
                        made.WalkwayHeight = outline.Floor < -4f ? TunnelLineProfiles.SuspendedWalkway : 0f;
                        break;
                    case TunnelUse.Canal:
                        made.FloorLevel = outline.Floor;
                        made.LampSpacing = 25f;
                        break;
                }

                into.Add(made);
            }
        }

        /// <summary>The route moved <paramref name="right"/> metres to its right.</summary>
        public static Vector3[] Beside(IReadOnlyList<Vector3> route, float right)
        {
            var path = new Vector3[route.Count];
            for (int i = 0; i < path.Length; i++)
            {
                Vector3 a = route[Math.Max(0, i - 1)], b = route[Math.Min(path.Length - 1, i + 1)];
                float dx = b.X - a.X, dz = b.Z - a.Z, l = (float)Math.Sqrt(dx * dx + dz * dz);
                path[i] = l > 1e-4f ? route[i] + new Vector3(dz / l, 0f, -dx / l) * right : route[i];
            }

            return path;
        }
    }
}
