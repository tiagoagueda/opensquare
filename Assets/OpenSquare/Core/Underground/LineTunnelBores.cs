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
            long tunnel, List<TunnelBore> into) =>
            Add(use, section, method, route, start != TunnelPortalKind.Auto ? TunnelMouth.Opens(start) : default, end != TunnelPortalKind.Auto ? TunnelMouth.Opens(end) : default,
                BoreLineSet.None, 0f, tunnel, into);

        /// <summary>
        /// The same with its mouths as they are (their approach, an entrance being built) and the utility lines it carries (#1763).
        /// Twin bores go round a monorail's two beams, <paramref name="gauge"/> metres apart, and a service bore beside
        /// them, as roads' and tracks' do (<see cref="TunnelLayouts"/>).
        /// </summary>
        public static void Add(TunnelUse use, in TunnelSection section, DigMethod method, IReadOnlyList<Vector3> route, in TunnelMouth start, in TunnelMouth end,
            BoreLineSet lines, float gauge, long tunnel, List<TunnelBore> into)
        {
            List<DrawnBore> drawn = Drawn(use, section, gauge);
            BoreLineSite site = LineTunnelLines.Site(use, section);
            int traffic = drawn.FindIndex(each => !each.Service);
            for (int i = 0; i < drawn.Count; i++)
            {
                DrawnBore d = drawn[i];
                BoreOutline outline = d.Outline;
                var made = new TunnelBore
                {
                    Path = Beside(route, d.Offset), Use = use, Outline = outline, Lining = d.Lining, Tunnel = tunnel, Start = start, End = end,
                    RingLength = method == DigMethod.TunnelBoring ? 1.5f : 0f, Lines = BoreLines.DrawnIn(lines, site, d.Service, i == traffic),
                };
                if (d.Service)
                {
                    made.FloorLevel = outline.Floor + 0.6f;
                    into.Add(made);
                    continue;
                }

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
                        // One bore has it on the right, twin bores each on their outer side.
                        made.WalkwayLeft = section.Bores > 1 && d.Offset < 0f;
                        made.WalkwayRight = !made.WalkwayLeft;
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

        static List<DrawnBore> Drawn(TunnelUse use, in TunnelSection section, float gauge)
        {
            if (use == TunnelUse.Monorail && (section.Bores > 1 || section.HasService) && gauge > 0f)
            {
                float half = gauge * 0.5f, width = Math.Min(gauge, TunnelLineProfiles.MonorailCarWidth);
                return TunnelLayouts.Of(section, new[]
                {
                    new RunningWay { Offset = -half, Width = width, Way = -1 }, new RunningWay { Offset = half, Width = width, Way = 1 },
                });
            }

            var bores = new List<DrawnBore>();
            for (int bore = 0; bore < Math.Max(1, section.Bores); bore++)
            {
                bores.Add(new DrawnBore { Offset = section.BoreOffset(bore), Outline = BoreOutline.Of(section), Lining = section.Lining });
            }

            return bores;
        }

        /// <summary>A monorail station below ground as a hall (<see cref="StationRooms"/>): <paramref name="edge"/> metres from the middle to a platform's edge.</summary>
        public static StationHall MonorailHall(in TunnelSection section, IReadOnlyList<Vector3> route, bool suspended, float edge)
        {
            BoreOutline o = BoreOutline.Of(section);
            float platform = Math.Max(1f, o.HalfWidth - edge);
            return new StationHall
            {
                Path = Beside(route, 0f), Left = -o.HalfWidth, Right = o.HalfWidth, Floor = o.Floor, Roof = o.Roof, Rise = o.RoofRise,
                PlatformLeft = platform, PlatformRight = platform, PlatformHeight = TunnelLineProfiles.MonorailPlatform(suspended),
            };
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
